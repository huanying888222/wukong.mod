using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace RouteCheck;

internal static class ReportWriter
{
    public static ReportResult Build(Analysis a)
    {
        var sb = new StringBuilder();
        var result = new ReportResult();

        string time = a.CheckTimeText.Length > 0
            ? a.CheckTimeText
            : a.CheckTime.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
        string version = a.GitVersion.Length > 0 ? a.GitVersion : "未知";
        if (a.GitDirty.Length > 0) version += $"（{a.GitDirty}）";

        sb.AppendLine("WkAccess 路线自动化检查报告");
        sb.AppendLine();
        sb.AppendLine($"检查时间：{time}");
        sb.AppendLine($"仓库版本：{version}");
        sb.AppendLine($"数据文件位置：{a.DataPath}");
        sb.AppendLine($"数据文件 SHA256：{a.DataSha256}");
        sb.AppendLine("正式源码复用：构建前按类名、方法名和方法签名从正式源码提取并编译；读取实现直接链接，未重写简化算法。");
        sb.AppendLine("  提取自 RouteFollower.cs / RouteFollower.Matching.cs：CachedPath、_bundledPaths、_bundledLoaded、CacheMatchCm/CacheMatchZCm/CacheGateRatio/CacheMinGateCm、");
        sb.AppendLine("    ParsePathFile（仅单行转发）、LoadBundledPaths、TryCacheRoute、EndpointHit（两个重载）、EndpointGateCm、DistanceCm、Num");
        sb.AppendLine("  读取实现 BundledPathReader.cs：直接链接参加编译；RouteFollower.ParsePathFile(string filePath) 只转发到 BundledPathReader.ParsePathFile(filePath)。");
        sb.AppendLine("  LoadBundledPaths 是真实调用的加载入口：它把 ParsePathFile 的结果加入 _bundledPaths；工具直接读取该入口实际加载结果。");
        sb.AppendLine("  TryCacheRoute 提取后在路径结果赋值前记录实际选中的 CachedPath 与方向（只加观察字段，不改变选择逻辑）。");
        sb.AppendLine("  提取自 AreasData.cs：JsonParser");
        sb.AppendLine($"  RouteFollower.cs SHA256：{a.RouteFollowerSha256}");
        sb.AppendLine($"  RouteFollower.Matching.cs SHA256：{a.MatchingSha256}");
        sb.AppendLine($"  AreasData.cs SHA256：{a.AreasDataSha256}");
        sb.AppendLine($"  BundledPathReader.cs SHA256：{a.BundledPathReaderSha256}");
        sb.AppendLine($"  源码提取清单：{a.ExtractionManifest}");
        sb.AppendLine("游戏环境模拟：GameState.CurrentMapName（可写静态属性）、FVector（仅 X/Y/Z 与构造函数）、路线和窄桥文件路径、A11yLog 记录、NarrowCenterline/ParseNarrowFile 观测替身。");
        sb.AppendLine();

        WriteBasicStatistics(sb, a);
        WriteValidity(sb, a);
        WriteForward(sb, a);
        WriteReverse(sb, a);
        WriteOneWay(sb, a);
        WriteBoundaries(sb, a);
        WriteUnloaded(sb, a);
        WriteOther(sb, a);
        WriteConclusion(sb, a, result);

        result.Text = sb.ToString();
        int newFail = a.Log.NewFailCount;
        int knownFail = a.Log.KnownFailCount;
        int warn = a.Log.WarnCount;
        result.ExitCode = newFail > 0 ? 3 : ((a.Log.FailCount > 0 || warn > 0) ? 2 : 0);
        result.PassCount = a.Log.PassCount;
        result.FailCount = a.Log.FailCount;
        result.WarnCount = warn;
        result.KnownFailCount = knownFail;
        result.NewFailCount = newFail;

        string exitText = ExitText(result.ExitCode);
        result.ConsoleSummary =
            "WkAccess 路线自动化检查结果" + Environment.NewLine +
            $"原始路线 {a.RawRoutes.Count} 条，实际加载 {a.Loaded.Count} 条，未加载 {a.RawRoutes.Count - a.Loaded.Count} 条。" + Environment.NewLine +
            $"正向匹配 {a.ForwardSuccess}/{a.ForwardTested}，反向匹配 {a.ReverseSuccess}/{a.ReverseTested}，单向路线 {a.OneWayTotal} 条。" + Environment.NewLine +
            $"通过 {result.PassCount} 项，失败 {result.FailCount} 项（已知 {knownFail}，新增 {newFail}），警告 {warn} 项。" + Environment.NewLine +
            $"退出状态：{result.ExitCode}（{exitText}）";
        return result;
    }

