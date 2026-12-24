using WkAccess.A11y;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case1901()
    {
        UseTolk();
        Input("SpeechRouter：空字符串、null、未知来源99，以及四个既有来源逐个 Submit");
        Expect("空文本与未知来源不产生播报，未知来源留警告一次；原四个来源编号0..3且都映射Passive并按序送达");

        var names = Enum.GetNames(typeof(SpeechSource));
        var firstFour = names.Take(4).ToArray();
        Need(firstFour.SequenceEqual(new[] { "GuidePopbox", "ItemDrop", "BenchMarkResult", "ProgressReward" }, StringComparer.Ordinal),
             $"既有四个SpeechSource名称或顺序异常：实际 {string.Join(",", names)}");
        var values = firstFour.Select(n => Convert.ToInt32(Enum.Parse(typeof(SpeechSource), n))).ToArray();
        Need(values.SequenceEqual(new[] { 0, 1, 2, 3 }), $"既有四个SpeechSource数值异常：{string.Join(",", values)}");
        foreach (var n in firstFour)
        {
            var src = (SpeechSource)Enum.Parse(typeof(SpeechSource), n);
            Need(SpeechRouter.SelectDelivery(src) == SpeechDelivery.Passive, $"SpeechSource.{n} 应映射为 Passive");
        }

        SpeechRouter.Submit((SpeechSource)99, "未知来源");
        SpeechRouter.Submit(SpeechSource.ItemDrop, "");
        SpeechRouter.Submit(SpeechSource.ItemDrop, null);
        Need(Of("tolk-receive").Count == 0 && Of("direct-enter").Count == 0 && Of("history-call").Count == 0,
             "空文本和未知来源不得产生播报");
        Need(Of("log").Count(e => e.Result == "Warning" && e.Detail.Contains("未登记的播报来源", StringComparison.Ordinal)) == 1,
             "未知来源应留下且只留下一次警告");

        SpeechRouter.Submit(SpeechSource.GuidePopbox, "引导");
        SpeechRouter.Submit(SpeechSource.ItemDrop, "掉落");
        SpeechRouter.Submit(SpeechSource.BenchMarkResult, "性能");
        SpeechRouter.Submit(SpeechSource.ProgressReward, "进度");
        NeedTolkReceives("引导", "掉落", "性能", "进度");
        NeedTolkInterrupts(true, true, true, true);
        Need(Of("direct-enter").Count == 0, "四个既有来源都应走被动通道的Tolk备用路径");
    }

    static void Case1902()
    {
        UseTolk();
        Input("迁移后检查 SpeechSource 九项固定清单、SelectDelivery 映射与 Submit 逐项送达，以及未知来源仍被拒绝");
        Expect("原四项保持0..3；GeneralPopup=4；ChapterAward=5；EndCredits=6；CombatTracker=7；BossRushSettlement=8；九项各提交一条不同文案，按顺序送达且都映射Passive；未知来源仍警告且不播报");

        var names = Enum.GetNames(typeof(SpeechSource));
        var expectedNames = new[] { "GuidePopbox", "ItemDrop", "BenchMarkResult", "ProgressReward", "GeneralPopup", "ChapterAward", "EndCredits", "CombatTracker", "BossRushSettlement" };
        if (!names.SequenceEqual(expectedNames, StringComparer.Ordinal))
            throw new CaseFailure($"SpeechSource 名称/顺序异常：实际 {string.Join(",", names)}");
        var values = expectedNames.Select(n => Convert.ToInt32(Enum.Parse(typeof(SpeechSource), n))).ToArray();
        if (!values.SequenceEqual(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }))
            throw new CaseFailure($"SpeechSource 数值异常：实际 {string.Join(",", values)}，预期 0,1,2,3,4,5,6,7,8");

        var expectedTexts = new List<string>();
        foreach (var name in expectedNames)
        {
            var source = (SpeechSource)Enum.Parse(typeof(SpeechSource), name);
            Need(SpeechRouter.SelectDelivery(source) == SpeechDelivery.Passive, $"{name} 应映射为 Passive");
            var text = "九项来源-" + name;
            expectedTexts.Add(text);
            SpeechRouter.Submit(source, text);
        }
        NeedTolkReceives(expectedTexts.ToArray());
        NeedTolkInterrupts(true, true, true, true, true, true, true, true, true);
        Need(Of("direct-enter").Count == 0, "九个来源都应走被动通道的Tolk备用路径");

        SpeechRouter.Submit((SpeechSource)99, "未知来源");
        NeedTolkReceives(expectedTexts.ToArray());
        Need(Of("log").Count(e => e.Result == "Warning" && e.Detail.Contains("未登记的播报来源", StringComparison.Ordinal)) == 1,
             "未知来源必须仍被拒绝并留一条警告");
    }
}
