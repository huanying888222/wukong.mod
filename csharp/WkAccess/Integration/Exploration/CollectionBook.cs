using System;
using System.Collections.Generic;
using System.Linq;
using WkAccess.Core.Input;
using WkAccess.Core.Interface;

namespace WkAccess.Core.Exploration;

/// <summary>Read-only, scoped browsing. Only confirmation on the last page creates a routing request.</summary>
public sealed partial class CollectionBook
{
    private enum Page { Closed, Scope, Category, Chapter, Region, Item, Source, Action }
    private readonly IReadOnlyDictionary<string, string> _text;
    private readonly CollectionCatalog _catalog;
    private readonly bool _hasRoute;
    private readonly int[] _index = new int[(int)Page.Action + 1];
    private readonly List<CollectionItem> _scope = new();
    private CollectionFacts _facts = new();
    private Page _page;
    private CollectionKind[] _kinds = Array.Empty<CollectionKind>();
    private int[] _chapters = Array.Empty<int>();
    private string? _bookmark;
    private (int Chapter, int Map, string Name)[] _regions = Array.Empty<(int, int, string)>();
    private CollectionItem[] _items = Array.Empty<CollectionItem>();
    private CollectionSource[] _sources = Array.Empty<CollectionSource>();
    private CollectionSource? Origin => _sources.Length == 0 ? null : _sources[_index[(int)Page.Source]];
    private StoryStation? Destination => Origin?.Target ?? Selected?.Anchor;
    private int Index { get => _index[(int)_page]; set => _index[(int)_page] = value; }
    private bool Completed => _index[(int)Page.Scope] == 1;
    private CollectionKind Kind => _kinds[_index[(int)Page.Category]];
    private int Chapter => _chapters[_index[(int)Page.Chapter]];
    private (int Chapter, int Map, string Name) Region => _regions[_index[(int)Page.Region]];
    internal CollectionItem? Selected => _items.Length == 0 ? null : _items[_index[(int)Page.Item]];
    public bool Active => _page != Page.Closed;
    internal string? HorizontalHelp => _page == Page.Source && Origin is { } source &&
        _sources.Any(s => s.Target.MapId != source.Target.MapId) ? _text["collect.mapAction"] : null;
    public long Version { get; private set; }
    public CollectionBook(IReadOnlyDictionary<string, string> labels, CollectionCatalog? catalog = null, bool hasRoute = false)
        => (_text, _catalog, _hasRoute) = (labels, catalog ?? CollectionCatalog.Default, hasRoute);

    public void Update(CollectionFacts? facts)
    {
        _facts = facts ?? new CollectionFacts();
        _surveySources.Clear();
        if (facts == null) { Close(); return; }
        if (!Active) return;
        Version++;
        if (_page == Page.Scope) return;
        // Rebuild by identity. Never leave a confirmation armed for a replacement row.
        var previous = _page;
        var kind = Kind;
        int chapter = previous >= Page.Chapter ? Chapter : 0;
        var region = previous >= Page.Region ? Region : default;
        _page = Page.Scope;
        if (!LoadScope()) return;
        _page = Page.Category;
        int category = Array.IndexOf(_kinds, kind);
        if (category < 0) return;
        Index = category;
        if (previous == Page.Category) return;
        Chapters();
        _page = Page.Chapter;
        int slot = Array.IndexOf(_chapters, chapter);
        if (slot < 0) return;
        Index = slot;
        if (previous == Page.Chapter) return;
        Regions();
        _page = Page.Region;
        slot = Array.IndexOf(_regions, region);
        if (slot < 0) return;
        Index = slot;
        if (previous == Page.Region) return;
        Items();
        _page = Page.Item;
    }

    public string Open()
    {
        Close();
        _page = Page.Scope;
        Array.Clear(_index, 0, _index.Length);
        Version++;
        return Line();
    }

    public void Close()
    {
        if (Active) Version++;
        _page = Page.Closed;
        _scope.Clear();
        _bookmark = null;
        _items = Array.Empty<CollectionItem>();
        _sources = Array.Empty<CollectionSource>();
        _regions = Array.Empty<(int, int, string)>();
    }

    private bool LoadScope()
    {
        _scope.Clear();
        _items = Array.Empty<CollectionItem>();
        _sources = Array.Empty<CollectionSource>();
        foreach (var row in _catalog.Items)
            if ((Finished(row) == true) == Completed) _scope.Add(row);
        _kinds = _scope.Select(row => row.Kind).Distinct().OrderBy(kind => kind).ToArray();
        _index[(int)Page.Category] = 0;
        return _kinds.Length != 0;
    }

