using System.Diagnostics;
using WkAccess.A11y;

namespace WkAccess.A11y;

public static partial class Program
{
    static List<Ev> Of(string kind) => Sim.Snapshot().Where(e => e.Kind == kind).ToList();
    static string[] TextsOf(string kind) => Of(kind).Select(e => e.Text).ToArray();

    static void Expect(string text)
    {
        _expectation = text;
        _expectationSet = true;
    }

    static void Need(bool condition, string message)
    {
        if (!condition) throw new CaseFailure(message);
    }

    static void WaitOrFail(Func<bool> condition, int timeoutMs, string what)
    {
        if (!Sim.WaitFor(condition, timeoutMs))
            throw new CaseFailure($"等待超时（{timeoutMs}ms）：{what}");
    }

    static string JoinOrNone(IEnumerable<string> items)
    {
        var arr = items.ToArray();
        return arr.Length == 0 ? "（无）" : string.Join(" | ", arr);
    }

    static void NeedDeliveries(params string[] expected)
    {
        var actual = DeliveryTexts();
        if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
            throw new CaseFailure($"成功送达文本、顺序或次数不符：预期 {JoinOrNone(expected)}，实际 {JoinOrNone(actual)}");
    }

    static void NeedPopupEvents(params string[] expected)
    {
        if (_mode != RunMode.Migrated) return;
        var actual = TextsOf("popup-event");
        if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
            throw new CaseFailure($"事件发布次数或文本不符：预期 {JoinOrNone(expected)}，实际 {JoinOrNone(actual)}");
    }

    static void NeedBystanderEvents(params string[] expected)
    {
        if (_mode != RunMode.Migrated) return;
        var actual = TextsOf("popup-bystander");
        if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
            throw new CaseFailure($"第二旁听次数或文本不符：预期 {JoinOrNone(expected)}，实际 {JoinOrNone(actual)}");
    }

    static void NeedRouteSources(params string[] expected)
    {
        if (_mode != RunMode.Migrated) return;
        var actual = RouteSources();
        if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
            throw new CaseFailure($"模块处理实际 SpeechSource 或次数不符：预期 {JoinOrNone(expected)}，实际 {JoinOrNone(actual)}");
    }

    static void NeedRoutes(params (string Source, string Text)[] expected)
    {
        // 修前只有通用弹窗绕过路由，引导、进度、掉落仍应逐句检查。
        if (_mode == RunMode.Baseline)
            expected = expected.Where(e => e.Source != "GeneralPopup").ToArray();
        var details = RouteDetails();
        var want = expected.Select(e => $"source={e.Source} text={e.Text}").ToArray();
        if (!details.SequenceEqual(want, StringComparer.Ordinal))
            throw new CaseFailure($"模块处理实际 SpeechSource 或文本不符：预期 {JoinOrNone(want)}，实际 {JoinOrNone(details)}");
    }

    static void NeedHistory(int calls, int adds)
    {
        int c = Of("history-call").Count, a = Of("history-add").Count;
        if (c != calls || a != adds)
            throw new CaseFailure($"复查调用/保留次数不符：预期 calls={calls} adds={adds}，实际 calls={c} adds={a}");
    }

    static void NeedNoDirect()
    {
        int n = Of("direct-enter").Count;
        if (n != 0) throw new CaseFailure($"不应进入直连：实际 direct-enter={n}");
    }

    static void NeedTolkReceives(params string[] expected)
    {
        var actual = TextsOf("tolk-receive");
        if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
            throw new CaseFailure($"Tolk 实收文本、顺序或次数不符：预期 {JoinOrNone(expected)}，实际 {JoinOrNone(actual)}");
    }

    static void NeedTolkInterrupts(params bool[] expected)
    {
        var actual = Of("tolk-receive").Select(e => e.Interrupt).ToArray();
        if (!actual.SequenceEqual(expected))
            throw new CaseFailure($"Tolk interrupt 参数不符：预期 {string.Join(",", expected)}，实际 {string.Join(",", actual)}");
    }

    static void NeedFirstHistoryBeforeDelivery()
    {
        var snap = Sim.Snapshot();
        var history = snap.FirstOrDefault(e => e.Kind == "history-call");
        var delivery = snap.FirstOrDefault(e => (e.Kind == "direct-result" && e.Result == "Marked") || e.Kind == "tolk-receive");
        if (history == null || delivery == null || history.Seq >= delivery.Seq)
            throw new CaseFailure("复查必须在发布与送达之前：未观察到先 history-call 后成功送达");
        if (_mode == RunMode.Migrated)
        {
            var ev = snap.FirstOrDefault(e => e.Kind == "popup-event");
            if (ev == null || history.Seq >= ev.Seq)
                throw new CaseFailure("复查必须在发布与送达之前：未观察到先 history-call 后 popup-event");
        }
    }

    sealed class CaseFailure : Exception
    {
        public CaseFailure(string message) : base(message) { }
    }
}
