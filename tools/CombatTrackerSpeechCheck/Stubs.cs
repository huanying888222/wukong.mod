using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace WkAccess.A11y;

public sealed class DirectReply
{
    public NvdaDirect.SpeakResult Result { get; set; } = NvdaDirect.SpeakResult.Marked;
    public int ErrorCode { get; set; }
    public int Attempts { get; set; } = 1;
}

/// <summary>测试事件记录与等待辅助。事件字段对应输入、文字、事件、路由、直连、Tolk、静音、横幅和排队。</summary>
public static class Sim
{
    static readonly object Lock = new();
    static readonly List<Ev> Events = new();
    static readonly List<ManualResetEventSlim> Gates = new();
    static int _seq;
    static Stopwatch _sw = Stopwatch.StartNew();

    public static volatile bool NvdaAvailable;
    public static volatile bool DirectOn;
    public static Func<string, DirectReply>? DirectHandler;
    public static Action? BeforeRelease, ReadDirect, ReadSuppressed, DisposeWatchdog;
    public static volatile Thread? Worker;

    public static void ResetAll()
    {
        lock (Lock)
        {
            Events.Clear();
            _seq = 0;
        }
        NvdaAvailable = false;
        DirectOn = false;
        DirectHandler = null;
        Gates.Clear();
        _sw = Stopwatch.StartNew();
    }

    public static Ev Record(
        string kind,
        string text = "",
        string channel = "",
        string result = "",
        string detail = "",
        bool interrupt = false,
        bool suppressed = false,
        bool held = false,
        bool bypassSuppress = false,
        bool bypassBannerHold = false)
    {
        lock (Lock)
        {
            var e = new Ev
            {
                Seq = ++_seq,
                AtMs = _sw.ElapsedMilliseconds,
                Kind = kind,
                Text = text,
                Channel = channel,
                Result = result,
                Detail = detail,
                Interrupt = interrupt,
                Suppressed = suppressed,
                Held = held,
                BypassSuppress = bypassSuppress,
                BypassBannerHold = bypassBannerHold,
            };
            Events.Add(e);
            Monitor.PulseAll(Lock);
            return e;
        }
    }

    public static List<Ev> Snapshot()
    {
        lock (Lock) return new List<Ev>(Events);
    }

    public static bool WaitFor(Func<bool> condition, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            if (condition()) return true;
            FThreading.PumpAll();
            if (condition()) return true;
            int remaining = timeoutMs - (int)sw.ElapsedMilliseconds;
            if (remaining <= 0) return false;
            Thread.Sleep(Math.Min(10, remaining));
        }
    }

    public static ManualResetEventSlim NewGate()
    {
        var gate = new ManualResetEventSlim(false);
        Gates.Add(gate);
        return gate;
    }

    public static void ReleaseAllGates()
    {
        foreach (var gate in Gates)
        {
            try { gate.Set(); } catch { }
        }
    }
}

public sealed class Ev
{
    public int Seq { get; set; }
    public long AtMs { get; set; }
    public string Kind { get; set; } = "";
    public string Text { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Result { get; set; } = "";
    public string Detail { get; set; } = "";
    public bool Interrupt { get; set; }
    public bool Suppressed { get; set; }
    public bool Held { get; set; }
    public bool BypassSuppress { get; set; }
    public bool BypassBannerHold { get; set; }
}

/// <summary>模拟 NVDA 直连。只按剧本返回结果，不加载原生 DLL，不调用真实读屏。</summary>
public static class NvdaDirect
{
    public enum SpeakResult
    {
        Marked,
        NoMark,
        Cancelled,
        Failed,
    }

    public static bool DirectOn
    {
        get { Sim.ReadDirect?.Invoke(); return Sim.DirectOn; }
    }

    public static bool YieldToPriority
    {
        set
        {
            if (!value && Thread.CurrentThread.Name == "WkAccess.BannerHold")
                Sim.BeforeRelease?.Invoke();
        }
    }

    public static void Probe()
    {
        Sim.Worker = Thread.CurrentThread;
        Sim.Record("probe", channel: "NvdaDirect");
        Sim.DirectOn = Sim.NvdaAvailable;
        Sim.Record("probe-result", channel: "NvdaDirect", result: Sim.DirectOn ? "on" : "off");
    }