    private IEnumerable<(int Chapter, int Map, string Name)> Areas(CollectionItem row)
    {
        if (IsDetailed(row) && SurveySources(row) is { Length: > 0 } sources)
        {
            foreach (var source in sources)
            {
                var station = source.Target;
                string name = CollectionEvidence.Maps.TryGetValue(station.MapId, out var map) ? map.Name : source.Region;
                yield return (station.Chapter, station.MapId, name);
            }
        }
        else yield return (row.Chapter, row.Anchor.MapId, row.Region);
    }

    private IEnumerable<CollectionItem> Category => _scope.Where(item => item.Kind == Kind);

    private void Chapters()
    {
        _chapters = Category.SelectMany(Areas).Select(a => a.Chapter).Distinct()
            .OrderBy(c => c == 0 ? int.MaxValue : c).ToArray();
        _index[(int)Page.Chapter] = 0;
    }

    private void Regions()
    {
        _regions = Category.SelectMany(Areas).Where(a => a.Chapter == Chapter).Distinct()
            .OrderBy(a => a.Map).ToArray();
        _index[(int)Page.Region] = 0;
    }

    private IEnumerable<CollectionItem> Range(bool area) =>
        Category.Where(item => Areas(item).Any(a => area ? a == Region : a.Chapter == Chapter));

    private string ChapterName(int chapter) => chapter == 0 ? _text["collect.noChapter"] :
        string.Format(_text["collect.chapter"], chapter);

    private string RegionName()
    {
        var selected = Region;
        string name = string.IsNullOrWhiteSpace(selected.Name) ? _text["collect.noArea"] : selected.Name;
        var same = _regions.Where(r => r.Name == selected.Name).ToArray();
        return same.Length <= 1 ? name : FocusReader.Join(name,
            string.Format(_text["atlas.position"], Array.IndexOf(same, selected) + 1, same.Length));
    }

    private string ItemName(CollectionItem row)
    {
        int number = 0, total = 0;
        foreach (var item in _scope)
        {
            if (row.Kind != item.Kind || row.Name != item.Name) continue;
            ++total;
            if (item.Key == row.Key) number = total;
        }
        return total <= 1 ? row.Name : FocusReader.Join(ChapterName(row.Chapter), row.Name,
            string.Format(_text["atlas.position"], number, total));
    }

    private string Stats(IEnumerable<CollectionItem> list)
    {
        int total = 0, unknown = 0;
        foreach (var row in list)
        {
            ++total;
            if (!Finished(row).HasValue) ++unknown;
        }
        return FocusReader.Join(string.Format(_text["collect.stats"], total),
            unknown == 0 ? null : string.Format(_text["progress.unknown"], unknown));
    }

    private string? CopyStats()
    {
        if (!_facts.HaveBag || !Category.Any(row => row.RequiresCopies)) return null;
        var rows = _catalog.Items.Where(row => row.Kind == Kind && row.RequiresCopies).ToArray();
        return string.Format(_text["collect.copyStats"], rows.Count(row => _facts.Inspect(row).Count > 0),
            rows.Length, rows.Count(row => Finished(row) == true));
    }

    private void Items()
    {
        var items = Range(true);
        if (Kind==CollectionKind.Chest && _facts.Surveyed)
            items=items.OrderBy(i=>_facts.Inspect(i).Done switch {false=>0,null=>1,true=>2})
                .ThenBy(i=>!_facts.Live.ContainsKey(i.Id))
                .ThenBy(i=>_facts.Distance(i.Anchor.MapId,i.Id));
        _items=items.ToArray();
        _index[(int)Page.Item] = Math.Max(0, Array.FindIndex(_items, x => x.Key == _bookmark));
        if (Selected != null) _bookmark = Selected.Key;
    }

    private IReadOnlyList<CollectionSource> Choices(CollectionItem row)
    {
        if (!IsDetailed(row)) return _catalog.Sources(row);
        return SurveySources(row).Where(source => source.Target.Chapter == Chapter &&
            source.Target.MapId == Region.Map).ToArray();
    }

    private bool Opened(CollectionSource source) =>
        source.Item is { Kind: CollectionKind.Chest } chest && _facts.Inspect(chest).Done == true;

    private string SourceLine()
    {
        if (Origin is not { } origin || Selected == null) return _text["collect.empty"];
        if (IsDetailed(Selected)) return SiteLine(origin);
        var target = origin.Target;
        return string.Format(_text["collect.sources.line"], Selected.Name, target.Chapter, origin.Region,
            target.Objective!.Name, _index[(int)Page.Source]+1, _sources.Length);
    }

