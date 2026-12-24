using WkAccess.A11y;
using WkAccess.BM.Features.Reward;
using WkAccess.BM.UI;
using WkAccess.A11y.PopupProbe;
using b1.UI.Comm;

namespace WkAccess.A11y;

public static partial class Program
{
    // ── RewardBoundaryCheck 新增场景：页65、成就、纯策略边界、R01–R12（R13–R16 在通关/Boss 专项）──

    static void InvokeGuideTip(int groupId)
    {
        var method = typeof(GuideTipSpeaker).GetMethod("PostfixUpdateGroupContent", StaticAny)
                     ?? throw new CaseFailure("找不到 GuideTipSpeaker.PostfixUpdateGroupContent");
        method.Invoke(null, new object?[] { new object[] { groupId } });
    }

    static void GuideGroup(int groupId, EGuideGroupType type, params (int Node, int Sort, string? Title, string? Desc)[] nodes)
    {
        var g = new GuideGroupDescStub { GuideGroupType = type, GuideId = new List<int>() };
        foreach (var n in nodes)
        {
            g.GuideId.Add(n.Node);
            GameDBRuntime.GuideNodes[n.Node] = new GuideNodeDescStub
            {
                SortId = n.Sort,
                GuideTitle = n.Title,
                GuideDesc = n.Desc,
            };
        }
        GameDBRuntime.GuideGroups[groupId] = g;
    }

    static TreeUserWidget GuideTree(params string[] texts)
    {
        var item = new TreeUserWidget();
        var root = new TreePanel();
        foreach (var t in texts) root.Children.Add(new DemoText { Text = t });
        WidgetTreeDumper.RegisterRoot(item, root);
        return item;
    }

    sealed class ConfirmButtonData
    {
        public GSUIBiProp<FText> Name = new();
    }

    sealed class ConfirmData
    {
        public GSUIBiProp<FText> Title = new();
        public GSUIBiProp<FText> Info = new();
        public GSUIBiProp<ConfirmButtonData> Confirm = new();
        public GSUIBiProp<ConfirmButtonData> Cancel = new();
    }

    sealed class ConfirmPageData : GSUIPage
    {
        public ConfirmData? DataStore;
        public BUI_Button? BtnConfirmRef;
        public BUI_Button? BtnCancelRef;
    }

    static void RunGuideTip(int groupId)
    {
        InvokeGuideTip(groupId);
    }

    static void NeedHistories(int expected) => NeedHistory(expected, expected);

    /// <summary>Reward-R11：页 65 两条播报路径在同一进程里交换先后、同文/异文与重复。</summary>
    static void Case4001()
    {
        UseTolk();
        SetupBasic();
        Input("页65 UIGuideNormal：教学条（GuideTipSpeaker）与页面通用路径（PopupSpeaker）同进程；"
              + "先条后页、再重复；再交换为先页后条；再换非Normal组。");
        Expect("条与页各自保留原触发：条走复查+不打断Tolk追加（教学：…），页走通用被动入口；"
               + "同文重复各自按原规则防重；交换先后不改变两路各自输出；非Normal组不念。");

        GuideGroup(900, EGuideGroupType.Normal, (101, 1, null, "定身法"));
        var page = new UIGuideNormal { GuideItemRef = GuideTree("定身法") };
        RunGuideTip(900);
        ShowActivated(page, EnPageID.GuideNormal);

        NeedTolkReceives("教学：定身法", "定身法");
        Need(!Of("tolk-receive")[0].Interrupt, "教学条保留不打断的 Tolk 追加（interrupt:false）");
        NeedPopupEvents("定身法");
        NeedRoutes(("GeneralPopup", "定身法"));
        NeedHistory(2, 2);
        Need(Of("tolk-receive").Count == 2, "两路各自输出一次，不得因同文合并成一次");

        // 重复：条 1500ms 内同文拦下，页面同文也按原样不重念。
        PopupSpeaker.NotifyPageContentReady();
        RunGuideTip(900);
        NeedTolkReceives("教学：定身法", "定身法");
        NeedPopupEvents("定身法");
        NeedHistory(2, 2);

        // 交换先后：先页面后教学条（换成不同文字，避免与原防重混淆）。
        GSG.UIMgr!.Close(page);
        PopupSpeaker.NotifyPageClosed(EnPageID.GuideNormal);
        GuideGroup(901, EGuideGroupType.Normal, (201, 1, null, "立棍"));
        var page2 = new UIGuideNormal { GuideItemRef = GuideTree("立棍") };
        ShowActivated(page2, EnPageID.GuideNormal);
        RunGuideTip(901);
        NeedTolkReceives("教学：定身法", "定身法", "立棍", "教学：立棍");
        NeedPopupEvents("定身法", "立棍");
        NeedRoutes(("GeneralPopup", "定身法"), ("GeneralPopup", "立棍"));

        // 非 Normal 组：教学条不念。
        GuideGroup(902, EGuideGroupType.Task, (301, 1, null, "任务引导"));
        int before = GameDBRuntime.NodeReads;
        RunGuideTip(902);
        GuideGroup(903, EGuideGroupType.Pause, (302, 1, null, "暂停引导"));
        RunGuideTip(903);
        Need(GameDBRuntime.NodeReads == before, "非 Normal 组不应读取节点");
        NeedTolkReceives("教学：定身法", "定身法", "立棍", "教学：立棍");
        Need(TextsOf("tolk-receive").All(t => t != "教学：任务引导"), "非 Normal 组不得进入教学条");

        // 原版同文间隔边界：小于 1500ms 拦下；1500ms 与 1501ms 放行（分别重置起点）。
        int now = Environment.TickCount;
        Need(RewardRules.Guide.IsDuplicate("同文", now - 1499, "同文", now), "1499ms 应拦下");
        Need(!RewardRules.Guide.IsDuplicate("同文", now - 1500, "同文", now), "1500ms 应放行");
        Need(!RewardRules.Guide.IsDuplicate("同文", now - 1501, "同文", now), "1501ms 应放行");
        Need(!RewardRules.Guide.IsDuplicate("同文", now - 1499, "异文", now), "异文不拦");
    }

