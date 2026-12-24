using System.Threading;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case1301()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Input("直连可用时50号直连一次；随后令NVDA直连不可用，50号换文只走Tolk备用一次");
        Expect("直连可用只直连完成一次且Tolk零；直连不可用只Tolk实收一次 interrupt=true");

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "直连一次" };
        ShowActivated(p, EnPageID.SimpleTips);
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == "提示。直连一次" && e.Result == "Marked"),
            5000, "正常 NVDA 直连完成");
        PumpFor(100);

        NeedDeliveries("提示。直连一次");
        Need(Of("direct-enter").Count == 1, "直连可用时应恰好开始一次直连");
        Need(Of("tolk-receive").Count == 0, "直连可用时不应走Tolk");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。直连一次");
        NeedRoutes(("GeneralPopup", "提示。直连一次"));

        Sim.NvdaAvailable = false;
        Sim.DirectOn = false;
        p.TxtContent = "备用一次";
        PopupSpeaker.NotifyPageContentReady();
        WaitOrFail(() => Of("tolk-receive").Any(e => e.Text == "提示。备用一次"), 3000, "Tolk 备用送达");

        NeedDeliveries("提示。直连一次", "提示。备用一次");
        Need(Of("direct-enter").Count == 1, "直连不可用后不得再进直连");
        NeedTolkReceives("提示。备用一次");
        NeedTolkInterrupts(true);
        NeedHistory(2, 2);
        NeedPopupEvents("提示。直连一次", "提示。备用一次");
        NeedRoutes(("GeneralPopup", "提示。直连一次"), ("GeneralPopup", "提示。备用一次"));
    }

    static void Case1401()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Input("直连第一句被扣住时再触发第二、第三句；放行第一句返回1717失败，观察当前句与剩余队列回退Tolk");
        Expect("当前句补播一次，剩余消息按原规则合并成一句且顺序为第二句。第三句；不丢不重不乱序");

        var entered = new ManualResetEventSlim(false);
        var gate = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == "提示。第一句")
            {
                entered.Set();
                if (!gate.Wait(15000)) throw new TimeoutException("第一句未放行");
                return new DirectReply { Result = NvdaDirect.SpeakResult.Failed, ErrorCode = 1717, Attempts = 1 };
            }
            return new DirectReply();
        };

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "第一句" };
        ShowActivated(p, EnPageID.SimpleTips);
        WaitOrFail(() => entered.IsSet, 3000, "第一句占住直连");

        p.TxtContent = "第二句";
        PopupSpeaker.NotifyPageContentReady();
        p.TxtContent = "第三句";
        PopupSpeaker.NotifyPageContentReady();
        WaitOrFail(() => PassiveQueue().Contains("提示。第二句") && PassiveQueue().Contains("提示。第三句"),
            3000, "剩余两句进入被动队列");

        gate.Set();
        WaitOrFail(() => Of("tolk-receive").Count >= 2, 5000, "1717 回退当前句与合并剩余句");
        PumpFor(100);

        NeedDeliveries("提示。第一句", "提示。第二句。提示。第三句");
        Need(Of("direct-enter").Count == 1, "只有第一句进入直连尝试");
        Need(Of("direct-result").Count == 1
             && Of("direct-result")[0].Result == "Failed"
             && Of("direct-result")[0].Detail == "1717",
             "直连应记录一次1717失败且失败不计成功送达");
        NeedTolkReceives("提示。第一句", "提示。第二句。提示。第三句");
        NeedTolkInterrupts(true, true);
        NeedHistory(3, 3);
        NeedPopupEvents("提示。第一句", "提示。第二句", "提示。第三句");
        NeedRoutes(
            ("GeneralPopup", "提示。第一句"),
            ("GeneralPopup", "提示。第二句"),
            ("GeneralPopup", "提示。第三句"));
    }

    static void Case1402()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Input("直连旧句被扣住时模拟一次主动按键播报，放行旧句返回1223取消；随后再触发新句");
        Expect("主动按键打断后旧句不补播；后续新句仍正常直连");

        var entered = new ManualResetEventSlim(false);
        var gate = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == "提示。被按键打断句")
            {
                entered.Set();
                if (!gate.Wait(15000)) throw new TimeoutException("旧句未放行");
                return new DirectReply { Result = NvdaDirect.SpeakResult.Cancelled, ErrorCode = 1223, Attempts = 3 };
            }
            return new DirectReply();
        };

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "被按键打断句" };
        ShowActivated(p, EnPageID.SimpleTips);
        WaitOrFail(() => entered.IsSet, 3000, "旧句占住直连");

        A11yTolk.Speak("按键播报", interrupt: true, bypassSuppress: true);
        NeedTolkReceives("按键播报");
        Need(Of("tolk-receive")[0].BypassSuppress, "模拟菜单主动输出应带 bypassSuppress=true");

        gate.Set();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == "提示。被按键打断句" && e.Result == "Cancelled"),
            3000, "旧句返回 1223 取消");
        PumpFor(200);

        Need(!Of("tolk-receive").Any(e => e.Text == "提示。被按键打断句"), "主动按键打断后旧句不得补播");
        NeedTolkReceives("按键播报");
        Need(Of("direct-enter").Count == 1, "旧句只应尝试直连一次");

        p.TxtContent = "打断后新句";
        PopupSpeaker.NotifyPageContentReady();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == "提示。打断后新句" && e.Result == "Marked"),
            5000, "打断后新句正常直连");
        PumpFor(100);

        NeedDeliveries("按键播报", "提示。打断后新句");
        Need(Of("direct-enter").Count == 2, "新句应再次进入直连");
        NeedHistory(2, 2);
        NeedPopupEvents("提示。被按键打断句", "提示。打断后新句");
        NeedRoutes(("GeneralPopup", "提示。被按键打断句"), ("GeneralPopup", "提示。打断后新句"));
    }
}