using WkAccess.A11yMod;

namespace WkAccess.Tests
{
    /// <summary>第 35 项：虚拟 MonotonicClock 精确回放原生 Tick / OnStateChanged 回调。</summary>
    internal static class ShaderCases
    {
        const string Done = "着色器编译完成。";

        static (UIShaderCompiling Page, BGW_PSOAdaptorMgr Mgr) Make(
            float ratio, EFullCompilationState state = EFullCompilationState.Compiling, bool showing = true)
        {
            var mgr = new BGW_PSOAdaptorMgr { CurrentRatio = ratio };
            mgr.SetStateNative(state);
            var page = new UIShaderCompiling(mgr);
            page.NativeConstruct(showing);
            return (page, mgr);
        }

        static void Tick(UIShaderCompiling page, long ms)
        {
            Harness.SetTime(ms);
            page.NativeTick();
        }

        static void Go(UIShaderCompiling page, long ms, EFullCompilationState next)
        {
            Harness.SetTime(ms);
            page.NativeTransition(next);
        }

        internal static void Register(List<(string Id, string Name, Action Run)> cases)
        {
            void Add(string id, string name, Action run) => cases.Add((id, name, run));

            Add("S35-01", "首个有效值 0：立即完整读 0.00%，只读一次进度", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(0f);
                AssertEx.Silent("仅构造，尚无页面回调");
                AssertEx.Equal(0, mgr.PercentReads, "构造阶段不得读进度");
                Tick(page, 0);
                AssertEx.Texts("正在进行着色器编译，0.00%。");
                AssertEx.Equal(1, mgr.PercentReads, "首值一次进度 getter");
                AssertEx.Equal(0L, Recorder.Speeches()[0].Time, "首次立即可读时刻");
                AssertEx.True(!Recorder.Speeches()[0].Interrupt, "进度不打断前句");
            });

            Add("S35-02", "首个有效值 0.1234：首次立即播报且百分比两位小数", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(0.1234f);
                Tick(page, 12345);
                AssertEx.Texts("正在进行着色器编译，12.34%。");
                AssertEx.Equal(12345L, Recorder.Speeches()[0].Time, "首值不被节流");
                AssertEx.Equal(1, mgr.PercentReads, "一次进度 getter");
            });

