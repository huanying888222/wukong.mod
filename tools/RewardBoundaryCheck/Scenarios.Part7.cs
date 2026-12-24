using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case1001()
    {
        UseTolk();
        SetupBasic(withGuideModule: true, withProgressModule: true);
        global::WkAccess.A11yMod.Features.Page.PageGuidePopboxPresenter.Connect();
        GuidePopboxSpeaker.Start();
        Input("只显示67号并触发通用入口，随后依次触发引导、属性114进度奖励、50号弹窗、第二次引导");
        Expect("67号不走通用播报。两版均按引导、进度、弹窗、引导的顺序复查和送达四句。仅迁移后的第三句经 GeneralPopup 路由。");

        var g = new UIGuidePopbox("引导标题", "引导正文", "按确认");
        g.PageID = (int)EnPageID.GuidePopbox;
        GSG.UIMgr!.Show(g);

        PopupSpeaker.NotifyPageActivated(EnPageID.GuidePopbox);
        NeedDeliveries();
        NeedHistory(0, 0);
        NeedPopupEvents();

        GuidePopboxSpeaker.NotifyPageActivated(EnPageID.GuidePopbox);
        WaitOrFail(() => Of("tolk-receive").Any(e => e.Text == "引导标题。引导正文。按确认"),
            3000, "GuidePopbox 来源送达");

        FireXp(114, 100, 120);
        FireTalent(114, 3, 5);
        WaitOrFail(() => Of("tolk-receive").Any(e => e.Text == "获得经验20，灵光点 +2"),
            4000, "ProgressReward 来源送达");

        var p50 = new DemoPage { TxtTitle = "弹窗", TxtContent = "交叉文本" };
        ShowActivated(p50, EnPageID.SimpleTips);
        WaitOrFail(() => Of("tolk-receive").Any(e => e.Text == "弹窗。交叉文本"),
            3000, "50号通用弹窗送达");

        g.TxtGuide = "引导正文二";
        GuidePopboxSpeaker.NotifyPageContentUpdated(g);
        WaitOrFail(() => Of("tolk-receive").Any(e => e.Text == "引导标题。引导正文二。按确认"),
            3000, "GuidePopbox 第二次送达");

        var lines = new[] { "引导标题。引导正文。按确认", "获得经验20，灵光点 +2", "弹窗。交叉文本", "引导标题。引导正文二。按确认" };
        NeedDeliveries(lines);
        NeedTolkReceives(lines);
        NeedPopupEvents(lines[2]);
        NeedRoutes(("GuidePopbox", lines[0]), ("ProgressReward", lines[1]),
                   ("GeneralPopup", lines[2]), ("GuidePopbox", lines[3]));
        NeedHistory(4, 4);
        Need(TextsOf("history-call").SequenceEqual(lines) && TextsOf("history-add").SequenceEqual(lines),
             "四次复查的原文或顺序不一致");
        Need(Of("tolk-receive").All(e => e.Interrupt), "三种来源都应走现有被动通道且 interrupt=true");
        Need(Of("tolk-held").Count == 0 && Of("tolk-suppressed").Count == 0, "交叉测试不应出现暂存或静音");
    }
}
