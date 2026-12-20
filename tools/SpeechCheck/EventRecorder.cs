using System.Text;
using System.Text.Json;

namespace WkAccess.A11y;

/// <summary>
/// 线程安全的事件记录器：事件序号在同一把锁内递增；投递、出队、结果、日志都写进同一份顺序记录。
/// 事件同时逐行写入 JSONL，便于父进程在子进程超时后保留最后发生的事件。
/// </summary>
public sealed class Recorder
{
    readonly object _lock = new();
    readonly List<EventRecord> _events = new();
    readonly AutoResetEvent _changed = new(false);
    StreamWriter? _writer;
    int _seq;

    public string CurrentScenario { get; set; } = "";
    public string WriteError { get; private set; } = "";

    public void Init(string jsonlPath)
    {
        var stream = RepoLayout.CreateOutput(jsonlPath);
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
    }

    public EventRecord Record(
        string scenario,
        string kind,
        int inputIndex = 0,
        string text = "",
        string channel = "",
        string result = "",
        int errorCode = 0,
        int attempts = 0,
        bool interrupt = false,
        bool interrupted = false,
        string role = "",
        string detail = "")
    {
        EventRecord ev;
        lock (_lock)
        {
            _seq++;
            ev = new EventRecord
            {
                Seq = _seq,
                Scenario = scenario,
                Kind = kind,
                InputIndex = inputIndex,
                Text = text,
                Channel = channel,
                Result = result,
                ErrorCode = errorCode,
                Attempts = attempts,
                Interrupt = interrupt,
                Interrupted = interrupted,
                Role = role,
                Detail = detail,
            };
            _events.Add(ev);
            if (_writer != null)
            {
                try { _writer.WriteLine(JsonSerializer.Serialize(ev, JsonDefaults.Options)); }
                catch (Exception e) { WriteError = e.GetType().Name + ": " + e.Message; }
            }
        }
        _changed.Set();
        return ev;
    }

    public void Signal() => _changed.Set();

    public bool WaitForChange(int milliseconds) => _changed.WaitOne(Math.Max(0, milliseconds));

    public List<EventRecord> Snapshot()
    {
        lock (_lock) return new List<EventRecord>(_events);
    }

    public void Flush()
    {
        lock (_lock)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }
}
