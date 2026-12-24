using System.Threading;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

// 与正式源码同一命名空间，实际计时仍用系统 Timer。只在测试中观察看门狗的生命周期。
internal sealed class Timer : IDisposable
{
    readonly System.Threading.Timer _timer;
    readonly bool _watchdog;

    public Timer(TimerCallback callback, object? state, int dueTime, int period)
    {
        _timer = new System.Threading.Timer(callback, state, dueTime, period);
        _watchdog = period != Timeout.Infinite;
        if (_watchdog) Sim.Record("watchdog-created");
    }

    public void Dispose()
    {
        _timer.Dispose();
        if (!_watchdog) return;
        Sim.Record("watchdog-dispose");
        Sim.DisposeWatchdog?.Invoke();
        Sim.Record("watchdog-disposed");
    }
}

public static partial class Program
{
    // 用实际线程结束或送达事件证明是否出声。超时只判失败，不能用来证明“没有播”。
    sealed class Pause
    {
        readonly ManualResetEventSlim _reached = Sim.NewGate();
        readonly ManualResetEventSlim _resume = Sim.NewGate();

        public void Enter(string point)
        {
            if (_reached.IsSet) return;
            Sim.Record("paused", detail: point);
            _reached.Set();
            if (!_resume.Wait(8000)) Sim.Record("error", detail: "未收到恢复信号：" + point);
        }

        public void Wait() => Need(_reached.Wait(4000), "未到达指定的交错位置");

        public void Resume()
        {
            Sim.Record("resume");
            _resume.Set();
        }
    }

    static void CheckStopped()
    {
        Need(Sim.Worker?.Join(3000) == true, "后台线程没有退出");
        FThreading.PumpAll();
        Need(!PassiveSpeech.IsSpeaking, "停止后仍有被动消息");
        Need(Of("watchdog-created").Count == 1 && Of("watchdog-disposed").Count == 1,
            "看门狗应创建和释放各一次");
        Need(Of("clear-callback").Count == 1, "没有正确清除直连回调");
    }

    static void Overlap(bool pauseBanner, bool normal = false, bool standalone = false)
    {
        const string guide = "卸载交错引导";
        const string other = "排队中的掉落";
        var pause = new Pause();
        var bannerDone = Sim.NewGate();
        StartDirectProbe();
        WaitOrFail(() => Of("watchdog-created").Count == 1, 3000, "工作线程已进入正常循环");
        Sim.DirectHandler = text =>
        {
            if (text == "横幅" && !bannerDone.Wait(8000)) throw new TimeoutException("横幅未结束");
            return new DirectReply();
        };
        BannerHold.SpeakBanner("横幅");
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == "横幅"), 3000, "横幅进入直连");
        Thread? releasing = null;
        if (pauseBanner)
            Sim.BeforeRelease = () => { releasing = Thread.CurrentThread; pause.Enter("横幅已念完，即将校验并放行"); };
        else
            Sim.ReadDirect = () =>
            {
                if (Thread.CurrentThread == Sim.Worker) pause.Enter("工作线程已检查存活，尚未取队列");
            };

        ShowPage(guide, null, null);
        Activate();
        ClosePage();
        Need(PassiveSpeech.IsSpeaking && Of("history-add").Single().Text == guide,
            "引导必须已排队并留下复查记录");
        PassiveSpeech.Announce(other);
        if (pauseBanner) bannerDone.Set();
        pause.Wait();
        Need(Of("direct-enter").Count == 1 && Of("tolk-receive").Count == 0, "暂停前只能播横幅");

        if (normal)
        {
            bannerDone.Set();
            WaitOrFail(() => Of("direct-result").Any(e => e.Text == "横幅"), 3000, "横幅完成");
            pause.Resume();
            WaitOrFail(() => Of("direct-result").Any(e => e.Text == other)
                && !PassiveSpeech.IsSpeaking, 3000, "两条消息正常完成");
            CheckDirectSequence("横幅", guide, other);
            Need(Of("tolk-receive").Count == 0, "正常放行时不应转交 Tolk");
            return;
        }

        if (!pauseBanner)
        {
            Sim.DisposeWatchdog = () =>
            {
                pause.Resume();
                if (Sim.Worker?.Join(3000) != true)
                    Sim.Record("error", detail: "释放看门狗时工作线程未能退出");
                else Sim.Record("worker-exited");
            };
        }

        if (!standalone)
        {
            Sim.Record("test-marker", detail: "开始卸载");
            PassiveSpeech.BeginStop();
            UnsubscribeGuideOnly();
            BannerHold.Stop();
            if (pauseBanner)
            {
                pause.Resume();
                Need(releasing?.Join(3000) == true && Of("tolk-hold-end").Count == 0,
                    "旧横幅线程应返回，不能在 Stop 后放行");
                WaitOrFail(() => Sim.Worker?.IsAlive == false || Of("direct-enter").Count > 1,
                    3000, "提前停收后工作线程退出或错误播出");
            }
            GuidePopboxSpeaker.Stop();
        }
        Sim.Record("test-marker", detail: "进入 PassiveSpeech.Stop");
        PassiveSpeech.Stop();
        Sim.Record("test-marker", detail: "停止已返回");
        bannerDone.Set();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == "横幅"), 3000, "横幅结束");
        CheckStopped();
        if (!pauseBanner) Need(Of("worker-exited").Count == 1, "没有在释放看门狗期间恢复线程");
        CheckDirectSequence("横幅");
        Need(Of("tolk-receive").Count == 0 && Of("tolk-held").Count == 0, "旧消息不能转交 Tolk");
    }

    static void StopBeforeDirect()
    {
        var pause = new Pause();
        StartDirectProbe();
        Sim.ReadSuppressed = () =>
        {
            if (Thread.CurrentThread == Sim.Worker) pause.Enter("引导已出队，正在复查静音");
        };
        ShowPage("已经取出的引导", null, null);
        Activate();
        pause.Wait();
        PassiveSpeech.BeginStop();
        pause.Resume();
        Need(Sim.Worker?.Join(3000) == true, "提前停收后工作线程未退出");
        PassiveSpeech.Stop();
        CheckStopped();
        CheckDirectSequence();
        Need(Of("tolk-receive").Count == 0, "已取出的旧引导不能转交 Tolk");
    }

    static void StopDuringProbe()
    {
        var pause = new Pause();
        Sim.ReadDirect = () =>
        {
            if (Thread.CurrentThread == Sim.Worker) pause.Enter("探测返回，尚未创建看门狗");
        };
        StartDirectProbe();
        pause.Wait();
        PassiveSpeech.Stop();
        pause.Resume();
        Need(Sim.Worker?.Join(3000) == true, "探测后线程未退出");
        Need(Of("watchdog-created").Count == 0 && Of("clear-callback").Count == 1,
            "停止后仍创建了看门狗或没有清除回调");
    }

    static void StopBeforeIdle()
    {
        StartDirectProbe();
        PassiveSpeech.OnIdle += () => Sim.Record("idle");
        PassiveSpeech.Announce("正常播完的消息");
        WaitNoPump(() => FThreading.PendingCount == 1, 3000, "空闲通知已投递");
        PassiveSpeech.Stop();
        CheckStopped();
        CheckDirectSequence("正常播完的消息");
        Need(Of("game-executed").Count == 1 && Of("idle").Count == 0, "停止后仍触发旧空闲通知");
    }
}
