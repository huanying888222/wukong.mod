using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WkAccess.Core.Exploration;
using WkAccess.Core.Input;
using WkAccess.Integration;
using static WkAccess.Checks.GestureChecks;
using static WkAccess.Core.Input.RouteAction;

namespace WkAccess.Checks;

internal static class StoryChecks
{
    private const string Header = "id\tchapter\ttrack\tmap\tshrine\tname\tdetails\n";
    private const string Entry = "route-a\t1\tmain\t11\t31\t渡口\t<Style>听见钟声后再来</>\n";
    private static readonly StoryCatalog Sample = Read(Header + Entry +
        "route-b\t1\tmain\t12\t31\t渡口\t另一处渡口\n" +
        "route-c\t1\tmain\t0\t0\t山道\t先打开山门\n" +
        "side-a\t1\tside\t11\t32\t支路甲\t任务变化前完成\n" +
        "side-b\t1\tside\t11\t33\t支路乙\t需回访\n" +
        "all-a\t1\tcollect\t11\t31\t查漏\t随机掉落\n" +
        "route-d\t2\tmain\t21\t41\t山顶\t登山\n" +
        "route-e\t2\tmain\t21\t42\t山下\t下山\n" +
        "last\t6\tcollect\t61\t0\t最后一站\t其他周目补收");
    private static StoryCatalog Read(string value) => StoryCatalog.Read(new StringReader(value));

    public static void Run()
    {
        CheckCatalog();
        CheckTargets();
        CheckMeditation();
        CheckVisibility();
        CheckAnchors();
        CheckBookmarks();
        CheckOperations();
        CheckStationMenu();
    }

    private static void CheckTargets()
    {
        var catalog = StoryCatalog.Default;
        var rows = catalog.Stations;
        Require(rows.Count == 311 && rows.Count(x => x.Objective != null) == 288 &&
            rows.Where(x => x.Objective == null).All(x => x.Track == "collect") &&
            rows.Count(x => !x.CanRoute) == 6, "unexpected physical goal or missing story encounter");
        MapObjective Goal(string id) => rows.Single(x => x.Id == id).Objective!;
        Require(Goal("c1-side-horse").Accepts(10,"UGuid.HFS.MaMian") &&
            !Goal("c1-side-horse").Accepts(20,"UGuid.HFS.MaMian") &&
            Goal("c3-side-prince").Identity != Goal("c3-side-spear").Identity &&
            Goal("c4-side-arms").Accepts(40,500101) && !Goal("c4-side-mural").Accepts(40,500101) &&
            Goal("c4-side-mural").Accepts(40,500102) &&
            Goal("c3-collect-south").Name == "苦海南岸土地庙", "wrong encounter, phase or shrine");
        var browser = new StoryBrowser(ReaderChecks.Labels);
        string? Do(RouteAction action) => Browse(browser,action);
        browser.Open();
        Do(Confirm); Do(Next); Do(Confirm); Do(Next); Do(Confirm);
        for (int i=0; !Do(Details)!.StartsWith("藏风山凹四颗佛目珠",StringComparison.Ordinal); i++)
        {
            Require(i < 79,"missing eye quest");
            Do(Next);
        }
        var targets = new HashSet<string>();
        for (int i=1; i<=6; i++)
        {
            Do(Confirm);
            for (int step=0; step < (4*(i-1)+1); step++) Do(Next);
            Require(browser.Handle(Confirm,out var command)==null && command?.Operation==StoryOperation.Walk &&
                command.Station.Objective is { Kind:ObjectiveKind.Scene, Level:20 } goal &&
                targets.Add(goal.Identity) && command.Station.MapId == 20 && command.Station.ShrineId == 2011 &&
                command.Station.Id == (i == 1 ? "c2-side-eyes" : $"c2-side-eyes#{i}") &&
                !goal.Accepts(30, goal.Identity), "duplicate, hidden or misrouted eye subgoal");
        }
        Do(Confirm);
        for (int step=0; step<24; ++step) Do(Next);
        Require(Do(Details) == ReaderChecks.Labels["story.action.Query.help"], "accepted unknown subgoal or inactive cancellation");
        browser = new StoryBrowser(ReaderChecks.Labels);
        browser.Open();
        Do(Confirm); Do(Confirm); Do(Last); Do(Confirm); Do(Last);
        Require(Do(Confirm)==ReaderChecks.Labels["story.guideOnly.Query"] &&
            browser.Handle(Confirm,out var query)==null && query?.Station is
                { AnchorOnly:true, Objective:null, ShrineId:1008 }, "checklist claimed a physical destination");
    }

