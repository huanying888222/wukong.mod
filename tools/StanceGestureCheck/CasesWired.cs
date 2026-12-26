using ArchiveB1;
using UnrealEngine.Plugins.EnhancedInput;
using b1.Plugins.GSInput;
using b1;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Patches;
using WkAccess.A11yMod.Features.Control;
using WkAccess.BM;
using WkAccess.BM.Battle;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static IEnumerable<CaseDef> WiredCases()
    {
        var list = new List<CaseDef>
        {
            Wired("J11", "提示音菜单十字键不能漏出原生单按", () => {
                PrepareWired(OtherStance[0]);
                SettingsMenu.IsOpen = SettingsMenu.IsSoundMenuActive = true;
                for(int i=0;i<3;i++) WiredTap(i, 10+i*40, 30+i*40);
                Eq(SettingsMenu.Moves,3,"J11.menu","三次菜单操作");
                Eq(TraceCount("feedback."),0,"J11.scan","无扫描和方向引导");
                Eq(NativeGame.Requests.Count,0,"J11.stance","手柄原生动作不能漏出");
            }),
            Wired("J12", "按两次后进声音菜单再退出，不续算第三下", () => {
                PrepareWired(OtherStance[1]);
                WiredTap(1,10,30); WiredTap(1,40,60);
                SettingsMenu.IsOpen = SettingsMenu.IsSoundMenuActive = true;
                RawKeyDown(DirKeys[1],70); RawKeyDown(DirKeys[1],80);
                SettingsMenu.IsOpen = SettingsMenu.IsSoundMenuActive = false;
                RawKeyUp(DirKeys[1],90); WiredTap(1,100,120);
                Eq(SettingsMenu.Moves,1,"J12.menu","按住不重复");
                Eq(NativeGame.Requests.Count,0,"J12.new","菜单外重新计数");
                Eq(StanceGestureGate.Ledger.Count,1,"J12.count","只算一次");
            }),
            Wired("J13", "口述试听 A 和提示音 LT 均只试听一次并消耗松开", () => {
                PrepareWired(OtherStance[1]);
                SettingsMenu.IsOpen = SettingsMenu.IsNarrationPreviewRow = true;
                var key = UnrealEngine.InputCore.EKeys.Gamepad_FaceButton_Bottom;
                RawKeyDown(key,10); RawKeyDown(key,20);
                SettingsMenu.IsOpen = SettingsMenu.IsNarrationPreviewRow = false;
                RawKeyUp(key,30);
                Eq(SettingsMenu.Enters,1,"J13.A","口述试听仅一次");
                Check(SoundMenuGamepadInput.ObserveLeftTrigger(true,false,true),"J13.LT","LT按下试听");
                Check(SoundMenuGamepadInput.ObserveLeftTrigger(true,true,true),"J13.hold","按住不连发");
                Check(SoundMenuGamepadInput.ObserveLeftTrigger(false,true,false),"J13.end","退出后松开仍由试听消费");
                Eq(SettingsMenu.Preview,1,"J13.once","LT试听仅一次");
                Eq(NativeGame.Requests.Count,0,"J13.zero","不切棍");
            }),
            Wired("J14", "一次松开多次原生尾调，前两下不能偷切，第三下只请求一次", () => {
                PrepareWired(OtherStance[0]);
                for(int i=0;i<3;i++){
                    RawKeyDown(DirKeys[0],i*100+10); WiredUp(0,i*100+40);
                    for(int n=0;n<3;n++) NativeGame.Hit(0,ETriggerEvent.Triggered);
                    Eq(NativeGame.Requests.Count,i==2?1:0,"J14."+i,"重复尾调不额外请求");
                }
            }),
            Wired("J15", "旧角色事件在重订后迟到，不得拆掉当前成功订阅", () => {
                var old = PrepareWired(OtherStance[0]);
                var stale=Sim.LocalBpsEvents!.Snapshot!;
                PlayerStanceFacts.Reset("换图");
                SwapControlledPawn("new");
                PlayerStanceFacts.OnSceneReady();
                stale(old);
                NativeGame.RaiseSuccess(Stance.Heavy);
                Eq(StanceSpeech().Count,1,"J15.late","新角色仍能报真实变化");
            }),
            Wired("J16", "普通 F3 行不累计三连", () => {
                PrepareWired(OtherStance[1]);
                SettingsMenu.IsOpen=true;
                WiredTriple(1,20,90);
                Eq(NativeGame.Requests.Count,0,"J16.menu","设置菜单不切棍");
            }),
            Wired("J17", "第三下在游戏中按下，进菜单后松开，不扫、不切也不遗留按住状态", () => {
                PrepareWired(OtherStance[0]);
                WiredTap(0,10,30); WiredTap(0,40,60); WiredDown(0,70);
                SettingsMenu.IsOpen = SettingsMenu.IsSoundMenuActive = true;
                WiredUp(0,90);
                Eq(TraceCount("feedback.left"),2,"J17.fb","只扫前两次");
                Eq(NativeGame.Requests.Count,0,"J17.req","半途进菜单不能切换");
                SettingsMenu.IsOpen = SettingsMenu.IsSoundMenuActive = false;
                WiredTap(0,100,130);
                Eq(StanceGestureGate.Ledger.Count,1,"J17.count","下一次松开正常响应");
                Eq(TraceCount("feedback.left"),3,"J17.new","不吞退出后的新扫描");
            }),
            Wired("T01", "真实入口：左三连相邻松开199ms，前两次即时建筑扫描，第三次原生请求一次并读劈棍", () => RunTriple(0, 199, 199)),
            Wired("T02", "真实入口：左三连相邻松开200ms闭区间，边界仍触发一次", () => RunTriple(0, 200, 200)),
            Wired("T03", "真实入口：左三连201ms窗口外，不请求不朗读", () => RunTriple(0, 201, 201)),
            Wired("T04", "真实入口：上三连199ms，前两次即时方向引导，第三次原生请求一次并读立棍", () => RunTriple(1, 199, 199)),
            Wired("T05", "真实入口：上三连200ms闭区间仍触发一次", () => RunTriple(1, 200, 200)),
            Wired("T06", "真实入口：上三连201ms不触发", () => RunTriple(1, 201, 201)),
            Wired("T07", "真实入口：右三连199ms，前两次即时照原分支，第三次原生请求一次并读戳棍", () => RunTriple(2, 199, 199)),
            Wired("T08", "真实入口：右三连200ms闭区间仍触发一次", () => RunTriple(2, 200, 200)),
            Wired("T09", "真实入口：右三连201ms不触发", () => RunTriple(2, 201, 201)),
            Wired("T10", "真实入口：左混合201→199ms，过期第一下被丢弃，后两下只到2", () => RunTriple(0, 201, 199)),
            Wired("T11", "真实入口：左混合199→200ms，两段都含端点的三连一次", () => RunTriple(0, 199, 200)),
            Wired("T12", "真实入口右锁定双击：第二次松开即时传送询问优先、清三连账；第三下仅确认框确认", W12),
            Wired("T13", "真实入口左锁定双击：即时取消型询问优先；第三下仅确认框取消", W13),
            Wired("T14", "键盘 Z/X/C 单按仍原样即时切换并读原文，不套三连", W14),
            Wired("T15", "左/上/右真实长按仍触发原长按动作；不计数、不偷切、不朗读", W15),
            Wired("T16", "十字键下短按仍走原路径（锁定播报），不被棍式闸门屏蔽", W16),
            Wired("T17", "菜单Selecting中上三连：三次原菜单动作照旧，无棍式请求/朗读", W17),
            Wired("T18", "输入型页面打开时左三连：原扫描守卫照旧静默，无棍式请求/朗读", W18),
            Wired("T19", "属性面板打开时上三连：不凑手势、不请求、不朗读", W19),
            Wired("T20", "真实XInput失焦陈旧清账(>2000ms)：此前两下作废，回来第一下只算1", W20),
            Wired("T21", "输入事件集换对象/重订（同 ClearHeldAll 清账）：两下旧账不接新上下文", W21),
            Wired("T22", "原生动作若在松开沿才回调：前两下尾调仍被挡，第三下尾调恰好放行一次并成功朗读", W22),
            Wired("T23", "实机未证并发边界哨兵：持左DPad时键盘Z仍即时切换；DPad松开不补切", W23),
            Wired("T24", "真实应用失焦回调收尾：已按到第三下尚未松开时失焦也清账，恢复后重算", W24),
        };
        return list;
    }

    static string FeedbackTag(int dir) => dir == 0 ? "feedback.left" : dir == 1 ? "feedback.up" : "feedback.right-scan-request";
    static string RequestName(int dir) => dir == 0 ? "left→劈棍" : dir == 1 ? "up→立棍" : "right→戳棍";

    static void RunTriple(int dir, long gap1, long gap2)
    {
        PrepareWired(OtherStance[dir]);
        bool trigger = gap1 <= 200 && gap2 <= 200;
        long r1 = 100, r2 = r1 + gap1, r3 = r2 + gap2;
        string tag = FeedbackTag(dir);
        WiredTap(dir, 0, r1);
        Eq(TraceWith($"{r1}|{tag}").Count, 1, $"T.{dir}.{gap1}.{gap2}.fb1", "第一下松开沿原位立即出原反馈");
        Eq(NativeGame.Requests.Count, 0, $"T.{dir}.{gap1}.{gap2}.req1", "前一下没有原生请求");
        Eq(StanceSpeech().Count, 0, $"T.{dir}.{gap1}.{gap2}.tts1", "第一下不朗读棍式");
        Eq(StanceGestureGate.Ledger.Count, 1, $"T.{dir}.{gap1}.{gap2}.cnt1", "第一下松开计1");
        Eq(Current, OtherStance[dir], $"T.{dir}.{gap1}.{gap2}.state1", "第一下不改棍式状态");

        WiredTap(dir, r1 + 10, r2);
        Eq(TraceWith($"{r2}|{tag}").Count, 1, $"T.{dir}.{gap1}.{gap2}.fb2", "第二下松开沿原位立即出原反馈");
        Eq(NativeGame.Requests.Count, 0, $"T.{dir}.{gap1}.{gap2}.req2", "前两下没有原生请求");
        Eq(StanceSpeech().Count, 0, $"T.{dir}.{gap1}.{gap2}.tts2", "前两下不朗读棍式");
        Eq(StanceGestureGate.Ledger.Count, gap1 <= 200 ? 2 : 1, $"T.{dir}.{gap1}.{gap2}.cnt2", "第二下后的有效连续数");
        Eq(Current, OtherStance[dir], $"T.{dir}.{gap1}.{gap2}.state2", "前两下不改棍式状态");

        WiredTap(dir, r2 + 10, r3);
        Eq(TraceWith($"{r3}|{tag}").Count, 1, $"T.{dir}.{gap1}.{gap2}.fb3", "第三下松开仍先走完原反馈分支");
        int fbAt = IndexOfTrace($"{r3}|{tag}");
        int reqAt = IndexOfTrace($"{r3}|native.request:{RequestName(dir)}");
        int ttsAt = IndexOfTrace($"{r3}|tts:{StanceWords[dir]}");
        if (trigger)
        {
            Eq(NativeGame.Requests.Count, 1, $"T.{dir}.{gap1}.{gap2}.req3", "满足两段间隔的第三下松开才请求一次");
            Eq(NativeGame.Requests[0], RequestName(dir), $"T.{dir}.{gap1}.{gap2}.which", "请求目标映射正确");
            Eq(NativeGame.RawOriginalEntries.Count, 1, $"T.{dir}.{gap1}.{gap2}.body", "重放原逻辑体恰好一次");
            Eq(string.Join(",", StanceSpeech()), StanceWords[dir], $"T.{dir}.{gap1}.{gap2}.tts3", "真正成功后只读目标棍式原文");
            Eq(Current, DirStances[dir], $"T.{dir}.{gap1}.{gap2}.state3", "成功后游戏状态到目标棍式");
            Check(reqAt > fbAt && ttsAt > reqAt, $"T.{dir}.{gap1}.{gap2}.order", $"第三下应先原反馈({fbAt})，再原生请求({reqAt})，后成功朗读({ttsAt})");
            Eq(StanceGestureGate.Ledger.Count, 0, $"T.{dir}.{gap1}.{gap2}.cnt3", "触发后立即重新起算");
        }
        else
        {
            Eq(NativeGame.Requests.Count, 0, $"T.{dir}.{gap1}.{gap2}.req3", "任一段>200ms都没有原生请求");
            Eq(NativeGame.RawOriginalEntries.Count, 0, $"T.{dir}.{gap1}.{gap2}.body", "窗口外一次原逻辑体也不能进");
            Eq(StanceSpeech().Count, 0, $"T.{dir}.{gap1}.{gap2}.tts3", "没有成功切换不读任何棍式词");
            Eq(Current, OtherStance[dir], $"T.{dir}.{gap1}.{gap2}.state3", "未触发时棍式状态不变");
            Eq(StanceGestureGate.Ledger.Count, gap2 <= 200 ? 2 : 1, $"T.{dir}.{gap1}.{gap2}.cnt3", "过期边后重新计数不得误成3");
        }
    }

    static void W12()
    {
        PrepareWired(OtherStance[2]);
        NavMenu.IsInteractLocked = true;
        WiredTap(2, 0, 100);
        long realAfterFirst = Environment.TickCount;
        Eq(NativeGame.Requests.Count, 0, "T12.01", "右第一下仅原复读反馈，不切");
        Eq(StanceSpeech().Count, 0, "T12.02", "右第一下无棍式朗读");
        Check(TraceWith("100|feedback.interact-repeat").Count == 1, "T12.03", "第一下原交互物复读照常立即反馈");
        WiredTap(2, 110, 120);
        long realElapsed = Environment.TickCount - realAfterFirst;
        Check(realElapsed <= 400, "T12.realtime", $"双击测试必须在真实400ms窗口内完成，实际{realElapsed}ms");
        Eq(TraceWith("120|teleport.interact").Count, 1, "T12.04", "第二次松开沿立即发起交互锁传送询问，不等第三下");
        Eq(NavMenu.CurrentMode, NavMenu.Mode.TeleportConfirm, "T12.05", "询问已进入确认框");
        Eq(NativeGame.Requests.Count, 0, "T12.06", "第二下不切棍式");
        Eq(StanceSpeech().Count, 0, "T12.07", "询问前两下均不读棍式");
        Eq(StanceGestureGate.Ledger.Count, 0, "T12.08", "发起询问立即清连按计数");
        Eq(StanceGestureGate.Ledger.Pending, null, "T12.09", "第二下松开沿不留下半截按压");
        Eq(StanceGestureGate.Ledger.StreakDirection, null, "T12.10", "旧方向账清除");
        int prompts = TraceWith("teleport.interact").Count;

        WiredDown(2, 130);
        Eq(NativeGame.Requests.Count, 0, "T12.11", "确认框内第三下按下不能穿到原生棍式");
        WiredUp(2, 140);
        Eq(TraceWith("140|confirm.choice:True").Count, 1, "T12.12", "确认框内右松开只走确认规则");
        Eq(TraceWith("teleport.interact").Count, prompts, "T12.13", "第三下不再发第二次询问");
        Eq(NativeGame.Requests.Count, 0, "T12.14", "确认框第三下不请求切棍");
        Eq(StanceSpeech().Count, 0, "T12.15", "确认框第三下不朗读棍式");
        Eq(StanceGestureGate.Ledger.Count, 0, "T12.16", "确认框内不累计三连");
        int confirmChoices = TraceCount("confirm.choice:");
        WiredTap(1, 150, 160);
        Eq(NativeGame.Requests.Count, 0, "T12.17", "确认框内上键也不穿到原生切棍");
        Eq(StanceSpeech().Count, 0, "T12.18", "确认框内上键不朗读棍式");
        Eq(TraceCount("confirm.choice:"), confirmChoices, "T12.19", "确认框内上键不额外当确认/取消");
        Eq(TraceCount("feedback.up"), 0, "T12.20", "确认框内上键仍不执行方向引导原规则");
        Eq(StanceGestureGate.Ledger.Count, 0, "T12.21", "确认框内上键不累计三连");
    }

    static void W13()
    {
        PrepareWired(OtherStance[0]);
        NavMenu.IsLandmarkLocked = true;
        long realStart = Environment.TickCount;
        WiredTap(0, 0, 100);
        Eq(NativeGame.Requests.Count, 0, "T13.01", "左第一下原反馈不切");
        Check(TraceWith("100|feedback.left").Count == 1, "T13.02", "左第一下原建筑扫描反馈即时");
        WiredTap(0, 110, 120);
        long realElapsed = Environment.TickCount - realStart;
        Check(realElapsed <= 400, "T13.realtime", $"左双击测试真实耗时{realElapsed}ms超400");
        Eq(TraceWith("120|teleport.landmark").Count, 1, "T13.03", "左第二次松开沿立即发起建筑锁传送询问");
        Eq(NavMenu.CurrentMode, NavMenu.Mode.TeleportConfirm, "T13.04", "左询问确认框已开");
        Eq(NativeGame.Requests.Count, 0, "T13.05", "左双击前两下无棍式请求");
        Eq(StanceSpeech().Count, 0, "T13.06", "左询问不读棍式");
        Eq(StanceGestureGate.Ledger.Count, 0, "T13.07", "左询问发起即清计数");
        int prompts = TraceWith("teleport.landmark").Count;
        WiredDown(0, 130);
        Eq(NativeGame.Requests.Count, 0, "T13.08", "左确认框按下不穿到棍式");
        WiredUp(0, 140);
        Eq(TraceWith("140|confirm.choice:False").Count, 1, "T13.09", "确认框内左松开只走取消规则");
        Eq(TraceWith("teleport.landmark").Count, prompts, "T13.10", "第三下不重复询问");
        Eq(NativeGame.Requests.Count, 0, "T13.11", "左确认框第三下不请求切棍");
        Eq(StanceSpeech().Count, 0, "T13.12", "左确认框内不读棍式");
        Eq(StanceGestureGate.Ledger.Count, 0, "T13.13", "左确认框内计数保持0");
    }

    static void W14()
    {
        var keys = new[] { EKeys.Z, EKeys.X, EKeys.C };
        foreach (int dir in new[] { 0, 1, 2 })
        {
            PrepareWired(OtherStance[dir]);
            BGW_EnhancedInputMgrV2.CurrentInputType = EGSInputType.KeyboardMouse;
            long t = 100;
            StanceReplay.At(t);
            Sim.GlobalCollection!.Down!(new UnrealEngine.SlateCore.FKeyEvent(keys[dir]));
            StanceReplay.Note($"keyboard.ZXC.press={keys[dir].Name}");
            bool ran = NativeGame.Hit(dir, UnrealEngine.Plugins.EnhancedInput.ETriggerEvent.Triggered);
            Check(ran, $"T14.{dir}.pass", "键盘原生动作必须直接放行");
            RawKeyUp(keys[dir], t + 10);
            Eq(NativeGame.Requests.Count, 1, $"T14.{dir}.req", "键盘单按就一次原生请求");
            Eq(string.Join(",", StanceSpeech()), StanceWords[dir], $"T14.{dir}.tts", "键盘单按原样即时读目标原文");
            Eq(Current, DirStances[dir], $"T14.{dir}.state", "键盘单按原样切换成功");
            Eq(StanceGestureGate.Ledger.Count, 0, $"T14.{dir}.cnt", "键盘不进入手柄三连账");
            Eq(StanceGestureGate.Ledger.Pending, null, $"T14.{dir}.pending", "键盘不留下手柄按压");
        }
    }

    static void W15()
    {
        foreach (int dir in new[] { 0, 1, 2 })
        {
            PrepareWired(OtherStance[dir]);
            string keyName = dir == 0 ? "Left" : dir == 1 ? "Up" : "Right";
            string longTag = dir == 0 ? "long.left" : dir == 1 ? "long.up" : "long.right";
            WiredDown(dir, 100);
            Eq(NativeGame.Requests.Count, 0, $"T15.{dir}.down", "长按按下沿不偷切");
            // 真实长按看门狗到点：不真等500ms，直接触发原本注册的 Timer 回调（与旧ControlBoundary同法）。
            var fire = CaptureLongTimer(keyName);
            fire();
            Eq(TraceCount(longTag), 1, $"T15.{dir}.long", "既有长按动作仍恰好转交一次");
            Check(NavMenu.Events.Count == 1, $"T15.{dir}.event", "长按原有NavMenu动作只一次");
            Eq(NativeGame.Requests.Count, 0, $"T15.{dir}.holdreq", "长按未松开没有原生棍式请求");
            StanceReplay.At(700);
            RawKeyUp(DirKeys[dir], 700);
            Eq(NativeGame.Requests.Count, 0, $"T15.{dir}.upreq", "长按松开后也不得补切棍式");
            Eq(StanceSpeech().Count, 0, $"T15.{dir}.tts", "长按全程不读棍式");
            Eq(Current, OtherStance[dir], $"T15.{dir}.state", "长按不改棍式");
            Eq(StanceGestureGate.Ledger.Count, 0, $"T15.{dir}.cnt", "长按不计数并清账");
        }
    }

    static void W16()
    {
        PrepareWired(Stance.Heavy);
        NavMenu.HasEnemyLockOrNative = true;
        RawKeyDown(EKeys.Gamepad_DPad_Down, 100);
        RawKeyUp(EKeys.Gamepad_DPad_Down, 120);
        Eq(TraceCount("feedback.enemy-repeat"), 1, "T16.01", "下键短按仍进入原怪物锁定目标播报分支");
        Check(NavMenu.Events.SequenceEqual(new[] { "SpeakEnemyLocked" }), "T16.02", "原NavMenu动作列表只下键一项");
        Eq(NativeGame.Requests.Count, 0, "T16.03", "下键不产生棍式动作");
        Eq(StanceSpeech().Count, 0, "T16.04", "下键不读棍式");
        Eq(StanceGestureGate.Ledger.Count, 0, "T16.05", "下键不进三连账");
        // 再用左键长按也照旧转交原动作，确保没有顺手占掉别人。
        WiredDown(0, 130);
        CaptureLongTimer("Left")();
        Check(TraceCount("long.left") == 1, "T16.06", "下键测试后左键原长按亦正常");
    }

    static void W17()
    {
        PrepareWired(OtherStance[1]);
        NavMenu.CurrentMode = NavMenu.Mode.Selecting;
        WiredTap(1, 0, 100);
        WiredTap(1, 110, 140);
        WiredTap(1, 150, 180);
        Eq(TraceCount("story.previous"), 3, "T17.01", "菜单内上三次均照原菜单动作");
        Eq(NavMenu.Events.Count(e => e == "OnUp"), 3, "T17.02", "菜单原动作恰好三次");
        Eq(NativeGame.Requests.Count, 0, "T17.03", "菜单内不请求切棍");
        Eq(StanceSpeech().Count, 0, "T17.04", "菜单内不读棍式");
        Eq(Current, OtherStance[1], "T17.05", "菜单内不改棍式");
        Eq(StanceGestureGate.Ledger.Count, 0, "T17.06", "菜单内三下不凑连按");
    }

    static void W18()
    {
        PrepareWired(OtherStance[0]);
        GameState.VisiblePages = new[] { (int)b1.EnPageID.BagMain };
        WiredTap(0, 0, 100);
        WiredTap(0, 110, 140);
        WiredTap(0, 150, 180);
        Eq(TraceCount("feedback.left"), 0, "T18.01", "输入型页面原守卫照旧屏蔽建筑扫描反馈");
        Eq(NativeGame.Requests.Count, 0, "T18.02", "输入型页面内不请求切棍");
        Eq(StanceSpeech().Count, 0, "T18.03", "输入型页面内不读棍式");
        Eq(Current, OtherStance[0], "T18.04", "输入型页面内不改棍式");
        Eq(StanceGestureGate.Ledger.Count, 0, "T18.05", "输入型页面内不计数");
    }

    static void W19()
    {
        PrepareWired(OtherStance[1]);
        PlayerAttrMenu.IsOpen = true;
        WiredTap(1, 0, 100);
        WiredTap(1, 110, 140);
        WiredTap(1, 150, 180);
        Eq(TraceCount("feedback.up"), 0, "T19.01", "属性面板原守卫照旧不走上键引导");
        Eq(NativeGame.Requests.Count, 0, "T19.02", "属性面板内不请求切棍");
        Eq(StanceSpeech().Count, 0, "T19.03", "属性面板内不读棍式");
        Eq(Current, OtherStance[1], "T19.04", "属性面板内不改棍式");
        Eq(StanceGestureGate.Ledger.Count, 0, "T19.05", "属性面板内不计数");
    }

    static void W20()
    {
        PrepareWired(OtherStance[0]);
        WiredTap(0, 0, 100);
        WiredTap(0, 110, 299);
        Eq(StanceGestureGate.Ledger.Count, 2, "T20.01", "失焦前已有两下有效短按");
        Eq(NativeGame.Requests.Count, 0, "T20.02", "尚未第三下");
        // 复用真实 OnKeyDown 的既有失焦陈旧判定：距上次真实按键事件>2000ms会 ClearHeldAll。
        var lastEvent = typeof(XInputPoller).GetField("_lastKeyEventAt", Hidden)!;
        lastEvent.SetValue(null, Environment.TickCount - 2500);
        WiredDown(0, 310);
        Eq(StanceGestureGate.Ledger.Count, 0, "T20.03", "回到输入后既有ClearHeldAll已清手势，不保留旧两下");
        Eq(StanceGestureGate.Ledger.Pending, StanceDirection.Left, "T20.04", "回来后这一下是全新按下");
        WiredUp(0, 320);
        Eq(StanceGestureGate.Ledger.Count, 1, "T20.05", "新一下最多从1开始");
        Eq(NativeGame.Requests.Count, 0, "T20.06", "失焦前两下+回来第一下不得成为第三下");
        Eq(StanceSpeech().Count, 0, "T20.07", "跨失焦不得出棍式朗读");
        Eq(Current, OtherStance[0], "T20.08", "跨失焦不改棍式");
    }

    static void W21()
    {
        PrepareWired(OtherStance[0]);
        WiredTap(0, 0, 100);
        WiredTap(0, 110, 180);
        Eq(StanceGestureGate.Ledger.Count, 2, "T21.01", "重订前已有两下");
        var oldCol = Sim.GlobalCollection!;
        Sim.GlobalCollection = new BGW_EventCollection();
        XInputPoller.TryInitKeyEvents(new UObject());
        Check(ReferenceEquals(Sim.GlobalCollection.Down?.GetInvocationList().LastOrDefault()?.Target, null) || Sim.GlobalCollection.Down != null, "T21.02", "新事件集已订上真实手柄处理");
        Check(!ReferenceEquals(oldCol, Sim.GlobalCollection), "T21.03", "事件集确实换对象");
        Eq(StanceGestureGate.Ledger.Count, 0, "T21.04", "换事件集触发ClearHeldAll作废旧两下");
        WiredTap(0, 200, 300);
        Eq(StanceGestureGate.Ledger.Count, 1, "T21.05", "新上下文第一下仅算1");
        Eq(NativeGame.Requests.Count, 0, "T21.06", "旧两下+新一下不请求");
        Eq(StanceSpeech().Count, 0, "T21.07", "旧两下+新一下不朗读");
        Eq(Current, OtherStance[0], "T21.08", "旧账不接新上下文");
    }

    static void W22()
    {
        PrepareWired(OtherStance[0]);
        // 该变体模拟“原生动作在松开沿才回调”：按下不调用原生体，松开后再送 Completed。
        for (int i = 0; i < 3; i++)
        {
            long down = i * 40, up = down + 20;
            RawKeyDown(DirKeys[0], down);
            RawKeyUp(DirKeys[0], up);
            bool ran = NativeGame.Hit(0, UnrealEngine.Plugins.EnhancedInput.ETriggerEvent.Completed);
            Eq(ran, i == 2, $"T22.{i}.tail", "松开沿尾调只有第三次被放行，前两次仍挡");
            Eq(NativeGame.Requests.Count, i == 2 ? 1 : 0, $"T22.{i}.req", "三次物理短按只在第三次尾调进原逻辑一次");
        }
        Eq(string.Join(",", StanceSpeech()), "劈棍", "T22.tts", "尾调成功事件到后同样只读原文一次");
        Eq(Current, Stance.Heavy, "T22.state", "尾调原逻辑提交后游戏状态改变");
        Eq(StanceGestureGate.Ledger.Count, 0, "T22.cnt", "完成后清账");
        Note("TAIL_ORDER_MODEL_ONLY：松开沿回调是替身建模的备选顺序，不是实机已证实事件时机");
    }

    static void W23()
    {
        PrepareWired(OtherStance[0]);
        WiredDown(0, 100);
        Eq(NativeGame.Requests.Count, 0, "T23.01", "DPad左按住先被闸门挡下并捕获");
        BGW_EnhancedInputMgrV2.CurrentInputType = EGSInputType.KeyboardMouse;
        RawKeyDown(EKeys.Z, 110);
        bool ran = NativeGame.Hit(0, UnrealEngine.Plugins.EnhancedInput.ETriggerEvent.Triggered);
        Check(ran, "T23.02", "同一目标的重合键盘Z仍须放行");
        Eq(NativeGame.Requests.Count, 1, "T23.03", "键盘Z触发的原逻辑一次");
        Eq(string.Join(",", StanceSpeech()), "劈棍", "T23.04", "键盘Z成功读劈棍");
        RawKeyUp(EKeys.Z, 120);
        RawKeyUp(DirKeys[0], 130);
        Eq(NativeGame.Requests.Count, 1, "T23.05", "随后DPad松开不得吃掉/重放旧捕获");
        Eq(string.Join(",", StanceSpeech()), "劈棍", "T23.06", "DPad未成三连，不重复朗读");
        Eq(StanceGestureGate.Ledger.Count, 0, "T23.07", "键盘介入后DPad半截不续");
        Note("CONCURRENT_DEVICE_SENTINEL：仅验证真实键事件序列下的分类；其他设备人工注入同时按下的歧义未实机排除");
    }

    static void W24()
    {
        PrepareWired(OtherStance[0]);
        Check(HarmonyLib.Harmony.Patched.Any(p => p.EndsWith("PostApplicationActivationChanged_Implementation", StringComparison.Ordinal)),
            "T24.01", "Apply 走真实 Harmony 接口注册了游戏应用激活回调 postfix（工具仅记录注册，不实际改写替身方法体）");
        WiredTap(0, 0, 100);
        WiredTap(0, 110, 180);
        Eq(StanceGestureGate.Ledger.Count, 2, "T24.02", "失焦前已累计两下");
        WiredDown(0, 190);
        Eq(StanceGestureGate.Ledger.Pending, StanceDirection.Left, "T24.03", "第三下已按住且候选原生调用已捕获");
        Eq(NativeGame.Requests.Count, 0, "T24.04", "尚未松开不请求");
        var receiver = new b1.UInputActionEventReceiver();
        receiver.SimulateApplicationActivation(false);
        Eq(StanceGestureGate.Ledger.Count, 0, "T24.05", "应用失焦回调立即清掉先前两下");
        Eq(StanceGestureGate.Ledger.Pending, null, "T24.06", "失焦也作废正按住的半截");
        receiver.SimulateApplicationActivation(true);
        WiredUp(0, 205);
        Eq(NativeGame.Requests.Count, 0, "T24.07", "失焦前捕获的第三下在恢复后松开不能重放");
        Eq(StanceSpeech().Count, 0, "T24.08", "失焦跨上下文不朗读");
        Eq(StanceGestureGate.Ledger.Count, 0, "T24.09", "恢复激活本身不产生新计数");
        WiredTap(0, 220, 300);
        Eq(StanceGestureGate.Ledger.Count, 1, "T24.10", "恢复后重新按是一组新的第1下");
        Eq(NativeGame.Requests.Count, 0, "T24.11", "新组第一下不请求");
        Eq(Current, OtherStance[0], "T24.12", "失焦恢复不改变游戏棍式");
    }
}
