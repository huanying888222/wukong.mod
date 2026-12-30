using System;
using System.Collections.Generic;
using b1;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;

namespace WkAccess.Exploration;

internal sealed partial class NativeWalkQuery
{
    // The weak component is resolved on this frame only. Callers separately establish
    // whether this is a walkable contact or an overhead hit.
    internal static TerrainSite TerrainMesh(FHitResult hit)
    {
        if (!FThreading.IsInGameThread() || !hit.BlockingHit || hit.StartPenetrating ||
            hit.Component.Value is not UStaticMeshComponent { IsDestroyed: false } component ||
            component.StaticMesh is not { IsDestroyed: false } mesh) return TerrainSite.None;
        return TerrainEvidence.Mesh(mesh.GetPathName());
    }

    internal static TerrainSite TerrainMaterial(APawn pawn)
    {
        if (!FThreading.IsInGameThread() || pawn is not ACharacter { IsDestroyed: false } player ||
            player.CharacterMovement is not { IsDestroyed: false } movement || !movement.IsMovingOnGround() ||
            player.CapsuleComponent is not { IsDestroyed: false } capsule) return TerrainSite.None;
        return Material(player, capsule, movement.MaxStepHeight, Metres(capsule.GetWorldLocation()));
    }

    private static TerrainSite Material(ACharacter pawn, UCapsuleComponent capsule, double step, WorldPoint centre)
    {
        if (BGU_DataUtil.GetReadOnlyData<BUC_MovementData>(pawn) is not { } data ||
            !data.CanUseSurfaceTypeFromMovementComp() ||
            !TerrainEvidence.IsContact(Metres(data.CurFloorHitPoint), centre, capsule.GetScaledCapsuleRadius() / 100d,
                capsule.GetScaledCapsuleHalfHeight() / 100d, step / 100d))
            return TerrainSite.None;
        // BUS_GlideMoveComp consumes ResultSurfaceType after the surface-volume
        // override. Only accept a result associated with this movement contact.
        var environment = BGU_DataUtil.GetReadOnlyData<BUC_EnvironmentInteractionMgrData>(pawn);
        if (environment?.bNearGround == true &&
            FVector.Dist(environment.SurfaceHitPoint, data.CurFloorHitPoint) <= Drift)
        {
            var effective = TerrainEvidence.Material(WorldTargetReaderData.Value(environment, "ResultSurfaceType")?.ToString());
            if (effective != TerrainSite.None) return effective;
        }
        return TerrainEvidence.Material(WorldTargetReaderData.Value(data, "CurSurfaceType")?.ToString());
    }

    // Reuse the current movement result. A stale pre-jump contact, or a support still
    // referring to the previous side of a teleport, cannot describe this position.
    internal static WorldPoint? InspectFloor(APawn pawn, out TerrainSite site, out TerrainSite material,
        out TerrainSite grade, bool requested = false) =>
        InspectContact(pawn, true, false, out site, out material, out grade, out _, requested);

    internal static WorldPoint? InspectContact(APawn pawn, bool terrain, bool probe,
        out TerrainSite site, out TerrainSite material, out TerrainSite grade,
        out AheadReading ahead, bool requested = false)
    {
        site = material = grade = TerrainSite.None;
        ahead = default;
        if (!FThreading.IsInGameThread() || pawn is not ACharacter { IsDestroyed: false } player ||
            player.CharacterMovement is not { IsDestroyed: false } movement || !movement.IsMovingOnGround() ||
            player.CapsuleComponent is not { IsDestroyed: false } capsule || !capsule.IsQueryCollisionEnabled())
            return null;
        var centre = capsule.GetWorldLocation();
        if (centre.ContainsNaN()) return null;
        var result = movement.CurrentFloor;
        if (requested) movement.FindFloor(centre, out result);
        var hit = result.HitResult;
        if (!result.BlockingHit || !result.WalkableFloor || !hit.BlockingHit || hit.StartPenetrating ||
            !movement.IsWalkable(hit)) return null;
        var ground = new FVector(hit.ImpactPoint.X, hit.ImpactPoint.Y, hit.ImpactPoint.Z);
        if (!TerrainEvidence.IsContact(Metres(ground), Metres(centre), capsule.GetScaledCapsuleRadius() / 100d,
            capsule.GetScaledCapsuleHalfHeight() / 100d, movement.MaxStepHeight / 100d)) return null;

        AmbientProbe? rays = null;
        if (probe)
        {
            var velocity = pawn.GetVelocity();
            double speed = velocity.Size2D();
            if (!velocity.ContainsNaN() && speed > 15 && !double.IsInfinity(speed) &&
                (rays = AmbientProbe.Create(player, capsule, movement.MaxStepHeight)) != null)
                ahead = rays.Edge(centre, ground, velocity, speed);
        }
        if (!terrain) return Metres(ground);
        material = Material(player, capsule, movement.MaxStepHeight, Metres(centre));
        grade = TerrainEvidence.Incline(hit.ImpactNormal.Z);
        site = TerrainMesh(hit);
        if (TerrainEvidence.OnBridge(site)) return Metres(ground);

        // Preserve the detailed, multi-contact cover query on explicit requests.
        // Ordinary terrain announcements only need the first blocking roof.
        FHitResult roof = default;
        bool covered = requested
            ? Body.Read(requireGrounded: false) is { } body && ReferenceEquals(player, body.Player) &&
                Cover(body, centre, out roof) == true
            : (rays ?? AmbientProbe.Create(player, capsule, movement.MaxStepHeight)) is { } trace &&
                trace.Line(centre, centre + Up(1600), out roof) == true;
        if (covered)
        {
            // A bridge must be the first blocking structure directly above the
            // player. An ordinary roof or nearby bridge must not imply a crossing.
            var overhead = TerrainMesh(roof);
            site = TerrainEvidence.WithOverhead(site, overhead);
            bool inside = site == TerrainSite.CaveFloor || overhead == TerrainSite.PavilionBase;
            site = TerrainEvidence.Structure(site, inside);
        }
        return Metres(ground);
    }

