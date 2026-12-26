using ArchiveB1;
using WkAccess.A11yMod.Features.Control;
using WkAccess.A11yMod.Patches;
using WkAccess.BM;
using WkAccess.BM.Battle;
using WkAccess.BM.Features.Control;
using WkAccess.BM.Navigation;

namespace WkAccess.A11y;

public static partial class Program
{
    static List<CaseDef> AllCases()
    {
        var list = new List<CaseDef>
        {
            Core("K01", "成功事件：初始只建基线、真变化才读、重复/未知不读", K01),
            Core("K02", "初始值不可读：首次成功只补基线不朗读，下一次真变化才读", K02),
            Core("K03", "不同方向/换方向清零，不跨方向凑三连", K03),
            Core("K04", "长按不计数并清账；之后重新从第一下算", K04),
            Core("K05", "四、五、六连按：每满三次仅一次原生请求，六连两次", K05),
            Core("K06", "组合/其他键/取消/上下文失效清半截账；无效按不偷跑", K06),
            Core("K07", "左右锁定双击 399/400/401ms：传送优先清账，401 不双也不三", K07),
            Core("K08", "原生同一下重复回调只捕获一次；三下满才重放一次 Triggered", K08),
            Core("K09", "请求被游戏拒绝/未成功不朗读；后续三下可重新请求并成功", K09),
            Core("K10", "请求不等于成功：延迟成功才读、重复/未知不读、其他来源成功也读", K10),
            Core("K11", "非游戏内/非当前 pawn/已销毁对象 Success 一律不读", K11),
            Core("K12", "成功事件生命周期：重复初始化不叠加、换 pawn 重订、旧回调迟到无效", K12),
            Core("K13", "成功事件订阅前后失败均回滚；场景就绪重试后恢复一次", K13),
            Core("K14", "Reset 作废旧闭包并重建基线，不拿旧成功补念", K14),
            Core("K15", "停播报只退自己的订阅；事实停止后旧回调不发，重启正常", K15),
            Core("K16", "左/上/右 × 199/200/201ms 三次松开边界（直接驱动正式闸门）", K16),
        };
        list.AddRange(WiredCases());
        return list;
    }

    static CaseDef Core(string id, string title, Action run) => new() { Id = id, Title = title, Run = run };
    static CaseDef Wired(string id, string title, Action run) => new() { Id = id, Title = title, Run = run, WiredOnly = true };

    static void K01()
    {
        PrepareCore(Stance.Heavy);
        var ev = Sim.UnitEvents!;
        Eq(ev.StanceHandlerCount, 1, "K01.01", "启动后只订一份玩家成功事件");
        Eq(StanceSpeech().Count, 0, "K01.02", "初始 Heavy 只建基线，不朗读");
        ev.RaiseStanceSuccess();
        Eq(StanceSpeech().Count, 0, "K01.03", "Success 但棍式未变不读");
        SetStance(Stance.Prop);
        StanceReplay.At(100); ev.RaiseStanceSuccess();
        Eq(string.Join(",", StanceSpeech()), "立棍", "K01.04", "真正变到 Prop 只读原文立棍");
        ev.RaiseStanceSuccess(); ev.RaiseStanceSuccess();
        Eq(StanceSpeech().Count, 1, "K01.05", "重复成功事件不重复朗读");
        SetStance(Stance.Heavy);
        StanceReplay.At(120); ev.RaiseStanceSuccess();
        SetStance((Stance)99);
        StanceReplay.At(130); ev.RaiseStanceSuccess();
        Eq(string.Join(",", StanceSpeech()), "立棍,劈棍", "K01.06", "未知值静默且不冒充新棍式；之前真变化只读一次");
        SetStance(Stance.Prop);
        StanceReplay.At(140); ev.RaiseStanceSuccess();
        Eq(string.Join(",", StanceSpeech()), "立棍,劈棍,立棍", "K01.07", "未知后回到已知真变化才读");
    }

