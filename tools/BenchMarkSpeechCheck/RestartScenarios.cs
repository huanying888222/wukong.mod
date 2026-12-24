using System.Reflection;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static Delegate[] PageHandlers()
        => (typeof(BenchMarkPage).GetField("Changed", StaticAny)!.GetValue(null) as Delegate)
            ?.GetInvocationList() ?? Array.Empty<Delegate>();

    static void Restart()
    {
        UnloadLikeCurrent();
        PassiveSpeech.Start();
        WireLikeModMain();
    }

    static void Case26()
    {
        var m = Prepare();
        FillSimple(m);
        ActivateBench();
        SetStartElapsed(900);
        CloseBench();
        BenchMarkPage.Poll();
        Need(Of("bench-event").Count == 0 && Of("bench-route").Count == 0 && Of("tolk-receive").Count == 0,
             "关页前没有第二拍，不能迟报");
    }

    static void Case27()
    {
        var m = Prepare();
        var expected = new List<string>();
        for (int i = 0; i <= 3; i++)
        {
            if (i > 0) Restart();
            var fps = (60 + i).ToString();
            FillSimple(m, fps);
            BenchMarkPage.Poll();
            Need(Of("bench-event").Count == i, "重载首拍只应发现页面");
            PollAt(2000, 2000);
            WireLikeModMain();
            PollAt(4000, 2000);
            expected.Add(ExpectedSimple(fps));
            NeedTexts("bench-event", expected.ToArray());
            NeedTexts("bench-route", expected.ToArray());
            NeedTexts("tolk-receive", expected.ToArray());
            Need(PageHandlers().Length == 1 && SubscriptionCount() == 2, "页面监听或结果处理函数重复");
        }
    }

    static void Case28()
    {
        int observed = 0;
        Action<BenchMarkPage.Change> observer = _ => observed++;
        BenchMarkPage.Changed += observer;
        try
        {
            var m = Prepare();
            WireLikeModMain(2);
            Need(PageHandlers().Length == 2, "同轮只应有一个策略监听和一个旁听");
            var old = (Action<BenchMarkPage.Change>)PageHandlers().Single(d => !d.Equals(observer));
            ActivateBench();
            FillSimple(m, "65");
            SetStartElapsed(2000);
            SetSinceLastProbe(2000);
            UnloadLikeCurrent();
            BenchMarkAnnouncer.Stop();
            Need(PageHandlers().Single().Equals(observer), "卸载只应留下旁听");
            PassiveSpeech.Start();
            WireLikeModMain();
            ActivateBench();
            old(BenchMarkPage.Change.Check);
            old(BenchMarkPage.Change.Left);
            Need(Of("bench-event").Count == 0, "迟到旧回调不能发布");
            PollAt(2000, 2000);
            NeedOneTolkResult(ExpectedSimple("65"));
            Need(observed == 3, "旁听应收到两次激活和一次检查");
        }
        finally { BenchMarkPage.Changed -= observer; }
    }

    static void Case29()
    {
        Prepare(true);
        var oldGate = Sim.NewGate();
        var newGate = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == "旧句")
            {
                if (!oldGate.Wait(8000)) throw new TimeoutException();
                return new DirectReply { Result = NvdaDirect.SpeakResult.Failed, ErrorCode = 1717 };
            }
            if (text == "新句" && !newGate.Wait(8000)) throw new TimeoutException();
            return new DirectReply();
        };
        PassiveSpeech.Announce("旧句");
        WaitNoPump(() => Of("direct-enter").Count == 1, 3000, "旧句开口");
        var old = Sim.Worker!;
        PassiveSpeech.Announce("旧队尾");
        Restart();
        UseDirect();
        PassiveSpeech.Announce("新句");
        WaitNoPump(() => Of("direct-enter").Count == 2, 3000, "新句开口");
        oldGate.Set();
        Need(old.Join(3000), "旧工作线程未退出");
        FThreading.PumpAll();
        Need(PassiveSpeech.IsSpeaking && Sim.DirectOn && Of("disable").Count == 0, "旧句影响了新一轮在播状态");
        PassiveSpeech.Start();
        PassiveSpeech.Announce("新队尾");
        newGate.Set();
        WaitOrFail(() => !PassiveSpeech.IsSpeaking, 3000, "新队列念完");
        NeedTexts("direct-enter", "旧句", "新句", "新队尾");
        NeedTexts("tolk-receive");
        Need(Of("probe").Count == 2, "每轮只应创建一份工作线程");
    }

    static void Case30()
    {
        Prepare(true);
        int idle = 0;
        void CountIdle() => idle++;
        PassiveSpeech.OnIdle += CountIdle;
        try
        {
            Sim.DirectHandler = _ => new DirectReply { Result = NvdaDirect.SpeakResult.Failed, ErrorCode = 1717 };
            PassiveSpeech.Announce("旧回退");
            WaitNoPump(() => FThreading.PendingCount == 2, 3000, "旧备用和空闲通知均已投递");
            Restart();
            Need(FThreading.PumpAll() == 2 && idle == 0, "旧空闲通知不能在重启后生效");
            UseTolk();
            PassiveSpeech.Announce("新的备用消息");
            NeedTexts("tolk-receive", "新的备用消息");
        }
        finally { PassiveSpeech.OnIdle -= CountIdle; }
    }

    static void Case31()
    {
        Prepare();
        var sources = Enum.GetValues<SpeechSource>();
        Need(sources.Length == 9, "九种来源清单缺失");
        UnloadLikeCurrent();
        foreach (var source in sources) SpeechRouter.Submit(source, "停止中" + source);
        NeedTexts("tolk-receive");
        PassiveSpeech.Start();
        foreach (var source in sources) SpeechRouter.Submit(source, "新" + source);
        NeedTexts("tolk-receive", sources.Select(s => "新" + s).ToArray());
    }

    static void Case32()
    {
        Prepare(true);
        var oldGate = Sim.NewGate();
        var freshGate = Sim.NewGate();
        Thread? banner = null;
        Sim.DirectHandler = text =>
        {
            if (text == "旧横幅") { banner = Thread.CurrentThread; if (!oldGate.Wait(8000)) throw new TimeoutException(); }
            if (text == "新横幅" && !freshGate.Wait(8000)) throw new TimeoutException();
            return new DirectReply();
        };
        BannerHold.SpeakBanner("旧横幅");
        WaitNoPump(() => banner != null, 3000, "旧横幅开口");
        PassiveSpeech.Announce("旧排队");
        Restart();
        UseDirect();
        BannerHold.SpeakBanner("新横幅");
        WaitNoPump(() => Of("direct-enter").Count == 2, 3000, "新横幅开口");
        PassiveSpeech.Announce("新排队");
        oldGate.Set();
        Need(banner!.Join(3000), "旧横幅线程未结束");
        Need(PassiveQueue().SequenceEqual(new[] { "新排队" }) && Of("tolk-hold-end").Count == 0, "旧横幅误放行或新旧队列混合");
        freshGate.Set();
        WaitOrFail(() => Of("direct-result").Count == 3 && !PassiveSpeech.IsSpeaking, 3000, "新横幅放行");
        NeedTexts("direct-enter", "旧横幅", "新横幅", "新排队");
        NeedTexts("tolk-receive");
    }

    static void Case33()
    {
        var m = Prepare(true);
        PassiveSpeech.SetBannerHold(true);
        PassiveSpeech.Announce("保留消息");
        UnwireModule();
        BenchMarkAnnouncer.Stop();
        FillSimple(m, "70");
        ActivateBench();
        BenchMarkPage.Poll();
        Need(PageHandlers().Length == 0 && SubscriptionCount() == 1, "单模块停止应退订并保留旁听");
        WireLikeModMain();
        BenchMarkPage.Poll();
        PollAt(2000, 2000);
        Need(PassiveQueue().SequenceEqual(new[] { "保留消息", ExpectedSimple("70") }), "单模块重启误清共享队列");
        PassiveSpeech.SetBannerHold(false);
        WaitOrFail(() => !PassiveSpeech.IsSpeaking, 3000, "同轮队列念完");
        NeedTexts("direct-enter", "保留消息", ExpectedSimple("70"));
    }
}
