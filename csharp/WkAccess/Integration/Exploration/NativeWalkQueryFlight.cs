using System;
using System.Collections.Generic;
using b1;
using b1.Plugins.GSInput;
using B1UI;
using UnrealEngine.Engine;
using UnrealEngine.NavigationSystem;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Speech;

namespace WkAccess.Exploration;

internal sealed partial class ExplorationSession
{
    private SpeechQuery? _flight;
    private CloudLeg? _cruise;
    private bool _cloudVoice;

    private bool OnCloud() => _world.Pawn is ACharacter { IsDestroyed: false } pawn &&
        BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_CloudMoveData>(pawn)?.IsCloudMoveEnabled == true;

    private bool RequestFlight(NearbyTarget? selected)
    {
        if (Targets.Navigation == null)
        {
            if (Navigating || selected == null || selected.Kind is NearbyKind.Enemy or NearbyKind.Animal or NearbyKind.Hazard ||
                selected.InteractionMetres is not > 0 || !_world.TryGetActor(selected.Id, out _) ||
                !StartWalking(selected)) return Say("flight.target");
        }
        SuspendGround();
        return QueryFlight(true);
    }

    private void SuspendGround()
    {
        Withdraw();
        _guide.Hold();
        _sound.Stop();
        _passagePaused = true;
    }

    private void StopFlight()
    {
        _flight?.Cancel();
        _flight = null;
        _cloudVoice = false;
        var leg = _cruise;
        _cruise = null;
        leg?.Release(_errors);
    }

    private bool FlightFrame(long now, double delta)
    {
        if (!OnCloud())
        {
            if (_cruise != null) _autoJourney = false;
            if (_cruise != null || _cloudVoice) StopFlight();
            return false;
        }
        if (!_passagePaused) SuspendGround();
        if (_cruise is not { } leg) return true;
        FlightStep result = FlightStep.Stop;
        try
        {
            if (ReferenceEquals(leg.Route, _route) && leg.Scene == Targets.Scene && _world.ReadSelection()?.IsInInteraction() == false &&
                ReferenceEquals(leg.Target, Targets.Navigation) && _world.TryGetActor(leg.Target.Id, out var actor) &&
                ReferenceEquals(actor, leg.Actor) && _world.Pawn is ACharacter pawn && ReferenceEquals(leg.Pawn, pawn) &&
                _world.Controller is { IsDestroyed: false } pc && ReferenceEquals(leg.Controller, pc) &&
                CloudConditions(pawn, pc, leg.Target) is { } cloud && ReferenceEquals(leg.Cloud, cloud) &&
                ReferenceEquals(leg, _cruise))
                result = leg.Step(now, delta);
        }
        catch (Exception error) { _errors.Fault("navigation.cruise", error); }
        if (ReferenceEquals(_cruise, leg) && result is FlightStep.Stop or FlightStep.Near)
        {
            _autoJourney = false;
            StopFlight();
            _camera.TakeOver();
            Say(result == FlightStep.Near ? "flight.near" : "flight.stop");
        }
        return true;
    }

