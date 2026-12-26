using UnrealEngine.InputCore;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.BM.UI;
using System.Reflection;

namespace WkAccess.ReviewSessionCheck;

internal static partial class Program
{
    static void RunTeacherCases()
    {
        Case("J01-AssemblyClock", () =>
        {
            Type Variant(string side) => Assembly.LoadFrom(Environment.GetEnvironmentVariable("REVIEW_SESSION_VARIANT_" + side)!)
                .GetType("WkAccess.A11y.SpeechHistory", true)!;
            var a = Variant("A");
            var b = Variant("B");
            var dir = TestEnv.Dir("shared-time");
            StaticCall(a,"Init",dir);
            StaticCall(a,"Add","刚收到的词条");
            StaticCall(a,"Stop");
            StaticCall(b,"Init",dir);
            StaticCall(b,"Add","刚收到的词条");
            Check.Equal(1,StaticGet<int>(b,"Count"),"新程序集计时从头开始也不重复记同文");
            StaticCall(b,"Stop");
            return "A 82000 ms → B 10 ms, shared time unchanged, one entry";
        });
        Case("J02-DirectoryAlias", () =>
        {
            var dir = TestEnv.Dir("mod-dir");
            SpeechHistory.Init(dir);
            SpeechHistory.Add("先前记录");
            SpeechHistory.Stop();
            SpeechHistory.Init(dir + Path.DirectorySeparatorChar);
            Check.Equal("先前记录",SpeechHistory.GetAt(0),"同目录多一个尾部分隔符仍可续看");
            return "same directory, same record";
        });
        Case("J03-OwnershipSlotIsolation", () =>
        {
            var dir = TestEnv.Dir("independent");
            SpeechHistory.Init(dir);
            SpeechHistory.Add("独立目录甲");
            SpeechHistory.Init(dir + ".owner");
            SpeechHistory.Add("独立目录乙");
            SpeechHistory.Init(dir);
            Check.Equal("独立目录甲",SpeechHistory.GetAt(0),"目录甲");
            SpeechHistory.Init(dir + ".owner");
            Check.Equal("独立目录乙",SpeechHistory.GetAt(0),"目录乙与所有权标记互不覆盖");
            return "two independent owners";
        });
        foreach (var close in new[] { false, true })
        {
            Case(close ? "J05-CloseBeforeUp" : "J04-HoldBinding", () =>
            {
                var h = new InputHarness();
                h.Setup();
                int down=0, up=0;
                KeyTable.Add("test.hold","按住",EKeys.Home,()=>down++,fnUp:()=>up++,isHold:true);
                KeyTable.RebuildIndex();
                ReviewMode.Toggle();
                h.Down(EKeys.Home);
                if (close) ReviewMode.Toggle();
                h.Up(EKeys.Home);
                Check.Equal(0,down,"翻阅不能触发改绑动作");
                Check.Equal(0,up,"被复查接管的按键不能触发原动作松手");
                if (!close) ReviewMode.Toggle();
                h.Tap(EKeys.Home);
                Check.True(down==1 && up==1,"退出后完整恢复按下与松开");
                h.Down(EKeys.Home);
                ReviewMode.Toggle();
                h.Up(EKeys.Home);
                Check.True(down==2 && up==2,"进复查前已经按下的动作仍需正常释放");
                KeyboardPoller.Stop();
                return "review 0/0, closed 1/1, earlier hold 1/1";
            });
        }
        Case("J06-LoadingDoubleStart", () =>
        {
            ResetLoadingHarness("double");
            OpenLoadingScreen();
            LoadingTipsSpeaker.Start();
            LoadingTipsSpeaker.TryInit(new UObject());
            Check.Equal(1, GameFrameTick.Count,"连续启动只能保留一个加载页回调");
            Check.Equal(1, BGW_EventCollection.Instance.LoadingOpenCount,"开屏事件不叠加");
            LoadingTipsSpeaker.Stop();
            Check.Equal(0,GameFrameTick.Count,"关闭后没有悬挂回调");
            return "Start twice → 1, Stop → 0";
        });
        foreach (var source in new[]{"Tick","Close","Open"})
        {
            Case("J0" + (source=="Tick"?7:source=="Close"?8:9) + "-Late" + source, () =>
            {
                ResetLoadingHarness("late-" + source);
                OpenLoadingScreen();
                var entry = ((IEnumerable<GameFrameTick.Entry>)GetPrivate(typeof(GameFrameTick), "_entries")!).Single();
                var staleClose=(b1.EventDelDefine.Del_Void)GetPrivate(typeof(LoadingTipsSpeaker),"_onClose")!;
                var staleOpen=(b1.EventDelDefine.Del_Void)GetPrivate(typeof(LoadingTipsSpeaker),"_onOpen")!;
                LoadingTipsSpeaker.Stop();
                StageLoading("新标题","新正文");
                OpenLoadingScreen();
                if (source=="Tick") entry.Callback();
                if (source=="Close") staleClose();
                if (source=="Open")
                {
                    BGW_EventCollection.Instance.RaiseLoadingClose();
                    staleOpen();
                    GameFrameTick.RunAll();
                    Check.Equal(0,SpeechHistory.Count,"旧开屏不能重新打开本轮已关闭的加载卡");
                    BGW_EventCollection.Instance.RaiseLoadingOpen();
                }
                Check.Equal(0,SpeechHistory.Count,"旧回调不能抢读新卡");
                Check.Equal(0,A11yTolk.Calls.Length,"旧回调不能出声");
                GameFrameTick.RunAll();
                Check.Equal("新标题。新正文",SpeechHistory.GetAt(0),"旧关屏不能关掉新卡");
                Check.Equal(1,A11yTolk.Calls.Length,"新卡只读一次");
                LoadingTipsSpeaker.Stop();
                return "old " + source + " silent, current card once";
            });
        }
        Case("J12-NoReviewLogText", () =>
        {
            PrepareReview("no-text-in-review-log",0);
            const string privateText = "专用于复查的测试文本";
            SpeechHistory.Add(privateText);
            ReviewMode.Toggle();
            ReviewMode.ReadCurrent();
            Check.Equal(privateText,LastSpeech(),"重读原文");
            Check.False(A11yLog.Lines.Any(x=>x.Contains(privateText)),"复查模块不把历史全文再写入日志");
            ReviewMode.Stop();
            return "history and reread emit no verbatim log";
        });
        Case("J11-QuietAndResidual", () =>
        {
            ResetLoadingHarness("residual");
            StageLoading("同卡","不变的文字");
            LoadingTipsSpeaker.Start();
            LoadingTipsSpeaker.TryInit(new UObject());
            BGW_EventCollection.Instance.RaiseLoadingOpen();
            MonotonicClock.Advance(299);
            GameFrameTick.RunAll();
            Check.Equal(0,SpeechHistory.Count,"299ms 未记");
            MonotonicClock.Advance(1);
            GameFrameTick.RunAll();
            Check.Equal(1,SpeechHistory.Count,"300ms 首次记录");
            BGW_EventCollection.Instance.RaiseLoadingClose();
            BGW_EventCollection.Instance.RaiseLoadingOpen();
            MonotonicClock.Advance(2999);
            GameFrameTick.RunAll();
            Check.Equal(1,A11yTolk.Calls.Length,"2999ms 残影未读");
            MonotonicClock.Advance(1);
            GameFrameTick.RunAll();
            Check.Equal(2,A11yTolk.Calls.Length,"3000ms 原有同卡补念");
            Check.Equal(1,SpeechHistory.Count,"相邻同文5秒内只记一次");
            LoadingTipsSpeaker.Stop();
            return "299/300 ms and 2999/3000 ms; speech 2, history 1";
        });
        Case("J10-LateInit", () =>
        {
            ResetLoadingHarness("late-init");
            LoadingTipsSpeaker.TryInit(new UObject());
            Check.Equal(0,BGW_EventCollection.Instance.LoadingOpenCount,"卸载后迟到的初始化不能重挂事件");
            return "no subscription after stop";
        });
    }
}
