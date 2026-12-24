using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using WkAccess.A11y;
using WkAccess.BM.UI;
using WkAccess.A11y.EndCreditsProbe;

namespace WkAccess.A11y;

public static partial class Program
{
    static Delegate? _ecObserver;
    static Delegate? _ecBystander;
    static Delegate? _ecBefore;
    static Action<GSUIPage>? _pageBystander;
    static readonly List<object> _ecTickets = new();

    sealed class OneArgEventSink
    {
        public Action<string, object?> Handler = null!;
        public void Invoke(string text) => Handler(text, null);
    }

    sealed class TwoArgEventSink<T>
    {
        public Action<string, object?> Handler = null!;
        public void Invoke(string text, T ticket) => Handler(text, ticket);
    }

    sealed class ProbeCreditsPage : UIEndCredits
    {
        public readonly BUI_EndCreditsScroll Scroll;
        public ProbeCreditsPage(PageData? data = null, bool showing = true)
        {
            Scroll = new BUI_EndCreditsScroll(data);
            IsShowing.Value = showing;
            PageID = (int)EnPageID.EndCredits;
        }
        public override B1UI.BUI_Widget? GetRootBUIWidget() => Scroll;
        public void SetData(PageData? data) => Scroll.SetAllData(data);
    }

    static void Input(string detail) => Sim.Record("input", channel: "Game", detail: detail);
    static void Snapshot(string detail) => Sim.Record("snapshot", channel: "Probe", detail: detail);

    static PageData CatalogData(params (string Widget, string Content)[] items)
    {
        var page = new EndCreditsItemData();
        foreach (var it in items)
            page.Childs!.Add(new EndCreditsWidgetData { WidgetName = it.Widget, Content = it.Content });
        var data = new PageData();
        data.PageList.Add(page);
        data.PageList.Add(null);
        return data;
    }

    static PageData StandardData() => CatalogData(
        ("LTextMiddle", "- 制作人员 -"),
        ("TxtName", "张三"),
        ("TxtPosition", "制作"),
        ("TxtName", "李四"),
        ("TxtPosition", "演出"));

    static List<string> FlattenSections(PageData data)
    {
        var sections = EndCreditsCatalog.Build(data);
        var lines = new List<string>();
        foreach (var s in sections)
        {
            if (!string.IsNullOrWhiteSpace(s.Title)) lines.Add(s.Title);
            lines.AddRange(s.Lines);
        }
        return lines;
    }

    static void OpenCredits(ProbeCreditsPage page, bool enable = true)
    {
        if (enable) EndCreditsAnnouncer.SetEnabled(true);
        GSB1UIUtil.EndingStat = EEndingCreditsStat.Playing;
        page.IsShowing.Value = true;
        GSG.UIMgr!.Show(page);
        GSUIPagePropWatch.FirePageConstructed(page);
    }

    static void FireTick() => GameFrameTick.FireAll();

    static void UseDirect()
    {
        Sim.NvdaAvailable = true;
        Sim.DirectOn = false;
        PassiveSpeech.EnsureDirectProbe();
        WaitFor(() => Sim.DirectOn, 3000, "NVDA 直连探测通过");
    }

    static void SetDirectHandler(Func<string, DirectReply> handler) => Sim.DirectHandler = handler;

    static void UseTolk()
    {
        Sim.NvdaAvailable = false;
        Sim.DirectOn = false;
    }

