using System;
using System.Collections.Generic;
using System.IO;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Speech;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class TerrainChecks
{
    public static void Run()
    {
        var text = ReaderChecks.Labels;
        var bridge = WorldPoint.FromCentimetres(-47001.348, -32727.521, 1359.8);
        var below = new WorldPoint(bridge.X, bridge.Y, 5.336);
        var between = new WorldPoint(bridge.X, bridge.Y, 9);
        Require(TerrainEvidence.NearSample(20, between) &&
            TerrainEvidence.Identify(20, 2001, bridge) == TerrainSite.Wood &&
            TerrainEvidence.Identify(20, 2001, below) == TerrainSite.Ravine &&
            TerrainEvidence.Identify(20, 2001, between) == TerrainSite.None &&
            TerrainEvidence.Identify(20, 2001, null) == TerrainSite.None &&
            TerrainEvidence.Identify(20, 2002, bridge) == TerrainSite.None &&
            TerrainEvidence.Identify(22, 2001, bridge) == TerrainSite.None,
            "floor, area or level ignored at the two-layer bridge");
        Require(!TerrainEvidence.NearSample(40, default) && TerrainEvidence.Identify(30, 3002, bridge) == TerrainSite.None, "unknown locations must have no label");
        var centre = new WorldPoint(bridge.X, bridge.Y, bridge.Z + .96);
        Require(TerrainEvidence.IsContact(bridge, centre, .35, .94, .4) &&
            !TerrainEvidence.IsContact(below, centre, .35, .94, .4) &&
            !TerrainEvidence.IsContact(new WorldPoint(bridge.X + 1, bridge.Y, bridge.Z), centre, .35, .94, .4) &&
            !TerrainEvidence.IsContact(bridge, centre, .35, .94, double.PositiveInfinity),
            "stale, wrong-layer or invalid floor contact");
        const string simple = "木桥；沙门村；黄风岭";
        Require(TerrainEvidence.Location(text, TerrainSite.Wood, "沙门村", "黄风岭") == simple &&
            TerrainEvidence.Location(text, TerrainSite.Wood, "沙门村", "黄风岭", bridge) ==
                simple + "；坐标，厘米；X-47001；Y-32728；Z1360" &&
            TerrainEvidence.Location(text, TerrainSite.None, "", "黄风岭") == "黄风岭" &&
            TerrainEvidence.Location(text, TerrainSite.None, "", "") == text["terrain.noPosition"],
            "location order, unit conversion or unknown fields");
        Require(TerrainEvidence.Location(text, TerrainSite.Stairs, "苍狼林", "黑风山", bridge, "苍狼林入口", 2,
            TerrainSite.Stone, TerrainSite.Slope) ==
            "台阶；石地；斜坡；苍狼林入口；苍狼林；黑风山；图层2；坐标，厘米；X-47001；Y-32728；Z1360" &&
            TerrainEvidence.Location(text, TerrainSite.Wood, "沙门村", "黄风岭", null, "沙门村", 2) == simple,
            "detailed order or duplicate localized region");
        string regional = TerrainEvidence.TargetArea(3001, "小西天", "", "雪山径");
        Require(regional == "小西天，雪山径" &&
            TerrainEvidence.TargetArea(1001, "黑风山", "黑风山门", "苍狼林") == "黑风山，黑风山门" &&
            TerrainEvidence.TargetArea(0, "小西天", "", "雪山径") == "" &&
            TerrainEvidence.TargetArea(3001, "小西天", "", "") == "" &&
            TerrainEvidence.TargetArea(3001, "", "", "雪山径") == "" &&
            TerrainEvidence.SameTargetArea(3001, regional, 3001, regional) &&
            !TerrainEvidence.SameTargetArea(3001, regional, 3059, regional) &&
            !TerrainEvidence.SameTargetArea(3001, regional, 3001, "小西天，浮屠界") &&
            !TerrainEvidence.SameTargetArea(0, regional, 0, regional),
            "locked target requires an unambiguous live map area, including layers with the same name");
        Assets(text);
        Survey(text, bridge, below);

        var pending = new Queue<Action<RouteOutput>>();
        var session = new RouteOutput();
        var state = new TerrainState(text, action => { pending.Enqueue(action); return true; });
        void Expect(string? line, SpeechPriority priority = SpeechPriority.Ambient)
        {
            while (pending.Count > 0) pending.Dequeue()(session);
            Output.Expect(session, line, priority);
        }
        state.Observe(TerrainSite.Wood, 0);
        Expect(null);
        state.Observe(TerrainSite.Wood, 90);
        Expect("木桥");
        Require(TerrainEvidence.WithOverhead(TerrainSite.None,TerrainSite.StoneBridge)==TerrainSite.UnderBridge &&
            TerrainEvidence.WithOverhead(TerrainSite.Wood,TerrainSite.Bridge)==TerrainSite.Wood &&
            TerrainEvidence.WithOverhead(TerrainSite.None,TerrainSite.PavilionBase)==TerrainSite.None,
            "require overhead bridge evidence");
        state.Observe(TerrainSite.None, 180);
        state.Observe(TerrainSite.Wood, 270);
        state.Observe(TerrainSite.Wood, 360);
        Expect(null);
        state.Observe(TerrainSite.Ravine, 450);
        state.Observe(TerrainSite.Ravine, 540);
        Expect("桥下沟底");
        for (long now = 630; now <= 2250; now += 90) state.Observe(TerrainSite.None, now);
        state.Observe(TerrainSite.Ravine, 2340);
        state.Observe(TerrainSite.Ravine, 2430);
        Expect(null);
        state.Observe(TerrainSite.Wood, 2520);
        state.Observe(TerrainSite.Wood, 2610);
        Expect("木桥");
        state.Pause();
        state.Observe(TerrainSite.Wood, 2690);
        state.Observe(TerrainSite.Wood, 2780);
        Expect(null);
        // A queued transition discarded on menu entry was never heard.
        state.Observe(TerrainSite.Stone, 2800);
        state.Observe(TerrainSite.Stone, 2890);
        state.Pause();
        state.Observe(TerrainSite.Wood, 3000);
        state.Observe(TerrainSite.Wood, 3090);
        Expect(null);
        state.Observe(TerrainSite.StoneBridge, 3100);
        state.Observe(TerrainSite.StoneBridge, 3190);
        Expect("石桥");
        state.Observe(TerrainSite.UnderBridge, 3200);
        state.Observe(TerrainSite.UnderBridge, 3290);
        Expect("桥下");
        state.Observe(TerrainSite.Log, 3300);
        state.Observe(TerrainSite.Log, 3390);
        Expect("独木桥");
        state.Observe(TerrainSite.Water, 3400);
        state.Observe(TerrainSite.Water, 3490);
        state.StopAutomatic();
        Expect(null);
        state.Query(simple);
        Expect(simple, SpeechPriority.Action);
        state.Query(simple);
        state.Observe(TerrainSite.Wood, 3500);
        state.Observe(TerrainSite.Wood, 3590);
        state.Clear();
        Expect(null);
        state.Observe(TerrainSite.Grass, 3000);
        state.Observe(TerrainSite.Grass, 3380);
        Expect("草地");
        state.Observe(TerrainSite.Water, 3700);
        state.Observe(TerrainSite.Water, 4500);
        Expect(null);
        state.Observe(TerrainSite.Water, 4800);
        Expect("水面");
        state.Query("旧查询");
        state.Query("新查询");
        Expect("新查询", SpeechPriority.Action);
        state.Query("被周围查询取代");
        state.CancelQuery();
        Expect(null);
        state.Clear();
        state.Observe(TerrainSite.Water, 5000);
        state.Observe(TerrainSite.Water, 5300);
        Expect("水面");
        foreach (TerrainSite site in Enum.GetValues<TerrainSite>())
        {
            if (site == TerrainSite.None) continue;
            string word = text["terrain." + site];
            Require(word.Length > 0 && !word.EndsWith("上", StringComparison.Ordinal) &&
                word.IndexOfAny(new[] { '；', '，', '\n' }) == -1, "terrain speech must be a single name: " + site);
        }
        Names(text);
    }

    private static void Names(IReadOnlyDictionary<string, string> text)
    {
        foreach (var entry in new (int Level, string Title, string Area)[]
        {
            (11, "隐·旧观音禅院", "隐 · 旧观音禅院"),
            (25, "隐·斯哈里国", "隐 · 斯哈里国"),
            (62, "隐·梅山", "隐 · 梅山"),
            (70, "隐·璧水洞", "隐 · 璧水洞"),
            (80, "隐·紫云山", "隐 · 紫云山")
        })
        {
            string place = TerrainEvidence.PlaceTitle(entry.Level, entry.Area);
            Require(TerrainEvidence.Location(text, TerrainSite.Stone, place, entry.Title) == "石地；" + entry.Title &&
                TerrainEvidence.TargetArea(1, entry.Title, "", place) == entry.Title, "duplicate map name " + entry.Level);
        }
        Require(TerrainEvidence.MapTitle(12, "黑风山 尺木林") == "黑风山·尺木间" &&
            TerrainEvidence.PlaceTitle(24, "尺木林") == "藏龙洞" &&
            TerrainEvidence.PlaceTitle(24, "黄风岭 尺木林") == "黄风岭·藏龙洞" &&
            TerrainEvidence.PlaceTitle(24, "挟魂崖") == "挟魂崖" &&
            TerrainEvidence.PlaceTitle(20, "尺木林") == "尺木林" &&
            TerrainEvidence.PlaceTitle(24, "") == "" &&
            TerrainEvidence.PlaceTitle(12, "尺木林外") == "尺木林外", "alias must match the whole verified place");
        Require(TerrainEvidence.MapTitle(14, "黑风山 尺木林 BR") == "黑风山·尺木间" &&
            TerrainEvidence.MapTitle(26, "黄风岭 藏龙洞BR") == "黄风岭·藏龙洞" &&
            TerrainEvidence.MapTitle(27, "业缘洞天BR") == "业缘洞天" &&
            TerrainEvidence.MapTitle(33, "如意画轴BR") == "如意画轴" &&
            TerrainEvidence.MapTitle(63, "青面獠牙兽BR") == "青面獠牙兽", "developer suffix in map title");
    }

    private static void Assets(IReadOnlyDictionary<string, string> text)
    {
        using var data = typeof(TerrainEvidence).Assembly.GetManifestResourceStream("WkAccess.terrain-meshes-21393610.tsv");
        using var rows = new StreamReader(data!);
        Require(rows.ReadLine() == "object\tsite", "terrain schema");
        int count = 0;
        var classes = new HashSet<TerrainSite>();
        while (rows.ReadLine() is string line)
        {
            var fields = line.Split('\t');
            var site = TerrainEvidence.Mesh(fields[0]);
            Require(site != TerrainSite.None && site.ToString() == fields[1] &&
                text["terrain." + site].Length > 0 && text["terrain.landmark." + site].Length > 0 &&
                TerrainEvidence.Mesh(fields[0] + "_ImposterMesh") == TerrainSite.None &&
                TerrainEvidence.Mesh(fields[0].Split('.')[1]) == TerrainSite.None, "mesh must match a full path");
            classes.Add(site);
            ++count;
        }
        Require(count == 100 && classes.Count == 8 && TerrainEvidence.Mesh(null) == TerrainSite.None &&
            TerrainEvidence.Structure(TerrainSite.PavilionBase, true) == TerrainSite.Pavilion &&
            TerrainEvidence.Structure(TerrainSite.PavilionBase, false) != TerrainSite.Pavilion &&
            TerrainEvidence.Structure(TerrainSite.CaveFloor, true) == TerrainSite.Cave &&
            TerrainEvidence.Structure(TerrainSite.CaveFloor, false) != TerrainSite.Cave &&
            TerrainEvidence.Structure(TerrainSite.Stone, true) == TerrainSite.Stone, "incomplete site or roof evidence");
        string[] types = ("GrassSurface WaterSurface CloudSurface StoneSurface MudSurface SoilSurface WoodSurface " +
            "HfmsoftSandSurface GlideSandSurface SnowSurface IceSurface LavaSurface YinSurface YangSurface " +
            "BloodSurface GlideSnow GlideIce BajieMud CricketBody").Split(' ');
        var found = new HashSet<TerrainSite>();
        foreach (var type in types)
        {
            var site = TerrainEvidence.Material(type);
            Require(site != TerrainSite.None && found.Add(site) && text["terrain." + site].Length > 0, type);
            Require(TerrainEvidence.AutomaticSite(TerrainSite.None, site, TerrainSite.Steep) == site &&
                TerrainEvidence.AutomaticSite(TerrainSite.StoneBridge, site, TerrainSite.Level) == TerrainSite.StoneBridge,
                "structure, material, slope priority " + type);
        }
        Require(TerrainEvidence.AutomaticSite(TerrainSite.None, TerrainSite.None, TerrainSite.Slope) == TerrainSite.Slope &&
            TerrainEvidence.AutomaticSite(TerrainSite.None, TerrainSite.None, TerrainSite.None) == TerrainSite.None,
            "unknown surface cannot invent material");
        Require(TerrainEvidence.Material(null) == TerrainSite.None &&
            TerrainEvidence.Material("DefaultSurface") == TerrainSite.None &&
            TerrainEvidence.Material("EnumMax") == TerrainSite.None &&
            TerrainEvidence.Material("WoodSurface") == TerrainSite.Timber &&
            TerrainEvidence.Material("GlideIce") == TerrainSite.SlidingIce &&
            TerrainEvidence.Incline(1) == TerrainSite.Level && TerrainEvidence.Incline(.94) == TerrainSite.Slope &&
            TerrainEvidence.Incline(.8) == TerrainSite.Steep && TerrainEvidence.Incline(double.NaN) == TerrainSite.None &&
            TerrainEvidence.Incline(-1) == TerrainSite.None, "material or grade fabricated");
    }

    private static void Survey(IReadOnlyDictionary<string, string> text, WorldPoint bridge, WorldPoint below)
    {
        var east = new WorldPoint(bridge.X, bridge.Y - 5, bridge.Z);
        var scan = new TerrainSurvey(east, 0);
        Require(scan.Describe(text, east, 0) == text["terrain.noSurroundings"], "incomplete scan spoken");
        int checkedSites = 0;
        TerrainEvidence.CheckLandmarks(20, 2001, scan, text, point =>
        {
            ++checkedSites;
            return point.DistanceTo(bridge) < .1;
        });
        Require(checkedSites == 4, "wrong layer or wrong number of local support checks");
        scan.Landmark("木桥", new WorldPoint(bridge.X, bridge.Y - 12, bridge.Z));
        scan.Landmark("沟底", below);
        scan.Landmark("远处", new WorldPoint(bridge.X, bridge.Y + 30, bridge.Z));
        for (int i = 0; i < 8; ++i)
        {
            Require(scan.Bearing == 45 * i, "survey bearing");
            scan.Add(i == 2 ? TerrainRoad.Level : TerrainRoad.Unknown);
        }
        string right = scan.Describe(text, east, 0);
        string left = scan.Describe(text, east, 180);
        Require(scan.Done && !scan.Fork && right.Contains("右方，木桥") && left.Contains("左方，木桥") &&
            right.EndsWith("右") && left.EndsWith("左") && !right.Contains("沟底") && !right.Contains("远处") &&
            scan.Describe(text, below, 0) == text["terrain.moved"] &&
            scan.Describe(text, east, double.NaN) == text["terrain.noSurroundings"],
            "heading stale, wrong layer or unsafe surroundings claim");
        var occluded = new TerrainSurvey(east, 0);
        TerrainEvidence.CheckLandmarks(20, 2001, occluded, text, _ => false);
        TerrainEvidence.CheckLandmarks(10, 1001, occluded, text, _ => throw new InvalidOperationException());
        for (int i = 0; i < 8; ++i) occluded.Add(TerrainRoad.Unknown);
        Require(occluded.Describe(text, east, 0) == text["terrain.noSurroundings"], "unverified landmark");
        for (int halfSector = -15; halfSector < 16; halfSector += 2)
        {
            var ring = new TerrainSurvey(east, 22.5 * halfSector);
            while (!ring.Done) ring.Add(TerrainRoad.Level);
            string reply = ring.Describe(text, east, 0);
            Require(new HashSet<string>(reply.Split('，')[1].Split('、')).Count == 8,
                "two bearings collapsed at the half-sector boundary");
        }
        TerrainSurvey Junction(TerrainRoad divider)
        {
            var result = new TerrainSurvey(east, 720);
            result.Add(TerrainRoad.Level);
            result.Add(TerrainRoad.Blocked, true);
            result.Add(TerrainRoad.Rising, true);
            result.Add(TerrainRoad.Blocked);
            result.Add(TerrainRoad.Falling);
            result.Add(divider);
            result.Add(TerrainRoad.Level);
            result.Add(TerrainRoad.Level);
            return result;
        }
        var junction = Junction(TerrainRoad.Blocked);
        string report = junction.Describe(text, east, 0);
        Require(junction.Fork && report.Contains(text["terrain.fork"]) &&
            report.Contains(string.Format(text["terrain.rising"], "右")) &&
            report.Contains(string.Format(text["terrain.falling"], "后")) &&
            report.Contains(string.Format(text["terrain.opening"], "右") + "；") &&
            !Junction(TerrainRoad.Unknown).Fork && !Junction(TerrainRoad.Gap).Fork &&
            !Junction(TerrainRoad.Level).Fork, "junction needs three independently separated branches");
    }
}
