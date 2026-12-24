using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using WkAccess.BM.Navigation;

namespace RouteCheck;

internal static class Checker
{
    public static void Run(Analysis a)
    {
        ModSourceBridge.Verify();

        ClassifyUnloadedRoutes(a);
        AddDuplicateWarnings(a);
        AddRouteWarnings(a);
        EvaluateValidityRecords(a);
        EvaluateForwardMatching(a);
        EvaluateReverseMatching(a);
        EvaluateOneWay(a);
        EvaluateBoundaries(a);
        EvaluateReaderEvidence(a);
        BundledPathReadTests.Run(a);
        AddNotCovered(a);
    }

    // ── 已知未加载路线 / 跳过原因 ────────────────────────────────────────

    static void ClassifyUnloadedRoutes(Analysis a)
    {
        foreach (var r in a.RawRoutes)
        {
            if (r.Loaded) continue;
            if (r.IsObject)
            {
                foreach (var k in a.KnownIssues)
                {
                    if (!MatchesKnownSkipped(r, k)) continue;
                    r.KnownSkip = true;
                    r.KnownSkipId = k.Id;
                    foreach (var issue in r.HardIssues)
                    {
                        if (issue.Message == r.SkipReason)
                        {
                            issue.Known = true;
                            issue.KnownId = k.Id;
                        }
                    }
                    break;
                }
            }
        }
    }

    static bool MatchesKnownSkipped(RawRoute r, KnownIssue k)
    {
        if (k.Type != "route-not-loaded") return false;
        if (!string.Equals(r.Map, k.Map, StringComparison.Ordinal)) return false;
        if ((r.Points?.Count ?? 0) != k.PointCount) return false;
        if (!r.From.AllValid || !r.To.AllValid) return false;
        if (Math.Abs(r.From.X - k.FromX) > 0.01 || Math.Abs(r.From.Y - k.FromY) > 0.01 || Math.Abs(r.From.Z - k.FromZ) > 0.01)
            return false;
        if (Math.Abs(r.To.X - k.ToX) > 0.01 || Math.Abs(r.To.Y - k.ToY) > 0.01 || Math.Abs(r.To.Z - k.ToZ) > 0.01)
            return false;
        foreach (var needle in k.NoteContains)
        {
            if (!r.Note.Contains(needle, StringComparison.Ordinal)) return false;
        }
        return true;
    }

    // ── 合法性/几何警告 ─────────────────────────────────────────────────

