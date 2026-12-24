using System.Collections;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using WkAccess.A11y;
using WkAccess.BM.UI;
using WkAccess.A11y.PopupProbe;

namespace WkAccess.A11y;

public static partial class Program
{
    sealed class ProgressEnv
    {
        public GSUIBiProp<int> Xp { get; init; } = new();
        public GSUIBiProp<int> Lv { get; init; } = new();
        public GSUIBiProp<int> Tp { get; init; } = new();
    }

    sealed class DemoText : UTextBlock
    {
        public ESlateVisibility Mode = ESlateVisibility.Visible;
        public bool Valid = true;
        public UPanelWidget? Parent;
        public int Reads;
        public bool VisibilityError;
        public override string? GetText() { Reads++; return base.GetText(); }
        public override UPanelWidget? GetParent() => Parent;
        public override ESlateVisibility GetVisibility() => VisibilityError ? throw new Exception() : Mode;
        public override bool IsValidLowLevel() => Valid;
    }

    sealed class DemoPage : GSUIPage
    {
        public string? TxtTitle;
        public string? TxtContent;
        public string? TxtGuide;
        public string? TxtName;
        public string? TxtType;
        public UTextBlock? TxtInputGuide;
    }

    class NewGamePlusBase : GSUIPage
    {
        private readonly string TxtTitle = "再入轮回";
        private readonly string TxtGuide = "进入下一轮";
        private readonly UTextBlock TxtInputGuide = new DemoText
        {
            Text = "上次按键",
            Mode = ESlateVisibility.Collapsed,
        };
    }

    sealed class UINewGamePlusGuide : NewGamePlusBase
    {
    }

    sealed class DropSpecialView
    {
        public string? TxtName = "名字名字";
        public object? TxtType = "类型";
        public object? TxtDetail = "上次说明";
        public int CurItemID;
        public int CurItemNum;
    }

    sealed class UIDropSpecial : GSUIPage
    {
        public DropSpecialView DropSpecial = new();
        public List<object> SpecialItemList = new();
    }

    sealed class UIGuideNormal : GSUIPage
    {
        public UUserWidget? GuideItemRef;
        public object? GuideItemDic;
    }

    sealed class TreePanel : UPanelWidget
    {
        public ESlateVisibility Mode;
        public override ESlateVisibility GetVisibility() => Mode;
        public List<UWidget> Children = new();
        public override int GetChildrenCount() => Children.Count;
        public override UWidget? GetChildAt(int index)
            => index >= 0 && index < Children.Count ? Children[index] : null;
    }

    sealed class TreeUserWidget : UUserWidget
    {
        public ESlateVisibility Mode;
        public override ESlateVisibility GetVisibility() => Mode;
    }

    sealed class DropWidget : UWidget
    {
        public string? ShowState = "Min";
        public bool IsShow;
        public string? TxtName;
        public string? TxtNum;
        public float AllIncreaseNum;
        public int CurItemID;
        public bool Valid = true;
        public override bool IsValidLowLevel() => Valid;
    }

    sealed class DropDataStore
    {
        public GSUIBiProp<DSDropMain.ASetDropItem> DropItemData = new();
        public GSUIBiProp<EDropSpecialTipsType> SpecialTips = new();
    }

    sealed class MDropMainPage : GSUIPage
    {
        public string? TxtTitle;
        public string? TxtContent;
        public DropDataStore? DropMainData = new();
        public List<DropWidget> DropItemList = new();
        public object? DropMiddleItem;
        public object? SpiritItem;
    }

    sealed class UIAward : GSUIPage
    {
        public string? TxtTitle;
        public string? TxtContent;
        public List<DropWidget> DropItemList = new();
        public object? DropMiddleItem;
        public object? SpiritItem;
        public List<object> ItemList = new();
        public object? AwardData;
    }

    sealed class AnimShowBlockPage : GSUIPage
    {
        public string? TxtTitle;
        public string? TxtContent;
    }

    sealed class UnrelatedPage : GSUIPage
    {
        public string? TxtTitle;
        public string? TxtContent;
    }

    const BindingFlags StaticAny = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    static ProgressEnv? _env;
    static int _setupGameQueued;
    static int _setupGameExecuted;
    static Action<string>? _popupObserver;
    static Action<string>? _popupBystander;
    static Action<string>? _dropObserver;

    static GSUIBiProp<int> NewProp(int value) => new() { Value = value };

    static ProgressEnv CreatePlayer(int xp = 100, int level = 10, int talent = 3)
    {
        var env = new ProgressEnv
        {
            Xp = NewProp(xp),
            Lv = NewProp(level),
            Tp = NewProp(talent),
        };
        _env = env;
        GSG.GamePlayer = new GamePlayerStub
        {
            Base = new RoleBaseStub { LevelBind = env.Lv },
            Actor = new ActorRootStub
            {
                Progress = new ActorProgressStub
                {
                    XpBind = env.Xp,
                    TalenPointBind = env.Tp,
                }
            }
        };
        return env;
    }