    private static void CheckMeditation()
    {
        var points = CollectionCatalog.Default.Items.Where(x => x.Kind == CollectionKind.Meditation)
            .Select(x => x.Family[0]).ToHashSet();
        var references = StoryCatalog.Default.Stations.Where(x => StoryMeditation.Point(x.Id) > 0).ToArray();
        Require(references.Length == 44 && points.Count == 24 &&
            references.All(x => x.Objective != null) &&
            references.All(x => CollectionCatalog.Default.Items.Count(t =>
                t.Kind==CollectionKind.Meditation && t.Chapter==x.Chapter &&
                t.Anchor.Objective?.Accepts(t.Anchor.MapId,StoryMeditation.Point(x.Id))==true)==1) &&
            points.SetEquals(references.Where(x => x.Track == "collect").Select(x => StoryMeditation.Point(x.Id))) &&
            references.All(x => x.Chapter == StoryMeditation.Point(x.Id) / 1000 &&
                (x.Details.Contains("打坐") || x.Details.Contains("蒲团"))), "unverified meditation link");
        var browser = new StoryBrowser(ReaderChecks.Labels);
        string? Do(RouteAction action) => Browse(browser, action);
        var snapshot = new CollectionFacts { HaveProgress = true };
        snapshot.UnlockedMeditations.Add(1006);
        browser.UpdateMeditation(snapshot);
        browser.Open();
        Do(Confirm); Do(Confirm); Do(Confirm); Do(Next);
        Require(Do(Details)!.Contains("完成状态未知\n本周目尚未领取此处打坐奖励"),
            "historical unlock guessed current award");
        foreach (var op in new[]{StoryOperation.Query,StoryOperation.Walk,StoryOperation.AutoWalk,StoryOperation.Teleport})
        {
            Do(Confirm); Do(Next); Do(Next); Do(Next);
            Require(Do(Next)!.Contains("苍狼林山亭内"),"meditation target label");
            for (int i=0;i<(int)op;i++) Do(Next);
            Require(browser.Handle(Confirm,out var subgoal)==null && subgoal?.Operation==op &&
                subgoal.Station.Id=="collection:Meditation:1006" &&
                subgoal.Station.Objective?.Accepts(10,1006)==true,"wrong meditation subgoal");
        }
        Do(Confirm);Do(Next);Do(Next);Do(Next);Do(Next);
        snapshot.Meditated.Add(1006);
        snapshot.Meditated.Add(5004);
        browser.UpdateMeditation(snapshot);
        snapshot.Meditated.Clear();
        Require(Do(Confirm)==ReaderChecks.Labels["story.meditation.done"],"stale reward navigation");
        Do(Back);
        Require(Do(Details)!.Contains("完成状态未知\n本周目已在此打坐"),
            "meditation guessed station completion or retained mutable facts");
        Do(Back); Do(Last); Do(Confirm); Do(Last);
        Require(Do(Details)!.Contains("本周目本回打坐1/3"), "chapter total leaked other rewards");
        void SelectChecklist()
        {
            string? name = Do(First);
            for (int i = 0; i < StoryCatalog.Default.Stations.Count; i++)
            {
                if (name == "再入轮回前查漏") return;
                name = Do(Next);
            }
            throw new InvalidOperationException("final checklist missing");
        }
        Do(Back); Do(Back); Do(Last); Do(Confirm); Do(Last); Do(Confirm); SelectChecklist();
        Require(Do(Details)!.Contains("本周目打坐2/24"), "final checklist count");
        browser.Update(null);
        Do(Confirm); Do(Last); Do(Confirm); Do(Last); Do(Confirm); SelectChecklist();
        Require(!Do(Details)!.Contains("本周目"), "prior save retained meditation evidence");
    }