    public static void Disable(string reason)
    {
        bool wasOn = Sim.DirectOn;
        Sim.DirectOn = false;
        Sim.Record("disable", channel: "NvdaDirect", result: wasOn ? "on->off" : "off", detail: reason ?? "");
    }

    public static void ClearCallback()
    {
        Sim.Record("clear-callback", channel: "NvdaDirect");
    }

    public static void CancelSpeech()
    {
        Sim.Record("direct-cancel", channel: "Direct");
    }

    public static bool? StillSpeaking() => null;

    public static SpeakResult SpeakWithEndMark(
        string text, out int elapsedMs, out int errorCode, out int attempts, Func<bool>? current = null)
    {
        if (current != null && !current()) { elapsedMs = attempts = 0; errorCode = 1223; return SpeakResult.Cancelled; }
        elapsedMs = 0;
        errorCode = 0;
        attempts = 1;
        Sim.Record("direct-enter", text: text, channel: "Direct");

        DirectReply reply;
        try
        {
            reply = Sim.DirectHandler?.Invoke(text)
                    ?? new DirectReply { Result = SpeakResult.Marked, Attempts = 1 };
        }
        catch (Exception ex)
        {
            reply = new DirectReply { Result = SpeakResult.Failed, ErrorCode = -1, Attempts = 1 };
            Sim.Record("error", text: text, channel: "Direct", detail: ex.GetType().Name + ": " + ex.Message);
        }

        errorCode = reply.ErrorCode;
        attempts = reply.Attempts <= 0 ? 1 : reply.Attempts;
        Sim.Record("direct-result", text: text, channel: "Direct", result: reply.Result.ToString(), detail: errorCode.ToString());
        return reply.Result;
    }
}
/// <summary>
/// 模拟 Tolk 备用通道。静音、横幅占用和放闸后的游戏线程补念
/// 沿用正式通道的先后顺序，供本工具核对等待、顺序和静音规则。
/// </summary>
public static class A11yTolk
{
    readonly struct HeldLine
    {
        public readonly string Text;
        public readonly bool BypassSuppress;
        public HeldLine(string text, bool bypassSuppress) { Text = text; BypassSuppress = bypassSuppress; }
    }

    static readonly object Lock = new();
    static readonly List<HeldLine> Held = new();
    static bool _holdActive;

    static volatile bool _suppressed;
    public static bool Suppressed
    {
        get { Sim.ReadSuppressed?.Invoke(); return _suppressed; }
        set => _suppressed = value;
    }

    public static void ResetForTest()
    {
        Suppressed = false;
        TolkSpeaking = false;
        IsLikelySpeaking = false;
        lock (Lock)
        {
            _holdActive = false;
            Held.Clear();
        }
    }

    public static bool IsNvdaReader() => Sim.NvdaAvailable;

    public static bool TolkSpeaking { get; set; }
    public static bool IsSpeaking() => TolkSpeaking;

    public static bool IsLikelySpeaking { get; set; }

    public static void Silence() => Sim.Record("tolk-silence", channel: "Tolk");

    public static int EstimateSpeechMs(string? text)
        => 300 + (text?.Length ?? 0) * 170 + 250;

    public static void BeginHold()
    {
        lock (Lock) _holdActive = true;
        Sim.Record("tolk-hold-begin", channel: "Tolk", held: true);
    }

    public static void EndHold(string reason)
    {
        List<HeldLine> batch;
        lock (Lock)
        {
            _holdActive = false;
            batch = new List<HeldLine>(Held);
            Held.Clear();
        }
        Sim.Record("tolk-hold-end", channel: "Tolk", detail: reason ?? "", held: false);

        // 正式 A11yTolk.EndHold 把整批补念投到游戏线程；卸载先发生的话 FlushHeld 会看到通道已停。
        void Flush()
        {
            for (int i = 0; i < batch.Count; i++)
            {
                if (PassiveSpeech.IsStopped) return;
                try { Speak(batch[i].Text, interrupt: i == 0, bypassSuppress: batch[i].BypassSuppress); }
                catch { }
            }
        }
        try { FThreading.RunOnGameThread(Flush); }
        catch { Flush(); }
    }

