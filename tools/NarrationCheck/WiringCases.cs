using HarmonyLib;
using WkAccess.A11y;
using WkAccess.BM.UI;

// 联合回放使用生产事件和订阅入口。游戏提供的媒体与字幕状态由本工具模拟。
internal static class WiringCases
{
    static int SubscriberCount => typeof(StoryMediaSignals)
        .GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
        .Where(f => typeof(Delegate).IsAssignableFrom(f.FieldType))
        .Sum(f => (f.GetValue(null) as Delegate)?.GetInvocationList().Length ?? 0);

    private static void ResetStudentOne()
    {
        Harness.Stories.Clear();
        Harness.ActiveMovies.Clear();
        Harness.MediaActive = false;
        CgSpeaker.CameraSequence = 0;
        CgSpeaker.CameraReleased = false;
    }

    private static void InstallAndApply()
    {
        ResetStudentOne();
        NarrationStoryWiring.Install();
        Check.True(NarrationStory.Bound, "安装后只读事实端口已绑定");
        Check.Equal(10, SubscriberCount, "十个剧情/媒体/暂停通知逐项订阅");
        Check.Equal(1, SubtitleSpeaker.CaptionSubscribers, "字幕显示/隐藏通知一次");
        Check.Equal(1, SubtitleSpeaker.DestroyedSubscribers, "字幕页销毁通知一次");
        Harness.Patcher = new Harmony("WkAccess.NarrationCheck");
        AudioDescriptionHandler.Apply(Harness.Patcher, Harness.ModRoot);
        Check.True(AudioDescriptionHandler.Available, "镜像真实素材加载");
    }

    internal static void Run()
    {
        Program.Case("W01", "镜像实际接线入口：StoryMediaSignals/StoryEvents/CgSpeaker -> 联合适配 -> 真实口述输出与FeedbackLine", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            InstallAndApply();
            Check.True(AudioDescriptionHandler.OpeningTrial && AudioDescriptionHandler.PrologueTrial, "真实完整序章已加载");
            var r = ChapterCases.Row("chapters.tsv", "start", 10101201);
            Harness.Stories.Add((10101201, 1));
            CgSpeaker.CameraSequence = 10101201;
            CgSpeaker.CameraReleased = false;
            Harness.InstallFeedback();
            StoryMediaSignals.NotifyStoryBoundary(10101201, 1, true);
            Check.True(Harness.Feedback.Count == 1 && Harness.Feedback[0].EndsWith("kind=story id=10101201 instance=1 event=open", StringComparison.Ordinal), "学生1故事边界事件经联合适配送入真实FeedbackLine");
            var m = ChapterCases.FixedMovie(10101201, r[2], int.Parse(r[3]));
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            System.Threading.Thread.Sleep(100);
            ChapterCases.Pump(m, 300, 10100);
            m.Player.Position = 10.8; Harness.Advance(300);
            Check.Sequence(new[] { r[8] }, A11yTolk.Spoken.Select(s => s.Text), "真实镜像接线后读到批准正文");
            StoryMediaSignals.NotifyClosed(10101201, 1);
            Check.Equal(0, GameFrameTick.Entries.Count, "Closed信号经接线路撤销片段任务");
            Check.True(Harness.Feedback.Any(l => l.Contains("event=end last=10800", StringComparison.Ordinal)), "关闭边界同一路径发出");
        });

