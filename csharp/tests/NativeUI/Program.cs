global using WkAccess.Core.Interface;
global using static WkAccess.BuildInfo;
using WkAccess;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.A11yMod.NativeUI;
using WkAccess.BM.UI;
using WkAccess.Core.Exploration;
using WkAccess.Core.Review;
using WkAccess.Integration;

int cases = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException(name);
    cases++;
}

var t = Catalog.Labels;
Check(FocusReader.Plain(" <Red>暴击率</> +3% < 5 ") == "暴击率 +3% < 5", "plain text");
Check(FocusReader.Join("宝箱", "", "宝箱") == "宝箱", "no duplicate fields");
Check(FocusReader.BagReady(true, false, true, 1, 1, 1) &&
    !FocusReader.BagReady(true, false, true, 1, 1, 2), "selected and shown IDs");
var cell = new object();
List<List<object>> groups = [[new object()], [cell]];
Check(FocusReader.Position(t, groups, cell) == string.Format(t["focus.position"], 2, 2), "sorted cell position");
groups[0].Add(cell);
Check(FocusReader.Position(t, groups, cell) == "", "ambiguous recycled cell");
Check(!StartPageText.Menu(t, "继续", true, true, true, "黑风山", "山门")!.Label.Contains("山门"), "disabled resume");
Check(StartPageText.Archive(t, 1, 2, false, false, "", "山门", "", "", "", "", "") == null, "stale archive");
Check(StartPageText.Archive(t, 2, 2, false, true, "覆盖存档", "山门", "7", "二周目", "17", "", "")!
    .Details.StartsWith("覆盖存档"), "overwrite warning first");
Check(BagPageText.Restriction(0, true, true) == BagUse.Empty &&
    !BagPageText.MatchesTab(1, 1, 2), "zero slot / wrong tab");
Check(BagPageText.Details(t, null,null,null,BagUse.Locked,"冷却","0","0","药效","说明")
    .Contains(string.Format(t["bag.stored"],0)), "zero in storage");

var equipment = new CharacterPageText(t);
Check(equipment.Equipment(1, null, "法宝", null, false, null) == null, "unverified slot");
Check(equipment.Suit("伤害提升", 4, false, true).Contains(t["character.willActivate"]), "set preview");
Check(equipment.Comparison("攻击", "10", "12", null) == "", "comparison arrow unknown");
Check(equipment.Legacy("根器","水","State_Hide","说明") == null, "hidden legacy");
Check(equipment.Recall(3,2,true,"说明","内容","操作",true) == null, "stale teaching");
var talent = new CharacterChanges(CharacterChange.Refund, new() { [8] = 3 });
var lines = new List<string>();
talent.Append(new() { [8] = 2 }, (_,_) => "天赋", lines);
Check(lines.Single() == string.Format(t["character.returnTalent"],"天赋",2), "refund");
lines.Clear();
talent.Append(new() { [8] = 3 }, (_,_) => "天赋", lines);
Check(lines.Count == 0, "no-op refund");

var stock = new InventoryTotals();
stock.Add(1, 5, 1); stock.Add(2, long.MaxValue, 2); stock.Add(3, 3);
var after = new InventoryTotals();
after.Add(1, 1, 5); after.Add(2, 2);
stock.Compare(after, (id, before, now) => lines.Add($"{id}/{before}/{now}"));
Check(lines.Single() == "3/3/0", "consumed last item, storage transfer and overflow");
Check(InventoryTotals.Combine(1, -1, 1) == -1, "unknown count");
var service = new ServiceText(t);
service.Shop("丹药",false,true,5,3,2,7);
Check(service.Label.Contains(string.Format(t["service.total"],7)), "native quoted price");
service.Material("药材", 5, 2);
Check(service.Details.Contains(string.Format(t["service.short"],3)), "material shortage");
var upgraded = new ServiceUpgrades();
upgraded.Before(7,3);
Check(upgraded.After(8,4,"wine",x => x.ToString(), t) == null, "new UID is not an upgrade");
Check(upgraded.After(7,4,"wine",x => x.ToString(),t) != null &&
    upgraded.After(7,4,"wine",x => x.ToString(),t) == null, "existing UID reported once");
Check(ShrineFocusText.PointId("RebirthPoint_42") == 42 && ShrineFocusText.PointId("RebirthPoint_42x") == 0,
    "exact shrine identity");
