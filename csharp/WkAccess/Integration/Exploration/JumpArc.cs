using System;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

// A short, released jump. No assumption of locked-target boosts, held jump,
// attacks, transformations or a second jump. All inputs in metres and seconds.
internal readonly struct JumpArc
{
    private readonly double _up,_gravity,_speed;
    internal readonly double Radius;
    public JumpArc(double up,double gravity,double speed,double radius) =>
        (_up,_gravity,_speed,Radius)=(up,gravity,speed,radius);
    public bool Usable => _up>0 && _gravity>0 && _speed>0 && Radius>0 &&
        WorldPoint.Finite(_up+_gravity+_speed+Radius+FlatDistance) && FlatDistance>2*Radius;
    public double FlatDistance => 2*_speed*_up/_gravity;
    public double Rise => _up*_up/(2*_gravity);

    public bool Flight(WorldPoint from,WorldPoint to,out double seconds)
    {
        seconds=0;
        if (!Usable || !from.Valid || !to.Valid) return false;
        double dz=to.Z-from.Z;
        if (dz>Rise*.8 || dz < -Math.Min(1,Rise)) return false;
        seconds=(_up+Math.Sqrt(_up*_up-2*_gravity*dz))/_gravity;
        double d=from.HorizontalTo(to);
        return seconds>0 && d>2*Radius && d<=_speed*seconds*.95 && d>=_speed*seconds*.45;
    }

    public WorldPoint At(WorldPoint from,WorldPoint to,double seconds,double fraction)
    {
        double t=seconds*fraction;
        return new WorldPoint(from.X+(to.X-from.X)*fraction,from.Y+(to.Y-from.Y)*fraction,
            from.Z+_up*t-_gravity*t*t*.5);
    }
}
