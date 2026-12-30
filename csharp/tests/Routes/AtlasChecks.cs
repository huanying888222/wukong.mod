using System;
using System.Collections.Generic;
using WkAccess.Core.Exploration;
using WkAccess.Core.Speech;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class AtlasChecks
{
    private sealed class Monitor
    {
        private readonly Queue<Action<RouteOutput>> _pending = new();
        private readonly RouteOutput _session = new();
        public readonly AtlasState Map;
        public Monitor() => Map = new AtlasState(ReaderChecks.Labels, job => { _pending.Enqueue(job); return true; });
        public string? Read()
        {
            while (_pending.Count > 0) _pending.Dequeue()(_session);
            return Output.Take(_session, SpeechPriority.Action);
        }
    }

    public static void Region()
    {
        var m = new Monitor();
        var open = new AtlasFrame(1, "甲图", "东区", "北区", true);
        var fog = new AtlasFrame(1, "甲图", "东区", "北区", false);
        Require(!m.Map.Update(open) && m.Read() == null, "new map automatically repeated native title");
        m.Map.Update(open,true);
        Require(m.Read() == "甲图；玩家；东区；光标；北区", "player and cursor positions mixed");
        m.Map.Update(fog);
        Require(m.Read() == "区域未公开", "undisclosed area leaked");
        m.Map.Update(fog);
        Require(m.Read() == null, "unchanged map repeated");
        m.Map.Update(fog,true);
        Require(m.Read() == "甲图；玩家；东区；区域未公开", "explicit area repeat ignored");
        m.Map.Clear();
        Require(m.Read() == null && !m.Map.Update(open) && m.Read() == null, "stale map heard on exit");
    }

    public static void Markers()
    {
        var m = new Monitor();
        var commands = new StationCommands();
        commands.Ready(4);
        var visit = commands.Visit;
        var point = new TravelPoint(33, 8, 4, "山门", "甲图", "西区");
        AtlasFrame Frame(AtlasSymbol type, int id, bool shown, string label) => new(1, "甲图", "东区", "北区",
            true, new AtlasMarker(type, id, shown, label, point));
        var shrine = Frame(AtlasSymbol.Shrine, 33, true, "山门");
        m.Map.Update(shrine,true);
        Require(m.Read()!.EndsWith("土地庙；西区；山门") && commands.Take(4) == null, "missing shrine group or implicit navigation");
        m.Map.Update(Frame(AtlasSymbol.Npc, 45, false, "内部名"));
        Require(m.Read()!.EndsWith("人物标记"), "internal name read");
        m.Map.Update(Frame(AtlasSymbol.Other, 9, true, "入口"));
        Require(m.Read()!.EndsWith("地图标记；入口"), "public label lost");
        m.Map.Update(Frame(AtlasSymbol.Other, 10, true, " "));
        Require(m.Read()!.EndsWith("地图标记"), "blank name reused");
        m.Map.Navigate(Frame(AtlasSymbol.Pin, 4, false, ""), commands, visit);
        Require(m.Read()!.Contains("平面位置") && commands.Take(4) == null, "pin became a world coordinate");
        m.Map.Navigate(Frame(AtlasSymbol.Shrine, 34, true, "山门"), commands, visit);
        Require(m.Read()!.Contains("无法核实") && commands.Take(4) == null, "same-name shrine took a different ID");
        m.Map.Navigate(shrine, commands, visit);
        Require(m.Read()!.Contains("核实步行路线"), "walk request reported arrival");
        m.Map.Update(Frame(AtlasSymbol.Npc, 8, false, ""));
        Require(m.Read()=="人物标记","map marker not updated");
        m.Map.Clear();
        Require(commands.Take(4) is { Operation: StoryOperation.Walk, Station: { MapId: 8, ShrineId: 33 } } &&
            commands.Take(4) == null, "cursor movement changed, duplicated or cancelled the explicit walk");
        commands.Ready(5);
        m.Map.Navigate(shrine, commands, visit);
        Require(m.Read()!.Contains("无法核实") && commands.Take(5) == null, "stale visit crossed scene");
    }

    public static void Pins()
    {
        var m = new Monitor();
        string Show(int[]? ids, AtlasMode mode = AtlasMode.Browse, int index = -1, int? pin = null, int sprite = 1,
            int[]? displayed = null, bool repeat = false)
        {
            m.Map.Update(new AtlasFrame(sprite, "甲图", "", "北区", true,
                pin.HasValue ? new AtlasMarker(AtlasSymbol.Pin, pin.Value, false, "") : null, mode, index, ids, displayed), repeat);
            return m.Read() ?? "";
        }
        var first = new[] { 3, 4 };
        var three = new[] { 3, 4, 7 };
        Require(Show(first, repeat:true).EndsWith("2个图钉"), "initial pins reported as edits");
        Require(Show(first, AtlasMode.BrowsePins, 0, 3).EndsWith("浏览图钉；1/2"), "first pin index");
        Require(Show(first, AtlasMode.BrowsePins, 1, 4).EndsWith("2/2"), "pin position did not advance");
        Require(Show(first, AtlasMode.BrowsePins, 0, 4).EndsWith("浏览图钉"),
            "a stale focus ID was announced at a different pin's position");
        Require(Show(first, AtlasMode.PlacePin, 1, 9999999).Contains("放置图钉；第2种"), "type selector or ghost pin");
        string cancelled = Show(first);
        Require(cancelled.StartsWith("地图浏览") && !cancelled.Contains("已添加"), "cancel reported as add");
        Show(first, AtlasMode.PlacePin);
        Require(Show(three).StartsWith("已添加图钉") && Show(three) == "", "add not tied to one native result");
        Require(Show(first).StartsWith("已删除图钉") && Show(first) == "", "failed or repeated remove");
        Require(!Show(new[] { 1, 2, 8 }).Contains("已添加"), "replaced set treated as a single addition");
        Require(!Show(new[] { 1, 2, 8, 9 }, sprite: 2).Contains("已添加"), "map switch reported as edit");
        Require(!Show(new[] { 1, 1 }).Contains("个图钉") && !Show(null).Contains("已删除"), "invalid data became empty");
        Show(new[] { 3 });
        string duplicate = Show(first, displayed: new[] { 3, 3 });
        Require(!duplicate.Contains("已添加") && !duplicate.Contains("个图钉"),
            "duplicate displayed pins confirmed a missing saved symbol");
        Require(!Show(first, displayed: new[] { 3 }).Contains("个图钉") &&
            !Show(first, displayed: new[] { 3, 6 }).Contains("个图钉"), "partial or wrong pin set confirmed");
        Require(Show(first, AtlasMode.BrowsePins, 0, 4, displayed: new[] { 4, 3 }).EndsWith("1/2"),
            "displayed pin order was replaced by saved order");
        Require(Show(three, displayed: new[] { 7, 4, 3 }).StartsWith("已添加图钉") &&
            Show(first, displayed: new[] { 4, 3 }).StartsWith("已删除图钉"), "valid reordered pin edits lost");
    }
}
