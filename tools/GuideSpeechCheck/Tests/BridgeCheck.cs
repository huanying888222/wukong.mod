using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace WkAccess.A11y;

// 仅在独立的离线项目中代替原生 DLL。Tolk 压队、回调和 NVDA 重试均执行正式托管代码。
public static partial class A11yTolk
{
    static readonly IntPtr Reader = Marshal.StringToHGlobalUni("NVDA");
    static void Tolk_Load() { }
    static bool Tolk_IsLoaded() => true;
    static IntPtr Tolk_DetectScreenReader() => Reader;
    static bool Tolk_IsSpeaking() => false;
    static bool Tolk_Silence() => true;
    static bool Tolk_Speak(string text, bool interrupt)
    {
        Check.Received.Enqueue(text);
        return true;
    }
}

public static partial class NvdaDirect
{
    static int nvdaController_testIfRunning() => Check.Direct ? 0 : 1;
    static int nvdaController_getProcessId(out uint pid) { pid = 1; return 0; }
    static int nvdaController_isSpeaking(out bool speaking) { speaking = false; return 0; }
    static int nvdaController_cancelSpeech() => 0;
    public delegate int OnSsmlMarkReached(string mark);
    static OnSsmlMarkReached? _registered;
    static int nvdaController_setOnSsmlMarkReachedCallback(OnSsmlMarkReached? callback)
    {
        if (callback != null && Check.Register) Check.Pause();
        _registered = callback;
        return 0;
    }
    static int nvdaController_speakSsml(string ssml, int symbolLevel, int priority, bool asynchronous)
    {
        Check.Attempts.Enqueue(ssml);
        if (Check.Overlap)
        {
            var name = ssml.Split("mark name=\"")[1].Split('"')[0];
            if (ssml.Contains("旧消息"))
            {
                Check.OldMark = name;
                Check.Pause();
                return 1223;
            }
            Check.NewReady.Set();
            if (!Check.NewResume.Wait(8000)) Environment.Exit(4);
            if (_registered == null || name == Check.OldMark) return 1717;
            _registered(Check.OldMark); // 原生桥延迟交付旧句的标记，不应误判成新句完成。
            if (Check.RealMark) _registered(name);
            return 0;
        }
        if (!Check.Register && Check.Attempts.Count == 1)
        {
            Check.Pause();
            return 1223;
        }
        var mark = ssml.Split("mark name=\"")[1].Split('"')[0];
        _registered?.Invoke(mark);
        return 0;
    }
}

public static class A11yLog
{
    public static void Info(string message) => Console.WriteLine(message);
    public static void Warning(string message) => Console.WriteLine(message);
    public static void Debug(string message) => Console.WriteLine(message);
}

public static class FThreading
{
    internal static readonly ConcurrentQueue<Action> Pending = new();
    public static void RunOnGameThread(Action action) => Pending.Enqueue(action);
}

static class Check
{
    internal static bool Direct, Register, Overlap, RealMark;
    internal static string OldMark = "";
    internal static readonly ManualResetEventSlim NewReady = new(), NewResume = new();

    // 两次直连在原生调用内重叠。先让旧线程返回，随后验证新回调仍在且只认本句。
    static int CheckMarks()
    {
        Direct = Overlap = true;
        PassiveSpeech.EnsureDirectProbe();
        if (!SpinWait.SpinUntil(() => NvdaDirect.DirectOn, 3000)) return 4;
        PassiveSpeech.Announce("旧消息");
        if (!Ready.Wait(3000)) return 4;
        PassiveSpeech.Stop();
        PassiveSpeech.Start();
        PassiveSpeech.EnsureDirectProbe();
        if (!SpinWait.SpinUntil(() => NvdaDirect.DirectOn, 3000)) return 4;
        var fresh = Task.Run(() => NvdaDirect.SpeakWithEndMark("新消息", out _, out _, out _));
        if (!NewReady.Wait(3000)) return 4;
        Resume.Set();
        if (!_worker!.Join(3000)) return 4;
        NewResume.Set();
        if (!fresh.Wait(3000)) return 4;
        PassiveSpeech.Stop();
        Console.WriteLine($"两轮重叠，返回 {fresh.Result}，共 {Attempts.Count} 次");
        return Attempts.Count == 2 && fresh.Result == (RealMark ? NvdaDirect.SpeakResult.Marked : NvdaDirect.SpeakResult.NoMark) ? 0 : 3;
    }
    internal static readonly ConcurrentQueue<string> Attempts = new(), Received = new();
    static readonly ManualResetEventSlim Ready = new(), Resume = new();
    static Thread? _worker;