    static bool WaitFor(Func<bool> cond, int timeoutMs, string what)
    {
        if (Sim.WaitFor(cond, timeoutMs)) return true;
        throw new CaseFailure($"等待超时（{timeoutMs}ms）：{what}");
    }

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
                    throw new CaseFailure("无法识别的被动队列元素结构：" + item.GetType().FullName);
                result.Add((string)(textField.GetValue(item) ?? ""));
            }
            return result;
        }
    }

    static List<object?> PassiveQueueTickets()
    {
        var field = typeof(PassiveSpeech).GetField("_queue", StaticAny)!;
        var sync = typeof(PassiveSpeech).GetField("_lock", StaticAny)!.GetValue(null)!;
        lock (sync)
        {
            var raw = (IEnumerable)field.GetValue(null)!;
            var result = new List<object?>();
            foreach (var item in raw)
            {
                if (item == null) throw new CaseFailure("被动队列出现空项");
                if (item is string) { result.Add(null); continue; }
                var ticketField = item.GetType().GetField("Ticket", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (ticketField == null)
                    throw new CaseFailure("无法识别的被动队列凭据结构：" + item.GetType().FullName);
                result.Add(ticketField.GetValue(item));
            }
            return result;
        }
    }

    static void WaitPassiveIdle(int timeoutMs = 3500)
    {
        WaitFor(() => !PassiveSpeech.IsSpeaking && PassiveQueue().Count == 0, timeoutMs, "被动队列念空");
        FThreading.PumpAll();
    }

    static T Field<T>(string name)
    {
        var f = typeof(EndCreditsAnnouncer).GetField(name, StaticAny);
        return f == null ? default! : (T)f.GetValue(null)!;
    }

    static void SetField(string name, object? value)
    {
        var f = typeof(EndCreditsAnnouncer).GetField(name, StaticAny);
        if (f == null) throw new CaseFailure("找不到字段 " + name);
        f.SetValue(null, value);
    }

    static int GetNextDue() => Field<int>("_nextDueMs");
    static int SetNextDue(int value) { SetField("_nextDueMs", value); return value; }
    static int Index => Field<int>("_idx");
    static int SpeechChars => Field<int>("_speechChars");
    static string LastSent => Field<string>("_lastSent") ?? "";
    static bool Started => Field<bool>("_started");

    static Type? SpeechTicketType()
        => typeof(PassiveSpeech).Assembly.GetType("WkAccess.A11y.SpeechTicket", throwOnError: false);

    static object? NewSpeechTicket()
    {
        var type = SpeechTicketType();
        return type == null ? null : Activator.CreateInstance(type);
    }

    static bool TryRemoveTicket(object? ticket)
    {
        var type = SpeechTicketType();
        if (ticket == null || type == null) return false;
        var method = typeof(PassiveSpeech).GetMethod("TryRemoveQueued", new[] { type });
        if (method == null) throw new CaseFailure("找不到按凭据精确撤回的 TryRemoveQueued(SpeechTicket)");
        return (bool)method.Invoke(null, new[] { ticket })!;
    }

    static IReadOnlyList<object> EndCreditsTickets => _ecTickets;

    static Delegate CreateEndCreditsHandler(EventInfo ev, Action<string, object?> handler)
    {
        var type = ev.EventHandlerType ?? throw new CaseFailure("OnAnnounce 缺少委托类型");
        if (type == typeof(Action<string>))
        {
            var sink = new OneArgEventSink { Handler = handler };
            return Delegate.CreateDelegate(type, sink, typeof(OneArgEventSink).GetMethod(nameof(OneArgEventSink.Invoke))!);
        }
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Action<,>))
        {
            var args = type.GetGenericArguments();
            var sinkType = typeof(TwoArgEventSink<>).MakeGenericType(args[1]);
            var sink = Activator.CreateInstance(sinkType)!;
            sinkType.GetField("Handler")!.SetValue(sink, handler);
            return Delegate.CreateDelegate(type, sink, sinkType.GetMethod("Invoke")!);
        }
        throw new CaseFailure("无法识别的 OnAnnounce 委托类型：" + type.FullName);
    }

    static Delegate? AttachEndCreditsHandler(Action<string, object?> handler)
    {
        var ev = typeof(EndCreditsAnnouncer).GetEvent("OnAnnounce", StaticAny);
        if (ev == null) return null;
        var del = CreateEndCreditsHandler(ev, handler);
        ev.AddEventHandler(null, del);
        return del;
    }

    static void AttachEndCreditsObservers(bool withBystander = false)
    {
        var ev = typeof(EndCreditsAnnouncer).GetEvent("OnAnnounce", StaticAny);
        if (ev == null) return;
        _ecObserver = AttachEndCreditsHandler((text, ticket) =>
        {
            if (ticket != null) _ecTickets.Add(ticket);
            Sim.Record("endcredits-event", text: text, channel: "EndCredits");
        });
        if (withBystander)
        {
            _ecBystander = AttachEndCreditsHandler((text, ticket) =>
                Sim.Record("endcredits-bystander", text: text, channel: "EndCredits"));
        }
    }

    static void AttachEndCreditsBefore(Action<string, object?> handler)
    {
        _ecBefore = AttachEndCreditsHandler(handler);
    }

    static void AttachPageBystander()
    {
        _pageBystander = page => Sim.Record("page-bystander", channel: "PageProp", detail: $"page{page.PageID}");
        GSUIPagePropWatch.Subscribe(_pageBystander);
    }

    static Action<GSUIPage>[] PageBuiltHandlers()
    {
        var field = typeof(GSUIPagePropWatch).GetField("PageConstructed", StaticAny);
        return (field?.GetValue(null) as Delegate)?.GetInvocationList().Cast<Action<GSUIPage>>().ToArray()
               ?? Array.Empty<Action<GSUIPage>>();
    }

    static int PageBuiltSubscriberCount() => PageBuiltHandlers().Length;

    static Action CaptureActiveTick()
    {
        var entry = GameFrameTick.Entries.FirstOrDefault(e => e.Active)
                    ?? throw new CaseFailure("没有可捕获的活动帧任务");
        return entry.Callback;
    }

    static void RemoveTestObservers()
    {
        var ev = typeof(EndCreditsAnnouncer).GetEvent("OnAnnounce", StaticAny);
        if (ev != null)
        {
            try { if (_ecObserver != null) ev.RemoveEventHandler(null, _ecObserver); } catch { }
            try { if (_ecBystander != null) ev.RemoveEventHandler(null, _ecBystander); } catch { }
            try { if (_ecBefore != null) ev.RemoveEventHandler(null, _ecBefore); } catch { }
        }
        try { if (_pageBystander != null) GSUIPagePropWatch.Unsubscribe(_pageBystander); } catch { }
        _pageBystander = null;
        _ecObserver = null; _ecBystander = null; _ecBefore = null;
        _ecTickets.Clear();
    }

    static void WireAll() => ModMainEndCreditsSnippet.InitEndCredits();
    static void UnwireAll() => ModMainEndCreditsSnippet.DeInitEndCredits();

    static void PumpFor(int ms)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms) { FThreading.PumpAll(); Thread.Sleep(10); }
    }

    static string[] DeliveryDetails()
        => Sim.Snapshot().Where(e => (e.Kind == "direct-result" && e.Result == "Marked") || e.Kind == "tolk-receive")
            .OrderBy(e => e.Seq)
            .Select(e => e.Kind == "tolk-receive" ? $"Tolk:{e.Text}[interrupt={e.Interrupt}]"
                : $"Direct:{e.Text}[Marked]").ToArray();

    static string[] RouteDetails()
        => Of("endcredits-route").OrderBy(e => e.Seq).Select(e => $"source={e.Result} text={e.Text}").ToArray();

    static string[] Timeline()
        => Sim.Snapshot()
            .Where(e => e.Kind is "input" or "snapshot" or "endcredits-event" or "endcredits-bystander"
                        or "endcredits-route" or "direct-enter" or "direct-result" or "tolk-receive" or "tolk-held"
                        or "tolk-suppressed" or "tolk-silence" or "tolk-hold-begin" or "tolk-hold-end"
                        or "tolk-hold-abandon" or "frame-register" or "frame-unregister" or "game-queued"
                        or "game-executed" or "probe-result" or "unload" or "page-bystander")
            .OrderBy(e => e.Seq)
            .Select(e =>
            {
                var t = e.Text.Length > 0 ? $" text={e.Text}" : "";
                var d = e.Detail.Length > 0 ? $" detail={e.Detail}" : "";
                var r = e.Result.Length > 0 ? $" result={e.Result}" : "";
                return $"{e.Seq}@{e.AtMs}ms {e.Kind}{t}{r}{d}";
            }).ToArray();

    static void CleanupCase()
    {
        try { Sim.ReleaseAllGates(); } catch { }
        try { UnwireAll(); } catch { }
        try { RemoveTestObservers(); } catch { }
        try { EndCreditsAnnouncer.Stop(); } catch { }
        try { BannerHold.Stop(); } catch { }
        try { PassiveSpeech.Stop(); } catch { }
        try { FThreading.PumpAll(); } catch { }
        try { GameFrameTick.ResetForTest(); } catch { }
        try { GSG.UIMgr?.Clear(); } catch { }
    }
}
