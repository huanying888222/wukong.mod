using System;
using b1;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;

namespace WkAccess.Exploration;

internal sealed partial class NativeWalkQuery
{
    private sealed partial class Body
    {
        public JumpArc JumpModel()
        {
            if (BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_ABPJumpV2Data>(Player) is not { } jump ||
                jump.bInJump || !_movement.IsMovingOnGround()) return default;
            return new JumpArc(_movement.JumpZVelocity/100d,-_movement.GetGravityZ()/100d,
                _movement.GetMaxSpeed()/100d,Radius/100d);
        }

        public bool CanCross(Pose from,FVector seed,out Pose landing)
        {
            landing=default;
            var arc=JumpModel();
            if (!arc.Usable || !Stand(from.Floor,out var takeoff,true) ||
                !Stand(seed,out landing,true) || !SupportedSeat(this,takeoff) || !SupportedSeat(this,landing) ||
                FVector.Dist(from.Floor,takeoff.Floor)>Drift) return false;
            var a=Metres(takeoff.Centre);
            var b=Metres(landing.Centre);
            if (!arc.Flight(a,b,out double time)) return false;
            // Sweep the complete capsule through the arc. Also test the chord error
            // at the apex so a thin overhead obstacle cannot be skipped.
            double samples=Math.Ceiling((a.DistanceTo(b)+2*arc.Rise)/(arc.Radius*.5));
            if (!(samples>=1 && samples<=160)) return false;
            var last=takeoff.Centre;
            // A downhill jump spends longer in the air. For a parabolic arc, the
            // maximum vertical error per chord is g * (time/samples)^2 / 8.
            var pad=Up((-_movement.GetGravityZ())*time*time/(8*samples*samples));
            for (int i=1;i<=samples;i++)
            {
                var p=arc.At(a,b,time,i/samples);
                var next=new FVector(p.X*100,p.Y*100,p.Z*100);
                if (!p.Valid || !Clear(last,next) || !Clear(last+pad,next+pad)) return false;
                last=next;
            }
            return FVector.Dist(last,landing.Centre)<=Drift;
        }
    }

    // Arrival after a jump is always re-observed. Never press jump or hold movement
    // across a manual passage. The approach and actual takeoff use the same checks.
    internal static bool CheckJump(WorldPoint next)
    {
        if (!next.Valid || !FThreading.IsInGameThread()) return false;
        try
        {
            if (Body.Read() is not { } body || !body.Player.CanJump()) return false;
            var goal=new FVector(next.X*100,next.Y*100,next.Z*100);
            return body.CanCross(body.Start,goal,out var end) && FVector.Dist(end.Floor,goal)<=Drift;
        }
        catch(Exception) { return false; }
    }
}
