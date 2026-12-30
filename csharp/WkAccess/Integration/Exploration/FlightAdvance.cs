using System;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

public enum FlightStep { Stop, Coast, Pulse, Near }

// BGU_CloudMoveMode builds next frame's direction from the current axes; releasing the
// axes does not retract that frame. Reserve both frames, input filtering, then braking.
public sealed class FlightAdvance
{
    private readonly FlightPath _path;
    private long _last, _progress;
    private double _best;
    private WorldPoint _previous;
    private bool _started;

    public FlightAdvance(FlightPath path) => (_path, _best) = (path, path.Across);

    // All distances, speeds and acceleration are in metres, timestamps in ms.
    public FlightStep Next(long now, double dt, WorldPoint here, WorldPoint velocity, double maxSpeed,
        double acceleration, double braking, double radius, double filter, double yaw, bool authorized,
        Func<WorldPoint, WorldPoint, bool> clear, out float forward, out float right)
    {
        forward = right = 0;
        if (!authorized || _path.Rise != 0 || !here.Valid || !velocity.Valid || !WorldPoint.Finite(yaw) ||
            !(dt > 0 && dt <= .05 && maxSpeed > 0 && acceleration > 0 && braking > 0 && radius > 0 &&
                filter >= 0 && filter <= 1) || !WorldPoint.Finite(maxSpeed + acceleration + braking + radius) ||
            Math.Abs(here.Z - _path.Start.Z) > .10 || Math.Abs(velocity.Z) > .05 ||
            _started && (now <= _last || now - _last > 60)) return FlightStep.Stop;
        if (!_started && here.DistanceTo(_path.Start) > .1 ||
            _started && here.DistanceTo(_previous) > maxSpeed * Math.Max(dt, (now - _last) / 1000d) + .1)
            return FlightStep.Stop;
        var end = new WorldPoint(_path.End.X, _path.End.Y, here.Z);
        double dx = end.X - here.X, dy = end.Y - here.Y;
        double remaining = here.HorizontalTo(end);
        double speed = Math.Sqrt(velocity.X * velocity.X + velocity.Y * velocity.Y);
        double along = (end.X - _path.Start.X) / _path.Across, side = (end.Y - _path.Start.Y) / _path.Across;
        if (!(remaining <= _best + .12 && speed <= maxSpeed) || dx * along + dy * side < 0 ||
            Math.Abs(dx * side - dy * along) > .1 ||
            speed > .05 && velocity.X * dx + velocity.Y * dy < .995 * speed * remaining)
            return FlightStep.Stop;
        if (!_started || remaining < _best - .05)
        {
            _progress = now;
            _best = remaining;
        }
        else if (now - _progress > 1500) return FlightStep.Stop;
        _started = true;
        _last = now;
        _previous = here;
        if (remaining == 0 && speed > .05) return FlightStep.Stop;
        if (remaining <= Math.Max(1, radius * 2) && speed <= .05)
            return clear(here, end) ? FlightStep.Near : FlightStep.Stop;
        double lag = 2 * Math.Max(dt, .033) + filter;
        double peak = Math.Min(maxSpeed, speed + acceleration * lag);
        double distance = peak * lag + peak * peak / (2 * braking) + radius;
        if (!(distance > 0 && distance <= 12)) return FlightStep.Stop;
        // The native mover also tests an obstacle ray of length speed (one second).
        // Do not pulse if its low ray could hit a surface and inject upward movement.
        double projected = Math.Min(Math.Max(distance, speed), remaining);
        var ahead = new WorldPoint(here.X + dx * projected / remaining, here.Y + dy * projected / remaining, here.Z);
        if (!clear(here, ahead)) return FlightStep.Stop;
        if (distance >= remaining) return speed > .05 ? FlightStep.Coast : FlightStep.Stop;
        if (speed >= 3 || speed >= remaining) return FlightStep.Coast;
        double relative = here.BearingTo(end, yaw)!.Value * Math.PI / 180;
        forward = (float)(.25 * Math.Cos(relative));
        right = (float)(.25 * Math.Sin(relative));
        return FlightStep.Pulse;
    }
}
