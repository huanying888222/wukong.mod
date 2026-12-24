using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace WkAccess.A11y;

/// <summary>
/// ControlBoundaryCheck：Control 组模块化重构的边界专项。
/// 直接链接正式源码里本组真正参与判定的文件（交互处理、环境扫描播报、攻击预警、手动镜头、
/// 战斗锁敌与输入时间判据），用内存替身模拟设备与游戏事件；不向真实系统发键、不操作镜头。
/// </summary>
public static partial class Program
{
    const int ExitOk = 0;
    const int ExitRegression = 3;
    const int ExitToolError = 4;

    sealed class CaseDef
    {
        public string Id = "";
        public string Title = "";
    }

    static readonly CaseDef[] Cases =
    {
        new() { Id = "C01", Title = "交互：同目标连续出现、离开再回来（UnitID 去重）" },
        new() { Id = "C02", Title = "交互：同名不同对象、无效/销毁目标、目标消失" },
        new() { Id = "C03", Title = "交互：传送补报与普通交互在相邻两拍到达" },
        new() { Id = "C04", Title = "交互：补报请求后空引用/无效对象/退出与重启" },
        new() { Id = "C05", Title = "环境扫描：新扫描替换旧扫描、取消与停止" },
        new() { Id = "C06", Title = "战斗追踪：忙时跳过（跨工具 CombatTrackerSpeechCheck 306）" },
        new() { Id = "C07", Title = "战斗追踪：旧任务已投递后重启（跨工具 310/314/315）" },
        new() { Id = "C08", Title = "攻击预警：抑制间隔、每招上限、方向音失败文字兜底" },
        new() { Id = "C09", Title = "输入：键盘与手柄同一意图的识别与转交" },
        new() { Id = "C10", Title = "输入：长按/短按/双击边界（前1ms/恰好/后1ms）" },
        new() { Id = "C11", Title = "输入：失焦陈旧清账边界（键盘与手柄共用判据）" },
        new() { Id = "C12", Title = "输入：F2/F3/手柄上键的菜单拦截与重新进入" },
        new() { Id = "C13", Title = "镜头：导航中手动转向、AutoPath 接管与回中/锁敌优先级" },
        new() { Id = "C14", Title = "锁敌：锁 A 后切换同名 B，旧转镜头链路不干扰新目标" },
        new() { Id = "C15", Title = "锁敌/镜头：目标死亡与消失后回调一次、再锁新目标正常" },
        new() { Id = "C16", Title = "锁敌：旧解锁请求与迟到的延迟重试不干扰新目标" },
        new() { Id = "C17", Title = "攻击预警换图：事件接管、失败回退扫描、重试与停止重启" },
        new() { Id = "C18", Title = "远目标切近目标和原生锁" },
        new() { Id = "C19", Title = "停止重启后迟到的帧" },
        new() { Id = "C20", Title = "停止重启后迟到的原生锁重试" },
        new() { Id = "C21", Title = "全局战斗事件换图" },
        new() { Id = "C22", Title = "受击订阅失败后的回滚" },
        new() { Id = "C23", Title = "停止期间的交互补报" },
        new() { Id = "C24", Title = "同引用补齐角色后补报" },
        new() { Id = "C25", Title = "交互明确离开后不继承补报" },
        new() { Id = "C26", Title = "键盘和手柄菜单实际转交" },
        new() { Id = "C27", Title = "按住键两轮松手" },
        new() { Id = "C28", Title = "键盘旧委托与停止前排队" },
        new() { Id = "C29", Title = "手柄旧委托和半订阅" },
        new() { Id = "C30", Title = "右摇杆长按全解迟到" },
        new() { Id = "C31", Title = "重启后不能拼出双击" },
        new() { Id = "C32", Title = "键盘订阅失败与重试" },
        new() { Id = "C33", Title = "预警外层部分失败退避与换图" },
        new() { Id = "C34", Title = "交互旁听和停止重启" },
        new() { Id = "C35", Title = "预警单位事件未就绪和地址复用" },
    };

