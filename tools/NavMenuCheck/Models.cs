using System.Text.Json;

namespace WkAccess.NavMenuCheck;

public sealed class LogEntry
{
    public string Level { get; set; } = "";
    public string Text { get; set; } = "";
}

public sealed class SpeechEntry
{
    public string Text { get; set; } = "";
    public bool Interrupt { get; set; }
    public bool BypassSuppress { get; set; }
    public bool BypassBannerHold { get; set; }
}

public sealed class RouteCall
{
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public object? Owner { get; set; }
    public FVector? Backup { get; set; }
    public float ArriveRadius { get; set; }
    public bool? WasFollowing { get; set; }
    public bool? Matched { get; set; }
    public bool? Result { get; set; }
    public string Detail { get; set; } = "";
}

public sealed class RouteCallDto
{
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public string Owner { get; set; } = "null";
    public string Backup { get; set; } = "null";
    public float ArriveRadius { get; set; }
    public bool? WasFollowing { get; set; }
    public bool? Matched { get; set; }
    public bool? Result { get; set; }
    public string Detail { get; set; } = "";
}

public sealed class TeleportBoundaryCall
{
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public string Actor { get; set; } = "null";
    public float? X { get; set; }
    public float? Y { get; set; }
    public float? Z { get; set; }
    public bool? Success { get; set; }
    public bool? LiveEnemy { get; set; }
    public string Detail { get; set; } = "";
}

public sealed class GenericCall
{
    public string Kind { get; set; } = "";
    public List<KeyValue> Args { get; set; } = new();
    public string Result { get; set; } = "";
}

public sealed class KeyValue
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

public sealed class GenericCallDto
{
    public string Kind { get; set; } = "";
    public List<KeyValue> Args { get; set; } = new();
    public string Result { get; set; } = "";
}

public sealed class StateSnapshot
{
    public string Mode { get; set; } = "";
    public int? MenuCount { get; set; }
    public int? Sel { get; set; }
    public int? LineSel { get; set; }
    public bool? InStations { get; set; }
    public List<LineMemoryEntry> LineMemory { get; set; } = new();
    public List<StationMemoryEntry> StationMemory { get; set; } = new();
    public int? LineCount { get; set; }
    public int? ChapterId { get; set; }
    public int? LastBackAt { get; set; }
    public bool? TeleportChoice { get; set; }
    public bool? TeleportPendingFar { get; set; }
    public string TeleportPending { get; set; } = "null";
    public string LandmarkLock { get; set; } = "null";
    public string EnemyLock { get; set; } = "null";
    public string InteractLock { get; set; } = "null";
    public string StoryLock { get; set; } = "null";
    public string LastLock { get; set; } = "null";
}

public sealed class LineMemoryEntry
{
    public int Chapter { get; set; }
    public int Line { get; set; }
}

public sealed class StationMemoryEntry
{
    public int Chapter { get; set; }
    public int Line { get; set; }
    public int Station { get; set; }
}

public sealed class StepRecord
{
    public int Index { get; set; }
    public string Name { get; set; } = "";
    public string Operation { get; set; } = "";
    public string Status { get; set; } = "通过";
    public string? ReturnValue { get; set; }
    public string ModeBefore { get; set; } = "";
    public string ModeAfter { get; set; } = "";
    public StateSnapshot StateBefore { get; set; } = new();
    public StateSnapshot StateAfter { get; set; } = new();
    public List<string> NewSpeeches { get; set; } = new();
    public List<RouteCallDto> NewRouteCalls { get; set; } = new();
    public List<TeleportBoundaryCall> NewTeleportCalls { get; set; } = new();
    public List<GenericCallDto> NewGenericCalls { get; set; } = new();
    public List<LogEntry> NewLogs { get; set; } = new();
    public string? Failure { get; set; }
}

public sealed class SourceFingerprint
{
    public string Label { get; set; } = "";
    public string Path { get; set; } = "";
    public string BuildSha256 { get; set; } = "";
    public string RunSha256 { get; set; } = "";
    public bool Exists { get; set; }
    public bool MatchesBuild { get; set; }
}

public sealed class CaseBusiness
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public List<string> ExpectedSteps { get; set; } = new();
    public List<StepRecord> Steps { get; set; } = new();
    public StateSnapshot FinalState { get; set; } = new();
    public List<SpeechEntry> Speeches { get; set; } = new();
    public List<LogEntry> Logs { get; set; } = new();
    public List<RouteCallDto> RouteCalls { get; set; } = new();
    public List<TeleportBoundaryCall> TeleportCalls { get; set; } = new();
    public List<GenericCallDto> GenericCalls { get; set; } = new();
}

public sealed class CaseReport
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Status { get; set; } = "失败";
    public string? Failure { get; set; }
    public string StartedAt { get; set; } = "";
    public string FinishedAt { get; set; } = "";
    public long DurationMs { get; set; }
    public int ProcessId { get; set; }
    public List<SourceFingerprint> Sources { get; set; } = new();
    public CaseBusiness Business { get; set; } = new();
    public string BusinessFingerprint { get; set; } = "";
}

public sealed class CaseSummary
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Status { get; set; } = "";
    public string? Failure { get; set; }
    public string BusinessFingerprint { get; set; } = "";
}

public sealed class AllRunReport
{
    public string StartedAt { get; set; } = "";
    public string FinishedAt { get; set; } = "";
    public long DurationMs { get; set; }
    public int ProcessId { get; set; }
    public string AggregateBusinessFingerprint { get; set; } = "";
    public string Status { get; set; } = "";
    public string? Failure { get; set; }
    public List<SourceFingerprint> Sources { get; set; } = new();
    public List<CaseSummary> Cases { get; set; } = new();
}

public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
    };

    public static readonly JsonSerializerOptions Compact = new()
    {
        WriteIndented = false,
    };

    public static string SerializeBusiness(CaseBusiness business)
        => JsonSerializer.Serialize(business, Compact);

    public static string Fingerprint(CaseBusiness business)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(SerializeBusiness(business));
        var hash = System.Security.Cryptography.SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
