using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HarmonyLib;
using WkAccess.A11y;
using WkAccess.A11yMod.Features.Control;
using WkAccess.A11yMod.Patches;
using WkAccess.BM;
using WkAccess.BM.Battle;
using WkAccess.BM.UI;

namespace LockHealthCheck;

internal static partial class Program
{
    static readonly List<CaseRecord> Records = new();
    static readonly string[] ProdFiles =
    {
        "BM/Battle/NativeLockObserver.cs",
        "BM/Battle/LockedEnemyHealthSubscription.cs",
        "A11yMod/Features/Control/LockHealthPolicy.cs",
        "A11yMod/Patches/NativeLockInputPatch.cs",
        "BM/Battle/EnemyRadar.cs",
        "A11y/EnemyHealthAlerts.cs",
    };

    static int Main(string[] args)
    {
        string? reportDir = null;
        string? modRoot = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--report-dir" && i + 1 < args.Length) reportDir = args[++i];
            if (args[i] == "--mod-root" && i + 1 < args.Length) modRoot = args[++i];
        }
        if (string.IsNullOrWhiteSpace(reportDir))
        {
            Console.Error.WriteLine("usage: LockHealthCheck --report-dir DIR [--mod-root CSharpWkAccess]");
            return 4;
        }
        try
        {
            modRoot ??= Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "csharp", "WkAccess"));
            reportDir = Path.GetFullPath(reportDir);
            Directory.CreateDirectory(reportDir);
            var audit = AuditSource(modRoot);
            RunAll();
            int passed = Records.Count(r => r.Passed);
            int failed = Records.Count - passed;
            var data = new
            {
                Total = Records.Count,
                Passed = passed,
                Failed = failed,
                Result = failed == 0 && audit.Passed ? "PASS" : "FAIL",
                SourceAuditPassed = audit.Passed,
                SourceAudit = audit.Lines,
                ProductionSha256 = audit.FileHashes,
                Cases = Records,
            };
            var json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            File.WriteAllText(Path.Combine(reportDir, "results.json"), json, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(reportDir, "source-audit.txt"), string.Join(Environment.NewLine, audit.Lines) + Environment.NewLine, new UTF8Encoding(false));
            var text = new StringBuilder();
            text.AppendLine("AD659-48/49 原生锁敌与血量提醒 专项回放");
            text.AppendLine("总用例=" + Records.Count + " 通过=" + passed + " 失败=" + failed + " 来源审计=" + (audit.Passed ? "PASS" : "FAIL"));
            text.AppendLine("离线替身：引擎 Actor/Attribute/TargetInfo、输入路由、读屏；被链接的六个生产文件均直接编译执行。");
            text.AppendLine();
            foreach (var c in Records)
            {
                text.AppendLine((c.Passed ? "PASS " : "FAIL ") + c.Id + " " + c.Name);
                text.AppendLine("  发声: " + (c.Speech.Count == 0 ? "（无）" : string.Join(" / ", c.Speech)));
                if (!c.Passed) text.AppendLine("  失败: " + c.Error);
                if (!c.Passed && c.Diagnostics.Count > 0) text.AppendLine("  日志: " + string.Join(" | ", c.Diagnostics));
                foreach (var line in c.Timeline) text.AppendLine("  " + line);
            }
            text.AppendLine();
            text.AppendLine("源码审计:");
            foreach (var line in audit.Lines) text.AppendLine("  " + line);
            File.WriteAllText(Path.Combine(reportDir, "report.txt"), text.ToString(), new UTF8Encoding(false));
            Console.WriteLine("LockHealthCheck 用例=" + Records.Count + " 通过=" + passed + " 失败=" + failed + " 来源审计=" + (audit.Passed ? "PASS" : "FAIL"));
            if (failed > 0)
            {
                foreach (var c in Records.Where(r => !r.Passed)) Console.WriteLine("FAIL " + c.Id + " " + c.Name + " :: " + c.Error);
            }
            return failed == 0 && audit.Passed ? 0 : 3;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("LockHealthCheck 工具异常: " + ex);
            return 4;
        }
    }

    static void RunAll()
    {
        EnemyHealthAlerts.Init("fixture");
        AddAlertCases();
        EnemyHealthAlerts.SpeechEnabled = true;
        EnemyHealthAlerts.SetEnabled(false);
        AddThresholdCases();
        AddNativeLockSourceCases();
        AddLifecycleCases();
        AddRadarCases();
    }

    static void Case(string id, string name, Action body)
    {
        var rec = new CaseRecord { Id = id, Name = name };
        try
        {
            ResidentAudio.Clips.Clear();
            if (id.StartsWith("HP")) { EnemyHealthAlerts.SpeechEnabled = false; EnemyHealthAlerts.SetEnabled(false); }
            body();
            rec.Passed = true;
        }
        catch (Exception ex)
        {
            rec.Passed = false;
            rec.Error = ex.GetType().Name + ": " + ex.Message;
        }
        finally
        {
            var sim = Sim.Active;
            if (sim != null) rec.Timeline = sim.Timeline.ToList();
            rec.Speech = A11yTolk.Spoken.Select(s => s.ToString()).ToList();
            rec.Diagnostics = A11yLog.Lines.ToList();
            EnemyRadar.Stop();
            NativeLockObserver.Stop();
            Sim.Active = null;
        }
        Records.Add(rec);
    }

    static void True(bool condition, string what)
    {
        if (!condition) throw new CheckFailedException(what);
    }

    static void Eq<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new CheckFailedException(what + "：期望=" + expected + " 实际=" + actual);
    }

    static void Expect(int mark, params string[] expected)
    {
        var added = A11yTolk.Spoken.Skip(mark).ToList();
        if (added.Count != expected.Length)
            throw new CheckFailedException("新增发声数不符：期望=[" + string.Join(",", expected) + "] 实际=[" + string.Join(",", added.Select(s => s.Text)) + "]");
        for (int i = 0; i < expected.Length; i++)
        {
            if (added[i].Text != expected[i])
                throw new CheckFailedException("第" + (i + 1) + "句不符：期望=" + expected[i] + " 实际=" + added[i].Text);
            if (!added[i].Interrupt) throw new CheckFailedException("即时提示应走 interrupt=true：" + added[i].Text);
        }
    }

    static int Mark => A11yTolk.Spoken.Count;

    static void SetHp(Sim s, Enemy e, float value, string label)
    {
        e.Attr.SetValue(EBGUAttrFloat.Hp, value);
        s.Mark(label + " Hp=" + value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    static void SetMax(Sim s, Enemy e, float value, string label)
    {
        e.Attr.SetValue(EBGUAttrFloat.HpMax, value);
        s.Mark(label + " HpMax=" + value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    sealed class AuditResult
    {
        internal bool Passed;
        internal readonly List<string> Lines = new();
        internal readonly Dictionary<string, string> FileHashes = new();
    }

    static AuditResult AuditSource(string modRoot)
    {
        var a = new AuditResult { Passed = true };
        foreach (string rel in ProdFiles)
        {
            string path = Path.Combine(modRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            True(File.Exists(path), "缺少生产文件 " + rel);
            string bytesHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
            a.FileHashes[rel] = bytesHash;
            string source = File.ReadAllText(path);
            a.Lines.Add(rel + " sha256=" + bytesHash + " lines=" + source.Count(ch => ch == '\n'));
            bool runtimeFile = !rel.Contains("Patches/");
            if (runtimeFile)
            {
                string stripped = Regex.Replace(source, @"//.*", "");
                foreach (string pattern in new[] { @"\bwhile\s*\(", @"\bfor\s*\(", @"\bforeach\s*\(", @"\bTask\s*\.", @"\bnew\s+Thread\b", @"\bThreadPool\b", @"\bTimer\b", @"GameFrameTick", @"\bOnTick\b", @"\bPoll\s*\(", @"\bReadHpPercent\b", @"\bGetAttrValue\b" })
                {
                    bool hit = Regex.IsMatch(stripped, pattern);
                    if (hit) a.Passed = false;
                    a.Lines.Add("  " + rel + " forbidden " + pattern + "=" + (hit ? "FOUND" : "none"));
                }
            }
        }
        string main = File.ReadAllText(Path.Combine(modRoot, "ModMain.cs"));
        int cleanup = main.IndexOf("_harmony.UnpatchAll(HarmonyId)", StringComparison.Ordinal);
        int radar = main.IndexOf("EnemyRadar.Start(modDir, _harmony)", StringComparison.Ordinal);
        int observe = main.IndexOf("NativeLockObserver.Start(", StringComparison.Ordinal);
        bool wired = cleanup >= 0 && radar > cleanup && observe > radar &&
            main.IndexOf("EnemyRadar.Stop()", StringComparison.Ordinal) > observe;
        a.Lines.Add("  EnemyRadar lifecycle=" + wired);
        if (!wired) a.Passed = false;
        string patch = File.ReadAllText(Path.Combine(modRoot, ProdFiles[3].Replace('/', Path.DirectorySeparatorChar)));
        foreach (string required in new[] { "b1.BUIACameraLock", "b1.BUIAAxisCameraLockSwitchTarget", "OnTriggerInputAction", "NativeLockObserver.BeginPlayerLockAction", "NativeLockObserver.CompletePlayerLockAction", "NativeLockObserver.CancelPlayerLockAction" })
        {
            bool hit = patch.Contains(required, StringComparison.Ordinal);
            if (!hit) a.Passed = false;
            a.Lines.Add("  NativeLockInputPatch required " + required + "=" + (hit ? "yes" : "MISSING"));
        }
        string? lockPath = Path.GetDirectoryName(modRoot) is string parent
            ? Path.Combine(parent, "WkAccess", "A11yMod", "GameTargetLock.cs") : null;
        // modRoot 本身以 WkAccess 结尾，parent 是 csharp；兼容本仓目录结构。
        lockPath = Path.Combine(modRoot, "A11yMod", "GameTargetLock.cs");
        if (File.Exists(lockPath))
        {
            string gt = File.ReadAllText(lockPath);
            int tags = Regex.Matches(gt, @"using\s*\(NativeLockObserver\.UseProgrammaticSource\(\)\)").Count;
            a.Lines.Add("  GameTargetLock programmatic source tags=" + tags);
            if (tags != 2) a.Passed = false;
        }
        else { a.Passed = false; a.Lines.Add("  GameTargetLock missing for source-tag audit"); }
        return a;
    }

    static void AddAlertCases()
    {
        void Sounds(params string[] expected)
        {
            True(ResidentAudio.Clips.Select(x => x.File).SequenceEqual(expected), "出声文件或次数不符");
            True(ResidentAudio.Clips.All(x => x.Gain == 0.5f), "默认增益必须为50%");
        }
        Case("HP01", "默认双关，锁敌名称照报", () =>
        {
            var s = new Sim(); var e = s.AddEnemy("黑熊精");
            s.PressLock(Device.Gamepad, e);
            SetHp(s, e, 50, "半血"); SetHp(s, e, 10, "濒死");
            Expect(0, "黑熊精已锁定。"); Sounds();
        });
        Case("HP02", "仅音效，半血与危急含等号，回血不重复", () =>
        {
            EnemyHealthAlerts.SetEnabled(true);
            var s = new Sim(false); var e = s.AddEnemy("黑熊精", 10000, 10000);
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 5001, "略高"); Sounds();
            SetHp(s, e, 5000, "半血"); SetHp(s, e, 2500, "重伤");
            SetHp(s, e, 2001, "略高"); Sounds("health50.wav");
            SetHp(s, e, 2000, "危急"); Sounds("health50.wav", "health20.wav");
            SetHp(s, e, 8000, "恢复"); SetHp(s, e, 900, "濒死");
            Sounds("health50.wav", "health20.wav"); Expect(0);
        });
        Case("HP03", "双开，跨档只给最深档", () =>
        {
            EnemyHealthAlerts.SpeechEnabled = true; EnemyHealthAlerts.SetEnabled(true);
            var s = new Sim(false); var e = s.AddEnemy("黑熊精");
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 9, "跨档"); Expect(0, "黑熊精濒死。"); Sounds("health20.wav");
        });
        Case("HP04", "首次残血与直接击杀均不提醒", () =>
        {
            EnemyHealthAlerts.SpeechEnabled = true; EnemyHealthAlerts.SetEnabled(true);
            var s = new Sim(false); var e = s.AddEnemy("黑熊精", 16);
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 14, "仍危急"); SetHp(s, e, 0, "击杀"); Expect(0); Sounds();
        });
        Case("HP05", "关闭期间过档再开不补报，仍能听下一档", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精");
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 45, "静默过档");
            EnemyHealthAlerts.SpeechEnabled = true; EnemyHealthAlerts.SetEnabled(true);
            SetHp(s, e, 43, "不补报"); Expect(0); Sounds();
            SetHp(s, e, 25, "只念重伤"); Expect(0, "黑熊精重伤。"); Sounds();
            SetHp(s, e, 20, "只响危急"); Expect(0, "黑熊精重伤。"); Sounds("health20.wav");
        });
        Case("HP06", "只开语音，三档保持原样", () =>
        {
            EnemyHealthAlerts.SpeechEnabled = true;
            var s = new Sim(false); var e = s.AddEnemy("黑熊精");
            s.AutoWriteManual(e); s.StartSession();
            foreach (var hp in new[] { 50, 25, 20, 10 }) SetHp(s, e, hp, "降血");
            Expect(0, "黑熊精半血。", "黑熊精重伤。", "黑熊精濒死。"); Sounds();
        });
    }

    static void AddThresholdCases()
    {
        Case("A01", "半血边界：略高不报，等于50%报半血", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精", 10000, 10000);
            s.AutoWriteManual(e); s.StartSession(); s.Mark("初始满血静默");
            Expect(0);
            SetHp(s, e, 5001, "50.01%");
            Expect(0);
            SetHp(s, e, 5000, "恰50%");
            Expect(0, "黑熊精半血。");
        });
        Case("A02", "半血边界：略低49.99%报半血", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精", 10000, 10000);
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 4999, "49.99%");
            Expect(0, "黑熊精半血。");
        });
        Case("A03", "25.01%只落到半血档；再降到恰25%只报更深的重伤", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精", 10000, 10000);
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 2501, "25.01%"); Expect(0, "黑熊精半血。");
            SetHp(s, e, 2500, "恰25%");
            Expect(1, "黑熊精重伤。");
        });
        Case("A04", "重伤边界：略低24.99%只报重伤", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精", 10000, 10000);
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 2499, "24.99%");
            Expect(0, "黑熊精重伤。");
        });
        Case("A05", "10.01%只落到重伤档；再降到恰10%只报更深的濒死", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精", 10000, 10000);
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 1001, "10.01%"); Expect(0, "黑熊精重伤。");
            SetHp(s, e, 1000, "恰10%");
            Expect(1, "黑熊精濒死。");
        });
        Case("A06", "濒死边界：略低9.99%报濒死", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精", 10000, 10000);
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 999, "9.99%");
            Expect(0, "黑熊精濒死。");
            Eq(1, e.Attr.EffectiveHandlers, "濒死仍活着时监听应保留");
        });
        Case("A07", "100→9→0：只报濒死，随后零血死亡退订", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精");
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 9, "跨三档到9%");
            Expect(0, "黑熊精濒死。");
            SetHp(s, e, 0, "直接击杀");
            Expect(1);
            Eq(0, e.Attr.EffectiveHandlers, "死亡后旧属性监听应为0");
        });
        Case("A08", "100→0：直接击杀不报伤势并立即退订", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精");
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 0, "直接击杀");
            Expect(0);
            Eq(0, e.Attr.EffectiveHandlers, "直接击杀也须立即退订");
        });
        Case("A09", "初锁20%静默建基线；20→10只报濒死", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精", 20, 100);
            s.AutoWriteManual(e); s.StartSession(); s.Mark("初锁20%");
            Expect(0);
            SetHp(s, e, 10, "10%");
            Expect(0, "黑熊精濒死。");
        });
        Case("A10", "初锁50%静默；回血后再降到50%不重报", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精", 50, 100);
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 80, "回血80%"); SetHp(s, e, 50, "再次50%");
            Expect(0);
        });
        Case("A11", "初锁10%静默并占最深档；回满再降10%仍不报", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精", 10, 100);
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 100, "回满"); SetHp(s, e, 10, "再次10%");
            Expect(0);
        });
        Case("A12", "回血不重置记忆；更深的首次档仍可报", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精");
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 50, "首次半血"); SetHp(s, e, 80, "回血");
            SetHp(s, e, 45, "再次半血"); SetHp(s, e, 25, "首次重伤");
            SetHp(s, e, 60, "回血"); SetHp(s, e, 20, "再次重伤");
            Expect(0, "黑熊精半血。", "黑熊精重伤。");
        });
        Case("A13", "三档各报一次；同一档重复下降不再报", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精");
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 50, "50%"); SetHp(s, e, 40, "40%");
            SetHp(s, e, 25, "25%"); SetHp(s, e, 20, "20%");
            SetHp(s, e, 10, "10%"); SetHp(s, e, 5, "5%");
            Expect(0, "黑熊精半血。", "黑熊精重伤。", "黑熊精濒死。");
        });
        Case("A14", "一次从满血降到24%只报最深的重伤；跳过半血以后不补", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精");
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 24, "跨半血和重伤到24%");
            Expect(0, "黑熊精重伤。");
            SetHp(s, e, 80, "回血"); SetHp(s, e, 20, "再次重伤");
            SetHp(s, e, 10, "首次濒死");
            Expect(1, "黑熊精濒死。");
        });
        Case("A15", "无效浮点/负值/超上限不当满血或零血，也不报伤势", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精",60,100);
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, float.NaN, "NaN");
            SetHp(s, e, -1, "负血");
            SetHp(s, e, 101, "超上限");
            SetHp(s, e, float.PositiveInfinity, "正无穷");
            SetHp(s, e, float.NegativeInfinity, "负无穷");
            SetHp(s, e, 60, "恢复可靠60%");
            SetMax(s, e, float.NaN, "HpMax NaN");
            SetMax(s, e, float.PositiveInfinity, "HpMax 正无穷");
            SetMax(s, e, 100, "HpMax恢复");
            Expect(0);
            SetHp(s, e, 50, "可靠降到50%");
            Expect(0, "黑熊精半血。");
        });
        Case("A16", "首次数值无效不建基线；首次可靠读数静默，下一个深档才报", () =>
        {
            var s = new Sim(); var e = s.AddEnemy("黑熊精", float.NaN, 100);
            s.AutoWriteManual(e);
            Eq(1, e.Attr.EffectiveHandlers, "坏首值仍保留唯一订阅等首个可靠值");
            Expect(0);
            SetHp(s, e, 50, "首次可靠值50%");
            Expect(0);
            SetHp(s, e, 25, "首次降到25%");
            Expect(0, "黑熊精重伤。");
        });
        Case("A17", "零上限是无效值；上限恢复后首个可靠值静默建基线", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精", 100, 0);
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 50, "零上限下降血到50"); Expect(0);
            SetMax(s, e, 100, "上限恢复100，此时50%"); Expect(0);
            SetHp(s, e, 25, "降到25%");
            Expect(0, "黑熊精重伤。");
        });
        Case("A18", "绑定时零血不当满血也不冒充死亡；首个可靠值静默", () =>
        {
            var s = new Sim(); var e = s.AddEnemy("黑熊精", 0, 100);
            s.AutoWriteManual(e);
            Eq(1, e.Attr.EffectiveHandlers, "零血首值应保留订阅待可靠值");
            SetHp(s, e, 50, "首次可靠50%"); Expect(0);
            SetHp(s, e, 25, "降到25%");
            Expect(0, "黑熊精重伤。");
        });
        Case("A19", "最大值改变按新上限重算未取整比例", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精", 100, 100);
            s.AutoWriteManual(e); s.StartSession();
            SetMax(s, e, 200, "上限升到200→恰50%");
            Expect(0, "黑熊精半血。");
            SetMax(s, e, 300, "上限升到300→33.3%，已报档不重复"); Expect(1);
            SetMax(s, e, 400, "上限升到400→恰25%");
            Expect(1, "黑熊精重伤。");
        });
        Case("A20", "非血量属性不读取血量、不改变档位", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精");
            s.AutoWriteManual(e); s.StartSession();
            int reads = e.Attr.GetValueCalls;
            e.Attr.SetValue(EBGUAttrFloat.Atk, 1); e.Attr.SetValue(EBGUAttrFloat.Stamina, 0);
            s.Mark("仅改攻击/气力");
            Eq(reads, e.Attr.GetValueCalls, "非 Hp/HpMax 的通知不应读取属性");
            Expect(0);
            SetHp(s, e, 50, "之后真实降血");
            Expect(0, "黑熊精半血。");
        });
        Case("A21", "重复血值通知/相同值不重复报同一档", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("黑熊精");
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 50, "首次50%"); Expect(0, "黑熊精半血。");
            var handler = e.Attr.SnapshotHandlers().Single();
            handler((int)EBGUAttrFloat.Hp, 50, 50);
            handler((int)EBGUAttrFloat.Hp, 50, 50);
            e.Attr.SetValue(EBGUAttrFloat.Hp, 50);
            Expect(1);
        });
        Case("A22", "急报名字首尾空白折叠；空名使用敌人兜底", () =>
        {
            var s = new Sim(false); var e = s.AddEnemy("   ", 100, 100);
            s.AutoWriteManual(e); s.StartSession();
            SetHp(s, e, 25, "空名重伤");
            Expect(0, "敌人重伤。");
        });
    }

    static void AddNativeLockSourceCases()
    {
        Case("B01", "键鼠改键经原生锁定动作首次锁上黑熊精：报名字并静默建血量基线", () =>
        {
            var s = new Sim(); var e = s.AddEnemy("黑熊精");
            s.FollowLockEnabled = false; s.Mark("跟随锁定关");
            s.PressLock(Device.Keyboard, e);
            Expect(0, "黑熊精已锁定。");
            Eq(1, e.Attr.EffectiveHandlers, "锁上后应有且仅有一个血量监听");
            Eq(0, e.Attr.GetValueCalls - 2, "绑定基线读两次（Hp/HpMax），不报伤势");
        });
        Case("B02", "手柄改键经同一原生动作首次锁上：同一短句，不另开按键监听", () =>
        {
            var s = new Sim(); var e = s.AddEnemy("黑熊精");
            s.FollowLockEnabled = true; s.Mark("跟随锁定开");
            s.PressLock(Device.Gamepad, e);
            Expect(0, "黑熊精已锁定。");
            Eq(1, e.Attr.EffectiveHandlers, "手柄锁定也订同一属性");
            True(s.DeviceTrace.SequenceEqual(new[] { "Gamepad:CameraLock" }), "设备路由证据");
        });
        Case("B03", "键鼠原生换敌A→B：各报一次且先退A再订B", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精"); var b = s.AddEnemy("凌虚子");
            s.PressLock(Device.Keyboard, a); Expect(0, "黑熊精已锁定。");
            int mark = Mark; int aUnbind = a.Attr.UnbindCalls;
            s.PressSwitch(Device.Keyboard, b);
            Expect(mark, "凌虚子已锁定。");
            Eq(aUnbind + 1, a.Attr.UnbindCalls, "切换时旧目标A退订一次");
            Eq(0, a.Attr.EffectiveHandlers, "A监听清零"); Eq(1, b.Attr.EffectiveHandlers, "B唯一监听");
        });
        Case("B04", "手柄换敌轴A→B：同样只补报新敌名字", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精"); var b = s.AddEnemy("白衣秀士");
            s.PressLock(Device.Gamepad, a); Expect(0, "黑熊精已锁定。");
            int mark = Mark; s.PressSwitch(Device.Gamepad, b);
            Expect(mark, "白衣秀士已锁定。");
            Eq(0, a.Attr.EffectiveHandlers, "旧A退订"); Eq(1, b.Attr.EffectiveHandlers, "新B唯一");
        });
        Case("B05", "原生锁定按下后选不到目标：不报", () =>
        {
            var s = new Sim();
            s.PressLock(Device.Keyboard, null);
            Expect(0);
            Eq(0, s.Enemies.Sum(e => e.Attr.EffectiveHandlers), "失败不建血量监听");
        });
        Case("B06", "手动锁中再按原生锁定键是解锁：不把取消当新锁定", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            s.PressLock(Device.Gamepad, a); Expect(0, "黑熊精已锁定。");
            int mark = Mark; s.PressLock(Device.Gamepad, a);
            Expect(mark);
            Eq(0, a.Attr.EffectiveHandlers, "解锁立即退订");
        });
        Case("B07", "初始化时已经锁着：只建血量基线，不补报已锁定", () =>
        {
            var s = new Sim(false); var a = s.AddEnemy("黑熊精", 40, 100);
            s.AutoWriteManual(a); s.StartSession(); s.Mark("带已有原生锁启动");
            Expect(0); Eq(1, a.Attr.EffectiveHandlers, "已有锁仍须监听");
        });
        Case("B08", "自动镜头改写Manual：不补报名字，只静默接血量监听", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精", 40, 100);
            s.AutoWriteManual(a);
            Expect(0); Eq(1, a.Attr.EffectiveHandlers, "自动镜头真锁也应订血量");
        });
        Case("B09", "只有Auto软目标、不是真锁：不播名字也不订血", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            s.AutoSoftOnly(a);
            Expect(0); Eq(0, a.Attr.EffectiveHandlers, "Auto软目标不是手动原生锁");
        });
        Case("B10", "同一敌人换部位/重建TargetInfo对象：不报已锁定也不重绑", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            s.PressLock(Device.Keyboard, a); Expect(0, "黑熊精已锁定。");
            int mark = Mark; int bind = a.Attr.BindCalls, unbind = a.Attr.UnbindCalls;
            s.SetTarget(a.Actor, ELockTargetWayType.Manual); s.Mark("同Actor新Info(换部位)");
            Expect(mark); Eq(bind, a.Attr.BindCalls, "不重复绑定"); Eq(unbind, a.Attr.UnbindCalls, "不先退仍同Actor的监听");
        });
        Case("B11", "同名不同实体：按实例切换而非按名字去重", () =>
        {
            var s = new Sim(); var a1 = s.AddEnemy("黑熊精"); var a2 = s.AddSameNamedTwin("黑熊精");
            s.PressLock(Device.Keyboard, a1); Expect(0, "黑熊精已锁定。");
            int mark = Mark; s.PressSwitch(Device.Keyboard, a2);
            Expect(mark, "黑熊精已锁定。");
            Eq(0, a1.Attr.EffectiveHandlers, "旧实体A1退订"); Eq(1, a2.Attr.EffectiveHandlers, "新实体A2被订阅");
        });
        Case("B12", "跟随锁定关：自动镜头换锁仍不触发新的名字补报", () =>
        {
            var s = new Sim(); s.FollowLockEnabled = false; s.Mark("跟随开关=关");
            var a = s.AddEnemy("黑熊精"); s.AutoWriteManual(a);
            Expect(0); Eq(1, a.Attr.EffectiveHandlers, "跟随关不影响49真实敌人订阅");
        });
        Case("B13", "跟随锁定开：自动换锁只在旧反馈那边说话，新补报不重复", () =>
        {
            var s = new Sim(); s.FollowLockEnabled = true; s.Mark("跟随开关=开");
            var a = s.AddEnemy("黑熊精"); s.AutoWriteManual(a);
            Expect(0); Eq(1, a.Attr.EffectiveHandlers, "跟随开也不改变新功能归属");
        });
        Case("B14", "MOD主动调原生入口成功：只静默跟血，不冒充玩家已锁定", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            s.ProgrammaticNative(a);
            Expect(0); Eq(1, a.Attr.EffectiveHandlers, "MOD原生锁仍是真锁，应订血");
        });
        Case("B15", "失锁后跟随自动回锁：程序化再次原生锁定不报名字", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            s.AutoWriteManual(a); s.ClearLock("自动失锁");
            Eq(0, a.Attr.EffectiveHandlers, "失锁退旧");
            s.ProgrammaticNative(a);
            Expect(0); Eq(1, a.Attr.EffectiveHandlers, "回锁订新基线");
        });
        Case("B16", "MOD主动解锁保留自己的既有反馈，新规则不另报", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            s.PressLock(Device.Keyboard, a); Expect(0, "黑熊精已锁定。");
            int mark = Mark; s.ProgrammaticNative(null);
            Expect(mark); Eq(0, a.Attr.EffectiveHandlers, "解锁退订");
        });
        Case("B17", "玩家动作内嵌套MOD程序化改目标：本次归属整次否决，无玩家补报", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精"); var b = s.AddEnemy("凌虚子");
            s.PressLockWithNestedProgrammatic(Device.Keyboard, a, b);
            Expect(0);
            Eq(0, a.Attr.EffectiveHandlers, "中途A退订"); Eq(1, b.Attr.EffectiveHandlers, "最终仅跟B");
        });
        Case("B18", "原生动作抛错由Finalizer撤销归属，不报；下一正常输入不受污染", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            s.ThrowFromNativeForFinalizer(Device.Keyboard); Expect(0);
            s.PressLock(Device.Gamepad, a); Expect(0, "黑熊精已锁定。");
        });
        Case("B19", "剧情CG或不在游戏中：原生提交也不补报；恢复后正常", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            CgSpeaker.IsInCg = true; s.PressLock(Device.Keyboard, a); Expect(0);
            Eq(1, a.Attr.EffectiveHandlers, "CG不让属性监听丢失，只静音名字");
            CgSpeaker.IsInCg = false; s.ProgrammaticNative(null);
            GameState.IsInGame = false; s.PressLock(Device.Keyboard, a); Expect(0);
            GameState.IsInGame = true; s.ProgrammaticNative(null);
            s.PressLock(Device.Gamepad, a); Expect(0, "黑熊精已锁定。");
        });
        Case("B20", "仅有Auto软目标A，尚未锁定；第一次主动锁定A要报一次", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            s.AutoSoftOnly(a); int mark = Mark;
            s.PressLock(Device.Keyboard, a);
            Expect(mark, "黑熊精已锁定。"); Eq(1, a.Attr.EffectiveHandlers, "成为真锁后才订阅");
        });
        Case("B21", "Auto软目标是A，玩家原生动作改锁到B：确为换敌，报B", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精"); var b = s.AddEnemy("凌虚子");
            s.AutoSoftOnly(a);
            s.PressLock(Device.Keyboard, b);
            Expect(0, "凌虚子已锁定。");
            Eq(0, a.Attr.EffectiveHandlers, "不跟Auto软目标A"); Eq(1, b.Attr.EffectiveHandlers, "只跟真锁B");
        });
        Case("B22", "解锁后再次手动锁同一敌：每次成功锁定仍提示，不按敌人姓名永久去重", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            s.PressLock(Device.Keyboard, a); Expect(0, "黑熊精已锁定。");
            int mark = Mark; s.PressLock(Device.Keyboard, a); Expect(mark);
            s.PressLock(Device.Gamepad, a); Expect(mark, "黑熊精已锁定。");
            Eq(1, a.Attr.EffectiveHandlers, "重新锁定仍只有一份监听");
        });
    }

    static void AddLifecycleCases()
    {
        Case("C01", "锁中只订该目标一份属性；失锁立即退订，玩家目标通知保留", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            s.PressLock(Device.Keyboard, a); Expect(0, "黑熊精已锁定。");
            Eq(1, a.Attr.EffectiveHandlers, "目标属性唯一监听");
            Eq(1, s.Targets.EffectiveHandlers, "玩家目标变化唯一监听");
            Eq(1, s.Events.EffectiveHandlers, "换角事件唯一监听");
            int mark = Mark; s.PressLock(Device.Keyboard, a);
            Expect(mark); Eq(0, a.Attr.EffectiveHandlers, "失锁立即退订属性");
            Eq(1, s.Targets.EffectiveHandlers, "目标变化订阅仍在，等下一次锁");
        });
        Case("C02", "换敌先退旧再订新：调用顺序/有效数时间线", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精"); var b = s.AddEnemy("凌虚子");
            s.PressLock(Device.Keyboard, a); Expect(0, "黑熊精已锁定。");
            int au = a.Attr.UnbindCalls, bb = b.Attr.BindCalls, mark = Mark;
            s.PressSwitch(Device.Keyboard, b);
            Expect(mark, "凌虚子已锁定。");
            Eq(au + 1, a.Attr.UnbindCalls, "旧目标先退订"); Eq(bb + 1, b.Attr.BindCalls, "新目标只订一次");
            Eq(0, a.Attr.EffectiveHandlers, "旧有效0"); Eq(1, b.Attr.EffectiveHandlers, "新有效1");
        });
        Case("C03", "同名异体各有独立订阅和档位，不会共享半血/重伤记忆", () =>
        {
            var s = new Sim(); var a1 = s.AddEnemy("黑熊精"); var a2 = s.AddSameNamedTwin("黑熊精");
            s.PressLock(Device.Keyboard, a1); Expect(0, "黑熊精已锁定。");
            SetHp(s, a1, 50, "A1半血"); Expect(1, "黑熊精半血。");
            int mark = Mark; s.PressSwitch(Device.Gamepad, a2);
            Expect(mark, "黑熊精已锁定。");
            Eq(0, a1.Attr.EffectiveHandlers, "A1退订"); Eq(1, a2.Attr.EffectiveHandlers, "A2独立监听");
            SetHp(s, a2, 25, "A2初降25%"); Expect(mark + 1, "黑熊精重伤。");
            Eq(0, a1.Attr.EffectiveHandlers, "A1仍退订"); Eq(1, a2.Attr.EffectiveHandlers, "A2仍只有1监听且A1历史未被消耗");
        });
        Case("C04", "A→B→A无时间窗快切：A仍活则保留已报档，监听只在一只身上", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精"); var b = s.AddEnemy("凌虚子");
            s.PressLock(Device.Keyboard, a); Expect(0, "黑熊精已锁定。");
            SetHp(s, a, 40, "A半血"); Expect(1, "黑熊精半血。");
            int mark = Mark; s.PressSwitch(Device.Keyboard, b); Expect(mark, "凌虚子已锁定。");
            Eq(0, a.Attr.EffectiveHandlers, "切到B后A退订"); Eq(1, b.Attr.EffectiveHandlers, "B监听");
            s.PressSwitch(Device.Gamepad, a); Expect(mark + 1, "黑熊精已锁定。");
            Eq(1, a.Attr.EffectiveHandlers, "切回A重新监听"); Eq(0, b.Attr.EffectiveHandlers, "B退订");
            SetHp(s, a, 25, "A更深的重伤"); Expect(mark + 2, "黑熊精重伤。");
        });
        Case("C05", "切换后旧目标的迟到回调不发声、不污染新目标", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精"); var b = s.AddEnemy("凌虚子");
            s.AutoWriteManual(a);
            SetHp(s, a, 40, "A半血"); Expect(0, "黑熊精半血。");
            var lateOldHandler = a.Attr.SnapshotHandlers().Single();
            int mark = Mark; s.PressSwitch(Device.Keyboard, b); Expect(mark, "凌虚子已锁定。");
            mark = Mark;
            a.Attr.SetValue(EBGUAttrFloat.Hp, 20);
            lateOldHandler((int)EBGUAttrFloat.Hp, 40, 20);
            Expect(mark);
            Eq(0, a.Attr.EffectiveHandlers, "A退订"); Eq(1, b.Attr.EffectiveHandlers, "B保持唯一");
            SetHp(s, b, 25, "B降到25%"); Expect(mark, "凌虚子重伤。");
        });
        Case("C06", "旧目标退订抛错：先关活门仍让迟到回调静默，新目标照常", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精"); var b = s.AddEnemy("凌虚子");
            s.AutoWriteManual(a); a.Attr.ThrowBeforeUnbind = true;
            SetHp(s, a, 40, "A半血"); Expect(0, "黑熊精半血。");
            int mark = Mark; s.PressSwitch(Device.Keyboard, b); Expect(mark, "凌虚子已锁定。");
            Eq(1, a.Attr.EffectiveHandlers, "替身原生未移除旧委托");
            mark = Mark; SetHp(s, a, 20, "A旧委托仍被发布者调用"); Expect(mark);
            SetHp(s, b, 25, "B降到25%"); Expect(mark, "凌虚子重伤。");
        });
        Case("C07", "属性绑定在添加前抛错：无监听无输出；下一次真实目标事件重试并静默建基线", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            a.Attr.ThrowBeforeBind = true; s.AutoWriteManual(a);
            Eq(0, a.Attr.EffectiveHandlers, "失败后无监听"); Expect(0);
            a.Attr.ThrowBeforeBind = false;
            s.SetTarget(a.Actor, ELockTargetWayType.Manual); s.Mark("同目标真实换部位事件重试");
            Eq(1, a.Attr.EffectiveHandlers, "重试成功"); Eq(2, a.Attr.BindCalls, "绑定尝试两次");
            Expect(0);
            SetHp(s, a, 50, "重试后的降血"); Expect(0, "黑熊精半血。");
        });
        Case("C08", "属性绑定添加后抛错：用同一委托撤回已装处理器，不留半订阅；重试成功", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            a.Attr.ThrowAfterBind = true; s.AutoWriteManual(a);
            Eq(0, a.Attr.EffectiveHandlers, "半途失败已撤回"); Eq(1, a.Attr.UnbindCalls, "撤回使用同一委托"); Expect(0);
            a.Attr.ThrowAfterBind = false;
            s.SetTarget(a.Actor, ELockTargetWayType.Manual);
            Eq(1, a.Attr.EffectiveHandlers, "重试单监听"); Eq(2, a.Attr.BindCalls, "绑定两次");
            Expect(0);
            SetHp(s, a, 25, "降25%"); Expect(0, "黑熊精重伤。");
        });
        Case("C09", "绑定后首次读数抛错：保留唯一订阅，不冒充满血；首个可靠回调静默建基线", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            a.Attr.ThrowOnGetValue = true;
            s.AutoWriteManual(a); s.Mark("首次读数异常");
            Eq(1, a.Attr.EffectiveHandlers, "订阅仍只有一份"); Expect(0);
            a.Attr.ThrowOnGetValue = false;
            SetHp(s, a, 50, "首个可靠回调50%"); Expect(0);
            SetHp(s, a, 25, "之后降到25%"); Expect(0, "黑熊精重伤。");
        });
        Case("C10", "三重清锁/重复清锁：一次退订、不报失锁、不重复退订", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            s.PressLock(Device.Keyboard, a); Expect(0, "黑熊精已锁定。");
            SetHp(s, a, 50, "半血"); Expect(1, "黑熊精半血。");
            int mark = Mark; int before = a.Attr.UnbindCalls;
            s.ClearLock("原生三重清锁");
            Eq(3, s.NativeClearSignals, "本次原生清锁共三条通知");
            Eq(before + 1, a.Attr.UnbindCalls, "只退订一次"); Eq(0, a.Attr.EffectiveHandlers, "退订清零"); Expect(mark);
            s.ClearLock("游戏重复清锁通知");
            Eq(before + 1, a.Attr.UnbindCalls, "重复清锁不重复退订"); Eq(6, s.NativeClearSignals, "两轮共六条");
            Expect(mark);
        });
        Case("C11", "血量归零立即退订；旧目标停血回调不能污染随后自动锁定的B", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精"); var b = s.AddEnemy("凌虚子");
            s.AutoWriteManual(a);
            SetHp(s, a, 40, "A半血"); Expect(0, "黑熊精半血。");
            var oldA = a.Attr.SnapshotHandlers().Single(); int mark = Mark;
            SetHp(s, a, 0, "A死亡"); Eq(0, a.Attr.EffectiveHandlers, "零血立即退订"); Expect(mark);
            s.AutoWriteManual(b); s.Mark("自动切到B");
            Eq(1, b.Attr.EffectiveHandlers, "B静默建基线"); Expect(mark);
            SetHp(s, a, 10, "旧A尸体迟到通知"); oldA((int)EBGUAttrFloat.Hp, 0, 10); Expect(mark);
            SetHp(s, b, 25, "B重伤"); Expect(mark, "凌虚子重伤。");
        });
        Case("C12", "销毁的旧命清掉档位记录；同名新实体新生命重新建基线并提示", () =>
        {
            var s = new Sim(); var oldLife = s.AddEnemy("黑熊精");
            s.PressLock(Device.Keyboard, oldLife); Expect(0, "黑熊精已锁定。");
            SetHp(s, oldLife, 40, "旧命半血"); Expect(1, "黑熊精半血。");
            oldLife.Actor.IsDestroyed = true; int mark = Mark;
            s.ClearLock("销毁后清锁"); Expect(mark); Eq(0, oldLife.Attr.EffectiveHandlers, "旧命退订");
            var newLife = s.AddEnemy("黑熊精");
            s.PressLock(Device.Keyboard, newLife); Expect(mark, "黑熊精已锁定。");
            SetHp(s, newLife, 50, "新命半血"); Expect(mark + 1, "黑熊精半血。");
            Eq(oldLife.Actor == newLife.Actor, false, "同名新实体必须是不同实例");
            Eq(1, newLife.Attr.EffectiveHandlers, "新命一份监听");
        });
        Case("C13", "变身/换玩家：旧角色事件和属性全退；仍活的同敌保留已报档，新角色静默接回", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            s.PressLock(Device.Keyboard, a); Expect(0, "黑熊精已锁定。");
            SetHp(s, a, 40, "A半血"); Expect(1, "黑熊精半血。");
            var oldPlayer = s.Player; var oldTargets = s.Targets; int mark = Mark;
            s.ReplacePlayerWithoutEvent("化身", destroyOld: true);
            s.AutoWriteManual(a); // 新角色已经带着同一只活敌的锁，尚未通知观察器
            s.EmitPawnChanged();
            Expect(mark);
            Eq(0, oldTargets.EffectiveHandlers, "旧玩家目标事件已退订");
            Eq(1, s.Targets.EffectiveHandlers, "新玩家目标事件仅一份");
            Eq(1, a.Attr.EffectiveHandlers, "同一活敌新角色仍只一份监听");
            SetHp(s, a, 25, "新角色降到25%");
            Expect(mark, "黑熊精重伤。");
            True(oldPlayer != s.Player, "玩家对象确实换了");
        });
        Case("C14", "换图重启：旧世界集合/旧目标/旧回调全部退出，新世界同输入正常提示与监听", () =>
        {
            var s = new Sim(); var oldA = s.AddEnemy("旧图黑熊精");
            s.PressLock(Device.Keyboard, oldA); Expect(0, "旧图黑熊精已锁定。");
            SetHp(s, oldA, 40, "旧图半血"); Expect(1, "旧图黑熊精半血。");
            var oldEvents = s.Events; var oldTargets = s.Targets; int mark = Mark;
            oldA.Actor.IsDestroyed = true; oldA.Actor.Dead = true;
            s.ChangeWorldCollection();
            Eq(0, oldA.Attr.EffectiveHandlers, "旧图属性退订"); Eq(0, oldTargets.EffectiveHandlers, "旧图玩家目标退订");
            Expect(mark);
            var newA = s.AddEnemy("新图黑熊精");
            s.PressLock(Device.Gamepad, newA);
            Expect(mark, "新图黑熊精已锁定。");
            Eq(1, s.NewEvents.EffectiveHandlers, "新世界换角事件一份");
            Eq(0, oldEvents.EffectiveHandlers, "旧世界换角事件已退");
            Eq(1, newA.Attr.EffectiveHandlers, "新图目标监听"); Eq(0, oldA.Attr.EffectiveHandlers, "旧图目标仍为0");
        });
        Case("C15", "重复初始化：旧订阅先退、历史重置；不叠监听、不补报，下一档只报一次", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            s.PressLock(Device.Keyboard, a); Expect(0, "黑熊精已锁定。");
            int mark = Mark; s.StartSession(); s.Mark("同一线程再次Start");
            Expect(mark); Eq(1, a.Attr.EffectiveHandlers, "属性仍一份"); Eq(1, s.Targets.EffectiveHandlers, "目标事件一份"); Eq(1, s.Events.EffectiveHandlers, "换角事件一份");
            SetHp(s, a, 50, "重初始化后降50%"); Expect(mark, "黑熊精半血。");
            SetHp(s, a, 49, "同一档再降"); Expect(mark + 1);
        });
        Case("C16", "卸载Stop：先作废旧会话，再退属性/目标/换角；之后旧回调无输出", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            s.PressLock(Device.Keyboard, a); Expect(0, "黑熊精已锁定。");
            SetHp(s, a, 40, "半血"); Expect(1, "黑熊精半血。");
            var oldHandler = a.Attr.SnapshotHandlers().Single(); int mark = Mark;
            NativeLockObserver.Stop(); s.Mark("Stop后");
            Eq(0, a.Attr.EffectiveHandlers, "属性退订"); Eq(0, s.Targets.EffectiveHandlers, "目标事件退订"); Eq(0, s.Events.EffectiveHandlers, "换角事件退订");
            a.Attr.SetValue(EBGUAttrFloat.Hp, 20); oldHandler((int)EBGUAttrFloat.Hp, 40, 20);
            s.SetTarget(a.Actor, ELockTargetWayType.Manual);
            Expect(mark); Eq(0, a.Attr.EffectiveHandlers, "旧会话不可被再唤醒");
        });
        Case("C17", "Stop时退订抛错：旧委托即使残留也已成静默墓碑，不再读血/发声", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精");
            s.AutoWriteManual(a); a.Attr.ThrowBeforeUnbind = true;
            NativeLockObserver.Stop(); s.Mark("Stop退订失败");
            Eq(1, a.Attr.EffectiveHandlers, "替身原生未移除旧委托"); Eq(0, s.Targets.EffectiveHandlers, "其他退订未被阻断");
            int reads = a.Attr.GetValueCalls;
            SetHp(s, a, 20, "墓碑回调收到Hp变化");
            Expect(0); Eq(reads, a.Attr.GetValueCalls, "报废订阅不应再读取血量");
        });
        Case("C18", "空闲时不会自行读取血量：无事件、无时间推进后读计数与输出不变", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精"); s.AutoWriteManual(a); s.Mark("基线后");
            int reads = a.Attr.GetValueCalls, bind = a.Attr.BindCalls;
            for (int i = 0; i < 10000; i++) { }
            Eq(reads, a.Attr.GetValueCalls, "空闲循环未产生属性读取"); Eq(bind, a.Attr.BindCalls, "未重新绑定"); Expect(0);
        });
        Case("C19", "属性绑定失败后空闲：不轮询、不备路读取、不发声", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精"); a.Attr.ThrowBeforeBind = true;
            s.AutoWriteManual(a); s.Mark("绑定失败后");
            Eq(0, a.Attr.EffectiveHandlers, "没有订阅"); Expect(0); int reads = a.Attr.GetValueCalls;
            for (int i = 0; i < 10000; i++) { }
            Eq(reads, a.Attr.GetValueCalls, "无轮询读血"); Eq(0, a.Attr.EffectiveHandlers, "未自行绑定");
        });
        Case("C20", "非敌对/已死/非角色目标不订不报；真正锁定只认真实活敌", () =>
        {
            var s = new Sim(); var ally = s.AddEnemy("盟友", hostile: false); var dead = s.AddEnemy("尸体", dead: true);
            s.PressLock(Device.Keyboard, ally); Expect(0); Eq(0, ally.Attr.EffectiveHandlers, "友方不订");
            s.ClearLock("清友方目标");
            s.PressLock(Device.Keyboard, dead); Expect(0); Eq(0, dead.Attr.EffectiveHandlers, "尸体不订");
        });
        Case("C21", "普通敌人与Boss都使用同一订阅/阈值规则", () =>
        {
            var s = new Sim(); var normal = s.AddEnemy("小妖"); var boss = s.AddEnemy("黑熊精");
            s.PressLock(Device.Keyboard, normal); Expect(0, "小妖已锁定。");
            SetHp(s, normal, 50, "小妖半血"); Expect(1, "小妖半血。");
            int mark = Mark; s.PressSwitch(Device.Gamepad, boss); Expect(mark, "黑熊精已锁定。");
            SetHp(s, boss, 25, "Boss初降25%"); Expect(mark + 1, "黑熊精重伤。");
        });
        Case("C22", "同一玩家重复换角事件幂等：不重绑、不重置、不发声", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精"); s.AutoWriteManual(a); s.Mark("基线");
            int bind = a.Attr.BindCalls, unbind = a.Attr.UnbindCalls, speech = Mark;
            s.EmitPawnChanged(); s.EmitPawnChanged(); s.Mark("重复同角色通知");
            Eq(bind, a.Attr.BindCalls, "不重绑"); Eq(unbind, a.Attr.UnbindCalls, "不先退"); Eq(1, a.Attr.EffectiveHandlers, "仍一份"); Expect(speech);
        });
        Case("C24", "先启动后进游戏，首次MOD锁定静默接血量", () =>
        {
            var s = new Sim(false); var a = s.AddEnemy("甲");
            WkAccess.A11y.UE.WkUtils.World = null; WkAccess.A11y.UE.WkUtils.Pawn = null;
            s.StartSession();
            WkAccess.A11y.UE.WkUtils.World = s.World; WkAccess.A11y.UE.WkUtils.Pawn = s.Player;
            s.ProgrammaticNative(a); Expect(0); SetHp(s, a, 50, "首次伤害"); Expect(0, "甲半血。");
        });
        Case("C25", "换角色的迟到旧通知不抢回玩家", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("甲"); var b = s.AddEnemy("乙"); var old=s.Player;
            s.AutoWriteManual(a); s.ReplacePlayerWithoutEvent("新角色", false); s.AutoWriteManual(b);
            s.EmitPawnChanged(); s.Events.FirePawnChanged(old);
            Eq(0, a.Attr.EffectiveHandlers, "旧敌人不能复活"); Eq(1,b.Attr.EffectiveHandlers,"当前监听保留");
        });
        Case("C26", "目标销毁后掉血的迟到通知立即解绑", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("甲"); s.AutoWriteManual(a);
            a.Actor.IsDestroyed = true; SetHp(s,a,25,"迟到"); Expect(0); Eq(0,a.Attr.EffectiveHandlers,"销毁解绑");
        });
        Case("C27", "切回旧目标时初读失败，首个可靠通知只建基线", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("甲"); s.AutoWriteManual(a); s.ClearLock();
            a.Attr.ThrowOnGetValue = true; s.AutoWriteManual(a); a.Attr.ThrowOnGetValue = false;
            SetHp(s,a,25,"重建"); Expect(0); SetHp(s,a,10,"更深"); Expect(0,"甲濒死。");
        });
        Case("C28", "角色事件明确失去控制后及时退订", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("甲"); s.AutoWriteManual(a);
            WkAccess.A11y.UE.WkUtils.Pawn = null; s.Events.FirePawnChanged(null!);
            Eq(0,a.Attr.EffectiveHandlers,"离开角色"); Eq(0,s.Targets.EffectiveHandlers,"退目标事件");
        });
        Case("C29", "程序化来源内嵌原生入口不能误读玩家锁定", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("甲");
            using (NativeLockObserver.UseProgrammaticSource()) s.PressLock(Device.Keyboard,a);
            Expect(0); Eq(1,a.Attr.EffectiveHandlers,"程序锁仍听血量");
        });
        Case("C30", "切图立即清理，角色就绪后首个自动锁即能报血量", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("甲"); s.AutoWriteManual(a);
            NativeLockObserver.OnLeaving(); Eq(0,a.Attr.EffectiveHandlers,"离场"); Eq(0,s.Events.EffectiveHandlers,"退角色");
            s.ChangeWorldCollection(); NativeLockObserver.OnSceneReady();
            var b = s.AddEnemy("乙"); s.AutoWriteManual(b);
            SetHp(s,a,25,"旧"); SetHp(s,b,25,"新"); Expect(0,"乙重伤。");
        });
        Case("C23", "旧玩家目标事件的迟到委托：只按当前玩家真相幂等核对，不按旧载荷重绑", () =>
        {
            var s = new Sim(); var a = s.AddEnemy("黑熊精"); var b = s.AddEnemy("凌虚子");
            s.PressLock(Device.Keyboard, a); Expect(0, "黑熊精已锁定。");
            var oldTargets = s.Targets; var oldHandlers = oldTargets.SnapshotHandlers(); int mark = Mark;
            s.ReplacePlayerWithoutEvent("化身", destroyOld: true); s.AutoWriteManual(b); s.EmitPawnChanged();
            Expect(mark); int bindsBefore = a.Attr.BindCalls + b.Attr.BindCalls;
            oldHandlers.Single()(new UnitLockTargetInfo { LockTargetActor = a.Actor }, new UnitLockTargetInfo { LockTargetActor = a.Actor });
            True(Mark == mark, "旧玩家目标委托迟到不应发声");
            Eq(bindsBefore, a.Attr.BindCalls + b.Attr.BindCalls, "不因旧载荷重绑A/B");
            Eq(0, a.Attr.EffectiveHandlers, "旧目标A不复活"); Eq(1, b.Attr.EffectiveHandlers, "当前新角色仍只听B");
        });
    }
}