    static void K02()
    {
        PrepareCore(Stance.Heavy, startFacts: false);
        GSG.GamePlayer = null!;
        StanceSwitchSpeech.Start();
        PlayerStanceFacts.Start();
        var ev = Sim.UnitEvents!;
        Eq(ev.StanceHandlerCount, 1, "K02.01", "初始棍式暂不可读也先订阅");
        GSG.GamePlayer = new GSGPlayerStub { Stance = Stance.Poke };
        StanceReplay.At(100); ev.RaiseStanceSuccess();
        Eq(StanceSpeech().Count, 0, "K02.02", "无初始值的首次成功只补基线，不能把它当变化朗读");
        SetStance(Stance.Heavy);
        StanceReplay.At(120); ev.RaiseStanceSuccess();
        Eq(string.Join(",", StanceSpeech()), "劈棍", "K02.03", "基线补好后下一次真变化才读");
    }

    static void K03()
    {
        PrepareCore(OtherStance[0]);
        DirectTap(0, 0, 10);
        Eq(StanceGestureGate.Ledger.Count, 1, "K03.01", "左第一下有效松开计1");
        DirectDown(1, 20);
        Eq(StanceGestureGate.Ledger.Count, 0, "K03.02", "换到上方向立即清左方向旧账");
        DirectUp(1, 30);
        Eq(StanceGestureGate.Ledger.Count, 1, "K03.03", "上从自己第一下起算");
        DirectTap(2, 40, 50);
        Eq(StanceGestureGate.Ledger.Count, 1, "K03.04", "再换右方向也只计1");
        DirectTap(0, 60, 70);
        Eq(StanceGestureGate.Ledger.StreakDirection, StanceDirection.Left, "K03.05", "换回左是全新一组");
        Eq(StanceGestureGate.Ledger.Count, 1, "K03.06", "不能接换方向前的左一下凑三连");
        Eq(NativeGame.Requests.Count, 0, "K03.07", "不同方向混按零原生请求");
        Eq(StanceSpeech().Count, 0, "K03.08", "不同方向混按零播报");
    }

    static void K04()
    {
        PrepareCore(OtherStance[0]);
        DirectTap(0, 0, 10);
        Eq(StanceGestureGate.Ledger.Count, 1, "K04.01", "长按前先有一笔短按计数");
        DirectDown(0, 20);
        DirectUp(0, 100, shortPress: false);
        Eq(StanceGestureGate.Ledger.Count, 0, "K04.02", "长按松开不算短按，且清掉之前计数");
        Eq(NativeGame.Requests.Count, 0, "K04.03", "长按不请求切换");
        Eq(StanceSpeech().Count, 0, "K04.04", "未成功切换不朗读");
        // 用新场景验证“长按后重新从第一下算”。
        PrepareCore(OtherStance[0]);
        DirectTap(0, 0, 10);
        DirectDown(0, 20);
        DirectUp(0, 120, shortPress: false);
        DirectTap(0, 140, 150);
        Eq(StanceGestureGate.Ledger.Count, 1, "K04.05", "长按清账后下一次短按从1开始");
        DirectTap(0, 170, 180);
        Eq(StanceGestureGate.Ledger.Count, 2, "K04.06", "长按后的第二下才是2，不能凑成第三次");
        Eq(NativeGame.Requests.Count, 0, "K04.07", "长按及随后两短按仍零原生请求");
        Eq(StanceSpeech().Count, 0, "K04.08", "无成功切换，不朗读");
    }

