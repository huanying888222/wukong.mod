using System;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

public enum TeleportSource { Locked, Story, Collection, Selected }
public enum TeleportLoad { Failed, Pending, Ready }
public enum TeleportPhase { Idle, Confirm, Loading, Landing, Facing, Returning }
public delegate bool ScanLockCheck(bool beforeMove);

/// <summary>One immutable destination. A changed selection always requires a new player request.</summary>
public sealed class TeleportOffer
{
    public readonly TeleportSource Source;
    public readonly NearbyId Target;
    public readonly int Map;
    public readonly string Name, Area;
    public readonly WorldPoint Position, Landing;
    public readonly bool Permitted;

    public TeleportOffer(TeleportSource source, NearbyId target, int map, string name, string area,
        WorldPoint position, WorldPoint landing, bool permitted)
    {
        (Source, Target, Map, Name, Area) = (source, target, map, name, area);
        (Position, Landing, Permitted) = (position, landing, permitted);
    }
}

public interface ITeleportAccess
{
    long Scene { get; }
    int Map { get; }
    bool Free { get; }
    bool MovementIdle { get; }
    WorldPoint? Player { get; }
    bool SameTarget(TeleportOffer request);
    bool SafeLanding(TeleportOffer request);
    bool Standing(WorldPoint position);
    bool SafeReturn(WorldPoint origin);
    TeleportLoad Begin(TeleportOffer request);
    TeleportLoad Check();
    void Release();
    WorldPoint? Move(WorldPoint destination);
    void Refresh();
    bool Face(TeleportOffer request);
    bool Facing(TeleportOffer request);
}

/// <summary>Game thread only. Advancing time can expire an offer, never certify a load or a landing.</summary>
public sealed class TeleportSession
{
    private readonly ITeleportAccess _game;
    private readonly Action<string, string> _notice;
    private readonly ScanLockCheck? _checkLock;
    private TeleportOffer? _request;
    private WorldPoint _origin;
    private WorldPoint? _afterMove;
    private long _deadline;
    private bool _leased;
    public TeleportPhase Phase { get; private set; }
    public TeleportOffer? Pending => Phase == TeleportPhase.Confirm ? _request : null;

    public TeleportSession(ITeleportAccess game, Action<string, string> notice, ScanLockCheck? checkLock = null) =>
        (_game, _notice, _checkLock) = (game, notice, checkLock);

    // Only scan transfers depend on a live lock. After movement the landing and
    // automatic return checks must still run even if the original lock disappears.
    private bool Authorized(TeleportOffer request, bool beforeMove = false) =>
        request.Source != TeleportSource.Selected || _checkLock?.Invoke(beforeMove) == true;

    private bool SameScene(TeleportOffer request) => request.Map == _game.Map && request.Target.Scene == _game.Scene;
    private bool Current(TeleportOffer request) =>
        SameScene(request) && _game.Free && _game.SameTarget(request) && _game.Player is { Valid: true };

    private bool Valid(TeleportOffer request, long now) =>
        Phase == TeleportPhase.Idle && now >= 0 && request.Permitted && request.Map > 0 &&
        request.Target.Scene > 0 && request.Target.Generation > 0 && !string.IsNullOrWhiteSpace(request.Target.Key) &&
        !string.IsNullOrWhiteSpace(request.Name) && !string.IsNullOrWhiteSpace(request.Area) &&
        request.Position.Valid && request.Landing.Valid && Current(request) && _game.SafeLanding(request);

    // A scan shortcut cannot submit a station or a locked-route offer.
    public bool TeleportSelected(TeleportOffer request, long now)
    {
        if (request.Source != TeleportSource.Selected || !Valid(request, now) || !Authorized(request)) return false;
        _request = request;
        return Begin(request, now);
    }

    // Only an explicit F2 action can create a live story or collection offer.
    public bool TeleportStation(TeleportOffer request, long now)
    {
        if (request.Source is not (TeleportSource.Story or TeleportSource.Collection) || !Valid(request, now)) return false;
        _request = request;
        return Begin(request, now);
    }

    public bool Ask(TeleportOffer request, long now)
    {
        if (request.Source is not (TeleportSource.Locked or TeleportSource.Story or TeleportSource.Collection) ||
            !Valid(request, now)) return false;
        _request = request;
        _deadline = now + 30000;
        Phase = TeleportPhase.Confirm;
        return true;
    }

    public bool Confirm(TeleportOffer request, long now)
    {
        if (Phase != TeleportPhase.Confirm || !ReferenceEquals(request, _request)) return false;
        if (now < 0 || now >= _deadline || !Current(request) || !_game.SafeLanding(request))
        {
            End("changed");
            return false;
        }
        return Begin(request, now);
    }

