using System;
using System.Collections.Generic;
using System.Linq;
using WkAccess.A11y;

namespace WkAccess.A11y;

public static partial class Program
{
    static List<Ev> Of(string kind) => Sim.Snapshot().Where(e => e.Kind == kind).ToList();
    static string[] TextsOf(string kind) => Of(kind).OrderBy(e => e.Seq).Select(e => e.Text).ToArray();

    static void Expect(string text) { _expectation = text; _expectationSet = true; }
    static void Need(bool condition, string message) { if (!condition) throw new CaseFailure(message); }
    static void WaitOrFail(Func<bool> condition, int timeoutMs, string what)
    {
        if (!Sim.WaitFor(condition, timeoutMs)) throw new CaseFailure($"等待超时（{timeoutMs}ms）：{what}");
    }
    static string JoinOrNone(IEnumerable<string> items)
    {
        var arr = items.ToArray();
        return arr.Length == 0 ? "（无）" : string.Join(" | ", arr);
    }

    static string[] DeliveryTexts()
        => Sim.Snapshot().Where(e => (e.Kind == "direct-result" && e.Result == "Marked") || e.Kind == "tolk-receive")
            .OrderBy(e => e.Seq).Select(e => e.Text).ToArray();

    static void NeedDeliveries(params string[] expected)
    {
        var actual = DeliveryTexts();
        if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
            throw new CaseFailure($"成功送达文本、顺序或次数不符：预期 {JoinOrNone(expected)}，实际 {JoinOrNone(actual)}");
    }

    static void NeedModuleEvents(params string[] expected)
    {
        if (_mode != RunMode.Migrated) return;
        var actual = TextsOf("endcredits-event");
        if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
            throw new CaseFailure($"片尾模块事件次数或文本不符：预期 {JoinOrNone(expected)}，实际 {JoinOrNone(actual)}");
    }

    static void NeedBystanderEvents(params string[] expected)
    {
        if (_mode != RunMode.Migrated) return;
        var actual = TextsOf("endcredits-bystander");
        if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
            throw new CaseFailure($"第二旁听次数或文本不符：预期 {JoinOrNone(expected)}，实际 {JoinOrNone(actual)}");
    }

    static void NeedRouteDetails(params (string Source, string Text)[] expected)
    {
        if (_mode == RunMode.Baseline)
        {
            int n = Of("endcredits-route").Count;
            if (n != 0) throw new CaseFailure($"基线不应出现新 SpeechRouter 记录，实际 {n} 条");
            return;
        }
        var actual = Of("endcredits-route").OrderBy(e => e.Seq).Select(e => $"source={e.Result} text={e.Text}").ToArray();
        var want = expected.Select(e => $"source={e.Source} text={e.Text}").ToArray();
        if (!actual.SequenceEqual(want, StringComparer.Ordinal))
            throw new CaseFailure($"模块处理实际 SpeechSource 或次数不符：预期 {JoinOrNone(want)}，实际 {JoinOrNone(actual)}");
    }

    static void NeedTolkReceives(params string[] expected)
    {
        var actual = TextsOf("tolk-receive");
        if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
            throw new CaseFailure($"Tolk 实收文本、顺序或次数不符：预期 {JoinOrNone(expected)}，实际 {JoinOrNone(actual)}");
    }

    static void NeedTolkInterrupts(params bool[] expected)
    {
        var actual = Of("tolk-receive").OrderBy(e => e.Seq).Select(e => e.Interrupt).ToArray();
        if (!actual.SequenceEqual(expected))
            throw new CaseFailure($"Tolk interrupt 参数不符：预期 {string.Join(",", expected)}，实际 {string.Join(",", actual)}");
    }

    static void NeedDirectMarked(params string[] expected)
    {
        var actual = Of("direct-result").Where(e => e.Result == "Marked").OrderBy(e => e.Seq).Select(e => e.Text).ToArray();
        if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
            throw new CaseFailure($"直连 Marked 文本、顺序或次数不符：预期 {JoinOrNone(expected)}，实际 {JoinOrNone(actual)}");
    }

    static void NeedNoDirect()
    {
        int n = Of("direct-enter").Count;
        if (n != 0) throw new CaseFailure($"不应进入直连：实际 direct-enter={n}");
    }

    sealed class CaseFailure : Exception
    {
        public CaseFailure(string message) : base(message) { }
    }
}