using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using WkAccess.BM.Navigation;

namespace RouteCheck;

internal static class DataLoader
{
    public static void LoadFormalData(Analysis a, string dataPath, string knownIssuesPath)
    {
        a.DataPath = Path.GetFullPath(dataPath);
        if (!File.Exists(a.DataPath))
            throw new ToolException($"原始路线数据文件不存在：{a.DataPath}");
        a.DataSha256 = RepoPaths.Sha256(a.DataPath);

        string text;
        try
        {
            text = File.ReadAllText(a.DataPath, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            throw new ToolException($"读取原始路线数据文件失败：{a.DataPath}：{ex.Message}", ex);
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(text);
        }
        catch (JsonException ex)
        {
            throw new ToolException($"原始路线数据文件不是合法的 JSON，无法解析：{a.DataPath}。{ex.Message}", ex);
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                throw new ToolException($"原始路线数据文件顶层不是 JSON 数组：{a.DataPath}");
            int index = 0;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                index++;
                a.RawRoutes.Add(ParseRawRoute(el, index));
            }
        }

        LoadKnownIssues(a, knownIssuesPath);

        // 真实调用从正式源码提取并编译的 LoadBundledPaths()，由它自己把解析结果加入 _bundledPaths。
        var loaded = ModSourceBridge.LoadBundledPathsFromFile(a.DataPath);
        a.Loaded.AddRange(loaded);

        MatchRawToLoaded(a);

        int ruleLoaded = 0;
        foreach (var r in a.RawRoutes) if (r.LoadableByRule) ruleLoaded++;
        if (ruleLoaded != a.Loaded.Count)
        {
            throw new ToolException(
                $"实际加载入口 LoadBundledPaths 加载了 {a.Loaded.Count} 条，但按正式源码加载规则推演为 {ruleLoaded} 条，二者不一致。" +
                "这通常意味着 LoadBundledPaths 中解析结果被清空/重新赋值/改加到其他集合，或加载规则发生了无法确认的变化；工具停止运行，不会用推演结果冒充实际加载结果。");
        }

        if (a.RawRoutes.Count == 0)
        {
            a.Log.Fail("基础统计 原始路线数量",
                "原始路线文件是空数组（0 条）。这通常意味着路线数据整体丢失或被误清空；不视为正常通过。");
        }
        else if (a.Loaded.Count == 0)
        {
            a.Log.Fail("基础统计 实际加载路线数量",
                $"原始路线有 {a.RawRoutes.Count} 条，但模组实际加载 0 条。请检查地图名称、路径点/接力点数量或解析规则；不视为正常通过。");
        }

        a.Log.Pass("原始 JSON 数据读取", $"共 {a.RawRoutes.Count} 条原始路线");
        a.Log.Pass("调用模组实际 LoadBundledPaths 加载入口", $"实际加载 {a.Loaded.Count} 条");
        a.Log.Pass("原始条目与模组解析结果一一对应", $"已按地图、备注、起终点、路径点/接力点、单向标记完成核对（共 {a.Loaded.Count} 条；加载顺序与逐条 LenCm 对照见第六节）");
    }

