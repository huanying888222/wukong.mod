using System.Reflection;

namespace WkAccess.TeleportCheck;

public static class ThresholdSamples
{
    public static ThresholdFacts ReadFacts()
    {
        var t = typeof(TeleportHelper);
        var facts = new ThresholdFacts();

        var horizontal = t.GetField("ArriveHorizontalM", BindingFlags.NonPublic | BindingFlags.Static);
        if (horizontal != null)
        {
            facts.HorizontalField = "ArriveHorizontalM";
            facts.HorizontalLimitM = ReadDouble(horizontal);
            facts.UsesCurrentFields = true;
        }
        else
        {
            // 修复前旧字段，仅用于让修复前报告如实记录旧阈值，不把旧字段当成新口径。
            var legacy = t.GetField("ArriveThresholdM", BindingFlags.NonPublic | BindingFlags.Static);
            if (legacy != null)
            {
                facts.HorizontalField = "ArriveThresholdM（旧字段）";
                facts.HorizontalLimitM = ReadDouble(legacy);
            }
        }

        var vertical = t.GetField("ArriveVerticalM", BindingFlags.NonPublic | BindingFlags.Static);
        if (vertical != null)
        {
            facts.VerticalField = "ArriveVerticalM";
            facts.VerticalLimitM = ReadDouble(vertical);
            facts.HasVerticalLimit = true;
        }

        var fall = t.GetField("FallCm", BindingFlags.NonPublic | BindingFlags.Static);
        if (fall != null)
        {
            facts.FallField = "FallCm";
            facts.FallLimitM = ReadDouble(fall) / 100.0;
            facts.HasFallLimit = true;
        }
        return facts;
    }

    static double ReadDouble(FieldInfo field)
    {
        object? value = field.IsLiteral ? field.GetRawConstantValue() : field.GetValue(null);
        return Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    public static ThresholdValidation Validate(ThresholdFacts facts, SampleFile samples)
    {
        var result = new ThresholdValidation();
        var p = result.Problems;
        if (samples.NormalSamples.Count == 0) p.Add("没有正常传送样本");
        if (samples.FailureSamples.Count == 0) p.Add("没有失败传送样本");
        if (facts.HorizontalLimitM <= 0) p.Add("正式水平到达阈值不存在或不是正数");
        if (!facts.HasVerticalLimit) p.Add("正式代码没有高度差到达阈值");
        if (!facts.HasFallLimit) p.Add("正式代码没有落空判定阈值");

        result.MaxNormalHorizontalM = samples.NormalSamples.Count == 0
            ? 0
            : samples.NormalSamples.Max(s => s.HorizontalM);
        var withVertical = samples.NormalSamples.Where(s => s.VerticalM.HasValue).ToList();
        if (withVertical.Count > 0)
            result.MaxNormalVerticalM = withVertical.Max(s => Math.Abs(s.VerticalM!.Value));

        if (facts.HorizontalLimitM > 0)
        {
            foreach (var s in samples.NormalSamples.Where(s => s.HorizontalM > facts.HorizontalLimitM))
                p.Add($"正常样本「{s.Name}」水平 {s.HorizontalM:F2} 米超过正式阈值 {facts.HorizontalLimitM:F2} 米");
        }
        if (facts.HasVerticalLimit)
        {
            foreach (var s in samples.NormalSamples.Where(s => s.VerticalM.HasValue && Math.Abs(s.VerticalM.Value) > facts.VerticalLimitM))
                p.Add($"正常样本「{s.Name}」高度差 {s.VerticalM:F2} 米超过正式阈值 {facts.VerticalLimitM:F2} 米");
        }

        foreach (var s in samples.FailureSamples)
        {
            bool rejectedHorizontally = s.HorizontalM > facts.HorizontalLimitM;
            bool rejectedVertically = facts.HasVerticalLimit && s.VerticalM.HasValue
                && Math.Abs(s.VerticalM.Value) > facts.VerticalLimitM;
            if (!rejectedHorizontally && !rejectedVertically)
                p.Add($"失败样本「{s.Name}」没有被正式阈值拒绝（水平 {s.HorizontalM:F2} 米，高度差 {(s.VerticalM.HasValue ? s.VerticalM.Value.ToString("F2") + " 米" : "未知")}）");
        }

        result.Ok = p.Count == 0;
        result.Lines.Add($"正式水平到达阈值：{(facts.HorizontalLimitM > 0 ? facts.HorizontalLimitM.ToString("F2") + " 米" : "未读到")}（字段 {facts.HorizontalField}）");
        result.Lines.Add($"正式高度差到达阈值：{(facts.HasVerticalLimit ? facts.VerticalLimitM.ToString("F2") + " 米" : "未设置")}（字段 {(facts.HasVerticalLimit ? facts.VerticalField : "无")}）");
        result.Lines.Add($"正式落空判定阈值：{(facts.HasFallLimit ? facts.FallLimitM.ToString("F2") + " 米" : "未读到")}（字段 {facts.FallField}）");
        result.Lines.Add($"正常样本：{samples.NormalSamples.Count} 条；水平最大 {result.MaxNormalHorizontalM:F2} 米；高度差最大 {(result.MaxNormalVerticalM.HasValue ? Math.Abs(result.MaxNormalVerticalM.Value).ToString("F2") + " 米" : "未知")}");
        result.Lines.Add($"失败样本：{samples.FailureSamples.Count} 条");
        result.Lines.Add("正常样本是否全部落在阈值内：" + (samples.NormalSamples.Count > 0 && !p.Any(x => x.StartsWith("正常样本", StringComparison.Ordinal)) ? "是" : "否"));
        result.Lines.Add("失败样本是否全部被阈值拒绝：" + (!p.Any(x => x.StartsWith("失败样本", StringComparison.Ordinal)) ? "是" : "否"));
        result.Lines.Add("说明：当前阈值以正式源码字段为准；历史正常样本用于核对阈值不会误伤，失败样本用于核对阈值确实能拒绝远距/高差落点。");
        return result;
    }
}