    private static void CheckCatalog()
    {
        Require(Sample.Stations.Count == 9 && Sample.Stations[0].Details == "听见钟声后再来" &&
            Sample.Stations[1].MapId == 12 && Sample.Stations[1].ShrineId == 31 &&
            Sample.Stations[8].Chapter == 6 && !Sample.Stations[8].HasAnchor, "station parsing");
        foreach (string invalid in new[]
        {
            "bad header\n" + Entry, Header + Entry + Entry, Header + Entry + "x\t1\tmain",
            Header + Entry.Replace("route-a", "Route_A"), Header + Entry.Replace("main", "other"),
            Header + Entry.Replace("\t1\t", "\t7\t"), Header + Entry.Replace("\t11\t", "\t-1\t"),
            Header + Entry.Replace("\t31\t", "\t?\t"), Header + Entry.Replace("渡口", " ")
        }) Require(Read(invalid).Stations.Count == 0, "invalid catalog exposed a partial route");

        var resource = typeof(StoryCatalog).Assembly.GetManifestResourceNames().Contains("WkAccess.story-21393610.tsv");
        var stations = StoryCatalog.Default.Stations;
        Require(resource && stations.Count > 0, "embedded station catalog missing or rejected");
        foreach (int chapter in Enumerable.Range(1, 6))
        foreach (string track in new[] { "main", "side", "collect" })
            Require(stations.Any(row => row.Chapter == chapter && row.Track == track),
                $"missing route for chapter {chapter}, track {track}");
    }

    private static string? Browse(StoryBrowser browser, RouteAction action)
    {
        string? text = browser.Handle(action, out var request);
        Require(request == null, $"browsing with {action} started an operation");
        return text;
    }

    private static void CheckVisibility()
    {
        var browser = new StoryBrowser(ReaderChecks.Labels, Sample);
        string? Do(RouteAction action) => Browse(browser, action);
        var facts = new Dictionary<string, StoryProgress>
        {
            ["route-a"] = new(false, true),
            ["route-b"] = new(true, null),
            ["route-c"] = new(true, false)
        };
        browser.Update(facts);
        Require(browser.Open().StartsWith("未完成") && Do(Next)!.StartsWith("已完成") &&
            Do(Confirm) == "第1回" && Do(Next) == "第1回" && Do(Confirm) == "主线" && Do(Next) == "主线" &&
            Do(Confirm) == "渡口" && Do(Next) == "渡口" && Do(Details)!.Contains("已完成"),
            "completed story grouped by discovery, or an empty branch remained");
        Do(Back); Do(Back); Do(Back);
        Require(Do(Next)!.StartsWith("未完成") && Do(Confirm) == "第1回" && Do(Confirm) == "主线" &&
            Do(Confirm) == "渡口" && Do(Details)!.Contains("另一处渡口\n完成状态未知") &&
            Do(Next) == "山道" && Do(Details)!.Contains("未完成"), "unfinished story lost unknown or duplicate target");
        Do(Confirm);
        long before = browser.Version;
        facts["route-c"] = new(true, true);
        browser.Update(facts);
        Require(browser.Version > before && Do(Details)!.Contains("另一处渡口") &&
            Do(Confirm) == ReaderChecks.Labels["story.action.Query"], "a replacement station inherited a pending operation");
        browser.Update(null);
        Require(Do(Last)!.StartsWith("已完成") && Do(Confirm) == ReaderChecks.Labels["story.empty"] &&
            Do(Next)!.StartsWith("未完成"), "save change retained completion or hid unverified stations");
    }

    private static void CheckAnchors()
    {
        var labels = ReaderChecks.Labels;
        var browser = new StoryBrowser(labels, Read(Header + Entry));
        var known = new Dictionary<int, string> { [31] = "庙" };
        browser.UpdateAnchors(known);
        browser.Open();
        string? Do(RouteAction action) => Browse(browser, action);
        Do(Confirm); Do(Confirm); Do(Confirm);
        Require(Do(Details)!.Contains("完成状态未知") && Do(Confirm) == labels["story.guideOnly.Query"] &&
            Do(Next) == labels["story.guideOnly.Walk"] && browser.Handle(Confirm, out var request) == null &&
            request?.Station is { Id:"anchor:11:31", AnchorOnly:true, Name:"庙", MapId:11, ShrineId:31 },
            "discovered shrine changed completion or lost its guide-only identity");
        browser = new StoryBrowser(labels, Sample);
        browser.UpdateAnchors(known);
        browser.Open();
        Do(Confirm); Do(Confirm); Do(Confirm);
        Require(Do(Confirm) == labels["story.action.Query"] &&
            browser.Handle(Confirm, out var route) == null && route?.Station is
                { Id:"route-a", AnchorOnly:false, MapId:11, ShrineId:31 },
            "ambiguous shrine replaced the station");
    }