    static RawRoute ParseRawRoute(JsonElement el, int index)
    {
        var r = new RawRoute { Index = index };
        if (el.ValueKind != JsonValueKind.Object)
        {
            r.IsObject = false;
            r.HardIssues.Add(new RouteIssue { Message = "该条目不是 JSON 对象，正式解析器会跳过" });
            r.SkipReason = "不是 JSON 对象，正式解析器会跳过";
            return r;
        }
        r.IsObject = true;

        foreach (var prop in el.EnumerateObject())
        {
            switch (prop.Name)
            {
                case "map":
                    r.MapPresent = true;
                    if (prop.Value.ValueKind == JsonValueKind.String)
                    {
                        r.MapIsString = true;
                        r.Map = prop.Value.GetString() ?? "";
                        r.MapEmpty = r.Map.Length == 0;
                    }
                    else
                    {
                        r.MapIsString = false;
                        r.Map = "";
                        r.MapEmpty = true;
                    }
                    break;
                case "note":
                    r.NotePresent = true;
                    if (prop.Value.ValueKind == JsonValueKind.String)
                    {
                        r.NoteIsString = true;
                        r.Note = prop.Value.GetString() ?? "";
                    }
                    else
                    {
                        r.NoteIsString = false;
                        r.Note = "";
                    }
                    break;
                case "oneway":
                    r.OneWayPresent = true;
                    if (prop.Value.ValueKind == JsonValueKind.True || prop.Value.ValueKind == JsonValueKind.False)
                    {
                        r.OneWayIsBool = true;
                        r.OneWay = prop.Value.GetBoolean();
                    }
                    else
                    {
                        r.OneWayIsBool = false;
                        r.OneWay = false;   // 正式解析器：只有真正的 bool true 才当作单向
                    }
                    break;
                case "from":
                    r.FromPresent = true;
                    if (prop.Value.ValueKind == JsonValueKind.Object)
                    {
                        r.FromIsObject = true;
                        ParsePoint(prop.Value, r.From);
                    }
                    else r.FromIsObject = false;
                    break;
                case "to":
                    r.ToPresent = true;
                    if (prop.Value.ValueKind == JsonValueKind.Object)
                    {
                        r.ToIsObject = true;
                        ParsePoint(prop.Value, r.To);
                    }
                    else r.ToIsObject = false;
                    break;
                case "points":
                    r.PointsPresent = true;
                    if (prop.Value.ValueKind == JsonValueKind.Array)
                    {
                        r.PointsIsArray = true;
                        r.Points = new List<RawPoint>();
                        int pIndex = 0;
                        foreach (var pe in prop.Value.EnumerateArray())
                        {
                            pIndex++;
                            if (pe.ValueKind != JsonValueKind.Object)
                            {
                                r.HardIssues.Add(new RouteIssue { Message = $"第 {pIndex} 个路径点不是 JSON 对象" });
                                continue;   // 正式解析器会跳过非对象元素
                            }
                            var p = new RawPoint();
                            ParsePoint(pe, p);
                            r.Points.Add(p);
                        }
                    }
                    else r.PointsIsArray = false;
                    break;
                case "relays":
                    r.RelaysPresent = true;
                    if (prop.Value.ValueKind == JsonValueKind.Array)
                    {
                        r.RelaysIsArray = true;
                        r.Relays = new List<RawPoint>();
                        int pIndex = 0;
                        foreach (var pe in prop.Value.EnumerateArray())
                        {
                            pIndex++;
                            if (pe.ValueKind != JsonValueKind.Object)
                            {
                                r.HardIssues.Add(new RouteIssue { Message = $"第 {pIndex} 个接力点不是 JSON 对象" });
                                continue;
                            }
                            var p = new RawPoint();
                            ParsePoint(pe, p);
                            r.Relays.Add(p);
                        }
                    }
                    else r.RelaysIsArray = false;
                    break;
            }
        }

        // 字段级问题
        if (!r.MapPresent) r.HardIssues.Add(new RouteIssue { Message = "缺少地图名称（map 字段不存在）" });
        else if (!r.MapIsString) r.HardIssues.Add(new RouteIssue { Message = "地图名称 map 不是字符串" });
        else if (r.MapEmpty) r.HardIssues.Add(new RouteIssue { Message = "缺少地图名称（map 为空）" });

        if (!r.FromPresent) r.HardIssues.Add(new RouteIssue { Message = "缺少起点 from" });
        else if (!r.FromIsObject) r.HardIssues.Add(new RouteIssue { Message = "起点 from 不是 JSON 对象" });
        else AddCoordinateIssues(r.From, "起点 from", r.HardIssues);

        if (!r.ToPresent) r.HardIssues.Add(new RouteIssue { Message = "缺少终点 to" });
        else if (!r.ToIsObject) r.HardIssues.Add(new RouteIssue { Message = "终点 to 不是 JSON 对象" });
        else AddCoordinateIssues(r.To, "终点 to", r.HardIssues);

        if (r.PointsPresent && !r.PointsIsArray)
            r.HardIssues.Add(new RouteIssue { Message = "points 字段不是数组" });
        if (r.Points != null)
        {
            for (int i = 0; i < r.Points.Count; i++)
                AddCoordinateIssues(r.Points[i], $"第 {i + 1} 个路径点", r.HardIssues);
        }

        if (r.RelaysPresent && !r.RelaysIsArray)
            r.HardIssues.Add(new RouteIssue { Message = "relays 字段不是数组" });
        if (r.Relays != null)
        {
            for (int i = 0; i < r.Relays.Count; i++)
                AddCoordinateIssues(r.Relays[i], $"第 {i + 1} 个接力点", r.HardIssues);
        }

        if (r.OneWayPresent && !r.OneWayIsBool)
            r.HardIssues.Add(new RouteIssue { Message = "oneway 字段不是布尔值（正式解析器会把它当作双向路线）" });

        if (r.NotePresent && !r.NoteIsString)
            r.Warnings.Add("note 字段不是字符串，路线名称只能显示为空");

        int pointCount = r.Points?.Count ?? 0;
        int relayCount = r.Relays?.Count ?? 0;
        if (pointCount == 0 && relayCount == 0)
            r.HardIssues.Add(new RouteIssue { Message = "空路线：points 与 relays 都没有可解析的坐标点" });

        // 与正式 RouteFollower.ParsePathFile 保持一致。两点折线可以是有效的首尾路线，
        // 起终点完整且完全相同的记录则专门跳过，避免同坐标剧情站产生原地绕行。
        bool sameEndpoint = r.From.AllValid && r.To.AllValid
            && r.From.ParserX == r.To.ParserX
            && r.From.ParserY == r.To.ParserY
            && r.From.ParserZ == r.To.ParserZ;
        bool hasPoints = pointCount >= 2 && !sameEndpoint;
        bool hasRelays = relayCount >= 2;
        r.LoadableByRule = r.Map.Length > 0 && (hasPoints || hasRelays);
        if (!r.LoadableByRule)
        {
            r.SkipReason = BuildSkipReason(r, pointCount, relayCount);
            r.HardIssues.Add(new RouteIssue { Message = r.SkipReason });
        }

        r.DisplayName = ExtractDisplayName(r.Note, r.Index);
        return r;
    }