    private BUC_CloudMoveData? CloudConditions(ACharacter pawn, APlayerController pc, NearbyTarget target)
    {
        if (_disposed || !_live || _loading || _teleport != null || !_allowed() || !_reader.Ready ||
            !FThreading.IsInGameThread() || !UGSE_InputFuncLib.IsAppActive() || B1Global.GIsBossRushMode ||
            pawn.IsDestroyed || pawn.IsActorBeingDestroyed() || pc.IsDestroyed ||
            !ReferenceEquals(pc.GetControlledPawn(), pawn) || !RegionReader.CanAct(pc, pawn) ||
            target.MissingItem || target.InteractionMetres is not > 0 ||
            target.Kind is NearbyKind.Enemy or NearbyKind.Animal or NearbyKind.Hazard) return null;
        int level = BGUFuncLibMap.GetCurLevelId(pawn);
        if (!FlightPath.IsCloudMap(level) || !string.Equals(BGUFuncLibMap.GetLevelPathById(level),
                UGameplayStatics.GetCurrentLevelName(pawn, true), StringComparison.OrdinalIgnoreCase) ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_CloudMoveData>(pawn) is not { } cloud ||
            cloud.CloudMoveConfig is not { IsDestroyed: false } config ||
            BGU_DataUtil.GetReadOnlyData<BPC_BattleMainInfoData>(pc) is not { } hud ||
            !hud.GetCloudMoveInfo(out var info)) return null;
        bool mounted = cloud.IsCloudMoveEnabled && pawn.CharacterMovement is { IsDestroyed: false,
            MovementMode: EMovementMode.MOVE_Flying } && pawn.CapsuleComponent is { IsDestroyed: false } capsule &&
            capsule.GetCollisionProfileName() == B1GlobalFNames.FlyingPawn;
        bool controlled = !cloud.bIsAutoCloudMoveEnabled && !cloud.bCloudFall && !cloud.IsGettingOffCloud &&
            !cloud.ForbidEnableCloudMove && cloud.ForbidEnableCloudMoveCount == 0 && cloud.CloudSkillCooldownTime <= 0;
        bool dismount = !info.IsDisabled && !cloud.ForbidDisableCloudMove && cloud.ForbidDisableCloudMoveCount == 0 &&
            config.CloudSkill_GetOff_Walk_Low > 0;
        bool loading = UBGUWCStreamingFuncLib.GetProcessingStreamingLevelNum(pawn) != 0 ||
            UBGUWCStreamingFuncLib.QueryProcessingStreamingLevels(pawn)?.Count != 0;
        return FlightPath.Eligible(level, BGUFuncLibMap.IsSupportMountRide(pawn), mounted, controlled, dismount,
            Combat, loading, _route != null && target.Id == _locked && ReferenceEquals(Targets.Navigation, target)) ? cloud : null;
    }

    private bool QueryFlight(bool engage)
    {
        if (_route == null || Targets.Navigation == null) return Say("flight.target");
        if (!_passagePaused) SuspendGround();
        _cloudVoice = true;
        _flight?.Cancel();
        if (_reader.Labels is not { } text || _world.Pawn is not ACharacter { IsDestroyed: false } pawn ||
            _world.Controller is not { IsDestroyed: false } pc || _route is not { } route) return false;
        try
        {
            if (Targets.Navigation is not { } target || !_world.TryGetActor(target.Id, out var actor) ||
                actor == null || target.InteractionMetres is not double range) return Say("flight.target");
            if (CloudConditions(pawn, pc, target) is not { } cloud) return Say("flight.unknown");
            var query = new NativeWalkQuery(actor, target.Position, range, _errors);
            var result = query.Flight(pawn, cloud, out var clear, mounted: true);
            if (result == null || !_world.TryGetActor(target.Id, out var live) || !ReferenceEquals(actor, live) ||
                !ReferenceEquals(_route, route) || !ReferenceEquals(cloud, CloudConditions(pawn, pc, target)))
                return Say("flight.unknown");
            string report = result.Describe(target.Name, text);
            if (engage)
            {
                if (result.Rise == 0 && clear != null && _world.ReadSelection()?.IsInInteraction() == false &&
                    NativeWalkQuery.InputFilterTime(pawn, out var filter) &&
                    BUS_EventCollectionCS.Get(pawn) is { IsDestroyed: false } events)
                {
                    var leg = new CloudLeg(route, Targets.Scene, target, actor, pawn, pc, events, cloud, result, clear, filter);
                    if (leg.Ready(result))
                    {
                        bool armed = false;
                        _cruise = leg;
                        try
                        {
                            leg.Listen();
                            return armed = Say("flight.start", target.Name);
                        }
                        finally { if (!armed) StopFlight(); }
                    }
                }
                report += text["speech.fieldSeparator"] + text["flight.manual"];
            }
            var ticket = _flight = new SpeechQuery();
            return _reader.Post(session => ticket.Deliver(session, Source, report));
        }
        catch (Exception error)
        {
            _errors.Fault("navigation.flight", error);
            if (engage) StopFlight();
            return Say("flight.unknown");
        }
    }

