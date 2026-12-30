using WkAccess.Core.Exploration;
using WkAccess.Core.Input;

namespace WkAccess.Integration;

internal sealed class StationMenu
{
    enum Page { Main, Story, Collection, Paintings, Paragraphs, CurrentTarget }
    static readonly int[] Paintings = { 10, 20, 30, 40, 50, 60, 62 };
    static readonly string[] Sections = { "剧情站点", "收集目录", "画卷图说" };
    readonly StationCommands _commands;
    readonly object? _visit;
    readonly StoryBrowser _story;
    readonly CollectionBook _book;
    readonly Func<object?> _currentRoute;
    readonly object? _route;
    readonly Action _cancelLocal;
    int _section, _painting, _paragraph;
    string[] _lines = Array.Empty<string>();
    Page _page;
    internal string Current { get; private set; } = Sections[0];
    internal string? HorizontalHelp => _page == Page.Collection ? _book.HorizontalHelp : null;
    internal bool HasDetails => _page is Page.Story or Page.Collection or Page.CurrentTarget;
    internal bool CanConfirm => _page != Page.Paragraphs;
    internal bool AtRoot => _page == Page.Main;

    internal StationMenu(StationCommands commands, IReadOnlyDictionary<int, string>? discovered,
        CollectionFacts? snapshot, Func<object?> currentRoute, string? localName, Action cancelLocal)
    {
        _commands = commands;
        _visit = commands.Visit;
        _currentRoute = currentRoute;
        _route = currentRoute();
        _cancelLocal = cancelLocal;
        var labels = Catalog.Labels;
        _story = new StoryBrowser(labels, hasRoute: _route != null);
        _story.UpdateAnchors(discovered);
        _story.UpdateSnapshot(snapshot);
        _book = new CollectionBook(labels, hasRoute: _route != null);
        _book.Update(snapshot);
        if (_route == null) return;
        _page = Page.CurrentTarget;
        var destination = (_route as MapJourney)?.Station;
        var action = destination == null ? labels["story.action.Cancel"] : _story.OpenCurrent(destination);
        var name = destination?.Name ?? localName;
        Current = string.IsNullOrWhiteSpace(name) ? action : string.Format(labels["story.currentTarget"], name, action);
    }

    static int Move(int index, int count, RouteAction action) => action switch
    {
        RouteAction.Previous => (index + count - 1) % count,
        RouteAction.Next => (index + 1) % count,
        RouteAction.First => 0,
        RouteAction.Last => count - 1,
        _ => index
    };

    internal string? Handle(RouteAction key, out bool close)
    {
        close = false;
        if (!ReferenceEquals(_visit, _commands.Visit)) { close = true; return "场景已变化，请重新打开"; }
        if (!ReferenceEquals(_route, _currentRoute())) { close = true; return Catalog.Labels["story.changed"]; }
        string Painting() => Catalog.Labels["painting.choice." + Paintings[_painting]];
        if (_page == Page.CurrentTarget)
        {
            if (key == RouteAction.Back)
            {
                _story.Close();
                _page = Page.Main;
                return Current = Sections[_section];
            }
            // A scan has no catalog identity. Never substitute a namesake station for it.
            if (!_story.Active)
            {
                if (key == RouteAction.Details) return Catalog.Labels["story.action.Cancel.help"];
                if (key != RouteAction.Confirm) return Current;
                _cancelLocal();
                close = true;
                return Catalog.Labels["route.cancel"];
            }
        }
        if (_page == Page.Main)
        {
            if (key == RouteAction.Back) { close = true; return "已关闭剧情与收集"; }
            _section = Move(_section, Sections.Length, key);
            if (key != RouteAction.Confirm) return Current = Sections[_section];
            switch (_section)
            {
                case 0: _page = Page.Story; return Current = _story.Open();
                case 1: _page = Page.Collection; return Current = _book.Open();
                default: _page = Page.Paintings; return Current = Painting();
            }
        }
        if (_page is Page.Paintings or Page.Paragraphs)
        {
            if (key == RouteAction.Back)
            {
                if (_page == Page.Paragraphs) { _page = Page.Paintings; return Current = Painting(); }
                _page = Page.Main;
                return Current = Sections[_section];
            }
            if (_page == Page.Paintings)
            {
                _painting = Move(_painting, Paintings.Length, key);
                if (key != RouteAction.Confirm) return Current = Painting();
                _lines = Catalog.Labels["painting.chapter." + Paintings[_painting]].Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                if (_lines.Length == 0) return Current;
                _paragraph = 0;
                _page = Page.Paragraphs;
            }
            _paragraph = Move(_paragraph, _lines.Length, key);
            return Current = _lines[_paragraph];
        }
        StoryRequest? request;
        var text = _page == Page.Collection ? _book.Handle(key, out request) : _story.Handle(key, out request);
        if (request != null)
        {
            close = _commands.Post(_visit, request);
            return close ? null : "目标状态已变化，请重新打开";
        }
        if (!_story.Active && !_book.Active) { _page = Page.Main; return Current = Sections[_section]; }
        return Current = text ?? Current;
    }
}