    static void K05()
    {
        foreach (int dir in new[] { 0, 1, 2 })
        foreach (int n in new[] { 4, 5, 6 })
        {
            PrepareCore(OtherStance[dir]);
            for (int i = 0; i < n; i++)
            {
                DirectTap(dir, i * 30, i * 30 + 10);
                int expected = (i + 1) / 3;
                Eq(NativeGame.Requests.Count, expected, $"K05.{dir}.{n}.{i}.req", $"{DirWords[dir]}连按第{i + 1}下只应有{expected}次原生请求");
                Eq(StanceGestureGate.Ledger.Count, (i + 1) % 3, $"K05.{dir}.{n}.{i}.cnt", "满三立即重新起算");
            }
            Eq(NativeGame.Requests.Count, n / 3, $"K05.{dir}.{n}.total", $"{n}连按请求总数应为{n / 3}");
            Eq(string.Join(",", StanceSpeech()), StanceWords[dir], $"K05.{dir}.{n}.speech", "同一棍式第二次请求未实际改变不重复朗读");
            Eq(Current, DirStances[dir], $"K05.{dir}.{n}.state", "最终状态是目标棍式");
        }
    }

    static void K06()
    {
        PrepareCore(OtherStance[0]);
        DirectTap(0, 0, 10);
        StanceGestureGate.NoteOtherGamepadKey();
        Eq(StanceGestureGate.Ledger.Count, 0, "K06.01", "其他手柄键打断后清账");
        DirectTap(0, 20, 30);
        StanceGestureGate.NoteChordBlocked();
        Eq(StanceGestureGate.Ledger.Count, 0, "K06.02", "组合闸门清账");
        DirectTap(0, 40, 50);
        StanceGestureGate.NoteNonGamepadKey();
        Eq(StanceGestureGate.Ledger.Count, 0, "K06.03", "非手柄键切换设备清账");
        DirectTap(0, 60, 70);
        Eq(StanceGestureGate.Ledger.Count, 1, "K06.04", "清账后新一下为1");
        DirectTap(0, 80, 90);
        Eq(StanceGestureGate.Ledger.Count, 2, "K06.05", "再一下为2");
        StanceGestureGate.Cancel("device-or-focus");
        Eq(StanceGestureGate.Ledger.Count, 0, "K06.06", "失焦/设备统一取消清所有半截");
        DirectTap(0, 100, 110);
        DirectTap(0, 120, 130);
        Eq(StanceGestureGate.Ledger.Count, 2, "K06.07", "取消后两短按也只到2");
        DirectDown(0, 140, eligible: false);
        DirectUp(0, 150, shortPress: true, eligible: true);
        Eq(StanceGestureGate.Ledger.Count, 0, "K06.08", "按下时上下文无效，即使松开时看似可计也不成组");
        Eq(NativeGame.Requests.Count, 0, "K06.09", "所有打断/取消/无效上下文都没有原生请求");
        Eq(StanceSpeech().Count, 0, "K06.10", "所有打断/取消/无效上下文都没有播报");
    }

    static void K07()
    {
        foreach (int dir in new[] { 0, 2 })
        foreach (long gap in new[] { 399L, 400L, 401L })
        {
            PrepareCore(OtherStance[dir]);
            DirectTap(dir, 0, 10);
            DirectDown(dir, 20);
            long release2 = 10 + gap;
            bool dbl = ControlGestureRules.IsDoublePress(release2, 10, 400);
            Eq(dbl, gap <= 400, $"K07.{dir}.{gap}.rule", "既有400ms双击规则自身边界");
            DirectUp(dir, release2, shortPress: true, eligible: true, teleport: dbl);
            Eq(StanceGestureGate.Ledger.Count, gap == 401 ? 1 : 0, $"K07.{dir}.{gap}.count", "传送优先清账；401不双也不凑三");
            Eq(NativeGame.Requests.Count, 0, $"K07.{dir}.{gap}.req", "第二下只询问/不切，第三下尚未按，不请求原生");
            Eq(StanceSpeech().Count, 0, $"K07.{dir}.{gap}.tts", "没有成功请求和切换，不朗读");
            if (gap == 401)
            {
                DirectTap(dir, release2 + 10, release2 + 200);
                Eq(StanceGestureGate.Ledger.Count, 2, $"K07.{dir}.{gap}.next", "401后下一有效松开才到2，仍不请求");
                Eq(NativeGame.Requests.Count, 0, $"K07.{dir}.{gap}.req2", "401并未被当成三连");
            }
        }
    }