    private string? StopReason(CollectionItem row)
    {
        if (_facts.MissedArmguard(row)) return _text["collect.armMissed"];
        if (row.Key == "collection:Gear:17009" && _facts.ArmsRewardActivated && _facts.Inspect(row).Done != true)
            return _text["collect.armVerify"];
        if (!_facts.HasPendingDrop(row) || _facts.Inspect(row).Done == true) return null;
        return _text[_facts.CanRetrieveSpirits == true ? "collect.spiritPending" :
            _facts.HasSpiritBottle == false ? "collect.spiritBottle" : "collect.spiritWaiting"];
    }

    private string? Requirement(CollectionItem row, bool details)
    {
        return row.Key switch
        {
            "collection:Spirit:8063" when details => _text["collect.princeOrder"],
            "collection:Spirit:8013" => _text["collect.wightOrder"],
            "collection:Spirit:8036" => _text["collect.captainSpirit"],
            "collection:Gear:17009" => _text["collect.armOrder"],
            _ => null
        };
    }

    private string Describe(CollectionItem? row, bool details)
    {
        if (row == null) return _text["collect.empty"];
        var fact = _facts.Inspect(row);
        bool done = Finished(row) == true;
        if (StopReason(row) is { } reason) return FocusReader.Join(ItemName(row), reason);
        string label=StockLabel(row,ItemName(row),fact);
        var choices=Choices(row);
        string? prompt=null;
        if (choices.Count>0 && IsDetailed(row))
            prompt=string.Format(_text["collect.source.progress"],choices.Count,
                choices.Count(s=>_facts.SourceStatus(s)==true),choices.Count(s=>_facts.SourceStatus(s)==null));
        else if (choices.Count>0 && !done)
            prompt=string.Format(_text["collect.sources.open"],choices.Count);
        string? condition = done ? null : Requirement(row, details);
        if (!details) return FocusReader.Join(label, condition, prompt);
        string hint = _text[row.Kind switch
        {
            CollectionKind.Seed => "collect.seedHint",
            CollectionKind.Spirit => "collect.spiritHint",
            CollectionKind.Chest => "collect.chestHint",
            CollectionKind.Harvest => "collect.harvestHint",
            CollectionKind.Meditation => "collect.med",
            _ => "collect.trial"
        }];
        string? source = null;
        if (IsDetailed(row) && choices.Count>0)
                source=FocusReader.Join(row.Source.Length>0 ? row.Source : null,_text["collect.sources.help"]);
        else if (row.Source.Length > 0)
            source = string.Format(_text[row.Anchor.HasAnchor ? "collect.guide" : "collect.source"],row.Source);
        else if (row.Key=="collection:Wine:2001") source=_text["collect.startWine"];
        else if (!row.Anchor.CanRoute && choices.Count == 0) source = _text["collect.missing"];
        return FocusReader.Join(label, row.Chapter > 0 ? row.Region : null, row.Cap > 0 ? string.Format(_text["collect.cap"], row.Cap) : "",
            hint, row.Key == "collection:Gear:17009" && source != null ? null : condition, source,
            done && !IsDetailed(row) ? _text["collect.finished"] : prompt ??
                _text[row.Anchor.CanRoute ? "collect.rowHelp" : "collect.closed"]);
    }

    internal string Line() => _page switch
    {
        Page.Scope => FocusReader.Join(_text[Completed ? "story.complete" : "story.incomplete"],
            Stats(_catalog.Items.Where(row => (Finished(row) == true) == Completed))),
        Page.Category => FocusReader.Join(_text["collect." + Kind], Stats(Category), CopyStats()),
        Page.Chapter => FocusReader.Join(ChapterName(Chapter), Stats(Range(false))),
        Page.Region => FocusReader.Join(RegionName(), Stats(Range(true))),
        Page.Item => Describe(Selected, false),
        Page.Source => SourceLine(),
        Page.Action => _text["story.action." + Operation],
        _ => ""
    };

    private StoryOperation Operation => (StoryOperation)Index;
    private int Count => _page switch
    {
        Page.Scope => 2,
        Page.Category => _kinds.Length,
        Page.Chapter => _chapters.Length,
        Page.Region => _regions.Length,
        Page.Item => _items.Length,
        Page.Source => _sources.Length,
        Page.Action => (int)StoryOperation.Cancel + (_hasRoute ? 1 : 0),
        _ => 0
    };