    static void AddDuplicateWarnings(Analysis a)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var r in a.RawRoutes)
        {
            if (!r.IsObject) continue;
            string key = DataLoader.DuplicateKey(r);
            if (seen.TryGetValue(key, out int first))
            {
                r.Warnings.Add($"与第 {first} 条路线完全重复（地图、起终点、路径点/接力点、单向标记均一致）");
            }
            else
            {
                seen[key] = r.Index;
            }
        }
    }

    static void AddRouteWarnings(Analysis a)
    {
        foreach (var r in a.RawRoutes)
        {
            if (!r.IsObject) continue;

            AddConsecutiveDuplicateWarnings(r, r.Points, "路径点");
            AddConsecutiveDuplicateWarnings(r, r.Relays, "接力点");

            float pointLen = RouteLengthCm(r.Points);
            float relayLen = RouteLengthCm(r.Relays);
            if ((r.Points?.Count ?? 0) >= 2 && pointLen <= 1f)
                r.Warnings.Add($"零长度路线：路径点平面总长 {pointLen.ToString("0.##", CultureInfo.InvariantCulture)} 厘米");
            if ((r.Relays?.Count ?? 0) >= 2 && relayLen <= 1f)
                r.Warnings.Add($"零长度路线：接力点平面总长 {relayLen.ToString("0.##", CultureInfo.InvariantCulture)} 厘米");

            if ((r.Points?.Count ?? 0) >= 2)
            {
                var first = r.Points![0].ParserVector;
                var last = r.Points[r.Points.Count - 1].ParserVector;
                float gate = ModSourceBridge.EndpointGateCm(pointLen);
                bool firstOk = ModSourceBridge.EndpointHit(first, r.From.ParserVector, gate);
                bool lastOk = ModSourceBridge.EndpointHit(last, r.To.ParserVector, gate);
                if (!firstOk || !lastOk)
                {
                    r.Warnings.Add(
                        "起终点与折线首尾明显偏离（警告，可能是人工设计）：" +
                        $"首点距 from 平面 {ModSourceBridge.DistanceCm(first, r.From.ParserVector).ToString("0.#", CultureInfo.InvariantCulture)} 厘米、" +
                        $"高差 {Math.Abs(first.Z - r.From.ParserVector.Z).ToString("0.#", CultureInfo.InvariantCulture)} 厘米；" +
                        $"末点距 to 平面 {ModSourceBridge.DistanceCm(last, r.To.ParserVector).ToString("0.#", CultureInfo.InvariantCulture)} 厘米、" +
                        $"高差 {Math.Abs(last.Z - r.To.ParserVector.Z).ToString("0.#", CultureInfo.InvariantCulture)} 厘米；" +
                        $"端点闸门 {gate.ToString("0.#", CultureInfo.InvariantCulture)} 厘米 / 高差闸门 {ModSourceBridge.CacheMatchZCm.ToString("0.#", CultureInfo.InvariantCulture)} 厘米");
                }
            }

            if ((r.Relays?.Count ?? 0) >= 2)
            {
                var first = r.Relays![0].ParserVector;
                var last = r.Relays[r.Relays.Count - 1].ParserVector;
                bool firstOk = ModSourceBridge.EndpointHitFixed(first, r.From.ParserVector);
                bool lastOk = ModSourceBridge.EndpointHitFixed(last, r.To.ParserVector);
                if (!firstOk || !lastOk)
                {
                    r.Warnings.Add(
                        "起终点与接力点首尾明显偏离（警告，可能是人工设计）：" +
                        $"首点距 from 平面 {ModSourceBridge.DistanceCm(first, r.From.ParserVector).ToString("0.#", CultureInfo.InvariantCulture)} 厘米；" +
                        $"末点距 to 平面 {ModSourceBridge.DistanceCm(last, r.To.ParserVector).ToString("0.#", CultureInfo.InvariantCulture)} 厘米；" +
                        "接力点链端点采用固定闸门（平面 50 米、高差 5 米）");
                }
            }
        }
    }

    static void AddConsecutiveDuplicateWarnings(RawRoute r, List<RawPoint>? list, string label)
    {
        if (list == null) return;
        for (int i = 1; i < list.Count; i++)
        {
            var p = list[i - 1].ParserVector;
            var q = list[i].ParserVector;
            if (p.X == q.X && p.Y == q.Y && p.Z == q.Z)
                r.Warnings.Add($"解析后第 {i} 与第 {i + 1} 个{label}坐标相同（连续重复坐标）");
        }
    }

    static float RouteLengthCm(List<RawPoint>? list)
    {
        if (list == null || list.Count < 2) return 0f;
        float total = 0f;
        for (int i = 1; i < list.Count; i++)
            total += ModSourceBridge.DistanceCm(list[i - 1].ParserVector, list[i].ParserVector);
        return total;
    }

    static void EvaluateValidityRecords(Analysis a)
    {
        foreach (var r in a.RawRoutes)
        {
            foreach (var issue in r.HardIssues)
                a.Log.Fail($"数据合法性 第{r.Index}条", issue.Message, issue.Known);
            foreach (var w in r.Warnings)
                a.Log.Warn($"数据警告 第{r.Index}条", w);
            if (r.HardIssues.Count == 0 && r.Warnings.Count == 0)
                a.Log.Pass($"数据合法性 第{r.Index}条");
        }
    }

    // ── 端点匹配 ─────────────────────────────────────────────────────────

    enum PathMatch
    {
        NoMatch,
        ExpectedForward,
        ExpectedReverse,
        OtherRoute,
        InvalidPath,
        Ambiguous,
        Unknown,
    }

    sealed class PathClassification
    {
        public PathMatch Kind;
        public RouteFollower.CachedPath? Other;
        public int OtherRawIndex;
        public string Detail = "";
        public string CandidateList = "";
    }

    sealed class PathCandidate
    {
        public RouteFollower.CachedPath Cp = null!;
        public int RawIndex;
        public bool Reversed;
    }

    static void EvaluateForwardMatching(Analysis a)
    {
        var routes = a.Loaded.Where(cp => cp.Points.Count >= 2).ToList();
        a.ForwardTested = routes.Count;
        foreach (var cp in routes)
        {
            int rawIndex = RawIndexOf(a, cp);
            ModSourceBridge.SetCurrentMap(cp.Map);
            bool ok = ModSourceBridge.TryCacheRoute(cp.From, cp.To, out var path);
            var selected = ModSourceBridge.LastMatchedRoute;
            bool selectedReversed = ModSourceBridge.LastMatchedReversed;
            if (!ok)
            {
                a.ForwardFail++;
                a.Log.Fail($"正向端点匹配 第{rawIndex}条", "模拟玩家在路线 from、目标在路线 to，实际 TryCacheRoute 未匹配到任何路线");
                continue;
            }
            var c = ClassifyPath(a, cp, path, selected, selectedReversed, false);
            switch (c.Kind)
            {
                case PathMatch.ExpectedForward:
                    a.ForwardSuccess++;
                    a.Log.Pass($"正向端点匹配 第{rawIndex}条");
                    break;
                case PathMatch.ExpectedReverse:
                    a.ForwardFail++;
                    a.Log.Fail($"正向端点匹配 第{rawIndex}条", "返回了本路线的反向排列（方向错误）");
                    break;
                case PathMatch.InvalidPath:
                    a.ForwardFail++;
                    a.Log.Fail($"正向端点匹配 第{rawIndex}条", c.Detail);
                    break;
                case PathMatch.OtherRoute:
                    a.ForwardFail++;
                    a.ForwardOther++;
                    a.Log.Fail($"正向端点匹配 第{rawIndex}条", $"匹配到其他路线 第{c.OtherRawIndex}条（未命中预期路线）");
                    break;
                case PathMatch.Ambiguous:
                    a.ForwardFail++;
                    a.ForwardOther++;
                    a.Log.Fail($"正向端点匹配 第{rawIndex}条", $"匹配到多条路线，无法唯一确定：{c.CandidateList}");
                    break;
                default:
                    a.ForwardFail++;
                    a.Log.Fail($"正向端点匹配 第{rawIndex}条", "返回的路径点与任何已加载路线都不相同（异常）");
                    break;
            }
        }
    }

    static void EvaluateReverseMatching(Analysis a)
    {
        var routes = a.Loaded.Where(cp => !cp.OneWay && cp.Points.Count >= 2).ToList();
        a.ReverseTested = routes.Count;
        foreach (var cp in routes)
        {
            int rawIndex = RawIndexOf(a, cp);
            ModSourceBridge.SetCurrentMap(cp.Map);
            bool ok = ModSourceBridge.TryCacheRoute(cp.To, cp.From, out var path);
            var selected = ModSourceBridge.LastMatchedRoute;
            bool selectedReversed = ModSourceBridge.LastMatchedReversed;
            if (!ok)
            {
                a.ReverseFail++;
                a.Log.Fail($"反向端点匹配 第{rawIndex}条", "双向路线模拟玩家在路线 to、目标在路线 from，实际 TryCacheRoute 未匹配到任何路线");
                continue;
            }
            var c = ClassifyPath(a, cp, path, selected, selectedReversed, true);
            switch (c.Kind)
            {
                case PathMatch.ExpectedReverse:
                    a.ReverseSuccess++;
                    a.Log.Pass($"反向端点匹配 第{rawIndex}条");
                    break;
                case PathMatch.ExpectedForward:
                    a.ReverseFail++;
                    a.Log.Fail($"反向端点匹配 第{rawIndex}条", "返回了正向排列（方向错误），没有反向复用");
                    break;
                case PathMatch.InvalidPath:
                    a.ReverseFail++;
                    a.Log.Fail($"反向端点匹配 第{rawIndex}条", c.Detail);
                    break;
                case PathMatch.OtherRoute:
                    a.ReverseFail++;
                    a.ReverseOther++;
                    a.Log.Fail($"反向端点匹配 第{rawIndex}条", $"匹配到其他路线 第{c.OtherRawIndex}条（未取得本路线反向排列）");
                    break;
                case PathMatch.Ambiguous:
                    a.ReverseFail++;
                    a.ReverseOther++;
                    a.Log.Fail($"反向端点匹配 第{rawIndex}条", $"匹配到多条路线，无法唯一确定：{c.CandidateList}");
                    break;
                default:
                    a.ReverseFail++;
                    a.Log.Fail($"反向端点匹配 第{rawIndex}条", "返回的路径点与任何已加载路线都不相同（异常）");
                    break;
            }
        }
    }

    static void EvaluateOneWay(Analysis a)
    {
        var routes = a.Loaded.Where(cp => cp.OneWay && cp.Points.Count >= 2).ToList();
        a.OneWayTotal = routes.Count;
        try
        {
            foreach (var cp in routes)
            {
                int rawIndex = RawIndexOf(a, cp);

                // 单条路线隔离：正向必须命中
                ModSourceBridge.SetRoutes(new[] { cp });
                ModSourceBridge.SetCurrentMap(cp.Map);
                bool isolatedForward = ModSourceBridge.TryCacheRoute(cp.From, cp.To, out var fwdPath);
                bool isolatedForwardExpected = isolatedForward && PathEquals(fwdPath, cp.Points, false);
                if (isolatedForwardExpected)
                {
                    a.OneWayIsolatedForwardOk++;
                    a.Log.Pass($"单向路线隔离正向 第{rawIndex}条");
                }
                else
                {
                    a.Log.Fail($"单向路线隔离正向 第{rawIndex}条", "隔离后正向未能匹配到本路线正向排列");
                }

                // 单条路线隔离：反向必须不得命中本单向路线
                bool isolatedReverse = ModSourceBridge.TryCacheRoute(cp.To, cp.From, out var revPath);
                if (!isolatedReverse)
                {
                    a.OneWayIsolatedReverseBlocked++;
                    a.Log.Pass($"单向路线隔离反向 第{rawIndex}条");
                }
                else
                {
                    string kind = PathEquals(revPath, cp.Points, false) ? "正向排列"
                        : (PathEquals(revPath, cp.Points, true) ? "反向排列" : "其他路径");
                    a.Log.Fail($"单向路线隔离反向 第{rawIndex}条",
                        $"隔离后反向请求仍被本单向路线匹配（返回{kind}），单向限制未生效");
                }

                // 完整路线库：反向不得误用本单向路线；命中其他路线时单独记录为合法返回路线
                ModSourceBridge.SetRoutes(a.Loaded);
                ModSourceBridge.SetCurrentMap(cp.Map);
                bool fullReverse = ModSourceBridge.TryCacheRoute(cp.To, cp.From, out var fullPath);
                if (!fullReverse)
                {
                    a.OneWayFullReverseSafe++;
                    a.Log.Pass($"单向路线完整库反向 第{rawIndex}条", "未匹配到任何路线（单向限制生效）");
                }
                else
                {
                    // 身份判断必须限定当前地图，并核对方向和单向限制；不能只按路径点坐标挑第一条。
                    var candidates = FindRouteCandidates(a, fullPath, cp, cp.Map);
                    bool cpCouldBeSource = isolatedReverse && PathEquals(fullPath, revPath, false);
                    var legalCandidates = candidates.Where(c => IsLegalReturnCandidate(c, cp.To, cp.From)).ToList();

                    if (cpCouldBeSource)
                    {
                        if (legalCandidates.Count == 0)
                        {
                            a.Log.Fail($"单向路线完整库反向 第{rawIndex}条",
                                "完整路线库反向请求仍被本单向路线复用，单向限制失效");
                        }
                        else
                        {
                            a.Log.Fail($"单向路线完整库反向 第{rawIndex}条",
                                $"反向请求路径无法唯一确定来源：本单向路线隔离时也能反向匹配，当前地图另有候选 {CandidateList(legalCandidates)} 提供相同路径");
                        }
                    }
                    else if (legalCandidates.Count == 0)
                    {
                        if (candidates.Count == 0)
                        {
                            a.Log.Fail($"单向路线完整库反向 第{rawIndex}条",
                                "反向请求返回了无法对应到当前地图任何已加载路线的路径");
                        }
                        else
                        {
                            a.Log.Fail($"单向路线完整库反向 第{rawIndex}条",
                                "反向请求命中的路线不满足当前查询方向或单向限制，不构成合法返回路线");
                        }
                    }
                    else if (legalCandidates.Count > 1)
                    {
                        a.Log.Fail($"单向路线完整库反向 第{rawIndex}条",
                            $"反向请求匹配到当前地图多条可能被 TryCacheRoute 返回的候选，无法唯一确定：{CandidateList(legalCandidates)}");
                    }
                    else
                    {
                        var c = legalCandidates[0];
                        a.OneWayFullReverseSafe++;
                        a.LegalReturnCount++;
                        string line = $"第 {rawIndex} 条单向路线反向请求命中第 {c.RawIndex} 条路线（同地图合法返回路线，不计为单向失效）";
                        a.LegalReturnLines.Add(line);
                        a.Log.Pass($"单向路线完整库反向 第{rawIndex}条", line);
                    }
                }
            }
        }
        finally
        {
            ModSourceBridge.SetRoutes(a.Loaded);
        }
    }

    static bool SamePoint(FVector a, FVector b)
        => a.X == b.X && a.Y == b.Y && a.Z == b.Z;

    static PathClassification ClassifyPath(
        Analysis a, RouteFollower.CachedPath expected, List<FVector> path,
        RouteFollower.CachedPath? selected, bool selectedReversed, bool expectedReversed)
    {
        static PathClassification Invalid(string reason)
            => new PathClassification { Kind = PathMatch.InvalidPath, Detail = reason };

        if (selected == null)
            return Invalid("匹配返回成功，但未记录实际选中的路线");

        bool same = ReferenceEquals(selected, expected)
            || SameRouteIdentity(selected, expected);

        // 两条记录方向互换时，按本次查询方向判断单向限制。
        // 一条是单向、另一条是双向，也可能是合法的回程组合。
        bool mirror = !same
            && selectedReversed != expectedReversed
            && string.Equals(selected.Map, expected.Map, StringComparison.Ordinal)
            && SamePoint(selected.From, expected.To)
            && SamePoint(selected.To, expected.From)
            && PathEquals(selected.Points, expected.Points, true)
            && PathEquals(selected.Relays, expected.Relays, true);

        if (!same && !mirror)
            return new PathClassification
            {
                Kind = PathMatch.OtherRoute,
                Other = selected,
                OtherRawIndex = RawIndexOf(a, selected)
            };

        if ((selected.OneWay && selectedReversed) || (expected.OneWay && expectedReversed))
            return Invalid("方向错误：单向路线被反向使用");
        if (same && selectedReversed != expectedReversed)
            return Invalid("方向错误：实际选择方向与查询方向不符");

        // 无论是本条、完全重复还是等价回程，统一验证最终返回值。
        if (path.Count != expected.Points.Count)
            return Invalid($"路径点数量不符，预期 {expected.Points.Count}，实际 {path.Count}");

        if (!PathEquals(path, expected.Points, expectedReversed))
        {
            if (PathEquals(path, expected.Points, !expectedReversed))
                return Invalid("路径顺序错误：实际返回的路径点与预期顺序相反");
            return Invalid("路径内容不符：返回的坐标序列与预期不一致");
        }

        return new PathClassification
        {
            Kind = expectedReversed ? PathMatch.ExpectedReverse : PathMatch.ExpectedForward
        };
    }

    static bool SameRouteIdentity(RouteFollower.CachedPath a, RouteFollower.CachedPath b)
    {
        if (!string.Equals(a.Map, b.Map, StringComparison.Ordinal)) return false;
        if (a.OneWay != b.OneWay) return false;
        if (a.From.X != b.From.X || a.From.Y != b.From.Y || a.From.Z != b.From.Z) return false;
        if (a.To.X != b.To.X || a.To.Y != b.To.Y || a.To.Z != b.To.Z) return false;
        return PathEquals(a.Points, b.Points, false) && PathEquals(a.Relays, b.Relays, false);
    }

    /// <summary>按“当前地图 + 路径点序列（正向或反向）”查找候选路线，不跨地图，不假设唯一。</summary>
    static List<PathCandidate> FindRouteCandidates(Analysis a, List<FVector> path,
                                                   RouteFollower.CachedPath? exclude, string mapName)
    {
        var result = new List<PathCandidate>();
        foreach (var cp in a.Loaded)
        {
            if (ReferenceEquals(cp, exclude)) continue;
            if (cp.Points.Count < 2) continue;
            if (!string.Equals(cp.Map, mapName, StringComparison.Ordinal)) continue;
            if (PathEquals(path, cp.Points, false))
                result.Add(new PathCandidate { Cp = cp, RawIndex = RawIndexOf(a, cp), Reversed = false });
            else if (PathEquals(path, cp.Points, true))
                result.Add(new PathCandidate { Cp = cp, RawIndex = RawIndexOf(a, cp), Reversed = true });
        }
        return result;
    }

    static bool IsLegalReturnCandidate(PathCandidate candidate, FVector origin, FVector goal)
    {
        var cp = candidate.Cp;
        float gate = ModSourceBridge.EndpointGateCm(cp.LenCm);
        if (!candidate.Reversed)
            return ModSourceBridge.EndpointHit(origin, cp.From, gate)
                && ModSourceBridge.EndpointHit(goal, cp.To, gate);
        return !cp.OneWay
            && ModSourceBridge.EndpointHit(origin, cp.To, gate)
            && ModSourceBridge.EndpointHit(goal, cp.From, gate);
    }

    static string CandidateList(IEnumerable<PathCandidate> candidates)
    {
        return string.Join("、", candidates.Select(c => $"第 {c.RawIndex} 条（{(c.Reversed ? "反向" : "正向")}排列）"));
    }

    static bool PathEquals(List<FVector> actual, List<FVector> expected, bool reversed)
    {
        if (actual.Count != expected.Count) return false;
        for (int i = 0; i < actual.Count; i++)
        {
            var e = reversed ? expected[expected.Count - 1 - i] : expected[i];
            if (actual[i].X != e.X || actual[i].Y != e.Y || actual[i].Z != e.Z) return false;
        }
        return true;
    }

    static int RawIndexOf(Analysis a, RouteFollower.CachedPath cp)
        => a.LoadedRawIndex.TryGetValue(cp, out int idx) ? idx + 1 : 0;

    // ── 高度/边界条件（独立构造的临时测试数据）─────────────────────────

    static void EvaluateBoundaries(Analysis a)
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "RouteCheck-boundary-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);

            // 长路线：200 米，3 个路径点
            string basePath = Path.Combine(tempDir, "base.json");
            WriteUtf8(basePath, RouteJson("Synthetic/MapA",
                (0, 0, 0), (20000, 0, 0),
                new[] { (0.0, 0.0, 0.0), (10000.0, 0.0, 0.0), (20000.0, 0.0, 0.0) }, false, "边界测试长路线"));
            var baseRoutes = ModSourceBridge.ParseRouteFile(basePath);
            if (baseRoutes.Count != 1)
                throw new ToolException($"边界测试长路线未被实际解析器加载（实际 {baseRoutes.Count} 条），无法继续边界检查。");
            var longRoute = baseRoutes[0];
            float gate = ModSourceBridge.EndpointGateCm(longRoute.LenCm);
            float zGate = ModSourceBridge.CacheMatchZCm;

            // 平面距离
            RunBoundary(a, "平面距离在允许范围内",
                $"闸门 {gate:0.#} 厘米，实际偏移 {gate - 1:0.#} 厘米，预期匹配",
                new[] { longRoute }, longRoute.Map,
                new FVector(longRoute.From.X + gate - 1, longRoute.From.Y, longRoute.From.Z), longRoute.To, true);
            RunBoundary(a, "平面距离超过允许范围",
                $"闸门 {gate:0.#} 厘米，实际偏移 {gate + 1:0.#} 厘米，预期不匹配",
                new[] { longRoute }, longRoute.Map,
                new FVector(longRoute.From.X + gate + 1, longRoute.From.Y, longRoute.From.Z), longRoute.To, false);

            // 高度差
            RunBoundary(a, "高度差在允许范围内",
                $"高差闸门 {zGate:0.#} 厘米，实际偏移 {zGate - 1:0.#} 厘米，预期匹配",
                new[] { longRoute }, longRoute.Map,
                new FVector(longRoute.From.X, longRoute.From.Y, longRoute.From.Z + zGate - 1), longRoute.To, true);
            RunBoundary(a, "高度差超过允许范围",
                $"高差闸门 {zGate:0.#} 厘米，实际偏移 {zGate + 1:0.#} 厘米，预期不匹配",
                new[] { longRoute }, longRoute.Map,
                new FVector(longRoute.From.X, longRoute.From.Y, longRoute.From.Z + zGate + 1), longRoute.To, false);

            // 临界值：平面与高差都恰好压在闸门上（源码使用 <=）
            RunBoundary(a, "距离恰好位于临界值",
                $"平面 {gate:0.#} 厘米、高差 {zGate:0.#} 厘米，预期匹配（源码使用 <=）",
                new[] { longRoute }, longRoute.Map,
                new FVector(longRoute.From.X + gate, longRoute.From.Y, longRoute.From.Z + zGate), longRoute.To, true);

            // 同平面坐标、不同楼层
            RunBoundary(a, "起终点处于相同平面坐标但不同楼层（起点在另一层）",
                $"玩家与起点平面重合，但高差 {zGate * 2:0.#} 厘米，超过高差闸门，预期不匹配",
                new[] { longRoute }, longRoute.Map,
                new FVector(longRoute.From.X, longRoute.From.Y, longRoute.From.Z + zGate * 2), longRoute.To, false);
            RunBoundary(a, "起终点处于相同平面坐标但不同楼层（目标在另一层）",
                $"目标与终点平面重合，但高差 {zGate + 100:0.#} 厘米，超过高差闸门，预期不匹配",
                new[] { longRoute }, longRoute.Map,
                longRoute.From,
                new FVector(longRoute.To.X, longRoute.To.Y, longRoute.To.Z + zGate + 100), false);

            // 短路线动态半径：20 米路线
            string shortPath = Path.Combine(tempDir, "short.json");
            WriteUtf8(shortPath, RouteJson("Synthetic/MapA",
                (0, 0, 0), (2000, 0, 0),
                new[] { (0.0, 0.0, 0.0), (1000.0, 0.0, 0.0), (2000.0, 0.0, 0.0) }, false, "边界测试短路线"));
            var shortRoutes = ModSourceBridge.ParseRouteFile(shortPath);
            if (shortRoutes.Count != 1)
                throw new ToolException($"边界测试短路线未被实际解析器加载（实际 {shortRoutes.Count} 条），无法继续边界检查。");
            var shortRoute = shortRoutes[0];
            float shortGate = ModSourceBridge.EndpointGateCm(shortRoute.LenCm);
            a.BoundaryTotal++;
            if (shortGate < gate) a.BoundaryPass++;
            if (shortGate < gate)
                a.Log.Pass("短路线的动态匹配半径", $"20 米路线闸门 {shortGate:0.#} 厘米，小于 200 米路线闸门 {gate:0.#} 厘米");
            else
                a.Log.Fail("短路线的动态匹配半径", $"20 米路线闸门 {shortGate:0.#} 厘米，不小于 200 米路线闸门 {gate:0.#} 厘米（未随长度收缩）");

            RunBoundary(a, "短路线动态半径内",
                $"短路线闸门 {shortGate:0.#} 厘米，实际偏移 {shortGate - 1:0.#} 厘米，预期匹配",
                new[] { shortRoute }, shortRoute.Map,
                new FVector(shortRoute.From.X + shortGate - 1, shortRoute.From.Y, shortRoute.From.Z), shortRoute.To, true);
            RunBoundary(a, "短路线动态半径外",
                $"短路线闸门 {shortGate:0.#} 厘米，实际偏移 {shortGate + 1:0.#} 厘米，预期不匹配",
                new[] { shortRoute }, shortRoute.Map,
                new FVector(shortRoute.From.X + shortGate + 1, shortRoute.From.Y, shortRoute.From.Z), shortRoute.To, false);

            // 不同地图不得匹配
            RunBoundary(a, "不同地图不得错误匹配",
                "路线属于 Synthetic/MapA，当前地图设为 Synthetic/OtherMap，预期不匹配",
                new[] { longRoute }, "Synthetic/OtherMap", longRoute.From, longRoute.To, false);

            // 路径点数量规则：两点折线应被 ParsePathFile 加载，只有一点或空列表才跳过。
            CheckLoadedSynthetic(a, tempDir, "只有两个路径点的路线",
                RouteJson("Synthetic/MapA", (0, 0, 0), (2000, 0, 0),
                    new[] { (0.0, 0.0, 0.0), (2000.0, 0.0, 0.0) }, false, "两点路线"));
            CheckNotLoadedSynthetic(a, tempDir, "同坐标两点路线",
                RouteJson("Synthetic/MapA", (1000, 2000, 3000), (1000, 2000, 3000),
                    new[] { (1100.0, 2000.0, 3000.0), (1000.0, 2000.0, 3000.0) }, false, "同坐标路线"));
            CheckNotLoadedSynthetic(a, tempDir, "只有一个路径点的路线",
                RouteJson("Synthetic/MapA", (0, 0, 0), (0, 0, 0),
                    new[] { (0.0, 0.0, 0.0) }, false, "一点路线"));
            CheckNotLoadedSynthetic(a, tempDir, "空路径点列表",
                RouteJson("Synthetic/MapA", (0, 0, 0), (0, 0, 0),
                    Array.Empty<(double, double, double)>(), false, "空路径点路线"));
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
            ModSourceBridge.SetRoutes(a.Loaded);
        }
    }

    static void RunBoundary(Analysis a, string name, string detail, RouteFollower.CachedPath[] routes,
                            string map, FVector origin, FVector goal, bool expectMatch)
    {
        a.BoundaryTotal++;
        ModSourceBridge.SetRoutes(routes);
        ModSourceBridge.SetCurrentMap(map);
        bool actual = ModSourceBridge.TryCacheRoute(origin, goal, out _);
        string text = $"{detail}；实际{(actual ? "匹配" : "不匹配")}";
        if (actual == expectMatch)
        {
            a.BoundaryPass++;
            a.Log.Pass("边界测试 " + name, text);
        }
        else
        {
            a.Log.Fail("边界测试 " + name, text + "；与预期不一致");
        }
    }

    // ── 内置路线读取：正式库逐字段对照和指定路线证据 ─────────────────────

    static void EvaluateReaderEvidence(Analysis a)
    {
        int checkedCount = 0;
        string? firstMismatch = null;
        // 身份匹配允许输入文件重排，但加载结果必须保持本次输入中可加载条目的相对顺序。
        int previousIndex = -1;
        string? orderError = null;
        foreach (var cp in a.Loaded)
        {
            if (!a.LoadedRawIndex.TryGetValue(cp, out int rawIndex))
            {
                firstMismatch ??= "加载路线缺少原始条目对应";
                orderError ??= "缺少原始条目，无法确认顺序";
                continue;
            }
            var raw = a.RawRoutes[rawIndex];
            checkedCount++;
            if (rawIndex <= previousIndex)
                orderError ??= $"加载顺序错误：第 {checkedCount} 个结果对应原始第 {raw.Index} 条，前一个结果对应第 {previousIndex + 1} 条";
            previousIndex = rawIndex;
            string? diff = CompareRawAndLoaded(raw, cp);
            if (diff != null) firstMismatch ??= $"第 {raw.Index} 条：{diff}";
        }
        AddBoundaryCheck(a, "路线加载顺序", orderError == null,
            orderError ?? $"已加载的 {checkedCount} 条路线保持输入文件中的相对顺序");
        AddBoundaryCheck(a, "正式库字段逐条对照",
            firstMismatch == null,
            $"已对照 {checkedCount} 条已加载路线的 Map、Note、From、To、Points、Relays、OneWay 和 LenCm" +
            (firstMismatch == null ? "，全部一致" : $"；首个差异：{firstMismatch}"));

        var twoPoint = a.Loaded.FirstOrDefault(cp =>
            cp.Note.Contains("褐铁战车 → 灰烬林-春秋寨", StringComparison.Ordinal));
        bool twoOk = false;
        string twoDetail;
        if (twoPoint == null)
        {
            twoDetail = "正式库中找不到褐铁战车 → 灰烬林-春秋寨路线";
        }
        else
        {
            ModSourceBridge.SetRoutes(a.Loaded);
            ModSourceBridge.SetCurrentMap(twoPoint.Map);
            bool fwdOk = ModSourceBridge.TryCacheRoute(twoPoint.From, twoPoint.To, out var fwd)
                && ReferenceEquals(ModSourceBridge.LastMatchedRoute, twoPoint)
                && !ModSourceBridge.LastMatchedReversed
                && PathEquals(fwd, twoPoint.Points, false);
            bool revOk = ModSourceBridge.TryCacheRoute(twoPoint.To, twoPoint.From, out var rev)
                && ReferenceEquals(ModSourceBridge.LastMatchedRoute, twoPoint)
                && ModSourceBridge.LastMatchedReversed
                && PathEquals(rev, twoPoint.Points, true);
            twoOk = twoPoint.Points.Count == 2 && fwdOk && revOk;
            twoDetail = $"路线文字包含『褐铁战车 → 灰烬林-春秋寨』，路径点 {twoPoint.Points.Count} 个；" +
                $"地图={twoPoint.Map}；起={FormatVector(twoPoint.From)}；终={FormatVector(twoPoint.To)}；" +
                $"正向命中={fwdOk}；反向命中并反转点序={revOk}；正向点列={FormatPath(twoPoint.Points)}；反向点列={FormatPath(revOk ? rev : new List<FVector>())}";
            AddBoundaryCheck(a, "正式库两点路线双向回放", twoOk, twoDetail);
        }

        var skipped = a.RawRoutes.FirstOrDefault(r =>
            r.Note.Contains("红孩儿（从陨砖坑可导航到此） → 夜叉王", StringComparison.Ordinal));
        bool skippedOk = false;
        string skippedDetail;
        if (skipped == null)
        {
            skippedDetail = "正式库中找不到红孩儿 → 夜叉王路线";
        }
        else
        {
            bool sameXyz = skipped.From.AllValid && skipped.To.AllValid
                && skipped.From.ParserX == skipped.To.ParserX
                && skipped.From.ParserY == skipped.To.ParserY
                && skipped.From.ParserZ == skipped.To.ParserZ;
            skippedOk = !skipped.Loaded && sameXyz
                && (skipped.Points?.Count ?? 0) == 2
                && skipped.SkipReason.Contains("起点和终点坐标完全相同", StringComparison.Ordinal);
            skippedDetail = $"原始序号 {skipped.Index}（仅供定位）；地图={skipped.Map}；起={skipped.From}；终={skipped.To}；" +
                $"两端完整且 XYZ 完全相同={sameXyz}；路径点 {skipped.Points?.Count ?? 0} 个；" +
                $"是否加载={skipped.Loaded}；跳过原因={skipped.SkipReason}";
            AddBoundaryCheck(a, "正式库同坐标站点继续跳过", skippedOk, skippedDetail);
        }
        ModSourceBridge.SetRoutes(a.Loaded);
    }

    static string? CompareRawAndLoaded(RawRoute raw, RouteFollower.CachedPath cp)
    {
        if (raw.Map != cp.Map) return $"Map={cp.Map}，预期 {raw.Map}";
        if (raw.Note != cp.Note) return $"Note={cp.Note}，预期 {raw.Note}";
        if (raw.OneWay != cp.OneWay) return $"OneWay={cp.OneWay}，预期 {raw.OneWay}";
        if (!SameRawVector(raw.From, cp.From)) return "From 不一致";
        if (!SameRawVector(raw.To, cp.To)) return "To 不一致";
        if (!SameRawPoints(raw.Points, cp.Points)) return "Points 不一致";
        if (!SameRawPoints(raw.Relays, cp.Relays)) return "Relays 不一致";
        bool sameEndpoint = raw.From.AllValid && raw.To.AllValid
            && raw.From.ParserX == raw.To.ParserX
            && raw.From.ParserY == raw.To.ParserY
            && raw.From.ParserZ == raw.To.ParserZ;
        float expectedLen = 0f;
        if ((raw.Points?.Count ?? 0) >= 2 && !sameEndpoint)
        {
            for (int i = 1; i < raw.Points!.Count; i++)
                expectedLen += ModSourceBridge.DistanceCm(raw.Points[i - 1].ParserVector, raw.Points[i].ParserVector);
        }
        if (BitConverter.SingleToInt32Bits(cp.LenCm) != BitConverter.SingleToInt32Bits(expectedLen))
            return $"LenCm={cp.LenCm}，预期 {expectedLen}";
        return null;
    }

    static bool SameRawVector(RawPoint raw, FVector loaded)
        => BitConverter.SingleToInt32Bits(raw.ParserX) == BitConverter.SingleToInt32Bits(loaded.X)
        && BitConverter.SingleToInt32Bits(raw.ParserY) == BitConverter.SingleToInt32Bits(loaded.Y)
        && BitConverter.SingleToInt32Bits(raw.ParserZ) == BitConverter.SingleToInt32Bits(loaded.Z);

    static bool SameRawPoints(List<RawPoint>? raw, List<FVector> loaded)
    {
        int rawCount = raw?.Count ?? 0;
        if (rawCount != loaded.Count) return false;
        for (int i = 0; i < rawCount; i++)
        {
            if (!SameRawVector(raw![i], loaded[i])) return false;
        }
        return true;
    }

    static void AddBoundaryCheck(Analysis a, string name, bool ok, string detail)
    {
        a.BoundaryTotal++;
        if (ok)
        {
            a.BoundaryPass++;
            a.Log.Pass("边界测试 " + name, detail);
        }
        else
        {
            a.Log.Fail("边界测试 " + name, detail);
        }
    }

    static string FormatVector(FVector v)
        => $"({v.X.ToString("0.###", CultureInfo.InvariantCulture)},{v.Y.ToString("0.###", CultureInfo.InvariantCulture)},{v.Z.ToString("0.###", CultureInfo.InvariantCulture)})";

    static string FormatPath(List<FVector> path)
        => "[" + string.Join(",", path.Select(FormatVector)) + "]";

    static void CheckNotLoadedSynthetic(Analysis a, string tempDir, string name, string json)
    {
        a.BoundaryTotal++;
        string path = Path.Combine(tempDir, name.Replace(" ", "_") + ".json");
        WriteUtf8(path, json);
        var routes = ModSourceBridge.ParseRouteFile(path);
        if (routes.Count == 0)
        {
            a.BoundaryPass++;
            a.Log.Pass("边界测试 " + name, "实际 ParsePathFile 加载 0 条，符合当前加载规则");
        }
        else
        {
            a.Log.Fail("边界测试 " + name, $"实际 ParsePathFile 加载 {routes.Count} 条，预期 0 条");
        }
    }

    static void CheckLoadedSynthetic(Analysis a, string tempDir, string name, string json)
    {
        a.BoundaryTotal++;
        string path = Path.Combine(tempDir, name.Replace(" ", "_") + ".json");
        WriteUtf8(path, json);
        var routes = ModSourceBridge.ParseRouteFile(path);
        if (routes.Count == 1 && routes[0].Points.Count == 2)
        {
            a.BoundaryPass++;
            a.Log.Pass("边界测试 " + name, "实际 ParsePathFile 加载 1 条两点折线，符合当前加载规则");
        }
        else
        {
            a.Log.Fail("边界测试 " + name, $"实际 ParsePathFile 加载 {routes.Count} 条，预期 1 条且为 2 个路径点");
        }
    }

    static string RouteJson(string map, (double x, double y, double z) from, (double x, double y, double z) to,
                            (double x, double y, double z)[] points, bool oneway, string note)
    {
        string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        string P((double x, double y, double z) p) => $"{{\"x\":{F(p.x)},\"y\":{F(p.y)},\"z\":{F(p.z)}}}";
        var sb = new StringBuilder();
        sb.Append('[');
        sb.Append('{');
        sb.Append("\"map\":").Append(System.Text.Json.JsonSerializer.Serialize(map)).Append(',');
        sb.Append("\"note\":").Append(System.Text.Json.JsonSerializer.Serialize(note)).Append(',');
        if (oneway) sb.Append("\"oneway\":true,");
        sb.Append("\"from\":").Append(P(from)).Append(',');
        sb.Append("\"to\":").Append(P(to)).Append(',');
        sb.Append("\"points\":[");
        for (int i = 0; i < points.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(P(points[i]));
        }
        sb.Append("]}]");
        return sb.ToString();
    }

    static void WriteUtf8(string path, string text)
    {
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }

    // ── 未覆盖项 ─────────────────────────────────────────────────────────

    static void AddNotCovered(Analysis a)
    {
        a.Log.NotCovered("游戏内实际 NavMesh 寻路与导航跟随", "需要启动游戏，不在本次离线检查范围");
        a.Log.NotCovered("路线规划器 RoutePlanner 完整自动化测试", "任务书明确本次暂不要求完成整个规划器的自动化测试");
        a.Log.NotCovered("接力点路线的实际分段导航",
            a.LoadedRelayCount == 0 ? "当前已加载数据中没有接力点路线" : "离线环境无法模拟游戏 NavMesh 分段导航");
        a.Log.NotCovered("读屏播报与实机交互", "不在本次离线检查范围");
    }
}