    private static void CheckBookmarks()
    {
        var browser = new StoryBrowser(ReaderChecks.Labels, Sample);
        string? Do(RouteAction action) => Browse(browser, action);
        browser.Open();
        Require(Do(Previous)!.StartsWith("已完成") && Do(Details)!.Contains("剧透") &&
            Do(Confirm) == ReaderChecks.Labels["story.empty"] && Do(Next)!.StartsWith("未完成") &&
            Do(Confirm) == "第1回" && Do(Previous) == "第6回" && Do(Confirm) == "全收集路线" &&
            Do(Confirm) == "最后一站", "empty status opened or missing chapter appeared");
        Do(Back);
        Do(Back);
        Require(Do(Next) == "第1回" && Do(Confirm) == "主线" && Do(Confirm) == "第1站，渡口" &&
            Do(Next) == "第2站，渡口" && Do(Back) == "主线" && Do(Next) == "支线" &&
            Do(Confirm) == "支路甲" && Do(Last) == "支路乙" && Do(Back) == "支线" &&
            Do(Back) == "第1回", "track selection or duplicate labels");
        Require(Do(Next) == "第2回" && Do(Confirm) == "主线" && Do(Confirm) == "山顶" &&
            Do(Previous) == "山下" && Do(Back) == "主线" && Do(Back) == "第2回" &&
            Do(Previous) == "第1回" && Do(Confirm) == "支线" && Do(Confirm) == "支路乙",
            "different chapter replaced the old track's bookmark");
        browser.Close();
        Require(browser.Open().StartsWith("未完成") &&
            Do(Confirm) == "第1回" && Do(Confirm) == "支线" && Do(Previous) == "主线" &&
            Do(Confirm) == "第2站，渡口", "lost chapter, track or station on re-entry");
        browser.Update(null);
        Require(Do(Confirm) == "第1回" && Do(Confirm) == "主线" &&
            Do(Confirm) == "第1站，渡口", "save change carried over an old bookmark");
        Do(Back);
        Do(Back);
        Do(Back);
        Require(Do(Back) == null && !browser.Active && Do(Confirm) == null, "back at top or stale confirm");
    }

    private static void CheckOperations()
    {
        var browser = new StoryBrowser(ReaderChecks.Labels, Sample, hasRoute: true);
        string? Do(RouteAction action) => Browse(browser, action);
        browser.Open();
        Do(Confirm);
        Do(Confirm);
        Do(Confirm);
        Do(Next);
        foreach (var operation in new[] { StoryOperation.Query, StoryOperation.Walk, StoryOperation.AutoWalk, StoryOperation.Teleport, StoryOperation.Cancel })
        {
            Require(Do(Confirm) == ReaderChecks.Labels["story.action.Query"], "station confirm did not open choices");
            for (int step = 0; step < (int)operation; step++) Do(Next);
            Require(Do(Details) == ReaderChecks.Labels["story.action." + operation + ".help"], "operation details");
            long version = browser.Version;
            string? result = browser.Handle(Confirm, out var request);
            Require(result == null && request?.Operation == operation && request.Station.Id == "route-b" &&
                request.Station.MapId == 12 && request.Station.ShrineId == 31 && browser.Version > version,
                $"incorrect request for {operation}");
            Require(Do(Details)!.Contains("完成状态未知"), "browsing or navigation changed completion");
        }
        Require(Do(Last) == "山道" && Do(Details)!.Contains("先打开山门"), "missing position hid details");
        Do(Confirm);
        Do(Next);
        Require(Do(Confirm) == ReaderChecks.Labels["story.noAnchor"], "walk accepted without anchor");
        Do(Next);
        Require(Do(Confirm) == ReaderChecks.Labels["story.noAnchor"] && Do(Back) == "山道",
            "transfer accepted without anchor or replaced station");
    }

