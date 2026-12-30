using System;
using System.Collections.Generic;
using b1;
using UnrealEngine.Engine;
using UnrealEngine.NavigationSystem;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Runtime;

namespace WkAccess.Exploration;

// The same live collision profile and walkable-floor tests as route planning. Never project
// a failed landing to an arbitrary point on the nearest navigation surface.
internal sealed partial class NativeWalkQuery
{
    private static Body? TeleportBody(bool requireGrounded = true) =>
        FThreading.IsInGameThread() && Body.Read(requireGrounded) is { } b &&
        !UNavigationSystemV1.IsNavigationBeingBuiltOrLocked(b.World) ? b : null;

    private static bool UnsafeFloor(TerrainSite site) => site is
        TerrainSite.Ice or TerrainSite.Lava or TerrainSite.Water or TerrainSite.Marsh or
        TerrainSite.SlidingIce or TerrainSite.SlidingSand or TerrainSite.SlidingSnow;

    private static bool SupportedSeat(Body body, Pose pose)
    {
        if (UnsafeFloor(pose.Site) || !body.Clear(pose.Centre, pose.Centre + Up(Skin)) || !body.Project(pose.Floor, out _))
            return false;
        return SupportedFootprint(body, pose);
    }

    private static bool SupportedFootprint(Body body, Pose pose)
    {
        // Check support just outside the footprint, including both diagonals. The body
        // sweep still includes the interactable or enemy and any other local obstacles.
        double edge = body.Radius * 1.25;
        for (int i = 0; i < 8; ++i)
        {
            double angle = i * Math.PI / 4;
            var seed = pose.Floor + new FVector(edge * Math.Cos(angle), edge * Math.Sin(angle), 0);
            if (!body.Floor(seed, body.Step, body.Ignore, out var foot, true) || UnsafeFloor(foot.Site) ||
                Math.Abs(pose.Floor.Z - foot.Floor.Z) > body.Step) return false;
        }
        return true;
    }

    internal static bool SafeFooting(WorldPoint position, bool occupied)
    {
        // A failed move may leave the pawn airborne. Only the previously saved origin is
        // allowed to be tested without a grounded pawn. It still needs all local floor checks.
        if (!position.Valid || TeleportBody(occupied) is not { } b) return false;
        var centre = new FVector(position.X * 100, position.Y * 100, position.Z * 100) - b.OriginOffset;
        return !centre.ContainsNaN() && (!occupied || FVector.Dist(b.Start.Centre, centre) <= 15) &&
            b.Stand(centre - Up(b.Half), out var pose, true) && FVector.Dist(pose.Centre, centre) <= 10 &&
            b.Clear(centre, centre + Up(Skin)) && SupportedSeat(b, pose);
    }