    public string? Handle(RouteAction action, out StoryRequest? request)
    {
        request = null;
        if (!Active) return null;
        if (action == RouteAction.Back)
        {
            if (_page == Page.Scope) { Close(); return null; }
            if (_page == Page.Action && Origin == null) _page = Page.Item;
            else _page--;
            if (_page == Page.Item) _sources = Array.Empty<CollectionSource>();
            Version++;
            return Line();
        }
        if (action == RouteAction.Details && _page == Page.Action)
            return _text["story.action." + Operation + ".help"];
        if (action == RouteAction.Details && Origin != null)
            return FocusReader.Join(SourceLine(),Selected!=null && IsDetailed(Selected) ? null :
                _text["collect.sources.help"],Describe(Selected,true));
        if (action == RouteAction.Details)
            return _page == Page.Item ? Describe(Selected, true)
                : _text["collect.scopeHelp"];
        if (_page == Page.Source && action is RouteAction.Left or RouteAction.Right)
        {
            // Skip namesakes within a map. Return to the original item if there is only one map.
            int map = Origin!.Target.MapId;
            for (int n = 0; n < Count; n++)
            {
                Index = (Index + (action == RouteAction.Left ? Count-1 : 1)) % Count;
                if (Origin!.Target.MapId != map) break;
            }
            return Line();
        }
        if (action != RouteAction.Confirm)
        {
            int length = Count;
            if (length == 0) return _text["collect.empty"];
            Index = action switch
            {
                RouteAction.Next => (Index + 1) % length,
                RouteAction.Previous => (Index + length - 1) % length,
                RouteAction.First => 0,
                RouteAction.Last => length - 1,
                _ => Index
            };
            if (_page == Page.Item) _bookmark = Selected?.Key;
            return Line();
        }
        if ((_page is Page.Item or Page.Source or Page.Action) && Selected is { } selected &&
            StopReason(selected) is { } stop) return stop;
        switch (_page)
        {
            case Page.Scope:
                if (_catalog.Items.Count == 0) return _text["collect.none"];
                if (!LoadScope()) return _text["collect.empty"];
                break;
            case Page.Category:
                Chapters();
                break;
            case Page.Chapter:
                Regions();
                break;
            case Page.Region:
                Items();
                break;
            case Page.Item:
                if (Selected == null) return _text["collect.empty"];
                if (!IsDetailed(Selected) && _facts.Inspect(Selected).Done == true) return _text["collect.finished"];
                var options = Choices(Selected);
                if (options.Count != 0)
                {
                    _sources = IsDetailed(Selected) ? options.ToArray() : options.Where(x => !Opened(x)).ToArray();
                    if (_sources.Length == 0) return _text["collect.sources.cleared"];
                    break;
                }
                if (!Selected.Anchor.CanRoute)
                    return Selected.Source.Length > 0 || Selected.Key=="collection:Wine:2001"
                        ? Describe(Selected,true) : _text["collect.closed"];
                break;
            case Page.Source:
                if (Origin == null || Selected == null) return _text["collect.empty"];
                if (IsDetailed(Selected))
                {
                    if (_facts.SourceStatus(Origin)==true) return _text["collect.source.ended"];
                    if (!Origin.Target.CanRoute) return _text["collect.source.missing"];
                    break;
                }
                if (Opened(Origin)) return _text["collect.sources.used"];
                if (_facts.Inspect(Selected).Done == true) return _text["collect.finished"];
                break;
            case Page.Action:
                if (Selected == null || Destination is not { CanRoute:true } destination ||
                    !IsDetailed(Selected) && _facts.Inspect(Selected).Done == true)
                    return _text["collect.closed"];
                if (Origin != null && IsDetailed(Selected) && _facts.SourceStatus(Origin) == true)
                    return _text["collect.source.ended"];
                if (Origin != null && Opened(Origin)) return _text["collect.sources.used"];
                request = new StoryRequest(Operation, destination);
                return null;
        }
        if (_page == Page.Item && _sources.Length == 0) _page = Page.Action;
        else _page++;
        if (_page != Page.Item) Index = 0;
        Version++;
        if (_page == Page.Source) return FocusReader.Join(Line(), _text["collect.sources.help"]);
        return _page == Page.Item && Selected is { Anchor.CanRoute: true } choice && StopReason(choice) == null && Finished(choice) != true
            ? FocusReader.Join(Line(), _text["collect.rowHelp"]) : Line();
    }
}