    internal bool QueryFlight()
    {
        if (_disposed || !_live || _loading || !FThreading.IsInGameThread() || !_allowed()) return false;
        return OnCloud() ? QueryFlight(false) : QueryGroundFlight();
    }

    private bool QueryGroundFlight()
    {
        StopFlight();
        if (_reader.Labels is not { } text || _world.Pawn is not { IsDestroyed: false } pawn ||
            _world.Controller is not { IsDestroyed: false } controller) return false;
        try
        {
            int level = BGUFuncLibMap.GetCurLevelId(pawn);
            if (level <= 0 || !string.Equals(BGUFuncLibMap.GetLevelPathById(level),
                    UGameplayStatics.GetCurrentLevelName(pawn, true), StringComparison.OrdinalIgnoreCase))
                return Say("flight.unknown");
            if (!FlightPath.IsCloudMap(level)) return Say("flight.level");
            if (Targets.Navigation is not { } target || !_world.TryGetActor(target.Id, out var actor) ||
                actor == null || target.Kind is NearbyKind.Enemy or NearbyKind.Animal or NearbyKind.Hazard ||
                target.InteractionMetres is not > 0) return Say("flight.target");
            var route = _route;
            var cloud = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_CloudMoveData>(pawn);
            var hud = BGU_DataUtil.GetReadOnlyData<BPC_BattleMainInfoData>(controller);
            if (cloud == null || hud == null || !hud.GetCloudMoveInfo(out var info) ||
                cloud.CloudMoveConfig is not { IsDestroyed: false } config) return Say("flight.unknown");
            bool stationary = pawn.GetVelocity().Size() <= 20 && pawn.GetPendingMovementInputVector().Size() == 0 &&
                pawn.GetLastMovementInputVector().Size() == 0;
            bool ride = stationary && !info.IsDisabled && !cloud.IsCloudMoveEnabled && !cloud.bIsAutoCloudMoveEnabled &&
                !cloud.IsGettingOffCloud && !cloud.ForbidEnableCloudMove && cloud.ForbidEnableCloudMoveCount == 0 &&
                cloud.CloudSkillCooldownTime <= 0 && config.CloudSkill_Ride_Walk > 0;
            bool dismount = !cloud.ForbidDisableCloudMove && cloud.ForbidDisableCloudMoveCount == 0 &&
                config.CloudSkill_GetOff_Walk_Low > 0;
            if (!FlightPath.Eligible(level, BGUFuncLibMap.IsSupportMountRide(pawn),
                    pawn is ACharacter ch && ch.CharacterMovement?.IsMovingOnGround() == true && RegionReader.CanAct(controller, pawn),
                    ride, dismount, Combat, Streaming(), route != null && target.Id == _locked)) return Say("flight.launch");
            var query = new NativeWalkQuery(actor, target.Position, target.InteractionMetres.Value, _errors);
            var result = query.Flight(pawn, cloud, out _);
            if (result == null || Streaming() || !_world.TryGetActor(target.Id, out var live) ||
                !ReferenceEquals(actor, live) || !ReferenceEquals(_route, route) || Targets.Navigation != target ||
                !ReferenceEquals(controller.GetControlledPawn(), pawn) || !RegionReader.CanAct(controller, pawn))
                return Say("flight.unknown");
            string report = result.Describe(target.Name, text);
            var ticket = _flight = new SpeechQuery();
            return _reader.Post(session => ticket.Deliver(session, Source, report));

            bool Streaming() => UBGUWCStreamingFuncLib.GetProcessingStreamingLevelNum(pawn) != 0 ||
                UBGUWCStreamingFuncLib.QueryProcessingStreamingLevels(pawn)?.Count != 0;
        }
        catch (Exception error)
        {
            _errors.Fault("navigation.flight", error);
            return Say("flight.unknown");
        }
    }
}

