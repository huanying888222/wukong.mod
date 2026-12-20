using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace WkAccess.LifecycleCheck;

public sealed class EventRecorder : IDisposable
{
    public static EventRecorder? Current { get; private set; }

    readonly object _lock = new();
    readonly Stopwatch _stopwatch = Stopwatch.StartNew();
    readonly string _scenario;
    readonly string _path;
    StreamWriter? _writer;
    int _seq;
    bool _disposed;

    public string Path => _path;
    public int EventCount
    {
        get { lock (_lock) return _seq; }
    }

    public EventRecorder(string scenario, string path) : this(scenario, path, RepoLayout.CreateOutput(path)) { }

    internal EventRecorder(string scenario, string path, Stream stream)
    {
        _scenario = scenario;
        _path = path;
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        Current = this;
        Record("scenario-start");
    }

    public void Record(
        string kind,
        string name = "",
        string text = "",
        int round = 0,
        Dictionary<string, string>? data = null)
    {
        // 在等锁之前记录时刻，避免跨线程事件因排队而把“已经开始的回调”误记成停止后的新回调。
        double ms = Math.Round(_stopwatch.Elapsed.TotalMilliseconds, 3);
        var thread = Thread.CurrentThread;
        lock (_lock)
        {
            if (_disposed || _writer == null) return;
            var record = new EventRecord
            {
                Seq = ++_seq,
                Scenario = _scenario,
                Kind = kind,
                Name = name,
                Round = round,
                Ms = ms,
                ThreadId = thread.ManagedThreadId,
                ThreadName = thread.Name ?? "",
                Text = text,
                Data = data,
            };
            _writer.WriteLine(JsonSerializer.Serialize(record, JsonDefaults.Options));
        }
    }

    // 最后一条事件、计数和关闭必须在同一把锁内完成，避免后台日志在完成标记之后插入。
    public int Complete()
    {
        lock (_lock)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(EventRecorder));
            Record("scenario-complete");
            Dispose();
            return _seq;
        }
    }

    public double ElapsedMs
    {
        get { lock (_lock) return _stopwatch.Elapsed.TotalMilliseconds; }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            if (ReferenceEquals(Current, this)) Current = null;
            try { _writer?.Dispose(); } catch { }
            _writer = null;
        }
    }
}
