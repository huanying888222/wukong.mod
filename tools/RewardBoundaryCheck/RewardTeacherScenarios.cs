using WkAccess.BM.Features.Reward;
using WkAccess.BM.UI;
using WkAccess.A11y.PopupProbe;
using b1.UI.Comm;

namespace WkAccess.A11y;

public static partial class Program
{
    static Action TakeAchievement(int id)
    {
        AchievementAnnouncer.NotifyCompleted(id);
        WaitNoPump(() => FThreading.PendingCount > 0, 3000, "等成就批次投递");
        Need(Of("game-queued").Last().Detail == "Flush", "必须取到成就任务");
        return FThreading.TakeOne();
    }

    static void BeginAchievements()
    {
        UseTolk();
        SetupBasic(withPopupModule: false);
        AchievementAnnouncer.Start();
        GameDBRuntime.Achievements[5001] = new AchievementDescStub { Name = "炼丹" };
        GameDBRuntime.Achievements[5002] = new AchievementDescStub { Name = "铸器" };
    }

    static void Case4101()
    {
        Input("成就5001已投递，停止两次，停止中通知5002，重新启动并发出同一5001");
        Expect("旧任务执行不送达，重启后只收到本轮一次5001");
        BeginAchievements();
        var old = TakeAchievement(5001);
        AchievementAnnouncer.Stop();
        AchievementAnnouncer.Stop();
        AchievementAnnouncer.NotifyCompleted(5002);
        AchievementAnnouncer.Start();
        var current = TakeAchievement(5001);
        int n = Of("game-executed").Count;
        old();
        Need(Of("game-executed").Count == n + 1, "旧任务必须真正运行");
        Need(Of("tolk-receive").Count == 0, "旧成就串入新轮");
        NeedHistory(0, 0); // 旧回调跑完，当轮回调还没运行，历史必须为空。
        current();
        NeedTolkReceives("成就达成：炼丹");
        // AD659 第 22 项：成就开始进入语音复查。旧任务仍必须 0 次；唯一一条只能来自本轮 current。
        NeedHistory(1, 1);
        Need(Of("history-add").Single().Text == "成就达成：炼丹", "只有本轮成就入复查，旧任务不得留下记录");
    }

    static void Case4102()
    {
        Input("同轮依次扣住两批不同成就，随后按序运行");
        Expect("两句均保留、不打断");
        BeginAchievements();
        var a = TakeAchievement(5001);
        var b = TakeAchievement(5002);
        a(); b();
        NeedTolkReceives("成就达成：炼丹", "成就达成：铸器");
        Need(Of("tolk-receive").All(x => !x.Interrupt), "成就不能改为打断");
    }

    static ConfirmPageData ShowQuestion(string title)
    {
        var ds = new ConfirmData();
        ds.Title.Value = new FText(title);
        ds.Info.Value = new FText("正文甲");
        ds.Confirm.Value = new ConfirmButtonData();
        ds.Confirm.Value.Name.Value = new FText("确定");
        ds.Cancel.Value = new ConfirmButtonData();
        ds.Cancel.Value.Name.Value = new FText("取消");
        var page = new ConfirmPageData
        {
            PageID = 27, DataStore = ds,
            BtnConfirmRef = new BUI_Button { Gsid = 11 }, BtnCancelRef = new BUI_Button { Gsid = 12 }
        };
        GSG.UIMgr!.Show(page);
        ConfirmSpeaker.NotifyPageBuilt(page);
        Need(ds.Info.SubscriberCount == 1 && ds.Title.SubscriberCount == 1, "题面订阅数");
        return page;
    }

    static void Case4103()
    {
        Input("同一页27甲→乙，先改标题再改正文，随后单改正文、单改标题、重复通知和主动焦点");
        Expect("四次整句无混读，只有主动焦点额外出声，不写入复查");
        UseTolk(); SetupBasic(withPopupModule: false);
        var page = ShowQuestion("题甲");
        var ds = page.DataStore!;
        WaitOrFail(() => Of("tolk-receive").Count == 1, 2500, "首题");
        ds.Title.Fire(ds.Title.Value!, new FText("题乙"));
        ds.Info.Fire(ds.Info.Value!, new FText("正文乙"));
        WaitOrFail(() => Of("tolk-receive").Count == 2, 2500, "同窗第二题");
        page.BtnCancelRef!.FireFocused();
        NeedTolkReceives("题甲，正文甲", "题乙，正文乙");
        ConfirmSpeaker.NotifyPlayerNav();
        page.BtnConfirmRef!.FireFocused();
        NeedTolkReceives("题甲，正文甲", "题乙，正文乙", "确定");
        ds.Info.Fire(ds.Info.Value!, new FText("正文丙"));
        WaitOrFail(() => Of("tolk-receive").Count == 4, 2500, "只改正文");
        ds.Title.Fire(ds.Title.Value!, new FText("题丙"));
        WaitOrFail(() => Of("tolk-receive").Count == 5, 2500, "只改标题");
        ds.Title.Fire(ds.Title.Value!, new FText("题丙"));
        ds.Info.Fire(ds.Info.Value!, new FText("临时"));
        ds.Info.Fire(ds.Info.Value!, new FText("正文丙"));
        PumpFor(450);
        NeedTolkReceives("题甲，正文甲","题乙，正文乙","确定","题乙，正文丙","题丙，正文丙");
        NeedHistory(4,4);
    }