    internal static void Pause()
    {
        _worker = Thread.CurrentThread;
        Ready.Set();
        if (!Resume.Wait(8000)) Environment.Exit(4);
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        if (args[0] == "overlap") { RealMark = args[1] == "both"; return CheckMarks(); }
        const string guide = "横幅后的引导";
        bool restart = args[1] == "restart";
        bool stop = restart || args[1] == "stop";
        Direct = args[0] != "tolk";
        Register = args[0] == "register";
        if (Direct)
        {
            PassiveSpeech.EnsureDirectProbe();
            if (!SpinWait.SpinUntil(() => NvdaDirect.DirectOn, 3000)) return 4;
        }
        else A11yTolk.BeginHold();

        SpeechRouter.Submit(SpeechSource.GuidePopbox, guide);
        if (Direct)
        {
            if (!Ready.Wait(3000)) return 4;
        }
        else
        {
            A11yTolk.EndHold("横幅结束");
            if (FThreading.Pending.Count != 1 || !Received.IsEmpty) return 4;
        }
        if (stop)
        {
            PassiveSpeech.BeginStop();
            A11yTolk.AbandonHold("卸载");
            PassiveSpeech.Stop();
            Console.WriteLine("卸载完毕，再恢复回调");
        }
        if (restart)
        {
            PassiveSpeech.Start();
            PassiveSpeech.Start();
            if (Direct)
            {
                PassiveSpeech.EnsureDirectProbe();
                if (!SpinWait.SpinUntil(() => NvdaDirect.DirectOn, 3000)) return 4;
            }
        }
        Resume.Set();
        if (Direct && stop && !_worker!.Join(3000)) return 4;
        if (Direct && !stop && !SpinWait.SpinUntil(() => !PassiveSpeech.IsSpeaking, 3000)) return 4;
        while (FThreading.Pending.TryDequeue(out var action)) action();
        if (restart)
        {
            var oldCount = Direct && !Register ? 1 : 0;
            if (Attempts.Count != oldCount || !Received.IsEmpty) return 3;
            const string fresh = "重启后的新结果";
            SpeechRouter.Submit(SpeechSource.BenchMarkResult, fresh);
            if (!SpinWait.SpinUntil(() => !PassiveSpeech.IsSpeaking, 3000)) return 4;
            while (FThreading.Pending.TryDequeue(out var task)) task();
            PassiveSpeech.Stop();
            return Direct
                ? Attempts.Count == oldCount + 1 && Attempts.Last().Contains(fresh) && Received.IsEmpty ? 0 : 3
                : Received.SequenceEqual(new[] { fresh }) && Attempts.IsEmpty ? 0 : 3;
        }
        if (!stop) PassiveSpeech.Stop();

        int expected = Direct ? (Register ? 0 : 1) + (stop ? 0 : 1) : 0;
        Console.WriteLine($"直连尝试 {Attempts.Count} 次，Tolk 收到 {Received.Count} 次");
        return Attempts.Count == expected && Attempts.All(s => s.Contains(guide))
            && Received.Count == (!Direct && !stop ? 1 : 0) && Received.All(s => s == guide) ? 0 : 3;
    }
}
