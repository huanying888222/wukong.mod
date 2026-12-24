using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case601()
    {
        UseTolk();
        SetupBasic();
        Input("65号UIGuideNormal：GuideItemRef树含定身法+按下施放；GuideItemDic一项含同文定身法+独有正文，另一项为直接文本补充说明");
        Expect("当前引导条目与字典同文去重，控件树独有正文和字典直接文本可读出：定身法。按下施放。独有正文。补充说明");

        var refItem = new TreeUserWidget();
        var refRoot = new TreePanel();
        refRoot.Children.Add(new DemoText { Text = "定身法" });
        refRoot.Children.Add(new DemoText { Text = "按下施放" });
        WidgetTreeDumper.RegisterRoot(refItem, refRoot);

        var dictItem = new TreeUserWidget();
        var dictRoot = new TreePanel();
        dictRoot.Children.Add(new DemoText { Text = "定身法" });
        dictRoot.Children.Add(new DemoText { Text = "独有正文" });
        WidgetTreeDumper.RegisterRoot(dictItem, dictRoot);

        var dict = new System.Collections.Specialized.OrderedDictionary();
        dict.Add("entry", dictItem);
        dict.Add("extra", new DemoText { Text = "补充说明" });

        var p = new UIGuideNormal { GuideItemRef = refItem, GuideItemDic = dict };
        ShowActivated(p, EnPageID.GuideNormal);

        const string expected = "定身法。按下施放。独有正文。补充说明";
        NeedDeliveries(expected);
        NeedHistory(1, 1);
        NeedPopupEvents(expected);
        NeedRoutes(("GeneralPopup", expected));
        NeedTolkReceives(expected);

        PopupSpeaker.NotifyPageContentReady();
        NeedDeliveries(expected);
        NeedHistory(1, 1);
        NeedPopupEvents(expected);
    }

    static void Case701()
    {
        UseTolk();
        SetupBasic();
        Input("40号CommTipsBlock：先未命中，再模拟同文已播报但改为不同文本，再模拟同文命中，命中后令替身下一次返回false并再次通知同文");
        Expect("未命中/不同文本正常交一次；命中只写防重不复查不发布；命中后即使替身下次返回false，未变文字仍由_lastSeenText挡住");

        CommTipsSpeaker.ForceFalse = true;
        var p = new DemoPage { TxtTitle = "提示", TxtContent = "操作失败" };
        ShowActivated(p, EnPageID.CommTipsBlock);

        NeedDeliveries("提示。操作失败");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。操作失败");
        NeedRoutes(("GeneralPopup", "提示。操作失败"));
        Need(Of("commtips-query").Count == 1
             && Of("commtips-query")[0].Text == "提示。操作失败"
             && Of("commtips-query")[0].Detail == "2500"
             && Of("commtips-query")[0].Result == "miss",
             "首次查询应以默认2500ms窗口放过未命中文本");

        CommTipsSpeaker.SimulateJustAnnounced("提示。操作失败");
        p.TxtContent = "操作成功";
        PopupSpeaker.NotifyPageContentReady();

        NeedDeliveries("提示。操作失败", "提示。操作成功");
        NeedHistory(2, 2);
        NeedPopupEvents("提示。操作失败", "提示。操作成功");
        Need(Of("commtips-query").Count == 2
             && Of("commtips-query")[1].Text == "提示。操作成功"
             && Of("commtips-query")[1].Detail == "2500"
             && Of("commtips-query")[1].Result == "miss",
             "替身只命中同文，不同文本必须放过");

        CommTipsSpeaker.SimulateJustAnnounced("提示。操作失败");
        p.TxtContent = "操作失败";
        PopupSpeaker.NotifyPageContentReady();

        NeedDeliveries("提示。操作失败", "提示。操作成功");
        NeedHistory(2, 2);
        NeedPopupEvents("提示。操作失败", "提示。操作成功");
        Need(Of("commtips-query").Count == 3
             && Of("commtips-query")[2].Text == "提示。操作失败"
             && Of("commtips-query")[2].Result == "hit",
             "同文命中应由WasJustAnnounced拦住，不能新增复查/发布/送达");

        CommTipsSpeaker.SimulateExpired();
        PopupSpeaker.NotifyPageContentReady();
        Need(Of("commtips-query").Count == 3, "命中后同文通知不得再次查询");
        NeedDeliveries("提示。操作失败", "提示。操作成功");
        NeedRoutes(("GeneralPopup", "提示。操作失败"), ("GeneralPopup", "提示。操作成功"));
        NeedHistory(2, 2);
        NeedPopupEvents("提示。操作失败", "提示。操作成功");
    }
}
