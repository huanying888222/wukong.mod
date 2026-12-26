using WkAccess.A11y;
using WkAccess.BM.UI;

internal static class FeedbackCases
{
    internal static void Run()
    {
        Program.Case("E01", "FeedbackLine无订阅者：不拼测试文本、不写普通日志，正常口述照常", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            var m = OpeningCases.Opening();
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            OpeningCases.TickTo(m, 0.3); OpeningCases.TickTo(m, 0.6); OpeningCases.TickTo(m, 0.9);
            Check.Equal(1, A11yTolk.Spoken.Count, "实际口述成功");
            Check.Equal(0, Harness.Feedback.Count, "没有订阅者时未发反馈行");
            Check.Equal(0, A11yLog.Infos.Count, "未向普通Info日志旁路写口述记录");
            Check.Equal(0, A11yLog.Warnings.Count, "正常播放无警告");
        });

        Program.Case("E02", "FeedbackLine订阅后可校验的单行覆盖真实边界/时间/资源/结果，且不写普通日志", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            Harness.InstallFeedback();
            var r = ChapterCases.Row("chapters.tsv", "start", 10101201);
            AudioDescriptionHandler.StoryBoundary(10101201, 1, true);
            var m = ChapterCases.FixedMovie(10101201, r[2], int.Parse(r[3]));
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            System.Threading.Thread.Sleep(100);
            ChapterCases.Pump(m, 300, 10100);
            m.Player.Position = 10.8;
            Harness.Advance(300);
            AudioDescriptionHandler.Closed(10101201, 1);
            Check.Equal(1, A11yTolk.Spoken.Count, "订阅反馈不影响正常文字口述");
            Check.True(Harness.Feedback.Count >= 5, "至少含边界/开始/命中/结束/统计");
            foreach (string line in Harness.Feedback)
            {
                Check.True(line.StartsWith("[Description] chapter ", StringComparison.Ordinal), "协作版通道前缀");
                Check.True(line.Length <= 1024, "正文单行长度不超原导出解析器1024上限");
                Check.True(line.IndexOf('\n') < 0 && line.IndexOf('\r') < 0, "严格单行不含换行");
                Check.True(line.Contains($"asset={r[2]}", StringComparison.Ordinal) || line.Contains("kind=story", StringComparison.Ordinal) ||
                    line.Contains("cue=", StringComparison.Ordinal) || line.Contains("samples=", StringComparison.Ordinal) || line.Contains("last=", StringComparison.Ordinal), "只包含允许的记录类别字段");
            }
            Check.Equal("[Description] chapter kind=story id=10101201 instance=1 event=open", Harness.Feedback[0], "故事边界");
            Check.True(Harness.Feedback.Any(l => l.Contains("kind=start id=10101201 instance=1 event=begin ms=0 length=97150 lang=zh-Hans", StringComparison.Ordinal)), "真实开始位置/长度/语言/资源");
            Check.True(Harness.Feedback.Any(l => l.Contains("kind=start id=10101201 instance=1 cue=10707 at=10800 result=reader", StringComparison.Ordinal)), "真实命中结果");
            Check.True(Harness.Feedback.Any(l => l.Contains("event=end last=10800", StringComparison.Ordinal)), "真实结束边界");
            Check.True(Harness.Feedback.Any(l => l.Contains("samples=", StringComparison.Ordinal) && l.Contains("meanUs=", StringComparison.Ordinal)), "处理耗时统计允许类别");
            Check.Equal(0, A11yLog.Infos.Count, "订阅后反馈只走FeedbackLine，不写普通Info日志");
            Check.Equal(0, A11yLog.Warnings.Count, "正常反馈无警告");
        });

        Program.Case("E03", "FeedbackLine订阅者抛错不影响口述、不改变结果、不重复输出", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            Harness.Apply();
            Harness.InstallFeedback();
            Harness.FeedbackSink = _ => throw new InvalidOperationException("subscriber failure");
            var m = OpeningCases.Opening();
            AudioDescriptionHandler.StoryBoundary(10101201, 1, true);
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            OpeningCases.TickTo(m, 0.3); OpeningCases.TickTo(m, 0.6); OpeningCases.TickTo(m, 0.9);
            Check.Equal(1, A11yTolk.Spoken.Count, "订阅者异常被隔离，读屏句照常一次");
            Check.True(Harness.Feedback.Count >= 1, "订阅者先收到该行才抛，仍算真实发出");
            AudioDescriptionHandler.StoryBoundary(DescriptionBank.TrialSequence, 0, true);
            Check.True(Harness.Feedback.All(l => !l.Contains("kind=story id=1101011", StringComparison.Ordinal)), "序章试播不冒充章节故事边界");
        });
    }
}
