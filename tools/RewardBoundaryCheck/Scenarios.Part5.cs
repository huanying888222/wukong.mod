using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case801()
    {
        UseTolk();
        SetupBasic();
        Input("先50号播报提示。继续；关闭50后让16号带可读诱饵文字且有活动槽位并激活16号；再关16号重开同文50号");
        Expect("16号必须被FindPopupPage选中并在BuildText前早退；诱饵不走通用；因不是空页，重开同文50号不重复");

        var p50 = new DemoPage { TxtTitle = "提示", TxtContent = "继续" };
        ShowActivated(p50, EnPageID.SimpleTips);
        NeedDeliveries("提示。继续");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。继续");

        GSG.UIMgr!.Close(p50);
        var md = new MDropMainPage { TxtTitle = "诱饵", TxtContent = "不应走通用" };
        md.PageID = (int)EnPageID.MDropMain;
        md.DropItemList.Add(new DropWidget { ShowState = "Show", IsShow = true, TxtName = "龙胆", TxtNum = "1" });
        GSG.UIMgr.Show(md);
        PopupSpeaker.NotifyPageActivated(EnPageID.MDropMain);

        NeedDeliveries("提示。继续");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。继续");
        Need(!DeliveryTexts().Any(t => t.Contains("诱饵", StringComparison.Ordinal)
                                      || t.Contains("不应走通用", StringComparison.Ordinal)),
             "16号诱饵文字不得走通用路径");
        RecordSnapshot("16号有活动内容与诱饵文字：通用事件未增加，_lastSeenText未被空页清空");

        GSG.UIMgr.Close(md);
        GSG.UIMgr.Show(p50);
        PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);

        NeedDeliveries("提示。继续");
        NeedHistory(1, 1);
        NeedPopupEvents("提示。继续");
        NeedRoutes(("GeneralPopup", "提示。继续"));
        RecordSnapshot("重开同文50号仍未新增：行为证明16号确实被FindPopupPage选中并早退，而不是返回空页清防重");
    }

    static void Case802()
    {
        UseTolk();
        SetupBasic(withDropModule: true);
        Input("16号有可读诱饵文字与一个Show小件槽位（龙胆×2）；先激活16号，再调用正式NotifyDropItemContentWritten");
        Expect("通用路径零次；真实活动槽位掉落走ItemDrop一次，文本获得龙胆×2；诱饵文字不出现");

        var md = new MDropMainPage { TxtTitle = "诱饵", TxtContent = "不应走通用" };
        md.PageID = (int)EnPageID.MDropMain;
        md.DropItemList.Add(new DropWidget { ShowState = "Show", IsShow = true, TxtName = "龙胆", TxtNum = "2" });
        GSG.UIMgr!.Show(md);
        PopupSpeaker.NotifyPageActivated(EnPageID.MDropMain);

        NeedHistory(0, 0);
        NeedDeliveries();
        NeedPopupEvents();

        PopupSpeaker.NotifyDropItemContentWritten();
        WaitOrFail(() => Of("tolk-receive").Any(e => e.Text == "获得龙胆×2"), 5000, "掉落经 ItemDrop 送达");
        PumpUntilQuiet(150, 2000);

        NeedDeliveries("获得龙胆×2");
        NeedHistory(1, 1);
        NeedPopupEvents();
        NeedRoutes(("ItemDrop", "获得龙胆×2"));
        NeedTolkReceives("获得龙胆×2");
        Need(Of("drop-publish").Count == 1, "OnDropAnnounce 应发布一次");
        Need(!DeliveryTexts().Any(t => t.Contains("诱饵", StringComparison.Ordinal)), "诱饵文字不得出现在送达中");
    }
}
