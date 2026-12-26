using System.Diagnostics;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.BM.Features.Reward;
using WkAccess.BM.UI;

namespace WkAccess.ReviewSessionCheck;

internal static partial class Program
{
    static bool WaitUntil(Func<bool> predicate, int timeoutMs = 2000)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (predicate()) return true;
            Thread.Sleep(5);
        }
        return predicate();
    }

    static void ResetAchievementHarness(string caseName)
    {
        KeyboardPoller.Stop();
        LoadingTipsSpeaker.Stop();
        ReviewMode.Stop();
        AchievementAnnouncer.Stop();
        GameDBRuntime.Achievements.Clear();
        RewardRules.Achievements.MergeWindowMs = 30;
        A11yTolk.ClearCalls();
        BannerHold.ClearBanners();
        MonotonicClock.Set(400_000);
        SpeechHistory.Init(TestEnv.Dir(caseName));
    }

    static void RunAchievementCases()
    {
        Case("A01-SingleAchievement-SameSpokenAndRecorded", () =>
        {
            ResetAchievementHarness("achievement-single");
            GameDBRuntime.Achievements[1] = "齐天";
            AchievementAnnouncer.Start();
            AchievementAnnouncer.NotifyCompleted(1);
            Check.True(WaitUntil(() => A11yTolk.Calls.Length == 1), "成就应在一次性延时后开口一次");
            Check.Sequence(new[] { "成就达成：齐天" }, A11yTolk.Calls.Select(c => c.Text), "单条成就实际播报");
            Check.False(A11yTolk.Calls[0].Interrupt, "沿用成就排队朗读 interrupt=false");
            Check.Sequence(new[] { "成就达成：齐天" }, SnapshotTexts(), "一条成就只记一条相同整句");
            return "id1→'成就达成：齐天' spoken×1, recorded same×1, interrupt=false";
        });

        Case("A02-MultipleAchievements-MergedOneEntry", () =>
        {
            ResetAchievementHarness("achievement-batch");
            GameDBRuntime.Achievements[1] = "齐天";
            GameDBRuntime.Achievements[2] = "斗战";
            GameDBRuntime.Achievements[3] = "行者";
            AchievementAnnouncer.Start();
            AchievementAnnouncer.NotifyCompleted(1);
            AchievementAnnouncer.NotifyShown(2);
            AchievementAnnouncer.NotifyUnlocked(3);
            Check.True(WaitUntil(() => A11yTolk.Calls.Length == 1), "三条同窗成就合为一次开口");
            Thread.Sleep(90);
            Check.Sequence(new[] { "成就达成：齐天、斗战、行者" }, A11yTolk.Calls.Select(c => c.Text), "实际合句原文");
            Check.Sequence(new[] { "成就达成：齐天、斗战、行者" }, SnapshotTexts(), "合句只入一条、不拆成三声三条");
            return "three hooks in window→'成就达成：齐天、斗战、行者' spoken×1, recorded×1";
        });

        Case("A03-DuplicateAchievementHooks-One", () =>
        {
            ResetAchievementHarness("achievement-duplicate");
            GameDBRuntime.Achievements[7] = "火眼金睛";
            AchievementAnnouncer.Start();
            AchievementAnnouncer.NotifyCompleted(7);
            AchievementAnnouncer.NotifyShown(7);
            AchievementAnnouncer.NotifyUnlocked(7);
            Check.True(WaitUntil(() => A11yTolk.Calls.Length == 1), "同 id 多钩子只开口一次");
            Thread.Sleep(90);
            Check.Equal(1, A11yTolk.Calls.Length, "同 id 三钩子仍一次朗读");
            Check.Equal(1, SpeechHistory.Count, "同 id 三钩子仍一条历史");
            Check.Equal("成就达成：火眼金睛", SpeechHistory.GetAt(0), "记录原文");
            return "same id via 3 hooks: speech1, history1";
        });

        Case("A04-MissingOrEmptyName-SilentNoRecord", () =>
        {
            ResetAchievementHarness("achievement-missing");
            GameDBRuntime.Achievements[9] = "";
            AchievementAnnouncer.Start();
            AchievementAnnouncer.NotifyCompleted(9);      // present but empty
            AchievementAnnouncer.NotifyCompleted(10);     // table miss
            Thread.Sleep(150);
            Check.Equal(0, A11yTolk.Calls.Length, "无名/表缺失不播报");
            Check.Equal(0, SpeechHistory.Count, "无名/表缺失不留空记录");
            return "empty name + missing desc → speech0, history0 (wait150ms)";
        });

        Case("A05-Stop-PendingDelayStale", () =>
        {
            ResetAchievementHarness("achievement-stop");
            GameDBRuntime.Achievements[21] = "停前";
            GameDBRuntime.Achievements[22] = "重启后";
            AchievementAnnouncer.Start();
            AchievementAnnouncer.NotifyCompleted(21);
            AchievementAnnouncer.Stop();
            Thread.Sleep(140);
            Check.Equal(0, A11yTolk.Calls.Length, "Stop后旧500ms任务不得开口");
            Check.Equal(0, SpeechHistory.Count, "Stop后旧任务不得写历史");
            AchievementAnnouncer.Start();
            AchievementAnnouncer.NotifyCompleted(22);
            Check.True(WaitUntil(() => A11yTolk.Calls.Length == 1), "重启后新成就正常发声");
            Check.Sequence(new[] { "成就达成：重启后" }, A11yTolk.Calls.Select(c => c.Text), "新轮只见新成就");
            Check.Sequence(new[] { "成就达成：重启后" }, SnapshotTexts(), "新轮历史也只有新成就");
            return "queued→Stop: stale task 0 speech/0 record; Start+new→only '重启后' once";
        });

        Case("A06-StartAgain-OldSessionSuperseded", () =>
        {
            ResetAchievementHarness("achievement-reinit");
            GameDBRuntime.Achievements[31] = "旧轮";
            GameDBRuntime.Achievements[32] = "新轮";
            AchievementAnnouncer.Start();
            AchievementAnnouncer.NotifyCompleted(31);
            AchievementAnnouncer.Start();                 // 同实例再次初始化：旧 session/ticket 作废
            Thread.Sleep(100);
            Check.Equal(0, A11yTolk.Calls.Length, "重复 Start 后旧延时不得复活");
            Check.Equal(0, SpeechHistory.Count, "重复 Start 旧任务不写历史");
            AchievementAnnouncer.NotifyCompleted(32);
            Check.True(WaitUntil(() => A11yTolk.Calls.Length == 1), "重复 Start 后新任务只有一次");
            Check.Sequence(new[] { "成就达成：新轮" }, A11yTolk.Calls.Select(c => c.Text), "只发新轮");
            Check.Sequence(new[] { "成就达成：新轮" }, SnapshotTexts(), "历史只有新轮一条");
            return "Notify old→Start again supersedes session/ticket; stale emits0; new id emits1 and record1";
        });
    }
}
