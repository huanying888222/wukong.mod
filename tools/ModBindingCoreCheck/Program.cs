using System.Text;
using System.Text.Json;
using ModBindingCoreCheck;

namespace ModBindingCoreCheck;

internal static partial class Program
{
    static readonly List<CaseResult> Results = new();
    static string _reportDir = "";
    static MemoryBindingStore Store = new();
    static int _seq = 0;

    sealed class CaseResult
    {
        public string Id { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Title { get; set; } = "";
        public bool Passed { get; set; }
        public string Detail { get; set; } = "";
        public List<string> Checks { get; set; } = new();
    }

    static void Check(bool ok, string what, string detail = "")
    {
        _seq++;
        if (!ok) throw new Exception($"CHECK {what} {detail}");
    }

    static void Eq<T>(T actual, T expected, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected))
            throw new Exception($"{what}: expected=[{expected}] actual=[{actual}]");
        _seq++;
    }

    static void Reset(bool typeA = false)
    {
        ModBindingCore.Stop();
        Store = new MemoryBindingStore();
        ModBindingCore.ConfigureStore(Store);
        ModBindingCore.SetGamepadTypeAProvider(() => typeA);
        A11yLog.Lines.Clear();
        A11yTolk.Speech.Clear();
        ModBindingCore.Start();
        _seq = 0;
    }

    static void Reload()
    {
        ModBindingCore.Stop();
        ModBindingCore.ConfigureStore(Store);
        ModBindingCore.SetGamepadTypeAProvider(() => false);
        ModBindingCore.Start();
    }

    static ModKeyChord Chord(string key, bool shift = false, bool ctrl = false, bool alt = false)
        => new(key, shift ? BindingModifier.Yes : BindingModifier.No, ctrl ? BindingModifier.Yes : BindingModifier.No, alt ? BindingModifier.Yes : BindingModifier.No);

    static ModPadBinding Pad(string control, BindingGesture gesture = BindingGesture.Tap, params string[] modifiers)
        => ModPadBinding.Create(control, modifiers, gesture) ?? throw new Exception("bad test pad binding");

    static int Main(string[] args)
    {
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--report-dir" && i + 1 < args.Length) _reportDir = Path.GetFullPath(args[++i]);
                else if (args[i] == "--only" && i + 1 < args.Length) Only = args[++i];
                else if (args[i] == "--export-catalog" && i + 1 < args.Length) ExportCatalogPath = Path.GetFullPath(args[++i]);
            }
            if (_reportDir.Length == 0) _reportDir = Path.Combine(AppContext.BaseDirectory, "report");
            Directory.CreateDirectory(_reportDir);
            if (!string.IsNullOrEmpty(ExportCatalogPath))
            {
                ModBindingCore.ConfigureStore(new MemoryBindingStore());
                ModBindingCore.SetGamepadTypeAProvider(() => false);
                ModBindingCore.Start();
                ExportCatalog(ExportCatalogPath);
                Console.WriteLine("catalog=" + ExportCatalogPath + " actions=" + ModBindingCore.Actions.Count);
                return 0;
            }
            var cases = BuildCases().ToList();
            if (!string.IsNullOrEmpty(Only)) cases = cases.Where(c => c.Id == Only || c.Title.Contains(Only, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var c in cases)
            {
                _seq = 0;
                try { c.Run(); Results.Add(new CaseResult { Id = c.Id, Kind = c.Kind, Title = c.Title, Passed = true, Checks = _seq.ToString().Split().ToList() }); Console.WriteLine($"PASS {c.Id} {c.Title}"); }
                catch (Exception ex)
                {
                    var r = new CaseResult { Id = c.Id, Kind = c.Kind, Title = c.Title, Passed = false, Detail = ex.Message, Checks = _seq.ToString().Split().ToList() };
                    Results.Add(r); Console.WriteLine($"FAIL {c.Id} {c.Title} :: {ex.Message}");
                }
            }
            int passed = Results.Count(r => r.Passed), failed = Results.Count - passed;
            var summary = new { passed, failed, total = Results.Count, exit = failed == 0 ? 0 : 3, report = _reportDir, cases = Results };
            File.WriteAllText(Path.Combine(_reportDir, "results.json"), JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), Encoding.UTF8);
            File.WriteAllLines(Path.Combine(_reportDir, "results.tsv"), Results.Select(r => $"{r.Id}\t{(r.Passed ? "PASS" : "FAIL")}\t{r.Title}\t{r.Detail.Replace('\t', ' ')}"), Encoding.UTF8);
            Console.WriteLine($"SUMMARY passed={passed} failed={failed} total={Results.Count} exit={(failed == 0 ? 0 : 3)} report={_reportDir}");
            return failed == 0 ? 0 : 3;
        }
        catch (Exception ex)
        {
            Console.WriteLine("TOOL_ERROR " + ex);
            return 4;
        }
    }

    static string? Only = null;
    static string? ExportCatalogPath = null;
    static string Tsv(string? s) => (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
    static void ExportCatalog(string path)
    {
        var lines = new List<string> { string.Join("\t", "ID","名称","分组","键盘支持","键盘默认","键盘场景","手柄支持","手柄默认_类型二","手柄默认_类型一","手柄场景","触发时机","对应实现","迁移状态","时间档案") };
        foreach (var a in ModBindingCore.Actions)
        {
            lines.Add(string.Join("\t", new[] {
                a.Id, a.Name, a.Group, a.SupportsKeyboard ? "是" : "否",
                a.DefaultKeyboard == null ? "未分配" : ModBindingCore.DescribeKeyboard(a.DefaultKeyboard)!,
                a.SupportsKeyboard ? a.KeyboardScopes.ToString().Replace(", ", "|") : "—",
                a.SupportsGamepad ? "是" : "否",
                a.DefaultGamepadB?.Describe() ?? "未分配", a.DefaultGamepadA?.Describe() ?? "同类型二/未分配",
                a.SupportsGamepad ? a.GamepadScopes.ToString().Replace(", ", "|") : "—",
                a.Timing, a.Source, a.Migration,
            }.Select(Tsv)) + "\tPadDouble=" + a.PadDoubleWindowMs + "ms;PadTriple=" + a.PadTripleWindowMs + "ms;PadHold=" + a.PadHoldMs + "ms");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, lines, new UTF8Encoding(false));
    }
    sealed record CaseDef(string Id, string Kind, string Title, Action Run);
    static IEnumerable<CaseDef> BuildCases()
    {
        yield return new("S01", "core", "目录登记数、稳定旧ID与六项新接口", () => {
            Reset();
            var ids = ModBindingCore.Actions.Select(a => a.Id).ToList();
            Eq(ids.Count, ids.Distinct().Count(), "ID唯一");
            // AD659-06 学生2：旧28条默认全部保留，并补全第41项V试听、世界退格路标两条，故28→30。
            Eq(ModBindingCore.Actions.Count(a => a.SupportsKeyboard && a.DefaultKeyboard != null), 30, "旧28+补全2条键盘默认条数");
            Eq(ModBindingCore.GetLabel("kb.sound.preview", false), "V键", "第41项V试听默认");
            Eq(ModBindingCore.GetLabel("kb.sonar.waypoint", false), "退格键", "世界退格路标默认");
            foreach (var id in new[]{"kb.item.left","kb.item.up","kb.item.right","kb.item.down","kb.ui.help","kb.menu.history"}) {
                Check(ids.Contains(id), "含约定新ID", id);
                Eq(ModBindingCore.GetLabel(id,false), null, id+"键盘未分配");
                Eq(ModBindingCore.GetLabel(id,true), null, id+"手柄未分配");
            }
        });
        yield return new("S02", "core", "旧键盘默认保留，含 Any 裸键宽容", () => {
            Reset();
            Eq(ModBindingCore.GetLabel("kb.scan.interact",false),"O键","O");
            Eq(ModBindingCore.GetLabel("kb.speak.fps",false),"F1键","F1");
            Eq(ModBindingCore.GetLabel("kb.speak.coords",false),"Shift+反斜杠键","ShiftBackslash");
            Eq(ModBindingCore.GetLabel("kb.lock.unlockAll",false),"Alt+回车键","AltEnter");
            Eq(ModBindingCore.GetLabel("kb.ui.playerAttr",false),"L键","L");
            Eq(ModBindingCore.GetLabel("kb.speak.itemDesc",false),"N键","N");
        });
        yield return new("S03", "core", "手柄默认：不照协作版、不强制LB、类型两档", () => {
            Reset(typeA:false);
            Eq(ModBindingCore.GetLabel("kb.camera.recenter",true),"右摇杆按下R3，连续短按两次","R3dbl");
            Eq(ModBindingCore.GetLabel("kb.lock.unlockAll",true),"右摇杆按下R3，长按500毫秒","R3hold");
            Eq(ModBindingCore.GetLabel("kb.speak.status",true),"X键，单次短按","typeB status");
            Eq(ModBindingCore.GetLabel("kb.speak.staminaEnergy",true),"X键，连续短按两次","typeB dbl");
            Eq(ModBindingCore.GetLabel("kb.speak.vigorFabao",true),"X键，连续短按三次","typeB triple");
            Eq(ModBindingCore.GetLabel("kb.cloud.toggle",true),"十字键下，连续短按三次","cloud");
            Eq(ModBindingCore.GetLabel("kb.sonar.waypoint",true),"LT扳机，单次短按","lt");
            Reset(typeA:true);
            Eq(ModBindingCore.GetLabel("kb.speak.status",true),"RB键，单次短按","typeA status");
            Eq(ModBindingCore.GetLabel("kb.speak.staminaEnergy",true),"RB键，连续短按两次","typeA dbl");
            Eq(ModBindingCore.GetLabel("kb.speak.vigorFabao",true),"RB键，连续短按三次","typeA triple");
            Check(ModBindingCore.GetLabel("kb.ui.help",true)==null,"help默认空");
        });
        foreach (var extra in MoreCases()) yield return extra;
    }
}
