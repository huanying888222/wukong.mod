using System;
using System.Collections.Generic;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;

namespace WkAccess.Exploration;

internal sealed partial class NativeWalkQuery
{
    private sealed partial class Body
    {
        // Used only for an unnamed character profile. This list is local to the
        // current game-thread read and already reflects the live capsule responses.
        internal List<EObjectTypeQuery> TerrainChannels => _blockers;
    }

    // Passive edge alerts are observations, never authorizations to walk. The
    // movement component already supplied the support under the current pawn.
    // No instance or hit survives the frame that inspected that support.
    private sealed class AmbientProbe
    {
        private readonly ACharacter _player;
        private readonly UCapsuleComponent _capsule;
        private readonly FName _profile;
        private readonly List<EObjectTypeQuery>? _channels;
        private readonly List<AActor> _ignore;
        private readonly float _radius, _half, _step;

        private AmbientProbe(ACharacter player, UCapsuleComponent capsule, float step, FName profile,
            List<EObjectTypeQuery>? channels, List<AActor> ignore)
        {
            _player = player;
            _capsule = capsule;
            _profile = profile;
            _channels = channels;
            _ignore = ignore;
            _radius = capsule.GetScaledCapsuleRadius();
            _half = capsule.GetScaledCapsuleHalfHeight();
            _step = step;
        }

        public static AmbientProbe? Create(ACharacter player, UCapsuleComponent capsule, float step)
        {
            var profile = capsule.GetCollisionProfileName();
            if (profile != FName.None)
                return new AmbientProbe(player, capsule, step, profile, null, new List<AActor>(1) { player });
            if (Body.Read(requireGrounded: false) is not { } body || !ReferenceEquals(body.Player, player)) return null;
            return new AmbientProbe(player, capsule, step, profile, body.TerrainChannels, body.Ignore);
        }

        // An overlap, a missing hit component, or a preset that disagrees with the
        // character's current response is unknown, never evidence of empty space.
        public bool? Line(FVector start, FVector end, out FHitResult hit)
        {
            bool found = _channels == null
                ? USystemLibrary.LineTraceSingleByProfile(_player, start, end, _profile, false, _ignore,
                    EDrawDebugTrace.None, out hit, true, default, default, 0)
                : USystemLibrary.LineTraceSingleForObjects(_player, start, end, _channels, false, _ignore,
                    EDrawDebugTrace.None, out hit, true, default, default, 0);
            if (hit.StartPenetrating || found != hit.BlockingHit) return null;
            if (!found) return false;
            if (!(hit.Time >= 0 && hit.Time <= 1) ||
                hit.Component.Value is not UPrimitiveComponent { IsDestroyed: false } part ||
                _capsule.GetCollisionResponseToChannel(part.GetCollisionObjectType()) != ECollisionResponseType.ECR_Block ||
                part.GetCollisionResponseToChannel(_capsule.GetCollisionObjectType()) != ECollisionResponseType.ECR_Block)
                return null;
            return true;
        }

        private bool Clear(FVector start, FVector end)
        {
            FHitResult hit;
            bool found = _channels == null
                ? USystemLibrary.CapsuleTraceSingleByProfile(_player, start, end, _radius, _half, _profile, false,
                    _ignore, EDrawDebugTrace.None, out hit, true, default, default, 0)
                : USystemLibrary.CapsuleTraceSingleForObjects(_player, start, end, _radius, _half, _channels, false,
                    _ignore, EDrawDebugTrace.None, out hit, true, default, default, 0);
            return !found && !hit.BlockingHit && !hit.StartPenetrating;
        }

        private bool Measure(FVector seed, out double? depth)
        {
            depth = null;
            bool? contact = Line(seed + Up(_step), seed - Up(1200), out var hit);
            if (contact != true) return contact == false;
            double dz = seed.Z - hit.ImpactPoint.Z;
            if (!(hit.ImpactNormal.Z > 0 && dz >= 0 && dz <= 1200)) return false;
            depth = dz / 100;
            return true;
        }

