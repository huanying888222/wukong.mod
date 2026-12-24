using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case401()
    {
        UseTolk();
        SetupBasic();
        Input("84号UINewGamePlusGuide：空壳子类，TxtTitle/TxtGuide/TxtInputGuide全在基类且private，旧按键Collapsed；页面激活");
        Expect("沿继承链读基类私有字段，折叠的旧按键不念：再入轮回。进入下一轮");

        var p = new UINewGamePlusGuide();
        ShowActivated(p, EnPageID.NewGamePlusGuide);

        NeedDeliveries("再入轮回。进入下一轮");
        NeedHistory(1, 1);
        NeedPopupEvents("再入轮回。进入下一轮");
        NeedRoutes(("GeneralPopup", "再入轮回。进入下一轮"));
        NeedTolkReceives("再入轮回。进入下一轮");
        Need(!DeliveryTexts().Any(t => t.Contains("上次按键", StringComparison.Ordinal)),
             "折叠的旧按键不得被念出");
    }

    static void Case501()
    {
        UseTolk();
        SetupBasic();
        Input("17号UIDropSpecial：视图未绑定（TxtName=名字名字、旧说明、无编号）；激活并通知；随后绑定卡片");
        Expect("未绑定且无编号时无输出；绑定后只交一次：定身法。奇术。暂时定住对手");

        var p = new UIDropSpecial();
        ShowActivated(p, EnPageID.DropSpecial);
        PopupSpeaker.NotifyPageContentReady();
        NeedHistory(0, 0);
        NeedDeliveries();
        NeedPopupEvents();

        p.DropSpecial.TxtName = "定身法";
        p.DropSpecial.TxtType = "奇术";
        p.DropSpecial.TxtDetail = "暂时定住对手";
        PopupSpeaker.NotifyPageContentReady();

        NeedDeliveries("定身法。奇术。暂时定住对手");
        NeedHistory(1, 1);
        NeedPopupEvents("定身法。奇术。暂时定住对手");
        NeedRoutes(("GeneralPopup", "定身法。奇术。暂时定住对手"));
        NeedTolkReceives("定身法。奇术。暂时定住对手");

        PopupSpeaker.NotifyPageContentReady();
        NeedDeliveries("定身法。奇术。暂时定住对手");
        NeedHistory(1, 1);
        NeedPopupEvents("定身法。奇术。暂时定住对手");
    }
}