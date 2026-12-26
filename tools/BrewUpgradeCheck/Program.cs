using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Features.Page;
using WkAccess.BM.UI;
using UnrealEngine.UMG;

namespace BrewUpgradeCheck;

public static partial class Program
{
    public sealed class CaseResult
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Input { get; set; } = "";
        public string Expected { get; set; } = "";
        public string Actual { get; set; } = "";
        public bool Pass { get; set; }
        public string? Error { get; set; }
    }

    sealed class BrewAssertionException : Exception
    {
        public BrewAssertionException(string message) : base(message) { }
    }

    static readonly List<CaseResult> Results = new();
    static readonly HashSet<string> Filter = new(StringComparer.OrdinalIgnoreCase);
    static string _lastExpected = "";
    static string _lastActual = "";
    static string repoRoot = "";

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        string? outPath = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--repo" && i + 1 < args.Length) repoRoot = Path.GetFullPath(args[++i]);
            else if (args[i] == "--case" && i + 1 < args.Length)
            {
                foreach (var id in args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    Filter.Add(id);
            }
            else if (args[i] == "--out" && i + 1 < args.Length) outPath = Path.GetFullPath(args[++i]);
        }
        if (string.IsNullOrEmpty(repoRoot))
        {
            var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "csharp", "WkAccess", "BM", "UI", "BrewingUpgradeReader.cs")))
                {
                    repoRoot = dir.FullName;
                    break;
                }
                dir = dir.Parent;
            }
        }
        if (string.IsNullOrEmpty(repoRoot))
        {
            Console.Error.WriteLine("找不到仓库根，请用 --repo 指定 Brew 副本根目录");
            return 4;
        }

        RegisterSlotCases();
        RegisterUpgradeCases();
        RegisterMaterialCases();
        RegisterIdentityCases();
        RegisterPreserveCases();
        RegisterTeacherCases();

        var executed = Results.Count;
        var passed = Results.Count(r => r.Pass);
        var failed = executed - passed;
        Console.WriteLine();
        Console.WriteLine($"BrewUpgradeCheck：执行 {executed}，通过 {passed}，失败 {failed}" + (Filter.Count > 0 ? $"（筛选 {string.Join(",", Filter)}）" : ""));
        foreach (var fail in Results.Where(r => !r.Pass))
            Console.WriteLine($"  失败 {fail.Id}: {fail.Error}");

        if (outPath != null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            };
            File.WriteAllText(outPath, JsonSerializer.Serialize(new
            {
                tool = "BrewUpgradeCheck",
                executed,
                passed,
                failed,
                cases = Results,
            }, options), new UTF8Encoding(false));
        }

        if (executed == 0) return 4;
        return failed == 0 ? 0 : 3;
    }

    static void RunCase(string id, string title, string input, Func<(string Expected, string Actual)> body)
    {
        if (Filter.Count > 0 && !Filter.Contains(id)) return;
        _lastExpected = "";
        _lastActual = "";
        var result = new CaseResult { Id = id, Title = title, Input = input };
        try
        {
            var (expected, actual) = body();
            result.Expected = expected;
            result.Actual = actual;
            result.Pass = string.Equals(expected, actual, StringComparison.Ordinal);
            if (!result.Pass) throw new BrewAssertionException($"整句不一致：期望=「{expected}」 实际=「{actual}」");
        }
        catch (Exception ex)
        {
            result.Pass = false;
            result.Error = ex.Message;
            result.Expected = string.IsNullOrEmpty(result.Expected) ? _lastExpected : result.Expected;
            result.Actual = string.IsNullOrEmpty(result.Actual) ? (string.IsNullOrEmpty(_lastActual) ? "<异常: " + ex.Message + ">" : _lastActual) : result.Actual;
        }
        Results.Add(result);
        Console.WriteLine($"[{id}] {(result.Pass ? "通过" : "失败")} {title}");
        Console.WriteLine($"  输入: {input}");
        if (result.Pass)
        {
            Console.WriteLine($"  期望: {result.Expected}");
            Console.WriteLine($"  实际: {result.Actual}");
        }
        else
        {
            Console.WriteLine($"  异常/命中断言: {result.Error}");
            if (!string.IsNullOrEmpty(result.Expected)) Console.WriteLine($"  期望: {result.Expected}");
            if (!string.IsNullOrEmpty(result.Actual)) Console.WriteLine($"  实际: {result.Actual}");
        }
    }

    static void Eq(string actual, string expected, string what = "整句")
    {
        _lastExpected = expected;
        _lastActual = actual;
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
            throw new BrewAssertionException($"{what}不一致：期望=「{expected}」 实际=「{actual}」");
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new BrewAssertionException("断言失败: " + message);
    }

    static void No(string text, string forbidden, string what)
    {
        if (text.IndexOf(forbidden, StringComparison.Ordinal) >= 0)
            throw new BrewAssertionException($"{what}出现禁止内容「{forbidden}」: 整句=「{text}」");
    }

    static void Count(string text, string needle, int expected, string what)
    {
        int count = 0, pos = 0;
        while ((pos = text.IndexOf(needle, pos, StringComparison.Ordinal)) >= 0) { count++; pos += needle.Length; }
        Require(count == expected, $"{what}「{needle}」应出现 {expected} 次，实际 {count} 次: 「{text}」");
    }

    static BrewWorld NewWorld()
    {
        var world = new BrewWorld();
        ResetFocusChain();
        return world;
    }

    static void ResetFocusChain()
    {
        UIFocusSpeaker.Stop();
        UIFocusBuffer.Stop();
        var type = typeof(UIFocusBuffer);
        void Set(string name, object? value)
        {
            var field = type.GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
            Require(field != null, "UIFocusBuffer 私有字段缺失: " + name);
            field!.SetValue(null, value);
        }
        Set("_lastGsid", -1);
        Set("_lastSpeakGsid", -1);
        Set("_lastSpeakText", null);
        Set("_lastSpeakTime", default(DateTime));
        Set("_lastTime", default(DateTime));
        UIFocusBuffer.Init();
        UIFocusSpeaker.Init();
    }

    // ── 游戏页面/详情替身构造 ──

    static FakeCostItem Cost(int id, int need, int? own, bool? enough,
        bool canVisable = true, bool showUnknown = true)
    {
        return new FakeCostItem
        {
            ItemId = new GSUIBiProp<int>(id),
            CostNum = new GSUIBiProp<int>(need),
            OwnNum = own.HasValue ? new GSUIBiProp<int>(own.Value) : null,
            IsEnough = enough.HasValue ? new GSUIBiProp<bool>(enough.Value) : null,
            CanVisable = new GSUIBiProp<bool>(canVisable),
            IsShowUnkownItem = new GSUIBiProp<bool>(showUnknown),
        };
    }

    static DSGourdDetail GourdDetail(int id, ulong uid, string action, params FakeCostItem[] costs)
    {
        return new DSGourdDetail
        {
            ItemId = new GSUIBiProp<int>(id),
            Uid = new GSUIBiProp<ulong>(uid),
            DetailActionType = new GSUIBiProp<string>(action),
            CostItemList = new List<FakeCostItem>(costs),
        };
    }

    static DSWineDetail WineDetail(int id, ulong uid, string action, params FakeCostItem[] costs)
    {
        return new DSWineDetail
        {
            ItemId = new GSUIBiProp<int>(id),
            Uid = new GSUIBiProp<ulong>(uid),
            DetailActionType = new GSUIBiProp<string>(action),
            CostItemList = new List<FakeCostItem>(costs),
        };
    }

    /// <summary>只用于功能 02 的页面：栈顶 UIWineStrength，WineDetail 属于正在读的这瓶酒。</summary>
    static UIWineStrength ShowWineSlotPage(BrewWorld world, int detailId)
    {
        var page = new UIWineStrength();
        page.DataStore.WineDetail = new DSWineDetail { ItemId = new GSUIBiProp<int>(detailId) };
        world.UI.Show(page);
        GameState.SetOpen((int)EnPageID.WineStrength);
        return page;
    }

    static (UIWineStrength Page, List<FakeEntry> Entries, List<FakeEntryWidget> Widgets) WineCells(BrewWorld world, params object?[] datas)
    {
        var page = new UIWineStrength();
        var entries = new List<FakeEntry>();
        var widgets = new List<FakeEntryWidget>();
        foreach (var data in datas)
        {
            var entry = new FakeEntry { DataStore = data };
            page.TileView.Items.Add(entry);
            entries.Add(entry);
            widgets.Add(new FakeEntryWidget { CurEntryItemObj = entry });
        }
        world.UI.Show(page);
        GameState.SetOpen((int)EnPageID.WineStrength);
        return (page, entries, widgets);
    }

    static (UIHuluStrength Page, List<FakeEntry> Entries, List<FakeEntryWidget> Widgets) HuluCells(BrewWorld world, params object?[] datas)
    {
        var page = new UIHuluStrength();
        foreach (var item in datas.OfType<DSRoleEquip>()) world.Bag.EquipIds[item.Uid] = item.EquipId;
        var entries = new List<FakeEntry>();
        var widgets = new List<FakeEntryWidget>();
        foreach (var data in datas)
        {
            var entry = new FakeEntry { DataStore = data };
            page.TileView.Items.Add(entry);
            entries.Add(entry);
            widgets.Add(new FakeEntryWidget { CurEntryItemObj = entry });
        }
        world.UI.Show(page);
        GameState.SetOpen((int)EnPageID.HuluStrength);
        return (page, entries, widgets);
    }

    static (string Original, string Merged) ExtractAndAppend(UUserWidget widget)
    {
        var original = BrewingForgeCell.Extract(widget);
        Require(original != null, "原焦点提取结果不应为 null");
        var merged = PageBrewingUpgradePolicy.AppendUpgradeStatus(widget, original!);
        return (original!, merged);
    }

    /// <summary>复刻 H_FocusEnter 的调用顺序：正式原提取 → 策略合句 → 正式 UIFocusBuffer → 正式 UIFocusSpeaker。</summary>
    static (string Original, string Merged) AnnounceFocus(UUserWidget widget, int gsid)
    {
        var (original, merged) = ExtractAndAppend(widget);
        UIFocusTracker.NotifyEnter(gsid, "BI_GearItem_Forge_C", merged);
        return (original, merged);
    }

    // ── 真实 NpcInteractAnnouncer 详情整句（E 组与 N/Y 出口用）──

    static readonly string WineOriginal =
        "仙酿甲。上品。此酒醇厚。升级效果，效果一。效果二。需要落伽香藤，持有1，需要3，材料不足";
    static readonly string WineFinal =
        WineOriginal + "。泡酒物槽位2，升阶后3";

    static (BrewWorld World, UIWineStrength Page, string Original, string Final) FullWineDetail()
    {
        var world = NewWorld();
        world.AddItem(3001, "落伽香藤", 3);
        world.AddWine(5001, "仙酿甲", 5002, 2, (3001, 3));
        world.AddWine(5002, "仙酿乙", 5003, 3, (3001, 3));
        var page = new UIWineStrength();
        var detail = WineDetail(5001, 0, "CostNotEnough", Cost(3001, 3, 1, false));
        detail.EffectDescList!.Value = new List<FakeEffectDesc>
        {
            new() { EffectDesc = new GSUIBiProp<string>("效果一") },
            new() { EffectDesc = new GSUIBiProp<string>("效果二") },
        };
        page.DataStore.WineDetail = detail;
        var root = new TestRoot();
        root.Fields["TxtNameRuby"] = new UTextBlock { Text = "仙酿甲" };
        root.Fields["TxtTier"] = new UTextBlock { Text = "上品" };
        root.Fields["TxtWineDesc"] = new UTextBlock { Text = "此酒醇厚" };
        page.Root = root;
        world.UI.Show(page);
        GameState.SetOpen((int)EnPageID.WineStrength);
        var original = NpcInteractAnnouncer.GetCurrentDetailText(out var wineSlots);
        Require(original != null, "真实 GetCurrentDetailText 返回 null（Wine 详情替身未接通）");
        var final = PageBrewingUpgradePolicy.AppendWineSlot(original!, wineSlots);
        return (world, page, original!, final);
    }

    static readonly string GourdOriginal =
        "老葫芦。凡品。饮数4，升阶后5。需要落伽香藤，持有1，需要3，材料不足。葫芦描述";

    static (BrewWorld World, UIHuluStrength Page, string Original, string Final) FullGourdDetail()
    {
        var world = NewWorld();
        world.AddItem(3001, "落伽香藤", 3);
        world.AddHulu(2001, "老葫芦", 2002, (3001, 3));
        world.AddHulu(2002, "老葫芦·二阶", 0);
        var page = new UIHuluStrength();
        page.DataStore.GourdDetail = GourdDetail(2001, 77, "CostNotEnough", Cost(3001, 3, 1, false));
        var root = new TestRoot();
        root.Fields["TxtNameRuby"] = new UTextBlock { Text = "老葫芦" };
        root.Fields["TxtTier"] = new UTextBlock { Text = "凡品" };
        root.Fields["TxtEffectNum"] = new UTextBlock { Text = "4" };
        root.Fields["TxtHuluUpNum"] = new UTextBlock { Text = "5" };
        root.Fields["TxtHuluDesc"] = new UTextBlock { Text = "葫芦描述" };
        page.Root = root;
        world.UI.Show(page);
        GameState.SetOpen((int)EnPageID.HuluStrength);
        var original = NpcInteractAnnouncer.GetCurrentDetailText(out var wineSlots);
        Require(original != null, "真实 GetCurrentDetailText 返回 null（Gourd 详情替身未接通）");
        var final = PageBrewingUpgradePolicy.AppendWineSlot(original!, wineSlots);
        return (world, page, original!, final);
    }

    static string ReadProd(string relative)
    {
        var path = Path.Combine(repoRoot, "csharp", "WkAccess", relative.Replace('/', Path.DirectorySeparatorChar));
        Require(File.Exists(path), "生产源码不存在: " + path);
        return File.ReadAllText(path);
    }

    static void SourceHas(string source, string needle, string what)
    {
        Require(source.IndexOf(needle, StringComparison.Ordinal) >= 0, $"{what}: 源码未找到「{needle}」");
    }
}