    static string _root = "";

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        try
        {
            string? caseId = null;
            string? reportRoot = null;
            bool sourceOnly = false;
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--root" when i + 1 < args.Length: _root = Path.GetFullPath(args[++i]); break;
                    case "--case" when i + 1 < args.Length: caseId = args[++i]; break;
                    case "--report-root" when i + 1 < args.Length: reportRoot = Path.GetFullPath(args[++i]); break;
                    case "--source-only": sourceOnly = true; break;
                    default: throw new ArgumentException("无法识别的参数或缺少参数值：" + args[i]);
                }
            }
            if (_root.Length == 0) _root = FindRepoRoot();
            VerifyInputs();
            if (!Cases.Select(c => c.Id).SequenceEqual(Enumerable.Range(1, 35).Select(n => $"C{n:D2}")))
                throw new InvalidDataException("场景清单漏项、乱序或重复");
            if (sourceOnly)
            {
                Console.WriteLine("模式：源码检查");
                Console.WriteLine("正式源码根：" + _root);
                var checks = CheckSources();
                foreach (var line in checks) Console.WriteLine(line);
                bool ok = checks.All(l => !l.StartsWith("失败", StringComparison.Ordinal));
                Console.WriteLine("源码检查：" + (ok ? "通过" : "失败"));
                return ok ? ExitOk : ExitRegression;
            }
            if (caseId != null) return RunCase(caseId);
            return RunAll(reportRoot);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("工具错误：" + ex.GetType().Name + ": " + ex.Message);
            return ExitToolError;
        }
    }

    static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "csharp", "WkAccess", "ModMain.cs"))) return dir.FullName;
            dir = dir.Parent;
        }
        return Directory.GetCurrentDirectory();
    }

    sealed class CaseRun
    {
        public CaseDef Def = new();
        public int ExitCode;
        public string Output = "";
        public string Error = "";
        public long ElapsedMs;
    }

    static void VerifyInputs()
    {
        foreach (var (file, expected) in Inputs)
        {
            var actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                File.ReadAllBytes(Path.Combine(_root, file))));
            if (actual != expected) throw new IOException("本轮源码发生变化或使用了旧构建产物 " + file);
        }
    }

    static int RunAll(string? reportRoot)
    {
        var reportBase = string.IsNullOrWhiteSpace(reportRoot)
            ? Path.Combine(Path.GetDirectoryName(typeof(Program).Assembly.Location)!, "reports")
            : reportRoot!;
        string reportDir = Path.Combine(reportBase, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(reportDir);
        Console.WriteLine($"正式源码根：{_root}");
        Console.WriteLine($"报告目录：{reportDir}");

        var runs = new List<CaseRun>();
        foreach (var def in Cases)
        {
            var run = RunChild(def);
            runs.Add(run);
            File.WriteAllText(Path.Combine(reportDir, "case-" + def.Id + ".txt"), run.Output + run.Error, new UTF8Encoding(false));
            Console.WriteLine($"{(run.ExitCode == ExitOk ? "通过" : "失败")} {def.Id} {def.Title}（{run.ElapsedMs}ms）");
            if (run.ExitCode != ExitOk) Console.WriteLine("  " + LastLine(run.Output + run.Error));
        }

        var sourceChecks = CheckSources();
        bool sourceOk = sourceChecks.All(l => !l.StartsWith("失败", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(reportDir, "source-checks.txt"), string.Join("\n", sourceChecks), new UTF8Encoding(false));

        VerifyInputs();
        bool toolError = runs.Count != Cases.Length || runs.Any(r => r.ExitCode == ExitToolError);
        bool regression = runs.Any(r => r.ExitCode == ExitRegression) || !sourceOk;
        int exitCode = toolError ? ExitToolError : regression ? ExitRegression : ExitOk;
        var summary = new StringBuilder();
        summary.AppendLine("ControlBoundaryCheck 边界专项报告");
        summary.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        summary.AppendLine("正式源码根：" + _root);
        summary.AppendLine("每条记录的预期/实际/失败原因见 case-*.txt；源码检查见 source-checks.txt。");
        summary.AppendLine();
        foreach (var r in runs)
            summary.AppendLine($"{r.Def.Id} {r.Def.Title}：{(r.ExitCode == ExitOk ? "通过" : r.ExitCode == ExitRegression ? "失败" : "工具错误")}");
        summary.AppendLine();
        summary.AppendLine("源码检查：" + (sourceOk ? "通过" : "失败"));
        summary.AppendLine("综合退出码：" + exitCode);
        var results = new { exitCode, sourceOk, inputs = Inputs,
            cases = runs.Select(r => new { id = r.Def.Id, code = r.ExitCode, trace = r.Output, error = r.Error }) };
        File.WriteAllText(Path.Combine(reportDir, "results.json"),
            System.Text.Json.JsonSerializer.Serialize(results, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        File.WriteAllText(Path.Combine(reportDir, "ControlBoundaryCheck-报告.txt"), summary.ToString(), new UTF8Encoding(false));
        Console.WriteLine();
        Console.WriteLine($"用例：{runs.Count(r => r.ExitCode == ExitOk)}/{runs.Count} 通过");
        Console.WriteLine("源码检查：" + (sourceOk ? "通过" : "失败"));
        Console.WriteLine("综合退出码：" + exitCode);
        Console.WriteLine("报告：" + Path.Combine(reportDir, "ControlBoundaryCheck-报告.txt"));
        return exitCode;
    }

    static string LastLine(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return lines.Length == 0 ? "" : lines[^1].Trim();
    }

    static CaseRun RunChild(CaseDef def)
    {
        var sw = Stopwatch.StartNew();
        var self = Assembly.GetExecutingAssembly().Location;
        var psi = new ProcessStartInfo
        {
            FileName = Environment.ProcessPath ?? "dotnet",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        if (string.Equals(Path.GetFileNameWithoutExtension(psi.FileName), "dotnet", StringComparison.OrdinalIgnoreCase))
            psi.ArgumentList.Add(self);
        psi.ArgumentList.Add("--case");
        psi.ArgumentList.Add(def.Id);
        psi.ArgumentList.Add("--root");
        psi.ArgumentList.Add(_root);
        var run = new CaseRun { Def = def };
        try
        {
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("无法启动场景子进程。");
            var so = p.StandardOutput.ReadToEndAsync();
            var se = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(120000))
            {
                try { p.Kill(entireProcessTree: true); } catch { }
                run.ExitCode = ExitToolError;
                run.Error = "用例进程超时。";
            }
            else run.ExitCode = p.ExitCode;
            run.Output = so.GetAwaiter().GetResult();
            run.Error += se.GetAwaiter().GetResult();
            if ((run.ExitCode != ExitOk && run.ExitCode != ExitRegression) ||
                !run.Output.Contains("用例 " + def.Id + "：",StringComparison.Ordinal) ||
                !run.Output.Contains(run.ExitCode == ExitOk ? "结果：通过" : "结果：失败 - ",StringComparison.Ordinal))
                run.ExitCode = ExitToolError;
        }
        catch (Exception ex)
        {
            run.ExitCode = ExitToolError;
            run.Error = ex.GetType().Name + ": " + ex.Message;
        }
        run.ElapsedMs = sw.ElapsedMilliseconds;
        return run;
    }

    sealed class CaseFailure : Exception { public CaseFailure(string m) : base(m) { } }

    static void Need(bool ok, string message)
    {
        if (!ok) throw new CaseFailure(message);
    }

    static int RunCase(string id)
    {
        var def = Cases.FirstOrDefault(c => c.Id == id);
        if (def == null) { Console.Error.WriteLine("未知用例：" + id); return ExitToolError; }
        Console.WriteLine($"用例 {def.Id}：{def.Title}");
        Console.WriteLine("输入时间线与每一步实际调用/输出见下方；替身范围见 README。");
        try
        {
            Sim.Reset();
            ControlAlertSound.Install();
            EnvironmentScanner.ResetForTest();
            WorldEntityScanner.ResetForTest();
            NavMenu.ResetForTest();
            A11yTolk.ResetForTest();
            switch (id)
            {
                case "C01": Case01(); break;
                case "C02": Case02(); break;
                case "C03": Case03(); break;
                case "C04": Case04(); break;
                case "C05": Case05(); break;
                case "C06": Case06(); break;
                case "C07": Case07(); break;
                case "C08": Case08(); break;
                case "C09": Case09(); break;
                case "C10": Case10(); break;
                case "C11": Case11(); break;
                case "C12": Case12(); break;
                case "C13": Case13(); break;
                case "C14": Case14(); break;
                case "C15": Case15(); break;
                case "C16": Case16(); break;
                case "C17": Case17(); break;
                case "C18": Case18(); break;
                case "C19": Case19(); break;
                case "C20": Case20(); break;
                case "C21": Case21(); break;
                case "C22": Case22(); break;
                case "C23": Case23(); break;
                case "C24": Case24(); break;
                case "C25": Case25(); break;
                case "C26": Case26(); break;
                case "C27": Case27(); break;
                case "C28": Case28(); break;
                case "C29": Case29(); break;
                case "C30": Case30(); break;
                case "C31": Case31(); break;
                case "C32": Case32(); break;
                case "C33": Case33(); break;
                case "C34": Case34(); break;
                case "C35": Case35(); break;
                default: throw new InvalidDataException("没有为该用例配置执行脚本。");
            }
            if (A11yLog.Errors.Count > 0) throw new CaseFailure("替身或正式代码报告了错误：" + A11yLog.Errors[0]);
            Console.WriteLine("结果：通过");
            return ExitOk;
        }
        catch (CaseFailure e)
        {
            Console.WriteLine("结果：失败 - " + e.Message);
            return ExitRegression;
        }
        catch (Exception e)
        {
            Console.WriteLine("执行错误：" + e.GetType().Name + ": " + e.Message);
            return ExitToolError;
        }
    }
}
