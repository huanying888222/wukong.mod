using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using WkAccess.A11yMod;

namespace WkAccess.Tests
{
    internal static class Program
    {
        static int Main(string[] args)
        {
            string? output = null;
            string? modRoot = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--out" && i + 1 < args.Length) output = args[++i];
                else if (args[i] == "--mod-root" && i + 1 < args.Length) modRoot = args[++i];
            }

            var cases = new List<(string Id, string Name, Action Run)>();
            OpeningCases.Register(cases);
            ShaderCases.Register(cases);

            var report = new List<string>();
            void Line(string text = "")
            {
                Console.WriteLine(text);
                report.Add(text);
            }

            Line("StartupAccessCheck 第 33/35 项专项行为报告");
            Line("生成时间(本地)：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
            Line("执行程序集：" + Assembly.GetExecutingAssembly().Location);
            Line("验证方式：真实 Lib.Harmony 2.3.3 把正式 StartupAccessPatch 挂到替身原生方法；");
            Line("          直接链接正式 StartupAccess / StartupAccessAnnouncer / StartupAccessPatch / ReflectCache / LoginNoticeAnnouncer；");
            Line("          设备、页面、输入、读屏与虚拟 MonotonicClock 均由 Tests/Stubs.cs 替身提供。");
            if (!string.IsNullOrWhiteSpace(modRoot))
            {
                Line("正式源摘要：");
                foreach (string rel in new[]
                         {
                             "BM/UI/StartupAccess.cs", "A11yMod/StartupAccessAnnouncer.cs",
                             "A11yMod/Patches/StartupAccessPatch.cs", "A11y/ReflectCache.cs",
                             "BM/UI/LoginNoticeAnnouncer.cs",
                         })
                {
                    string path = Path.Combine(modRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(path))
                    {
                        Line("  MISSING " + rel);
                        continue;
                    }
                    using var stream = File.OpenRead(path);
                    string hash = Convert.ToHexString(SHA256.HashData(stream));
                    Line($"  {hash}  {rel}");
                }
            }
            Line("虚拟时刻单位：ms（仅着色器节流与读屏记录使用）；虚拟时刻不代替真实帧回调。");
            Line();

            int passed = 0, failed = 0;
            foreach (var c in cases)
            {
                try
                {
                    c.Run();
                    passed++;
                    Line($"PASS {c.Id} {c.Name}");
                }
                catch (Exception ex)
                {
                    failed++;
                    Line($"FAIL {c.Id} {c.Name}");
                    Line("  断言/异常：" + (ex is CheckFailedException ? ex.Message : ex.GetType().Name + ": " + ex.Message));
                    foreach (var log in Recorder.Logs().Where(x => x.Level == "WARN" || x.Level == "ERROR").TakeLast(4))
                        Line($"  近端日志 [{log.Level}] {log.Message}");
                }
                finally
                {
                    try { Harness.Stop(); } catch { }
                }
            }

            Line();
            Line($"检查结论：{(failed == 0 ? "通过" : "失败")}");
            Line($"通过 {passed}/{cases.Count}，失败 {failed}，退出码 {(failed == 0 ? 0 : 3)}");
            Line("范围声明：本报告只证明离线替身下的行为；真实游戏回调时序、原生读屏、热重载与实机可达性未由本工具证明。");

            if (!string.IsNullOrWhiteSpace(output))
            {
                string full = Path.GetFullPath(output);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllLines(full, report, new UTF8Encoding(false));
            }
            return failed == 0 ? 0 : 3;
        }
    }
}
