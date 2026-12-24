using System.Threading;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case1802()
    {
        UseTolk();
        SetupBasic();
        Input("Tolk备用下BannerHold.SpeakBanner(已击败Boss)占用；50号提示。横幅压住旧句与无关被动依次进入Tolk暂存；不释放占用，直接按卸载序列停收并放行迟到工作");
        Expect("停止前复查保留；占用中旧句被丢弃且零Tolk实收；卸载不放闸不补念，停止后零新增复查");

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "横幅压住旧句" };
        p.PageID = (int)EnPageID.SimpleTips;
        GSG.UIMgr!.Show(p);

        BannerHold.SpeakBanner("已击败Boss");
        NeedTolkReceives("已击败Boss");

        PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);
        PassiveSpeech.Announce("无关被动消息");
        Need(Of("tolk-held").Count == 2, "横幅占用期间两条被动应暂存");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。横幅压住旧句");
        NeedRoutes(("GeneralPopup", "提示。横幅压住旧句"));
        RecordSnapshot("停止前 history-call=1，旧句已被Tolk暂存但未实收");

        UnloadSequence();
        FThreading.PumpAll();
        PumpFor(100);

        NeedHistory(1, 1);
        NeedTolkReceives("已击败Boss");
        NeedDeliveries("已击败Boss");
        NeedPopupEvents("提示。横幅压住旧句");
        NeedRoutes(("GeneralPopup", "提示。横幅压住旧句"));
    }

    static void Case1803()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Input("前一句占住直连，50号提示。排队旧句进入被动队列；随后按卸载序列BeginStop/退订/停止，放行前一句使工作线程返回，观察旧队列零送达");
        Expect("停止前复查保留；卸载清空被动队列；放行迟到直连后旧句不补念，Tolk零实收、停止后零新增复查");

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "排队旧句" };
        p.PageID = (int)EnPageID.SimpleTips;
        GSG.UIMgr!.Show(p);

        var entered = new ManualResetEventSlim(false);
        var gate = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == "前一句")
            {
                entered.Set();
                if (!gate.Wait(15000)) throw new TimeoutException("前一句未放行");
                return new DirectReply { Result = NvdaDirect.SpeakResult.Cancelled, ErrorCode = 1223, Attempts = 1 };
            }
            return new DirectReply();
        };

        PassiveSpeech.Announce("前一句");
        WaitOrFail(() => entered.IsSet, 3000, "前一句占住直连");
        PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);
        WaitQueueContains("提示。排队旧句", "旧句进入被动队列");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。排队旧句");
        NeedRoutes(("GeneralPopup", "提示。排队旧句"));
        RecordSnapshot("停止前 history-call=1，被动队列含旧句");

        UnloadSequence();
        gate.Set();
        WaitNoPump(() => Of("direct-result").Any(e => e.Text == "前一句"), 3000, "放行前一句并返回取消");
        FThreading.PumpAll();
        PumpFor(100);

        Need(!Of("direct-enter").Any(e => e.Text == "提示。排队旧句"), "卸载后旧队列不得再进直连");
        Need(!Of("tolk-receive").Any(e => e.Text == "提示。排队旧句"), "卸载后旧队列不得Tolk补念");
        NeedDeliveries();
        NeedHistory(1, 1);
        NeedPopupEvents("提示。排队旧句");
        NeedRoutes(("GeneralPopup", "提示。排队旧句"));
    }

    static void Case1804()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Input("50号提示。回退延迟句直连返回1717，正式SpeakViaTolk把回退任务投到游戏线程但尚未执行；随后按卸载序列停收，再放行迟到游戏线程任务");
        Expect("停止前复查保留；1717回退任务真实入队但因卸载不补Tolk；停止后新增复查与送达均为零");

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "回退延迟句" };
        p.PageID = (int)EnPageID.SimpleTips;
        GSG.UIMgr!.Show(p);
        Sim.DirectHandler = text => new DirectReply
        {
            Result = NvdaDirect.SpeakResult.Failed,
            ErrorCode = 1717,
            Attempts = 1,
        };

        PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);
        WaitNoPump(() => Of("game-queued").Any(e => e.Detail == "SpeakViaTolk"), 3000, "1717回退任务 SpeakViaTolk 入队");
        Need(Of("game-executed").Count == _setupGameExecuted, "回退任务放行前不得执行");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。回退延迟句");
        NeedRoutes(("GeneralPopup", "提示。回退延迟句"));
        RecordSnapshot("停止前 history-call=1，1717回退游戏线程任务已入队未执行");

        UnloadSequence();
        Need(Of("game-executed").Count == _setupGameExecuted, "卸载后尚未放行迟到回退任务");
        FThreading.PumpAll();
        PumpFor(100);
        Need(Of("game-queued").Count(e => e.Detail == "SpeakViaTolk") == 1
             && Of("game-executed").Count(e => e.Detail == "SpeakViaTolk") == 1,
             "迟到的 SpeakViaTolk 回退任务必须入队并执行各一次，其他窗口任务不计");

        NeedTolkReceives();
        NeedDeliveries();
        Need(Of("direct-enter").Count == 1
             && Of("direct-result").Count == 1
             && Of("direct-result")[0].Result == "Failed"
             && Of("direct-result")[0].Detail == "1717",
             "应只记录一次1717直连失败，失败不计送达");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。回退延迟句");
        NeedRoutes(("GeneralPopup", "提示。回退延迟句"));
    }
}