    public static void AbandonHold(string reason)
    {
        lock (Lock)
        {
            _holdActive = false;
            Held.Clear();
        }
        Sim.Record("tolk-hold-abandon", channel: "Tolk", detail: reason ?? "");
    }

    public static void Speak(
        string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
    {
        if (string.IsNullOrEmpty(text)) return;

        if (Suppressed && !bypassSuppress)
        {
            Sim.Record("tolk-suppressed", text: text, channel: "Tolk", interrupt: interrupt, suppressed: true,
                       bypassSuppress: bypassSuppress, bypassBannerHold: bypassBannerHold);
            return;
        }

        lock (Lock)
        {
            if (_holdActive && !bypassBannerHold)
            {
                Held.Add(new HeldLine(text, bypassSuppress));
                Sim.Record("tolk-held", text: text, channel: "Tolk", interrupt: interrupt, held: true,
                           bypassSuppress: bypassSuppress, bypassBannerHold: bypassBannerHold);
                return;
            }
        }

        if (interrupt) PassiveSpeech.NotifyActiveInterrupt();
        Sim.Record("tolk-receive", text: text, channel: "Tolk", result: "received", interrupt: interrupt,
                   bypassSuppress: bypassSuppress, bypassBannerHold: bypassBannerHold);
    }
}

/// <summary>模拟游戏线程队列；测试主线程在等待循环里按先进先出执行。</summary>
public static class FThreading
{
    static readonly object Lock = new();
    static readonly Queue<Action> Queue = new();

    public static volatile bool ThrowOnRunOnGameThread;

    public static void ResetForTest()
    {
        lock (Lock) Queue.Clear();
        ThrowOnRunOnGameThread = false;
    }

    public static void RunOnGameThread(Action action, [System.Runtime.CompilerServices.CallerMemberName] string caller = "")
    {
        if (ThrowOnRunOnGameThread)
        {
            Sim.Record("game-queue-failed", channel: "GameThread", detail: "模拟游戏线程投递失败");
            throw new InvalidOperationException("模拟游戏线程投递失败");
        }
        lock (Lock)
        {
            Queue.Enqueue(() =>
            {
                Sim.Record("game-executed", channel: "GameThread", detail: caller);
                action();
            });
            Sim.Record("game-queued", channel: "GameThread", detail: caller);
        }
    }

    public static int PendingCount
    {
        get { lock (Lock) return Queue.Count; }
    }

    /// <summary>仅取出已投递的任务，执行时才记录来源。</summary>
    public static Action TakeOne()
    {
        Action job;
        lock (Lock)
        {
            if (Queue.Count == 0) throw new InvalidOperationException("没有已投递的游戏线程任务");
            job = Queue.Dequeue();
        }
        return job;
    }

    public static bool PumpOne()
    {
        Action? action = null;
        lock (Lock)
        {
            if (Queue.Count > 0) action = Queue.Dequeue();
        }
        if (action == null) return false;
        action();
        return true;
    }

    public static int PumpAll()
    {
        int n = 0;
        while (PumpOne()) n++;
        return n;
    }
}

public static class A11yLog
{
    public static void Debug(string message) => Sim.Record("log", channel: "Log", result: "Debug", detail: message);
    public static void Info(string message) => Sim.Record("log", channel: "Log", result: "Info", detail: message);
    public static void Warning(string message) => Sim.Record("log", channel: "Log", result: "Warning", detail: message);
    public static void Error(string message) => Sim.Record("log", channel: "Log", result: "Error", detail: message);
}

public static class SpeechHistory
{
    static readonly object Lock = new();
    static string? _lastText;
    static int _lastAt = int.MinValue;

    public static void Add(string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        Sim.Record("history-call", text: text!, channel: "History");
        lock (Lock)
        {
            int now = Environment.TickCount;
            if (text == _lastText && _lastAt != int.MinValue && now - _lastAt < 5000) return;
            _lastText = text;
            _lastAt = now;
        }
        Sim.Record("history-add", text: text!, channel: "History");
    }
}
