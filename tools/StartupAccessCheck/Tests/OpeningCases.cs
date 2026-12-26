using System.Reflection;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Patches;
using WkAccess.BM.UI;

namespace WkAccess.Tests
{
    /// <summary>第 33 项：只用替身原生回调和真实 Harmony 后置，不碰系统输入。</summary>
    internal static class OpeningCases
    {
        const string Advice =
            "健康游戏忠告。抵制不良游戏，拒绝盗版游戏。注意自我保护，谨防受骗上当。"
            + "适度游戏益脑，沉迷游戏伤身。合理安排时间，享受健康生活。";
        const string Logo = "游戏科学。";
        const string Title = "黑神话：悟空。";

        static void Noop() { }
        static UILoginNotice NewPage()
        {
            var page = new UILoginNotice();
            page.NativeConstruct();
            return page;
        }
        static VILoginNotice Notice(EnLoginNoticeState kind)
        {
            var page = NewPage();
            var child = page.AddChild(kind);
            page.SelectChild(child);
            return child;
        }
        static void Show(VILoginNotice view) => view.ShowNotice(Noop);

        static UIStartGame ConstructTitle(bool firstShow, bool showing = true)
        {
            var title = new UIStartGame(firstShow);
            GSG.UIMgr.Top = title;
            title.NativeConstruct(showing);
            return title;
        }

        static (VILoginNotice Health, VILoginNotice LogoView, UIStartGame Title) FullOpening(long baseMs = 0)
        {
            Harness.SetTime(baseMs + 100);
            var health = Notice(EnLoginNoticeState.HealthAdvice);
            Show(health);
            Harness.SetTime(baseMs + 6000);
            var logo = Notice(EnLoginNoticeState.Logo);
            Show(logo);
            Harness.SetTime(baseMs + 12000);
            var title = ConstructTitle(firstShow: true);
            Harness.SetTime(baseMs + 18000);
            title.NativeFinishOpeningAnimation(0);
            return (health, logo, title);
        }