    private static bool? Cover(Body body, FVector point, out FHitResult roof)
    {
        bool found = body.Line(point, point + Up(1600), body.Ignore, out roof);
        if (roof.StartPenetrating || found != roof.BlockingHit) return null;
        return found;
    }

    // No navigation, movement or interaction is issued. Each call samples two headings
    // with at most six supported steps each. No native object survives the frame.
    internal static bool SurveyAround(APawn pawn, TerrainSurvey survey, IReadOnlyDictionary<string, string> text,
        int level, int region)
    {
        if (!FThreading.IsInGameThread() || Body.Read() is not { } body ||
            !ReferenceEquals(pawn, body.Player) ||
            !survey.Current(Metres(body.Start.Floor))) return false;
        double stride = Math.Min(40, Math.Min(body.Radius, body.Step));
        if (!(stride >= 10)) return false;
        if (survey.Read == 0 && region > 0)
            TerrainEvidence.CheckLandmarks(level, region, survey, text, point =>
            {
                var seed = new FVector(point.X * 100, point.Y * 100, point.Z * 100);
                return body.Floor(seed, body.Step, body.Ignore, out var pose) &&
                    Math.Abs(pose.Floor.Z - seed.Z) <= 35 &&
                    !body.Line(body.Start.Centre, pose.Centre, body.Ignore, out var hit) &&
                    !hit.StartPenetrating && !hit.BlockingHit;
            });
        var current = TerrainMesh(body.Player.CharacterMovement.CurrentFloor.HitResult);
        bool covered = Cover(body, body.Start.Centre, out _) == true;
        for (int sector = 0; sector < 2 && !survey.Done; ++sector)
        {
            var previous = body.Start;
            double angle = survey.Bearing * Math.PI / 180;
            var delta = new FVector(stride * Math.Cos(angle), stride * Math.Sin(angle), 0);
            var road = TerrainRoad.Unknown;
            for (int sample = 0; sample < 6; ++sample)
            {
                var seed = previous.Floor + delta;
                if (!body.TrySafeStep(previous, seed, out var next, survey: true))
                {
                    road = !body.Clear(previous.Centre, previous.Centre + delta) &&
                        !body.Clear(previous.Centre + Up(body.Step), previous.Centre + Up(body.Step) + delta)
                        ? TerrainRoad.Blocked : TerrainRoad.Gap;
                    break;
                }
                previous = next;
                if (next.Site != TerrainSite.None && next.Site != current)
                    survey.Landmark(text["terrain.landmark." + next.Site], Metres(next.Floor));
            }
            if (road != TerrainRoad.Unknown) { survey.Add(road); continue; }
            double rise = previous.Floor.Z - body.Start.Floor.Z;
            road = Math.Abs(rise) <= Drift ? TerrainRoad.Level : rise > 0 ? TerrainRoad.Rising : TerrainRoad.Falling;
            survey.Add(road, covered && Cover(body, previous.Centre, out _) == false);
        }
        return true;
    }
}
