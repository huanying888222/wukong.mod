using System;
using System.Collections.Generic;
using System.Linq;
using WkAccess.Core.Input;
using WkAccess.Core.Interface;

namespace WkAccess.Core.Exploration;

public readonly struct StoryProgress
{
    public bool Discovered { get; }
    public bool? Completed { get; }
    public StoryProgress(bool discovered, bool? completed) => (Discovered, Completed) = (discovered, completed);
}

public enum StoryOperation { Query, Walk, AutoWalk, Teleport, Cancel, ViaShrine }

public sealed class StoryRequest
{
    public StoryOperation Operation { get; }
    public StoryStation Station { get; }
    internal StoryRequest(StoryOperation operation, StoryStation station) =>
        (Operation, Station) = (operation, station);
}

/// <summary>Reader-thread story browser. Only an explicit operation emits a request.</summary>
public sealed class StoryBrowser
{
    private enum Page { Closed, Scope, Chapter, Track, Station, Operation }
    private static readonly string[] Tracks = { "main", "side", "collect" };
    // Each physical destination offers the four explicit actions. Cancel is always last.
    private const int Actions = (int)StoryOperation.Cancel;
    private readonly IReadOnlyDictionary<string, string> _labels;
    private readonly StoryCatalog _catalog;
    private readonly bool _hasRoute;
    private readonly Dictionary<string, StoryProgress> _progress = new();
    private HashSet<int>? _meditated;
    private bool _surveyed, _currentTarget;
    private int[] _chapters = Array.Empty<int>(), _tracks = Array.Empty<int>();
    public void UpdateSnapshot(CollectionFacts? facts)
    {
        _surveyed=facts?.Surveyed==true;
        Update(facts?.Story ?? new Dictionary<string,StoryProgress>());
        UpdateMeditation(facts);
    }

    private bool? Completed(StoryStation station) =>
        _progress.TryGetValue(station.Id, out var state) ? state.Completed : null;
    private bool Matches(StoryStation station) => (Completed(station) == true) == (_scope == 1);

    private string Summary(string heading, Page page)
    {
        if (!_surveyed && page != Page.Scope) return heading;
        int count = 0, unknown = 0;
        foreach (var station in _catalog.Stations)
        {
            if (!Matches(station) || page != Page.Scope && station.Chapter != _chapter + 1 ||
                page == Page.Track && station.Track != Track) continue;
            if (!Completed(station).HasValue) ++unknown;
            ++count;
        }
        return FocusReader.Join(heading, string.Format(_labels["story.summary"], count),
            unknown == 0 ? null : string.Format(_labels["progress.unknown"], unknown));
    }

    private void Chapters()
    {
        _chapters = _catalog.Stations.Where(Matches).Select(s => s.Chapter - 1).Distinct().OrderBy(c => c).ToArray();
        if (_chapters.Length != 0 && !_chapters.Contains(_chapter)) _chapter = _chapters[0];
    }

    private void TracksInChapter()
    {
        _tracks = Enumerable.Range(0, Tracks.Length).Where(i => _catalog.Stations.Any(s =>
            s.Chapter == _chapter + 1 && s.Track == Tracks[i] && Matches(s))).ToArray();
        if (_tracks.Length != 0 && !_tracks.Contains(_trackByChapter[_chapter])) _trackByChapter[_chapter] = _tracks[0];
    }

    private readonly List<StoryStation> _subgoals = new();

    public void UpdateMeditation(CollectionFacts? snapshot) =>
        _meditated = snapshot?.HaveProgress == true ? new HashSet<int>(snapshot.Meditated) : null;
    private readonly Dictionary<int, string> _anchors = new();
    private readonly Dictionary<(int scope, int chapter, string track), string> _bookmarks = new();
    private readonly int[] _trackByChapter = new int[6];
    private readonly List<StoryStation> _visible = new();
    private Page _page;
    private int _scope, _chapter, _index, _operation;
    private string Track => Tracks[_trackByChapter[_chapter]];
    private StoryStation? Selected => _visible.Count == 0 ? null : _visible[_index];

    public StoryBrowser(IReadOnlyDictionary<string, string> labels, StoryCatalog? catalog = null, bool hasRoute = false)
        => (_labels, _catalog, _hasRoute) = (labels, catalog ?? StoryCatalog.Default, hasRoute);

    public bool Active => _page != Page.Closed;
    public long Version { get; private set; }

    public string Open()
    {
        _scope = 0;
        _currentTarget = false;
        _visible.Clear();
        return Enter(Page.Scope);
    }