    static bool CanUseMigratedApi()
    {
        bool hasSource = Enum.GetNames(typeof(SpeechSource)).Contains("GeneralPopup", StringComparer.Ordinal);
        bool hasEvent = typeof(PopupSpeaker).GetEvent("OnPopupAnnounce", StaticAny) != null;
        return hasSource && hasEvent && ModMainPopupSnippet.Available_GeneralPopup;
    }

    static EventInfo? PopupEventInfo()
        => typeof(PopupSpeaker).GetEvent("OnPopupAnnounce", StaticAny);

    static void AttachPopupObservers(bool withBystander = false)
    {
        if (_mode != RunMode.Migrated) return;
        var ev = PopupEventInfo() ?? throw new InvalidOperationException("migrated 模式找不到 PopupSpeaker.OnPopupAnnounce。");
        _popupObserver = text => Sim.Record("popup-event", text: text, channel: "PopupEvent", result: "published");
        ev.AddEventHandler(null, _popupObserver);
        if (withBystander)
        {
            _popupBystander = text => Sim.Record("popup-bystander", text: text, channel: "PopupEvent", result: "published");
            ev.AddEventHandler(null, _popupBystander);
        }
    }

    static void RemovePopupObservers()
    {
        var ev = PopupEventInfo();
        if (ev != null)
        {
            if (_popupObserver != null) ev.RemoveEventHandler(null, _popupObserver);
            if (_popupBystander != null) ev.RemoveEventHandler(null, _popupBystander);
        }
        _popupObserver = null;
        _popupBystander = null;
    }

    static void WirePopupModule(int times = 1)
    {
        if (_mode != RunMode.Migrated) return;
        if (!ModMainPopupSnippet.Available_GeneralPopup)
            throw new InvalidOperationException("migrated 模式应有可执行的 ModMain 通用弹窗接线片段。");
        for (int i = 0; i < times; i++)
        {
            Sim.Record("modmain-wire", channel: "ModMain", detail: $"执行提取的 Init 通用弹窗接线 第 {i + 1} 遍");
            ModMainPopupSnippet.InitGeneralPopup();
        }
    }

    static void UnwirePopupModule(int times = 1)
    {
        if (_mode != RunMode.Migrated || !ModMainPopupSnippet.Available_GeneralPopup) return;
        for (int i = 0; i < times; i++)
        {
            Sim.Record("modmain-unwire", channel: "ModMain", detail: $"执行提取的 DeInit 通用弹窗退订 第 {i + 1} 遍");
            ModMainPopupSnippet.DeInitGeneralPopup();
        }
    }

    static void WireGuideModule(int times = 1)
    {
        if (!ModMainPopupSnippet.Available_GuidePopbox)
            throw new InvalidOperationException("找不到 ModMain 引导弹窗接线片段。");
        for (int i = 0; i < times; i++) ModMainPopupSnippet.InitGuidePopbox();
    }

    static void UnwireGuideModule()
    {
        if (ModMainPopupSnippet.Available_GuidePopbox) ModMainPopupSnippet.DeInitGuidePopbox();
    }

    static void WireDropModule(int times = 1)
    {
        if (!ModMainPopupSnippet.Available_Drop)
            throw new InvalidOperationException("找不到 ModMain 掉落接线片段。");
        for (int i = 0; i < times; i++) ModMainPopupSnippet.InitDrop();
    }

    static void UnwireDropModule()
    {
        if (ModMainPopupSnippet.Available_Drop) ModMainPopupSnippet.DeInitDrop();
    }

    static void WireProgressModule(int times = 1)
    {
        if (!ModMainPopupSnippet.Available_Progress)
            throw new InvalidOperationException("找不到 ModMain 进度奖励接线片段。");
        for (int i = 0; i < times; i++) ModMainPopupSnippet.InitProgress();
    }

    static void UnwireProgressModule()
    {
        if (ModMainPopupSnippet.Available_Progress) ModMainPopupSnippet.DeInitProgress();
    }

    static void AttachDropObserver()
    {
        var ev = typeof(PopupSpeaker).GetEvent("OnDropAnnounce", StaticAny)
                 ?? throw new InvalidOperationException("找不到 PopupSpeaker.OnDropAnnounce。");
        _dropObserver = text => Sim.Record("drop-publish", text: text, channel: "DropEvent", result: "published");
        ev.AddEventHandler(null, _dropObserver);
    }

