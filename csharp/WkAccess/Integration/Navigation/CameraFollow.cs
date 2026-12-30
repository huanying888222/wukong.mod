using System;

namespace WkAccess.Core.Navigation;

/// <summary>Automatic replanning never overrides a player's camera takeover.</summary>
public sealed class CameraFollow
{
    private object? _route;
    private bool _takenOver, _turning;

    public bool Current(object route) => _route != null && ReferenceEquals(route, _route);
    public bool TakenOver => _takenOver;
    public bool CombatPaused { get; private set; }

    // Ground steering produces processed camera input too. Only physical input
    // (or the explicit camera hotkey handler) can take this route away from it.
    internal static bool PhysicalTurn(float mouseX, float mouseY, float rightX, float rightY) =>
        mouseX != 0 || mouseY != 0 || !(Math.Abs(rightX) < .35f && Math.Abs(rightY) < .35f);

    // Flight does not feed the ground yaw controller and uses the stricter guard.
    public static bool ManualInput(float mouseX, float mouseY, float rightX, float rightY,
        float turn, float look, float? previousTimer, float timer) =>
        PhysicalTurn(mouseX, mouseY, rightX, rightY) ||
        turn != 0 || look != 0 || (previousTimer is float previous && timer < previous);

    public void Begin(object route)
    {
        if (Current(route)) return;
        Reset();
        _route = route;
    }

    public void Reset()
    {
        Suspend();
        _takenOver = false;
        CombatPaused = false;
        _route = null;
    }

    public void TakeOver()
    {
        Suspend();
        _takenOver = true;
    }

    public void Suspend() => _turning = false;

    public bool SetCombat(object route, bool active)
    {
        if (!Current(route) || CombatPaused == active) return false;
        Suspend();
        CombatPaused = active;
        return true;
    }

    // A deliberate refresh can release a previous manual takeover on this route only.
    // Combat, native camera restrictions and an unverified path still block a turn.
    public bool Refresh(object route, bool enabled)
    {
        if (!enabled || !Current(route)) return false;
        Suspend();
        _takenOver = false;
        return true;
    }

    // Signed degrees for one native yaw input, including the +/-180 degree seam.
    public double? Tick(object route, WorldPoint player, WorldPoint? verifiedNext, double cameraYaw,
        double controlYaw, double seconds, bool enabled, bool allowed, bool manual)
    {
        if (!Current(route) || CombatPaused) return null;
        if (manual) { TakeOver(); return null; }
        if (!allowed || !WorldPoint.Finite(cameraYaw) || !WorldPoint.Finite(controlYaw) ||
            verifiedNext is not WorldPoint next || player.BearingTo(next, 0) is not double target ||
            !(seconds > 0 && seconds <= 0.25))
        {
            Suspend();
            return null;
        }
        if (!enabled || _takenOver) { _turning = false; return null; }
        double delta = Wrap(target - controlYaw);
        // Separate enter/exit bands and cap long frames. No turn command is queued for later.
        if (Math.Abs(delta) <= (_turning ? 0.6 : 2.0)) { _turning = false; return null; }
        _turning = true;
        double dt = Math.Min(seconds, 0.05);
        return Math.Sign(delta) * Math.Min(240 * dt, Math.Abs(delta));
    }

    private static double Wrap(double degrees) => ((degrees % 360 + 540) % 360) - 180;
}