    static void K08()
    {
        PrepareCore(OtherStance[0]);
        long t = 100;
        for (int i = 0; i < 3; i++)
        {
            StanceReplay.At(t);
            StanceGestureGate.NoteDirectionDown(StanceDirection.Left, true);
            // 同一次按下的两路原生调用（旧实机注记过同族 15~47ms 重复）；二者都必须被挡且只留一份候选。
            Eq(NativeGame.Hit(0, UnrealEngine.Plugins.EnhancedInput.ETriggerEvent.Triggered), false, $"K08.{i}.hit1", "原生第一次回调被闸门挡下");
            Eq(NativeGame.Hit(0, UnrealEngine.Plugins.EnhancedInput.ETriggerEvent.Started), false, $"K08.{i}.hit2", "同一次按下重复回调也被挡下");
            Eq(NativeGame.Requests.Count, 0, $"K08.{i}.during", "按住阶段执行原逻辑次数必须为0");
            StanceReplay.At(t + 10);
            StanceGestureGate.NoteDirectionUp(StanceDirection.Left, true, true, false);
            Eq(NativeGame.Requests.Count, i == 2 ? 1 : 0, $"K08.{i}.after", "只有第三次短按松开重放原生请求一次");
            t += 40;
        }
        Eq(NativeGame.Requests.Count, 1, "K08.total", "三次物理短按 x 每次两路原生回调 => 恰好一次请求");
        Eq(NativeGame.RawOriginalEntries.Count, 1, "K08.body", "游戏原逻辑体恰好进一次");
        Eq(NativeGame.RawOriginalEntries[0], "left→劈棍@id1001/Triggered", "K08.captured", "重放的是本次第三下按下沿捕获的第一份原参数");
        Eq(NativeGame.StartedCalls, 0, "K08.no-started", "重复的 Started 没被当成第二下或重放");
        Eq(NativeGame.TriggeredCalls, 1, "K08.one-triggered", "Triggered原逻辑仅一次");
        Eq(string.Join(",", StanceSpeech()), "劈棍", "K08.tts", "成功事件后只读原文一次");
        Eq(Current, Stance.Heavy, "K08.state", "成功结果来自游戏动作体写入，闸门未直接写状态");
    }

    static void K09()
    {
        PrepareCore(OtherStance[0]);
        NativeGame.GameAllows = false;
        DirectTap(0, 0, 10); DirectTap(0, 20, 30); DirectTap(0, 40, 50);
        Eq(NativeGame.Requests.Count, 0, "K09.01", "原逻辑拒绝时 Requests=0");
        Eq(NativeGame.RawOriginalEntries.Count, 1, "K09.02", "第三下确实尝试执行一次原逻辑（被它自己拒绝）");
        Eq(StanceSpeech().Count, 0, "K09.03", "失败不朗读");
        Eq(Current, Stance.Prop, "K09.04", "失败不改棍式");
        Eq(StanceGestureGate.Ledger.Count, 0, "K09.05", "失败后本组已清零，不拿同笔重发");
        NativeGame.GameAllows = true;
        DirectTap(0, 100, 110); DirectTap(0, 120, 130); DirectTap(0, 140, 150);
        Eq(NativeGame.Requests.Count, 1, "K09.06", "重新三下成功才请求一次");
        Eq(string.Join(",", StanceSpeech()), "劈棍", "K09.07", "失败静默后真成功才读");
        Eq(Current, Stance.Heavy, "K09.08", "成功后棍式改变");
    }