    internal static bool TryTeleportSeat(AActor actor, NearbyTarget target, RuntimeDiagnostics errors,
        WorldPoint? required, out WorldPoint seat, SurfaceMap? map = null)
    {
        seat = default;
        if (TeleportBody() is not { } b || actor.IsDestroyed || actor.IsActorBeingDestroyed() ||
            !ReferenceEquals(actor.World, b.World) || actor.Hidden) return false;
        bool enemy = target.Kind == NearbyKind.Enemy;
        var query = new NativeWalkQuery(actor, target.Position, target.InteractionMetres ?? 0, errors);
        query._sightIgnore.Add(b.Player);
        query._sightIgnore.Add(actor);
        double radius;
        if (enemy)
        {
            if (actor is not BGUCharacterCS monster || BGUFunctionLibraryCS.BGUIsUnitDead(monster) ||
                !BGUFunctionLibraryCS.BGUIsEnemyTeam(b.Player, monster) ||
                monster.CharacterMovement is not { IsDestroyed: false } movement || !movement.IsMovingOnGround() ||
                monster.CapsuleComponent is not { IsDestroyed: false } capsule || !capsule.IsQueryCollisionEnabled() ||
                !(capsule.GetUpVector().Z > 0.999f) || monster.GetVelocity().ContainsNaN() ||
                monster.GetVelocity().Size() > 1 || !global::WkAccess.A11yMod.TargetVisibility.Clear(b.Player,b.Controller,monster))
                return false;
            float half = capsule.GetScaledCapsuleHalfHeight(), width = capsule.GetScaledCapsuleRadius();
            var anchor = capsule.GetWorldLocation();
            if (!Positive(width) || !Positive(half) || half < width || anchor.ContainsNaN() ||
                !b.Floor(anchor - Up(half), b.Step, query._sightIgnore, out var basePose)) return false;
            query._anchorFloor = basePose.Floor;
            radius = width + b.Radius + 300;
            query._goal = new Goal(anchor, default, radius, 360);
        }
        else
        {
            if (target.Kind is not (NearbyKind.Herb or NearbyKind.Chest or NearbyKind.Npc or
                    NearbyKind.Mechanism or NearbyKind.Meditation or NearbyKind.Pickup or NearbyKind.Shrine) ||
                BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor) is not { } data || data.bIsInteracting ||
                data.CD > 0 || data.InteractConstraint != EInteractConstraint.None ||
                !GameInteractionAccess.CheckNative(b.Player, actor, data) ||
                !query.ReadGoal(b, out query._goal) ||
                !b.Floor(query._goal.Anchor, b.Half + b.Step, query._sightIgnore, out var basePose)) return false;
            query._anchorFloor = basePose.Floor;
            double dz = basePose.Centre.Z + b.OriginOffset.Z - query._goal.Anchor.Z;
            radius = Math.Sqrt(Math.Max(0, query._goal.Range * query._goal.Range - dz * dz)) * .9;
            if (!(radius > b.Radius)) return false;
        }
        var approach = query._goal.Cone < 360 ? query._goal.Forward : b.Start.Floor - query._anchorFloor;
        double start = Math.Atan2(approach.Y, approach.X);
        IEnumerable<FVector> Candidates()
        {
            // The final check must verify that exact landing, never silently switch sides.
            if (required is WorldPoint exact)
            {
                yield return new FVector(exact.X*100 - b.OriginOffset.X, exact.Y*100 - b.OriginOffset.Y, query._anchorFloor.Z);
                yield break;
            }
            for (int i=0; i<8; ++i)
            {
                double angle = start + i * Math.PI / 4;
                yield return query._anchorFloor + new FVector(radius*Math.Cos(angle),radius*Math.Sin(angle),0);
            }
            // Around a wall, door or chest the usable floor may be between the
            // radial samples. Surface points are proposals only, with the same
            // live visibility, distance, footprint and collision checks below.
            if (enemy || map == null) yield break;
            foreach (var p in map.Approaches(BGUFuncLibMap.GetCurLevelId(b.Player),
                Metres(query._anchorFloor),Math.Min(8,query._goal.Range/100),b.Step/100d,Metres(b.Start.Floor),
                Math.Atan2(query._goal.Forward.Y,query._goal.Forward.X),query._goal.Cone/2))
                yield return new FVector(p.X*100,p.Y*100,query._anchorFloor.Z);
        }
        foreach (var seed in Candidates())
        {
            if (!b.Stand(seed, out var pose, true) || Math.Abs(pose.Floor.Z - query._anchorFloor.Z) > b.Step ||
                FVector.Dist(pose.Centre, b.Start.Centre) <= 15) continue;
            if (enemy)
            {
                if (Math.Abs(FVector.Dist2D(pose.Centre, query._goal.Anchor) - radius) > Drift ||
                    !b.NavClear(b.Start.Floor,pose.Floor) ||
                    !b.NavClear(pose.Floor,query._anchorFloor) ||
                    b.Line(pose.Centre, query._goal.Anchor, query._sightIgnore, out var hit) ||
                    hit.BlockingHit || hit.StartPenetrating) continue;
            }
            else if (!query.InRange(b, pose)) continue;
            var proposed = Metres(pose.Centre + b.OriginOffset);
            if (!proposed.Valid || (required.HasValue && proposed.DistanceTo(required.Value) > Drift / 100d) ||
                !SupportedSeat(b, pose)) continue;
            seat = proposed;
            return true;
        }
        return false;
    }
}