internal sealed partial class NativeWalkQuery
{
    // Read-only landing geometry. A destination's origin may be inside its collision or on a
    // different floor. Reuse the interaction ring, sightline, nav projection and footprint checks.
    private bool FlightSeat(Body b, bool mounted, out Pose seat)
    {
        seat = default;
        if (_target == null || _target.IsDestroyed || _target.Hidden ||
            _target.GetVelocity().Size() != 0 || _target.GetLevel() is not { IsDestroyed: false } level ||
            level.GetOutermost() is not { IsDestroyed: false } package) return false;
        if (!ReferenceEquals(b.World.GetOutermost(), package))
        {
            var stream = UGameplayStatics.GetStreamingLevel(b.Player, package.GetFName());
            if (stream == null || stream.IsDestroyed || stream.IsStreamingStatePending() ||
                !stream.IsLevelLoaded() || !stream.IsLevelVisible() || !ReferenceEquals(stream.GetLoadedLevel(), level))
                return false;
        }
        if (mounted) return CloudSeat(b, b.Player.CapsuleComponent.GetWorldLocation(), out seat);
        if (!ReadGoal(b, out _goal) || !Prepare(b)) return false;
        while (_goals.Count != 0)
            if (b.Stand(_goals.Dequeue(), out seat) && InRange(b, seat) && SupportedSeat(b, seat)) return true;
        return false;
    }

    // A flying pawn has no walkable start and no current floor to project. Only the real
    // destination gets a ground projection. Keep the same interaction cone, range and sightline.
    private bool CloudSeat(Body b, FVector start, out Pose seat)
    {
        seat = default;
        if (!ReadGoal(b, out _goal)) return false;
        _sightIgnore.Add(b.Player);
        _sightIgnore.Add(_target!);
        if (!b.Floor(_goal.Anchor, b.Half + b.Step, _sightIgnore, out var basePose)) return false;
        _anchorFloor = basePose.Floor;
        var approach = _goal.Cone < 360 ? _goal.Forward : start - _anchorFloor;
        double angle = Math.Atan2(approach.Y, approach.X);
        double dz = basePose.Centre.Z + b.OriginOffset.Z - _goal.Anchor.Z;
        double ring = Math.Sqrt(Math.Max(0, _goal.Range * _goal.Range - dz * dz)) * .9;
        for (int i = 0; i <= 8; ++i)
        {
            double direction = angle + i * Math.PI / 4;
            var seed = i == 8 ? _anchorFloor : _anchorFloor + new FVector(ring * Math.Cos(direction),
                ring * Math.Sin(direction), 0);
            if (b.Stand(seed, out seat) && InRange(b, seat) && SupportedSeat(b, seat)) return true;
        }
        return false;
    }