    static void RemoveDropObserver()
    {
        var ev = typeof(PopupSpeaker).GetEvent("OnDropAnnounce", StaticAny);
        if (ev != null && _dropObserver != null) ev.RemoveEventHandler(null, _dropObserver);
        _dropObserver = null;
    }
    static void SetupBasic(
        bool withPopupModule = true,
        bool withBystander = false,
        bool attachPopupObserver = true,
        bool withDropModule = false,
        bool withGuideModule = false,
        bool withProgressModule = false,
        bool start = true,
        bool createPlayer = true,
        bool inGame = true)
    {
        GSG.UIMgr = new UIManager();
        GSG.GamePlayer = null;
        _env = null;
        GameState.IsInGame = inGame;
        CommTipsSpeaker.ResetForTest();
        WidgetTreeDumper.ResetForTest();
        if (_mode == RunMode.Migrated)
        {
            if (attachPopupObserver) AttachPopupObservers(withBystander);
            if (withPopupModule) WirePopupModule();
        }
        AttachDropObserver();
        if (withGuideModule) WireGuideModule();
        if (withDropModule) WireDropModule();
        if (withProgressModule) WireProgressModule();
        if (createPlayer) CreatePlayer();
        if (start)
        {
            PopupSpeaker.Start();
            FThreading.PumpAll();
        }
        _setupGameQueued = Of("game-queued").Count;
        _setupGameExecuted = Of("game-executed").Count;
        RecordSnapshot($"SetupBasic 启动订阅队列基线：game-queued={_setupGameQueued}，game-executed={_setupGameExecuted}");
    }

    static void ShowActivated(GSUIPage page, EnPageID id)
    {
        page.PageID = (int)id;
        GSG.UIMgr!.Show(page);
        PopupSpeaker.NotifyPageActivated(id);
    }

    static void Input(string detail) => Sim.Record("input", channel: "Game", detail: detail);
    static void RecordSnapshot(string detail) => Sim.Record("snapshot", channel: "Probe", detail: detail);

    static void FireXp(int reason, int before, int after) => FireProp(_env!.Xp, "Xp", reason, before, after);
    static void FireLevel(int reason, int before, int after) => FireProp(_env!.Lv, "Level", reason, before, after);
    static void FireTalent(int reason, int before, int after) => FireProp(_env!.Tp, "Talent", reason, before, after);

    static void FireProp(GSUIBiProp<int> prop, string name, int reason, int before, int after)
    {
        Sim.Record("input", channel: "Game", detail: $"{name} reason={reason} {before}->{after}");
        prop.FireWithReason(reason, before, after);
    }

    static void UseTolk()
    {
        Sim.NvdaAvailable = false;
        Sim.DirectOn = false;
    }

    static void SetDirectAvailable()
    {
        Sim.NvdaAvailable = true;
        PassiveSpeech.EnsureDirectProbe();
        WaitOrFail(() => Sim.DirectOn && Of("probe-result").Any(e => e.Result == "on"), 3000, "NVDA 直连探测通过");
    }

    static int ConstValue(string field)
        => (int)typeof(PopupSpeaker).GetField(field, StaticAny)!.GetRawConstantValue()!;

    static string ConstString(string field)
        => (string)typeof(PopupSpeaker).GetField(field, StaticAny)!.GetRawConstantValue()!;

    static object? StaticFieldValue(string field)
        => typeof(PopupSpeaker).GetField(field, StaticAny)?.GetValue(null);

    static bool ReadRunning() => StaticFieldValue("_running") is bool b && b;

    static bool IsSlotOwnerByReflection()
        => (bool)(typeof(PopupSpeaker).GetMethod("IsSlotOwner", StaticAny)?.Invoke(null, null) ?? false);

    static List<string> PassiveQueue()
    {
        var field = typeof(PassiveSpeech).GetField("_queue", StaticAny)!;
        var sync = typeof(PassiveSpeech).GetField("_lock", StaticAny)!.GetValue(null)!;
        lock (sync)
        {
            var raw = (IEnumerable)field.GetValue(null)!;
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
            return result;
        }
    }

    static void WaitQueueContains(string text, string what)
        => WaitOrFail(() => PassiveQueue().Contains(text), 5000, what);

    static void WaitQueueEmpty(string what)
        => WaitOrFail(() => PassiveQueue().Count == 0, 5000, what);

    static void WaitNoPump(Func<bool> condition, int timeoutMs, string what)
    {
        if (!SpinWait.SpinUntil(condition, timeoutMs))
            throw new CaseFailure($"等待超时（{timeoutMs}ms，未执行游戏线程队列）：{what}");
    }

