using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case201()
    {
        UseTolk();
        SetupBasic();
        Input("同一50号页依次：全空、全占位、整段命中占位（引导文本本本本）、部分占位混真实文字、写入真实内容");
        Expect("前两类无复查无发布；整段占位不发布；部分占位不能丢真实片段；随后真实内容正常一次");

        var p = new DemoPage();
        ShowActivated(p, EnPageID.SimpleTips);
        NeedHistory(0, 0);
        NeedDeliveries();
        NeedPopupEvents();

        p.TxtTitle = "标题";
        p.TxtContent = "引导文本";
        PopupSpeaker.NotifyPageContentReady();
        NeedHistory(0, 0);
        NeedDeliveries();
        NeedPopupEvents();

        p.TxtTitle = "引导文本本本本";
        p.TxtContent = null;
        PopupSpeaker.NotifyPageContentReady();
        NeedHistory(0, 0);
        NeedDeliveries();
        NeedPopupEvents();

        p.TxtTitle = "标题";
        p.TxtContent = "继续";
        p.TxtType = "类型";
        PopupSpeaker.NotifyPageContentReady();
        NeedDeliveries("继续");
        NeedHistory(1, 1);
        NeedPopupEvents("继续");
        NeedRoutes(("GeneralPopup", "继续"));
        NeedTolkReceives("继续");

        p.TxtContent = "真实内容";
        PopupSpeaker.NotifyPageContentReady();
        NeedDeliveries("继续", "真实内容");
        NeedHistory(2, 2);
        NeedPopupEvents("继续", "真实内容");
        NeedRoutes(("GeneralPopup", "继续"), ("GeneralPopup", "真实内容"));
        NeedTolkReceives("继续", "真实内容");
    }

    static void Case301()
    {
        UseTolk();
        SetupBasic();
        Input("50号页激活时全空；不执行游戏线程队列，等真实窗口任务入队后填入晚填/内容，放行该任务，再触发内容通知");
        Expect("激活时同步读取为空；窗口任务真实入队并执行一次后只交一句；随后再通知不重复");

        var p = new DemoPage();
        ShowActivated(p, EnPageID.SimpleTips);
        NeedHistory(0, 0);
        NeedDeliveries();
        Need(Of("game-executed").Count == _setupGameExecuted, "激活后的同步读取不应已经执行窗口任务");

        WaitNoPump(() => Of("game-queued").Any(e => e.Detail == "OnWindowTick"), 3000, "窗口任务入队");
        Need(Of("game-queued").Count > _setupGameQueued && Of("game-executed").Count == _setupGameExecuted, "窗口任务必须真实入队且尚未执行");

        p.TxtTitle = "晚填";
        p.TxtContent = "内容";
        var job = FThreading.TakeOne();
        Need(Of("game-executed").Count == _setupGameExecuted, "仅取出任务不得冒充已执行");
        job();
        Need(Of("game-executed").Last().Detail == "OnWindowTick", "晚填必须由真实窗口任务读到");
        Need(Of("game-executed").Count == _setupGameExecuted + 1, "窗口任务执行应记录一次 game-executed");

        NeedDeliveries("晚填。内容");
        NeedHistory(1, 1);
        NeedPopupEvents("晚填。内容");
        NeedRoutes(("GeneralPopup", "晚填。内容"));
        NeedTolkReceives("晚填。内容");

        PopupSpeaker.NotifyPageContentReady();
        NeedDeliveries("晚填。内容");
        NeedHistory(1, 1);
        NeedPopupEvents("晚填。内容");
        PopupSpeaker.Stop();
    }
}