    private bool Begin(TeleportOffer request, long now)
    {
        Phase = TeleportPhase.Loading;
        _deadline = now + 8000;
        _leased = true;
        var state = _game.Begin(request);
        if (state == TeleportLoad.Failed) { End("failed"); return false; }
        if (state == TeleportLoad.Pending) _notice("loading", request.Name);
        // Always cross a game-frame boundary, even when the destination was already resident.
        return true;
    }

    public void Tick(long now, bool canControl)
    {
        if (_request is not { } request) return;
        if (!SameScene(request))
        {
            End(Phase is TeleportPhase.Confirm or TeleportPhase.Loading ? "changed" : "uncertain");
            return;
        }
        if (Phase is TeleportPhase.Confirm or TeleportPhase.Loading)
        {
            if (!canControl || !_game.Free || now < 0 || !Authorized(request) || !_game.SameTarget(request))
            { End("changed"); return; }
            if (now >= _deadline) { End(Phase == TeleportPhase.Confirm ? "cancelled" : "failed"); return; }
            if (Phase == TeleportPhase.Confirm) return;
            if (request.Source != TeleportSource.Locked && !_game.MovementIdle) { End("changed"); return; }
            var state = _game.Check();
            if (state == TeleportLoad.Pending) return;
            if (state != TeleportLoad.Ready) { End("failed"); return; }
            if (!Current(request) || !_game.SafeLanding(request) ||
                _game.Player is not { Valid: true } origin || !_game.Standing(origin) ||
                !Authorized(request, beforeMove: true))
            {
                End("changed");
                return;
            }
            _origin = origin;
            Phase = TeleportPhase.Landing;
            _deadline = now + 750;
            _afterMove = _game.Move(request.Landing);
            if (!_game.MovementIdle) _afterMove = null;
            _game.Refresh();
            return;
        }

        if (_game.Player is not { Valid: true } actual) { End("uncertain"); return; }
        if (Phase is TeleportPhase.Landing or TeleportPhase.Facing)
        {
            // Watch the player's movement even during the one-shot camera check.
            // A manual input or lateral excursion permanently revokes automatic recovery.
            if (_afterMove is not { Valid: true } start || !_game.MovementIdle ||
                actual.HorizontalTo(start) > .15)
                _afterMove = null;
            else if (actual.Z < Math.Min(start.Z,request.Landing.Z) - .15)
            {
                // Already falling below the verified seat. Waiting out a camera or
                // landing timeout would let the player fall farther before recovery.
                if (canControl && _game.Free) ReturnToOrigin(now);
                else End("uncertain");
                return;
            }
        }
        if (Phase == TeleportPhase.Facing)
        {
            if (actual.DistanceTo(request.Landing) > .15) { End("uncertain"); return; }
            bool canCheck = canControl && _game.Free && _game.SameTarget(request);
            bool aligned = canCheck && _game.Facing(request);
            if (canCheck && !aligned && now < _deadline) return;
            // Recheck footing once before reporting the result. Camera verification alone
            // never proves the landing or authorizes a second move.
            if (!_game.Standing(request.Landing)) End("uncertain");
            else End(aligned ? "arrived" : "position");
            return;
        }
        if (Phase == TeleportPhase.Returning)
        {
            if (actual.DistanceTo(_origin) <= .15 && _game.Standing(_origin)) End("returned");
            else if (now >= _deadline || !canControl) End("uncertain");
            return;
        }
        if (actual.DistanceTo(request.Landing) <= .15 && _game.Standing(request.Landing))
        {
            if (_afterMove.HasValue && canControl && _game.Free && _game.SameTarget(request) && _game.Face(request))
            {
                Phase = TeleportPhase.Facing;
                _deadline = now + 300;
            }
            else End("position");
            return;
        }
        if (actual.DistanceTo(_origin) <= .15 && _game.Standing(_origin)) { End("unmoved"); return; }
        if (!canControl || !_game.Free) { End("uncertain"); return; }
        if (now < _deadline) return;
        ReturnToOrigin(now);
    }

    private void ReturnToOrigin(long now)
    {
        if (!_afterMove.HasValue || !_game.SafeReturn(_origin)) { End("uncertain"); return; }
        Phase = TeleportPhase.Returning;
        _deadline = now + 750;
        _game.Move(_origin);
        _game.Refresh();
    }

    public bool Cancel()
    {
        if (Phase is not (TeleportPhase.Confirm or TeleportPhase.Loading)) return false;
        End("cancelled");
        return true;
    }

    private void End(string key)
    {
        string name = _request?.Name ?? "";
        Clear();
        _notice(key, name);
    }

    public void Clear()
    {
        _request = null;
        _afterMove = null;
        Phase = TeleportPhase.Idle;
        if (!_leased) return;
        _leased = false;
        _game.Release();
    }
}
