using System.Reflection;
using UnrealEngine.SlateCore;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.BM.UI;

namespace WkAccess.ReviewSessionCheck;

internal static partial class Program
{
    static readonly BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;

    static void SetPrivate(Type type, string name, object? value)
    {
        var field = type.GetField(name, PrivateStatic) ?? throw new CheckFailed($"找不到私有字段 {type.Name}.{name}");
        field.SetValue(null, value);
    }

    static object? GetPrivate(Type type, string name)
    {
        var field = type.GetField(name, PrivateStatic) ?? throw new CheckFailed($"找不到私有字段 {type.Name}.{name}");
        return field.GetValue(null);
    }

    sealed class TipScene
    {
        public UUserWidget Card = null!;
        public UTextBlock? Title;
        public URichTextBlock? Body;
    }

    static void ResetLoadingHarness(string caseName)
    {
        KeyboardPoller.Stop();
        ReviewMode.Stop();
        LoadingTipsSpeaker.Stop();
        GameFrameTick.Reset();
        UObjectHash.Reset();
        BGWGameInstanceCS.Current.Type = global::b1.Plugins.AsyncLoadingScreen.EGSLoadingScreenType.Normal;
        A11yTolk.ClearCalls();
        BannerHold.ClearBanners();
        foreach (string name in new[]
        {
            "_card", "_titleW", "_descW", "_lastScreenText", "_nextFindMs", "_foundLogged", "_notFoundLogged",
            "_nameMismatchLogged", "_hiddenLogged", "_residualLogged", "_spokeEver", "_openMs"
        })
        {
            var f = typeof(LoadingTipsSpeaker).GetField(name, PrivateStatic);
            if (f == null) continue;
            f.SetValue(null, f.FieldType == typeof(string) ? "" :
                f.FieldType == typeof(bool) ? false :
                f.FieldType == typeof(long) ? 0L :
                f.FieldType == typeof(int) ? 0 : null);
        }
        MonotonicClock.Set(300_000);
        SpeechHistory.Init(TestEnv.Dir(caseName));
    }

    static TipScene StageLoading(string title, string body, bool titleVisible = true, bool bodyVisible = true)
    {
        var card = new UUserWidget { ClassName = "BUI_LoadingV2", WidgetName = "BUI_LoadingV2_C" };
        var titleW = new UTextBlock { WidgetName = "TitleTxt", Raw = title, OwnerParent = card, Visibility = titleVisible ? ESlateVisibility.Visible : ESlateVisibility.Collapsed };
        var descW = new URichTextBlock { WidgetName = "TipsTxt", Raw = body, OwnerParent = card, Visibility = bodyVisible ? ESlateVisibility.Visible : ESlateVisibility.Collapsed };
        UObjectHash.Register(card, titleW, descW);
        return new TipScene { Card = card, Title = titleW, Body = descW };
    }

    static void OpenLoadingScreen()
    {
        LoadingTipsSpeaker.Start();
        LoadingTipsSpeaker.TryInit(new UObject());
        Check.Equal(1, GameFrameTick.Count, "Start 后加载 Tick 登记数");
        Check.Equal(1, BGW_EventCollection.Instance.LoadingOpenCount, "TryInit 后开屏订阅数");
        BGW_EventCollection.Instance.RaiseLoadingOpen();
        SetPrivate(typeof(LoadingTipsSpeaker), "_spokeEver", true);
    }