    static void K10()
    {
        PrepareCore(OtherStance[0]);
        NativeGame.CommitOnRequest = true;
        NativeGame.SuccessEventOnRequest = false;
        DirectTap(0, 0, 10); DirectTap(0, 20, 30); DirectTap(0, 40, 50);
        Eq(NativeGame.Requests.Count, 1, "K10.01", "原生请求已进入并提交一次");
        Eq(Current, Stance.Heavy, "K10.02", "真实状态已变但游戏尚未发 Success");
        Eq(StanceSpeech().Count, 0, "K10.03", "只有请求/状态先变，没 Success 不朗读");
        var ev = Sim.UnitEvents!;
        StanceReplay.At(80); NativeGame.RaiseSuccess(Stance.Heavy);
        Eq(string.Join(",", StanceSpeech()), "劈棍", "K10.04", "迟到 Success 到达才朗读");
        NativeGame.RaiseSuccess(Stance.Heavy); NativeGame.RaiseSuccess(Stance.Heavy);
        Eq(StanceSpeech().Count, 1, "K10.05", "重复/迟到重复 Success 仍只一次");
        StanceReplay.At(100); NativeGame.RaiseSuccess((Stance)99);
        Eq(StanceSpeech().Count, 1, "K10.06", "未知枚举成功事件静默");
        StanceReplay.At(110); NativeGame.RaiseSuccess(Stance.Prop);
        StanceReplay.At(120); NativeGame.RaiseSuccess(Stance.Poke);
        StanceReplay.At(130); NativeGame.RaiseSuccess(Stance.Heavy);
        Eq(string.Join(",", StanceSpeech()), "劈棍,立棍,戳棍,劈棍", "K10.07", "成功事件可来自其他原生来源，只按当前真实新值读");
        Eq(NativeGame.Requests.Count, 1, "K10.08", "直接 Success 不被算作新原生请求");
    }

    static void K11()
    {
        PrepareCore(Stance.Heavy);
        var ev = Sim.UnitEvents!;
        var oldPawn = WkUtils.ControlledPawn!;
        SetStance(Stance.Prop);
        GameState.IsInGame = false;
        StanceReplay.At(100); ev.RaiseStanceSuccess();
        Eq(StanceSpeech().Count, 0, "K11.01", "非游戏内 Success 不读");
        GameState.IsInGame = true;
        StanceReplay.At(110); ev.RaiseStanceSuccess();
        Eq(string.Join(",", StanceSpeech()), "立棍", "K11.02", "回到游戏内还是同一新值才读，基线没被非游戏内事件改");
        SetStance(Stance.Poke);
        WkUtils.ControlledPawn = new APawn { Name = "another" };
        StanceReplay.At(120); ev.RaiseStanceSuccess();
        Eq(StanceSpeech().Count, 1, "K11.03", "当前操控已非订阅 pawn，旧 Success 沉默");
        WkUtils.ControlledPawn = oldPawn;
        oldPawn.IsDestroyed = true;
        StanceReplay.At(130); ev.RaiseStanceSuccess();
        Eq(StanceSpeech().Count, 1, "K11.04", "已销毁 pawn 的 Success 沉默");
    }

    static void K12()
    {
        PrepareCore(Stance.Heavy);
        var firstPawn = (APawn)WkUtils.ControlledPawn!;
        var firstEv = Sim.UnitEvents!;
        StanceSwitchSpeech.Start(); PlayerStanceFacts.Start(); PlayerStanceFacts.OnSceneReady();
        Eq(firstEv.StanceHandlerCount, 1, "K12.01", "重复 Start/OnSceneReady 不叠订阅");
        SetStance(Stance.Prop);
        StanceReplay.At(100); firstEv.RaiseStanceSuccess();
        Eq(string.Join(",", StanceSpeech()), "立棍", "K12.02", "第一角色正常");
        var stale = firstEv.SnapStanceSuccess!;
        var next = SwapControlledPawn("next-player");
        var nextEv = BUS_EventCollectionCS.Get(next)!;
        SetStance(Stance.Poke);
        stale();
        Eq(StanceSpeech().Count, 1, "K12.03", "换当前 pawn 后旧订阅闭包迟到无效");
        PlayerStanceFacts.OnSceneReady();
        Eq(firstEv.StanceHandlerCount, 0, "K12.04", "旧角色成功事件已退订");
        Eq(nextEv.StanceHandlerCount, 1, "K12.05", "新角色恰好订阅一份");
        Eq(StanceSpeech().Count, 1, "K12.06", "换角色只建新基线，不把新角色当前棍式立即读出");
        nextEv.RaiseStanceSuccess();
        Eq(StanceSpeech().Count, 1, "K12.07", "新角色重复当前值不读");
        SetStance(Stance.Heavy);
        StanceReplay.At(120); nextEv.RaiseStanceSuccess();
        Eq(string.Join(",", StanceSpeech()), "立棍,劈棍", "K12.08", "新角色真实变化正常读");
        stale();
        Eq(StanceSpeech().Count, 2, "K12.09", "再次调用旧闭包仍无效");
    }

