using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    // 反射订阅路径查找的是公开的委托字段。使用引用类型实参以匹配正式回调。
    sealed class AwardProp<T>
    {
        public GSUIBiProp<T>.ValueChangedHandler? OnValueChanged = null;
        public int Count => OnValueChanged?.GetInvocationList().Length ?? 0;
    }

    sealed class AwardStore
    {
        public AwardProp<object> AwardList = new();
    }

    static void LoseOwnership()
    {
        AppDomain.CurrentDomain.SetData(ConstString("SlotInstance"), new object());
        Need(ReadRunning() && !IsSlotOwnerByReflection(), "应仍在运行，但已失去槽位");
    }

    static void NeedSilentPopup()
    {
        NeedHistory(0, 0);
        NeedDeliveries();
        NeedPopupEvents();
        NeedRoutes();
        NeedNoDirect();
        NeedTolkReceives();
        Need(Of("tolk-held").Count == 0 && Of("tolk-suppressed").Count == 0
            && Of("drop-publish").Count == 0 && PassiveQueue().Count == 0, "旧任务不应触发掉落、暂存、静音或排队");
    }

    static void NeedCurrentPopup(string text)
    {
        NeedHistory(1, 1);
        NeedDeliveries(text);
        NeedPopupEvents(text);
        NeedRoutes(("GeneralPopup", text));
        NeedTolkReceives(text);
        NeedFirstHistoryBeforeDelivery();
    }

    static void CheckPageOwner(int id)
    {
        UseTolk();
        SetupBasic();
        var mgr = GSG.UIMgr!;
        var player = CreatePlayer();
        var store = new AwardStore();
        var award = new UIAward { PageID = (int)EnPageID.Award, AwardData = store, TxtContent = "新奖励" };
        var simple = new DemoPage { PageID = (int)EnPageID.SimpleTips, TxtContent = "新消息" };
        mgr.Show(id is 2102 or 2110 ? award : simple);
        if (id == 2110)
        {
            Input("当前实例两次收到同一42号页晚显示，随后停止");
            Expect("只有一次订阅和播报，停止后订阅为零");
            PopupSpeaker.NotifyPageLateShown(award);
            PopupSpeaker.NotifyPageLateShown(award);
            NeedCurrentPopup("新奖励");
            Need(store.AwardList.Count == 1, "合法晚显示应只订一次奖励列表");
            PopupSpeaker.Stop();
            Need(store.AwardList.Count == 0, "停止后应退订奖励列表");
            RecordSnapshot("奖励列表订阅 0→1→0");
            return;
        }
        Input($"接管后触发 {id}，50号普通页或42号奖励页有可读正文，已换玩家");
        Expect("不读页、不更新最近页、不开窗、不订阅、不复查、不提交");
        LoseOwnership();
        int reads = mgr.PageReads;
        if (id == 2101) PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);
        if (id == 2102) PopupSpeaker.NotifyPageLateShown(award);
        if (id == 2103) PopupSpeaker.NotifyPageContentReady();
        RecordSnapshot($"读页增量={mgr.PageReads - reads}，开窗={StaticFieldValue("_windowTimer") != null}，奖励订阅={store.AwardList.Count}，新玩家经验订阅={player.Xp.SubscriberCount}");
        NeedSilentPopup();
        Need(mgr.PageReads == reads && StaticFieldValue("_lastActivatedId") == null
             && StaticFieldValue("_lastRealPopupId") == null && StaticFieldValue("_windowTimer") == null,
             "旧实例读页、改变最近页面或开了窗口");
        Need(store.AwardList.Count == 0 && player.Xp.SubscriberCount == 0, "旧实例不应新增订阅");
    }

    static Action TakeJob(string caller)
    {
        WaitNoPump(() => FThreading.PendingCount > 0, 3000, caller + " 入队");
        var job = FThreading.TakeOne();
        return () =>
        {
            int executed = Of("game-executed").Count;
            job();
            var events = Of("game-executed");
            Need(events.Count == executed + 1 && events[^1].Detail == caller, "必须执行原任务 " + caller);
        };
    }

    static void CheckWindowRestart(int id)
    {
        UseTolk();
        SetupBasic();
        Input($"空页开窗，扣住 OnWindowTick，{id} 切换生命周期，放出原任务");
        Expect("旧委托不能读页或出声。启动后只有本轮合法入口能读同一条文字一次");
        var page = new DemoPage();
        ShowActivated(page, EnPageID.SimpleTips);
        var oldTimer = StaticFieldValue("_windowTimer");
        var old = TakeJob("OnWindowTick");
        NeedSilentPopup();
        if (id != 2106) PopupSpeaker.Stop();
        if (id != 2105)
        {
            PopupSpeaker.Start();
            Need(ReadRunning() && IsSlotOwnerByReflection(), "新一轮应已取回同一实例的槽位");
        }
        if (id == 2107)
        {
            FThreading.PumpAll(); // 页面仍空，处理启动订阅，再开新窗口。
            PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);
            var current = StaticFieldValue("_windowTimer");
            Need(current != null && !ReferenceEquals(oldTimer, current), "重启必须创建新窗口");
            PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);
            Need(ReferenceEquals(current, StaticFieldValue("_windowTimer")), "续窗不应再创建定时器");
        }
        page.TxtContent = "本轮新文字";
        int reads = GSG.UIMgr!.PageReads;
        old();
        RecordSnapshot($"旧窗口任务已执行，读页增量={GSG.UIMgr.PageReads - reads}");
        NeedSilentPopup();
        Need(GSG.UIMgr.PageReads == reads, "旧窗口任务仍在读页");
        if (id != 2107) Need(StaticFieldValue("_windowTimer") == null, "旧窗口仍未释放");
        if (id == 2105) return;
        if (id == 2107) TakeJob("OnWindowTick")();
        else PopupSpeaker.NotifyPageContentReady();
        NeedCurrentPopup("本轮新文字");
        PopupSpeaker.NotifyPageContentReady();
        NeedCurrentPopup("本轮新文字");
    }

    static void CheckDelayedStart(int id)
    {
        UseTolk();
        SetupBasic(start: false);
        Input(id == 2108 ? "启动任务排队后失去归属" : "第一轮启动任务排队，停止再启动，先执行旧任务，再执行新任务");
        Expect("旧任务不得订阅，新任务只订阅一次，停止后清零");
        var player = _env!;
        void CheckSubscriptions(int expected)
        {
            var counts = new[] { player.Xp.SubscriberCount, player.Lv.SubscriberCount, player.Tp.SubscriberCount };
            RecordSnapshot($"经验、等级、灵光点订阅={string.Join("/", counts)}");
            Need(counts.All(c => c == expected), $"启动任务订阅次数异常，预期各 {expected} 次");
        }
        PopupSpeaker.Start();
        var old = TakeJob("Start");
        if (id == 2108) LoseOwnership();
        else { PopupSpeaker.Stop(); PopupSpeaker.Start(); }
        CheckSubscriptions(0);
        old();
        CheckSubscriptions(0);
        if (id == 2109)
        {
            TakeJob("Start")();
            CheckSubscriptions(1);
            PopupSpeaker.Stop();
            CheckSubscriptions(0);
        }
        NeedSilentPopup();
    }
}