    /// <summary>Reward-A01：成就名称、兜底、开发备注、合批、防重、停止/重启。</summary>
    static void Case4002()
    {
        UseTolk();
        SetupBasic();
        Input("成就：38号运行时名字是语言表 key→内置中文名兜底；3001带开发备注→剥离；"
              + "两条同拍合并；重复 id 不再念；表里没有的 id 不念；停止后新成就不开口；重启后新成就正常。");
        Expect("首句「成就达成：紫云山、毒敌大王」；重复/缺失 id 不新增；停止后的批次不出声；重启后「成就达成：首次锻造兵器」。");

        GameDBRuntime.Achievements[38] = new AchievementDescStub { Name = "AchievementDesc.38.Name" };
        GameDBRuntime.Achievements[3001] = new AchievementDescStub { Name = "毒敌大王 请勿修改id" };
        GameDBRuntime.Achievements[5001] = new AchievementDescStub { Name = "首次锻造兵器" };
        // 与 A11yMod 解析事实对齐：测试不用真实语言表，38 号 key 保持解析失败。
        AchievementAnnouncer.Start();

        AchievementAnnouncer.NotifyCompleted(38);
        AchievementAnnouncer.NotifyCompleted(3001);
        WaitOrFail(() => TextsOf("tolk-receive").Contains("成就达成：紫云山、毒敌大王"),
            3000, "38 号兜底与 3001 号备注剥离后同批播报");
        PumpUntilQuiet(150, 1200);
        NeedTolkReceives("成就达成：紫云山、毒敌大王");
        Need(Of("tolk-receive")[0].Interrupt == false, "成就整批应为不打断");
        Need(Of("log").Any(e => e.Detail.Contains("内置中文名兜底", StringComparison.Ordinal)),
            "38 号应走内置中文名兜底");

        // 重复 id 与查不到 id：补足 700ms 后仍无新增。
        AchievementAnnouncer.NotifyCompleted(3001);
        AchievementAnnouncer.NotifyCompleted(5000);
        Thread.Sleep(700);
        FThreading.PumpAll();
        NeedTolkReceives("成就达成：紫云山、毒敌大王");

        // 停止后再入队：不出声。
        AchievementAnnouncer.Stop();
        AchievementAnnouncer.NotifyCompleted(5001);
        Thread.Sleep(700);
        FThreading.PumpAll();
        NeedTolkReceives("成就达成：紫云山、毒敌大王");

        // 重启后新一批正常。
        AchievementAnnouncer.Start();
        AchievementAnnouncer.NotifyCompleted(5001);
        WaitOrFail(() => TextsOf("tolk-receive").Contains("成就达成：首次锻造兵器"),
            3000, "重启后的新成就送达");
        PumpUntilQuiet(150, 1200);
        NeedTolkReceives("成就达成：紫云山、毒敌大王", "成就达成：首次锻造兵器");
    }

