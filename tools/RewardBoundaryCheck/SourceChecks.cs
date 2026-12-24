using System.Text;
using System.Text.RegularExpressions;

namespace WkAccess.A11y;

public static partial class Program
{
    static List<string> CheckFormalSources(string root)
    {
        var results = new List<string>();
        try
        {
            CheckPopupAndRouterSources(root, results);
            CheckModMainSources(root, results);
            CheckOtherModuleSources(root, results);
            var init = BodyMaskedOrNull(File.ReadAllText(Path.Combine(root, "ModMain.cs")), "public void Init()") ?? "";
            const string install = "global::WkAccess.A11yMod.Features.Reward.RewardComposition.Install();";
            int at = init.IndexOf(install, StringComparison.Ordinal);
            if (at < 0 || init.LastIndexOf(install, StringComparison.Ordinal) != at ||
                at >= init.IndexOf("KeyTable.Init()", StringComparison.Ordinal))
                Fail(results, "奖励策略必须在首次装配前安装一次");
            else Pass(results, "奖励策略在入口安装一次");
            foreach (var file in new[] { "PopupSpeaker", "PopupSpeaker.Drops", "PopupSpeaker.Progress", "GuideTipSpeaker", "AchievementAnnouncer", "ChapterCardAnnouncer" })
            {
                var source = MaskCSharp(File.ReadAllText(Path.Combine(root, "BM", "UI", file + ".cs")));
                if (source.Contains("A11yMod.Features.Reward") || !source.Contains("RewardRules."))
                    Fail(results, file + " 的奖励策略依赖方向错误");
            }
            var progress = MaskCSharp(File.ReadAllText(Path.Combine(root, "BM", "UI", "PopupSpeaker.Progress.cs")));
            if (!Regex.IsMatch(progress, @"const\s+int\s+ProgressCoalesceMs\s*=\s*60\s*;")
                || !Regex.IsMatch(progress, @"\},\s*null,\s*ProgressCoalesceMs,\s*System.Threading.Timeout.Infinite\)"))
                Fail(results, "60 毫秒必须实际传入一次性计时器");
        }
        catch (Exception ex)
        {
            results.Add("失败：源码检查异常：" + ex.GetType().Name + ": " + ex.Message);
        }
        return results;
    }

    static void Pass(List<string> results, string message) => results.Add("通过：" + message);
    static void Fail(List<string> results, string message) => results.Add("失败：" + message);
}