    internal FlightPath? Flight(APawn pawn, BUC_CloudMoveData cloud,
        out Func<WorldPoint, WorldPoint, bool>? clearance, bool mounted = false)
    {
        clearance = null;
        if (Body.Read(!mounted) is not { } b || !ReferenceEquals(b.Player, pawn) ||
            UNavigationSystemV1.IsNavigationBeingBuiltOrLocked(b.World) || !mounted && !SupportedSeat(b, b.Start) ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_ABPJumpV2Data>(pawn) is not { } jump ||
            cloud.HeightLimitLandscapeReaderActor is not { IsDestroyed: false } source ||
            !ReferenceEquals(source.World, b.World) || !source.ActorHasTag(B1GlobalFNames.CloudMoveHeightLimit) ||
            source.LandscapeReader is not { IsDestroyed: false } reader || reader.HeightDataElementNum() <= 0 ||
            source.LandscapeProxy is not { IsDestroyed: false } proxy ||
            cloud.CloudMoveConfig is not { IsDestroyed: false } config || !Positive(config.HeightLimitThreshold) ||
            !FlightSeat(b, mounted, out var seat)) return null;
        var start = Metres(b.Player.CapsuleComponent.GetWorldLocation());
        if (!FlightPath.Local(start, Metres(seat.Centre), b.Half / 100d)) return null;
        var flying = B1GlobalFNames.FlyingPawn;
        if (!UBGUFunctionLibCollisionChannel.GetCollisionProfileData(b.Player.CapsuleComponent, flying, out var enabled,
                out _, out var profile) || enabled is not (ECollisionEnabled.QueryOnly or ECollisionEnabled.QueryAndPhysics) ||
            profile == null || profile.Count == 0) return null;
        proxy.GetActorBounds(false, out var centre, out var extent, false);
        if (centre.ContainsNaN() || extent.ContainsNaN() || !(extent.X > 0 && extent.Y > 0)) return null;
        // Cache geometry for this query only. Do not rescan UE actors for every candidate leg.
        var areas = b.World.GetAllActorsOfClassList<BGUAreaBase>();
        var trigger = typeof(BGUAreaBase).Assembly.GetType("b1.BGUCloudMoveTriggerArea");
        if (areas == null || trigger == null) return null;
        var excluded = new List<FlightExclusion>();
        var volumes = new List<BGUAreaBase>();
        foreach (var actor in areas)
        {
            if (actor == null || actor.IsDestroyed || actor.IsActorBeingDestroyed()) return null;
            if (actor is not (BGUCloudMoveRestrictArea or BGUAutoCloudMoveArea or BGUDeadZone) &&
                !trigger.IsInstanceOfType(actor)) continue;
            actor.GetActorBounds(false, out var mid, out var size, false);
            volumes.Add(actor);
            excluded.Add(new FlightExclusion(Metres(mid), Metres(size)));
        }
        double hover = 0;
        if (mounted)
        {
            if (!Positive(config.MinimumHeightRestriction)) return null;
            hover = Math.Max(b.Half, config.MinimumHeightRestriction + 50 - b.Half - b.OriginOffset.Z) / 100d;
        }
        var path = FlightPath.Find(start, Metres(seat.Centre), b.Half / 100d, jump.HeightDividingLine_Mid / 100d,
            Ceiling, Sweep, b.Radius / 100d, hover);
        if (path == null || !StillHere() || !mounted && !Current(b)) return null;
        if (mounted && path.Rise == 0) clearance = Safe;
        return path;

        bool StillHere() => _target is { IsDestroyed: false, Hidden: false } && _target.GetVelocity().Size() == 0 &&
            !UNavigationSystemV1.IsNavigationBeingBuiltOrLocked(b.World) && ReadGoal(b, out var now) && _goal.Matches(now) &&
            InRange(b, seat);

        bool Safe(WorldPoint from, WorldPoint to)
        {
            if (!ReferenceEquals(cloud.HeightLimitLandscapeReaderActor, source) || source.IsDestroyed ||
                !source.ActorHasTag(B1GlobalFNames.CloudMoveHeightLimit) ||
                reader.IsDestroyed || !ReferenceEquals(source.LandscapeReader, reader) || reader.HeightDataElementNum() <= 0 ||
                proxy.IsDestroyed ||
                !ReferenceEquals(source.LandscapeProxy, proxy) || !ReferenceEquals(cloud.CloudMoveConfig, config) ||
                config.IsDestroyed || !Positive(config.MinimumHeightRestriction) || !Positive(config.HeightLimitThreshold) ||
                !(cloud.CurrentPositionHeightLimit > pawn.GetActorLocation().Z + config.HeightLimitThreshold) ||
                Body.Read(false) is not { } live || !ReferenceEquals(live.Player, b.Player) ||
                !ReferenceEquals(live.Controller, b.Controller) || !ReferenceEquals(live.World, b.World) ||
                live.Radius != b.Radius || live.Half != b.Half || live.Step != b.Step || live.MinNormal != b.MinNormal ||
                FVector.Dist(live.OriginOffset, b.OriginOffset) > Drift || !live.CollisionReady() || !StillHere() ||
                !live.Stand(seat.Floor, out var here) || FVector.Dist(here.Centre, seat.Centre) > Drift || !InRange(live, here) ||
                !SupportedSeat(live, here)) return false;
            // Re-read the bounds of the loaded restricted areas before each pulse. A streaming
            // transition, changed scene or destroyed volume cancels this short-lived survey.
            for (int i = 0; i < volumes.Count; i++)
            {
                var area = volumes[i];
                if (area.IsDestroyed || area.IsActorBeingDestroyed() || !ReferenceEquals(area.World, live.World)) return false;
                area.GetActorBounds(false, out var at, out var size, false);
                excluded[i] = new FlightExclusion(Metres(at), Metres(size));
            }
            proxy.GetActorBounds(false, out centre, out extent, false);
            if (centre.ContainsNaN() || extent.ContainsNaN() || !(extent.X > 0 && extent.Y > 0)) return false;
            var landing = Metres(seat.Centre);
            var over = new WorldPoint(landing.X, landing.Y, from.Z);
            double edge = b.Radius / 100d;
            if (!(Ceiling(over) > from.Z && Ceiling(new WorldPoint(over.X - edge, over.Y, over.Z)) > from.Z &&
                Ceiling(new WorldPoint(over.X + edge, over.Y, over.Z)) > from.Z &&
                Ceiling(new WorldPoint(over.X, over.Y - edge, over.Z)) > from.Z &&
                Ceiling(new WorldPoint(over.X, over.Y + edge, over.Z)) > from.Z) ||
                !Sweep(from, to) || !Sweep(over, landing)) return false;
            var a = Native(from);
            var end = Native(to);
            var diff = end - a;
            double length = diff.Size();
            int count = Math.Max(1, (int)Math.Ceiling(length / Math.Min(100, b.Radius * 2)));
            if (count > 24 || FVector.Dist(a, b.Player.CapsuleComponent.GetWorldLocation()) > Drift) return false;
            var side = length > 0 ? new FVector(-diff.Y, diff.X, 0) * (b.Radius / length) : new FVector(b.Radius, 0, 0);
            // No unverified free fall under automated input. Require a walkable footprint and
            // clearance from the game's auto-lift zone throughout the braking corridor.
            for (int i = 0; i <= count; ++i)
            {
                var p = a + diff * ((double)i / count);
                if (!(Ceiling(Metres(p)) > from.Z && Ceiling(Metres(p + side)) > from.Z &&
                      Ceiling(Metres(p - side)) > from.Z) ||
                    !live.Floor(p, 1200 + b.Half, live.Ignore, out var ground) ||
                    !(p.Z + b.OriginOffset.Z - ground.Floor.Z > config.MinimumHeightRestriction + Skin) ||
                    !live.Project(ground.Floor, out _) ||
                    !Sweep(Metres(ground.Centre), Metres(p)) ||
                    !live.Floor(ground.Floor + side, live.Step, live.Ignore, out var left) ||
                    !live.Floor(ground.Floor - side, live.Step, live.Ignore, out var right) ||
                    Math.Abs(ground.Floor.Z - left.Floor.Z) > live.Step ||
                    Math.Abs(ground.Floor.Z - right.Floor.Z) > live.Step) return false;
            }
            return true;
        }


        double? Ceiling(WorldPoint point)
        {
            var pos = Native(point) + b.OriginOffset;
            if (Math.Abs(pos.X - centre.X) + b.Radius > extent.X ||
                Math.Abs(pos.Y - centre.Y) + b.Radius > extent.Y) return null;
            float height = reader.SampleHeightData(pos, ESampleType.Bilinear);
            if (!(height > -float.MaxValue && height < float.MaxValue)) return null;
            return (height - cloud.CloudMoveConfig.HeightLimitThreshold - b.OriginOffset.Z) / 100d;
        }

        static FVector Native(WorldPoint point) => new(point.X * 100, point.Y * 100, point.Z * 100);

        bool Sweep(WorldPoint from, WorldPoint to)
        {
            // Trigger/forbidden volumes can overlap without blocking the FlyingPawn channel.
            foreach (var area in excluded)
                if (!area.Separates(from, to, b.Radius / 100d, b.Half / 100d)) return false;
            var a = Native(from);
            var z = Native(to);
            return !USystemLibrary.CapsuleTraceSingleByProfile(pawn, a, z, b.Radius, b.Half, flying, false,
                       b.Ignore, EDrawDebugTrace.None, out var hit, true, default, default, 0) &&
                   !hit.BlockingHit && !hit.StartPenetrating;
        }
    }
}