    static void Case4104()
    {
        Input("扣住旧题计时回调，关页或停止两次，换同页号新实例，先执行旧任务");
        Expect("两轮均无旧题，旧任务也不能提前念新题");
        UseTolk(); SetupBasic(withPopupModule: false);
        for (int i = 0; i < 2; i++)
        {
            var previous = ShowQuestion("旧题" + i);
            var oldFocus = previous.BtnCancelRef!.CaptureFocus();
            Need(oldFocus != null, "扣住上一页的焦点处理函数");
            WaitNoPump(() => FThreading.PendingCount > 0, 2500, "旧题已投递");
            Need(Of("game-queued").Last().Detail == "OnTick", "确认框计时任务来源");
            var old = FThreading.TakeOne();
            GSG.UIMgr!.Close(previous);
            if (i == 0) ConfirmSpeaker.NotifyPageClosed((EnPageID)27);
            else { ConfirmSpeaker.Stop(); ConfirmSpeaker.Stop(); }
            Need(previous.DataStore!.Title.SubscriberCount == 0, "退订旧页");
            var current = ShowQuestion("新题" + i);
            previous.DataStore.Title.Fire(previous.DataStore.Title.Value!, new FText("迟到"));
            old();
            Need(Of("tolk-receive").Count == i, "旧任务提前领取新题");
            WaitOrFail(() => Of("tolk-receive").Count == i+1, 2500, "等新题");
            ConfirmSpeaker.NotifyPlayerNav();
            oldFocus!(12);
            Need(Of("tolk-receive").Count == i + 1, "上一页同号焦点不能串入新页");
            GSG.UIMgr.Close(current);
            ConfirmSpeaker.NotifyPageClosed((EnPageID)27);
            PumpFor(250);
        }
        NeedTolkReceives("新题0，正文甲", "新题1，正文甲");
        NeedHistory(2,2);
    }

    static void Case4105()
    {
        Input("空组，无描述节点，乱序节点，页65异文两种顺序与重复通知");
        Expect("两条路径独立，按节点排序，教学条追加，页面被动");
        UseTolk(); SetupBasic();
        GuideGroup(910, EGuideGroupType.Normal);
        RunGuideTip(910);
        GuideGroup(911, EGuideGroupType.Normal, (81,2,null,"后"), (82,1,null,"前"));
        RunGuideTip(911);
        var a = new UIGuideNormal { GuideItemRef = GuideTree("甲页") };
        ShowActivated(a, EnPageID.GuideNormal);
        RunGuideTip(911);
        PopupSpeaker.NotifyPageContentReady();
        GSG.UIMgr!.Close(a);
        PopupSpeaker.NotifyPageClosed(EnPageID.GuideNormal);
        var b = new UIGuideNormal { GuideItemRef = GuideTree("乙页") };
        ShowActivated(b, EnPageID.GuideNormal);
        GuideGroup(912, EGuideGroupType.Normal, (83,1,null,"缺失"),(84,2,null,"新条"));
        GameDBRuntime.GuideNodes.Remove(83);
        RunGuideTip(912);
        NeedTolkReceives("教学：前。后","甲页","乙页","教学：新条");
        NeedRoutes(("GeneralPopup","甲页"),("GeneralPopup","乙页"));
        NeedHistory(4,4);
    }

    static void Case4107()
    {
        Input("物品甲→普通弹窗→物品乙→确认框→返回甲→清空");
        Expect("两条弹窗各送达一次，当前名称和详情不串焦点，普通弹窗和确认题面各入复查一次");
        UseTolk(); SetupBasic();
        WkAccess.BM.Features.Page.PageRules.Install(new(
            new WkAccess.A11yMod.Features.Page.PageItemFocusPolicy(), null!, null!, null!, null!, _ => null));
        void CheckFocus(int id, string name)
        {
            Need(BagItemTracker.CurrentItemId == id && BagItemTracker.ResolveCurrentName() == name &&
                BagItemTracker.ResolveCurrentDescription() == $"详情{id}", $"焦点串读，期望 {id} {name}");
        }
        var data = new object();
        BagItemTracker.UpdateFromDataStore(data, 1001);
        CheckFocus(1001, "灵蕴");
        var page = new DemoPage { TxtTitle = "弹窗", TxtContent = "交叉文本" };
        ShowActivated(page, EnPageID.SimpleTips);
        WaitOrFail(() => Of("tolk-receive").Count == 1, 3000, "普通弹窗");
        CheckFocus(1001, "灵蕴");
        GSG.UIMgr!.Close(page);
        PopupSpeaker.NotifyPageClosed(EnPageID.SimpleTips);
        BagItemTracker.UpdateFromDataStore(data, 3001);
        CheckFocus(3001, "龙胆");
        var q = ShowQuestion("题甲");
        WaitOrFail(() => Of("tolk-receive").Count == 2, 3000, "确认题面");
        CheckFocus(3001, "龙胆");
        ConfirmSpeaker.NotifyPageClosed((EnPageID)27);
        GSG.UIMgr.Close(q);
        BagItemTracker.UpdateFromDataStore(data, 1001);
        CheckFocus(1001, "灵蕴");
        BagItemTracker.Clear();
        Need(BagItemTracker.CurrentItemId == 0 && BagItemTracker.ResolveCurrentName() == null &&
            BagItemTracker.ResolveCurrentDescription() == null, "退场后仍读旧物品");
        NeedTolkReceives("弹窗。交叉文本", "题甲，正文甲");
        NeedHistory(2,2);
        Need(Of("history-add").Select(e => e.Text).SequenceEqual(new[] { "弹窗。交叉文本", "题甲，正文甲" }), "复查顺序错误");
        NeedRoutes(("GeneralPopup", "弹窗。交叉文本"));
    }