    static void PumpFor(int ms)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            FThreading.PumpAll();
            Thread.Sleep(10);
        }
    }

    /// <summary>正常执行游戏线程队列，并等到连续安静窗口，查有没有额外提交。</summary>
    static void PumpUntilQuiet(int quietMs = 200, int maxMs = 4000)
    {
        var sw = Stopwatch.StartNew();
        int lastCount = Sim.Snapshot().Count;
        int quietStart = 0;
        while (sw.ElapsedMilliseconds < maxMs)
        {
            FThreading.PumpAll();
            Thread.Sleep(5);
            int now = Sim.Snapshot().Count;
            if (now != lastCount)
            {
                lastCount = now;
                quietStart = (int)sw.ElapsedMilliseconds;
            }
            else if ((int)sw.ElapsedMilliseconds - quietStart >= quietMs)
            {
                FThreading.PumpAll();
                return;
            }
        }
        FThreading.PumpAll();
    }

    static string[] DeliveryTexts()
        => Sim.Snapshot()
            .Where(e => ((e.Kind == "direct-result" && e.Result == "Marked") || e.Kind == "tolk-receive") && e.Text.Length > 0)
            .OrderBy(e => e.Seq)
            .Select(e => e.Text)
            .ToArray();

    static string[] DeliveryDetails()
        => Sim.Snapshot()
            .Where(e => ((e.Kind == "direct-result" && e.Result == "Marked") || e.Kind == "tolk-receive") && e.Text.Length > 0)
            .OrderBy(e => e.Seq)
            .Select(e => e.Kind == "tolk-receive"
                ? $"Tolk:{e.Text}[interrupt={e.Interrupt}]"
                : $"Direct:{e.Text}[Marked]")
            .ToArray();

    static string[] RouteDetails()
        => Of("popup-route").OrderBy(e => e.Seq).Select(e => $"source={e.Result} text={e.Text}").ToArray();

    static string[] RouteSources()
        => Of("popup-route").OrderBy(e => e.Seq).Select(e => e.Result).ToArray();

    static string[] Timeline()
        => Sim.Snapshot()
            .Where(e => e.Kind is "input" or "snapshot" or "popup-event" or "popup-bystander" or "history-call" or "history-add"
                        or "popup-route" or "direct-enter" or "direct-result" or "tolk-receive" or "tolk-held" or "tolk-suppressed"
                        or "game-queued" or "game-executed" or "modmain-wire" or "modmain-unwire" or "drop-publish"
                        or "commtips-query" or "unload")
            .OrderBy(e => e.Seq)
            .Select(e =>
            {
                var text = e.Text.Length > 0 ? $" text={e.Text}" : "";
                var detail = e.Detail.Length > 0 ? $" detail={e.Detail}" : "";
                var result = e.Result.Length > 0 ? $" result={e.Result}" : "";
                return $"{e.Seq}@{e.AtMs}ms {e.Kind}{text}{result}{detail}";
            })
            .ToArray();

    static void UnloadSequence()
    {
        Sim.Record("unload", channel: "ModMain",
                   detail: "组合停收模拟：PassiveSpeech.BeginStop→通用弹窗退订→BannerHold.Stop→PopupSpeaker.Stop→PassiveSpeech.Stop");
        PassiveSpeech.BeginStop();
        UnwirePopupModule();
        BannerHold.Stop();
        PopupSpeaker.Stop();
        PassiveSpeech.Stop();
    }

    static void CleanupCase()
    {
        try { Sim.ReleaseAllGates(); } catch { }
        try { RemovePopupObservers(); } catch { }
        try { RemoveDropObserver(); } catch { }
        try { UnwirePopupModule(); } catch { }
        try { UnwireGuideModule(); } catch { }
        try { UnwireDropModule(); } catch { }
        try { UnwireProgressModule(); } catch { }
        try { PopupSpeaker.Stop(); } catch { }
        try { GuideTipSpeaker.Stop(); } catch { }
        try { AchievementAnnouncer.Stop(); } catch { }
        try { ConfirmSpeaker.Stop(); } catch { }
        try { GuidePopboxSpeaker.Stop(); } catch { }
        try { BannerHold.Stop(); } catch { }
        try { PassiveSpeech.Stop(); } catch { }
        try { FThreading.PumpAll(); } catch { }
        try { GSG.UIMgr?.Clear(); } catch { }
        try { WidgetTreeDumper.ResetForTest(); } catch { }
        try { CommTipsSpeaker.ResetForTest(); } catch { }
        try { GameDBRuntime.ResetForTest(); } catch { }
        try { WkAccess.BM.UI.B1WidgetResolvers.ResetForTest(); } catch { }
        try { WkUtils.ControlledPawn = null; } catch { }
        try { BGU_DataUtil.Container = null; } catch { }
        _env = null;
        _popupObserver = null;
        _popupBystander = null;
        _dropObserver = null;
    }
}
