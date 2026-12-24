using System.Diagnostics;
using System.Reflection;
using System.Text;
using WkAccess.A11y;
using WkAccess.BM.UI;
using WkAccess.A11y.ProgressProbe;

namespace WkAccess.A11y;

public static partial class Program
{
    sealed class ProgressEnv
    {
        public GSUIBiProp<int> Xp { get; init; } = new();
        public GSUIBiProp<int> Lv { get; init; } = new();
        public GSUIBiProp<int> Tp { get; init; } = new();
    }

    /// <summary>只模拟掉落面板读取需要的最小控件与数据对象；与正式 PopupSpeaker 的反射字段名一致。</summary>
    sealed class ProgressDropWidget : UWidget
    {
        public string? ShowState = "HideComplete";
        public bool IsShow;
        public string? TxtName;
        public string? TxtNum;
        public float AllIncreaseNum;
        public bool Invalid;
        public override bool IsValidLowLevel() => !Invalid;
    }

    sealed class DropDataStore
    {
        public GSUIBiProp<DSDropMain.ASetDropItem> DropItemData = new();
        public GSUIBiProp<EDropSpecialTipsType> SpecialTips = new();
    }

    sealed class ProgressDropPage : GSUIPage
    {
        public DropDataStore? DropMainData;
        public List<ProgressDropWidget> DropItemList = new();
        public object? DropMiddleItem;
        public object? SpiritItem;

        public ProgressDropPage()
        {
            PageID = (int)EnPageID.MDropMain;
            DropMainData = new DropDataStore();
            DropItemList.Add(new ProgressDropWidget());
        }
    }

