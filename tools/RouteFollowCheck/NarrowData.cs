using System.Text.Json;

namespace WkAccess.RouteFollowCheck
{
    public sealed class NarrowLineInfo
    {
        public string Map { get; set; } = "";
        public string Label { get; set; } = "";
        public bool Silent { get; set; }
        public float? GoalAboveZ { get; set; }
        public List<Vec3> Points { get; set; } = new();
    }

    public static class NarrowData
    {
        public static List<NarrowLineInfo> Load(string dataRoot)
        {
            string path = Path.Combine(dataRoot, "WkAccess", "bundled-narrow.json");
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            var result = new List<NarrowLineInfo>();
            foreach (var element in doc.RootElement.EnumerateArray())
            {
                var line = new NarrowLineInfo
                {
                    Map = element.TryGetProperty("map", out var m) ? m.GetString() ?? "" : "",
                    Label = element.TryGetProperty("label", out var l) ? l.GetString() ?? "" : "",
                    Silent = element.TryGetProperty("silent", out var s) && s.GetBoolean(),
                };
                if (element.TryGetProperty("activeGoalAboveZ", out var g) && g.ValueKind == JsonValueKind.Number)
                    line.GoalAboveZ = g.GetSingle();
                if (element.TryGetProperty("line", out var lineEl))
                {
                    foreach (var p in lineEl.EnumerateArray())
                    {
                        line.Points.Add(new Vec3(
                            p.TryGetProperty("x", out var x) ? x.GetSingle() : 0f,
                            p.TryGetProperty("y", out var y) ? y.GetSingle() : 0f,
                            p.TryGetProperty("z", out var z) ? z.GetSingle() : 0f));
                    }
                }
                result.Add(line);
            }
            return result;
        }
    }
}
