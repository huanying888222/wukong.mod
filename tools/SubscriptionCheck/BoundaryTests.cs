global using b1;
global using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using WkAccess.A11y;
using WkAccess.BM.UI;
using static TestBoundary;

internal static class TestBoundary
{
    public static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    public static void Posted(int count) =>
        Require(FThreading.WaitForEnqueued(count, 4000), "等待游戏线程入队超时");
}

internal static class DetailGate
{
    internal static readonly ManualResetEventSlim Waiting = new(), Resume = new();
    internal static Task? Work;
    internal static void Start(Func<Task> body) => Work = Task.Run(body);
    internal static async Task Delay(int ms)
    {
        Require(ms == 500, "详情等待变更");
        Waiting.Set();
        Require(Resume.Wait(4000), "未放行详情");
        await Task.Delay(ms);
    }
}

public class GSUIPage { }
namespace WkAccess.A11yMod.Patches
{
    public static class GSUIPagePropWatch
    {
        public static GSUIPage FindPage(int id) => new();
    }
}
namespace WkAccess.A11y
{
    public static class ReflectCache
    {
        public static object FieldValue(object page, string key, bool flatten) => new();
        public static object BiPropValue(object prop) => new[] { NoticeTests.Value };
    }
}

internal static class NoticeTests
{
    internal static string Value = "ArchiveMark";

    internal static void Run()
    {
        FThreading.Reset();
        Recorder.Clear();
        void Open() => LoginNoticeAnnouncer.NotifyPageActivated(EnPageID.LoginNotice);
        LoginNoticeAnnouncer.Start();
        Open();
        Posted(1);
        LoginNoticeAnnouncer.Stop();
        LoginNoticeAnnouncer.Stop();
        LoginNoticeAnnouncer.Start();
        Open();
        LoginNoticeAnnouncer.Start();
        Open();
        FThreading.DrainOne();
        Require(Recorder.Speeches().Length == 0, "旧公告读到新页面");
        Posted(2);
        FThreading.DrainOne();
        Require(Recorder.Speeches().Length == 1, "正常公告没有恰好播一次");
        Value = "HealthAdvice";
        Open();
        Posted(3);
        FThreading.DrainOne();
        Require(Recorder.Speeches().Length == 1, "健康提示不应播报");
        LoginNoticeAnnouncer.Stop();

        // 注入一次游戏线程拒绝投递，确认失败任务已释放，再试一次同页通知。
        using var rejected = new ManualResetEventSlim();
        var timer = typeof(LoginNoticeAnnouncer).GetField("_timer", BindingFlags.NonPublic | BindingFlags.Static)!;
        FThreading.BeforePost = () => { rejected.Set(); throw new InvalidOperationException(); };
        try
        {
            LoginNoticeAnnouncer.Start();
            Open();
            Require(rejected.Wait(4000) && SpinWait.SpinUntil(() => timer.GetValue(null) == null, 4000),
                "投递失败后等待标志未释放");
        }
        finally { FThreading.BeforePost = null; }
        Value = "ArchiveMark";
        Open();
        Posted(4);
        FThreading.DrainOne();
        Require(Recorder.Speeches().Length == 2, "拒绝投递后不能重试");
        LoginNoticeAnnouncer.Stop();
    }
}

internal static partial class ShopTests
{
    static event Action<string>? OnAnnounce;
    static bool _active, _tabConfirmed, _inConfirm;
    static int _lastTabIdx, _tabConfirmAt, _confirmItemId, _confirmNum, _lastShopType, _focusedItemId;
    static object? _focusedGoods;
    const int TabSettleMs = 200;
    static Timer? _openTimer;
    static int _openVersion;
    static readonly BindingFlags _flags = BindingFlags.Instance | BindingFlags.Public;
    sealed class Page { public object DataStore = 0; }
    sealed class Manager
    {
        public Page Current = new();
        public Page GetStackTopUIPage() => Current;
    }
    static class GSG { public static Manager UIMgr = new(); }
    static readonly WkAccess.A11yMod.Features.Page.PageShopCellPolicy _cellPolicy = new();
    static void SubscribeProps(Page page) { }
    static void UnsubscribeProps() { }
    static object? ReadActiveGoods(Page page) => null;
    static int? ReadGoodsItemId(object? goods) => null;
    static int ReadGoodsId(object? goods) => 0;
    static int ReadSecTabIdx(object ds) => 0;

