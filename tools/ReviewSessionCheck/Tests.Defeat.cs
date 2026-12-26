using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.BM.Battle;
using WkAccess.BM.UI;

namespace WkAccess.ReviewSessionCheck;

internal static partial class Program
{
    static void ResetBattleHarness(string caseName)
    {
        KeyboardPoller.Stop();
        LoadingTipsSpeaker.Stop();
        ReviewMode.Stop();
        AchievementAnnouncer.Stop();
        DefeatBannerSpeaker.Stop();
        DefeatSpeaker.Stop();
        BGW_GameDB_TestHooks.Reset();
        B1GSUIActorMgr.ActorMgr.Battle = null;
        WkAccess.A11y.UE.WkUtils.World = new UObject();
        SoundHintSpeaker.ClearKills();
        CombatGate.Notified = 0;
        CombatTracker.Notified = 0;
        A11yTolk.ClearCalls();
        BannerHold.ClearBanners();
        MonotonicClock.Set(500_000);
        SpeechHistory.Init(TestEnv.Dir(caseName));
    }

    static void ConfigureBoss(int id = 1001, string name = "黄风大圣", string prefix = "妖王 · ")
    {
        B1Global.GIsBossRushMode = false;
        BGW_GameDB.SlowTime[id] = new TestSlowTimeDesc
        {
            ID = id,
            DefeatUIShowType = BtlB1.EDefeatUIShowType.Show,
            UnitDefeatedType = prefix,
            UIWordId = 0
        };
        BGW_GameDB.Units[id] = new TestUnitInfoDesc { UnitName = name };
    }

    static void ConfigureBossRush(int id = 2001, string name = "二郎显圣真君")
    {
        B1Global.GIsBossRushMode = true;
        BGW_GameDB.BossRush[id] = new TestBossRushDesc
        {
            UnitDefeatType = "连战 · ",
            UIwordID = 0,
            ExtendID = id
        };
        BGW_GameDB.Units[id] = new TestUnitInfoDesc { UnitName = name };
    }

    static void SubscribeBattle()
    {
        DefeatBannerSpeaker.TryInit(new UObject());
        DefeatSpeaker.TryInit(new UObject());
        Check.True(DefeatBannerSpeaker.Subscribed, "DefeatBanner 订阅成功");
        Check.True(DefeatSpeaker.Subscribed, "DefeatSpeaker 订阅成功");
        Check.Equal(1, BPS_GSEventCollection.Instance.SubscriberCount, "击败横幅事件一份订阅");
        Check.Equal(1, BGW_EventCollection.Instance.KilledCount, "被击杀登记事件一份订阅");
    }

