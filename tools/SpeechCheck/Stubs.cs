namespace WkAccess.A11y;

/// <summary>
/// 场景运行期的共享状态与替身入口。替身只按剧本返回、记录事件、控制时机；
/// 不替正式 PassiveSpeech 做排队、补发、去重、排序或降级。
/// </summary>
public static class Sim
{
    public static Recorder? Recorder;
    public static bool NvdaAvailable;
    public static volatile bool DirectOn;
    public static Func<DirectRequest, DirectReply>? DirectHandler;
    public static string TolkRole = "passive";
    public static List<MessageSpec> Messages = new();

    static readonly Dictionary<string, int> DirectOccurrences = new();
    static readonly Dictionary<string, int> TolkOccurrences = new();
    static readonly List<ManualResetEventSlim> Gates = new();

    public static volatile bool DirectInFlight;
    public static volatile bool InterruptSeenInFlight;
    public static volatile string LastError = "";
    public static bool HasError => LastError.Length > 0;

    public static void ResetAllForChild()
    {
        NvdaAvailable = false;
        DirectOn = false;
        DirectHandler = null;
        TolkRole = "passive";
        Messages = new List<MessageSpec>();
        DirectOccurrences.Clear();
        TolkOccurrences.Clear();
        Gates.Clear();
        DirectInFlight = false;
        InterruptSeenInFlight = false;
        LastError = "";
    }

    public static void ResetForScenario(ScenarioSpec spec)
    {
        Messages = spec.Messages;
        DirectOccurrences.Clear();
        TolkOccurrences.Clear();
        TolkRole = "passive";
        InterruptSeenInFlight = false;
        LastError = "";
    }

    public static void Record(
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
        var rec = Recorder;
        if (rec == null) return;
        rec.Record(rec.CurrentScenario, kind, inputIndex, text, channel, result, errorCode, attempts,
                   interrupt, interrupted, role, detail);
    }

    public static void Signal() => Recorder?.Signal();

    public static void Fail(string detail)
    {
        LastError = string.IsNullOrEmpty(LastError) ? detail : LastError + "；" + detail;
        Record("error", channel: "Test", detail: detail);
    }

    public static int ResolveDirectInput(string text)
    {
        var matches = Messages.Where(m => string.Equals(m.Text, text, StringComparison.Ordinal)).ToList();
        if (matches.Count == 0) return 0;
        DirectOccurrences.TryGetValue(text, out int n);
        int index = matches[Math.Min(n, matches.Count - 1)].Index;
        DirectOccurrences[text] = n + 1;
        return index;
    }

    public static int ResolveTolkInput(string text)
    {
        var matches = Messages.Where(m => string.Equals(m.Text, text, StringComparison.Ordinal)).ToList();
        if (matches.Count == 0) return 0;
        TolkOccurrences.TryGetValue(text, out int n);
        int index = matches[Math.Min(n, matches.Count - 1)].Index;
        TolkOccurrences[text] = n + 1;
        return index;
    }

    public static string RoleFor(int inputIndex)
        => Messages.FirstOrDefault(m => m.Index == inputIndex)?.Role ?? "";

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

/// <summary>模拟直连 NVDA：不加载原生 DLL，不调用真实读屏；按剧本返回 SpeakWithEndMark 结果。</summary>
public static class NvdaDirect
{
    public enum SpeakResult
    {
        Marked,
        NoMark,
        Cancelled,
        Failed,
    }

    public static bool DirectOn => Sim.DirectOn;

    public static void Probe()
    {
        Sim.Record("probe", channel: "NvdaDirect", detail: "模拟探测开始");
        Sim.DirectOn = Sim.NvdaAvailable;
        Sim.Record("probe-result", channel: "NvdaDirect", result: Sim.DirectOn ? "on" : "off",
                   detail: "模拟探测结束");
        Sim.Signal();
    }

    public static void Disable(string reason)
    {
        bool wasOn = Sim.DirectOn;
        Sim.DirectOn = false;
        Sim.Record("disable", channel: "NvdaDirect", result: wasOn ? "on->off" : "off",
                   detail: reason ?? "");
        Sim.Signal();
    }

    public static void ClearCallback()
    {
        Sim.Record("clear-callback", channel: "NvdaDirect");
    }

    public static bool? StillSpeaking()
    {
        Sim.Record("still-speaking-called", channel: "NvdaDirect");
        return null;
    }