    static string BuildSkipReason(RawRoute r, int pointCount, int relayCount)
    {
        if (r.Map.Length == 0) return "缺少地图名称（解析器要求 map 非空）";
        bool sameEndpoint = r.From.AllValid && r.To.AllValid
            && r.From.ParserX == r.To.ParserX
            && r.From.ParserY == r.To.ParserY
            && r.From.ParserZ == r.To.ParserZ;
        if (sameEndpoint && pointCount >= 2)
            return "起点和终点坐标完全相同，跳过内置折线，避免同坐标站点原地绕行";
        if (pointCount >= 2 || relayCount >= 2) return "";
        if (pointCount == 0 && relayCount == 0)
            return "空路线：折线 0 个路径点、接力点 0 个；当前规则要求折线至少 2 个路径点或接力点至少 2 个";
        if (relayCount == 1 && pointCount == 0)
            return "接力点数量为 1，当前解析规则要求至少 2 个接力点（折线路径点为 0 个，要求至少 2 个）";
        return $"折线路径点数量为 {pointCount}，当前解析规则要求至少 2 个路径点（relays 为 {relayCount} 个，要求至少 2 个）";
    }

    static void AddCoordinateIssues(RawPoint p, string label, List<RouteIssue> issues)
    {
        if (!p.HasX) issues.Add(new RouteIssue { Message = $"{label} 缺少 x 坐标" });
        else if (!p.XNumber) issues.Add(new RouteIssue { Message = $"{label} 的 x 坐标不是有效数字" });
        if (!p.HasY) issues.Add(new RouteIssue { Message = $"{label} 缺少 y 坐标" });
        else if (!p.YNumber) issues.Add(new RouteIssue { Message = $"{label} 的 y 坐标不是有效数字" });
        if (!p.HasZ) issues.Add(new RouteIssue { Message = $"{label} 缺少 z 坐标" });
        else if (!p.ZNumber) issues.Add(new RouteIssue { Message = $"{label} 的 z 坐标不是有效数字" });
    }