    // Reuse the same action list for the exact destination of a running trip.
    // This may be a single material source or subgoal, not its parent station.
    internal string OpenCurrent(StoryStation station)
    {
        _currentTarget = true;
        _scope = _index = 0;
        _visible.Clear();
        _visible.Add(station);
        return Enter(Page.Operation);
    }

    public void Close()
    {
        if (!Active) return;
        _page = Page.Closed;
        _scope = 0;
        _visible.Clear();
        Version++;
    }

    // A save change revokes every old selection and pending action.
    public void Update(IReadOnlyDictionary<string, StoryProgress>? progress)
    {
        _progress.Clear();
        if (progress == null)
        {
            _meditated = null;
            _surveyed = false;
            _anchors.Clear();
            _chapter = 0;
            Array.Clear(_trackByChapter, 0, _trackByChapter.Length);
            _bookmarks.Clear();
            if (Active) Open();
            return;
        }
        foreach (var pair in progress) _progress[pair.Key] = pair.Value;
        RefreshSelection();
    }

    public void UpdateAnchors(IReadOnlyDictionary<int, string>? anchors)
    {
        _anchors.Clear();
        if (anchors != null)
            foreach (var pair in anchors)
            {
                string name = FocusReader.Plain(pair.Value);
                if (pair.Key > 0 && name.Length != 0) _anchors.Add(pair.Key, name);
            }

    }

    private void RefreshSelection()
    {
        if (_currentTarget || _page is Page.Closed or Page.Scope) return;
        var previous = Selected;
        int chapter = _chapter;
        string track = Track;
        Chapters();
        if (_chapters.Length == 0) { _visible.Clear(); Enter(Page.Scope); return; }
        if (_page == Page.Chapter) return;
        TracksInChapter();
        if (_page == Page.Track) return;
        Refresh();
        if (_chapter != chapter || Track != track || previous?.Id != Selected?.Id)
            Enter(Page.Station); // A replacement row must not inherit an operation.
    }

    private void Refresh()
    {
        _visible.Clear();
        _index = 0;
        _bookmarks.TryGetValue((_scope, _chapter, Track), out string? saved);
        foreach (var station in _catalog.Stations)
        {
            if (station.Chapter != _chapter + 1 || station.Track != Track || !Matches(station)) continue;
            if (station.Id == saved) _index = _visible.Count;
            _visible.Add(station);
        }
        Remember();
    }

    private void Remember()
    {
        if (Selected is StoryStation station) _bookmarks[(_scope, _chapter, Track)] = station.Id;
    }

    private string Enter(Page page)
    {
        _page = page;
        Version++;
        if (page == Page.Chapter) Chapters();
        if (page == Page.Track) TracksInChapter();
        if (page == Page.Station) Refresh();
        _subgoals.Clear();
        if (page == Page.Operation)
        {
            _operation = 0;
            // A resumed route always refers to its exact destination.
            if (!_currentTarget && Selected is { AnchorOnly:false } station &&
                StoryMeditation.Point(station.Id) is > 0 and var point)
                foreach (var item in CollectionCatalog.Default.Items)
                    if (item.Kind==CollectionKind.Meditation && item.Chapter==station.Chapter &&
                        item.Anchor.Objective is { Kind: ObjectiveKind.Meditation } goal &&
                        goal.Accepts(item.Anchor.MapId,point))
                    {
                        _subgoals.Add(item.Anchor);
                        break;
                    }
            if (!_currentTarget && Selected is { AnchorOnly:false } selected)
                _subgoals.AddRange(MapObjective.Additional(selected));
        }
        return Current();
    }

    private string ScopeKey => _scope == 0 ? "story.incomplete" : "story.complete";
    private int CancelIndex => (_subgoals.Count + 1) * Actions;
    private StoryStation? Subgoal => _operation >= Actions && _operation < CancelIndex
        ? _subgoals[_operation / Actions - 1] : null;
    private StoryOperation Operation => _operation == CancelIndex
        ? StoryOperation.Cancel : (StoryOperation)(_operation % Actions);
    private string ActionKey => "story.action." + Operation;
    private bool GuideOnly => Selected is { AnchorOnly:false, Objective:null } station && _catalog.UniqueAnchor(station);

