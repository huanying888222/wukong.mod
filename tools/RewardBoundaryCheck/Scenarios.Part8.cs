using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case1101()
    {
        UseTolk();
        SetupBasic();
        Input("同一50号页正文A=继续→B=返回→A=继续，每一步内容通知");
        Expect("三个变化按原顺序交出：提示。继续 | 提示。返回 | 提示。继续");

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "继续" };
        ShowActivated(p, EnPageID.SimpleTips);
        p.TxtContent = "返回";
        PopupSpeaker.NotifyPageContentReady();
        p.TxtContent = "继续";
        PopupSpeaker.NotifyPageContentReady();

        NeedDeliveries("提示。继续", "提示。返回", "提示。继续");
        NeedHistory(3, 3);
        NeedPopupEvents("提示。继续", "提示。返回", "提示。继续");
        NeedRoutes(
            ("GeneralPopup", "提示。继续"),
            ("GeneralPopup", "提示。返回"),
            ("GeneralPopup", "提示。继续"));
        NeedTolkReceives("提示。继续", "提示。返回", "提示。继续");
    }

    static void Case1102()
    {
        UseTolk();
        SetupBasic();
        Input("50号页先播报提示。继续；关闭页面后显式调用内容通知让FindPopupPage读到空页；重开同文50号再激活");
        Expect("空页读取清掉防重后重开同文第二次交出；Tolk共2次、history-call2次、5秒内history-add1次");

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "继续" };
        ShowActivated(p, EnPageID.SimpleTips);
        NeedDeliveries("提示。继续");
        NeedHistory(1, 1);

        GSG.UIMgr!.Close(p);
        PopupSpeaker.NotifyPageContentReady();
        NeedDeliveries("提示。继续");
        NeedHistory(1, 1);

        GSG.UIMgr.Show(p);
        PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);

        NeedDeliveries("提示。继续", "提示。继续");
        NeedHistory(2, 1);
        NeedPopupEvents("提示。继续", "提示。继续");
        NeedRoutes(("GeneralPopup", "提示。继续"), ("GeneralPopup", "提示。继续"));
        NeedTolkReceives("提示。继续", "提示。继续");
    }

    static void Case1201()
    {
        UseTolk();
        SetupBasic(withPopupModule: false, withBystander: true);
        Input("附加旁听者；执行提取的Init通用弹窗接线两遍并通知；执行提取的DeInit两遍后换文通知；重新Init一次再换文通知");
        Expect("重复Init只保留一个处理函数；DeInit两遍后旁听仍在但模块与送达零新增；重新接线只送一次");

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "接线一" };
        p.PageID = (int)EnPageID.SimpleTips;
        GSG.UIMgr!.Show(p);

        WirePopupModule(2);
        PopupSpeaker.NotifyPageContentReady();
        NeedPopupEvents("提示。接线一");
        NeedBystanderEvents("提示。接线一");
        NeedRouteSources("GeneralPopup");
        NeedRoutes(("GeneralPopup", "提示。接线一"));
        NeedHistory(1, 1);
        NeedTolkReceives("提示。接线一");

        UnwirePopupModule(2);
        p.TxtContent = "退订后";
        PopupSpeaker.NotifyPageContentReady();
        NeedPopupEvents("提示。接线一", "提示。退订后");
        NeedBystanderEvents("提示。接线一", "提示。退订后");
        NeedRouteSources("GeneralPopup");
        NeedRoutes(("GeneralPopup", "提示。接线一"));
        NeedHistory(2, 2);
        NeedTolkReceives("提示。接线一");

        WirePopupModule();
        p.TxtContent = "重新接线";
        PopupSpeaker.NotifyPageContentReady();
        NeedPopupEvents("提示。接线一", "提示。退订后", "提示。重新接线");
        NeedBystanderEvents("提示。接线一", "提示。退订后", "提示。重新接线");
        NeedRouteSources("GeneralPopup", "GeneralPopup");
        NeedRoutes(("GeneralPopup", "提示。接线一"), ("GeneralPopup", "提示。重新接线"));
        NeedHistory(3, 3);
        NeedTolkReceives("提示。接线一", "提示。重新接线");
        Need(Of("modmain-wire").Count == 3 && Of("modmain-unwire").Count == 2, "提取接线调用次数与预期不符");
    }
}