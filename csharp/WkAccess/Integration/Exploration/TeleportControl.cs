using System;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Speech;

namespace WkAccess.Exploration;

internal sealed partial class ExplorationSession
{
    private const string TeleportSpeech = "exploration.teleport";
    private TeleportSession? _teleport;
    private long _teleportNow = -1;
    private bool _openingTeleport;
    internal bool TeleportActive => _openingTeleport || _teleport != null;
    private bool TeleportNotice(string key, string name = "")
    {
        if (_reader.Labels is not { } labels) return false;
        string words = string.Format(labels["teleport." + key], name);
        return _reader.Post(session =>
        {
            if (!session.Menu.IsOpen) session.Queue.Enqueue(SpeechPriority.Action, TeleportSpeech, words);
        });
    }

    private void Result(string key, string name)
    {
        global::WkAccess.A11y.A11yLog.Info($"[扫描直传] {name} {key}");
        if (_teleport?.Phase == TeleportPhase.Idle) _teleport = null;
        if (key is "arrived" or "position") global::WkAccess.Integration.Journey.Teleported();
        TeleportNotice(key, name);
    }

    private void TeleportStation(StoryRequest entry, NearbyTarget target, AActor actor)
    {
        if (TeleportActive || _teleportNow < 0 || Combat || target.MissingItem ||
            _world.Pawn is not ACharacter player || _world.Controller is not { } controller)
        { TeleportNotice("unverified"); return; }
        _openingTeleport = true;
        try
        {
            StopWalk();
            var game = new TeleportAccess(this, actor, target.Kind, null, player, controller, entry.Station);
            if (game.Offer(target) is not { } offer) { TeleportNotice("unverified"); return; }
            var session = _teleport = new TeleportSession(game, Result);
            if (!session.TeleportStation(offer, _teleportNow) && ReferenceEquals(session,_teleport))
            {
                ClearTeleport();
                TeleportNotice("unverified");
            }
        }
        catch (Exception error) { TeleportError(error); }
        finally { _openingTeleport = false; }
    }

    internal bool TeleportSelected(long now, ScanLockCheck checkLock)
    {
        if (_disposed || !_live || _teleportNow < 0 || now < 0 || !FThreading.IsInGameThread() || TeleportActive)
            return false;
        _openingTeleport = true;
        try
        {
            StopWalk();
            if (Targets.Selected is not { } target) return Say("nearby.empty");
            if (_segments != null || _stationAnchor || _objective != null || _search != null || _direct != null ||
                _journey.Phase != ShrinePhase.Idle || target.MissingItem ||
                !_world.TryGetActor(target.Id, out var actor) || actor == null ||
                _world.Pawn is not ACharacter player || _world.Controller is not { } controller)
                return TeleportNotice("unverified");
            var game = new TeleportAccess(this, actor, target.Kind, null, player, controller);
            var request = game.Offer(target);
            if (request == null || game.Player == null) return TeleportNotice("unverified");
            var session = _teleport = new TeleportSession(game, Result, checkLock);
            if (session.TeleportSelected(request, now) || _teleport == null) return true;
            _teleport = null;
            return TeleportNotice("unverified");
        }
        catch (Exception error) { TeleportError(error); return false; }
        finally { _openingTeleport = false; }
    }

    public void TickTeleport(long now, bool playing)
    {
        _teleportNow = now;
        if (_teleport == null) return;
        try
        {
            _teleport.Tick(now, playing);
        }
        catch (Exception error) { TeleportError(error); }
    }

    private void TeleportError(Exception error)
    {
        bool moved = _teleport?.Phase is TeleportPhase.Landing or TeleportPhase.Facing or TeleportPhase.Returning;
        _errors.Fault("teleport", error);
        ClearTeleport();
        TeleportNotice(moved ? "uncertain" : "unverified");
    }

    public void ClearTeleport()
    {
        var session = _teleport;
        _teleport = null;
        _reader.Post(reader => reader.Queue.Cancel(TeleportSpeech));
        try { session?.Clear(); }
        catch (Exception error) { _errors.Fault("teleport.release", error); }
    }
}