    public static string ExitText(int code) => code switch
    {
        0 => "通过",
        2 => "仅有已知异常或警告",
        3 => "发现新增异常",
        4 => "工具执行失败",
        _ => "未知",
    };

    static void WriteBasicStatistics(StringBuilder sb, Analysis a)
    {
        int rawOneWay = a.RawRoutes.Count(r => r.IsObject && r.OneWay);
        int rawBi = a.RawRoutes.Count(r => r.IsObject) - rawOneWay;

        sb.AppendLine("一、基础统计");
        sb.AppendLine();
        sb.AppendLine($"原始路线共{a.RawRoutes.Count}条。");
        sb.AppendLine($"模组实际加载{a.Loaded.Count}条。");
        sb.AppendLine($"未加载{a.RawRoutes.Count - a.Loaded.Count}条。");
        sb.AppendLine($"已加载路线中：单向{a.LoadedOneWayCount}条，双向{a.LoadedBidirectionalCount}条。");
        sb.AppendLine($"原始路线中：单向{rawOneWay}条，双向{rawBi}条（按正式解析器对 oneway 的布尔语义统计）。");
        sb.AppendLine($"已加载路线类型：折线{a.LoadedPolylineCount}条，接力点{a.LoadedRelayCount}条，同时含折线与接力点{a.LoadedMixedCount}条。");
        sb.AppendLine("各地图路线数量（原始/已加载）：");

        var maps = new SortedDictionary<string, (int raw, int loaded)>(StringComparer.Ordinal);
        foreach (var r in a.RawRoutes)
        {
            string key = r.Map.Length > 0 ? r.Map : "(缺少地图)";
            maps.TryGetValue(key, out var v);
            maps[key] = (v.raw + 1, v.loaded);
        }
        foreach (var cp in a.Loaded)
        {
            string key = cp.Map.Length > 0 ? cp.Map : "(缺少地图)";
            maps.TryGetValue(key, out var v);
            maps[key] = (v.raw, v.loaded + 1);
        }
        foreach (var kv in maps)
        {
            sb.AppendLine($"  {MapLabel(kv.Key)}，{MapFileName(kv.Key)}：原始 {kv.Value.raw} 条，已加载 {kv.Value.loaded} 条");
        }
        var statFails = a.Log.Records.Where(r =>
            r.Status == CheckStatus.Fail && r.Name.StartsWith("基础统计", StringComparison.Ordinal)).ToList();
        if (statFails.Count > 0)
        {
            sb.AppendLine("基础统计异常：");
            foreach (var f in statFails) sb.AppendLine($"  失败：{f.Name}：{f.Detail}");
        }
        sb.AppendLine();
    }

