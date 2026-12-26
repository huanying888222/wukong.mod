using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace WkAccess.BossDistanceCheck;

internal static partial class Program
{
#if !BEFORE
    static string ShaOf(string path)
    {
        using var sha = SHA256.Create();
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant();
    }

    static string FindProjectRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var d = new DirectoryInfo(start);
            while (d != null)
            {
                if (File.Exists(Path.Combine(d.FullName, "tools", "BossDistanceCheck", "Baseline", "sources.sha256")) && Directory.Exists(Path.Combine(d.FullName, "csharp", "WkAccess"))) return d.FullName;
                d = d.Parent;
            }
        }
        throw new InvalidOperationException("找不到含专项来源清单的项目目录");
    }

    static void SourceChecks(StringBuilder sb)
    {
        var root = FindProjectRoot();
        var baseline = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in File.ReadAllLines(Path.Combine(root, "tools", "BossDistanceCheck", "Baseline", "sources.sha256"), Encoding.UTF8))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var parts = line.Split(new[] { "  " }, 2, StringSplitOptions.None);
            if (parts.Length == 2) baseline[parts[1]] = parts[0];
        }

        // 1) 实际编译输入就是磁盘上这些文件；拒绝旧 exe 冒充修改后源码的测试结论。
        bool allHash = SourceInfo.Phase == "After" && SourceInfo.Files.Length == 4;
        foreach (var row in SourceInfo.Files)
        {
            string p = Path.Combine(root, row.Path.Replace('/', Path.DirectorySeparatorChar));
            string actual = File.Exists(p) ? ShaOf(p) : "<missing>";
            bool ok = actual == row.Sha256;
            Need("Q01-" + Path.GetFileName(row.Path), ok, $"{row.Path} buildSha={row.Sha256} diskSha={actual}");
            allHash &= ok;
        }
        Need("Q01", allHash, "四份编译输入：新增 BossDistance + 三个实际接线生产文件，编译时与运行时哈希一致");

        // 2) 修前快照必须是 baseline 里的原字节；不是手抄的“参考算法”。
        string tool = Path.Combine(root, "tools", "BossDistanceCheck", "Baseline");
        var beforePairs = new[]
        {
            ("A11yMod/EnvironmentScanSpeaker.cs", "csharp/WkAccess/A11yMod/EnvironmentScanSpeaker.cs"),
            ("BM/Battle/CombatTracker.cs", "csharp/WkAccess/BM/Battle/CombatTracker.cs"),
            ("BM/Navigation/NavMenu.cs", "csharp/WkAccess/BM/Navigation/NavMenu.cs"),
        };
        foreach (var (local, original) in beforePairs)
        {
            string actual = ShaOf(Path.Combine(tool, local.Replace('/', Path.DirectorySeparatorChar)));
            Need("Q02-" + Path.GetFileName(local), baseline.TryGetValue(original, out var expect) && actual == expect, $"修前快照 {local} = baseline {original}");
        }

        // 3) 生成文件的 Nav 方法 hash：生成脚本从真实文件截取；运行时重新按相同边界抽取，防手改 g.cs。
        string navPath = Path.Combine(root, "csharp", "WkAccess", "BM", "Navigation", "NavMenu.cs");
        string navText = File.ReadAllText(navPath, Encoding.UTF8);
        int start = navText.IndexOf("    static void SpeakTarget(NavPoint? target)", StringComparison.Ordinal);
        int nextMethod = start < 0 ? -1 : navText.IndexOf("    internal static void PlayNearBeep(", start, StringComparison.Ordinal);
        int end = nextMethod < 0 ? -1 : navText.LastIndexOf("    /// <summary>", nextMethod, StringComparison.Ordinal);
        bool extracted = start >= 0 && end > start;
        if (extracted)
        {
            string method = navText.Substring(start, end - start).TrimEnd().Replace("\r\n", "\n");
            using var sha = SHA256.Create();
            string methodHash = Convert.ToHexString(sha.ComputeHash(new UTF8Encoding(false).GetBytes(method))).ToLowerInvariant();
            Need("Q03", methodHash == SourceInfo.NavMethodSha256 && SourceInfo.NavSourceSha256 == ShaOf(navPath), $"NavMenu.SpeakTarget 原文抽取 hash={methodHash}；NavMenu 文件 hash={SourceInfo.NavSourceSha256}");
        }
        else Need("Q03", false, "无法按边界抽取真实 SpeakTarget");

        // 4) 共享活体拼句函数只被三处获准入口调用（另一次是 EnvironmentScanner 的定义）。
        var prod = Path.Combine(root, "csharp", "WkAccess");
        var formatterRefs = Directory.EnumerateFiles(prod, "*.cs", SearchOption.AllDirectories)
            .Where(p => File.ReadAllText(p, Encoding.UTF8).Contains("FormatAliveTarget(", StringComparison.Ordinal))
            .Select(p => Path.GetRelativePath(prod, p).Replace('\\', '/')).OrderBy(p => p).ToArray();
        string refs = string.Join(",", formatterRefs);
        Need("Q04", refs == "A11yMod/EnvironmentScanSpeaker.cs,BM/Battle/CombatTracker.cs,BM/Navigation/EnvironmentScanner.cs,BM/Navigation/NavMenu.cs", "FormatAliveTarget 的实际引用文件=" + refs);

        // 5) 三个接线文件各只有一处 BossDistance.ForSpeech，且都只是最终拼句前取数。
        foreach (var rel in new[] { "A11yMod/EnvironmentScanSpeaker.cs", "BM/Battle/CombatTracker.cs", "BM/Navigation/NavMenu.cs" })
        {
            string src = File.ReadAllText(Path.Combine(prod, rel.Replace('/', Path.DirectorySeparatorChar)), Encoding.UTF8);
            int uses = Count(src, "BossDistance.ForSpeech");
            Need("Q05-" + Path.GetFileName(rel), uses == 1, $"{rel} BossDistance.ForSpeech 引用数={uses}");
        }

        // 6) 新增估距源码没有写接口、定时器/线程/事件/缓存；不是只靠注释声称。
        string bd = File.ReadAllText(Path.Combine(prod, "BM", "Battle", "BossDistance.cs"), Encoding.UTF8);
        // 仅检查真实代码行：先去掉 // 后注释（引号里没有 //），说明里提到参考模块名不算调用。
        string bdCode = string.Join("\n", bd.Replace("\r\n", "\n").Split('\n').Select(line =>
        {
            int c = line.IndexOf("//", StringComparison.Ordinal);
            return c >= 0 ? line.Substring(0, c) : line;
        }));
        string[] banned = { "System.Threading", "Task.", "new Timer", "RegisterWindow", "OnAnnounce", "event ", " += ", " -= ", "SetActor", "SetControlRotation", "UpdateAzimuth", "PlayRadar", "PlayScan", "SpatialBeep", "Teleport", "LockTarget", "AimBody" };
        var hits = banned.Where(b => bdCode.Contains(b, StringComparison.Ordinal)).ToArray();
        Need("Q06a", hits.Length == 0, "BossDistance 写侧/调度/参考模块禁词命中=" + (hits.Length == 0 ? "无" : string.Join("|", hits)));
        Need("Q06b", bdCode.Contains("GetAllPartInfo", StringComparison.Ordinal) && !bdCode.Contains("CanReduceUnitHP", StringComparison.Ordinal) && !bdCode.Contains("ReduceHPAdditionRatio", StringComparison.Ordinal) && !bdCode.Contains("IsBreak", StringComparison.Ordinal) && !bdCode.Contains("IsPartHPLocked", StringComparison.Ordinal) && !bdCode.Contains("GetHitPartID", StringComparison.Ordinal),
            "主路 Contact + 备路根骨只读几何；生产代码不读 CanReduceUnitHP/ReduceHPAdditionRatio/IsBreak/IsPartHPLocked/Match");
        var staticFields = System.Text.RegularExpressions.Regex.Matches(bdCode,
            @"(?m)^\s*(?:public|internal|private|protected)?\s*static\s+(?!class\b)(?:readonly\s+)?[\w<>,.\[\]?]+\s+(\w+)\s*(?:=|;)");
        Need("Q06c", staticFields.Count == 0 && !bdCode.Contains(" volatile", StringComparison.Ordinal),
            "BossDistance 无静态可变字段/缓存：static/readonly/volatile 字段匹配数=" + staticFields.Count + "；仅 const、方法与一次调用内局部集合");

        // 7) 关键不改文件与 baseline 字节一致。完整基线另由交付脚本逐条核对 578 份。
        foreach (var rel in new[] { "BM/Navigation/EnvironmentScanner.cs", "BM/Navigation/WaypointSonar.cs", "A11yMod/GameTargetLock.cs", "BM/Battle/FollowLock.cs", "BM/Battle/DefeatSpeaker.cs", "A11y/SpatialBeep.cs", "BM/Navigation/NavMenu.Teleport.cs" })
        {
            string diskRel = "csharp/WkAccess/" + rel;
            string p = Path.Combine(root, diskRel.Replace('/', Path.DirectorySeparatorChar));
            string actual = File.Exists(p) ? ShaOf(p) : "<missing>";
            bool match = baseline.TryGetValue(diskRel, out var expect) && actual == expect;
            bool joint = baseline.TryGetValue("joint/" + diskRel, out var agreed) && actual == agreed;
            bool soundMenu = baseline.TryGetValue("joint4/" + diskRel, out var batch4) && actual == batch4;
            Need("Q07-" + Path.GetFileName(rel), match || joint || soundMenu, $"{rel} 源文件符合原始底稿或联合验收指纹 {actual}");
        }

        sb.AppendLine("SOURCE_PROVENANCE:");
        foreach (var row in SourceInfo.Files) sb.AppendLine("  " + row.Path + " = " + row.Sha256);
        sb.AppendLine("  NavExtractedMethodSha256 = " + SourceInfo.NavMethodSha256);
        sb.AppendLine("  phase = " + SourceInfo.Phase);
        sb.AppendLine("  allowedFormatterCallers = " + refs);
    }

    static int Count(string haystack, string needle)
    {
        int n = 0, at = 0;
        while ((at = haystack.IndexOf(needle, at, StringComparison.Ordinal)) >= 0) { n++; at += needle.Length; }
        return n;
    }
#endif
}