    /// <summary>Reward-P01：被抽出的纯规则直接核对边界值。</summary>
    static void Case4003()
    {
        Input("直接调用生产策略：GuideTip / PopupText / DropSpeech / ProgressReward / ChapterCard。");
        Expect("所有边界值与改前一致：1500ms 整点放行、占位过滤、槽位键与获得文案、进度文案、章节念法。");
        int now = Environment.TickCount;
        Need(RewardRules.Guide.IsDuplicate("同文", now - 1499, "同文", now), "1499 拦");
        Need(!RewardRules.Guide.IsDuplicate("同文", now - 1500, "同文", now), "1500 放");
        Need(!RewardRules.Guide.IsDuplicate("同文", now - 1501, "同文", now), "1501 放");
        Need(RewardRules.Guide.IsNormalGroup("Normal"), "Normal 组可念");
        Need(!RewardRules.Guide.IsNormalGroup("Task"), "Task 组不念");
        Need(RewardRules.Guide.Compose(new[] { "标题", "正文" }) == "教学：标题。正文", "教学条拼法");
        Need(RewardRules.Guide.Compose(Array.Empty<string>()) == null, "空段不念");

        Need(RewardRules.Popup.IsPlaceholder("引导文本本本本"), "占位引导文本");
        Need(RewardRules.Popup.IsPlaceholder("Text Block"), "占位 Text Block");
        Need(RewardRules.Popup.IsPlaceholder("None"), "占位 None");
        Need(!RewardRules.Popup.IsPlaceholder("龙胆"), "真实文本不占位");
        Need(RewardRules.Popup.IsPlaceholderPiece("名字名字"), "部件占位 名字名字");
        Need(RewardRules.Popup.IsPlaceholderPiece("类型"), "部件占位 类型");
        Need(RewardRules.Popup.IsPlaceholderPiece("注音测试"), "部件占位 注音测试");
        Need(!RewardRules.Popup.IsPlaceholderPiece("龙胆"), "真实部件不占位");

        Need(RewardRules.Drops.BuildListGainText("龙胆", "×2") == "获得龙胆×2", "小件乘号去重");
        Need(RewardRules.Drops.BuildListGainText("龙胆", "2") == "获得龙胆×2", "小件纯数字");
        Need(RewardRules.Drops.BuildListGainText("龙胆", null) == "获得龙胆", "小件无数量");
        Need(RewardRules.Drops.BuildListGainText("龙胆", "×") == "获得龙胆", "小件空乘号");
        Need(RewardRules.Drops.BuildStackGainText("灵蕴", 1) == "获得灵蕴", "中件数量1不念数量");
        Need(RewardRules.Drops.BuildStackGainText("灵蕴", 2) == "获得灵蕴×2", "中件数量>1");
        Need(RewardRules.Drops.BuildSlotKey(2, "获得龙胆×2") == "s2|获得龙胆×2", "槽位键保留原始下标");
        Need(RewardRules.Drops.BuildMiddleKey("获得灵蕴") == "mid|获得灵蕴", "中件键");
        Need(RewardRules.Drops.BuildSpiritKey("获得精魄") == "spirit|获得精魄", "精魄键");
        Need(RewardRules.Drops.PendingText("s2|获得龙胆×2") == "获得龙胆×2", "待念文本去前缀");
        Need(RewardRules.Drops.ComposeBatch(new[] { "甲", "乙" }) == "甲。乙", "整批连接");
        Need(RewardRules.Drops.IsConfirmedExitState("Min"), "Min 明确退场");
        Need(RewardRules.Drops.IsConfirmedExitState("HideComplete"), "HideComplete 明确退场");
        Need(!RewardRules.Drops.IsConfirmedExitState(""), "空状态不算退场");
        Need(!RewardRules.Drops.IsConfirmedExitState(null), "空值不算退场");
        Need(RewardRules.Drops.IsSlotActive("Show", false), "Show 在用");
        Need(RewardRules.Drops.IsSlotActive("Min", true), "IsShow 在用");
        Need(!RewardRules.Drops.IsSlotActive("Min", false), "Min 不在用");

        Need(RewardRules.Progress.XpGain(10) == "获得经验10", "经验文案");
        Need(RewardRules.Progress.LevelGain() == "等级提升", "等级文案");
        Need(RewardRules.Progress.TalentGain(2) == "灵光点 +2", "灵光点文案");
        Need(RewardRules.Gourd.Compose(30f, 20f, 2) == "回复生命30，回复气力20，剩余2次", "葫芦三项");
        Need(RewardRules.Gourd.Compose(0f, 0f, 0) == "剩余0次", "葫芦满血只报剩余");

        Need(RewardRules.Chapters.Wording(1, "") == "序章", "序章");
        Need(RewardRules.Chapters.Wording(10, "曲度紫鸳") == "第一章，曲度紫鸳", "第一章");
        Need(RewardRules.Chapters.Wording(40, "") == "第四章", "第四章无章名");
        Need(RewardRules.Chapters.Wording(5, "x") == "", "认不出章不猜");
    }