    internal string Current() => _page switch
    {
        Page.Scope => Summary(_labels[ScopeKey],Page.Scope),
        Page.Chapter => Summary(string.Format(_labels["story.chapter"], _chapter + 1),Page.Chapter),
        Page.Track => Summary(_labels["story.track." + Track],Page.Track),
        Page.Station => Selected is StoryStation station ? StationLine(station) :
            _labels["story.empty"],
        Page.Operation when Subgoal is { } goal => string.Format(_labels[
            (goal.Objective?.Kind == ObjectiveKind.Meditation ? "story.meditation." : "story.subgoal.") + Operation], goal.Name),
        Page.Operation when GuideOnly && Operation != StoryOperation.Cancel => _labels["story.guideOnly." + Operation],
        Page.Operation => Operation == StoryOperation.Walk && Selected?.Objective is { } target
            ? string.Format(_labels["story.walkTarget"],target.Name) : _labels[ActionKey],
        _ => ""
    };

    private string StationLine(StoryStation station)
    {
        string name=Brief(station);
        if (!_surveyed || station.AnchorOnly) return name;
        return FocusReader.Join(name, _labels[Status(station)]);
    }

    private string Status(StoryStation station) => Completed(station) switch
    {
        true => "story.complete", false => "story.incomplete", null => "story.unknown"
    };

    private string Brief(StoryStation station)
    {
        // Never reveal a hidden duplicate or the unfiltered route's numbering.
        foreach (var other in _visible)
            if (other != station && other.Name == station.Name)
                return string.Format(_labels["story.duplicate"], _index + 1, station.Name);
        return station.Name;
    }

    private string Details()
    {
        if (_page == Page.Scope) return _labels["story.scopeHelp"];
        if (_page == Page.Chapter) return _labels["story.chapter.help"];
        if (_page == Page.Track) return _labels["story.track.help"];
        if (_page == Page.Operation) return Subgoal != null || GuideOnly ? FocusReader.Join(Current(),_labels[ActionKey + ".help"])
            : _labels[ActionKey + ".help"];
        if (Selected is not StoryStation station) return Current();
        if (station.AnchorOnly) return FocusReader.Join(station.Name, _labels["story.anchorOnly.help"]);
        return FocusReader.Join(Brief(station), station.Details, _labels[Status(station)],
            StoryMeditation.Detail(station, _meditated, _labels),
            _index + 1 < _visible.Count
                ? string.Format(_labels["story.suggested"], _visible[_index + 1].Name) : null,
            station.Objective is { } target ? string.Format(_labels["story.walkTarget"],target.Name) : null,
            _labels[station.CanRoute ? "story.station.help" : "story.noAnchor"]);
    }

    public string? Handle(RouteAction action, out StoryRequest? request)
    {
        request = null;
        if (!Active) return null;
        if (action == RouteAction.Details) return Details();
        if (action == RouteAction.Back)
        {
            if (_page == Page.Scope) { Close(); return null; }
            return Enter(_page - 1);
        }
        if (action == RouteAction.Confirm)
        {
            if (_page == Page.Scope && !_catalog.Stations.Any(Matches)) return _labels["story.empty"];
            if (_page == Page.Station && Selected == null) return Current();
            if (_page != Page.Operation) return Enter(_page + 1);
            var operation = Operation;
            var station = Selected!;
            if (Subgoal is { } subgoal)
            {
                if (subgoal.Objective?.Kind == ObjectiveKind.Meditation &&
                    _meditated?.Contains(StoryMeditation.Point(station.Id))==true)
                    return _labels["story.meditation.done"];
                station=subgoal;
            }
            else if (GuideOnly && operation != StoryOperation.Cancel)
                station = new StoryStation(station, _anchors.TryGetValue(station.ShrineId, out var name)
                    ? name : _labels["story.guideOnly.name"]);
            if (!station.CanRoute && operation != StoryOperation.Cancel)
                return _labels["story.noAnchor"];
            request = new StoryRequest(operation, station);
            _page = Page.Station;
            Version++;
            return null;
        }
        if (action is not (RouteAction.Previous or RouteAction.Next or RouteAction.First or RouteAction.Last))
            return null;

        int Move(int index, int count) => action switch
        {
            RouteAction.First => 0,
            RouteAction.Last => count - 1,
            RouteAction.Previous => (index + count - 1) % count,
            _ => (index + 1) % count
        };
        switch (_page)
        {
            case Page.Scope: _scope = Move(_scope, 2); break;
            case Page.Chapter: _chapter = _chapters[Move(Array.IndexOf(_chapters, _chapter), _chapters.Length)]; break;
            case Page.Track:
                _trackByChapter[_chapter] = _tracks[Move(Array.IndexOf(_tracks, _trackByChapter[_chapter]), _tracks.Length)];
                break;
            case Page.Station when Selected != null:
                _index = Move(_index, _visible.Count);
                Remember();
                break;
            case Page.Operation: _operation = Move(_operation, CancelIndex + (_hasRoute ? 1 : 0)); break;
        }
        return Current();
    }
}
