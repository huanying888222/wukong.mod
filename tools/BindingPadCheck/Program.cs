using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using UnrealEngine.InputCore;
using WkAccess.A11yMod;
using WkAccess.BM.Navigation;

namespace WkAccess.A11y;

/// <summary>
/// AD659-06 学生 4 手柄组合键与连按专项。直接链接真实 BindingPad、ModBindingCore 运行时、
/// BindingInput 和 XInputPoller；只替换读屏、游戏事件/原生动作、时钟和另外五组的端点。
/// </summary>
public static partial class Program
{
    const int ExitOk = 0, ExitRegression = 3, ExitToolError = 4;
    static string _root = "", _reportRoot = "", _runDir = "";
    static readonly List<CaseResult> _results = new();
    static CaseResult? _current;
    static int _checks;

    sealed class CaseDef
    {
        public string Id = "", Title = "";
        public Action Run = () => { };
    }

    sealed class CaseResult
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Status { get; set; } = "PENDING";
        public int Checks { get; set; }
        public string? FailureCode { get; set; }
        public string? Message { get; set; }
        public long Ms { get; set; }
    }

    sealed class CheckFailure : Exception
    {
        public string Code { get; }
        public CheckFailure(string code, string message) : base(code + " " + message) { Code = code; }
    }

    static void Check(bool ok, string code, string message)
    {
        _checks++;
        if (!ok) throw new CheckFailure(code, message);
    }

    static void Eq<T>(T actual, T expected, string code, string message)
        => Check(EqualityComparer<T>.Default.Equals(actual, expected), code,
            $"{message}；实际={actual}，期望={expected}");

    static void Note(string what) => StanceReplay.Note(what);

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        string? only = null; bool list = false;
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--root": _root = Path.GetFullPath(args[++i]); break;
                    case "--report-root": _reportRoot = Path.GetFullPath(args[++i]); break;
                    case "--case": only = args[++i]; break;
                    case "--list": list = true; break;
                    default: throw new ArgumentException("未知参数或缺少值: " + args[i]);
                }
            }
            if (_root.Length == 0) _root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "csharp", "WkAccess"));
            if (_reportRoot.Length == 0) _reportRoot = Path.Combine(Path.GetDirectoryName(_root)!, "..", "tools", "BindingPadCheck", "reports");
            Directory.CreateDirectory(_reportRoot);
            _runDir = Path.Combine(_reportRoot, "run-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(_runDir);
            Directory.CreateDirectory(Path.Combine(_runDir, "cases"));

            var cases = AllCases();
            if (only != null)
            {
                var hit = cases.FirstOrDefault(c => c.Id == only);
                if (hit == null) { Console.Error.WriteLine("无此用例: " + only); return ExitToolError; }
                cases = new List<CaseDef> { hit };
            }
            if (list)
            {
                foreach (var c in cases) Console.WriteLine(c.Id + "\t" + c.Title);
                return ExitOk;
            }
            Console.WriteLine($"BindingPadCheck root={_root}");
            var before = HashInputs(_root);
            File.WriteAllText(Path.Combine(_runDir, "source-before.txt"), before);
            RunCases(cases);
            var after = HashInputs(_root);
            File.WriteAllText(Path.Combine(_runDir, "source-after.txt"), after);
            bool sourceMismatch = before != after;
            int errors = _results.Count(r => r.Status == "ERROR") + (sourceMismatch ? 1 : 0);
            int failed = _results.Count(r => r.Status == "FAIL");
            int exit = errors > 0 ? ExitToolError : failed > 0 ? ExitRegression : ExitOk;
            WriteSummary(exit, sourceMismatch);
            Console.WriteLine($"BindingPadCheck: 用例 {_results.Count}；通过 {_results.Count(r => r.Status == "PASS")}；失败 {failed}；工具错误 {errors}；检查 {_results.Sum(r => r.Checks)}；exit={exit}");
            Console.WriteLine("报告: " + _runDir);
            return exit;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("BindingPadCheck 工具异常: " + ex.GetType().Name + ": " + ex.Message);
            Console.Error.WriteLine(ex.StackTrace);
            return ExitToolError;
        }
    }

    static void RunCases(List<CaseDef> cases)
    {
        foreach (var def in cases)
        {
            var r = new CaseResult { Id = def.Id, Title = def.Title };
            _current = r; _checks = 0;
            var sw = Stopwatch.StartNew();
            ResetEverything();
            try
            {
                def.Run();
                r.Status = "PASS";
            }
            catch (CheckFailure ex) { r.Status = "FAIL"; r.FailureCode = ex.Code; r.Message = ex.Message; }
            catch (Exception ex) { r.Status = "ERROR"; r.Message = ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace; }
            finally
            {
                try { TeardownEverything(); } catch (Exception ex) { r.Message = (r.Message ?? "") + "\nTEARDOWN:" + ex.Message; if (r.Status == "PASS") r.Status = "ERROR"; }
                sw.Stop(); r.Ms = sw.ElapsedMilliseconds; r.Checks = _checks; _results.Add(r);
                Console.WriteLine($"{r.Status} {r.Id} checks={r.Checks} {r.Title}" + (r.Status == "PASS" ? "" : " :: " + r.Message));
                var sb = new StringBuilder();
                sb.AppendLine("id=" + r.Id); sb.AppendLine("title=" + r.Title); sb.AppendLine("status=" + r.Status);
                sb.AppendLine("checks=" + r.Checks); sb.AppendLine("ms=" + r.Ms);
                if (r.Message != null) sb.AppendLine("message=" + r.Message);
                sb.AppendLine("--- trace ---"); sb.AppendLine(StanceReplay.Dump());
                sb.AppendLine("--- endpoint calls ---"); sb.AppendLine(string.Join("\n", Calls));
                sb.AppendLine("--- speech ---"); foreach (var s in Sim.Speech) sb.AppendLine(s.Interrupt + "\t" + s.Text);
                sb.AppendLine("--- warnings ---"); sb.AppendLine(string.Join("\n", A11yLog.Warnings));
                File.WriteAllText(Path.Combine(_runDir, "cases", r.Id + ".txt"), sb.ToString(), new UTF8Encoding(false));
            }
        }
    }

    static void WriteSummary(int exit, bool sourceMismatch)
    {
        var obj = new
        {
            tool = "BindingPadCheck", exit, root = _root, caseCount = _results.Count,
            passed = _results.Count(r => r.Status == "PASS"),
            failed = _results.Count(r => r.Status == "FAIL"),
            toolErrors = _results.Count(r => r.Status == "ERROR") + (sourceMismatch ? 1 : 0),
            checks = _results.Sum(r => r.Checks), sourceMismatch, results = _results,
        };
        var opt = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        File.WriteAllText(Path.Combine(_runDir, "results.json"), JsonSerializer.Serialize(obj, opt), new UTF8Encoding(false));
        var sb = new StringBuilder();
        sb.AppendLine("AD659-06 学生4 手柄组合键与连按专项");
        sb.AppendLine("root=" + _root); sb.AppendLine("exit=" + exit + " (0全部通过,3行为断言失败,4工具/构建/源码指纹失败)");
        sb.AppendLine($"用例={_results.Count} 通过={_results.Count(r => r.Status == "PASS")} 失败={_results.Count(r => r.Status == "FAIL")} 工具错误={_results.Count(r => r.Status == "ERROR") + (sourceMismatch ? 1 : 0)} 检查={_results.Sum(r => r.Checks)}");
        if (sourceMismatch) sb.AppendLine("源码前后指纹不符");
        foreach (var r in _results) sb.AppendLine($"{r.Status,-5} {r.Id,-5} checks={r.Checks,-4} {r.Title}" + (r.Status == "PASS" ? "" : " :: " + r.Message));
        File.WriteAllText(Path.Combine(_runDir, "summary.txt"), sb.ToString(), new UTF8Encoding(false));
    }

    static string HashInputs(string root)
    {
        string[] rel =
        {
            @"A11yMod\BindingPad.cs", @"A11yMod\BindingInput.cs", @"A11yMod\ModBindingCore.cs",
            @"A11yMod\ModBindingModel.cs", @"A11yMod\ModBindingCatalog.cs", @"A11yMod\ModBindingStore.cs",
            @"A11yMod\ModBindingRuntime.cs", @"BM\Navigation\XInputPoller.cs", @"BM\Navigation\XInputPoller.BindingPad.cs",
            @"A11yMod\Patches\StanceGestureGate.cs", @"A11yMod\Features\Control\StanceGesturePolicy.cs",
        };
        var sb = new StringBuilder();
        foreach (var r in rel)
        {
            string p = Path.Combine(root, r);
            using var sha = System.Security.Cryptography.SHA256.Create();
            sb.AppendLine(Convert.ToHexString(sha.ComputeHash(File.ReadAllBytes(p))).ToLowerInvariant() + "  " + r.Replace('\\', '/'));
        }
        return sb.ToString();
    }

    // ── 仅模拟外部桥/业务端点；生产 BindingPad 只通过委托调用这里。 ──
    sealed class MemoryBindingStore : IBindingStore
    {
        public readonly Dictionary<string, object> Values = new(StringComparer.Ordinal);
        public bool FailNextCommit;
        public int CommitCalls;
        public bool Has(string key) => Values.ContainsKey(key);
        public bool TryGetString(string key, out string value)
        {
            if (Values.TryGetValue(key, out var o) && o is string s) { value = s; return true; }
            value = ""; return false;
        }
        public bool TryGetBool(string key, out bool value)
        {
            if (Values.TryGetValue(key, out var o) && o is bool b) { value = b; return true; }
            value = false; return false;
        }
        public bool Commit(IReadOnlyDictionary<string, object?> changes)
        {
            CommitCalls++;
            if (FailNextCommit) { FailNextCommit = false; return false; }
            foreach (var c in changes)
            {
                if (c.Value == null) Values.Remove(c.Key);
                else Values[c.Key] = c.Value;
            }
            return true;
        }
    }

    static MemoryBindingStore Store = new();
    static BindingPadEndpoints Ep = new();
    static bool TypeA = true;
    static readonly List<string> Calls = new();
    static readonly HashSet<string> Deny = new(StringComparer.Ordinal);
    static readonly HashSet<string> NativeDeny = new(StringComparer.Ordinal);
    static readonly HashSet<string> Continuous = new(StringComparer.Ordinal);
    static readonly HashSet<string> PressAccept = new(StringComparer.Ordinal);
    static Action<string>? OnActionCan;
    static Action<string>? OnNativeCan;
    static Action<string>? OnHoldPress;
    static Action<string>? OnActionRun;
    static Action<string>? OnNativeRun;
    static int OriginalQueries, NativeResetCalls, HoldCancelCalls;

    static void ResetEverything()
    {
        try { BindingInput.Stop(); } catch { }
        try { BindingPad.Stop(); } catch { }
        try { ModBindingCore.Stop(); } catch { }
        try { XInputPoller.Stop(); } catch { }
        CloudMoveGate.ResetForTest();
        SoundMenuGamepadInput.Reset();
        OriginalQueries = NativeResetCalls = HoldCancelCalls = 0;
    }

    static void TeardownEverything()
    {
        try { BindingInput.Stop(); } catch { }
        try { XInputPoller.Stop(); } catch { }
        try { BindingPad.Stop(); } catch { }
        try { ModBindingCore.Stop(); } catch { }
        StanceGestureGate.Stop();
        StanceSwitchSpeech.Stop();
        PlayerStanceFacts.Stop();
        StanceGestureGate.Clock = () => StanceReplay.NowMs;
        BindingPad.Clock = () => MonotonicClock.Now;
    }

    static string NativeDefaultLabel(string id) => id switch
    {
        "kb.stance.heavy" => "十字键左，连续短按三次",
        "kb.stance.prop" => "十字键上，连续短按三次",
        "kb.stance.poke" => "十字键右，连续短按三次",
        "kb.cloud.toggle" => "十字键下，连续短按三次",
        _ => "",
    };

    static bool NativeOriginal(string id)
    {
        OriginalQueries++;
        string want = NativeDefaultLabel(id);
        if (want.Length == 0) return false;
        var v = ModBindingCore.GetView(id, BindingDevice.Gamepad);
        if (v == null) return false;
        // 缺项与“手动改回默认值”都是旧原生路径；显式改到别处、清空、损坏都走第五组。
        return (v.State == BindingValueState.Unset || v.State == BindingValueState.Explicit) && v.Label == want;
    }

    static bool TeleportEligible(string id)
    {
        if (id == "kb.teleport.landmark") return NavMenu.IsLandmarkLocked;
        if (id == "kb.teleport.interact") return NavMenu.IsInteractLocked;
        if (id == "kb.teleport.enemy") return NavMenu.EnemyLockUsable;
        return true;
    }

    static void InitBindingRuntime(bool typeA = true, Action<MemoryBindingStore>? seed = null,
        MemoryBindingStore? reuseStore = null)
    {
        BindingPad.Stop(); // 同一用例内重新装配多个阶段时先卸载旧端点；取消写在清日志前。
        TypeA = typeA;
        Deny.Clear(); NativeDeny.Clear(); Continuous.Clear(); PressAccept.Clear(); Calls.Clear();
        OnActionCan = OnNativeCan = OnHoldPress = OnActionRun = OnNativeRun = null;
        Store = reuseStore ?? new MemoryBindingStore();
        seed?.Invoke(Store);
        ModBindingCore.ConfigureStore(Store);
        ModBindingCore.SetGamepadTypeAProvider(() => TypeA);
        BindingPad.Clock = () => StanceReplay.NowMs;
        ModBindingCore.Start();
        foreach (var a in ModBindingCore.Actions)
            if (a.SupportsGamepad) Check(ModBindingCore.ClaimForDispatch(a.Id, BindingDevice.Gamepad), "SETUP.claim", "必须能登记 " + a.Id);
        BindingInput.Start();
        Ep = new BindingPadEndpoints
        {
            ActionCanRun = (id, pad, ctx) =>
            {
                Calls.Add($"can:{id}:pad={pad.ToString().ToLowerInvariant()}:ctx={ctx}");
                OnActionCan?.Invoke(id);
                return TeleportEligible(id) && !Deny.Contains(id);
            },
            ActionTryRun = (id, pad) =>
            {
                if (id == "kb.sound.preview") { SettingsMenu.PreviewCurrentSound(); return true; }
                Calls.Add($"run:{id}:pad={pad.ToString().ToLowerInvariant()}");
                OnActionRun?.Invoke(id);
                return true;
            },
            HoldPress = (id, pad, control) =>
            {
                Calls.Add($"press:{id}:pad={pad.ToString().ToLowerInvariant()}:control={control}");
                OnHoldPress?.Invoke(id);
                return PressAccept.Count == 0 || PressAccept.Contains(id);
            },
            HoldRelease = (pad, control) =>
            {
                Calls.Add($"release:pad={pad.ToString().ToLowerInvariant()}:control={control}");
                return true;
            },
            HoldCancel = pad =>
            {
                HoldCancelCalls++; Calls.Add($"cancel:pad={(pad.HasValue ? pad.Value.ToString().ToLowerInvariant() : "both")}");
            },
            HoldIsContinuous = id => Continuous.Contains(id),
            NativeCanRun = (id, pad, ctx) =>
            {
                Calls.Add($"native-can:{id}:pad={pad.ToString().ToLowerInvariant()}:ctx={ctx}");
                OnNativeCan?.Invoke(id);
                return !NativeDeny.Contains(id);
            },
            NativeTryRun = (id, pad) =>
            {
                Calls.Add($"native-run:{id}:pad={pad.ToString().ToLowerInvariant()}");
                OnNativeRun?.Invoke(id);
                return true;
            },
            MenuRevision = () => NavMenu.MenuRevision,
            NativeReset = () => { NativeResetCalls++; Calls.Add("native-reset"); },
            NativeUsesOriginalGesture = NativeOriginal,
        };
        BindingPad.Install(Ep);
    }

    static void Prepare(bool typeA = true)
    {
        PrepareWired();
        GamepadScheme.IsTypeA = typeA;
        InitBindingRuntime(typeA);
    }

    static readonly FKey KUp = EKeys.Gamepad_DPad_Up, KDown = EKeys.Gamepad_DPad_Down,
        KLeft = EKeys.Gamepad_DPad_Left, KRight = EKeys.Gamepad_DPad_Right,
        KA = EKeys.Gamepad_FaceButton_Bottom, KB = EKeys.Gamepad_FaceButton_Right,
        KX = EKeys.Gamepad_FaceButton_Left, KY = EKeys.Gamepad_FaceButton_Top,
        KRB = EKeys.Gamepad_RightShoulder, KL3 = EKeys.Gamepad_LeftThumbstick,
        KR3 = EKeys.Gamepad_RightThumbstick, KStart = EKeys.Gamepad_Special_Right,
        KBack = EKeys.Gamepad_Special_Left;

    static void At(long t) => StanceReplay.At(t);
    static void Down(FKey k, long at) => RawKeyDown(k, at);
    static void Up(FKey k, long at) => RawKeyUp(k, at);
    static void Tap(FKey k, long downAt, long upAt) { Down(k, downAt); Up(k, upAt); }
    static void ATap(long downAt, long upAt) => Tap(KA, downAt, upAt);
    static void BTap(long downAt, long upAt) => Tap(KB, downAt, upAt);
    static void YTap(long downAt, long upAt) => Tap(KY, downAt, upAt);
    static void XTap(long downAt, long upAt) => Tap(KX, downAt, upAt);
    static void RBTap(long downAt, long upAt) => Tap(KRB, downAt, upAt);

    static void Tick(long at, byte lt, byte rt)
    {
        StanceReplay.At(at);
        XInputPoller.TickSimulated(true, lt, rt);
    }
    static void LT(long at, bool down, byte rt = 0) => Tick(at, down ? (byte)255 : (byte)0, rt);
    static void RT(long at, bool down, byte lt = 0) => Tick(at, lt, down ? (byte)255 : (byte)0);

    static string Runs(string prefix = "run:")
        => string.Join(",", Calls.Where(c => c.StartsWith(prefix, StringComparison.Ordinal)).Select(c => c.Split(':')[1]));

    static void ClearCalls() { Calls.Clear(); }

    static void Bind(string id, string encoded)
    {
        Check(ModPadBinding.TryParse(encoded, out var b), "BIND.parse", "测试绑定可解析 " + encoded);
        var r = ModBindingCore.SetGamepadBinding(id, b!);
        Check(r.Ok, "BIND.save", "设置绑定 " + id + " -> " + encoded + " : " + r.Message);
    }

    // 断言真正调用的业务端点（不含 CanRun 资格询问）。
    static string ActualRuns() => Runs("run:") + (Runs("native-run:").Length == 0 ? "" : (Runs("run:").Length == 0 ? "" : ",") + Runs("native-run:"));
    static string AllRuns() => string.Join(",", Calls.Where(c => c.StartsWith("run:", StringComparison.Ordinal) || c.StartsWith("native-run:", StringComparison.Ordinal)).Select(c => c.Split(':')[1]));

    static List<CaseDef> AllCases()
    {
        var c = new List<CaseDef>();
        // Cases are appended in Cases.cs to keep this file focused on the shared harness.
        AddCases(c);
        return c;
    }
}
