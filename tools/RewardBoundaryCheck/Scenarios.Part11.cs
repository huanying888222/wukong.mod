using System.Threading;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case1601()
    {
        UseTolk();
        SetupBasic();
        Input("设置菜单静音中提交50号提示。静音中提交；随后解除静音，再提交提示。解静音新句");
        Expect("提交前静音仍保留复查；Tolk留静音痕迹但不实际出声；解静音不补旧句；新内容正常一次");

        A11yTolk.Suppressed = true;
        var p = new DemoPage { TxtTitle = "提示", TxtContent = "静音中提交" };
        ShowActivated(p, EnPageID.SimpleTips);

        NeedHistory(1, 1);
        NeedDeliveries();
        Need(Of("tolk-suppressed").Count == 1 && Of("tolk-suppressed")[0].Text == "提示。静音中提交",
             "提交时静音应由Tolk路径留下原文静音痕迹");
        Need(Of("direct-enter").Count == 0, "静音时不得实际出声");
        NeedPopupEvents("提示。静音中提交");
        NeedRoutes(("GeneralPopup", "提示。静音中提交"));

        A11yTolk.Suppressed = false;
        PumpFor(200);
        Need(Of("tolk-receive").Count == 0 && Of("direct-enter").Count == 0, "解除静音后不得补念旧句");

        p.TxtContent = "解静音新句";
        PopupSpeaker.NotifyPageContentReady();
        WaitOrFail(() => Of("tolk-receive").Any(e => e.Text == "提示。解静音新句"), 3000, "解静音后的新内容送达");

        NeedDeliveries("提示。解静音新句");
        NeedHistory(2, 2);
        NeedTolkReceives("提示。解静音新句");
        Need(Of("tolk-suppressed").Count == 1, "旧句静音痕迹应保持一次");
        NeedPopupEvents("提示。静音中提交", "提示。解静音新句");
        NeedRoutes(("GeneralPopup", "提示。静音中提交"), ("GeneralPopup", "提示。解静音新句"));
    }

    static void Case1602()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Input("前一句占住直连，50号提示。排队后静音进入被动队列；打开静音并放行前一句，使旧句在直连开口前被静音拦下；随后解静音并提交新句");
        Expect("复查保留；旧句零直连零Tolk且留静音闸挡下痕迹；解静音不补念；新内容正常直连");

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "排队后静音" };
        p.PageID = (int)EnPageID.SimpleTips;
        GSG.UIMgr!.Show(p);

        var firstEntered = new ManualResetEventSlim(false);
        var firstGate = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == "前一句")
            {
                firstEntered.Set();
                if (!firstGate.Wait(15000)) throw new TimeoutException("前一句未放行");
            }
            return new DirectReply();
        };

        PassiveSpeech.Announce("前一句");
        WaitOrFail(() => firstEntered.IsSet, 3000, "前一句占住直连");

        PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);
        WaitQueueContains("提示。排队后静音", "旧句进入被动队列");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。排队后静音");
        NeedRoutes(("GeneralPopup", "提示。排队后静音"));

        A11yTolk.Suppressed = true;
        firstGate.Set();
        WaitOrFail(() => PassiveQueue().Count == 0
                         && Of("log").Any(e => e.Detail.Contains("静音闸挡下", StringComparison.Ordinal)
                                               && e.Detail.Contains("排队后静音", StringComparison.Ordinal)),
            5000, "放行时在直连开口前被静音闸拦下");
        PumpFor(200);

        Need(!Of("direct-enter").Any(e => e.Text == "提示。排队后静音"), "已入队旧句不得再进入直连");
        Need(Of("tolk-receive").Count == 0, "已入队旧句不得转交Tolk补念");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。排队后静音");

        A11yTolk.Suppressed = false;
        PumpFor(200);
        Need(Of("direct-enter").Count == 1 && Of("tolk-receive").Count == 0, "解除静音后不得补念旧句");

        p.TxtContent = "解静音新句";
        PopupSpeaker.NotifyPageContentReady();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == "提示。解静音新句" && e.Result == "Marked"),
            5000, "解静音后的新内容直连");
        PumpFor(100);

        NeedDeliveries("前一句", "提示。解静音新句");
        NeedHistory(2, 2);
        NeedPopupEvents("提示。排队后静音", "提示。解静音新句");
        NeedRoutes(("GeneralPopup", "提示。排队后静音"), ("GeneralPopup", "提示。解静音新句"));
    }
}