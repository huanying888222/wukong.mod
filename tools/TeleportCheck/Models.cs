using System.Text;
using System.Text.Json;

namespace WkAccess.TeleportCheck;

public static class ExitCodes
{
    public const int AllHealthy = 0;
    public const int NewIssues = 3;
    public const int ToolFailure = 4;

    public static string Meaning(int code) => code switch
    {
        AllHealthy => "全部场景通过，阈值样本核对通过",
        NewIssues => "出现场景失败或阈值样本核对失败",
        ToolFailure => "工具无法完成可信检查",
        _ => "未知",
    };
}

public sealed class TeleportSample
{
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public double HorizontalM { get; set; }
    public double? VerticalM { get; set; }
    public string Source { get; set; } = "";
}

public sealed class SampleFile
{
    public List<TeleportSample> NormalSamples { get; set; } = new();
    public List<TeleportSample> FailureSamples { get; set; } = new();
    public List<string> Notes { get; set; } = new();
}

public sealed class ThresholdFacts
{
    public string HorizontalField { get; set; } = "";
    public double HorizontalLimitM { get; set; }
    public bool HasVerticalLimit { get; set; }
    public string VerticalField { get; set; } = "";
    public double VerticalLimitM { get; set; }
    public string FallField { get; set; } = "";
    public bool HasFallLimit { get; set; }
    public double FallLimitM { get; set; }
    public bool UsesCurrentFields { get; set; }
}

public sealed class ThresholdValidation
{
    public bool Ok { get; set; }
    public List<string> Lines { get; set; } = new();
    public List<string> Problems { get; set; } = new();
    public double MaxNormalHorizontalM { get; set; }
    public double? MaxNormalVerticalM { get; set; }
}

public sealed class ThresholdMeasurement
{
    public ThresholdFacts Facts { get; set; } = new();
    public ThresholdValidation Validation { get; set; } = new();
    public SampleFile Samples { get; set; } = new();
}

public sealed class ScenarioObservation
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string ExpectedOutcome { get; set; } = "";
    public string ExpectedSpeech { get; set; } = "";
    public string RawTargetText { get; set; } = "";
    public string ActualLandingText { get; set; } = "";
    public string FinalPositionText { get; set; } = "";
    public string InitialPositionText { get; set; } = "";
    public string SpeechText { get; set; } = "";
    public string ResultText { get; set; } = "";
    public string OperationText { get; set; } = "";
    public double? HorizontalToLandingM { get; set; }
    public double? VerticalToLandingM { get; set; }
    public double DurationMs { get; set; }
    public int SpeechCount { get; set; }
    public int SuccessSpeechCount { get; set; }
    public int FailureSpeechCount { get; set; }
    public int PreloadArmCalls { get; set; }
    public int PreloadReleaseCalls { get; set; }
    public int ArrivalCleanupCalls { get; set; }
    public int ForceReannounceCalls { get; set; }
    public int FacingCalls { get; set; }
    public int BeepCalls { get; set; }
    public int MoveCount { get; set; }
    public int DiscardedCount { get; set; }
    public bool NavigationRetained { get; set; }
    public List<long> OperationIds { get; set; } = new();
    public List<(long Operation, string Outcome)> Results { get; set; } = new();
    public List<MoveRequest> Moves { get; set; } = new();
    public List<SpeechRecord> Speeches { get; set; } = new();
    public List<LogRecord> Logs { get; set; } = new();
    public List<string> Problems { get; set; } = new();
    public bool Completed { get; set; }
    public string CompletionError { get; set; } = "";
    public string Status => !Completed ? "未完成" : Problems.Count == 0 ? "通过" : "失败";
}

public sealed class ReportModel
{
    public string CheckTime { get; set; } = "";
    public string RepoRoot { get; set; } = "";
    public string ToolDir { get; set; } = "";
    public string Runtime { get; set; } = "";
    public string ProcessArchitecture { get; set; } = "";
    public string SourcePath { get; set; } = "";
    public string SourceSha256 { get; set; } = "";
    public ThresholdMeasurement Thresholds { get; set; } = new();
    public List<ScenarioObservation> Scenarios { get; set; } = new();
    public int ExitCode { get; set; }
    public string ToolState { get; set; } = "";
}

public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}

public static class TextFormat
{
    public static string Vector(FVector? v)
        => v.HasValue ? $"({v.Value.X:F0},{v.Value.Y:F0},{v.Value.Z:F0})" : "无";

    public static string Number(double? value, string suffix)
        => value.HasValue ? value.Value.ToString("F2") + suffix : "未知";

    public static string JoinSpeech(IEnumerable<SpeechRecord> speeches)
    {
        var list = speeches.Select(s => s.Text).ToList();
        return list.Count == 0 ? "无" : string.Join(" | ", list);
    }

    public static string JoinProblems(IEnumerable<string> problems)
        => string.Join("；", problems);

    public static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha = System.Security.Cryptography.SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream));
    }
}