Check(ShrineFocusText.Icons("NPC_2", false) == null && ShrineFocusText.Icons("NPC_2",true) == 2, "visible marker");
var viewer = new PresentationText(t);
Check(viewer.Replay(7,6,true,"甲","乙","丙") == "", "mismatched replay selection");
Check(viewer.Sound(1,2,"甲",0,"Playing") == "甲", "not playing current selection");
Check(viewer.Export("Success",true,null) == "" && viewer.Export("Success",false,null).Length > 0,
    "export completion requires settled state");
Check(viewer.Photo("Setting", false, "亮度","1",true) == "", "hidden photo tab");

var spoken = new WkAccess.Core.Speech.RouteOutput();
var atlas = new AtlasState(t, deliver => { deliver(spoken); return true; });
var start = new AtlasFrame(1,"黑风山","林外","林外",true,pins: [3]);
var sheet = new AtlasFrame(2,"黑风山","林外","洞内",true,pins: [3]);
Check(!atlas.Update(start) && !atlas.Update(sheet) && spoken.Rows.Count == 0, "map owner handles open and change");
var moved = new AtlasFrame(2,"黑风山","林外","山门",true,pins: [3]);
Check(atlas.Update(moved) && spoken.Rows.Single() == string.Format(t["atlas.cursor"],"山门"),
    "only cursor moved");
Check(!atlas.Update(moved), "same map frame silent");
Check(atlas.Update(moved,true) && spoken.Rows.Last().Contains("黑风山") && spoken.Rows.Last().Contains("林外"),
    "explicit map query reads all areas");
var pins = new AtlasFrame(2,"黑风山","林外","山门",true,pins: [3,5]);
Check(atlas.Update(pins) && spoken.Rows.Last() == t["atlas.added"], "stable saved pin insertion");
var marker = new AtlasMarker(AtlasSymbol.Pin,3,false,null);
var selected = new AtlasFrame(2,"黑风山","林外","山门",true,marker,AtlasMode.BrowsePins,1,[3,5],[5,3]);
Check(atlas.Update(selected) && spoken.Rows.Last().Contains("2/2"), "position uses native displayed order");
var commands = new StationCommands();
commands.Ready(4);
int n = spoken.Rows.Count;
Check(atlas.Navigate(selected,commands,commands.Visit) && spoken.Rows.Count == n+1 &&
    spoken.Rows.Last() == t["atlas.flat"] && commands.Take(4) == null, "no flat coordinate route");
var point = new TravelPoint(12,1,"山门","黑风山","林外");
var shrine = new AtlasMarker(AtlasSymbol.Shrine,12,true,"山门",point);
var request = new AtlasFrame(2,"黑风山","林外","山门",true,shrine);
n = spoken.Rows.Count;
Check(atlas.Navigate(request,commands,commands.Visit) && spoken.Rows.Count == n+1 &&
    commands.Take(4)?.Operation == StoryOperation.Walk && !atlas.Update(request), "one confirmed shrine route");
var old = commands.Visit;
commands.Invalidate();
Check(atlas.Navigate(request, commands,old) && spoken.Rows.Last() == t["atlas.unavailable"], "expired visit");
atlas.Clear();
Check(spoken.Cancelled && !atlas.Update(moved), "close resets map baseline");

var item = new PageHelpOffer { Id = "id", Key = "x", Action = "快捷使用左槽",
    Kind = PageHelpKeyKind.ModAction, ShowUnbound = true };
var snap = new PageHelpSnapshot { Owner = new object(), Focus = new object(), Eligible = true,
    NeedsIsolation = true, Keyboard = [item,item], Gamepad = [item] };
int releases = 0;
string? keyboard = "Shift+1";
PageHelpAction.Start(() => snap);
PageHelpAction.AcquireIsolation = _ => true;
PageHelpAction.ReleaseIsolation = _ => releases++;
PageHelpAction.ModKeyLabel = (_, pad) => pad ? "LB" : keyboard;
Check(PageHelpAction.TryOpen(false) && A11yTolk.Last.Contains("Shift+1"), "live help binding");
keyboard = "Shift+3";
PageHelpAction.Handle("Home",false,false,false);
Check(A11yTolk.Last.Contains("Shift+3"), "instant rebind");
keyboard = null;
PageHelpAction.Handle("End",false,false,false);
Check(A11yTolk.Last.Contains("未绑定"), "missing binding shown on profile");
PageHelpAction.Handle("Right",false,false,false);
Check(A11yTolk.Last.Contains("LB"), "switch device");
snap.Focus = new object();
PageHelpAction.Handle("Down",false,false,false);
Check(!PageHelpAction.IsOpen && releases == 1, "focus changed, release isolation exactly once");
PageHelpAction.Stop();