    const BindingFlags StaticAny = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    static ProgressEnv? _env;
    static Action<string>? _progressObserver;
    static Action<string>? _progressBystander;
    static Action<string>? _dropObserver;
    static Action<string>? _dropHandler;
    static ProgressDropPage? _dropPage;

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
        bool hasSource = Enum.GetNames(typeof(SpeechSource)).Contains("ProgressReward", StringComparer.Ordinal);
        bool hasEvent = typeof(PopupSpeaker).GetEvent("OnProgressAnnounce", StaticAny) != null;
        return hasSource && hasEvent && ModMainProgressSnippet.Available;
    }

    static EventInfo? ProgressEventInfo()
        => typeof(PopupSpeaker).GetEvent("OnProgressAnnounce", StaticAny);

    static Delegate? ProgressEventDelegate()
        => typeof(PopupSpeaker).GetField("OnProgressAnnounce", StaticAny)?.GetValue(null) as Delegate;

    static int ProgressHandlerSubscriptionCount()
    {
        var del = ProgressEventDelegate();
        if (del == null) return 0;
        // 独立观察者不计入模块处理函数数量。
        return del.GetInvocationList().Count(d => !ReferenceEquals(d, _progressObserver) && !ReferenceEquals(d, _progressBystander));
    }

    static void AttachProgressObservers(bool withBystander = false)
    {
        if (_mode != RunMode.Migrated) return;
        var ev = ProgressEventInfo() ?? throw new InvalidOperationException("migrated 模式找不到 PopupSpeaker.OnProgressAnnounce。");
        _progressObserver = text => Sim.Record("progress-event", text: text, channel: "ProgressEvent", result: "published");
        ev.AddEventHandler(null, _progressObserver);
        if (withBystander)
        {
            _progressBystander = text => Sim.Record("progress-bystander", text: text, channel: "ProgressEvent", result: "published");
            ev.AddEventHandler(null, _progressBystander);
        }
    }

    static void RemoveProgressObservers()
    {
        var ev = ProgressEventInfo();
        if (ev == null) return;
        if (_progressObserver != null) ev.RemoveEventHandler(null, _progressObserver);
        if (_progressBystander != null) ev.RemoveEventHandler(null, _progressBystander);
        _progressObserver = null;
        _progressBystander = null;
    }

    /// <summary>
    /// 执行从 ModMain.cs 原文提取并编译的 Init 接线。times=2 对应同一次模块初始化逻辑执行两遍，
    /// 用来观察先退订是否避免叠加。
    /// </summary>
    static void WireProgressModule(int times = 1)
    {
        if (_mode != RunMode.Migrated) return;
        if (!ModMainProgressSnippet.Available)
            throw new InvalidOperationException("migrated 模式应有可执行的 ModMain 进度接线片段。");
        for (int i = 0; i < times; i++)
        {
            Sim.Record("modmain-wire", channel: "ModMain", detail: $"执行提取的 Init 进度接线 第 {i + 1} 遍");
            ModMainProgressSnippet.Init();
        }
    }

    static void UnwireProgressModule()
    {
        if (_mode != RunMode.Migrated) return;
        if (!ModMainProgressSnippet.Available) return;
        Sim.Record("modmain-unwire", channel: "ModMain", detail: "执行提取的 DeInit 进度退订");
        ModMainProgressSnippet.DeInit();
    }

    static void SetupBasic(
        bool withModule = true,
        bool start = true,
        bool inGame = true,
        bool createPlayer = true,
        int moduleTimes = 1,
        bool withBystander = false)
    {
        GSG.UIMgr = new UIManager();
        GSG.GamePlayer = null;
        _env = null;
        GameState.IsInGame = inGame;
        AttachProgressObservers(withBystander);
        if (createPlayer) CreatePlayer();
        if (withModule) WireProgressModule(moduleTimes);
        if (start)
        {
            PopupSpeaker.Start();
            FThreading.PumpAll();
        }
    }

    static void Input(string detail) => Sim.Record("input", channel: "Game", detail: detail);

    static void FireXp(int reason, int before, int after)
        => FireProp(_env!.Xp, "Xp", reason, before, after);

    static void FireLevel(int reason, int before, int after)
        => FireProp(_env!.Lv, "Level", reason, before, after);

    static void FireTalent(int reason, int before, int after)
        => FireProp(_env!.Tp, "Talent", reason, before, after);

    static void FireProp(GSUIBiProp<int> prop, string name, int reason, int before, int after)
    {
        Sim.Record("input", channel: "Game", detail: $"{name} reason={reason} {before}->{after}");
        prop.FireWithReason(reason, before, after);
    }

    static void AttachDropListeningAndModule()
    {
        var ev = typeof(PopupSpeaker).GetEvent("OnDropAnnounce", StaticAny)
                 ?? throw new InvalidOperationException("找不到 PopupSpeaker.OnDropAnnounce。");
        _dropObserver = text => Sim.Record("drop-publish", text: text, channel: "DropEvent", result: "published");
        _dropHandler = text =>
        {
            Sim.Record("drop-route", text: text, channel: "SpeechRouter", result: "ItemDrop");
            SubmitDropAsItemDrop(text);
        };
        ev.AddEventHandler(null, _dropObserver);
        ev.AddEventHandler(null, _dropHandler);
    }

    static void RemoveDropListening()
    {
        var ev = typeof(PopupSpeaker).GetEvent("OnDropAnnounce", StaticAny);
        if (ev != null)
        {
            if (_dropObserver != null) ev.RemoveEventHandler(null, _dropObserver);
            if (_dropHandler != null) ev.RemoveEventHandler(null, _dropHandler);
        }
        _dropObserver = null;
        _dropHandler = null;
    }

    static void SubmitDropAsItemDrop(string text)
    {
        var source = Enum.Parse(typeof(SpeechSource), "ItemDrop")
                     ?? throw new InvalidOperationException("找不到 SpeechSource.ItemDrop。");
        var submit = typeof(SpeechRouter).GetMethods(BindingFlags.Public | BindingFlags.Static)
                     .SingleOrDefault(m => m.Name == "Submit" && m.GetParameters().Length == 2)
                     ?? throw new InvalidOperationException("找不到 SpeechRouter.Submit。");
        submit.Invoke(null, new[] { source, text });
    }

    static void CreateDropPanel()
    {
        _dropPage = new ProgressDropPage();
        GSG.UIMgr!.Show(_dropPage);
    }

    static void SetDropSmall(int slot, string name, string? num, string state = "Show", bool isShow = true, bool invalid = false)
    {
        if (slot >= _dropPage!.DropItemList.Count)
            _dropPage.DropItemList.Add(new ProgressDropWidget());
        var w = _dropPage.DropItemList[slot];
        w.TxtName = name;
        w.TxtNum = num;
        w.ShowState = state;
        w.IsShow = isShow;
        w.Invalid = invalid;
    }

    static void TriggerDropByWidget()
    {
        Sim.Record("drop-input", channel: "Panel", detail: "模拟面板部件写完内容");
        PopupSpeaker.NotifyDropItemContentWritten();
    }

    static int PendingDropCount()
    {
        var f = typeof(PopupSpeaker).GetField("_pendingDropSpeech", StaticAny)!;
        return ((List<string>)f.GetValue(null)!).Count;
    }

    static string[] AnnouncedDropKeys()
    {
        var f = typeof(PopupSpeaker).GetField("_announcedDropKeys", StaticAny)!;
        return ((HashSet<string>)f.GetValue(null)!).ToArray();
    }

    static void SetDirectAvailable()
    {
        Sim.NvdaAvailable = true;
        PassiveSpeech.EnsureDirectProbe();
        WaitOrFail(() => Sim.DirectOn && Of("probe-result").Any(e => e.Result == "on"), 3000, "NVDA 直连探测通过");
    }

    static void UseTolk()
    {
        Sim.NvdaAvailable = false;
        Sim.DirectOn = false;
    }

    static int ConstValue(string field)
        => (int)typeof(PopupSpeaker).GetField(field, StaticAny)!.GetRawConstantValue()!;

    static string ConstString(string field)
        => (string)typeof(PopupSpeaker).GetField(field, StaticAny)!.GetRawConstantValue()!;

    static bool ProgressTimerExists()
        => typeof(PopupSpeaker).GetField("_progressFlushTimer", StaticAny)?.GetValue(null) != null;

    static List<string> PassiveQueue()
    {
        var field = typeof(PassiveSpeech).GetField("_queue", StaticAny)!;
        var sync = typeof(PassiveSpeech).GetField("_lock", StaticAny)!.GetValue(null)!;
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

    static void UnloadRelated()
    {
        // 组合停收模拟：按 ModMain.DeInit 相关顺序停收、执行本批退订、横幅停止、弹窗停止、被动通道停止。
        // 不执行 ModMain 的完整 Init/DeInit，也不运行其他模块的 Stop。
        Sim.Record("unload", channel: "ModMain", detail: "组合停收模拟：BeginStop→进度退订→BannerHold.Stop→PopupSpeaker.Stop→PassiveSpeech.Stop");
        PassiveSpeech.BeginStop();
        UnwireProgressModule();
        BannerHold.Stop();
        PopupSpeaker.Stop();
        PassiveSpeech.Stop();
    }

    static void CleanupCase()
    {
        try { Sim.ReleaseAllGates(); } catch { }
        try { RemoveProgressObservers(); } catch { }
        try { RemoveDropListening(); } catch { }
        try { PassiveSpeech.BeginStop(); } catch { }
        try { UnwireProgressModule(); } catch { }
        try { BannerHold.Stop(); } catch { }
        try { PopupSpeaker.Stop(); } catch { }
        try { PassiveSpeech.Stop(); } catch { }
        try { FThreading.PumpAll(); } catch { }
        try { GSG.UIMgr?.Clear(); } catch { }
        _env = null;
        _dropPage = null;
    }
}
