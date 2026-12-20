using System.Globalization;
using System.Text.Json;

namespace WkAccess.LifecycleCheck;

public sealed class EventRecord
{
    public int Seq { get; set; }
    public string Scenario { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public int Round { get; set; }
    public double Ms { get; set; }
    public int ThreadId { get; set; }
    public string ThreadName { get; set; } = "";
    public string Text { get; set; } = "";
    public Dictionary<string, string>? Data { get; set; }

    public string? Get(string key)
    {
        return Data != null && Data.TryGetValue(key, out string? value) ? value : null;
    }

    public string GetOrEmpty(string key) => Get(key) ?? "";

    public long GetLong(string key, long fallback = 0)
    {
        string? value = Get(key);
        return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)
            ? parsed
            : fallback;
    }

    public int GetInt(string key, int fallback = 0)
    {
        string? value = Get(key);
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
            ? parsed
            : fallback;
    }

    public bool GetBool(string key)
    {
        return string.Equals(Get(key), "true", StringComparison.OrdinalIgnoreCase);
    }

    public bool HasLong(string key)
    {
        return long.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
    }

    public double GetDouble(string key, double fallback = 0)
    {
        string? value = Get(key);
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
            ? parsed
            : fallback;
    }
}

public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}

public sealed class KnownIssueDef
{
    public string Id { get; set; } = "";
    public string Scenario { get; set; } = "";
    public string Title { get; set; } = "";
    public string Definition { get; set; } = "";
}

public sealed class ChildResult
{
    public string ChildKey { get; set; } = "";
    public string Scenario { get; set; } = "";
    public bool Completed { get; set; }
    public string Error { get; set; } = "";
    public int EventCount { get; set; }
}

public sealed class IssueFinding
{
    public string Code { get; set; } = "";
    public string Message { get; set; } = "";
    public List<string> Evidence { get; set; } = new();
}

public sealed class ScenarioResult
{
    public string Scenario { get; set; } = "";
    public string Title { get; set; } = "";
    public bool Executed { get; set; }
    public bool ToolFailure { get; set; }
    public string Error { get; set; } = "";
    public int ExitCode { get; set; } = 4;
    public string Status { get; set; } = "未执行";
    public List<IssueFinding> KnownIssues { get; set; } = new();
    public List<IssueFinding> NewIssues { get; set; } = new();
    public List<string> StableLines { get; set; } = new();
    public List<string> DynamicLines { get; set; } = new();
    public List<EventRecord> Events { get; set; } = new();
    public int EventCount { get; set; }
    public int ChildExitCode { get; set; }

    public static ScenarioResult ToolFailed(ScenarioSpec spec, string error)
    {
        return new ScenarioResult
        {
            Scenario = spec.Id,
            Title = spec.Title,
            Executed = false,
            ToolFailure = true,
            Error = error,
            ExitCode = 4,
            Status = "未完成",
        };
    }
}

public static class ExitCodes
{
    public static int Aggregate(IEnumerable<int> codes)
    {
        int result = 0;
        foreach (int code in codes)
        {
            if (code == 4) return 4;
            if (code == 3) result = 3;
            else if (code == 2 && result < 2) result = 2;
        }
        return result;
    }

    public static string Meaning(int code)
    {
        return code switch
        {
            0 => "全部健康",
            2 => "只有已登记异常（已知问题）",
            3 => "出现任何新增行为异常",
            _ => "无法完成可信验证",
        };
    }
}

public sealed class ScenarioSpec
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string JobKey { get; set; } = "";
}

public sealed class ChildJob
{
    public string Key { get; set; } = "";
    public List<string> Scenarios { get; set; } = new();
}

public sealed class ChildJobReport
{
    public ChildJob Job { get; set; } = new();
    public bool ToolFailure { get; set; }
    public string Error { get; set; } = "";
    public int ChildExitCode { get; set; }
    public List<EventRecord> Events { get; set; } = new();
    public string ConsoleText { get; set; } = "";
}

public sealed class RuntimeFacts
{
    public string HarmonyVersion { get; set; } = "";
    public string HarmonyLocation { get; set; } = "";
    public string Runtime { get; set; } = "";
    public string ProcessArchitecture { get; set; } = "";
    public int SilentThresholdMs { get; set; }
    public int FallbackPumpMs { get; set; }
    public string WkAccessHarmonyId { get; set; } = "";
    public string LegacyHarmonyIds { get; set; } = "";
}
