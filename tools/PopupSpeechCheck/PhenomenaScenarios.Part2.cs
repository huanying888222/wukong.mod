using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case2011()
    {
        UseTolk();
        SetupBasic();
        Input("同一50号页先读提示。继续；正文与标题置空并通知；再恢复原文提示。继续并通知");
        Expect("同一页读空再恢复原文不重播");

        var p = new DemoPage { TxtTitle = "提示", TxtContent = "继续" };
        ShowActivated(p, EnPageID.SimpleTips);
        NeedDeliveries("提示。继续");

        p.TxtTitle = null;
        p.TxtContent = null;
        PopupSpeaker.NotifyPageContentReady();
        p.TxtTitle = "提示";
        p.TxtContent = "继续";
        PopupSpeaker.NotifyPageContentReady();

        CheckPopupOutput("提示。继续");
    }

    static void Case2012()
    {
        UseTolk();
        SetupBasic();
        Input("17号UIDropSpecial：视图未绑定但CurItemID=1001可解析，先激活；随后绑定视图为灵蕴/材料/可供使用并通知");
        Expect("保留获得提示，同一张卡片补齐后只读类型和说明");

        var card = new UIDropSpecial();
        card.DropSpecial.TxtName = "名字名字";
        card.DropSpecial.TxtType = "类型";
        card.DropSpecial.TxtDetail = "上次说明";
        card.DropSpecial.CurItemID = 1001;
        ShowActivated(card, EnPageID.DropSpecial);
        NeedDeliveries("获得灵蕴");

        card.DropSpecial.TxtName = "灵蕴";
        card.DropSpecial.TxtType = "材料";
        card.DropSpecial.TxtDetail = "可供使用";
        PopupSpeaker.NotifyPageContentReady();

        NeedDeliveries("获得灵蕴", "材料。可供使用");
        NeedHistory(2, 2);
        NeedPopupEvents("获得灵蕴", "材料。可供使用");
        NeedRoutes(("GeneralPopup", "获得灵蕴"), ("GeneralPopup", "材料。可供使用"));
        NeedTolkReceives("获得灵蕴", "材料。可供使用");
    }

    static void Case2013()
    {
        UseTolk();
        SetupBasic();
        Input("50号空页激活后等待OnWindowTick游戏线程委托入队；设正文=旧实例文字；把SlotInstance换成新对象失去所有权；NotifyPageContentReady被拦；再放行排队窗口任务");
        Expect("失去归属后主动通知与已排队的窗口委托均无复查、发布和送达，_running仍为真");

        var p = new DemoPage();
        ShowActivated(p, EnPageID.SimpleTips);
        NeedHistory(0, 0);

        WaitNoPump(() => Of("game-queued").Any(e => e.Detail == "OnWindowTick"), 3000, "窗口任务入队");
        p.TxtContent = "旧实例文字";

        var slot = ConstString("SlotInstance");
        AppDomain.CurrentDomain.SetData(slot, new object());
        Need(!IsSlotOwnerByReflection(), "应已失去实例归属");
        Need(ReadRunning(), "_running在失去归属时仍应为真");

        PopupSpeaker.NotifyPageContentReady();
        NeedHistory(0, 0);
        NeedDeliveries();
        NeedPopupEvents();

        int reads = GSG.UIMgr!.PageReads;
        Need(FThreading.PumpOne(), "应放行排队窗口任务");
        Need(Of("game-executed").Last().Detail == "OnWindowTick", "须执行失去归属前投递的窗口任务");
        PumpFor(100);

        NeedSilentPopup();
        Need(GSG.UIMgr.PageReads == reads, "失去归属的窗口任务不应读页");
        WaitNoPump(() => StaticFieldValue("_windowTimer") == null, 3000, "失去归属后旧表自行释放");
        RecordSnapshot("失去归属的窗口任务已执行，读页增量=0，旧表已释放");
        Need(ReadRunning(), "放行窗口任务后_running仍应为真");
    }
}