    /// <summary>Reward-C01：确认框初次题面与选项切换反馈。</summary>
    static void Case4004()
    {
        UseTolk();
        SetupBasic(withPopupModule: false, withDropModule: false, withProgressModule: false);
        Input("27号确认页：标题+正文整句先念；玩家翻到「取消」再翻回「确定」。");
        Expect("整句为「标题，正文」一次；选项切换各念当前选项名一次；关页后不补念。");

        var confirmBtn = new BUI_Button { Gsid = 11 };
        var cancelBtn = new BUI_Button { Gsid = 12 };
        var ds = new ConfirmData();
        ds.Title.Value = new FText("要穿戴新升阶的披挂吗?");
        ds.Info.Value = new FText("将替换当前披挂");
        ds.Confirm.Value = new ConfirmButtonData();
        ds.Confirm.Value.Name.Value = new FText("确定");
        ds.Cancel.Value = new ConfirmButtonData();
        ds.Cancel.Value.Name.Value = new FText("取消");
        var page = new ConfirmPageData
        {
            PageID = 27,
            DataStore = ds,
            BtnConfirmRef = confirmBtn,
            BtnCancelRef = cancelBtn,
        };
        GSG.UIMgr!.Show(page);
        ConfirmSpeaker.NotifyPageBuilt(page);
        WaitOrFail(() => TextsOf("tolk-receive").Contains("要穿戴新升阶的披挂吗?，将替换当前披挂"), 3000, "确认框题面与正文");
        PumpUntilQuiet(100, 1200);

        ConfirmSpeaker.NotifyPlayerNav();
        cancelBtn.FireFocused();
        WaitOrFail(() => TextsOf("tolk-receive").Contains("取消"), 2000, "取消选项反馈");
        confirmBtn.FireFocused();
        WaitOrFail(() => TextsOf("tolk-receive").Contains("确定"), 2000, "确定选项反馈");
        PumpUntilQuiet(100, 1200);

        NeedTolkReceives("要穿戴新升阶的披挂吗?，将替换当前披挂", "取消", "确定");
        NeedHistory(1, 1);

        GSG.UIMgr.Close(page);
        ConfirmSpeaker.NotifyPageClosed((EnPageID)27);
        PumpFor(300);
        NeedTolkReceives("要穿戴新升阶的披挂吗?，将替换当前披挂", "取消", "确定");
    }

    static MDropMainPage NewDropPage()
    {
        var md = new MDropMainPage { PageID = (int)EnPageID.MDropMain };
        GSG.UIMgr!.Show(md);
        return md;
    }

    /// <summary>Reward-R01：两次采集同物（中间明确退场后再同槽获得）。</summary>
    static void Case5001()
    {
        UseTolk();
        SetupBasic(withPopupModule: false, withDropModule: true);
        Input("16号掉落面板：0号槽获得龙胆×1 → 明确退场(Min) → 同槽再次获得龙胆×1。");
        Expect("两次各自发布「获得龙胆×1」，第二次不因第一次的防重键被吞；复查2次。");

        var md = NewDropPage();
        var slot = new DropWidget { ShowState = "Show", IsShow = true, TxtName = "龙胆", TxtNum = "1" };
        md.DropItemList.Add(slot);
        PopupSpeaker.NotifyDropItemContentWritten();
        WaitOrFail(() => TextsOf("drop-publish").SequenceEqual(new[] { "获得龙胆×1" }), 3000, "第一次掉落发布");
        PumpUntilQuiet(120, 1500);
        NeedHistory(1, 1);

        slot.ShowState = "Min";
        slot.IsShow = false;
        PopupSpeaker.NotifyDropItemContentWritten();
        PumpFor(120);
        Need(Of("drop-publish").Count == 1, "退场不得新增发布");

        slot.ShowState = "Show";
        slot.IsShow = true;
        PopupSpeaker.NotifyDropItemContentWritten();
        WaitOrFail(() => Of("drop-publish").Count == 2, 3000, "同槽再获得同物再次发布");
        PumpUntilQuiet(120, 1500);
        Need(TextsOf("drop-publish").SequenceEqual(new[] { "获得龙胆×1", "获得龙胆×1" }), "两次文本一致");
        Need(TextsOf("tolk-receive").SequenceEqual(new[] { "获得龙胆×1", "获得龙胆×1" }), "两次送达");
        NeedHistory(2, 1);
    }

    /// <summary>Reward-R02：相邻空槽不改变原始槽位下标。</summary>
    static void Case5002()
    {
        UseTolk();
        SetupBasic(withPopupModule: false, withDropModule: true);
        Input("16号掉落面板：DropItemList[0] 为 null，[1] 为 Show 的龙胆×1。");
        Expect("真实读取得到键 s1|获得龙胆×1（下标不因空槽前移），整批发布一次。");

        var md = NewDropPage();
        md.DropItemList.Add(null!);
        md.DropItemList.Add(new DropWidget { ShowState = "Show", IsShow = true, TxtName = "龙胆", TxtNum = "1" });
        var keys = (List<string>)typeof(PopupSpeaker).GetMethod("BuildDropItemKeys", StaticAny)!
            .Invoke(null, new object?[] { md })!;
        Need(keys.SequenceEqual(new[] { "s1|获得龙胆×1" }), "槽位键：" + string.Join(",", keys));
        PopupSpeaker.NotifyDropItemContentWritten();
        WaitOrFail(() => Of("drop-publish").Count == 1, 3000, "掉落发布");
        NeedTolkReceives("获得龙胆×1");
    }