    private static void CheckStationMenu()
    {
        var commands = new StationCommands();
        commands.Ready(7);
        object? route = null;
        int localStops = 0;
        StationMenu OpenMenu() => new(commands, null, new CollectionFacts(), () => route, "木桥", () => ++localStops);
        var menu = OpenMenu();
        string Read(RouteAction key)
        {
            var result = menu.Handle(key, out bool closed);
            Require(!closed && !commands.ReplacingRoute && localStops == 0, "browsing modified route");
            return result ?? "";
        }

        var labels = ReaderChecks.Labels;
        string query = labels["story.action.Query"];
        string cancel = labels["story.action.Cancel"];
        string teleport = labels["story.action.Teleport"];
        Require(menu.AtRoot && menu.HorizontalHelp == null && !menu.HasDetails &&
            menu.Current == "剧情站点" && Read(Next) == "收集目录" && Read(Next) == "画卷图说" &&
            Read(Next) == "剧情站点" && Read(Previous) == "画卷图说", "extra F2 root or lost section");
        Read(Confirm); Read(Confirm);
        Require(!menu.CanConfirm && !menu.HasDetails && menu.HorizontalHelp == null, "actions announced over artwork");
        Read(Back); Read(Back);
        Read(Previous);
        Require(Read(Confirm).StartsWith("未完成") && Read(Next).StartsWith("已完成") &&
            Read(Next).StartsWith("未完成"), "unexpected collection status entry");
        Read(Confirm); Read(Confirm); Read(Confirm); Read(Confirm);
        Require(menu.HorizontalHelp == null && menu.HasDetails && menu.CanConfirm,
            "obsolete collection filter or missing details");
        Require(Read(Confirm) == query && Read(Previous) == teleport && Read(Next) == query,
            "idle collection exposes cancellation or land transfer");
        Require(commands.Take(7) == null, "menu browsing sent a command");

        var destination = StoryCatalog.Default.Stations.First(x => x.Id == "c2-side-eyes");
        var source = CollectionCatalog.Default.Sources(CollectionCatalog.Default.Find("collection:Material:1999")!)[1].Target;
        foreach (var station in new[] { destination, source })
        {
            route = new MapJourney(station, "slot1", 0);
            menu = OpenMenu();
            Require(menu.Current.Contains(station.Name) && menu.Current.Contains(query) &&
                Read(Previous) == cancel && Read(Details) == labels["story.action.Cancel.help"] &&
                Read(Back) == "剧情站点", "current target, cancel or back lost on F2 reopen");
            Read(Next); Read(Confirm);
            Read(Confirm); Read(Confirm); Read(Confirm); Read(Confirm);
            Require(Read(Confirm) == query && Read(Previous) == cancel && Read(Previous) == teleport,
                "active collection actions incorrect");
            foreach (var op in new[] { StoryOperation.Query, StoryOperation.Walk, StoryOperation.AutoWalk,
                         StoryOperation.Teleport, StoryOperation.Cancel })
            {
                menu = OpenMenu();
                for (int i = 0; i < (int)op; ++i) Read(Next);
                Require(menu.Handle(Confirm, out bool closed) == null && closed &&
                    commands.Take(7) is { } request && request.Operation == op &&
                    ReferenceEquals(station, request.Station), "reopened action lost exact target " + op);
            }
        }

        menu = OpenMenu();
        Read(Previous);
        route = new object();
        Require(menu.Handle(Confirm, out bool changed) == labels["story.changed"] && changed &&
            commands.Take(7) == null && localStops == 0, "stale cancel affected replacement");
        menu = OpenMenu();
        Require(menu.Current.Contains("木桥") && menu.Current.Contains(cancel) && Read(Back) == "剧情站点",
            "local navigation acquired an unrelated station");
        menu = OpenMenu();
        Require(menu.Handle(Confirm, out bool done) == labels["route.cancel"] && done && localStops == 1,
            "no local cancel");
        menu = OpenMenu();
        commands.Ready(8);
        menu.Handle(Confirm, out bool stale);
        Require(stale && localStops == 1 && commands.Take(8) == null, "old scene modified a new route");
    }
}
