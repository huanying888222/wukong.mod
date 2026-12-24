using System.Threading;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case1501()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Input("NVDA直连下BannerHold.SpeakBanner(已击败Boss)扣住哨子；期间先触发50号弹窗再无关被动消息；只放行哨子返回Marked由BannerHold原路径放闸");
        Expect("横幅占用期间两条被动等待；哨子返回后按原顺序直连：已击败Boss、提示。弹窗消息、无关被动消息；不直接调用放闸");

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "弹窗消息" };
        p.PageID = (int)EnPageID.SimpleTips;
        GSG.UIMgr!.Show(p);

        var bannerEntered = new ManualResetEventSlim(false);
        var gate = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == "已击败Boss")
            {
                bannerEntered.Set();
                if (!gate.Wait(15000)) throw new TimeoutException("横幅哨子未放行");
            }
            return new DirectReply();
        };

        BannerHold.SpeakBanner("已击败Boss");
        WaitOrFail(() => bannerEntered.IsSet, 3000, "横幅直连占住");

        PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);
        PassiveSpeech.Announce("无关被动消息");
        Thread.Sleep(150);

        Need(Of("direct-enter").Count == 1, "横幅占用期间弹窗与无关被动不得进入直连");
        Need(PassiveQueue().Contains("提示。弹窗消息") && PassiveQueue().Contains("无关被动消息"), "两条被动应排队等待");
        Need(Of("tolk-receive").Count == 0, "直连占用期间不得改走Tolk");

        gate.Set();
        WaitOrFail(() => Of("direct-result").Count(e => e.Result == "Marked") >= 3, 5000, "横幅释放后三条按序直连");
        PumpFor(150);

        var directTexts = Of("direct-enter").Select(e => e.Text).ToArray();
        Need(directTexts.SequenceEqual(new[] { "已击败Boss", "提示。弹窗消息", "无关被动消息" }, StringComparer.Ordinal),
             $"直连文本顺序不符：实际 {JoinOrNone(directTexts)}");
        NeedDeliveries("已击败Boss", "提示。弹窗消息", "无关被动消息");
        Need(Of("tolk-receive").Count == 0, "直连成功不应走Tolk");
        Need(Of("tolk-held").Count == 0, "直接通道占用不应产生Tolk暂存");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。弹窗消息");
        NeedRoutes(("GeneralPopup", "提示。弹窗消息"));
    }

    static void Case1502()
    {
        UseTolk();
        SetupBasic();
        Input("Tolk备用下BannerHold.SpeakBanner(已击败Boss)进入占用；期间50号弹窗和无关被动依次被压住；只发页面24激活/收起事件由BannerHold原路径放闸");
        Expect("横幅直出、两条被动按序压住；页面收起放闸后按原序补齐，interrupt依次为true、true、false");

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "弹窗消息" };
        p.PageID = (int)EnPageID.SimpleTips;
        GSG.UIMgr!.Show(p);

        BannerHold.SpeakBanner("已击败Boss");
        NeedTolkReceives("已击败Boss");

        PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);
        PassiveSpeech.Announce("无关被动消息");

        Need(Of("tolk-receive").Count == 1, "占用期间不得直接补齐被压内容");
        var held = Of("tolk-held").Select(e => e.Text).ToArray();
        Need(held.SequenceEqual(new[] { "提示。弹窗消息", "无关被动消息" }, StringComparer.Ordinal),
             $"Tolk暂存顺序不符：实际 {JoinOrNone(held)}");

        BannerHold.NotifyPageActive(EnPageID.Defeated, true);
        BannerHold.NotifyPageActive(EnPageID.Defeated, false);
        WaitOrFail(() => Of("tolk-receive").Count >= 3, 5000, "页面收起放闸后补齐");
        PumpFor(100);

        NeedTolkReceives("已击败Boss", "提示。弹窗消息", "无关被动消息");
        NeedTolkInterrupts(true, true, false);
        Need(Of("direct-enter").Count == 0, "Tolk备用路径不得进入直连");
        Need(Of("tolk-held").Count == 2, "两条被动应各暂存一次");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。弹窗消息");
        NeedRoutes(("GeneralPopup", "提示。弹窗消息"));
    }
}