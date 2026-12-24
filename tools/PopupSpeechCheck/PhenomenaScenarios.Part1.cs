using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case2008()
    {
        UseTolk();
        SetupBasic();
        Input("50号提示。继续先播报；mgr.Close + NotifyPageClosed仅通知关页；立即mgr.Show同页同文并激活，中间不调用空页读取");
        Expect("关页后立即重开同文应播两次，复查相邻同文只留一条");

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "继续" };
        ShowActivated(p, EnPageID.SimpleTips);
        NeedDeliveries("提示。继续");

        GSG.UIMgr!.Close(p);
        PopupSpeaker.NotifyPageClosed(EnPageID.SimpleTips);
        GSG.UIMgr.Show(p);
        PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);

        CheckPopupOutput("提示。继续", "提示。继续");
    }

    static void Case2009()
    {
        UseTolk();
        SetupBasic();
        Input("50号页有TxtTitle=提示、TxtContent=继续，并在当前类公开字段TxtInputGuide放Hidden控件旧按键；页面激活");
        Expect("所有字段采集路径都要排除隐藏文字");

        var p = new DemoPage
        {
            TxtTitle = "提示",
            TxtContent = "继续",
            TxtInputGuide = new DemoText { Text = "旧按键", Mode = ESlateVisibility.Hidden },
        };
        ShowActivated(p, EnPageID.SimpleTips);

        NeedDeliveries("提示。继续");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。继续");
        NeedRoutes(("GeneralPopup", "提示。继续"));
        NeedTolkReceives("提示。继续");
    }

    static void Case2010()
    {
        UseTolk();
        SetupBasic();
        Input("50号页有TxtTitle=提示、TxtContent=继续，并在当前类公开字段TxtInputGuide放IsValidLowLevel=false的失效文本控件失效按键；页面激活");
        Expect("失效控件不读文字，保留有效标题和正文");

        var p = new DemoPage
        {
            TxtTitle = "提示",
            TxtContent = "继续",
            TxtInputGuide = new DemoText { Text = "失效按键", Valid = false },
        };
        ShowActivated(p, EnPageID.SimpleTips);

        NeedDeliveries("提示。继续");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。继续");
        NeedRoutes(("GeneralPopup", "提示。继续"));
        NeedTolkReceives("提示。继续");
    }
}