    static void WriteValidity(StringBuilder sb, Analysis a)
    {
        int failed = a.RawRoutes.Count(r => r.HardIssues.Count > 0);
        int warned = a.RawRoutes.Count(r => r.HardIssues.Count == 0 && r.Warnings.Count > 0);
        int passed = a.RawRoutes.Count(r => r.HardIssues.Count == 0 && r.Warnings.Count == 0);
        int knownIssues = a.RawRoutes.Sum(r => r.HardIssues.Count(i => i.Known));
        int newIssues = a.RawRoutes.Sum(r => r.HardIssues.Count(i => !i.Known));
        int routesWithKnown = a.RawRoutes.Count(r => r.HardIssues.Any(i => i.Known));
        int routesWithNew = a.RawRoutes.Count(r => r.HardIssues.Any(i => !i.Known));

        sb.AppendLine("二、数据合法性检查");
        sb.AppendLine();
        sb.AppendLine($"逐条检查原始路线 {a.RawRoutes.Count} 条：无失败且无警告 {passed} 条，失败 {failed} 条，警告 {warned} 条。");
        sb.AppendLine($"问题条目共 {knownIssues + newIssues} 条（已知 {knownIssues} 条、新增 {newIssues} 条）；涉及路线：含已知问题 {routesWithKnown} 条、含新增问题 {routesWithNew} 条（两类路线数量可以重叠，同一条路线可同时含已知问题和新增问题）。");
        sb.AppendLine("失败明细：");
        bool any = false;
        foreach (var r in a.RawRoutes)
        {
            foreach (var issue in r.HardIssues)
            {
                any = true;
                string known = issue.Known ? $"（已知问题：{issue.KnownId}）" : "（新增异常）";
                sb.AppendLine($"  第{r.Index}条（{r.DisplayName}）：{issue.Message}{known}");
            }
        }
        if (!any) sb.AppendLine("  无。");
        sb.AppendLine("几何与结构警告另见第八节。");
        sb.AppendLine();
    }

    static void WriteForward(StringBuilder sb, Analysis a)
    {
        sb.AppendLine("三、正向端点匹配");
        sb.AppendLine();
        sb.AppendLine($"测试已加载折线路线 {a.ForwardTested} 条（接力点路线 {a.LoadedRelayCount} 条不参与 TryCacheRoute 折线匹配）。");
        sb.AppendLine($"成功{a.ForwardSuccess}条，失败{a.ForwardFail}条，其中匹配到其他路线{a.ForwardOther}条。");
        sb.AppendLine("测试方式：模拟玩家位置为该路线 from、导航目标为该路线 to，调用正式源码的 TryCacheRoute，使用同一地图完整路线库。");
        var fails = a.Log.Records.Where(r => r.Name.StartsWith("正向端点匹配", StringComparison.Ordinal) && r.Status == CheckStatus.Fail).ToList();
        if (fails.Count == 0) sb.AppendLine("失败明细：无。");
        else
        {
            sb.AppendLine("失败明细：");
            foreach (var f in fails) sb.AppendLine($"  {f.Name}：{f.Detail}");
        }
        sb.AppendLine();
    }

    static void WriteReverse(StringBuilder sb, Analysis a)
    {
        sb.AppendLine("四、反向端点匹配");
        sb.AppendLine();
        sb.AppendLine($"测试已加载双向折线路线 {a.ReverseTested} 条。");
        sb.AppendLine($"成功{a.ReverseSuccess}条，失败{a.ReverseFail}条，其中匹配到其他路线{a.ReverseOther}条。");
        sb.AppendLine("测试方式：模拟玩家位置为该路线 to、导航目标为该路线 from，确认返回本路线的反向排列路径点。");
        var fails = a.Log.Records.Where(r => r.Name.StartsWith("反向端点匹配", StringComparison.Ordinal) && r.Status == CheckStatus.Fail).ToList();
        if (fails.Count == 0) sb.AppendLine("失败明细：无。");
        else
        {
            sb.AppendLine("失败明细：");
            foreach (var f in fails) sb.AppendLine($"  {f.Name}：{f.Detail}");
        }
        sb.AppendLine();
    }

