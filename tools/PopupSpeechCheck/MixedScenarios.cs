using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    /// <summary>
    /// 同进程混合回放：升级合句被扣住 → 普通弹窗先出现 → 掉落遇横幅留队 →
    /// 关闭横幅后掉落送达 → 停止重启并放行旧升级回调 → 新升级送达 → 菜单中途静音。
    /// 顺序由测试显式安排，不依赖真实计时器或游戏线程碰巧先到。
    /// </summary>
    static void Case3001()
    {
        UseTolk();
        SetupBasic(withDropModule: true, withProgressModule: true);
        Action<string> progressObserver = text =>
            Sim.Record("progress-event", text: text, channel: "ProgressEvent", result: "published");
        PopupSpeaker.OnProgressAnnounce += progressObserver;
        try
        {
            Input("混合：Level 10->11（原因1）进入60ms合句；扣住已投递的游戏线程回调；"
                  + "显示50号普通弹窗；16号掉落龙胆×1遇横幅留队；关闭50号后掉落送达；"
                  + "停止再启动，放行旧升级回调；再发 Level 11->12（原因1）；"
                  + "最后放入设置菜单静音，再显示新的50号弹窗，解除静音后显示另一条新弹窗");
            Expect("升级先等待合句；普通弹窗先出现一次；横幅期间掉落不发布；关横幅后掉落只发布一次；"
                   + "停止重启后旧升级回调不产出，新升级只发布送达一次；静音中的弹窗保留历史和事件但不出声，解静音不补念，新弹窗正常。");

            // 1) 升级进入 60ms 合句，并扣住已投递的游戏线程回调。
            FireLevel(1, 10, 11);
            WaitNoPump(() => FThreading.PendingCount == 1, 3000, "升级的 60ms 回调已投递到游戏线程");
            var heldProgress = FThreading.TakeOne();
            Need(FThreading.PendingCount == 0, "扣住升级回调后游戏线程队列应为空");
            Need(Of("progress-event").Count == 0, "升级在等合句，不得提前发布");
            NeedTolkReceives();

            // 2) 普通弹窗先出现，并作为掉落等待的横幅。
            var banner = new DemoPage { TxtTitle = "横幅", TxtContent = "普通弹窗先出现" };
            ShowActivated(banner, EnPageID.SimpleTips);
            WaitOrFail(() => Of("tolk-receive").Any(e => e.Text == "横幅。普通弹窗先出现"),
                3000, "普通弹窗先送达");
            NeedHistory(1, 1);
            NeedPopupEvents("横幅。普通弹窗先出现");
            NeedRoutes(("GeneralPopup", "横幅。普通弹窗先出现"));
            NeedTolkReceives("横幅。普通弹窗先出现");
            Need(Of("progress-event").Count == 0, "普通弹窗不得提前拆出升级");

            // 3) 掉落遇横幅：抓取后留在待念队列，不发布。
            var md = new MDropMainPage { TxtTitle = "掉落诱饵", TxtContent = "不应走通用" };
            md.PageID = (int)EnPageID.MDropMain;
            md.DropItemList.Add(new DropWidget
            {
                ShowState = "Show",
                IsShow = true,
                TxtName = "龙胆",
                TxtNum = "1",
            });
            GSG.UIMgr!.Show(md);
            PopupSpeaker.NotifyDropItemContentWritten();
            PumpFor(150);
            Need(Of("drop-publish").Count == 0, "横幅在屏时掉落不得发布");
            Need(Of("progress-event").Count == 0, "升级仍应在等合句");
            NeedHistory(1, 1);
            NeedTolkReceives("横幅。普通弹窗先出现");

            // 4) 关闭横幅，掉落整批发布并送达；仍不释放升级旧回调。
            GSG.UIMgr.Close(banner);
            PopupSpeaker.NotifyPageClosed(EnPageID.SimpleTips);
            WaitOrFail(() => Of("tolk-receive").Any(e => e.Text == "获得龙胆×1"),
                3000, "解除横幅后掉落送达");
            Need(Of("drop-publish").Count == 1, "解除横幅后掉落只发布一次");
            Need(Of("progress-event").Count == 0, "升级旧回调仍在等待，未被掉落提前交出");
            NeedHistory(2, 2);
            NeedPopupEvents("横幅。普通弹窗先出现");
            NeedRoutes(("GeneralPopup", "横幅。普通弹窗先出现"), ("ItemDrop", "获得龙胆×1"));
            NeedTolkReceives("横幅。普通弹窗先出现", "获得龙胆×1");

            GSG.UIMgr.Close(md);
            PopupSpeaker.NotifyPageClosed(EnPageID.MDropMain);

            // 5) 停止/重启前，旧的升级回调仍是已投递但未执行的游戏线程任务。
            PopupSpeaker.Stop();
            Need(!ReadRunning(), "停止后运行标志应为假");
            PopupSpeaker.Start();
            FThreading.PumpAll();
            Need(ReadRunning(), "重启后运行标志应为真");

            int executedBefore = Of("game-executed").Count;
            heldProgress();
            Need(Of("game-executed").Count == executedBefore + 1, "旧升级回调应真实执行一次");
            Need(Of("progress-event").Count == 0, "重启后执行旧升级回调不得产出事件");
            NeedHistory(2, 2);
            NeedTolkReceives("横幅。普通弹窗先出现", "获得龙胆×1");

            // 6) 重启后的新升级必须正常送达。
            FireLevel(1, 11, 12);
            WaitOrFail(() => Of("progress-event").Any(e => e.Text == "等级提升"),
                3000, "重启后的新升级事件");
            WaitOrFail(() => Of("tolk-receive").Any(e => e.Text == "等级提升"),
                3000, "重启后的新升级送达");
            NeedHistory(3, 3);
            Need(Of("progress-event").Count == 1, "新升级事件应恰好一次，旧回调不得补发");
            NeedRoutes(
                ("GeneralPopup", "横幅。普通弹窗先出现"),
                ("ItemDrop", "获得龙胆×1"),
                ("ProgressReward", "等级提升"));
            NeedTolkReceives("横幅。普通弹窗先出现", "获得龙胆×1", "等级提升");

            // 7) 菜单中途静音：普通弹窗仍记账、发布、路由，但不出声；解静音不补念。
            A11yTolk.Suppressed = true;
            var muted = new DemoPage { TxtTitle = "提示", TxtContent = "菜单静音中的弹窗" };
            ShowActivated(muted, EnPageID.SimpleTips);
            WaitOrFail(() => Of("popup-event").Any(e => e.Text == "提示。菜单静音中的弹窗"),
                3000, "静音中的普通弹窗事件");
            Need(TextsOf("tolk-suppressed").SequenceEqual(new[] { "提示。菜单静音中的弹窗" }),
                "静音中的普通弹窗应只留下一次静音痕迹");
            NeedHistory(4, 4);
            NeedTolkReceives("横幅。普通弹窗先出现", "获得龙胆×1", "等级提升");

            GSG.UIMgr.Close(muted);
            PopupSpeaker.NotifyPageClosed(EnPageID.SimpleTips);
            A11yTolk.Suppressed = false;
            PumpUntilQuiet(150, 1500);
            NeedHistory(4, 4);
            NeedTolkReceives("横幅。普通弹窗先出现", "获得龙胆×1", "等级提升");

            var afterMute = new DemoPage { TxtTitle = "提示", TxtContent = "解静音后的新内容" };
            ShowActivated(afterMute, EnPageID.SimpleTips);
            WaitOrFail(() => Of("tolk-receive").Any(e => e.Text == "提示。解静音后的新内容"),
                3000, "解静音后的新内容送达");
            NeedHistory(5, 5);
            NeedPopupEvents("横幅。普通弹窗先出现", "提示。菜单静音中的弹窗", "提示。解静音后的新内容");
            NeedRoutes(
                ("GeneralPopup", "横幅。普通弹窗先出现"),
                ("ItemDrop", "获得龙胆×1"),
                ("ProgressReward", "等级提升"),
                ("GeneralPopup", "提示。菜单静音中的弹窗"),
                ("GeneralPopup", "提示。解静音后的新内容"));
            NeedTolkReceives("横幅。普通弹窗先出现", "获得龙胆×1", "等级提升", "提示。解静音后的新内容");
            Need(Of("drop-publish").Count == 1, "整条混合轨迹中掉落只发布一次");
            Need(Of("progress-event").Count == 1, "整条混合轨迹中新升级只发布一次");
            NeedNoDirect();
        }
        finally
        {
            PopupSpeaker.OnProgressAnnounce -= progressObserver;
        }
    }
}