    /// <summary>Reward-R03：槽位状态暂时读空再恢复，不误判退场、不重复。</summary>
    static void Case5003()
    {
        UseTolk();
        SetupBasic(withPopupModule: false, withDropModule: true);
        Input("16号0号槽 Show → ShowState 读空且 IsShow=false → 再恢复 Show 同物。");
        Expect("读空这一拍不清理防重键、不重播；恢复后同物不重复，整条只有一次发布。");

        var md = NewDropPage();
        var slot = new DropWidget { ShowState = "Show", IsShow = true, TxtName = "龙胆", TxtNum = "1" };
        md.DropItemList.Add(slot);
        PopupSpeaker.NotifyDropItemContentWritten();
        WaitOrFail(() => Of("drop-publish").Count == 1, 3000, "首次发布");
        PumpUntilQuiet(100, 1200);

        slot.ShowState = "";
        slot.IsShow = false;
        PopupSpeaker.NotifyDropItemContentWritten();
        PumpFor(150);
        Need(Of("drop-publish").Count == 1, "状态读空不得当成退场重播");

        // 再恢复同物：防重键仍在，不得重复。
        slot.ShowState = "Show";
        slot.IsShow = true;
        PopupSpeaker.NotifyDropItemContentWritten();
        PumpFor(150);
        Need(Of("drop-publish").Count == 1, "恢复后同物不得重播");
        NeedHistories(1);

        // 明确退场才释放：之后恢复同物才允许第二次。
        slot.ShowState = "HideComplete";
        slot.IsShow = false;
        PopupSpeaker.NotifyDropItemContentWritten();
        PumpFor(100);
        slot.ShowState = "Show";
        slot.IsShow = true;
        PopupSpeaker.NotifyDropItemContentWritten();
        WaitOrFail(() => Of("drop-publish").Count == 2, 3000, "明确退场后同物允许再播");
    }

    /// <summary>Reward-R04：确定退场后同槽复用。</summary>
    static void Case5004()
    {
        UseTolk();
        SetupBasic(withPopupModule: false, withDropModule: true);
        Input("16号0号槽获得辟火罩 → HideComplete → 同槽再获得辟火罩。");
        Expect("明确退场清键，同槽复用后同物再播一次；复查两次。");

        var md = NewDropPage();
        var slot = new DropWidget { ShowState = "Show", IsShow = true, TxtName = "辟火罩", TxtNum = "1" };
        md.DropItemList.Add(slot);
        PopupSpeaker.NotifyDropItemContentWritten();
        WaitOrFail(() => Of("drop-publish").Count == 1, 3000, "首次发布");
        PumpUntilQuiet(100, 1200);

        slot.ShowState = "HideComplete";
        slot.IsShow = false;
        PopupSpeaker.NotifyDropItemContentWritten();
        PumpFor(100);

        slot.ShowState = "Show";
        slot.IsShow = true;
        PopupSpeaker.NotifyDropItemContentWritten();
        WaitOrFail(() => Of("drop-publish").Count == 2, 3000, "复用后再播");
        Need(TextsOf("drop-publish").SequenceEqual(new[] { "获得辟火罩×1", "获得辟火罩×1" }), "两次文本");
        NeedHistory(2, 1);
    }

    /// <summary>Reward-R05：升级与打坐交替，换来源先把上一句交出去。</summary>
    static void Case5005()
    {
        UseTolk();
        SetupBasic(withPopupModule: false, withProgressModule: true);
        Action<string> observer = text => Sim.Record("progress-event", text: text, channel: "ProgressEvent", result: "published");
        PopupSpeaker.OnProgressAnnounce += observer;
        try
        {
            Input("等级(原因1)进入60ms合句，随后立即经验(原因114)换来源。");
            Expect("来源切换先交出「等级提升」，打坐再单独交出「获得经验10」；两句顺序固定。");

            FireLevel(1, 10, 11);
            FireXp(114, 100, 110);
            WaitOrFail(() => Of("progress-event").Count == 2, 3000, "两句都交出");
            PumpUntilQuiet(120, 1500);
            Need(TextsOf("progress-event").SequenceEqual(new[] { "等级提升", "获得经验10" }), "顺序与文本");
            NeedTolkReceives("等级提升", "获得经验10");
        }
        finally { PopupSpeaker.OnProgressAnnounce -= observer; }
    }

