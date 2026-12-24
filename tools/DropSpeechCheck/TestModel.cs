using System.Reflection;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    sealed class DropWidget : UWidget
    {
        public string? ShowState = "HideComplete";
        public bool IsShow;
        public string? TxtName;
        public string? TxtNum;
        public float AllIncreaseNum;
        public bool Invalid;
        public override bool IsValidLowLevel() => !Invalid;
    }

    // 与游戏类型一致，中件和精魄也有控件生命周期。失效后托管字段可能仍有值。
    class DropRewardWidget : BUI_Widget
    {
        public bool Invalid;
        public override bool IsValidLowLevel() => !Invalid;
    }

    class DropMiddleBase : DropRewardWidget
    {
        public string ShowState = "HideComplete";
    }

    sealed class DropMiddleWidget : DropMiddleBase
    {
        public DropItemData CurItemData = new();
    }

    sealed class DropItemData
    {
        public int id_;
        public int num_;
    }

    sealed class DropSpiritWidget : DropRewardWidget
    {
        public int CurItemID;
        public float AllIncreaseNum;
    }

    sealed class DropDataStore
    {
        public GSUIBiProp<DSDropMain.ASetDropItem> DropItemData = new();
        public GSUIBiProp<EDropSpecialTipsType> SpecialTips = new();
    }

    sealed class DropTestPage : GSUIPage
    {
        public DropDataStore? DropMainData;
        public List<DropWidget> DropItemList = new();
        public object? DropMiddleItem;
        public object? SpiritItem;

        public DropTestPage()
        {
            PageID = (int)EnPageID.MDropMain;
            DropMainData = new DropDataStore();
            DropItemList.Add(new DropWidget());
            DropItemList.Add(new DropWidget());
        }
    }

    sealed class BannerPage : GSUIPage
    {
        public BannerPage(EnPageID id) => PageID = (int)id;
    }

    static DropTestPage? _panel;

    static void CreateDropPanel()
    {
        _panel = new DropTestPage();
        GSG.UIMgr!.Show(_panel);
    }

    static void StartAll()
    {
        // 正常启动接线一次，重复初始化由场景 19 单独覆盖。
        WireLikeModMain();
        PopupSpeaker.Start();
        FThreading.PumpAll();
    }

    static void AddBannerPage(EnPageID id = EnPageID.GuideNormal)
        => GSG.UIMgr!.Show(new BannerPage(id));

    static void RemoveBannerPage(EnPageID id = EnPageID.GuideNormal)
    {
        foreach (var p in GSG.UIMgr!.GetAllShowingPage()!.ToList())
            if (p is BannerPage && p.PageID == (int)id) GSG.UIMgr.Close(p);
    }

    static void SetSmall(int slot, string name, string? num)
    {
        var w = _panel!.DropItemList[slot];
        w.TxtName = name;
        w.TxtNum = num;
        w.ShowState = "Show";
        w.IsShow = true;
    }

    static void HideSmall(int slot)
    {
        var w = _panel!.DropItemList[slot];
        w.ShowState = "HideComplete";
        w.IsShow = false;
    }

    static void HideSmall(int slot, string state)
    {
        var w = _panel!.DropItemList[slot];
        w.ShowState = state;
        w.IsShow = false;
    }

    static void SetSmallState(int slot, string? state, bool isShow)
    {
        var w = _panel!.DropItemList[slot];
        w.ShowState = state;
        w.IsShow = isShow;
    }

    static void SetSmallInvalid(int slot, bool invalid)
    {
        _panel!.DropItemList[slot].Invalid = invalid;
    }

    static void ClearSmallSlot(int slot)
    {
        _panel!.DropItemList[slot] = null!;
    }

    static void ReplaceSmallSlot(int slot, string name, string? num, string state, bool isShow, bool invalid = false)
    {
        _panel!.DropItemList[slot] = new DropWidget
        {
            ShowState = state,
            IsShow = isShow,
            TxtName = name,
            TxtNum = num,
            Invalid = invalid,
        };
    }

    static void SetMiddle(string name, int num, int id = 1001)
    {
        BagItemTracker.ItemNames[id] = name;
        _panel!.DropMiddleItem = new DropMiddleWidget
        {
            ShowState = "Show",
            CurItemData = new DropItemData { id_ = id, num_ = num },
        };
    }

    static void SetMiddleState(string? state)
    {
        if (_panel!.DropMiddleItem is DropMiddleWidget mid) mid.ShowState = state!;
        else throw new InvalidOperationException("当前没有可设置状态的中件替身。");
    }

    static void SetMiddleUnreadable()
    {
        // 对象存在，但没有 ShowState 字段：等价于状态读取失败/未知，不能当成已经退场。
        _panel!.DropMiddleItem = new BUI_Widget();
    }

    static void SetSpirit(string name, int num, int id = 2001)
    {
        BagItemTracker.ItemNames[id] = name;
        _panel!.SpiritItem = new DropSpiritWidget { CurItemID = id, AllIncreaseNum = num };
    }

    static void SetSpiritId(int id)
    {
        if (_panel!.SpiritItem is DropSpiritWidget sp) sp.CurItemID = id;
        else throw new InvalidOperationException("当前没有可设置 ID 的精魄替身。");
    }

    static void SetSpiritUnreadable()
    {
        // 对象存在，但没有 CurItemID 字段：ReadIntField 会返回 0，必须与明确读到 0 区分。
        _panel!.SpiritItem = new BUI_Widget();
    }

    static void TriggerByWidget()
    {
        Sim.Record("panel-input", channel: "Panel", detail: "部件写完内容");
        PopupSpeaker.NotifyDropItemContentWritten();
    }

    static void TriggerByProp()
    {
        Sim.Record("panel-input", channel: "Panel", detail: "面板数据属性变化");
        _panel!.DropMainData!.DropItemData.Fire(null!, new DSDropMain.ASetDropItem());
    }

    static void TriggerByWindow()
    {
        Sim.Record("panel-input", channel: "Panel", detail: "页面激活窗口");
        PopupSpeaker.NotifyPageActivated(EnPageID.MDropMain);
    }

    static void MakeDirectAvailable()
    {
        Sim.NvdaAvailable = true;
        PassiveSpeech.EnsureDirectProbe();
        WaitOrFail(() => Sim.DirectOn && Of("probe-result").Any(e => e.Result == "on"), 3000, "NVDA 直连探测通过");
    }

    static void UnloadAll()
    {
        PassiveSpeech.BeginStop();
        UnwireLikeModMain();
        BannerHold.Stop();
        PopupSpeaker.Stop();      // 等价于 SceneMonitor.Stop() 里的弹窗停播
        PassiveSpeech.Stop();
    }

    static void DetachDropPage()
    {
        GSG.UIMgr!.Close(_panel!);
        var f = typeof(PopupSpeaker).GetField("_dropPage", BindingFlags.NonPublic | BindingFlags.Static)!;
        f.SetValue(null, null);   // 只清页面实例缓存，模拟页面不在显示列表；不触碰防重键。
    }

    static void ReattachDropPage()
    {
        GSG.UIMgr!.Show(_panel!);
    }

    static int PendingDropCount()
    {
        var f = typeof(PopupSpeaker).GetField("_pendingDropSpeech", BindingFlags.NonPublic | BindingFlags.Static)!;
        return ((List<string>)f.GetValue(null)!).Count;
    }

    static int PassiveQueueCount()
    {
        return PassiveQueueSnapshot().Length;
    }

    static string[] PassiveQueueSnapshot()
    {
        var field = typeof(PassiveSpeech).GetField("_queue", BindingFlags.NonPublic | BindingFlags.Static)!;
        var sync = typeof(PassiveSpeech).GetField("_lock", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        lock (sync)
        {
            var raw = (System.Collections.IEnumerable)field.GetValue(null)!;
            var result = new List<string>();
            foreach (var item in raw)
            {
                if (item == null) throw new CaseFailure("被动队列出现空项");
                if (item is string plain) { result.Add(plain); continue; }
                var textField = item.GetType().GetField("Text", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (textField == null || textField.FieldType != typeof(string))
                    throw new CaseFailure("未知的被动队列元素结构：" + item.GetType().FullName);
                result.Add((string)(textField.GetValue(item) ?? ""));
            }
            return result.ToArray();
        }
    }

    static string AnnouncedKeysSnapshot()
    {
        var f = typeof(PopupSpeaker).GetField("_announcedDropKeys", BindingFlags.NonPublic | BindingFlags.Static)!;
        return string.Join(",", (HashSet<string>)f.GetValue(null)!);
    }

    static bool DropTimerExists(string field)
        => typeof(PopupSpeaker).GetField(field, BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) != null;

    static int ConstValue(string field)
        => (int)typeof(PopupSpeaker).GetField(field, BindingFlags.NonPublic | BindingFlags.Static)!
            .GetRawConstantValue()!;

    static void CheckSubmittedOnce()
    {
        Need(HistoryCallCount() == 1, $"整批应只提交一次，实际复查 Add 调用 {HistoryCallCount()} 次");
        if (_mode == RunMode.Migrated)
            Need(DropPublishCount() == 1, $"掉落事件应只发布一次，实际 {DropPublishCount()} 次");
    }

    static void WaitDelivered(int count, bool direct, string what)
    {
        WaitOrFail(() => HistoryCallCount() == count &&
                         (direct ? Of("direct-enter").Count == count : Of("tolk-receive").Count == count),
            5000, what);
        PumpFor(150);
    }

    static void CheckBatches(string[] expected, bool direct)
    {
        var history = Of("history-call").Select(e => e.Text).ToArray();
        Need(history.SequenceEqual(expected),
            $"复查 Add 文本或次数不符：预期 [{string.Join(" | ", expected)}]，实际 [{string.Join(" | ", history)}]");
        if (_mode == RunMode.Migrated)
        {
            var published = Of("drop-publish").Select(e => e.Text).ToArray();
            Need(published.SequenceEqual(expected),
                $"掉落事件文本或次数不符：预期 [{string.Join(" | ", expected)}]，实际 [{string.Join(" | ", published)}]");
        }
        if (direct)
        {
            var entered = Of("direct-enter").Select(e => e.Text).ToArray();
            Need(entered.SequenceEqual(expected),
                $"直连文本或次数不符：预期 [{string.Join(" | ", expected)}]，实际 [{string.Join(" | ", entered)}]");
            Need(Of("direct-result").Count == expected.Length, "直连完成次数应与整批次数一致");
            Need(Of("tolk-receive").Count == 0, "直连正常时不得再走备用通道");
        }
        else
        {
            var tolk = Of("tolk-receive");
            Need(tolk.Select(e => e.Text).SequenceEqual(expected),
                $"Tolk 文本或次数不符：预期 [{string.Join(" | ", expected)}]，实际 [{string.Join(" | ", tolk.Select(e => e.Text))}]");
            Need(tolk.All(e => e.Interrupt), "Tolk 每批首句应允许打断");
            Need(Of("direct-enter").Count == 0, "备用通道场景不得再走直连");
        }
    }

    static void CheckNoSpeech()
    {
        Need(Of("direct-enter").Count == 0, "不得进入直连");
        Need(Of("tolk-receive").Count == 0, "不得交给 Tolk 出声");
    }
}