    static void RunDefeatCases()
    {
        Case("D01-BossBanner-OneRecordOneBanner", () =>
        {
            ResetBattleHarness("defeat-boss");
            ConfigureBoss();
            SubscribeBattle();
            BPS_GSEventCollection.Instance.RaiseDefeatedStateChange(1001, BtlB1.EDefeatUITriggerType.Normal);
            const string expected = "已击败，妖王 · 黄风大圣";
            Check.Sequence(new[] { expected }, BannerHold.Banners, "普通 Boss 原生横幅播报原文");
            Check.Sequence(new[] { expected }, SnapshotTexts(), "普通 Boss 横幅入库同文且仅一条");
            Check.Equal(0, A11yTolk.Calls.Length, "DefeatBanner 只走既有 BannerHold 出口，不额外直读一遍");
            return $"Boss event→banner '{expected}'×1; same history×1; extra direct speech=0";
        });

        Case("D02-BossRushBanner-OneRecord", () =>
        {
            ResetBattleHarness("defeat-bossrush");
            ConfigureBossRush();
            SubscribeBattle();
            BPS_GSEventCollection.Instance.RaiseDefeatedStateChange(2001, BtlB1.EDefeatUITriggerType.BossRush);
            const string expected = "已击破，连战 · 二郎显圣真君";
            Check.Sequence(new[] { expected }, BannerHold.Banners, "连战击破横幅原文");
            Check.Sequence(new[] { expected }, SnapshotTexts(), "连战击破入库同文仅一条");
            return $"BossRush event→banner '{expected}'×1; history×1";
        });

        Case("D03-TwoBossRoutes-SameBeat-NoDuplicate", () =>
        {
            ResetBattleHarness("defeat-duplicate-route");
            ConfigureBoss();
            B1GSUIActorMgr.ActorMgr.Battle = new DS_IBPC_BattleMainInfoData
            {
                ExtendID = 1001,
                TriggerType = BtlB1.EDefeatUITriggerType.Normal
            };
            SubscribeBattle();
            BPS_GSEventCollection.Instance.RaiseDefeatedStateChange(1001, BtlB1.EDefeatUITriggerType.Normal);
            DefeatBannerSpeaker.OnBannerPlayed("妖王 · 黄风大圣", "已击败");
            BPS_GSEventCollection.Instance.RaiseDefeatedStateChange(1001, BtlB1.EDefeatUITriggerType.Normal);
            Check.Equal(1, BannerHold.Banners.Length, "事件+控件回调+重复事件仍一次横幅");
            Check.Equal(1, SpeechHistory.Count, "同拍两路不重复入历史");
            Check.Equal("已击败，妖王 · 黄风大圣", SpeechHistory.GetAt(0), "去重后原文");
            return "event→widget fallback→event same id within2s: banner1, history1";
        });

        Case("D04-DefeatSpeakerBoss-NoExtraRecord", () =>
        {
            ResetBattleHarness("defeat-speaker-boss");
            ConfigureBoss();
            SubscribeBattle();
            var victim = new AActor
            {
                Name = "黄风大圣",
                Bar = new BUC_UnitBarInfoData { BarType = BtlShare.EBGUBloodBarType.BossBar }
            };
            BGW_EventCollection.Instance.RaiseKilled(victim, new AActor { Name = "玩家" });
            Check.Sequence(new[] { "黄风大圣" }, SoundHintSpeaker.Kills, "击杀登记仍给提示音链");
            Check.Equal(1, CombatGate.Notified, "Boss 仍通知 CombatGate");
            Check.Equal(1, CombatTracker.Notified, "Boss 仍通知 CombatTracker");
            Check.Equal(0, SpeechHistory.Count, "DefeatSpeaker 自身不另记一条击杀");
            Check.Equal(0, BannerHold.Banners.Length, "无横幅时 DefeatSpeaker 不开口");
            BPS_GSEventCollection.Instance.RaiseDefeatedStateChange(1001, BtlB1.EDefeatUITriggerType.Normal);
            Check.Equal(1, BannerHold.Banners.Length, "随后真实横幅读一次");
            Check.Equal(1, SpeechHistory.Count, "Boss 全链路只有横幅这一条");
            Check.Equal("已击败，妖王 · 黄风大圣", SpeechHistory.GetAt(0), "唯一记录=横幅");
            return "killed Boss→DefeatSpeaker side channels only (history0); then banner→history1 total; no extra kill entry";
        });

        Case("D05-OrdinaryKill-SoundHintOnly-NoHistory", () =>
        {
            ResetBattleHarness("defeat-ordinary");
            SubscribeBattle();
            var mob = new AActor
            {
                Name = "巡山小妖",
                Bar = new BUC_UnitBarInfoData { BarType = BtlShare.EBGUBloodBarType.EnemyBar }
            };
            BGW_EventCollection.Instance.RaiseKilled(mob, new AActor { Name = "玩家" });
            Check.Sequence(new[] { "巡山小妖" }, SoundHintSpeaker.Kills, "普通小怪仍只走提示音登记");
            Check.Equal(0, CombatGate.Notified + CombatTracker.Notified, "普通小怪不进 Boss 战斗通知");
            Check.Equal(0, SpeechHistory.Count, "普通击杀绝不入复查历史");
            Check.Equal(0, BannerHold.Banners.Length, "普通击杀无横幅无声");
            Check.Equal(0, A11yTolk.Calls.Length, "普通击杀不产生任何朗读");
            return "EnemyBar mob→SoundHint.NoteKill('巡山小妖') only; history0/speech0/banner0";
        });

        Case("D06-DefeatStop-UnsubscribeAndSilent", () =>
        {
            ResetBattleHarness("defeat-stop");
            ConfigureBoss();
            SubscribeBattle();
            DefeatBannerSpeaker.Stop();
            DefeatSpeaker.Stop();
            Check.Equal(0, BPS_GSEventCollection.Instance.SubscriberCount, "DefeatBanner.Stop 退订");
            Check.Equal(0, BGW_EventCollection.Instance.KilledCount, "DefeatSpeaker.Stop 退订");
            BPS_GSEventCollection.Instance.RaiseDefeatedStateChange(1001, BtlB1.EDefeatUITriggerType.Normal);
            BGW_EventCollection.Instance.RaiseKilled(new AActor { Name = "黄风大圣", Bar = new BUC_UnitBarInfoData { BarType = BtlShare.EBGUBloodBarType.BossBar } }, new AActor());
            Check.Equal(0, SpeechHistory.Count, "Stop 后旧事件不入历史");
            Check.Equal(0, BannerHold.Banners.Length, "Stop 后旧事件不出声");
            Check.Equal(0, SoundHintSpeaker.Kills.Length, "Stop 后旧击杀回调不执行");
            return "Stop both: subscribers0; raised old events→history0/banner0/soundhint0";
        });

        Case("D07-UnshowableBanner-NoEmptyRecord", () =>
        {
            ResetBattleHarness("defeat-none");
            ConfigureBoss(1002, "无声", "妖王 · ");
            BGW_GameDB.SlowTime[1002].DefeatUIShowType = BtlB1.EDefeatUIShowType.None;
            SubscribeBattle();
            BPS_GSEventCollection.Instance.RaiseDefeatedStateChange(1002, BtlB1.EDefeatUITriggerType.Normal);
            Check.Equal(0, BannerHold.Banners.Length, "展示=None 无横幅");
            Check.Equal(0, SpeechHistory.Count, "无横幅不凭空留击杀/空记录");
            return "DefeatUIShowType=None→banner0/history0";
        });
    }
}