    static void K13()
    {
        // 订阅前失败：不留下半截绑定，等着场景就绪重试。
        PrepareCore(Stance.Heavy, startFacts: false);
        var ev = Sim.UnitEvents!;
        ev.FailStanceAddBefore = true;
        StanceSwitchSpeech.Start(); PlayerStanceFacts.Start();
        Eq(ev.StanceHandlerCount, 0, "K13.01", "订阅前失败不挂任何处理器");
        Eq(PlayerStanceFacts.Subscribed, false, "K13.02", "失败后不虚报已订阅");
        Check(A11yLog.Warnings.Count > 0, "K13.03", "失败留证据");
        PlayerStanceFacts.OnSceneReady();
        Eq(ev.StanceHandlerCount, 1, "K13.04", "下一次场景就绪只重试成功一份");
        SetStance(Stance.Prop);
        StanceReplay.At(100); ev.RaiseStanceSuccess();
        Eq(string.Join(",", StanceSpeech()), "立棍", "K13.05", "重试后事件正常读");

        // 订阅已执行 add 后抛：catch 必须回滚刚挂的委托。
        PrepareCore(Stance.Heavy, startFacts: false);
        ev = Sim.UnitEvents!;
        ev.ThrowStanceAddAfter = true;
        StanceSwitchSpeech.Start(); PlayerStanceFacts.Start();
        Eq(ev.StanceAdds, 1, "K13.06", "半挂失败场景确实调用了add一次");
        Eq(ev.StanceRemoves, 1, "K13.07", "半挂失败catch调用了remove回滚");
        Eq(ev.StanceHandlerCount, 0, "K13.08", "半挂失败后处理器数0");
        PlayerStanceFacts.OnSceneReady();
        Eq(ev.StanceHandlerCount, 1, "K13.09", "半挂失败后重试成功一份");
        SetStance(Stance.Poke);
        StanceReplay.At(120); ev.RaiseStanceSuccess();
        Eq(string.Join(",", StanceSpeech()), "戳棍", "K13.10", "半挂回滚后重试有效");
    }

    static void K14()
    {
        PrepareCore(Stance.Heavy);
        var ev = Sim.UnitEvents!;
        SetStance(Stance.Prop);
        StanceReplay.At(100); ev.RaiseStanceSuccess();
        Eq(StanceSpeech().Count, 1, "K14.01", "换图前正常读过一次");
        var stale = ev.SnapStanceSuccess!;
        PlayerStanceFacts.Reset("test-map-change");
        Eq(ev.StanceHandlerCount, 0, "K14.02", "Reset退订成功事件");
        SetStance(Stance.Poke);
        stale();
        Eq(StanceSpeech().Count, 1, "K14.03", "Reset作废旧闭包，迟到Success不读");
        PlayerStanceFacts.OnSceneReady();
        Eq(ev.StanceHandlerCount, 1, "K14.04", "同 pawn 重新就绪只重订一次");
        Eq(StanceSpeech().Count, 1, "K14.05", "重订先读当前Poke当基线不朗读");
        ev.RaiseStanceSuccess();
        Eq(StanceSpeech().Count, 1, "K14.06", "重订后同一Poke重复事件不读");
        SetStance(Stance.Heavy);
        StanceReplay.At(120); ev.RaiseStanceSuccess();
        Eq(string.Join(",", StanceSpeech()), "立棍,劈棍", "K14.07", "重订后真变化正常");
    }