try
{
    string path = WkConfig.FilePath;
    string initial = """{"sound": 44, "probe":true, "key":"Shift", "other":"保留"}""";
    WkConfig.Load();
    WkConfig.SetInt("sound",44);
    Check(File.ReadAllText(path + ".bak") == File.ReadAllText(path), "first save seeds backup");
    File.WriteAllText(path, initial);
    File.WriteAllText(path + ".bak", initial);
    WkConfig.Load();
    Check(WkConfig.TryGetBool("probe",out bool probe) && probe, "old config");
    string damaged = """{"sound": 999, "probe":trux, "key":"Tab", "nested":{"probe":false}}""";
    File.WriteAllText(path, damaged);
    WkConfig.Load();
    Check(WkConfig.TryGetInt("sound",3,0,100) == 44, "range fallback");
    Check(WkConfig.TryGetBool("probe",out probe) && probe &&
        WkConfig.TryGetString("key",out var key) && key == "Tab", "recover only damaged field");
    Check(!WkConfig.Has("other") && !WkConfig.Has("nested"), "do not revive removed keys");
    var store = new WkConfigBindingStore();
    var saved = "键\"1\\2,\n\t\u0001";
    Check(store.Commit(new Dictionary<string,object?> { ["key"] = saved, ["alt"] = true }), "atomic bind");
    Check(File.ReadAllText(path + ".damaged") == damaged && File.ReadAllText(path + ".bak") == initial,
        "damaged primary not rotated into backup");
    WkConfig.Load();
    Check(WkConfig.TryGetString("key",out key) && key == saved &&
        WkConfig.TryGetBool("alt",out bool alt) && alt, "escaped controls round trip");
    Check(store.Commit(new Dictionary<string,object?> { ["key"] = null, ["alt"] = null }), "atomic unbind");
    WkConfig.Load();
    Check(!WkConfig.Has("key") && !WkConfig.Has("alt"), "removed bindings stay removed");
    File.WriteAllText(path,"{\"sound\": 33, \"probe\":");
    WkConfig.Load();
    Check(WkConfig.TryGetInt("sound",0) == 33 && WkConfig.TryGetBool("probe",out probe) && probe,
        "truncated final property");
    File.WriteAllText(path,initial);
    Check(!store.Commit(new Dictionary<string,object?> { ["sound"] = 55 }) &&
        File.ReadAllText(path) == initial && WkConfig.TryGetInt("sound",0) == 33, "late writer cannot clobber file");
    Check(Directory.GetFiles(Common.ModDir,"*.tmp").Length == 0, "temp cleanup");
}
finally { Directory.Delete(Common.ModDir, true); }
Console.WriteLine($"NativeUI {cases} checks passed");

namespace WkAccess
{
    static class BuildInfo { internal static string ModName => "."; }
    static class Common { internal static string ModDir { get; } = Directory.CreateTempSubdirectory("wk-native-").FullName; }
}
namespace WkAccess.A11y
{
    static class A11yTolk
    {
        internal static string Last = "";
        internal static void Speak(string text, bool interrupt, bool bypassSuppress, bool bypassBannerHold) => Last = text;
    }
    static class A11yLog { internal static void Warning(string message) { } }
    static class FailureLog
    {
        internal static void ReportCode(params object[] args) => throw new Exception("help isolation");
        internal static void Report(params object[] args) => throw new Exception("help action");
    }
}


// Test boundaries for the real atlas reducer and station command gate. No game input or Tolk.
namespace WkAccess.Core.Exploration
{
    public record TravelPoint(int Id, int MapId, string Name, string MapName, string AreaName);
    public record StoryStation(string Id, int Chapter, string Track, int MapId, int Shrine, string Name, string Link);
    public enum StoryOperation { Query, Walk }
    public record StoryRequest(StoryOperation Operation, StoryStation Station);
}
namespace WkAccess.Core.Speech
{
    public enum SpeechPriority { Action }
    public class RouteOutput
    {
        public RouteOutput Queue => this;
        public RouteOutput Menu => this;
        public bool IsOpen => false;
        public bool Cancelled { get; private set; }
        public List<string> Rows { get; } = new();
        public void Enqueue(SpeechPriority priority, string source, string message) => Rows.Add(message);
        public void Cancel(string source) => Cancelled = true;
    }
}
