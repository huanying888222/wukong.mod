using System.Text;

internal sealed class CheckFailed : Exception
{
    internal CheckFailed(string message) : base(message) { }
}

internal static class Check
{
    internal sealed record Result(string Id, string Name, bool Ok, string Detail);
    internal static readonly List<Result> Results = new();

    internal static void True(bool condition, string what)
    {
        if (!condition) throw new CheckFailed(what);
    }

    internal static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new CheckFailed($"{what}: expected={expected} actual={actual}");
    }

    internal static void Sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual, string what)
    {
        var a = expected.ToList();
        var b = actual.ToList();
        if (!a.SequenceEqual(b))
            throw new CheckFailed($"{what}: expected=[{string.Join(",", a)}] actual=[{string.Join(",", b)}]");
    }

    internal static void Run(string id, string name, Action body)
    {
        try
        {
            body();
            Results.Add(new Result(id, name, true, ""));
            Console.WriteLine($"PASS {id} {name}");
        }
        catch (Exception ex)
        {
            string detail = ex is CheckFailed ? ex.Message : ex.GetType().Name + ": " + ex.Message;
            Results.Add(new Result(id, name, false, detail));
            Console.WriteLine($"FAIL {id} {name} :: {detail}");
        }
    }

    internal static void WriteReport(string? report, string? json, int selected, int passed, int failed)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"selected={selected} passed={passed} failed={failed} exit={(failed == 0 ? 0 : 3)}");
        foreach (var r in Results) sb.AppendLine($"{(r.Ok ? "PASS" : "FAIL")} {r.Id} {r.Name}{(r.Ok ? "" : " :: " + r.Detail)}");
        if (!string.IsNullOrEmpty(report))
        {
            string? dir = Path.GetDirectoryName(Path.GetFullPath(report));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(report, sb.ToString(), new UTF8Encoding(false));
        }
        if (!string.IsNullOrEmpty(json))
        {
            string? dir = Path.GetDirectoryName(Path.GetFullPath(json));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var outJson = new StringBuilder();
            outJson.Append('{');
            outJson.Append($"\"selected\":{selected},\"passed\":{passed},\"failed\":{failed},\"exit\":{(failed == 0 ? 0 : 3)},\"results\":[");
            for (int i = 0; i < Results.Count; i++)
            {
                if (i > 0) outJson.Append(',');
                var r = Results[i];
                outJson.Append("{\"id\":").Append(Json(r.Id)).Append(",\"name\":").Append(Json(r.Name))
                    .Append(",\"ok\":").Append(r.Ok ? "true" : "false").Append(",\"detail\":").Append(Json(r.Detail)).Append('}');
            }
            outJson.Append("]}");
            File.WriteAllText(json, outJson.ToString(), new UTF8Encoding(false));
        }
    }

    private static string Json(string s) =>
        "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n") + "\"";
}