            Add("S35-03", "首个有效值 1：边界包含，读 100.00% 但不报完成", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(1f);
                Tick(page, 50);
                AssertEx.Texts("正在进行着色器编译，100.00%。");
                AssertEx.Equal(1, mgr.PercentReads, "一次进度 getter");
                AssertEx.True(Recorder.Speeches().All(x => x.Text != Done), "仅 100% 不得报完成");
            });

            Add("S35-04", "无效数值不播不启动：NaN/负/大于1/正负无穷，之后首个有效值立即", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(float.NaN);
                Tick(page, 0);
                AssertEx.Silent("NaN");
                mgr.CurrentRatio = -0.0001f;
                Tick(page, 100);
                AssertEx.Silent("负比例");
                mgr.CurrentRatio = 1.0001f;
                Tick(page, 200);
                AssertEx.Silent("大于 1");
                mgr.CurrentRatio = float.PositiveInfinity;
                Tick(page, 300);
                AssertEx.Silent("正无穷");
                mgr.CurrentRatio = float.NegativeInfinity;
                Tick(page, 400);
                AssertEx.Silent("负无穷");
                AssertEx.Equal(5, mgr.PercentReads, "五次无效读数均被防御性核对");
                mgr.CurrentRatio = 0.5f;
                Tick(page, 50_000);
                AssertEx.Texts("正在进行着色器编译，50.00%。");
                AssertEx.Equal(50_000L, Recorder.Speeches()[0].Time, "无效值未启动 10 秒计时，首个有效立即");
                AssertEx.Equal(6, mgr.PercentReads, "第六次读到有效比例");
            });

            Add("S35-05", "间隔边界 9999/10000/10001ms：只到期后读，节流中不碰 getter", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(0.25f);
                Tick(page, 1000);
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                mgr.CurrentRatio = 0.5f;
                Tick(page, 10_999); // 距首报 9999ms，不得读。
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                AssertEx.Equal(1, mgr.PercentReads, "9999ms 时不应调用 getter");
                mgr.CurrentRatio = 0.375f;
                Tick(page, 11_000); // 恰好 10000ms，读取并报当前值。
                AssertEx.Texts("正在进行着色器编译，25.00%。", "正在进行着色器编译，37.50%。");
                AssertEx.Equal(2, mgr.PercentReads, "10000ms 恰好读取");
                mgr.CurrentRatio = 0.5f;
                Tick(page, 11_001); // 距上次仅 1ms，不读。
                AssertEx.Texts("正在进行着色器编译，25.00%。", "正在进行着色器编译，37.50%。");
                AssertEx.Equal(2, mgr.PercentReads, "10001ms 未到下轮，不应读取");
                AssertEx.Equal(11_000L, Recorder.Speeches()[1].Time, "第二次播报时刻");
            });

            Add("S35-06", "同值连续不去重：相隔 10 秒的相同百分比照读三次", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(0.5f);
                Tick(page, 0);
                AssertEx.Texts("正在进行着色器编译，50.00%。");
                Tick(page, 9_999);
                AssertEx.Equal(1, mgr.PercentReads, "未到期不读");
                Tick(page, 10_000);
                AssertEx.Texts("正在进行着色器编译，50.00%。", "正在进行着色器编译，50.00%。");
                Tick(page, 20_000);
                AssertEx.Texts(
                    "正在进行着色器编译，50.00%。",
                    "正在进行着色器编译，50.00%。",
                    "正在进行着色器编译，50.00%。");
                AssertEx.Equal(3, mgr.PercentReads, "三次到期均实际读同一比例");
                AssertEx.True(Recorder.Speeches().Select(x => x.Time).SequenceEqual(new long[] { 0, 10_000, 20_000 }),
                    "三次整秒计划时刻");
            });

            Add("S35-07", "长时间停顿/跨多个间隔：恢复只报当下一条，下一约 10 秒重新计", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(0.125f);
                Tick(page, 0);
                AssertEx.Texts("正在进行着色器编译，12.50%。");
                mgr.CurrentRatio = 0.25f;
                Tick(page, 35_000);
                AssertEx.Texts("正在进行着色器编译，12.50%。", "正在进行着色器编译，25.00%。");
                AssertEx.Equal(35_000L, Recorder.Speeches()[1].Time, "停顿后只补当下这一条");
                AssertEx.Equal(2, mgr.PercentReads, "跨越三个间隔只读/报一次");
                mgr.CurrentRatio = 0.375f;
                Tick(page, 44_999);
                AssertEx.Equal(2, mgr.PercentReads, "恢复后的下一周期未到不读");
                Tick(page, 45_000);
                AssertEx.Texts("正在进行着色器编译，12.50%。", "正在进行着色器编译，25.00%。", "正在进行着色器编译，37.50%。");
                AssertEx.Equal(3, mgr.PercentReads, "新的 10 秒周期到期读取");
            });

            Add("S35-08", "页面隐藏：不可见时不读 getter 不启动计时；变可见后首个有效立即", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(0.25f, showing: false);
                Tick(page, 0);
                Tick(page, 4000);
                AssertEx.Silent("IsShowing=false 的 Tick 与状态事件");
                AssertEx.Equal(0, mgr.PercentReads, "隐藏时连进度 getter 都不调用");
                page.SetShowingNative(true);
                Tick(page, 5000);
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                AssertEx.Equal(5000L, Recorder.Speeches()[0].Time, "首次可见有效进度立即");
                AssertEx.Equal(1, mgr.PercentReads, "可见后只读一次");
            });

            Add("S35-09", "管理器状态过滤：非 Compiling 的 Tick 不读进度，进入 Compiling 才读", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(0.25f, EFullCompilationState.NotBegin);
                Tick(page, 0);
                Go(page, 100, EFullCompilationState.WaitingAnimationStop);
                AssertEx.Silent("NotBegin / WaitingAnimationStop 不读");
                AssertEx.Equal(0, mgr.PercentReads, "非 Compiling 时零进度 getter");
                mgr.SetStateNative(EFullCompilationState.Compiling);
                Tick(page, 200);
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                AssertEx.Equal(200L, Recorder.Speeches()[0].Time, "Compiling 后首次进度立即");
                AssertEx.Equal(1, mgr.PercentReads, "状态正确时才读一次");
            });

            Add("S35-10", "确认框遮挡与隐藏后返回：遮挡期间不读，返回后到期只报当下值", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(0.25f);
                Tick(page, 0);
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                FakeWorld.ConfirmHandling = true;
                mgr.CurrentRatio = 0.5f;
                Tick(page, 11_000);
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                AssertEx.Equal(1, mgr.PercentReads, "ConfirmSpeaker 遮挡期间不读 getter");
                FakeWorld.ConfirmHandling = false;
                int confirmId = (int)EnPageID.ShaderCompilingConfirm;
                FakeWorld.OpenPages.Add(confirmId);
                Tick(page, 12_000);
                AssertEx.Equal(1, mgr.PercentReads, "GameState 记到确认页时也不读");
                FakeWorld.OpenPages.Clear();
                mgr.CurrentRatio = 0.375f;
                Tick(page, 13_000);
                AssertEx.Texts("正在进行着色器编译，25.00%。", "正在进行着色器编译，37.50%。");
                AssertEx.Equal(2, mgr.PercentReads, "解除两层遮挡后读当前比例");
                AssertEx.Equal(13_000L, Recorder.Speeches()[1].Time, "返回后的报时");

                page.SetShowingNative(false);
                mgr.CurrentRatio = 0.5f;
                Tick(page, 23_000);
                AssertEx.Equal(2, mgr.PercentReads, "页面再次隐藏时不读");
                page.SetShowingNative(true);
                mgr.CurrentRatio = 0.625f;
                Tick(page, 24_000);
                AssertEx.Texts(
                    "正在进行着色器编译，25.00%。",
                    "正在进行着色器编译，37.50%。",
                    "正在进行着色器编译，62.50%。");
                AssertEx.Equal(3, mgr.PercentReads, "显示返回后的到期读数");
                AssertEx.Equal(24_000L, Recorder.Speeches()[2].Time, "显示返回后当下值时刻");
            });

            Add("S35-11", "首次有效值被遮挡：遮挡期间不读不计时，返回时首个有效立即报", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(0.5f);
                FakeWorld.ConfirmHandling = true;
                Tick(page, 0);
                Tick(page, 9_999);
                Tick(page, 10_000);
                Tick(page, 25_000);
                AssertEx.Silent("首次有效前被确认框遮挡");
                AssertEx.Equal(0, mgr.PercentReads, "从未可见读取过进度");
                FakeWorld.ConfirmHandling = false;
                mgr.CurrentRatio = 0.75f;
                Tick(page, 60_000);
                AssertEx.Texts("正在进行着色器编译，75.00%。");
                AssertEx.Equal(60_000L, Recorder.Speeches()[0].Time, "遮挡解除后的首个有效立即");
                AssertEx.Equal(1, mgr.PercentReads, "只读当下一个值，不补遮挡期间的旧值");
            });

            Add("S35-12", "正常完成：走清缓存/清内存与 WaitClearMemoryFinish→Finish 才报成功一次", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(0.25f);
                Tick(page, 0);
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                Go(page, 5000, EFullCompilationState.WaitingAnimationStop);
                Go(page, 8000, EFullCompilationState.SaveCacheFile);
                Go(page, 9000, EFullCompilationState.ClearMemory);
                Go(page, 9500, EFullCompilationState.WaitClearMemoryFinish);
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                Tick(page, 15_000);
                AssertEx.Equal(1, mgr.PercentReads, "进入收尾状态后不再读取进度");
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                Go(page, 16_000, EFullCompilationState.Finish);
                AssertEx.Texts("正在进行着色器编译，25.00%。", Done);
                AssertEx.Equal(16_000L, Recorder.Speeches()[1].Time, "正常完成时刻");
                AssertEx.True(!Recorder.Speeches()[1].Interrupt, "完成句不打断前句");
                Tick(page, 30_000);
                AssertEx.Texts("正在进行着色器编译，25.00%。", Done);
                AssertEx.Equal(1, mgr.PercentReads, "Finish 清理旧身份后不再读");
            });

            Add("S35-13", "正常完成不依赖是否已报过进度：极快编译只在正常 Finish 报完成", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(0.75f, EFullCompilationState.Compiling);
                Harness.SetTime(100);
                page.NativeTransition(EFullCompilationState.WaitingAnimationStop);
                Harness.SetTime(200);
                page.NativeTransition(EFullCompilationState.SaveCacheFile);
                Harness.SetTime(300);
                page.NativeTransition(EFullCompilationState.ClearMemory);
                Harness.SetTime(400);
                page.NativeTransition(EFullCompilationState.WaitClearMemoryFinish);
                AssertEx.Silent("正常 Finish 前不说完成，也未读过进度");
                Harness.SetTime(500);
                page.NativeTransition(EFullCompilationState.Finish);
                AssertEx.Texts(Done);
                AssertEx.Equal(0, mgr.PercentReads, "从未有 Tick 就不读进度值");
                AssertEx.Equal(500L, Recorder.Speeches()[0].Time, "正常完成事件时刻");
            });

            Add("S35-14", "取消当失败：WaitUserConfirm→Finish 不报成功，之后 Tick 不再读", () =>
            {
                Harness.Start();
                Harness.SetTime(100);
                var (page, mgr) = Make(0.5f, EFullCompilationState.WaitUserConfirm);
                AssertEx.Silent("等待用户确认阶段不读进度");
                Go(page, 500, EFullCompilationState.Finish);
                AssertEx.Silent("正常取消路径 WaitUserConfirm→Finish");
                Tick(page, 20_000);
                AssertEx.Silent("取消清理身份后迟到 Tick 仍静默");
                AssertEx.Equal(0, mgr.PercentReads, "取消全程未读进度 getter");
                AssertEx.Equal(0, Recorder.Speeches().Count(x => x.Text == Done), "取消不报完成");
            });

            Add("S35-15", "出错后继续：WaitClearMemoryFinish→WaitUserCheckDiskSize→Finish 不报成功", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(0.25f);
                Tick(page, 0);
                Go(page, 10, EFullCompilationState.WaitingAnimationStop);
                Go(page, 20, EFullCompilationState.SaveCacheFile);
                Go(page, 30, EFullCompilationState.ClearMemory);
                Go(page, 40, EFullCompilationState.WaitClearMemoryFinish);
                Go(page, 50, EFullCompilationState.WaitUserCheckDiskSize);
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                Go(page, 100, EFullCompilationState.Finish); // 玩家 ContinueToPlay：旧态不是 WaitClearMemoryFinish。
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                AssertEx.True(Recorder.Speeches().All(x => x.Text != Done), "错误后继续不得混同正常完成");
                Tick(page, 20_000);
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                AssertEx.Equal(1, mgr.PercentReads, "错误/继续全过程只读过首值");
            });

            Add("S35-16", "单凭 100% 不足：满比例只报进度，收尾未到正常 Finish 前不报成功", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(1f);
                Tick(page, 0);
                AssertEx.Texts("正在进行着色器编译，100.00%。");
                Go(page, 100, EFullCompilationState.WaitingAnimationStop);
                Tick(page, 20_000);
                AssertEx.Texts("正在进行着色器编译，100.00%。");
                AssertEx.Equal(1, mgr.PercentReads, "收尾状态即使过了 10 秒也不读 100%");
                AssertEx.True(Recorder.Speeches().All(x => x.Text != Done), "100% 未产生成功句；裸 Finish 的取消/错误前态另测");
            });

            Add("S35-17", "页面销毁清理：旧 Tick/成功事件均失效，新页首值不继承旧 10 秒", () =>
            {
                Harness.Start();
                var (oldPage, oldMgr) = Make(0.25f);
                Tick(oldPage, 0);
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                Harness.SetTime(2000);
                oldPage.NativeDestruct();
                oldMgr.CurrentRatio = 0.5f;
                Tick(oldPage, 10_000);
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                AssertEx.Equal(1, oldMgr.PercentReads, "销毁后旧 Tick 不得读 getter");
                Harness.SetTime(10_050);
                oldPage.NativeRaiseStateChanged(EFullCompilationState.WaitClearMemoryFinish, EFullCompilationState.Finish);
                AssertEx.Texts("正在进行着色器编译，25.00%。");

                Harness.SetTime(10_100);
                var (newPage, newMgr) = Make(0.75f);
                Tick(newPage, 10_100);
                AssertEx.Texts("正在进行着色器编译，25.00%。", "正在进行着色器编译，75.00%。");
                AssertEx.Equal(1, newMgr.PercentReads, "新页首个有效值立即读取，不继承旧页计划");
                AssertEx.True(Recorder.Speeches().All(x => x.Text != Done), "旧页销毁后正常完成对也不报成功");
            });

            Add("S35-18", "实例替换隔离：旧页 Tick/Finish/销毁迟到都不影响新页进度、节拍和成功", () =>
            {
                Harness.Start();
                var (oldPage, oldMgr) = Make(0.25f);
                Tick(oldPage, 0);
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                Harness.SetTime(2000);
                var (newPage, newMgr) = Make(0.5f);
                oldMgr.CurrentRatio = 0.75f;
                Tick(oldPage, 10_001);
                Harness.SetTime(10_001);
                oldPage.NativeRaiseStateChanged(EFullCompilationState.WaitClearMemoryFinish, EFullCompilationState.Finish);
                oldPage.NativeDestruct();
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                AssertEx.Equal(1, oldMgr.PercentReads, "旧页迟到 Tick 不读进度");
                AssertEx.Equal(0, newMgr.PercentReads, "旧页回调不得代读新页进度");

                Tick(newPage, 10_001);
                AssertEx.Texts("正在进行着色器编译，25.00%。", "正在进行着色器编译，50.00%。");
                AssertEx.Equal(1, newMgr.PercentReads, "新页首值立即读，未被旧页 10 秒节拍压住");
                Harness.SetTime(10_002);
                newPage.NativeRaiseStateChanged(EFullCompilationState.WaitClearMemoryFinish, EFullCompilationState.Finish);
                AssertEx.Texts("正在进行着色器编译，25.00%。", "正在进行着色器编译，50.00%。", Done);
                Tick(newPage, 40_000);
                AssertEx.Texts("正在进行着色器编译，25.00%。", "正在进行着色器编译，50.00%。", Done);
                AssertEx.Equal(1, newMgr.PercentReads, "Finish 之后已清理新页进度身份");
            });

            Add("S35-19", "Stop 后及同程序集重启后旧页回调失效；新构造页重新首读", () =>
            {
                Harness.Start();
                var (oldPage, oldMgr) = Make(0.25f);
                Tick(oldPage, 0);
                AssertEx.Texts("正在进行着色器编译，25.00%。");
                StartupAccessAnnouncer.Stop();
                Recorder.Clear();
                oldMgr.CurrentRatio = 0.5f;
                Tick(oldPage, 10_000);
                Harness.SetTime(10_050);
                oldPage.NativeRaiseStateChanged(EFullCompilationState.WaitClearMemoryFinish, EFullCompilationState.Finish);
                AssertEx.Silent("Stop 后旧着色器 Tick / Finish");
                AssertEx.Equal(1, oldMgr.PercentReads, "Stop 后旧页不再读 getter");

                Harness.Start();
                Harness.SetTime(20_000);
                Recorder.Clear();
                oldMgr.SetStateNative(EFullCompilationState.Compiling);
                oldMgr.CurrentRatio = 0.75f;
                Tick(oldPage, 20_000);
                Harness.SetTime(20_001);
                oldPage.NativeRaiseStateChanged(EFullCompilationState.WaitClearMemoryFinish, EFullCompilationState.Finish);
                oldPage.NativeDestruct();
                AssertEx.Silent("重启后上一轮旧页所有迟到回调");
                AssertEx.Equal(1, oldMgr.PercentReads, "重启后旧页不再被认领");

                var (newPage, newMgr) = Make(0.5f);
                Tick(newPage, 20_002);
                AssertEx.Texts("正在进行着色器编译，50.00%。");
                AssertEx.Equal(1, newMgr.PercentReads, "新构造页首个有效值立即读取");
                oldMgr.SetStateNative(EFullCompilationState.Compiling);
                Tick(oldPage, 20_003);
                AssertEx.Texts("正在进行着色器编译，50.00%。");
                AssertEx.Equal(1, oldMgr.PercentReads, "新页在用时旧页仍无资格");
            });

            Add("S35-20", "重复 Start 策略不叠加：同一 Tick 只读一次、只出一句", () =>
            {
                Harness.Start();
                StartupAccessAnnouncer.Start();
                StartupAccessAnnouncer.Start();
                var (page, mgr) = Make(0.5f);
                Tick(page, 0);
                AssertEx.Texts("正在进行着色器编译，50.00%。");
                AssertEx.Equal(1, mgr.PercentReads, "重复 Start 后一次原生 Tick 只读一次");
            });

            Add("S35-22", "原生确认页 86 遮挡时正常结束也保持静默，关闭后不补成功", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(0.4f);
                FakeWorld.OpenPages.Add(86);
                Tick(page, 0);
                AssertEx.Equal(0, mgr.PercentReads, "原生确认框遮挡");
                Go(page, 10, EFullCompilationState.WaitClearMemoryFinish);
                Go(page, 20, EFullCompilationState.Finish);
                FakeWorld.OpenPages.Clear();
                page.NativeRaiseStateChanged(EFullCompilationState.WaitClearMemoryFinish, EFullCompilationState.Finish);
                AssertEx.Silent("遮挡后迟到的成功事件");
            });

            Add("S35-21", "OnStateChanged 进入 Compiling 立即首读：无需下一帧 Tick，且不回写轮询", () =>
            {
                Harness.Start();
                var (page, mgr) = Make(0.375f, EFullCompilationState.NotBegin);
                AssertEx.Silent("构造时为 NotBegin");
                AssertEx.Equal(0, mgr.PercentReads, "NotBegin 不读");
                Harness.SetTime(777);
                page.NativeTransition(EFullCompilationState.Compiling);
                AssertEx.Texts("正在进行着色器编译，37.50%。");
                AssertEx.Equal(777L, Recorder.Speeches()[0].Time, "状态事件当场首报");
                AssertEx.Equal(1, mgr.PercentReads, "状态进入 Compiling 当次只读一次");
                AssertEx.Equal(0, page.NativeTickOriginalCalls, "未调用任何标题/全局 Tick 或额外检查");
            });
        }
    }
}
