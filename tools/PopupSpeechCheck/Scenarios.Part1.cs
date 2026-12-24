using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case101()
    {
        UseTolk();
        SetupBasic();
        Input("50号页：富文本标题、重复TxtName、正文尾句号；激活、重复通知、晚显示；改正文为返回后再通知");
        Expect("只认50号真实弹窗；清富文本、重复片段只保留一次、去尾句号；多入口不重复；换文只多一次");

        var p = new DemoPage { TxtTitle = "<b>提示</b>。", TxtName = "提示", TxtContent = "继续。" };
        ShowActivated(p, EnPageID.SimpleTips);
        PopupSpeaker.NotifyPageContentReady();
        PopupSpeaker.NotifyPageLateShown(p);

        NeedDeliveries("提示。继续");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。继续");
        NeedRoutes(("GeneralPopup", "提示。继续"));
        NeedTolkReceives("提示。继续");
        NeedTolkInterrupts(true);
        NeedNoDirect();
        NeedFirstHistoryBeforeDelivery();
        Need(Of("tolk-held").Count == 0 && Of("tolk-suppressed").Count == 0, "正常50号不应出现暂存或静音");
        Need(Of("game-queued").Count == _setupGameQueued && Of("game-executed").Count == _setupGameExecuted, "50号同步入口不应额外投递窗口任务");

        p.TxtContent = "返回";
        PopupSpeaker.NotifyPageContentReady();

        NeedDeliveries("提示。继续", "提示。返回");
        NeedHistory(2, 2);
        NeedPopupEvents("提示。继续", "提示。返回");
        NeedRoutes(("GeneralPopup", "提示。继续"), ("GeneralPopup", "提示。返回"));
        NeedTolkReceives("提示。继续", "提示。返回");
        NeedNoDirect();
        NeedFirstHistoryBeforeDelivery();
    }
}