    public static SpeakResult SpeakWithEndMark(
        string text, out int elapsedMs, out int errorCode, out int attempts, Func<bool>? current = null)
    {
        if (current != null && !current()) { elapsedMs = attempts = 0; errorCode = 1223; return SpeakResult.Cancelled; }
        elapsedMs = 0;
        errorCode = 0;
        attempts = 1;

        Sim.DirectInFlight = true;
        Sim.InterruptSeenInFlight = false;
        int index = Sim.ResolveDirectInput(text);
        string role = Sim.RoleFor(index);
        Sim.Record("direct-enter", inputIndex: index, text: text, channel: "Direct",
                   role: role, detail: "进入 SpeakWithEndMark 模拟");
        Sim.Signal();

        DirectReply reply;
        try
        {
            reply = Sim.DirectHandler?.Invoke(
                        new DirectRequest { Text = text, InputIndex = index, Role = role })
                    ?? new DirectReply { Result = SpeakResult.Marked, Attempts = 1 };
        }
        catch (Exception e)
        {
            Sim.Fail($"直连替身处理异常：{e.GetType().Name}: {e.Message}");
            reply = new DirectReply { Result = SpeakResult.Failed, ErrorCode = -1, Attempts = 1 };
        }

        bool interrupted = Sim.InterruptSeenInFlight;
        Sim.DirectInFlight = false;
        errorCode = reply.ErrorCode;
        attempts = reply.Attempts <= 0 ? 1 : reply.Attempts;
        Sim.Record("direct-result", inputIndex: index, text: text, channel: "Direct",
                   result: reply.Result.ToString(), errorCode: errorCode, attempts: attempts,
                   interrupted: interrupted, role: role);
        Sim.Signal();
        return reply.Result;
    }
}

/// <summary>模拟 Tolk 备用通道：记录原文与 interrupt，不读写真实读屏状态。</summary>
public static class A11yTolk
{
    public static volatile bool Suppressed;

    public static bool IsNvdaReader()
    {
        Sim.Record("is-nvda-reader", channel: "Tolk", result: Sim.NvdaAvailable ? "true" : "false");
        return Sim.NvdaAvailable;
    }

    public static int EstimateSpeechMs(string? text)
        => 300 + (text?.Length ?? 0) * 170 + 250;

    public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false,
                             bool bypassBannerHold = false)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (Suppressed && !bypassSuppress)
        {
            Sim.Record("tolk-suppressed", text: text, channel: "Tolk");
            return;
        }

        string role = Sim.TolkRole;
        if (interrupt)
        {
            bool duringDirect = Sim.DirectInFlight;
            if (duringDirect) Sim.InterruptSeenInFlight = true;
            // 与正式 A11yTolk.Speak 相同：先通知 PassiveSpeech，再尝试输出。调用的是真实方法。
            PassiveSpeech.NotifyActiveInterrupt();
            Sim.Record("active-notify", text: text, channel: "Tolk", interrupt: true,
                       interrupted: duringDirect,
                       detail: $"直连在途={duringDirect}；已调用正式 PassiveSpeech.NotifyActiveInterrupt");
        }

        int index = role == "passive" ? Sim.ResolveTolkInput(text) : 0;
        Sim.Record("tolk-receive", inputIndex: index, text: text, channel: "Tolk",
                   result: "received", interrupt: interrupt, role: role,
                   detail: "模拟通道实际接收");
        Sim.Signal();
    }
}

/// <summary>模拟游戏线程队列：RunOnGameThread 只入队，由测试主线程按先进先出执行。</summary>
public static class FThreading
{
    static readonly object Lock = new();
    static readonly Queue<Action> Queue = new();

    public static void RunOnGameThread(Action action)
    {
        lock (Lock)
        {
            Queue.Enqueue(action);
            Sim.Record("game-queued", channel: "GameThread", detail: "RunOnGameThread 入队");
        }
        Sim.Signal();
    }

    public static int PendingCount
    {
        get { lock (Lock) return Queue.Count; }
    }

    public static bool PumpOne()
    {
        Action? action = null;
        lock (Lock)
        {
            if (Queue.Count > 0) action = Queue.Dequeue();
        }
        if (action == null) return false;
        Sim.Record("game-executed", channel: "GameThread", detail: "RunOnGameThread 执行");
        try { action(); }
        catch (Exception e) { Sim.Fail($"游戏线程回调异常：{e.GetType().Name}: {e.Message}"); }
        Sim.Signal();
        return true;
    }

    public static int PumpAll()
    {
        int count = 0;
        while (PumpOne()) count++;
        return count;
    }
}

/// <summary>捕获日志供排错；日志不作为播出证据。</summary>
public static class A11yLog
{
    public static void Debug(string message) => Sim.Record("log", result: "Debug", text: message);
    public static void Info(string message) => Sim.Record("log", result: "Info", text: message);
    public static void Warning(string message) => Sim.Record("log", result: "Warning", text: message);
    public static void Error(string message) => Sim.Record("log", result: "Error", text: message);
}