    static void WriteOneWay(StringBuilder sb, Analysis a)
    {
        sb.AppendLine("五、单向路线限制");
        sb.AppendLine();
        sb.AppendLine($"已加载单向路线 {a.OneWayTotal} 条。");
        sb.AppendLine($"单条路线隔离测试：正向成功 {a.OneWayIsolatedForwardOk}/{a.OneWayTotal}，反向被拒绝 {a.OneWayIsolatedReverseBlocked}/{a.OneWayTotal}。");
        sb.AppendLine($"完整路线库反向测试：未误用本单向路线 {a.OneWayFullReverseSafe}/{a.OneWayTotal}，其中命中其他合法返回路线 {a.LegalReturnCount} 条。");
        var fails = a.Log.Records.Where(r => r.Name.StartsWith("单向路线", StringComparison.Ordinal) && r.Status == CheckStatus.Fail).ToList();
        if (fails.Count == 0) sb.AppendLine("单向限制失效明细：无。");
        else
        {
            sb.AppendLine("单向限制失效明细：");
            foreach (var f in fails) sb.AppendLine($"  {f.Name}：{f.Detail}");
        }
        if (a.LegalReturnLines.Count > 0)
        {
            sb.AppendLine("其他合法返回路线（单独记录，不计为单向限制失效）：");
            foreach (var line in a.LegalReturnLines) sb.AppendLine($"  {line}");
        }
        sb.AppendLine();
    }

    static void WriteBoundaries(StringBuilder sb, Analysis a)
    {
        sb.AppendLine("六、高度差与边界条件");
        sb.AppendLine();
        sb.AppendLine($"使用独立构造的合成样例、正式库逐条对照、读取入口观测和临时回放（不写入正式路线文件），共 {a.BoundaryTotal} 项，通过 {a.BoundaryPass} 项，失败 {a.BoundaryTotal - a.BoundaryPass} 项。");
        foreach (var r in a.Log.Records.Where(r => r.Name.StartsWith("边界测试", StringComparison.Ordinal)))
        {
            string status = r.Status == CheckStatus.Pass ? "通过" : "失败";
            sb.AppendLine($"  {status}：{r.Name}。{r.Detail}");
        }
        sb.AppendLine();
    }

    static void WriteUnloaded(StringBuilder sb, Analysis a)
    {
        sb.AppendLine("七、未加载路线");
        sb.AppendLine();
        var unloaded = a.RawRoutes.Where(r => !r.Loaded).ToList();
        if (unloaded.Count == 0)
        {
            sb.AppendLine("无未加载路线。");
            sb.AppendLine();
            return;
        }
        foreach (var r in unloaded)
        {
            sb.AppendLine($"第{r.Index}条");
            sb.AppendLine($"  地图：{MapLabel(r.Map)}");
            sb.AppendLine($"  地图名：{r.Map}");
            sb.AppendLine($"  路线：{r.DisplayName}");
            sb.AppendLine($"  起点 from：{r.From}");
            sb.AppendLine($"  终点 to：{r.To}");
            sb.AppendLine($"  路径点数量：{r.Points?.Count ?? 0}；接力点数量：{r.Relays?.Count ?? 0}");
            sb.AppendLine($"  未加载原因：{r.SkipReason}");
            bool hasNewIssue = r.HardIssues.Any(i => !i.Known);
            if (r.KnownSkip && hasNewIssue)
                sb.AppendLine($"  状态：已知问题（{r.KnownSkipId}），同时存在新增问题（见第二节失败明细）");
            else if (r.KnownSkip)
                sb.AppendLine($"  状态：已知问题（{r.KnownSkipId}）");
            else
                sb.AppendLine("  状态：新增异常（不在已知问题清单中）");
        }
        sb.AppendLine();
    }

    static void WriteOther(StringBuilder sb, Analysis a)
    {
        sb.AppendLine("八、其他异常与警告");
        sb.AppendLine();
        var warnings = a.Log.Records.Where(r => r.Status == CheckStatus.Warn).ToList();
        if (warnings.Count == 0)
        {
            sb.AppendLine("几何、结构与其他警告：无。");
        }
        else
        {
            sb.AppendLine($"几何、结构与其他警告共 {warnings.Count} 条：");
            foreach (var w in warnings) sb.AppendLine($"  {w.Name}：{w.Detail}");
        }
        sb.AppendLine("除上述未加载路线、各节列出的失败与警告外，未发现其他异常。");
        sb.AppendLine();
    }

