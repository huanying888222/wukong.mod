using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void CheckLateDrop(int id)
    {
        UseTolk();
        SetupBasic(withDropModule: true);
        bool guard = id is 3102 or 3105;
        bool restart = id is 3103 or 3105;
        Input($"扣住龙胆的{(guard ? "20秒保险" : "80毫秒合句")}任务，重启={restart}，失去归属={id == 3104}，检查延迟执行");
        Expect("旧任务不能动新批次，失去实例归属时保持安静，合法合句和横幅结束仍能正常发布");

        var md = new MDropMainPage { PageID = (int)EnPageID.MDropMain };
        void Add(string name)
        {
            md.DropItemList.Add(new DropWidget { ShowState = "Show", IsShow = true, TxtName = name, TxtNum = "1" });
            PopupSpeaker.NotifyDropItemContentWritten();
        }
        var banner = new DemoPage { TxtTitle = "横幅", TxtContent = "第一条", PageID = (int)EnPageID.SimpleTips };
        if (guard) GSG.UIMgr!.Show(banner);
        GSG.UIMgr!.Show(md);
        Add("龙胆");
        WaitNoPump(() => FThreading.PendingCount == 1, 3000, "旧合句已投递");
        var old = FThreading.TakeOne();
        if (guard)
        {
            old();
            Need(Of("drop-publish").Count == 0, "第一轮横幅挡住合句");
            WaitNoPump(() => FThreading.PendingCount == 1, 26000, "真实 20 秒保险已投递");
            old = FThreading.TakeOne();
            if (!restart)
            {
                GSG.UIMgr.Close(banner);
                PopupSpeaker.NotifyPageClosed(EnPageID.SimpleTips);
                NeedTolkReceives("获得龙胆×1");
                banner = new DemoPage { TxtTitle = "横幅", TxtContent = "第二条", PageID = (int)EnPageID.SimpleTips };
                GSG.UIMgr.Show(banner);
            }
        }
        if (restart)
        {
            GSG.UIMgr.Close(md);
            PopupSpeaker.Stop();
            PopupSpeaker.Start();
            FThreading.PumpAll();
            md.DropItemList.Clear();
            GSG.UIMgr.Show(md);
        }
        if (id == 3104) LoseOwnership();
        else Add("甘草");
        int count = id == 3102 ? 1 : 0;
        Need(Of("drop-publish").Count == count, "放行前无提前发布");
        int executed = Of("game-executed").Count;
        old();
        Need(Of("game-executed").Count == executed + 1, "旧任务实际执行一次");
        Need(Of("game-executed").Last().Detail == (guard ? "ArmDropGuard" : "ArmDropCoalesce"), "回调来源正确");
        Need(Of("drop-publish").Count == count, "旧任务不能提前发布或绕过横幅");
        NeedHistory(count, count);
        if (id == 3104)
        {
            NeedTolkReceives();
            NeedRoutes();
            return;
        }

        if (guard)
        {
            WaitOrFail(() => Of("game-executed").Count > executed + 1, 3000, "新一轮合句实际执行");
            Need(Of("drop-publish").Count == count, "新批次横幅仍在");
            if (id == 3105)
            {
                WaitOrFail(() => Of("drop-publish").Count == 1, 26000, "新批次自己的 20 秒保险仍能放行");
                Need(Of("game-executed").Last().Detail == "ArmDropGuard", "新保险实际执行");
            }
            GSG.UIMgr.Close(banner);
            PopupSpeaker.NotifyPageClosed(EnPageID.SimpleTips);
        }
        else
        {
            Add("灵芝");
            WaitOrFail(() => Of("drop-publish").Count == 1, 3000, "新合句正常交付");
        }
        string expected = guard ? "获得甘草×1" : restart ? "获得甘草×1。获得灵芝×1" : "获得龙胆×1。获得甘草×1。获得灵芝×1";
        NeedHistory(count + 1, count + 1);
        Need(Of("drop-publish").Count == count + 1, "每批仅发布一次");
        if (count == 1)
        {
            NeedRoutes(("ItemDrop", "获得龙胆×1"), ("ItemDrop", expected));
            NeedTolkReceives("获得龙胆×1", expected);
        }
        else
        {
            NeedRoutes(("ItemDrop", expected));
            NeedTolkReceives(expected);
        }
    }
}