        internal static void Register(List<(string Id, string Name, Action Run)> cases)
        {
            void Add(string id, string name, Action run) => cases.Add((id, name, run));

            Add("S33-01", "首次启动：动画完成回调进标题，三段全文按实际事件顺序各一次", () =>
            {
                Harness.Start();
                Harness.SetTime(100);
                var health = Notice(EnLoginNoticeState.HealthAdvice);
                AssertEx.Silent("忠告仅构造、尚未 ShowNotice");
                Show(health);
                AssertEx.Texts(Advice);
                AssertEx.Equal(1, health.NativeShowRequests, "忠告原生 ShowNotice 次数");

                Harness.SetTime(6000);
                var logo = Notice(EnLoginNoticeState.Logo);
                AssertEx.Texts(Advice);
                Show(logo);
                AssertEx.Texts(Advice, Logo);

                Harness.SetTime(12000);
                var title = ConstructTitle(firstShow: true);
                AssertEx.Texts(Advice, Logo);
                AssertEx.Equal(0, title.NativeTitleTicks, "标题原生 Tick 未被模组调用");

                Harness.SetTime(18000);
                title.NativeFinishOpeningAnimation(0);
                AssertEx.Texts(Advice, Logo, Title);
                var spoken = Recorder.Speeches();
                AssertEx.Equal(100L, spoken[0].Time, "忠告播报时刻");
                AssertEx.Equal(6000L, spoken[1].Time, "品牌播报时刻");
                AssertEx.Equal(18000L, spoken[2].Time, "标题播报时刻");
                AssertEx.True(spoken.All(x => !x.Interrupt), "三段均不打断前句");
                AssertEx.Equal(0, title.AnyKeyCallsFromMod, "模组对原生任意键入的调用次数");
                AssertEx.Equal(0, title.PlayerAnyKeyCalls, "本用例未模拟玩家按键");
            });

            Add("S33-02", "标题序列事件 EnableAnykey 的原生状态写入可替代轮询", () =>
            {
                Harness.Start();
                Harness.SetTime(777);
                var title = ConstructTitle(firstShow: true);
                title.NativeFireAniSequence("Other");
                AssertEx.Silent("无关键序列事件且状态仍为 Min");
                title.NativeFireAniSequence("EnableAnykey");
                AssertEx.Texts(Title);
                AssertEx.Equal(777L, Recorder.Speeches()[0].Time, "序列事件播报时刻");
                AssertEx.Equal(0, title.NativeTitleTicks, "未借标题 Tick 探测");
                AssertEx.Equal(0, title.AnyKeyCallsFromMod, "模组零原生输入调用");
            });

            Add("S33-03", "以后启动/重新初始化：新一轮三段重新播，次数不叠", () =>
            {
                Harness.Start();
                var first = FullOpening(0);
                AssertEx.Texts(Advice, Logo, Title);
                AssertEx.Equal(0, first.Title.AnyKeyCallsFromMod, "第一轮零输入");

                Harness.Restart();
                var second = FullOpening(1000);
                AssertEx.Texts(Advice, Logo, Title);
                var spoken = Recorder.Speeches();
                AssertEx.Equal(1100L, spoken[0].Time, "第二轮忠告时刻");
                AssertEx.Equal(7000L, spoken[1].Time, "第二轮品牌时刻");
                AssertEx.Equal(19000L, spoken[2].Time, "第二轮标题时刻");
                AssertEx.Equal(0, second.Title.AnyKeyCallsFromMod, "第二轮零输入");
            });

            Add("S33-04", "跳过/未出现：只构造未展示不读，隐藏品牌不补读标题", () =>
            {
                Harness.Start();
                var page = NewPage();
                var health = page.AddChild(EnLoginNoticeState.HealthAdvice);
                var logo = page.AddChild(EnLoginNoticeState.Logo);
                AssertEx.Silent("两视图只构造未展示");
                page.SelectChild(health);
                Harness.SetTime(30);
                Show(health);
                AssertEx.Texts(Advice);
                Harness.SetTime(80);
                page.SelectChild(logo);
                Show(logo);
                AssertEx.Texts(Advice, Logo);
                logo.HideNotice(Noop); // 玩家/游戏跳过正在展示的品牌：不会新增整句。
                AssertEx.Texts(Advice, Logo);
                Harness.SetTime(3000);
                var title = ConstructTitle(firstShow: true);
                AssertEx.Texts(Advice, Logo);
                AssertEx.Equal(0, title.AnyKeyCallsFromMod, "跳过路径不模拟进入");
            });

            Add("S33-05", "重复回调：同公告重复 Show、标题多个完成回调重复触发均只读一次", () =>
            {
                Harness.Start();
                var health = Notice(EnLoginNoticeState.HealthAdvice);
                Show(health);
                Show(health);
                AssertEx.Texts(Advice);
                var logo = Notice(EnLoginNoticeState.Logo);
                Show(logo);
                Show(logo);
                AssertEx.Texts(Advice, Logo);
                var title = ConstructTitle(firstShow: true);
                title.NativeFinishOpeningAnimation(0);
                title.NativeFinishOpeningAnimation(0);
                title.NativeFinishOpeningAnimation(1);
                title.NativeFireAniSequence("EnableAnykey");
                title.NativeFireAniSequence("EnableAnykey");
                AssertEx.Texts(Advice, Logo, Title);
                AssertEx.Equal(2, health.NativeShowRequests, "忠告原生入口连调两次");
                AssertEx.Equal(2, logo.NativeShowRequests, "品牌原生入口连调两次");
                AssertEx.Equal(0, title.AnyKeyCallsFromMod, "重复状态信号未触发输入");
            });

            Add("S33-06", "玩家自行按键与返回：模组零调用，原生状态跳过不重念", () =>
            {
                Harness.Start();
                var opening = FullOpening(0);
                var title = opening.Title;
                AssertEx.Texts(Advice, Logo, Title);
                AssertEx.Equal(0, title.AnyKeyCallsFromMod, "播报前后模组未调用任意键入");
                title.SimulatePlayerPressAnyKey();
                AssertEx.Equal(0, title.AnyKeyCallsFromMod, "玩家按键不是模组调用");
                AssertEx.Equal(1, title.PlayerAnyKeyCalls, "替身模拟玩家按了一次");
                AssertEx.Texts(Advice, Logo, Title);
                title.NativeFinishAnyKeyHide();
                title.SetShowingNative(false);
                title.SetShowingNative(true);
                title.NativeFinishOpeningAnimation(0);
                AssertEx.Texts(Advice, Logo, Title);
                AssertEx.Equal(0, title.AnyKeyCallsFromMod, "跳过动画及回显全程模组零输入");
            });

            Add("S33-07", "从游戏返回标题：跳过任意键的 AnyKeyHide 静默；真进 AnyKeyShow 才重读", () =>
            {
                Harness.Start();
                var opening = FullOpening(0);
                opening.Title.NativeDestruct();
                Harness.SetTime(40000);
                Recorder.Clear();
                Harness.SetTime(41000);
                var skipped = ConstructTitle(firstShow: false);
                AssertEx.Silent("返回标题且 UIState=AnyKeyHide");
                skipped.NativeFinishOpeningAnimation(0); // 状态不是 Min，回调不改 UIState。
                AssertEx.Silent("AnyKeyHide 下动画完成回调也不误报标题");
                AssertEx.Equal(0, skipped.AnyKeyCallsFromMod, "返回路径模组零输入");

                Harness.SetTime(50000);
                var actualOpening = ConstructTitle(firstShow: true);
                AssertEx.Silent("新实例先到 Min");
                actualOpening.NativeFinishOpeningAnimation(1);
                AssertEx.Texts(Title);
                AssertEx.Equal(50000L, Recorder.Speeches()[0].Time, "真正进入标题状态的时刻");
                AssertEx.True(opening.Title != skipped && skipped != actualOpening, "页面实例身份互不相同");
            });

            Add("S33-08", "标题未显示不抢报：IsShowing 原生属性变真时补读已经到达的 AnyKeyShow", () =>
            {
                Harness.Start();
                var title = ConstructTitle(firstShow: true, showing: false);
                Harness.SetTime(2000);
                title.NativeFinishOpeningAnimation(0);
                AssertEx.Silent("状态 AnyKeyShow 但 IsShowing=false");
                Harness.SetTime(5000);
                title.SetShowingNative(true);
                AssertEx.Texts(Title);
                AssertEx.Equal(5000L, Recorder.Speeches()[0].Time, "由 IsShowing 变化事件触发");
                AssertEx.Equal(0, title.AnyKeyCallsFromMod, "只读事件零输入");
            });

            Add("S33-09", "品牌只读游戏科学：不误播存档提示；新策略对 ArchiveMark 保持静默", () =>
            {
                Harness.Start();
                var logo = Notice(EnLoginNoticeState.Logo);
                Show(logo);
                AssertEx.Texts(Logo);
                string only = Recorder.Speeches()[0].Text;
                AssertEx.True(!only.Contains("按e") && !only.Contains("确认") && !only.Contains("存档") && !only.Contains("登录公告"),
                    "品牌画面混入了存档/确认提示：" + only);
                var archive = Notice(EnLoginNoticeState.ArchiveMark);
                Show(archive);
                AssertEx.Texts(Logo);
                AssertEx.True(Recorder.Speeches().All(x => !x.Interrupt), "开场提示不打断前句");
            });

            Add("S33-10", "保留原存档标记提示：新策略不抢，原 LoginNoticeAnnouncer 仍读按e确认", () =>
            {
                Harness.Start();
                LoginNoticeAnnouncer.Start();
                var rawPage = new UILoginNotice();
                rawPage.SetNoticeListForTest(EnLoginNoticeState.ArchiveMark);
                GSUIPagePropWatch.CurrentPage = rawPage;
                Harness.SetTime(0);
                var archive = Notice(EnLoginNoticeState.ArchiveMark);
                Show(archive);
                AssertEx.Silent("新策略不读 ArchiveMark，等待原提示");
                LoginNoticeAnnouncer.NotifyPageActivated(EnPageID.LoginNotice);
                AssertEx.True(Recorder.WaitForSpeechCount(1, 2000), "原 LoginNoticeAnnouncer 400ms 一次性定时器未发声");
                System.Threading.Thread.Sleep(120);
                var spoken = Recorder.Speeches();
                AssertEx.Texts("登录公告页面，按e键确认。");
                AssertEx.True(spoken[0].Interrupt, "原存档标记提示保持 interrupt:true");
                AssertEx.Equal(1, spoken.Length, "原提示恰好一次，新策略未重复");
            });

            Add("S33-11", "重复 Start 策略不叠加：只重订一份，每段仍只读一次", () =>
            {
                Harness.Start();
                StartupAccessAnnouncer.Start();
                StartupAccessAnnouncer.Start();
                Harness.SetTime(10);
                var health = Notice(EnLoginNoticeState.HealthAdvice);
                Show(health);
                var logo = Notice(EnLoginNoticeState.Logo);
                Show(logo);
                var title = ConstructTitle(firstShow: true);
                title.NativeFinishOpeningAnimation(0);
                AssertEx.Texts(Advice, Logo, Title);
                AssertEx.Equal(0, title.AnyKeyCallsFromMod, "重复 Start 未产生输入");
            });

            Add("S33-12", "Stop 后及同程序集重启后旧回调失效；新实例重新播", () =>
            {
                Harness.Start();
                var old = FullOpening(0);
                AssertEx.Texts(Advice, Logo, Title);
                StartupAccessAnnouncer.Stop();
                Recorder.Clear();
                Show(old.Health); // Harmony 仍挂着，策略已退订/失活。
                Show(old.LogoView);
                old.Title.NativeFireAniSequence("EnableAnykey");
                old.Title.NativeFinishOpeningAnimation(1);
                AssertEx.Silent("Stop 后旧公告/旧标题回调");
                AssertEx.Equal(0, old.Title.AnyKeyCallsFromMod, "Stop 后零输入");

                Harness.Start(); // 重新 Apply：本轮清空身份，旧实例没有本轮资格。
                Harness.SetTime(1000);
                Recorder.Clear();
                Show(old.Health);
                Show(old.LogoView);
                old.Title.NativeFireAniSequence("EnableAnykey");
                old.Title.NativeFinishOpeningAnimation(1);
                old.Health.ShowNotice(Noop);
                AssertEx.Silent("重启后上一轮旧回调");

                Harness.SetTime(2000);
                var current = NewPage();
                var health = current.AddChild(EnLoginNoticeState.HealthAdvice);
                var logo = current.AddChild(EnLoginNoticeState.Logo);
                current.SelectChild(health);
                Show(health);
                current.SelectChild(logo);
                Show(logo);
                Harness.SetTime(2500);
                var title = ConstructTitle(firstShow: true);
                title.NativeFinishOpeningAnimation(0);
                AssertEx.Texts(Advice, Logo, Title);
                Show(old.Health);
                old.Title.NativeFireAniSequence("EnableAnykey");
                AssertEx.Texts(Advice, Logo, Title);
                AssertEx.Equal(0, title.AnyKeyCallsFromMod, "新轮也零输入");
            });

            Add("S33-14", "公告关闭后旧动画迟到不播，新页仍可播", () =>
            {
                Harness.Start();
                var page = NewPage();
                var old = page.AddChild(EnLoginNoticeState.Logo);
                page.SelectChild(old);
                page.SetShowingNative(false);
                Show(old);
                AssertEx.Silent("已关闭公告");
                Show(Notice(EnLoginNoticeState.Logo));
                AssertEx.Texts(Logo);
            });

            Add("S33-15", "公告父页被替换，旧页尚未完成退场", () =>
            {
                Harness.Start();
                var old = Notice(EnLoginNoticeState.HealthAdvice);
                var current = Notice(EnLoginNoticeState.HealthAdvice);
                Show(old);
                AssertEx.Silent("已替换公告");
                Show(current);
                AssertEx.Texts(Advice);
            });

            Add("S33-16", "同页重建列表，旧子画面与非当前项不能抢读", () =>
            {
                Harness.Start();
                var page = NewPage();
                var old = page.AddChild(EnLoginNoticeState.Logo);
                page.Rebuild();
                var now = page.AddChild(EnLoginNoticeState.Logo);
                var skipped = page.AddChild(EnLoginNoticeState.HealthAdvice);
                page.SelectChild(now);
                Show(old);
                Show(skipped);
                AssertEx.Silent("非当前子画面");
                Show(now);
                AssertEx.Texts(Logo);
            });

            Add("S33-17", "标题动画先结束，恢复输入时读一次，销毁摘订阅", () =>
            {
                Harness.Start();
                var title = ConstructTitle(true);
                title.SetBlockedNative(true);
                title.NativeFinishOpeningAnimation();
                AssertEx.Silent("原生输入仍被阻挡");
                title.SetBlockedNative(false);
                AssertEx.Texts(Title);
                title.SetBlockedNative(true);
                title.SetBlockedNative(false);
                AssertEx.Texts(Title);
                AssertEx.Equal(0, title.AnyKeyCallsFromMod, "恢复输入不自动按键");
                title.NativeDestruct();
                AssertEx.True(title.CanInput.OnValueChanged == null && title.IsShowing.OnValueChanged == null,
                    "销毁后必须摘掉两个通知");
            });

            Add("S33-18", "标题等待期间玩家已自行跳过，恢复输入不补读", () =>
            {
                Harness.Start();
                var title = ConstructTitle(true);
                title.SetBlockedNative(true);
                title.NativeFinishOpeningAnimation();
                title.SimulatePlayerPressAnyKey();
                title.SetBlockedNative(false);
                AssertEx.Silent("玩家已按键");
                AssertEx.Equal(0, title.AnyKeyCallsFromMod, "全程无模组按键");
            });

            Add("S33-19", "旧标题恢复可操作与重复启停均不干扰新页", () =>
            {
                Harness.Start();
                var old = ConstructTitle(true);
                old.SetBlockedNative(true);
                old.NativeFinishOpeningAnimation();
                var current = ConstructTitle(true);
                AssertEx.True(old.CanInput.OnValueChanged == null && old.IsShowing.OnValueChanged == null,
                    "替换后旧页不得保留订阅");
                old.SetBlockedNative(false);
                AssertEx.Silent("旧页恢复输入");
                current.NativeFinishOpeningAnimation();
                AssertEx.Texts(Title);
                StartupAccessAnnouncer.Stop();
                AssertEx.True(current.CanInput.OnValueChanged == null && current.IsShowing.OnValueChanged == null,
                    "停止后不得保留订阅");
            });

            Add("S33-20", "重启后上轮公告重建子画面，仍不得借当前轮播报", () =>
            {
                Harness.Start();
                var old = NewPage();
                Harness.Restart();
                var late = old.AddChild(EnLoginNoticeState.Logo);
                old.SelectChild(late);
                Show(late);
                AssertEx.Silent("上轮父页重建的公告");
                Show(Notice(EnLoginNoticeState.Logo));
                AssertEx.Texts(Logo);
            });

            Add("S33-13", "标题零轮询、零自动按键挂点：Harmony 元数据与原生替身计数双证", () =>
            {
                Harness.Start();
                Type titleType = typeof(UIShaderCompiling).Assembly.GetType("B1UI.GSUI.UIStartGame")!;
                var titleTick = AccessTools.DeclaredMethod(titleType, "OnUIPageTickImpl", new[] { typeof(float) });
                var titleAnyKey = AccessTools.DeclaredMethod(titleType, "OnUIActionAnyKey", new[] { typeof(FKey) });
                AssertEx.True(titleTick != null && titleAnyKey != null, "替身标题目标方法存在");
                AssertEx.True(Harmony.GetPatchInfo(titleTick!) == null, "UIStartGame.OnUIPageTickImpl 被挂补丁（禁止轮询）");
                AssertEx.True(Harmony.GetPatchInfo(titleAnyKey!) == null, "UIStartGame.OnUIActionAnyKey 被挂补丁（禁止自动按键）");

                var shaderTick = AccessTools.DeclaredMethod(typeof(UIShaderCompiling), "OnUIPageTickImpl", new[] { typeof(float) });
                var info = Harmony.GetPatchInfo(shaderTick);
                AssertEx.True(info != null && info.Postfixes.Any(p => p.owner == Harness.HarmonyId),
                    "着色器页自身 Tick 应挂正规后置（反证 Harmony 查询有效）");

                var generated = titleType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .Where(m => m.Name.StartsWith("<PlayAnimtionOnConstruct>b__", StringComparison.Ordinal)).ToArray();
                AssertEx.Equal(2, generated.Length, "替身标题动画完成回调数量");
                foreach (var cb in generated)
                    AssertEx.True(Harmony.GetPatchInfo(cb) != null, "未挂标题原生完成回调 " + cb.Name);
                AssertEx.Equal(11, StartupAccessPatch.MountedCount, "只挂 11 个允许的原生入口");
            });
        }
    }
}