    static void WriteConclusion(StringBuilder sb, Analysis a, ReportResult result)
    {
        int exitCode = a.Log.NewFailCount > 0 ? 3 : ((a.Log.FailCount > 0 || a.Log.WarnCount > 0) ? 2 : 0);
        sb.AppendLine("九、检查结论");
        sb.AppendLine();
        sb.AppendLine($"通过项目数量：{a.Log.PassCount}");
        sb.AppendLine($"失败项目数量：{a.Log.FailCount}（其中已知异常 {a.Log.KnownFailCount} 项，新增异常 {a.Log.NewFailCount} 项）");
        sb.AppendLine($"警告项目数量：{a.Log.WarnCount}");
        sb.AppendLine("未覆盖的测试项目：");
        var notCovered = a.Log.Records.Where(r => r.Status == CheckStatus.NotCovered).ToList();
        if (notCovered.Count == 0) sb.AppendLine("  无。");
        else foreach (var n in notCovered) sb.AppendLine($"  - {n.Name}：{n.Detail}");
        sb.AppendLine($"退出状态：{exitCode}（{ExitText(exitCode)}）");
        sb.AppendLine();
        sb.AppendLine("退出状态说明：0=通过；2=仅有已知异常或警告；3=发现新增异常；4=工具执行失败。");
    }

    public static string MapLabel(string map)
    {
        if (string.IsNullOrEmpty(map)) return "(缺少地图)";
        string file = map;
        int slash = file.LastIndexOf('/');
        if (slash >= 0) file = file.Substring(slash + 1);
        string token = file;
        if (file.StartsWith("End_B01", StringComparison.OrdinalIgnoreCase))
        {
            token = "End_B01";
        }
        else if (file.StartsWith("EndA02", StringComparison.OrdinalIgnoreCase))
        {
            token = "EndA02";
        }
        else
        {
            int sep = token.IndexOf('_');
            if (sep > 0) token = token.Substring(0, sep);
        }
        string chapter;
        if (token.StartsWith("HFS", StringComparison.OrdinalIgnoreCase)) chapter = "第一章 黑风山";
        else if (token.StartsWith("HFM", StringComparison.OrdinalIgnoreCase)) chapter = "第二章 黄风岭";
        else if (token.StartsWith("FTT", StringComparison.OrdinalIgnoreCase)) chapter = "第三章 小西天·浮屠界";
        else if (token.StartsWith("End_B01", StringComparison.OrdinalIgnoreCase)) chapter = "第三章 隐·梅山";
        else if (token.StartsWith("LYS", StringComparison.OrdinalIgnoreCase)) chapter = "第三章 小西天";
        else if (token.StartsWith("PSD", StringComparison.OrdinalIgnoreCase)) chapter = "第四章 盘丝洞";
        else if (token.StartsWith("ZYS", StringComparison.OrdinalIgnoreCase)) chapter = "第四章 紫云山";
        else if (token.StartsWith("BSD", StringComparison.OrdinalIgnoreCase)) chapter = "第五章 碧水洞";
        else if (token.StartsWith("HYS", StringComparison.OrdinalIgnoreCase)) chapter = "第五章 火焰山";
        else if (token.StartsWith("BYS", StringComparison.OrdinalIgnoreCase)) chapter = "第六章 花果山";
        else if (token.StartsWith("EndA02", StringComparison.OrdinalIgnoreCase)) chapter = "第六章 石中境";
        else chapter = token.Length > 0 ? token : "未知地图";
        if (chapter == token) return $"未知地图（{token}）";
        return $"{chapter}（{token}）";
    }

    static string MapFileName(string map)
    {
        if (string.IsNullOrEmpty(map)) return "(缺少地图)";
        int slash = map.LastIndexOf('/');
        return slash >= 0 ? map.Substring(slash + 1) : map;
    }
}