    static void K15()
    {
        PrepareCore(Stance.Heavy);
        var ev = Sim.UnitEvents!;
        int bystander = 0;
        Action<Stance> watch = _ => bystander++;
        PlayerStanceFacts.Changed += watch;
        SetStance(Stance.Prop);
        ev.RaiseStanceSuccess();
        Eq((StanceSpeech().Count, bystander), (1, 1), "K15.01", "正常时播报和旁听各一次");
        var old = ev.SnapStanceSuccess!;
        StanceSwitchSpeech.Stop();
        SetStance(Stance.Heavy);
        ev.RaiseStanceSuccess();
        Eq((StanceSpeech().Count, bystander), (1, 2), "K15.02", "只停播报保留发布者旁听者，不再出声");
        StanceSwitchSpeech.Start();
        SetStance(Stance.Prop);
        ev.RaiseStanceSuccess();
        Eq((StanceSpeech().Count, bystander), (2, 3), "K15.03", "播报重启重新接上且不重复");
        PlayerStanceFacts.Stop();
        Eq(PlayerStanceFacts.Started, false, "K15.04", "事实观察已停");
        SetStance(Stance.Heavy);
        old();
        Eq((StanceSpeech().Count, bystander), (2, 3), "K15.05", "事实停止后旧闭包不发布");
        PlayerStanceFacts.Start();
        Eq(ev.StanceHandlerCount, 1, "K15.06", "事实重启只订一份");
        Eq(StanceSpeech().Count, 2, "K15.07", "重启只建当前Heavy基线不补念旧变化");
        ev.RaiseStanceSuccess();
        Eq(StanceSpeech().Count, 2, "K15.08", "重启后同值不读");
        SetStance(Stance.Prop);
        StanceReplay.At(100); ev.RaiseStanceSuccess();
        Eq((StanceSpeech().Count, bystander), (3, 4), "K15.09", "重启后新成功正常传播");
        PlayerStanceFacts.Changed -= watch;
    }

    static void K16()
    {
        foreach (int dir in new[] { 0, 1, 2 })
        foreach (long gap in new[] { 199L, 200L, 201L })
        {
            PrepareCore(OtherStance[dir]);
            long r1 = 10, r2 = r1 + gap, r3 = r2 + gap;
            DirectTap(dir, 0, r1);
            Eq(NativeGame.Requests.Count, 0, $"K16.{dir}.{gap}.1", "第一下只计数不切");
            Eq(StanceGestureGate.Ledger.Count, 1, $"K16.{dir}.{gap}.c1", "第一下计数1");
            DirectTap(dir, r1 + 5, r2);
            Eq(NativeGame.Requests.Count, 0, $"K16.{dir}.{gap}.2", "第二下只按窗口计数不切");
            Eq(StanceGestureGate.Ledger.Count, gap <= 200 ? 2 : 1, $"K16.{dir}.{gap}.c2", gap + "ms 时第二下后的连续计数");
            DirectTap(dir, r2 + 5, r3);
            Eq(NativeGame.Requests.Count, gap <= 200 ? 1 : 0, $"K16.{dir}.{gap}.3", gap + "ms 三连请求边界");
            Eq(Current, gap <= 200 ? DirStances[dir] : OtherStance[dir], $"K16.{dir}.{gap}.state", "只有有效三连才改变棍式");
            Eq(string.Join(",", StanceSpeech()), gap <= 200 ? StanceWords[dir] : "", $"K16.{dir}.{gap}.tts", "成功才读目标原文");
            Eq(StanceGestureGate.Ledger.Count, gap <= 200 ? 0 : 1, $"K16.{dir}.{gap}.c3", "触发后重算/201窗口不成立");
        }
    }
}