    static void RunLoadingTipCases()
    {
        Case("L00-FirstOpenQuietWindow", () =>
        {
            ResetLoadingHarness("loading-quiet");
            StageLoading("首屏", "尚在静默窗的正文");
            LoadingTipsSpeaker.Start();
            LoadingTipsSpeaker.TryInit(new UObject());
            BGW_EventCollection.Instance.RaiseLoadingOpen();
            GameFrameTick.RunAll();
            Check.Equal(0, A11yTolk.Calls.Length, "首开不足300ms不抢读");
            Check.Equal(0, SpeechHistory.Count, "静默窗不入历史");
            MonotonicClock.Advance(301);
            GameFrameTick.RunAll();
            Check.Equal(1, A11yTolk.Calls.Length, "模拟时间推进过300ms后读一次");
            Check.Equal("首屏。尚在静默窗的正文", A11yTolk.Calls[0].Text, "静默窗后的原文");
            Check.Equal("首屏。尚在静默窗的正文", SnapshotTexts().Single(), "同时入历史");
            LoadingTipsSpeaker.Stop();
            return "t<300ms:0 speech/0 record; _openMs=now-301→1 speech and identical 1 history entry";
        });

        Case("L01-TitleBody-SameOnce", () =>
        {
            ResetLoadingHarness("loading-title-body");
            StageLoading("道行", "<LoadingTips_Desc_KW>雷蛰</> 可克 火");
            OpenLoadingScreen();
            GameFrameTick.RunAll();
            const string expected = "道行。雷蛰 可克 火";
            Check.Sequence(new[] { expected }, A11yTolk.Calls.Select(c => c.Text), "普通贴士实际播报");
            Check.Equal(1, A11yTolk.Calls.Length, "只朗读一次，历史不额外开口");
            Check.False(A11yTolk.Calls[0].Interrupt, "沿用加载贴士排队朗读 interrupt=false");
            Check.Sequence(new[] { expected }, SnapshotTexts(), "历史正文=实际播报原文");
            LoadingTipsSpeaker.Stop();
            return $"spoken=[{expected}]×1; recorded same×1; interrupt=false";
        });

        Case("L02-NoTitle-BodyOnly", () =>
        {
            ResetLoadingHarness("loading-no-title");
            StageLoading("", "没有标题也照原文读正文");
            OpenLoadingScreen();
            GameFrameTick.RunAll();
            Check.Sequence(new[] { "没有标题也照原文读正文" }, A11yTolk.Calls.Select(c => c.Text), "无标题不补人工前缀");
            Check.Sequence(new[] { "没有标题也照原文读正文" }, SnapshotTexts(), "无标题历史=正文");
            LoadingTipsSpeaker.Stop();
            return "title='' → spoken/body record='没有标题也照原文读正文' (no artificial title)";
        });

        Case("L03-HiddenBody-Silent", () =>
        {
            ResetLoadingHarness("loading-hidden");
            StageLoading("不该读的标题", "隐藏正文", bodyVisible: false);
            OpenLoadingScreen();
            GameFrameTick.RunAll();
            Check.Equal(0, A11yTolk.Calls.Length, "正文控件Collapsed不读");
            Check.Equal(0, SpeechHistory.Count, "隐藏不记历史");
            LoadingTipsSpeaker.Stop();
            return "desc Visibility=Collapsed → speech=0, history=0";
        });

        Case("L04-SameFrame-NoDuplicate", () =>
        {
            ResetLoadingHarness("loading-same-frame");
            StageLoading("重复帧", "同一贴士连续多拍");
            OpenLoadingScreen();
            GameFrameTick.RunAll();
            GameFrameTick.RunAll();
            GameFrameTick.RunAll();
            Check.Sequence(new[] { "重复帧。同一贴士连续多拍" }, A11yTolk.Calls.Select(c => c.Text), "同屏多拍只读一次");
            Check.Equal(1, SpeechHistory.Count, "同屏多拍只记一条");
            LoadingTipsSpeaker.Stop();
            return "3 ticks same text → 1 speech, 1 history";
        });

        Case("L05-TitleBodyChanged-SecondTip", () =>
        {
            ResetLoadingHarness("loading-second-card");
            var s = StageLoading("第一张", "旧正文");
            OpenLoadingScreen();
            GameFrameTick.RunAll();
            s.Title!.Raw = "第二张";
            s.Body!.Raw = "<Tag>新正文</> 跟上";
            GameFrameTick.RunAll();
            Check.Sequence(new[] { "第一张。旧正文", "第二张。新正文 跟上" }, A11yTolk.Calls.Select(c => c.Text), "同屏换卡按原文各一次");
            Check.Sequence(new[] { "第二张。新正文 跟上", "第一张。旧正文" }, SnapshotTexts(), "历史新到旧两条");
            LoadingTipsSpeaker.Stop();
            return "card1→2 spoken once each; history newest-first [card2,card1]";
        });

        Case("L06-BossRushNarration-NotRecorded", () =>
        {
            ResetLoadingHarness("loading-bossrush");
            BGWGameInstanceCS.Current.Type = global::b1.Plugins.AsyncLoadingScreen.EGSLoadingScreenType.BossRush;
            var card = new UUserWidget { ClassName = "BUI_LoadingV2", WidgetName = "BUI_LoadingV2_C" };
            UWidget[] parts =
            {
                new UTextBlock { WidgetName = "TxtNameRechallenge", Raw = "二郎显圣真君", OwnerParent = card },
                new UTextBlock { WidgetName = "TxtDifficultyTitleRechallenge", Raw = "难度：复战", OwnerParent = card },
                new UTextBlock { WidgetName = "TxtDifficultyDescRechallenge", Raw = "“泼怪物一难，再战二郎神君。”", OwnerParent = card }
            };
            UObjectHash.Register(new UObject[] { card }.Concat(parts).ToArray());
            OpenLoadingScreen();
            GameFrameTick.RunAll();
            const string expected = "二郎显圣真君。难度：复战。泼怪物一难，再战二郎神君。";
            Check.Sequence(new[] { expected }, A11yTolk.Calls.Select(c => c.Text), "连战/复战特别读法原样保留");
            Check.Equal(0, SpeechHistory.Count, "只说书旁白不入普通加载贴士复查");
            GameFrameTick.RunAll();
            Check.Equal(1, A11yTolk.Calls.Length, "旁白同屏仍只一次");
            LoadingTipsSpeaker.Stop();
            return $"BossRush narration spoken×1 ({expected}); history=0";
        });

        Case("L07-Stop-OldTickAndEventsSilent", () =>
        {
            ResetLoadingHarness("loading-stop");
            StageLoading("停前", "停前正文");
            OpenLoadingScreen();
            GameFrameTick.RunAll();
            Check.Equal(1, SpeechHistory.Count, "停前一条");
            // 直接取登记时正式方法生成的委托来模拟旧表残留回调；Stop 后它也必须自己静默。
            // 从上一次 RunAll 的登记表里取出唯一真实委托：通过反射访问私有静态表。
            var entriesObj = typeof(GameFrameTick).GetField("_entries", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
            var entry = ((System.Collections.IEnumerable)entriesObj).Cast<GameFrameTick.Entry>().Single();
            Action oldCallback = entry.Callback;
            LoadingTipsSpeaker.Stop();
            Check.Equal(0, GameFrameTick.Count, "Stop 摘掉每帧泵登记");
            Check.Equal(0, BGW_EventCollection.Instance.LoadingOpenCount + BGW_EventCollection.Instance.LoadingCloseCount + BGW_EventCollection.Instance.LoadingWaitCount, "Stop 退订三类加载事件");
            A11yTolk.ClearCalls();
            oldCallback();
            BGW_EventCollection.Instance.RaiseLoadingOpen();
            BGW_EventCollection.Instance.RaiseLoadingClose();
            Check.Equal(0, A11yTolk.Calls.Length, "旧 Tick 委托/旧游戏事件在 Stop 后不再出声");
            Check.Equal(1, SpeechHistory.Count, "Stop 后不再入历史");
            return "after Stop: tick registry0, event subscribers0; invoking old callback and raising events→0 speech/0 new record";
        });

        Case("L08-StopRestart-SingleRegistry-NewTip", () =>
        {
            ResetLoadingHarness("loading-restart");
            var s = StageLoading("第一次", "第一次正文");
            OpenLoadingScreen();
            GameFrameTick.RunAll();
            LoadingTipsSpeaker.Stop();
            s.Title!.Raw = "重启后";
            s.Body!.Raw = "重启后的新正文";
            OpenLoadingScreen();
            Check.Equal(1, GameFrameTick.Count, "Stop+Start 后只有一份新 Tick");
            Check.Equal(1, BGW_EventCollection.Instance.LoadingOpenCount, "Stop+Start 后只有一份开屏订阅");
            GameFrameTick.RunAll();
            Check.Sequence(new[] { "第一次。第一次正文", "重启后。重启后的新正文" }, A11yTolk.Calls.Select(c => c.Text), "重启读新贴士，不叠读");
            Check.Sequence(new[] { "重启后。重启后的新正文", "第一次。第一次正文" }, SnapshotTexts(), "历史跨同进程Stop/Start保留两条");
            LoadingTipsSpeaker.Stop();
            return "Stop→Start: tickCount1, openSubscribers1; new card spoken once; history has both";
        });
    }
}
