using System.Reflection;
using System.Text;
using WkAccess.A11y;
using WkAccess.BM.UI;
using UnrealEngine.UMG;

namespace WkAccess.A11y;

public static partial class Program
{
    sealed class BenchModel
    {
        public UIBenchMark Page { get; init; } = new();
        public UPanelWidget Root { get; init; } = new();
        public Dictionary<string, UTextBlock> Texts { get; } = new();
        public Dictionary<string, UUserWidget> Rows { get; } = new();
    }

    static BenchModel? _page;
    static Action<string>? _observer;
    static Action<string>? _handler;
    const BindingFlags StaticAny = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    static BenchModel NewBenchPage(bool show = true)
    {
        var model = new BenchModel { Root = new UPanelWidget { WidgetName = "Root" } };
        model.Page.RootUserWidget = model.Root;
        if (show) GSG.UIMgr!.Show(model.Page);
        return model;
    }

    static UTextBlock SetText(BenchModel model, string name, string value)
    {
        if (!model.Texts.TryGetValue(name, out var text))
        {
            text = new UTextBlock { WidgetName = name };
            model.Texts[name] = text;
            model.Root.Children.Add(text);
        }
        text.Text = value;
        return text;
    }

    static void SetInfoRow(BenchModel model, string prefix, int index, string? title, string? content)
    {
        var key = $"{prefix}{index}";
        if (!model.Rows.TryGetValue(key, out var row))
        {
            row = new UUserWidget { WidgetName = key };
            row.Children.Add(new UTextBlock { WidgetName = "Txt_Title" });
            row.Children.Add(new UTextBlock { WidgetName = "Txt_Content" });
            model.Rows[key] = row;
            model.Root.Children.Add(row);
        }
        ((UTextBlock)row.Children[0]).Text = title ?? "";
        ((UTextBlock)row.Children[1]).Text = content ?? "";
    }

    static void Input(string detail) => Sim.Record("input", channel: "Game", detail: detail);

    static void AttachObserver()
    {
        _observer = text => Sim.Record("bench-event", text: text, channel: "BenchMarkAnnouncer", result: "published");
        BenchMarkAnnouncer.OnAnnounce += _observer;
    }

    static void RemoveObserver()
    {
        if (_observer != null) BenchMarkAnnouncer.OnAnnounce -= _observer;
        _observer = null;
    }

    static int SubscriptionCount()
    {
        var field = typeof(BenchMarkAnnouncer).GetField("OnAnnounce", StaticAny);
        var del = field?.GetValue(null) as Delegate;
        return del?.GetInvocationList().Length ?? 0;
    }

    static bool CanUseMigratedApi()
        => Enum.GetNames(typeof(SpeechSource)).Contains("BenchMarkResult", StringComparer.Ordinal);

    static void SubmitAsBenchMark(string text)
    {
        var source = Enum.Parse(typeof(SpeechSource), "BenchMarkResult")
                     ?? throw new InvalidOperationException("找不到 SpeechSource.BenchMarkResult。");
        var submit = typeof(SpeechRouter).GetMethods(BindingFlags.Public | BindingFlags.Static)
                     .SingleOrDefault(m => m.Name == "Submit" && m.GetParameters().Length == 2)
                     ?? throw new InvalidOperationException("找不到 SpeechRouter.Submit。");
        submit.Invoke(null, new[] { source, text });
    }

    /// <summary>
    /// 复刻 ModMain 的接线写法。<c>times=2</c> 对应同一块接线连续执行两遍：
    /// 旧版每次重新赋值后 +=，新版用 ??= 保存同一处理函数并先摘再订。
    /// </summary>
    static void WireLikeModMain(int times = 1)
    {
        var ev = typeof(BenchMarkAnnouncer).GetEvent("OnAnnounce", BindingFlags.Public | BindingFlags.Static)
                 ?? throw new InvalidOperationException("找不到 BenchMarkAnnouncer.OnAnnounce。");
        if (_mode == RunMode.Baseline)
        {
            for (int i = 0; i < times; i++)
            {
                var handler = new Action<string>(text =>
                {
                    Sim.Record("bench-route", text: text, channel: "PassiveSpeech",
                               result: "legacy-direct", detail: "旧接线直接调用 PassiveSpeech.Announce(text)");
                    PassiveSpeech.Announce(text);
                });
                _handler = handler;
                ev.AddEventHandler(null, handler);
#if !HISTORICAL_BENCH
                BenchMarkAnnouncer.Start();
#endif
            }
            return;
        }

        for (int i = 0; i < times; i++)
        {
            _handler ??= text =>
            {
                Sim.Record("bench-route", text: text, channel: "SpeechRouter",
                           result: "BenchMarkResult",
                           detail: "SpeechRouter.Submit(SpeechSource.BenchMarkResult, text)");
                SubmitAsBenchMark(text);
            };
            ev.RemoveEventHandler(null, _handler);
            ev.AddEventHandler(null, _handler);
#if !HISTORICAL_BENCH
            BenchMarkAnnouncer.Start();
#endif
        }
    }