        public AheadReading Edge(FVector centre, FVector ground, FVector velocity, double speed)
        {
            if (!Positive(_radius) || !Positive(_half) || _half < _radius || !Positive(_step) ||
                !(_capsule.GetUpVector().Z > .999f)) return default;
            double stride = Math.Min(40, Math.Min(_radius, _step));
            var delta = new FVector(velocity.X / speed * stride, velocity.Y / speed * stride, 0);
            var previous = new FVector(centre.X, centre.Y, ground.Z);
            for (int i = 1; i <= 5; i++)
            {
                var seed = previous + delta;
                bool? contact = Line(seed + Up(_step), seed - Up(_step), out var hit);
                if (!contact.HasValue) return default;
                if (contact.Value)
                {
                    if (!(hit.ImpactNormal.Z > 0 && Math.Abs(hit.ImpactPoint.Z - seed.Z) <= _step))
                        return default;
                    previous = new FVector(seed.X, seed.Y, hit.ImpactPoint.Z);
                    continue;
                }
                // Only a possible edge pays for a profile sanity check at the known
                // contact, a wall sweep and two independent depth measurements.
                if (Line(ground + Up(_step), ground - Up(_step), out var foot) != true ||
                    !(Math.Abs(foot.ImpactPoint.Z - ground.Z) <= Drift) ||
                    !Clear(centre, centre + delta * (i + 1) + Up(previous.Z - ground.Z)) ||
                    !Measure(seed, out var first) || !Measure(seed + delta, out var second)) return default;
                return AheadReading.EdgeAt(Metres(seed), i * stride / 100, _step / 100d,
                    _half / 100d, first, second, true);
            }
            // A short ray cannot establish safe passage. Only report positive
            // danger evidence to the passive alert channel.
            return default;
        }
    }

    // Active queries look in the actor's facing direction. Automatic notices follow actual
    // planar velocity instead, including walking backwards. Neither uses the camera direction.
    internal static AheadReading ProbeAhead(APawn pawn, bool moving)
    {
        if (!FThreading.IsInGameThread() || pawn.IsDestroyed || pawn.IsActorBeingDestroyed()) return default;
        var vector = moving ? pawn.GetVelocity() : pawn.GetActorForwardVector();
        double length = Math.Sqrt(vector.X * vector.X + vector.Y * vector.Y);
        // Avoid any ground trace or channel lookup while the player is stationary.
        if (vector.ContainsNaN() || !(length > (moving ? 15 : .01)) || double.IsInfinity(length) ||
            Body.Read() is not { } body || !ReferenceEquals(pawn, body.Player)) return default;
        double stride = Math.Min(40, Math.Min(body.Radius, body.Step));
        var delta = new FVector(vector.X / length * stride, vector.Y / length * stride, 0);
        var previous = body.Start;
        const int samples = 5;
        for (int i = 1; i <= samples; ++i)
        {
            var seed = previous.Floor + delta;
            if (body.TryStep(previous, seed, out var next))
            {
                previous = next;
                continue;
            }
            // A wall between the body and either sample rules out a forward drop warning.
            if (!body.Clear(previous.Centre, previous.Centre + delta * 2) ||
                !Measure(seed, out var first) || !Measure(seed + delta, out var second)) return default;
            return AheadReading.EdgeAt(Metres(seed), i * stride / 100, body.Step / 100d, body.Half / 100d,
                first, second, true);
        }
        return AheadReading.Profile(samples * stride / 100, (previous.Floor.Z - body.Start.Floor.Z) / 100d, Drift / 100d);

        bool Measure(FVector seed, out double? depth)
        {
            depth = null;
            if (!body.Line(seed + Up(body.Step), seed - Up(1200), body.Ignore, out var hit))
                return !hit.BlockingHit && !hit.StartPenetrating;
            if (!hit.BlockingHit || hit.StartPenetrating || !(hit.ImpactNormal.Z > 0)) return false;
            double dz = seed.Z - hit.ImpactPoint.Z;
            if (!(dz >= 0 && dz <= 1200)) return false;
            depth = dz / 100;
            return true;
        }
    }
}

internal sealed partial class ExplorationSession
{
    public bool QueryAhead() => !_disposed && _live && FThreading.IsInGameThread() && _allowed() &&
        _terrain.QueryAhead();
}