    /// <summary>Reward-R06：合句窗口内合并、窗口后分开。</summary>
    static void Case5006()
    {
        UseTolk();
        SetupBasic(withPopupModule: false, withProgressModule: true);
        Action<string> observer = text => Sim.Record("progress-event", text: text, channel: "ProgressEvent", result: "published");
        PopupSpeaker.OnProgressAnnounce += observer;
        try
        {
            Input("打坐：经验与灵光点相隔20ms（窗口内）；升级：先等60ms窗口结束，再发灵光点（窗口后）。");
            Expect("窗口内合为「获得经验10，灵光点 +1」一句；窗口后的灵光点独立成句「灵光点 +1」。");

            Need((int)typeof(PopupSpeaker).GetField("ProgressCoalesceMs", StaticAny)!.GetRawConstantValue()! == 60,
                "合句计时请求必须为60ms");
            FireXp(114, 100, 110);
            Thread.Sleep(20);
            FireTalent(114, 3, 4);
            WaitOrFail(() => Of("progress-event").Count == 1, 3000, "打坐合句");
            Need(Of("progress-event")[0].Text == "获得经验10，灵光点 +1", "打坐合句文本");
            PumpUntilQuiet(120, 1200);

            FireLevel(1, 10, 11);
            WaitOrFail(() => Of("progress-event").Count == 2, 3000, "升级句");
            PumpUntilQuiet(120, 1200);
            FireTalent(1, 3, 4);
            WaitOrFail(() => Of("progress-event").Count == 3, 3000, "窗口后的灵光点");
            Need(Of("progress-event")[1].Text == "等级提升", "升级句文本");
            Need(Of("progress-event")[2].Text == "灵光点 +1", "窗口后独立句");
        }
        finally { PopupSpeaker.OnProgressAnnounce -= observer; }
    }

    /// <summary>Reward-R07：旧回调已投递，停止重开后不得领取新批。</summary>
    static void Case5007()
    {
        UseTolk();
        SetupBasic(withPopupModule: false, withProgressModule: true);
        Action<string> observer = text => Sim.Record("progress-event", text: text, channel: "ProgressEvent", result: "published");
        PopupSpeaker.OnProgressAnnounce += observer;
        try
        {
            Input("等级进入60ms合句，已投递到游戏线程的任务被扣住 → Stop/Start → 执行旧任务。");
            Expect("旧任务真实执行一次，但不发布任何进度事件、不写复查。");

            FireLevel(1, 10, 11);
            WaitNoPump(() => FThreading.PendingCount == 1, 3000, "旧合句回调已投递");
            var held = FThreading.TakeOne();
            PopupSpeaker.Stop();
            PopupSpeaker.Start();
            FThreading.PumpAll();
            // 重启后先起新一批，再执行旧回调：旧任务不得提前领取新批。
            FireLevel(1, 11, 12);
            int executedBefore = Of("game-executed").Count;
            held();
            Need(Of("game-executed").Count == executedBefore + 1, "旧回调应真实执行");
            Need(Of("progress-event").Count == 0, "旧回调不得发布");
            NeedHistories(0);

            WaitOrFail(() => Of("progress-event").Count == 1, 3000, "重启后新批正常");
            Need(Of("progress-event")[0].Text == "等级提升", "新批文本");
        }
        finally { PopupSpeaker.OnProgressAnnounce -= observer; }
    }

    /// <summary>Reward-R08：停止重开两轮，各轮正常且不串批。</summary>
    static void Case5008()
    {
        UseTolk();
        SetupBasic(withPopupModule: false, withProgressModule: true);
        Action<string> observer = text => Sim.Record("progress-event", text: text, channel: "ProgressEvent", result: "published");
        PopupSpeaker.OnProgressAnnounce += observer;
        try
        {
            Input("打坐一轮 → Stop/Start → 升级一轮 → 再 Stop/Start 并扣住旧回调；旧回调晚到不串批。");
            Expect("两轮各自发布一次；第三轮旧回调不产出；无多余复查。");

            FireXp(114, 100, 110);
            WaitOrFail(() => Of("progress-event").Count == 1, 3000, "第一轮");
            NeedHistory(1, 1);

            PopupSpeaker.Stop();
            PopupSpeaker.Start();
            FThreading.PumpAll();
            FireLevel(1, 10, 11);
            WaitOrFail(() => Of("progress-event").Count == 2, 3000, "第二轮");
            Need(Of("progress-event")[1].Text == "等级提升", "第二轮文本");

            FireLevel(1, 11, 12);
            WaitNoPump(() => FThreading.PendingCount == 1, 3000, "第三轮旧回调已投递");
            var held = FThreading.TakeOne();
            PopupSpeaker.Stop();
            PopupSpeaker.Start();
            FThreading.PumpAll();
            held();
            PumpFor(150);
            Need(Of("progress-event").Count == 2, "第三轮旧回调不得产出");
            NeedHistories(2);
        }
        finally { PopupSpeaker.OnProgressAnnounce -= observer; }
    }