    static void ParsePoint(JsonElement obj, RawPoint p)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            switch (prop.Name)
            {
                case "x":
                    p.HasX = true;
                    if (TryReadNumber(prop.Value, out var x)) { p.XNumber = true; p.X = x; p.ParserX = ParserFloat(x); }
                    else { p.XNumber = false; p.X = 0; p.ParserX = 0f; }
                    break;
                case "y":
                    p.HasY = true;
                    if (TryReadNumber(prop.Value, out var y)) { p.YNumber = true; p.Y = y; p.ParserY = ParserFloat(y); }
                    else { p.YNumber = false; p.Y = 0; p.ParserY = 0f; }
                    break;
                case "z":
                    p.HasZ = true;
                    if (TryReadNumber(prop.Value, out var z)) { p.ZNumber = true; p.Z = z; p.ParserZ = ParserFloat(z); }
                    else { p.ZNumber = false; p.Z = 0; p.ParserZ = 0f; }
                    break;
            }
        }
    }

    static bool TryReadNumber(JsonElement e, out double value)
    {
        value = 0;
        if (e.ValueKind != JsonValueKind.Number) return false;
        try
        {
            value = e.GetDouble();
        }
        catch
        {
            return false;
        }
        return double.IsFinite(value) && float.IsFinite((float)value);
    }

    // 正式源码 RouteFollower.Num(): 数字经 long/double 分支后都变成 long，再在 ParsePathFile 里转成 float。
    static float ParserFloat(double value) => (float)(long)value;

    static string ExtractDisplayName(string note, int index)
    {
        var n = (note ?? "").Trim();
        int line = n.IndexOfAny(new[] { '\r', '\n' });
        if (line >= 0) n = n.Substring(0, line).Trim();
        if (n.StartsWith("【", StringComparison.Ordinal))
        {
            int close = n.IndexOf('】');
            if (close >= 0) n = n.Substring(close + 1).Trim();
        }
        int colon = n.IndexOf('：');
        if (colon >= 0) n = n.Substring(0, colon).Trim();
        if (n.Length == 0) return $"（第 {index} 条，无 note）";
        if (n.Length > 100) n = n.Substring(0, 100) + "…";
        return n;
    }

    static void MatchRawToLoaded(Analysis a)
    {
        var queues = new Dictionary<string, Queue<int>>(StringComparer.Ordinal);
        for (int i = 0; i < a.RawRoutes.Count; i++)
        {
            var r = a.RawRoutes[i];
            if (!r.IsObject) continue;
            string fp = RawFingerprint(r);
            if (!queues.TryGetValue(fp, out var q))
            {
                q = new Queue<int>();
                queues[fp] = q;
            }
            q.Enqueue(i);
        }

        foreach (var cp in a.Loaded)
        {
            string fp = LoadedFingerprint(cp);
            if (!queues.TryGetValue(fp, out var q) || q.Count == 0)
            {
                throw new ToolException(
                    "模组实际解析出的路线无法在原始条目中定位到对应项（按地图、备注、起终点、路径点/接力点、单向标记核对）。" +
                    "可能是正式解析器的数值/字符串处理语义与提取器预期不一致；工具停止运行。");
            }
            int idx = q.Dequeue();
            var raw = a.RawRoutes[idx];
            if (!raw.LoadableByRule)
            {
                throw new ToolException($"第 {raw.Index} 条按规则不可加载，却被 ParsePathFile 加载，工具语义核对失败。");
            }
            raw.Loaded = true;
            raw.LoadedPath = cp;
            raw.KnownSkip = false;
            a.LoadedRawIndex[cp] = idx;
        }
    }

    static void AppendString(StringBuilder sb, string s)
    {
        sb.Append(s.Length).Append(':').Append(s).Append('|');
    }

    static void AppendFloat(StringBuilder sb, float f)
    {
        sb.Append(BitConverter.SingleToInt32Bits(f)).Append(',');
    }

    static void AppendVector(StringBuilder sb, WkAccess.BM.Navigation.FVector v)
    {
        AppendFloat(sb, v.X);
        AppendFloat(sb, v.Y);
        AppendFloat(sb, v.Z);
        sb.Append(';');
    }

    static string RawFingerprint(RawRoute r)
    {
        var sb = new StringBuilder();
        AppendString(sb, r.Map);
        AppendString(sb, r.Note);
        sb.Append(r.OneWay ? '1' : '0').Append('|');
        AppendVector(sb, r.From.ParserVector);
        AppendVector(sb, r.To.ParserVector);
        AppendRawPoints(sb, r.Points);
        AppendRawPoints(sb, r.Relays);
        return sb.ToString();
    }

    /// <summary>用于“完全重复路线”检查：不含 note，其余（地图、单向标记、起终点、路径点/接力点）都要一致。</summary>
    public static string DuplicateKey(RawRoute r)
    {
        var sb = new StringBuilder();
        AppendString(sb, r.Map);
        sb.Append(r.OneWay ? '1' : '0').Append('|');
        AppendVector(sb, r.From.ParserVector);
        AppendVector(sb, r.To.ParserVector);
        AppendRawPoints(sb, r.Points);
        AppendRawPoints(sb, r.Relays);
        return sb.ToString();
    }

    static void AppendRawPoints(StringBuilder sb, List<RawPoint>? points)
    {
        // 正式解析器把缺失/非数组的 points、relays 存成空列表，指纹必须按空列表对齐。
        if (points == null) { sb.Append("0|"); return; }
        sb.Append(points.Count).Append('|');
        foreach (var p in points)
        {
            AppendFloat(sb, p.ParserX);
            AppendFloat(sb, p.ParserY);
            AppendFloat(sb, p.ParserZ);
            sb.Append(';');
        }
    }

    static string LoadedFingerprint(RouteFollower.CachedPath cp)
    {
        var sb = new StringBuilder();
        AppendString(sb, cp.Map);
        AppendString(sb, cp.Note);
        sb.Append(cp.OneWay ? '1' : '0').Append('|');
        AppendVector(sb, cp.From);
        AppendVector(sb, cp.To);
        AppendLoadedPoints(sb, cp.Points);
        AppendLoadedPoints(sb, cp.Relays);
        return sb.ToString();
    }

    static void AppendLoadedPoints(StringBuilder sb, List<WkAccess.BM.Navigation.FVector> points)
    {
        sb.Append(points.Count).Append('|');
        foreach (var p in points)
        {
            AppendFloat(sb, p.X);
            AppendFloat(sb, p.Y);
            AppendFloat(sb, p.Z);
            sb.Append(';');
        }
    }

    static void LoadKnownIssues(Analysis a, string knownIssuesPath)
    {
        if (string.IsNullOrWhiteSpace(knownIssuesPath))
            return;
        string path = Path.GetFullPath(knownIssuesPath);
        if (!File.Exists(path))
            throw new ToolException($"已知问题清单不存在：{path}。可用 --known 指定清单文件。");
        string text;
        try
        {
            text = File.ReadAllText(path, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            throw new ToolException($"读取已知问题清单失败：{path}：{ex.Message}", ex);
        }
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(text);
        }
        catch (JsonException ex)
        {
            throw new ToolException($"已知问题清单不是合法的 JSON：{path}。{ex.Message}", ex);
        }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("issues", out var issues)
                || issues.ValueKind != JsonValueKind.Array)
            {
                throw new ToolException($"已知问题清单格式错误（需要顶层对象与 issues 数组）：{path}");
            }
            foreach (var el in issues.EnumerateArray())
            {
                if (el.ValueKind != JsonValueKind.Object) continue;
                var k = new KnownIssue();
                if (el.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String) k.Id = id.GetString() ?? "";
                if (el.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String) k.Type = type.GetString() ?? "";
                if (el.TryGetProperty("map", out var map) && map.ValueKind == JsonValueKind.String) k.Map = map.GetString() ?? "";
                if (el.TryGetProperty("from", out var from) && from.ValueKind == JsonValueKind.Object)
                {
                    k.FromX = ReadDouble(from, "x");
                    k.FromY = ReadDouble(from, "y");
                    k.FromZ = ReadDouble(from, "z");
                }
                if (el.TryGetProperty("to", out var to) && to.ValueKind == JsonValueKind.Object)
                {
                    k.ToX = ReadDouble(to, "x");
                    k.ToY = ReadDouble(to, "y");
                    k.ToZ = ReadDouble(to, "z");
                }
                if (el.TryGetProperty("pointCount", out var pc) && pc.ValueKind == JsonValueKind.Number)
                    k.PointCount = pc.GetInt32();
                if (el.TryGetProperty("noteContains", out var nc) && nc.ValueKind == JsonValueKind.Array)
                {
                    foreach (var s in nc.EnumerateArray())
                        if (s.ValueKind == JsonValueKind.String) k.NoteContains.Add(s.GetString() ?? "");
                }
                if (k.Id.Length > 0 && k.Type.Length > 0) a.KnownIssues.Add(k);
            }
        }
    }

    static double ReadDouble(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var el) || el.ValueKind != JsonValueKind.Number) return double.NaN;
        try { return el.GetDouble(); } catch { return double.NaN; }
    }
}
