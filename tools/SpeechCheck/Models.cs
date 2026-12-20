using System.Text.Encodings.Web;
using System.Text.Json;

namespace WkAccess.A11y;

public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
    };
}

public sealed class MessageSpec
{
    public int Index { get; set; }
    public string Text { get; set; } = "";
    public string Role { get; set; } = "";
    public int ExpectedCount { get; set; } = 1;
    public string ExpectedChannel { get; set; } = "Any";
}

public sealed class ScenarioSpec
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public List<MessageSpec> Messages { get; set; } = new();
    public string ActiveQueryText { get; set; } = "";

    public MessageSpec? FindByRole(string role)
        => Messages.FirstOrDefault(m => string.Equals(m.Role, role, StringComparison.Ordinal));

    public MessageSpec? FindByIndex(int index)
        => Messages.FirstOrDefault(m => m.Index == index);

    public ScenarioSpec CloneWithTexts(string[] texts)
    {
        var clone = new ScenarioSpec
        {
            Id = Id,
            Title = Title + "（替换文本）",
            ActiveQueryText = ActiveQueryText,
        };
        for (int i = 0; i < Messages.Count; i++)
        {
            var m = Messages[i];
            clone.Messages.Add(new MessageSpec
            {
                Index = m.Index,
                Text = i < texts.Length ? texts[i] : m.Text,
                Role = m.Role,
                ExpectedCount = m.ExpectedCount,
                ExpectedChannel = m.ExpectedChannel,
            });
        }
        return clone;
    }
}

public sealed class ChildJob
{
    public string Key { get; set; } = "";
    public string Title { get; set; } = "";
    public List<string> Scenarios { get; set; } = new();
}

public sealed class EventRecord
{
    public int Seq { get; set; }
    public string Scenario { get; set; } = "";
    public string Kind { get; set; } = "";
    public int InputIndex { get; set; }
    public string Text { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Result { get; set; } = "";
    public int ErrorCode { get; set; }
    public int Attempts { get; set; }
    public bool Interrupt { get; set; }
    public bool Interrupted { get; set; }
    public string Role { get; set; } = "";
    public string Detail { get; set; } = "";
}

public sealed class KnownIssueDef
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Scenario { get; set; } = "";
    public string Problem { get; set; } = "";
    public string Role { get; set; } = "";
    public string Condition { get; set; } = "";
    public int ErrorCode { get; set; }
    public string Description { get; set; } = "";
}

public sealed class KnownIssuesFile
{
    public List<KnownIssueDef> Issues { get; set; } = new();
}

public sealed class Issue
{
    public string Scenario { get; set; } = "";
    public string Category { get; set; } = "";
    public int InputIndex { get; set; }
    public string Role { get; set; } = "";
    public string Message { get; set; } = "";
    public string Detail { get; set; } = "";
    public bool Known { get; set; }
    public string KnownId { get; set; } = "";
}

public sealed class ChildResultDto
{
    public string Child { get; set; } = "";
    public int EventCount { get; set; }
    public bool Completed { get; set; }
    public string Error { get; set; } = "";
    public List<string> Scenarios { get; set; } = new();
}

public static class ChildResultReader
{
    /// <summary>读取子进程结果文件；文件缺失或不是合法结果时返回 null（调用方按工具执行失败处理）。</summary>
    public static ChildResultDto? TryLoad(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            string text = File.ReadAllText(path);
            var dto = JsonSerializer.Deserialize<ChildResultDto>(text, JsonDefaults.Options);
            if (dto == null || string.IsNullOrEmpty(dto.Child)) return null;
            return dto;
        }
        catch
        {
            return null;
        }
    }
}

public sealed class DirectRequest
{
    public string Text { get; set; } = "";
    public int InputIndex { get; set; }
    public string Role { get; set; } = "";
}

public sealed class DirectReply
{
    public NvdaDirect.SpeakResult Result { get; set; } = NvdaDirect.SpeakResult.Marked;
    public int ErrorCode { get; set; }
    public int Attempts { get; set; } = 1;
}

public static class ExitCodes
{
    /// <summary>父进程汇总子项时按 4、3、2、0 的优先级取值。</summary>
    public static int Aggregate(IEnumerable<int> codes)
    {
        bool any = false, any3 = false, any2 = false;
        foreach (int code in codes)
        {
            any = true;
            if (code is not (0 or 2 or 3)) return 4;
            else if (code == 3) any3 = true;
            else if (code == 2) any2 = true;
        }
        return !any ? 4 : any3 ? 3 : any2 ? 2 : 0;
    }
}