    /// <summary>Reward-R09：横幅期间掉落留队，关闭横幅后整批送达；无横幅时按原 80ms 合批。</summary>
    static void Case5009()
    {
        UseTolk();
        SetupBasic(withPopupModule: true, withDropModule: true);
        Input("显示50号横幅 → 16号掉落龙胆×1进入待念 → 关闭横幅 → 再退场后显示灵蕴×1（无横幅）。");
        Expect("横幅期间不发布；关横幅后整批发布一次；之后无横幅掉落仍按原 80ms 合批发布。");

        var banner = new DemoPage { TxtTitle = "横幅", TxtContent = "教学横幅" };
        ShowActivated(banner, EnPageID.SimpleTips);
        WaitOrFail(() => Of("tolk-receive").Any(e => e.Text == "横幅。教学横幅"), 3000, "横幅弹出");
        PumpUntilQuiet(100, 1200);

        var md = NewDropPage();
        var slot = new DropWidget { ShowState = "Show", IsShow = true, TxtName = "龙胆", TxtNum = "1" };
        md.DropItemList.Add(slot);
        PopupSpeaker.NotifyDropItemContentWritten();
        PumpFor(150);
        Need(Of("drop-publish").Count == 0, "横幅在屏时掉落不得发布");

        GSG.UIMgr!.Close(banner);
        PopupSpeaker.NotifyPageClosed(EnPageID.SimpleTips);
        WaitOrFail(() => Of("drop-publish").Count == 1, 3000, "关横幅后掉落发布");
        PumpUntilQuiet(120, 1500);
        Need(TextsOf("drop-publish")[0] == "获得龙胆×1", "第一批文本");

        slot.ShowState = "Min";
        slot.IsShow = false;
        PopupSpeaker.NotifyDropItemContentWritten();
        PumpFor(100);
        slot.ShowState = "Show";
        slot.IsShow = true;
        slot.TxtName = "灵蕴";
        PopupSpeaker.NotifyDropItemContentWritten();
        WaitOrFail(() => Of("drop-publish").Count == 2, 3000, "无横幅时掉落合批发布");
        PumpUntilQuiet(120, 1500);
        Need(TextsOf("drop-publish").SequenceEqual(new[] { "获得龙胆×1", "获得灵蕴×1" }), "两批文本与顺序");
    }

    /// <summary>Reward-R10：静音在合批中途开启，事件与复查保留、不补念。</summary>
    static void Case5010()
    {
        UseTolk();
        SetupBasic(withPopupModule: false, withDropModule: true);
        Input("掉落入队后立即静音 → 等80ms合批开口 → 解静音 → 新获得一件。");
        Expect("静音批仍发布事件、写复查、留一次静音痕迹；解静音不补念；新件正常送达。");

        var md = NewDropPage();
        var slot = new DropWidget { ShowState = "Show", IsShow = true, TxtName = "龙胆", TxtNum = "1" };
        md.DropItemList.Add(slot);
        PopupSpeaker.NotifyDropItemContentWritten();
        A11yTolk.Suppressed = true;   // 已入队、尚未开口：中途静音
        WaitOrFail(() => Of("drop-publish").Count == 1, 3000, "静音批仍发布");
        PumpUntilQuiet(100, 1200);
        NeedHistory(1, 1);
        Need(TextsOf("tolk-suppressed").SequenceEqual(new[] { "获得龙胆×1" }), "静音痕迹一次");
        Need(TextsOf("tolk-receive").Length == 0, "静音中不得出声");

        A11yTolk.Suppressed = false;
        PumpFor(150);
        Need(TextsOf("tolk-receive").Length == 0, "解静音不补念");

        slot.ShowState = "Min";
        slot.IsShow = false;
        PopupSpeaker.NotifyDropItemContentWritten();
        PumpFor(100);
        slot.ShowState = "Show";
        slot.IsShow = true;
        slot.TxtName = "灵蕴";
        PopupSpeaker.NotifyDropItemContentWritten();
        WaitOrFail(() => TextsOf("tolk-receive").Contains("获得灵蕴×1"), 3000, "新件正常送达");
        PumpUntilQuiet(120, 1200);
        Need(TextsOf("drop-publish").SequenceEqual(new[] { "获得龙胆×1", "获得灵蕴×1" }), "两批发布");
        NeedHistory(2, 2);
    }

