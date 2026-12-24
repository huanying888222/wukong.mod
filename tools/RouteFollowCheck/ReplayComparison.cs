using System.Text.Json.Nodes;

namespace WkAccess.RouteFollowCheck;

// 只读对照。保留输入、断言和逐拍结果，只忽略源码本身的指纹。
internal static class ReplayComparison
{
    static JsonArray Load(string directory)
    {
        JsonNode Read(string file) => JsonNode.Parse(File.ReadAllText(Path.Combine(directory, file)))
            ?? throw new InvalidDataException(file);
        var summary = Read("summary.json");
        var cases = Read("behaviors.json").AsArray();
        if (summary["ExitCode"]?.GetValue<int>() is not (0 or 3)
            || cases.Count == 0 || cases.Count != summary["Total"]?.GetValue<int>()
            || cases.Count != summary["Cases"]?.AsArray().Count)
            throw new InvalidDataException($"回放不完整或有工具错误 {directory}");
        var seen = new HashSet<string>();
        for (int i = 0; i < cases.Count; i++)
        {
            var c = cases[i]!.AsObject();
            if (c["Id"]?.GetValue<string>() is not string id || !seen.Add(id)
                || id != summary["Cases"]![i]?.GetValue<string>()
                || c["Timeline"]?.AsArray().Count is not > 0 || c["Checks"]?.AsArray().Count is not > 0
                || c["ExitCode"]?.GetValue<int>() is not (0 or 3)
                || string.IsNullOrEmpty(c["DataFingerprint"]?.GetValue<string>()))
                throw new InvalidDataException($"子例证据不全 {directory} [{i}]");
            c.Remove("SourceFingerprint");
        }
        return cases;
    }

    static string? First(JsonNode? a, JsonNode? b, string path)
    {
        if (JsonNode.DeepEquals(a, b)) return null;
        if (a is JsonArray x && b is JsonArray y)
        {
            for (int i = 0; i < Math.Min(x.Count, y.Count); i++)
            {
                var where = x[i] is JsonObject item && item["AtMs"] != null
                    ? $"[{i}]({item["Id"]}@{item["AtMs"]}ms)" : $"[{i}]";
                if (First(x[i], y[i], path + where) is string diff) return diff;
            }
            return $"{path}.Count 期望 {x.Count} 实测 {y.Count}";
        }
        if (a is JsonObject left && b is JsonObject right)
        {
            foreach (var key in left.Select(k => k.Key).Union(right.Select(k => k.Key)))
            {
                if (!left.ContainsKey(key) || !right.ContainsKey(key))
                    return $"{path}.{key} {(left.ContainsKey(key) ? "实测缺失" : "实测新增")}";
                if (First(left[key], right[key], path + "." + key) is string diff) return diff;
            }
        }
        return $"{path} 期望 {a ?? (JsonNode)"null"} 实测 {b ?? (JsonNode)"null"}";
    }

    internal static int Compare(string before, string after)
    {
        var a = Load(before);
        var b = Load(after);
        if (a.Count != b.Count) throw new InvalidDataException("两轮子例数量不同");
        int changed = 0;
        for (int i = 0; i < a.Count; i++)
        {
            string id = a[i]!["Id"]!.GetValue<string>();
            if (id != b[i]!["Id"]!.GetValue<string>())
                throw new InvalidDataException($"两轮场景清单不同 [{i}]");
            string? diff = First(a[i]!["Timeline"], b[i]!["Timeline"], id + ".Timeline")
                ?? First(a[i], b[i], id);
            if (diff == null) continue;
            Console.WriteLine(diff);
            changed++;
        }
        Console.WriteLine($"逐例对照 {a.Count} 例，变化 {changed} 例。原始回放结论另见各自报告。");
        return changed == 0 ? 0 : 3;
    }
}
