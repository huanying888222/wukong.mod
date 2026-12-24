using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void Case901()
    {
        UseTolk();
        SetupBasic();
        Input("显示列表含AnimShowBlock、常驻16/42、无关39和真实50，栈顶为AnimShowBlock；先激活50，再补发16/42激活，改变列表顺序后换文通知");
        Expect("真实弹窗50始终优先；AnimShowBlock与无关页不抢占；常驻16/42补发激活不覆盖真实弹窗");

        var p50 = new DemoPage { TxtTitle = "提示", TxtContent = "真实弹窗" };
        p50.PageID = (int)EnPageID.SimpleTips;
        var md = new MDropMainPage { TxtTitle = "掉落诱饵", TxtContent = "不应念" };
        md.PageID = (int)EnPageID.MDropMain;
        md.DropItemList.Add(new DropWidget { ShowState = "Show", TxtName = "龙胆" });
        var award = new UIAward { TxtTitle = "奖励诱饵", TxtContent = "不应念" };
        award.PageID = (int)EnPageID.Award;
        award.DropItemList.Add(new DropWidget { ShowState = "Show", TxtName = "龙胆" });
        var anim = new AnimShowBlockPage { TxtTitle = "动画", TxtContent = "不应念" };
        anim.PageID = (int)EnPageID.AnimShowBlock;
        var unrelated = new UnrelatedPage { TxtTitle = "无关", TxtContent = "不应念" };
        unrelated.PageID = (int)EnPageID.CommTips;

        GSG.UIMgr!.SetShowing(anim, md, unrelated, award, p50);
        GSG.UIMgr.SetStackTop(anim);
        PopupSpeaker.NotifyPageActivated(EnPageID.SimpleTips);

        NeedDeliveries("提示。真实弹窗");
        NeedHistory(1, 1);

        PopupSpeaker.NotifyPageActivated(EnPageID.MDropMain);
        PopupSpeaker.NotifyPageActivated(EnPageID.Award);
        NeedDeliveries("提示。真实弹窗");
        NeedHistory(1, 1);

        GSG.UIMgr.SetShowing(md, award, anim, unrelated, p50);
        GSG.UIMgr.SetStackTop(anim);
        p50.TxtContent = "真实弹窗二";
        PopupSpeaker.NotifyPageContentReady();

        NeedDeliveries("提示。真实弹窗", "提示。真实弹窗二");
        NeedHistory(2, 2);
        NeedPopupEvents("提示。真实弹窗", "提示。真实弹窗二");
        NeedRoutes(("GeneralPopup", "提示。真实弹窗"), ("GeneralPopup", "提示。真实弹窗二"));
        NeedTolkReceives("提示。真实弹窗", "提示。真实弹窗二");
        Need(!DeliveryTexts().Any(t => t.Contains("诱饵", StringComparison.Ordinal)
                                      || t.Contains("不应念", StringComparison.Ordinal)
                                      || t.Contains("动画", StringComparison.Ordinal)
                                      || t.Contains("无关", StringComparison.Ordinal)),
             "AnimShowBlock、常驻页与无关页不得抢占真实弹窗");
    }

    static void Case902()
    {
        UseTolk();
        SetupBasic();
        Input("42号Award：先在显示列表中带活动内容与可读字段；再换成列表内无内容且栈顶为无关页；最后把无内容42设为栈顶兜底");
        Expect("列表内42仅活动内容时被选中朗读；列表内无内容不读；栈顶兜底不看活动内容，仍读无内容42");

        var unrelated = new UnrelatedPage { TxtTitle = "无关", TxtContent = "不应念" };
        unrelated.PageID = (int)EnPageID.CommTips;

        var awardContent = new UIAward { TxtTitle = "奖励", TxtContent = "获得物品" };
        awardContent.PageID = (int)EnPageID.Award;
        awardContent.DropItemList.Add(new DropWidget { ShowState = "Show", IsShow = true, TxtName = "龙胆" });
        GSG.UIMgr!.SetShowing(unrelated, awardContent);
        GSG.UIMgr.SetStackTop(unrelated);
        PopupSpeaker.NotifyPageActivated(EnPageID.Award);

        NeedDeliveries("奖励。获得物品");
        NeedHistory(1, 1);
        NeedPopupEvents("奖励。获得物品");
        NeedRoutes(("GeneralPopup", "奖励。获得物品"));
        NeedTolkReceives("奖励。获得物品");

        var awardEmpty = new UIAward { TxtTitle = "空奖励", TxtContent = "栈顶兜底" };
        awardEmpty.PageID = (int)EnPageID.Award;
        GSG.UIMgr.SetShowing(awardEmpty);
        GSG.UIMgr.SetStackTop(unrelated);
        PopupSpeaker.NotifyPageActivated(EnPageID.Award);

        NeedDeliveries("奖励。获得物品");
        NeedHistory(1, 1);
        NeedPopupEvents("奖励。获得物品");

        GSG.UIMgr.SetStackTop(awardEmpty);
        PopupSpeaker.NotifyPageContentReady();

        NeedDeliveries("奖励。获得物品", "空奖励。栈顶兜底");
        NeedHistory(2, 2);
        NeedPopupEvents("奖励。获得物品", "空奖励。栈顶兜底");
        NeedRoutes(("GeneralPopup", "奖励。获得物品"), ("GeneralPopup", "空奖励。栈顶兜底"));
        NeedTolkReceives("奖励。获得物品", "空奖励。栈顶兜底");
    }
}