    /// <summary>Reward-R12：葫芦回复与普通弹窗并发，两条输出互不误清。</summary>
    static void Case5012()
    {
        UseTolk();
        SetupBasic(withPopupModule: true, withDropModule: false);
        Input("显示50号普通弹窗 → 玩家喝葫芦（饮数3→2，200ms后读回复量）→ 关闭弹窗。");
        Expect("普通弹窗照常发布并送达一次；葫芦即时主动播报「回复生命30，回复气力20，剩余2次」；两者互不清除。");

        GameState.IsInGame = true;
        var pawn = new APawn();
        WkUtils.ControlledPawn = pawn;
        var container = new BUC_AttrContainer();
        BGU_DataUtil.Container = container;
        BGUFunctionLibraryCS.Hp = 50f;
        BGUFunctionLibraryCS.Mp = 30f;
        PopupSpeaker.HookGourdContainer(pawn);
        Need(container.HandlerCount == 1, "葫芦属性容器应已订阅");

        var popup = new DemoPage { TxtTitle = "提示", TxtContent = "升级确认" };
        ShowActivated(popup, EnPageID.SimpleTips);
        WaitOrFail(() => TextsOf("tolk-receive").Contains("提示。升级确认"), 3000, "普通弹窗送达");
        PumpUntilQuiet(100, 1200);

        container.Fire(186, 3f, 2f);
        BGUFunctionLibraryCS.Hp = 80f;
        BGUFunctionLibraryCS.Mp = 50f;
        WaitOrFail(() => TextsOf("tolk-receive").Contains("回复生命30，回复气力20，剩余2次"),
            3000, "葫芦回复送达");
        PumpUntilQuiet(100, 1200);
        NeedTolkReceives("提示。升级确认", "回复生命30，回复气力20，剩余2次");
        Need(Of("tolk-receive")[1].Interrupt, "葫芦回复保持主动打断");
        NeedPopupEvents("提示。升级确认");
        NeedHistory(1, 1);

        GSG.UIMgr!.Close(popup);
        PopupSpeaker.NotifyPageClosed(EnPageID.SimpleTips);
        PumpFor(150);
        NeedPopupEvents("提示。升级确认");
        NeedHistory(1, 1);
    }

    /// <summary>Reward-Mix2：击败横幅占用、普通弹窗、进度、掉落与战斗状态（页24）同时出现。</summary>
    static void Case5013()
    {
        UseTolk();
        SetupBasic(withPopupModule: true, withDropModule: true, withProgressModule: true);
        Input("BannerHold 占用（已击败Boss）→ 50号弹窗 → 升级合句 → 掉落遇页面横幅留队 → 关页面 → 页24收起放行。");
        Expect("横幅占用期间弹窗/进度/掉落均暂存；关页面后掉落才发布但仍被横幅压住；页24收起后按原顺序一次补齐，无重复无丢失。");

        BannerHold.SpeakBanner("已击败Boss");
        NeedTolkReceives("已击败Boss");

        var popup = new DemoPage { TxtTitle = "提示", TxtContent = "横幅占用中的普通弹窗" };
        ShowActivated(popup, EnPageID.SimpleTips);
        WaitOrFail(() => Of("popup-event").Any(), 3000, "弹窗事件发布");
        WaitOrFail(() => Of("tolk-held").Count == 1, 2000, "弹窗语音被横幅暂存");

        FireLevel(1, 10, 11);
        WaitOrFail(() => Of("tolk-held").Count == 2, 2000, "升级语音被横幅暂存");

        var md = NewDropPage();
        md.DropItemList.Add(new DropWidget { ShowState = "Show", IsShow = true, TxtName = "龙胆", TxtNum = "1" });
        PopupSpeaker.NotifyDropItemContentWritten();
        PumpFor(150);
        Need(Of("drop-publish").Count == 0, "页面横幅仍在时掉落不得发布");

        GSG.UIMgr!.Close(popup);
        PopupSpeaker.NotifyPageClosed(EnPageID.SimpleTips);
        WaitOrFail(() => Of("drop-publish").Count == 1, 3000, "关页面后掉落发布");
        WaitOrFail(() => Of("tolk-held").Count == 3, 2000, "掉落语音被横幅暂存");
        Need(Of("tolk-receive").Count == 1, "横幅占用期间不得提前出声");

        BannerHold.NotifyPageActive(EnPageID.Defeated, false);
        WaitOrFail(() => Of("tolk-receive").Count == 4, 3000, "页24收起后按顺序补齐");
        PumpUntilQuiet(120, 1500);
        NeedTolkReceives("已击败Boss", "提示。横幅占用中的普通弹窗", "等级提升", "获得龙胆×1");
        NeedHistory(3, 3);
        NeedPopupEvents("提示。横幅占用中的普通弹窗");
        Need(Of("drop-publish").Count == 1, "整个混合轨迹掉落只发布一次");
    }
}
