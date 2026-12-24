using System.Text.Json;

namespace WkAccess.TeleportCheck;

public static class SelfTests
{
    public static int Run(string toolDir)
    {
        int total = 0, passed = 0;
        void Check(string name, bool ok, string? detail = null)
        {
            total++;
            if (ok) passed++;
            Console.WriteLine($"{(ok ? "通过" : "未通过")}：{name}" + (string.IsNullOrEmpty(detail) ? "" : "（" + detail + "）"));
        }

        SampleFile? samples = null;
        try
        {
            string path = Path.Combine(toolDir, "samples.json");
            samples = JsonSerializer.Deserialize<SampleFile>(File.ReadAllText(path), JsonDefaults.Options);
        }
        catch (Exception ex)
        {
            Console.WriteLine("无法读取 samples.json：" + ex.Message);
        }
        Check("可以读取阈值样本文件", samples != null);
        if (samples == null)
        {
            Console.WriteLine($"工具自身检查 {passed}/{total} 通过。");
            return ExitCodes.ToolFailure;
        }

        Check("正常样本数量足够", samples.NormalSamples.Count >= 10, $"{samples.NormalSamples.Count} 条");
        Check("失败样本数量足够", samples.FailureSamples.Count >= 4, $"{samples.FailureSamples.Count} 条");

        var facts = ThresholdSamples.ReadFacts();
        Check("使用当前水平阈值字段", facts.UsesCurrentFields, facts.HorizontalField);
        Check("存在高度差到达阈值", facts.HasVerticalLimit, facts.HasVerticalLimit ? facts.VerticalLimitM.ToString("F2") + " 米" : "无");
        Check("存在落空判定阈值", facts.HasFallLimit, facts.HasFallLimit ? facts.FallLimitM.ToString("F2") + " 米" : "无");

        var validation = ThresholdSamples.Validate(facts, samples);
        Check("全部正常样本落在正式阈值内", !validation.Problems.Any(p => p.StartsWith("正常样本", StringComparison.Ordinal)));
        Check("全部失败样本被正式阈值拒绝", !validation.Problems.Any(p => p.StartsWith("失败样本", StringComparison.Ordinal)));
        Check("阈值样本整体核对通过", validation.Ok, validation.Problems.Count == 0 ? null : string.Join("；", validation.Problems));

        var tooLoose = new SampleFile
        {
            NormalSamples = new List<TeleportSample>
            {
                new() { Name = "超阈值正常样本", HorizontalM = facts.HorizontalLimitM + 0.01, VerticalM = 0, Source = "self-test" },
            },
            FailureSamples = new List<TeleportSample>
            {
                new() { Name = "阈值内失败样本", HorizontalM = 0.01, VerticalM = 0.01, Source = "self-test" },
            },
        };
        var tooLooseResult = ThresholdSamples.Validate(facts, tooLoose);
        Check("校验器会拒绝超出阈值的正常样本", tooLooseResult.Problems.Any(p => p.StartsWith("正常样本", StringComparison.Ordinal)));
        Check("校验器会拒绝阈值内的失败样本", tooLooseResult.Problems.Any(p => p.StartsWith("失败样本", StringComparison.Ordinal)));

        var all = Scenarios.All;
        Check("场景编号唯一", all.Select(s => s.Id).Distinct().Count() == all.Count);
        Check("场景数量与预期一致", all.Count == 20, $"{all.Count} 个");
        Check("每个场景都设置了预期结果", all.All(s => s.ExpectedOutcome is "ConfirmedArrived" or "Failed" or "Unconfirmed" or "Superseded"));
        Check("成功场景都有成功播报预期", all.Where(s => s.ExpectedOutcome == "ConfirmedArrived").All(s => s.ExpectedSpeech.StartsWith("已到达", StringComparison.Ordinal)));
        Check("失败或未确认场景都设置了保留导航提示", all.Where(s => s.ExpectedOutcome is "Failed" or "Unconfirmed").All(s => s.ExpectedSpeech.Contains("导航保留", StringComparison.Ordinal)));

        Console.WriteLine($"工具自身检查 {passed}/{total} 通过。");
        return passed == total ? ExitCodes.AllHealthy : ExitCodes.NewIssues;
    }
}
