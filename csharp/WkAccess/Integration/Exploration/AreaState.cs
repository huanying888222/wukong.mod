using System;
using System.Collections.Generic;
using WkAccess.Core.Interface;
using WkAccess.Core.Speech;

namespace WkAccess.Core.Exploration;

// MapId identifies the destination level. GroupMapId is the heading in the shrine menu.
public sealed class TravelPoint
{
    public int Id { get; }
    public int MapId { get; }
    public int GroupMapId { get; }
    public string Name { get; }
    public string MapName { get; }
    public string AreaName { get; }

    public TravelPoint(int id, int mapId, int groupMapId, string name, string mapName, string areaName)
    {
        (Id, MapId, GroupMapId) = (id, mapId, groupMapId);
        (Name, MapName, AreaName) = (FocusReader.Plain(name), FocusReader.Plain(mapName), FocusReader.Plain(areaName));
    }
}

public enum CloudState { Hidden, Unknown, Ready, Blocked, CanLand, CannotLand }

/// <summary>Only text and queue validity tokens leave the game thread.</summary>
public sealed class AreaState
{
    private const string LifeSource = "area.life";
    private enum Life { Playing, Dead, Reviving }
    private Life _life;
    private CloudState _cloudState;
    private readonly IReadOnlyDictionary<string, string> _labels;
    private readonly Func<Action<RouteOutput>, bool> _post;
    private readonly Cue _region = new("area.region");
    private readonly Cue _cloud = new("area.cloud");

    public AreaState(IReadOnlyDictionary<string, string> labels, Func<Action<RouteOutput>, bool> post)
        => (_labels, _post) = (labels, post);

    private sealed class Cue
    {
        private readonly string _source;
        private AmbientCue? _current;
        private string _last = "";
        public Cue(string source) => _source = source;

        public void Update(Func<Action<RouteOutput>, bool> post, string next)
        {
            if (next == _last) return;
            _current?.Cancel();
            var cue = new AmbientCue();
            if (post(session =>
            {
                session.Queue.Cancel(_source);
                if (next.Length == 0 || !cue.IsPending || session.Menu.IsOpen) return;
                session.Queue.EnqueueAmbient(_source, next, cue);
            }))
            {
                _last = next;
                _current = cue;
            }
            else _last = "";
        }
    }

    public void Region(string? title, string? subtitle) =>
        _region.Update(_post, title == null && subtitle == null ? "" : FocusReader.Join(title, subtitle));

    public void Cloud(CloudState state)
    {
        if (state == CloudState.Unknown && state == _cloudState) return;
        _cloudState = state;
        string line = state switch
        {
            CloudState.Ready => _labels["area.cloud.ready"],
            CloudState.Blocked => _labels["area.cloud.blocked"],
            CloudState.CanLand => _labels["area.cloud.land"],
            CloudState.CannotLand => _labels["area.cloud.stay"],
            _ => ""
        };
        _cloud.Update(_post, line);
    }

    public bool AwaitingRevival => _life != Life.Playing;

    public void ObserveLife(bool death, bool alive, bool canAct)
    {
        Life next;
        string line;
        if (death && _life != Life.Dead)
        {
            next = Life.Dead;
            line = _labels["area.death"];
        }
        else if (!death && alive && _life == Life.Dead)
        {
            next = Life.Reviving;
            line = _labels["area.revival"];
        }
        else if (!death && alive && canAct && _life == Life.Reviving)
        {
            next = Life.Playing;
            line = _labels["area.control"];
        }
        else return;

        if (_post(session =>
        {
            if (next == Life.Dead) session.Queue.Cancel(LifeSource);
            session.Queue.Enqueue(SpeechPriority.Event, LifeSource, line);
        })) _life = next;
    }

    // Keep one destination on one line, even when its map, area and shrine are all known.
    internal static string Place(IReadOnlyDictionary<string, string> labels, params string?[] fields) =>
        FocusReader.JoinFields(labels["speech.fieldSeparator"], fields);

    // Death can be followed by a loading screen. A new game or the main menu ends that sequence.
    public void Suspend()
    {
        Region(null, null);
        Cloud(CloudState.Hidden);
    }

    public void Clear()
    {
        Suspend();
        _life = Life.Playing;
        _post(session => session.Queue.Cancel(LifeSource));
    }
}