        Program.Case("W02", "镜像实际字幕入口：SubtitleSpeaker.StoryCaption显示/隐藏经联合订阅驱动条件缺口首句", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            InstallAndApply();
            var rows = CatalogCases.Lines("chapter-gaps.tsv").Select(l => l.Split('\t')).Where(r => r[1] == "10210051").ToList();
            var r = rows[0];
            int show = int.Parse(r[10]), hide = int.Parse(r[11]);
            Harness.Stories.Add((10210051, 1));
            CgSpeaker.CameraSequence = 10210051;
            var m = ChapterCases.FixedMovie(10210051, r[2], int.Parse(r[3]));
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            var item = new VISubfixItem { Showing = true };
            item.Anchor = item.Text = r[9];
            m.Player.Position = (show + 1) / 1000.0;
            SubtitleSpeaker.Raise(item, true);
            Harness.Advance(0);
            Check.Equal(0, GameFrameTick.Entries.Count, "显示通知只候选，不立即起定时任务");
            item.Showing = false;
            m.Player.Position = (hide + 1) / 1000.0;
            SubtitleSpeaker.Raise(item, false);
            Harness.Advance(0);
            Check.Equal(1, GameFrameTick.Count("A08 chapter"), "真实字幕hide通知+已见show通知配对后arm");
            System.Threading.Thread.Sleep(120);
            for (int ms = 36800; ms <= 37000 && GameFrameTick.Count("A08 chapter") > 0; ms += 300)
            {
                m.Player.Position = ms / 1000.0;
                Harness.Advance(300);
            }
            Check.Sequence(new[] { r[8] }, A11yTolk.Spoken.Select(s => s.Text), "通过真实字幕通知链命中条件缺口首句");
            SubtitleSpeaker.RaiseDestroyed(item.Page);
            Check.Equal(0, A11yLog.Warnings.Count, "接线无故障警告");
        });

        Program.Case("W03", "镜像重复接线幂等；Remove清零退订并解除事实端口；重新接线恢复且旧回调不响", () =>
        {
            AudioDescriptionHandler.SetNarrationEnabled(false);
            InstallAndApply();
            int media = SubscriberCount, cap = SubtitleSpeaker.CaptionSubscribers, destroyed = SubtitleSpeaker.DestroyedSubscribers;
            NarrationStoryWiring.Install();
            Check.Equal(media, SubscriberCount, "重复Install不叠加剧情订阅");
            Check.Equal(cap, SubtitleSpeaker.CaptionSubscribers, "重复Install不叠加字幕订阅");
            Check.Equal(destroyed, SubtitleSpeaker.DestroyedSubscribers, "重复Install不叠加销毁订阅");
            var r = ChapterCases.Row("chapters.tsv", "start", 10101201);
            Harness.Stories.Add((10101201, 1)); CgSpeaker.CameraSequence = 10101201;
            var m = ChapterCases.FixedMovie(10101201, r[2], int.Parse(r[3]));
            m.Move(EMoviePlayState.StartSequencePlaying); Harness.Advance(0);
            Check.True(GameFrameTick.Entries.Count > 0, "卸载前片段内确有任务");
            AudioDescriptionHandler.Stop();
            NarrationStoryWiring.Remove();
            Check.Equal(0, SubscriberCount, "Remove退净10个剧情通知");
            Check.Equal(0, SubtitleSpeaker.CaptionSubscribers, "Remove退净字幕通知");
            Check.Equal(0, SubtitleSpeaker.DestroyedSubscribers, "Remove退净销毁通知");
            Check.True(!NarrationStory.Bound, "Remove解除事实端口");
            Check.Equal(0, GameFrameTick.Entries.Count, "Stop已撤销旧任务");
            StoryMediaSignals.NotifyStoryBoundary(10101201, 1, true);
            StoryMediaSignals.NotifyClosed(10101201, 1);
            StoryMediaSignals.NotifyReset();
            Check.Equal(0, A11yTolk.Spoken.Count, "卸载后迟到静态通知不构成输出");
            Check.Equal(1, Harness.Devices.Count, "仅保留共享设备：卸载后不创建音频设备");
            Check.True(!NarrationAudio.IsPlaying && Harness.LastDevice.PeakOfFrames(512) == 0, "共享设备静音");
            NarrationStoryWiring.Install();
            Check.Equal(10, SubscriberCount, "重新Install恢复正常订阅数");
            Harness.Patcher = new Harmony("WkAccess.NarrationCheck");
            AudioDescriptionHandler.Apply(Harness.Patcher, Harness.ModRoot);
            m.Move(EMoviePlayState.StartSequencePlaying); Harness.Advance(0); System.Threading.Thread.Sleep(100);
            ChapterCases.Pump(m, 300, 10100); m.Player.Position = 10.8; Harness.Advance(300);
            Check.Sequence(new[] { r[8] }, A11yTolk.Spoken.Select(s => s.Text), "重新联合接线后可重新口述");
            AudioDescriptionHandler.Stop();
            NarrationStoryWiring.Remove();
            Check.Equal(0, SubscriberCount + SubtitleSpeaker.CaptionSubscribers + SubtitleSpeaker.DestroyedSubscribers, "场景收尾全部退订");
        });
    }
}