    static int ReadOwnNum(object ds) => (int)ds;

    internal static void Run()
    {
        var said = new List<string>();
        OnAnnounce += said.Add;
        foreach (bool reload in new[] { false, true })
        {
            FThreading.Reset();
            said.Clear();
            GSG.UIMgr.Current = new Page { DataStore = 10 };
            TryStart();
            Posted(1);
            Require(!_inConfirm && _confirmItemId == -1 && _confirmNum == -1 && _lastShopType == -1
                && _focusedItemId == -1 && _focusedGoods == null, "商店初始化状态残留");
            if (reload) Stop(); else StopListening();
            GSG.UIMgr.Current = new Page { DataStore = 20 };
            TryStart();
            FThreading.DrainOne();
            Require(said.Count == 0 && !_tabConfirmed, "旧商店抢先确认新页面");
            GSG.UIMgr.Current.DataStore = 30;
            Posted(2);
            FThreading.DrainOne();
            Require(said.Count == 1 && said[0] == "商店，灵蕴30", "新商店稳定值未读一次");
            Stop();
            TryStart();
            Posted(3);
            _tabConfirmed = true;
            FThreading.DrainOne();
            Require(said.Count == 1, "焦点先确认后又重复播报");
            Stop();
        }
    }
}

internal static partial class AttackTests
{
    delegate void Del_UnitInBattle(object actor, string guid, int id, bool force);
    sealed class UObject { }
    sealed class BGS_GSEventCollection
    {
        internal bool Fault;
        internal Del_UnitInBattle? Handlers;
        internal event Del_UnitInBattle Evt_BGS_UnitInBattle
        {
            add { if (Fault) throw new InvalidOperationException(); Handlers += value; }
            remove { Handlers -= value; }
        }
    }
    static class BGS_EventCollectionCS
    {
        internal static BGS_GSEventCollection? Current = new();
        internal static BGS_GSEventCollection? Get(UObject context) => Current;
    }
    static int _hits, _scans;
    static void OnUnitInBattle(object actor, string guid, int id, bool force) => _hits++;
    static BGS_GSEventCollection? _battleEvents;
    static Del_UnitInBattle? _onUnitInBattle;
    static bool _eventDriven;
    static long _lastUnitScanMs;
    static long NowMs; // 与正式模块的单调时钟对应，由回放推进。
    const int UNIT_SCAN_INTERVAL_MS = 3000;
    static class GameState { public static bool IsInGame => true; }
    static void WarmSceneCacheOnce() { }
    static void ResetBattleState() { }
    sealed class AActor { }
    static class WorldEntityScanner
    {
        internal static List<AActor> GetEnemyActors() { _scans++; return new(); }
    }
    static void Scan()
    {
        var scans = _scans;
        NowMs += UNIT_SCAN_INTERVAL_MS - 1;
        RefreshUnitSubs();
        Require(_scans == scans, "战斗扫描在 2999ms 提前触发");
        NowMs++;
        RefreshUnitSubs();
    }

    internal static void Run()
    {
        var ctx = new UObject();
        var a = BGS_EventCollectionCS.Current!;
        SubscribeUnitInBattle(ctx);
        SubscribeUnitInBattle(ctx);
        var old = a.Handlers!;
        Require(old.GetInvocationList().Length == 1, "同对象重复订阅");
        var b = BGS_EventCollectionCS.Current = new() { Fault = true };
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            SubscribeUnitInBattle(ctx);
            Scan();
            Require(a.Handlers == null && b.Handlers == null && !_eventDriven && _scans == attempt,
                "换图重订失败未恢复备用扫描");
        }
        b.Fault = false;
        SubscribeUnitInBattle(ctx);
        Scan();
        old(new(), "old", 1, false);
        b.Handlers!(new(), "new", 2, false);
        Require(_scans == 2 && _eventDriven && _hits == 1, "重试未接管或旧对象仍可触发");
        UnsubscribeUnitInBattle();
        UnsubscribeUnitInBattle();
        Require(!_eventDriven && b.Handlers == null, "停止没有释放战斗事件");
        SubscribeUnitInBattle(ctx);
        BGS_EventCollectionCS.Current = null;
        SubscribeUnitInBattle(ctx);
        Scan();
        Require(_scans == 3 && b.Handlers == null, "事件暂时缺失未恢复扫描");
    }
}