    static void UnwireModule()
    {
        var ev = typeof(BenchMarkAnnouncer).GetEvent("OnAnnounce", BindingFlags.Public | BindingFlags.Static);
        if (ev != null && _handler != null) ev.RemoveEventHandler(null, _handler);
        _handler = null;
    }

    static void UnloadLikeCurrent()
    {
        PassiveSpeech.BeginStop();
        UnwireModule();
        BannerHold.Stop();
        BenchMarkAnnouncer.Stop();
        PassiveSpeech.Stop();
    }

    static int ConstValue(string field)
        => (int)typeof(BenchMarkAnnouncer).GetField(field, StaticAny)!.GetRawConstantValue()!;

    static void SetStaticField(string field, int value)
    {
#if HISTORICAL_BENCH
        typeof(BenchMarkAnnouncer).GetField(field, StaticAny)!.SetValue(null, value);
#else
        var listener = typeof(BenchMarkAnnouncer).GetField("_current", StaticAny)!.GetValue(null);
        typeof(BenchMarkAnnouncer).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(listener, value);
#endif
    }

    static void SetStartElapsed(int elapsedMs)
        => SetStaticField("_startTick", Environment.TickCount - elapsedMs);

    static void SetSinceLastProbe(int ageMs)
        => SetStaticField("_lastTryTick", Environment.TickCount - ageMs);

    /// <summary>
    /// 时间字段只控制“已经过了多久”；不触碰 _read，也不改读取和拼句。
    /// 先用正式常量核对 500/300/20000，再用这些时长驱动 Poll。
    /// </summary>
    static void PollAt(int elapsedMs, int sinceLastProbeMs)
    {
        SetStartElapsed(elapsedMs);
        SetSinceLastProbe(sinceLastProbeMs);
        BenchMarkPage.Poll();
    }

    static void ReadNow()
    {
        PollAt(600, 5000);
        FThreading.PumpAll();
    }

    static void CloseBench(BenchModel? model = null, bool notify = true)
    {
        model ??= _page;
        if (model == null) return;
        if (notify) BenchMarkPage.NotifyPageClosed(EnPageID.BenchMark);
        GSG.UIMgr?.Close(model.Page);
    }

    static void ActivateBench()
        => BenchMarkPage.NotifyPageActivated(EnPageID.BenchMark);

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

    static void RecordQueue(string label)
    {
        var q = PassiveQueue();
        Sim.Record("queue", channel: "PassiveSpeech",
                   detail: $"{label} {q.Count} 条：" + (q.Count == 0 ? "（空）" : string.Join(" | ", q)));
    }

    static void WaitQueueContains(string text)
        => WaitOrFail(() => PassiveQueue().Contains(text), 3000, "结果进入被动队列");

    static void UseDirect()
    {
        Sim.NvdaAvailable = true;
        PassiveSpeech.EnsureDirectProbe();
        WaitOrFail(() => Sim.DirectOn && Of("probe-result").Any(e => e.Result == "on"),
                   3000, "NVDA 直连探测通过");
    }

    static void UseTolk()
    {
        Sim.NvdaAvailable = false;
        Sim.DirectOn = false;
    }

    static void FocusLikeSettingsMenu(string text)
    {
        Sim.Record("menu-focus", text: text, channel: "SettingsMenu",
                   detail: "模拟 SettingsMenu.Speak 的主动通道参数；没有执行真实按键输入");
        A11yTolk.Speak(text, interrupt: true, bypassSuppress: true);
    }

    static void RecordCurrentPage(string label)
        => Sim.Record("page", channel: "Game", detail: label);

    static void PrintQueueState(string label)
    {
        var q = PassiveQueue();
        Console.WriteLine("  " + label + "被动队列：" + (q.Count == 0 ? "（空）" : string.Join(" | ", q)));
    }

    static void CleanupCase()
    {
        try { Sim.ReleaseAllGates(); } catch { }
        try { UnwireModule(); } catch { }
        try { RemoveObserver(); } catch { }
        try { PassiveSpeech.BeginStop(); } catch { }
        try { BannerHold.Stop(); } catch { }
        try { BenchMarkAnnouncer.Stop(); } catch { }
        try { PassiveSpeech.Stop(); } catch { }
        try { FThreading.PumpAll(); } catch { }
        try { GSG.UIMgr?.Clear(); } catch { }
        _page = null;
    }
}