    static void Case4108()
    {
        Input("引导甲→教学条→教学页面→普通弹窗→旧页迟到→引导乙");
        Expect("按序送达五句，教学条追加，旧页不复活，五条复查");
        UseTolk(); SetupBasic(withGuideModule: true);
        WkAccess.A11yMod.Features.Page.PageGuidePopboxPresenter.Connect();
        GuidePopboxSpeaker.Start();
        var g = new UIGuidePopbox("引导", "甲", "") { PageID = (int)EnPageID.GuidePopbox };
        GSG.UIMgr!.Show(g);
        GuidePopboxSpeaker.NotifyPageActivated(EnPageID.GuidePopbox);
        PopupSpeaker.NotifyPageActivated(EnPageID.GuidePopbox);
        GuideGroup(921, EGuideGroupType.Normal, (101, 1, null, "定身法"));
        RunGuideTip(921);
        var page = new UIGuideNormal { GuideItemRef = GuideTree("定身法") };
        ShowActivated(page, EnPageID.GuideNormal);
        GSG.UIMgr.Close(page);
        PopupSpeaker.NotifyPageClosed(EnPageID.GuideNormal);
        GSG.UIMgr.Close(g);
        GuidePopboxSpeaker.NotifyPageClosed(EnPageID.GuidePopbox);
        var demo = new DemoPage { TxtTitle = "弹窗", TxtContent = "交叉文本" };
        ShowActivated(demo, EnPageID.SimpleTips);
        g.TxtGuide = "旧页";
        GuidePopboxSpeaker.NotifyPageContentUpdated(g);
        GSG.UIMgr.Close(demo);
        PopupSpeaker.NotifyPageClosed(EnPageID.SimpleTips);
        var b = new UIGuidePopbox("引导", "乙", "") { PageID = (int)EnPageID.GuidePopbox };
        GSG.UIMgr.Show(b);
        GuidePopboxSpeaker.NotifyPageActivated(EnPageID.GuidePopbox);
        GuidePopboxSpeaker.NotifyPageContentUpdated(g);
        NeedTolkReceives("引导。甲", "教学：定身法", "定身法", "弹窗。交叉文本", "引导。乙");
        Need(!Of("tolk-receive")[1].Interrupt, "教学条应追加");
        NeedRoutes(("GuidePopbox","引导。甲"), ("GeneralPopup","定身法"),
            ("GeneralPopup","弹窗。交叉文本"), ("GuidePopbox","引导。乙"));
        NeedHistory(5,5);
        Need(Of("history-add").Select(e => e.Text).SequenceEqual(
            new[] { "引导。甲", "教学：定身法", "定身法", "弹窗。交叉文本", "引导。乙" }), "跨页复查顺序错误");
    }

    static void Case4106()
    {
        Input("安装两次，原策略实例、来源和掉落未知状态");
        Expect("复用策略；不同来源才结句；未知精魄状态不释放；保险只绕过页面横幅");
        var before = RewardRules.Progress;
        WkAccess.A11yMod.Features.Reward.RewardComposition.Install();
        Need(ReferenceEquals(before, RewardRules.Progress), "不能叠加装配");
        Need(before.SourceFor(ProgressPart.Xp, 114, 0, 1)==ProgressSource.Meditation, "打坐来源");
        Need(before.SourceFor(ProgressPart.Talent, 105, 0, 1)==null, "105 过滤");
        Need(!before.ShouldFlush(null, ProgressSource.Level) && !before.ShouldFlush(ProgressSource.Level, ProgressSource.Level)
            && before.ShouldFlush(ProgressSource.Level, ProgressSource.Meditation), "源切换");
        var drops = RewardRules.Drops;
        Need(!drops.IsSpiritExit(null) && drops.IsSpiritExit(0) && !drops.IsSpiritExit(11), "精魄读取");
        Need(!drops.CanSubmit(false,true) && drops.CanSubmit(true,true) && drops.CanSubmit(false,false), "横幅");
    }
}
