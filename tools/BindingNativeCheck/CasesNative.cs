using System.Diagnostics;
using ArchiveB1;
using BtlShare;
using b1.Plugins.GSInput;
using UnrealEngine.Plugins.EnhancedInput;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Features.Control;

namespace WkAccess.A11y;

/// <summary>
/// AD659-06 学生5 离线回放。正式 BindingNative、两个原生闸门、原策略与原成功播报直接编译；
/// 游戏数据库/动作描述/处理器/模板条件/时间/读屏是测试替身。联合检查接入真实 BindingPad、BindingActions、BindingEditor，
/// 以替身提供游戏状态和页面。
/// </summary>
public static partial class Program
{
    sealed class NativeMemoryStore : IBindingStore
    {
        internal readonly Dictionary<string, object> Values = new(StringComparer.Ordinal);
        public bool Has(string key) => Values.ContainsKey(key);
        public bool TryGetString(string key, out string value) { if (Values.TryGetValue(key, out var v) && v is string s) { value = s; return true; } value = ""; return false; }
        public bool TryGetBool(string key, out bool value) { if (Values.TryGetValue(key, out var v) && v is bool b) { value = b; return true; } value = false; return false; }
        public bool Commit(IReadOnlyDictionary<string, object?> changes) { foreach (var kv in changes) { if (kv.Value == null) Values.Remove(kv.Key); else Values[kv.Key] = kv.Value; } return true; }
    }

    const string Heavy = "kb.stance.heavy", Prop = "kb.stance.prop", Poke = "kb.stance.poke", Cloud = "kb.cloud.toggle";
    static readonly string[] NativeIds = { Heavy, Prop, Poke, Cloud };
    static NativeMemoryStore? NStore;
    static FInputActionProcessor Processor => Sim.InputMgr!.InputActionProcessor!;
    static CaseDef NCase(string id, string title, Action run, bool mirrorOnly = false) => new() { Id = id, Title = title, Run = run, Kind = mirrorOnly ? "mirror-entry" : "core" };

    static ModPadBinding NP(string control, BindingGesture gesture = BindingGesture.Triple, params string[] modifiers)
        => ModPadBinding.Create(control, modifiers, gesture)!;
    static string DownWord(int dir) => dir == 0 ? "无" : "有";

    static void Seed(params (string Key, string Value)[] values)
    {
        BindingInput.Stop();
        NStore = new NativeMemoryStore();
        foreach (var v in values) NStore.Values[v.Key] = v.Value;
        ModBindingCore.ConfigureStore(NStore);
        ModBindingCore.SetGamepadTypeAProvider(() => false);
    }

    static void Prepare(bool wired = false, params (string Key, string Value)[] seed)
    {
        Seed(seed);
        if (wired) PrepareWired(Stance.Prop);
        else
        {
            PrepareCore(Stance.Prop);
            BindingInput.Start();
            foreach (var id in NativeIds)
            {
                string aid = id;
                ModBindingCore.SetHandler(aid, pad => pad && BindingNative.TryRun(aid, pad));
                ModBindingCore.ClaimForDispatch(aid, BindingDevice.Gamepad);
            }
        }
        // Harness 的两条路径都已登记：保留实际 Start 行为，重复登记同一个委托幂等。
        foreach (var id in NativeIds)
        {
            string aid = id;
            ModBindingCore.SetHandler(aid, pad => pad && BindingNative.TryRun(aid, pad));
            Check(ModBindingCore.ClaimForDispatch(aid, BindingDevice.Gamepad), "setup.claim." + id, "四个原生动作交给核心分发");
        }
        Sim.LogInfos = true;
    }

    static FUStEnhancedInputActionDesc Row(int id, int role, EInputActionType type, string kind = "", ETriggerEvent trigger = ETriggerEvent.Started)
        => new() { ID = id, ResID = role, ActionName = kind.Length > 0 ? kind : $"IA_SYNTH_{role}_{type}", EnhancedTriggerEvent = trigger, InputActionType = type };
    static List<FUStEnhancedInputActionDesc> FourRows(int role = 10, int idBase = 7100)
        => new()
        {
            Row(idBase, role, EInputActionType.SwitchWeaponPoseHeavy),
            Row(idBase + 1, role, EInputActionType.SwitchWeaponPoseProp),
            Row(idBase + 2, role, EInputActionType.SwitchWeaponPosePoke),
            Row(idBase + 3, role, EInputActionType.ToggleCloudMove),
        };
    static void Install(IEnumerable<FUStEnhancedInputActionDesc> rows, bool register = true)
    {
        var list = rows.ToList();
        BGW_GameDB.Set(list);
        if (register) foreach (var r in list) Processor.Register(r.ActionName, r.EnhancedTriggerEvent, r.ID);
    }
    static string ActionNameFor(EInputActionType type)
        => BGW_GameDB.GetAllEnhancedInputActionDesc().Values.FirstOrDefault(x => x.InputActionType == type)?.ActionName ?? "";

    static void CoreTap(string control, long down, long up)
    {
        StanceReplay.At(down);
        ModBindingCore.OnGamepadButton(control, true, down, BindingContext.World);
        StanceReplay.At(up);
        ModBindingCore.OnGamepadButton(control, false, up, BindingContext.World);
    }
    static void CoreTriple(string control, long firstRelease, long interval, long hold = 20)
    {
        for (int i = 0; i < 3; i++)
        {
            long up = firstRelease + i * interval;
            CoreTap(control, up - hold, up);
        }
    }
    static void RawTap(UnrealEngine.InputCore.FKey key, long at)
    {
        RawKeyDown(key, at);
        RawKeyUp(key, at + 12);
    }
    static bool HitCloudEntry(int id)
    {
        var value = new FInputActionValue(1f);
        return NativeGameFactory.HitCloud(new BUIAToggleCloudMove(), id, ETriggerEvent.Triggered, ref value);
    }
    static bool WaitFor(Func<bool> condition, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (condition()) return true;
            Thread.Sleep(15);
        }
        return condition();
    }
    static int SpeechCount(string text) => Sim.Speech.Count(s => s.Text == text);
    static string SpeechTexts() => string.Join("|", Sim.Speech.Select(s => s.Text));
    sealed class NativeTrace
    {
        internal string Id = "", Action = "", Trigger = "";
        internal bool RequestSent, Callback, Refused;
        internal int Descriptor;
        internal string Reason = "";
    }
    static NativeTrace Last()
    {
        var a = BindingNative.LastAttempt;
        Check(a != null, "trace.present", "应有最近一次 TryRun 的分阶段证据");
        return new NativeTrace { Id = a!.ActionId, Action = a.ActionName, Trigger = a.Trigger, RequestSent = a.RequestSent, Callback = a.CallbackReached, Refused = a.Refused, Descriptor = a.DescriptorId, Reason = a.Reason };
    }

    static List<CaseDef> AllCases()
    {
        var list = new List<CaseDef>
        {
            NCase("N01","生效绑定四态：默认/显式同值/改键换手势/清空/恢复/损坏", () => {
                Prepare(false);
                var specs = new Dictionary<string, (string ctrl, BindingGesture g)>
                {
                    [Heavy] = ("Left", BindingGesture.Triple), [Prop] = ("Up", BindingGesture.Triple),
                    [Poke] = ("Right", BindingGesture.Triple), [Cloud] = ("Down", BindingGesture.Triple),
                };
                var newKeys = new Dictionary<string, string> { [Heavy] = "A", [Prop] = "B", [Poke] = "Back", [Cloud] = "Start" };
                Eq(NStore!.Values.Count, 0, "N01.pure-no-write", "只读默认/CanRun 前配置仍空");
                foreach (var id in NativeIds)
                {
                    Check(BindingNative.UsesOriginalGesture(id), "N01.default." + id, "缺省有效值即原生默认");
                    Check(!BindingNative.CanRun(id, true, BindingContext.World), "N01.default-canrun." + id, "默认手势不重复注入");
                    Check(ModBindingCore.SetGamepadBinding(id, NP(newKeys[id])).Ok, "N01.set." + id, "可显式换键");
                    Check(!BindingNative.UsesOriginalGesture(id), "N01.changed." + id, "换键后不是原手势");
                    Check(ModBindingCore.SetGamepadBinding(id, NP(specs[id].ctrl, specs[id].g)).Ok, "N01.same." + id, "显式写回同值");
                    Check(BindingNative.UsesOriginalGesture(id), "N01.explicit-default." + id, "手动改回默认同恢复");
                    Check(ModBindingCore.ClearGamepadBinding(id).Ok, "N01.clear." + id, "清空单项");
                    Check(!BindingNative.UsesOriginalGesture(id), "N01.cleared." + id, "清空不是默认");
                    Check(ModBindingCore.RestoreGamepadDefaults().Ok, "N01.restore." + id, "恢复默认");
                    Check(BindingNative.UsesOriginalGesture(id), "N01.restored." + id, "恢复后回原手势");
                }
                // 改键循环中写入、清空、恢复均只在测试内存存储；恢复后四项显式项应已撤干净。
                Eq(NStore!.Values.Count, 0, "N01.no-write", "读写往返收尾后存储只剩默认，无遗留显式项");
                // 同键只换手势：Left:Tap 在原默认里已被建筑扫描占用，正常保存会冲突；
                // 这里仅从存储装入该有效值验证“会看手势，不只看方向键”。
                Seed(("pad.kb.stance.heavy", "Left:Tap"));
                ModBindingCore.Start();
                Check(!BindingNative.UsesOriginalGesture(Heavy), "N01.gesture-only", "同键只换手势也属于改绑");
                Check(!BindingNative.UsesOriginalGesture("kb.speak.fps") && !BindingNative.UsesOriginalGesture("unknown"), "N01.foreign", "不把别的 ID 当原生手势");
            }),
            NCase("N02","冷启动四动作：从未按旧方向键，新键三连各发一次真实注册请求并只凭成功事件播报", () => {
                Prepare(false, ("pad.kb.stance.heavy", "A:Triple"), ("pad.kb.stance.prop", "B:Triple"), ("pad.kb.stance.poke", "Back:Triple"), ("pad.kb.cloud.toggle", "Start:Triple"));
                var rows = FourRows(); Install(rows);
                var controls = new Dictionary<string, string> { [Heavy] = "A", [Prop] = "B", [Poke] = "Back", [Cloud] = "Start" };
                foreach (var id in NativeIds)
                {
                    Check(!BindingNative.UsesOriginalGesture(id), "N02.valid." + id, "冷启动即认已保存的新键");
                    var priorAttempt = BindingNative.LastAttempt;
                    Check(BindingNative.CanRun(id, true, BindingContext.World), "N02.canrun." + id, "当前角色与注册可知可用：" + BindingNative.UnavailableReason(id, true, BindingContext.World));
                    Check(ReferenceEquals(BindingNative.LastAttempt, priorAttempt), "N02.canrun-pure." + id, "CanRun 不产生/覆盖尝试");
                    long b0 = 1000 + NativeIds.ToList().IndexOf(id) * 2000;
                    StanceReplay.At(b0);
                    int beforeInject = Processor.Injections.Count;
                    // 手工两次中间 tap 用于确认前两下不注入。
                    CoreTap(controls[id], b0 - 20, b0);
                    CoreTap(controls[id], b0 + 130, b0 + 150);
                    Eq(Processor.Injections.Count, beforeInject, "N02.first2." + id, "前两下只由 4 的候选判断等待，未进原生桥");
                    CoreTap(controls[id], b0 + 280, b0 + 300);
                    Eq(Processor.Injections.Count, beforeInject + 1, "N02.third." + id, "第三下恰好新增一次注入");
                    var t = Last();
                    Eq(t.Id, id, "N02.attempt-id." + id, "尝试归属"); Eq(t.Trigger, "Started", "N02.trigger." + id, "只发描述阶段一次");
                    Check(t.RequestSent && t.Callback, "N02.stages." + id, "请求/回调分别记录且到达模板");
                    Eq(t.Action, rows[NativeIds.ToList().IndexOf(id)].ActionName, "N02.name." + id, "动作名来自当前数据库行而非硬编码");
                    Eq(NativeGame.Requests.Count, NativeIds.ToList().IndexOf(id) + 1, "N02.request." + id, "原游戏模板只执行一次");
                }
                Eq(NativeGame.StanceSuccessEvents, 3, "N02.stance-success-events", "三条真实成功事件来自游戏模板");
                Eq(SpeechCount("劈棍"), 1, "N02.speak-heavy", "首次切到劈棍只播一次"); Eq(SpeechCount("立棍"), 1, "N02.speak-prop", "首次切到立棍只播一次"); Eq(SpeechCount("戳棍"), 1, "N02.speak-poke", "首次切到戳棍只播一次");
                Check(WaitFor(() => SpeechCount("上云") == 1, 1000), "N02.speak-cloud", "云状态实际翻转后读一次上云：" + SpeechTexts());
                Eq(NativeGame.CloudRequests, 1, "N02.cloud-request", "云原模板一次"); Eq(NativeGame.CloudSuccessEvents, 1, "N02.cloud-success", "云状态翻一次");
                Eq(StanceReplay.Trace.Count(x => x.Contains("feedback.", StringComparison.Ordinal)), 0, "N02.no-old-dpad", "全过程从未按旧方向键，无旧扫描/反馈");
            }),
            NCase("N03","默认四动作/键鼠原路照旧：DPad 三连仍由旧计数/捕获放行，键盘不移入改键计数", () => {
                Seed(); PrepareWired(Stance.Prop); Sim.LogInfos = true; CloudMoveGate.Clock = () => StanceReplay.NowMs;
                Install(FourRows());
                foreach (var id in NativeIds) Check(BindingNative.UsesOriginalGesture(id), "N03.original." + id, "未改键仍默认");
                foreach (var spec in new[] { (0, Stance.Prop, "劈棍"), (1, Stance.Heavy, "立棍"), (2, Stance.Heavy, "戳棍") })
                {
                    GSG.GamePlayer.Stance = spec.Item2;
                    long baseMs = 1000 + spec.Item1 * 1000;
                    for (int i = 0; i < 3; i++) WiredTap(spec.Item1, baseMs + i * 170, baseMs + i * 170 + 20);
                    Eq(NativeGame.Requests.Count, spec.Item1 + 1, "N03.request." + spec.Item1, "默认 DPad 第三下重放一次");
                    Eq(SpeechCount(spec.Item3), 1, "N03.speak." + spec.Item1, "默认只在实际切换后读一次");
                    Eq(Processor.Injections.Count, 0, "N03.no-inject." + spec.Item1, "默认路径不另发新键注入");
                }
                // 旧 DPad 仍按着时，键盘 Z/X/C 等非手柄来源也不能被 DPad 闸门误拦或捕获。
                StanceGestureGate.NoteDirectionDown(StanceDirection.Right, true);
                StanceGestureGate.NoteNonGamepadKey();
                Check(NativeGameFactory.HitStance(2, ETriggerEvent.Started, 7102), "N03.keyboard-while-dpad-held", "DPad 右仍按住时键盘戳棍来源必须原样放行");
                StanceGestureGate.Cancel("N03 keyboard boundary done");
                // 默认下键：每次物理按下伴随一个原生回调，第二下起挂跳扫标记，第三下放行。
                for (int i = 0; i < 3; i++)
                {
                    RawKeyDown(EKeys.Gamepad_DPad_Down, 5000 + i * 170);
                    HitCloudEntry(7103);
                    RawKeyUp(EKeys.Gamepad_DPad_Down, 5000 + i * 170 + 20);
                }
                Eq(NativeGame.CloudRequests, 1, "N03.cloud-default", "默认下键仍第三次放行");
                Check(WaitFor(() => SpeechCount("上云") == 1, 1000), "N03.cloud-speech", "默认云反馈不变：" + SpeechTexts());
                Eq(Processor.Injections.Count, 0, "N03.cloud-no-inject", "默认云不进入新键桥");
                // 键盘切棍：非手柄来源直接原样进原游戏模板，闸门不捕获。
                StanceGestureGate.NoteNonGamepadKey();
                IntPtr unused = IntPtr.Zero;
                var before = NativeGame.Requests.Count;
                var val = new FInputActionValue(1f);
                Check(NativeGameFactory.HitStance(1, ETriggerEvent.Triggered, 7101), "N03.keyboard-stance-allowed", "键盘 Z/X/C 来源原样放行");
                Eq(NativeGame.Requests.Count, before + 1, "N03.keyboard-stance-request", "键盘一次就是一次原生请求");
                BGW_EnhancedInputMgrV2.CurrentInputType = EGSInputType.KeyboardMouse;
                var cloudBefore = NativeGame.CloudRequests;
                StanceReplay.At(6000); // 离开上次手柄第三下的80ms同键去抖窗；键鼠一次仍应立即可用。
                Check(HitCloudEntry(7103), "N03.keyboard-cloud-allowed", "键鼠单次招云仍直接放行");
                Eq(NativeGame.CloudRequests, cloudBefore + 1, "N03.keyboard-cloud-request", "键鼠一次就请求一次");
                Eq(Processor.Injections.Count, 0, "N03.keyboard-no-inject", "键鼠两路从未由模组注入");
            }),
            NCase("N04","云旧闸门去抖边界79/80/81与400ms窗口399/400/401（时间仅替身）", () => {
                long now = 0;
                bool[] Run(int firstDelta)
                {
                    Seed(); PrepareCore(Stance.Heavy); Install(FourRows());
                    now = 100000; CloudMoveGate.Clock = () => now; CloudMoveGate.WatchTimeoutMs = 50; CloudMoveGate.WatchStepMs = 10;
                    bool a0 = HitCloudEntry(7103); now += firstDelta; bool a1 = HitCloudEntry(7103);
                    now = 100000 + 200; bool a2 = HitCloudEntry(7103);
                    now = 100000 + 350; bool a3 = HitCloudEntry(7103);
                    return new[] { a0, a1, a2, a3 };
                }
                var b79 = Run(79); Check(!b79[0] && !b79[1] && !b79[2] && b79[3], "N04.dedup79", "79ms 仍算同一下重复，不算第二次；到350才是第三下");
                var b80 = Run(80); Check(!b80[0] && !b80[1] && b80[2] && !b80[3], "N04.dedup80", "80ms 已算下一次，第三次在200放行");
                var b81 = Run(81); Check(!b81[0] && !b81[1] && b81[2], "N04.dedup81", "81ms 已算下一次，第三次在200放行");
                foreach (var w in new[] { 399, 400, 401 })
                {
                    Seed(); PrepareCore(Stance.Heavy); Install(FourRows());
                    now = 200000; CloudMoveGate.Clock = () => now; CloudMoveGate.WatchTimeoutMs = 50; CloudMoveGate.WatchStepMs = 10;
                    var r = new List<bool>(); for (int i = 0; i < 3; i++) { now = 200000 + i * w; r.Add(HitCloudEntry(7103)); }
                    if (w <= 400) Check(!r[0] && !r[1] && r[2], "N04.window" + w, $"{w}ms 相邻按下均计入，第三下放行");
                    else Check(!r[0] && !r[1] && !r[2], "N04.window" + w, "401ms 超窗，重新从第一下计");
                    Eq(NativeGame.CloudRequests, w <= 400 ? 1 : 0, "N04.window-request" + w, "原模板实际请求次数");
                }
            }),
            NCase("N05","改键三连时间边界199/200/201只由候选通道接收，第三下至多一次", () => {
                int Run(int interval)
                {
                    Prepare(false, ("pad.kb.stance.heavy", "A:Triple")); Install(FourRows()); GSG.GamePlayer.Stance = Stance.Prop;
                    CoreTriple("A", 20, interval);
                    return Processor.Injections.Count;
                }
                Eq(Run(199), 1, "N05.199", "199ms 两组相邻松开均合法"); Eq(Run(200), 1, "N05.200", "200ms 含边界"); Eq(Run(201), 0, "N05.201", "201ms 不能进原生桥");
                Eq(NativeGame.Requests.Count, 0, "N05.no-residual", "201 后无残留候选/请求");
            }),
            NCase("N06","改键云三连400ms边界399/400/401，前两下不注入，第三下一次", () => {
                int Run(int interval)
                {
                    Prepare(false, ("pad.kb.cloud.toggle", "Start:Triple")); Install(FourRows()); CloudMoveGate.WatchTimeoutMs = 60; CloudMoveGate.WatchStepMs = 10;
                    CoreTriple("Start", 20, interval);
                    return Processor.Injections.Count;
                }
                Eq(Run(399), 1, "N06.399", "399 合法"); Eq(Run(400), 1, "N06.400", "400 含边界"); Eq(Run(401), 0, "N06.401", "401 不发请求");
            }),
            NCase("N07","回退旧键/清空/恢复（改绑重绑）：劈棍实测，其它三动作在N02/N08同链", () => {
                Prepare(true, ("pad.kb.stance.heavy", "A:Triple")); Install(FourRows()); GSG.GamePlayer.Stance = Stance.Prop;
                // 冷启动直接 A 三连。
                for (int i = 0; i < 3; i++) RawTap(EKeys.Gamepad_FaceButton_Bottom, 100 + i * 40);
                Eq(NativeGame.Requests.Count, 1, "N07.new-cold", "新键 A 三连经真实输入一次"); Eq(SpeechCount("劈棍"), 1, "N07.speech1", "成功反馈一次");
                // 改绑后旧 DPad 左三连：原生回调被闸门挡住，不再重放。
                for (int i = 0; i < 3; i++) WiredTap(0, 300 + i * 170, 300 + i * 170 + 20);
                Eq(NativeGame.Requests.Count, 1, "N07.old-blocked", "旧左键不再触发已迁走的劈棍"); Eq(Processor.Injections.Count, 1, "N07.no-extra", "改键后旧键不进注入");
                Check(Sim.Speech.Any(s => s.Text == "无") || StanceReplay.Trace.Any(t => t.Contains("feedback.left")), "N07.old-other", "旧左键原扫描/方向反馈仍运行");
                // 清空：旧、新都不响应，另一个设备也未变。
                Check(ModBindingCore.ClearGamepadBinding(Heavy).Ok, "N07.clear", "清空劈棍手柄单项");
                for (int i = 0; i < 3; i++) RawTap(EKeys.Gamepad_FaceButton_Bottom, 1000 + i * 40);
                for (int i = 0; i < 3; i++) WiredTap(0, 1300 + i * 170, 1300 + i * 170 + 20);
                Eq(NativeGame.Requests.Count, 1, "N07.cleared-none", "清空后新、旧均无请求"); Eq(Processor.Injections.Count, 1, "N07.cleared-noinject", "清空后核心不调用原生桥");
                // 恢复本设备默认：新键失效，旧键恢复原计数重放。
                Check(ModBindingCore.RestoreGamepadDefaults().Ok, "N07.restore", "恢复手柄默认");
                for (int i = 0; i < 3; i++) RawTap(EKeys.Gamepad_FaceButton_Bottom, 1800 + i * 40);
                Eq(NativeGame.Requests.Count, 1, "N07.new-inactive", "恢复后旧新键 A 不再绑定劈棍");
                GSG.GamePlayer.Stance = Stance.Prop;
                StanceSwitchSpeech.Stop(); PlayerStanceFacts.Stop(); StanceSwitchSpeech.Start(); PlayerStanceFacts.Start();
                for (int i = 0; i < 3; i++) WiredTap(0, 2000 + i * 170, 2000 + i * 170 + 20);
                Eq(NativeGame.Requests.Count, 2, "N07.default-back", "恢复后 DPad 左三连原路径恢复"); Eq(SpeechCount("劈棍"), 2, "N07.speech2", "恢复后新一次成功再读一次");
            }),
            NCase("N08","四动作改绑后真实拒绝不报成功；云保留超时反馈，战斗/锁/页面不抢请求", () => {
                // 劈棍：新键候选到达游戏，但游戏自己的条件拒绝；调用回调 true 不等于成功。
                Prepare(false, ("pad.kb.stance.heavy", "A:Triple"), ("pad.kb.stance.prop", "B:Triple"), ("pad.kb.stance.poke", "Back:Triple"), ("pad.kb.cloud.toggle", "Start:Triple"));
                Install(FourRows());
                NativeGame.GameAllows = false;
                foreach (var c in new[] { ("A", "劈棍"), ("B", "立棍"), ("Back", "戳棍") })
                {
                    CoreTriple(c.Item1, 20, 150);
                }
                Eq(NativeGame.RawOriginalEntries.Count, 3, "N08.stance-denied-entries", "三个新键都只到原模板一次");
                Eq(NativeGame.Requests.Count, 0, "N08.stance-denied-no-request", "游戏原条件拒绝，不发切换事件"); Eq(NativeGame.StanceSuccessEvents, 0, "N08.stance-denied-no-success", "无成功事件");
                Eq(SpeechCount("劈棍") + SpeechCount("立棍") + SpeechCount("戳棍"), 0, "N08.stance-no-false-speech", "失败不念任何成功棍式");
                GSG.GamePlayer.Stance = Stance.Heavy;
                Check(WaitFor(() => Sim.Speech.Count == 0, 100), "N08.stance-still-silent", "没有任何偷跑/迟到成功播报");
                // 云：原模板条件（道具/禁飞/冷却/角色）拒绝；仍是原2.5s边界，测试只缩短时钟等待参数。
                NativeGame.GameAllows = true; NativeGame.CloudAllows = false; CloudMoveGate.WatchTimeoutMs = 100; CloudMoveGate.WatchStepMs = 20;
                CoreTriple("Start", 2000, 150);
                Eq(Processor.Injections.Count, 4, "N08.cloud-attempt", "云新键仍只交原模板判定一次"); Eq(NativeGame.RawCloudEntries.Count, 1, "N08.cloud-template-once", "模板收到一次");
                Eq(NativeGame.CloudRequests, 0, "N08.cloud-denied", "云请求被原条件拒绝"); Eq(NativeGame.CloudSuccessEvents, 0, "N08.cloud-no-success", "无状态翻转");
                Check(WaitFor(() => SpeechCount("没上云") == 1, 1200), "N08.cloud-timeout", "保留既有没上云反馈：" + SpeechTexts());
                Eq(SpeechCount("上云") + SpeechCount("落云"), 0, "N08.no-cloud-false", "失败没念上云/落云");
                // 新键云候选在战斗中被本组共同的前置归属拦住：不注入，不误报。
                NativeGame.CloudAllows = true; CombatGate.IsActive = true; Processor.Injections.Clear();
                Check(!BindingNative.CanRun(Cloud, true, BindingContext.World), "N08.combat-canrun", "战斗中不承诺可招云");
                CoreTriple("Start", 4000, 150);
                Eq(Processor.Injections.Count, 0, "N08.combat-no-inject", "战斗禁止时不进入原生请求"); Eq(NativeGame.CloudRequests, 0, "N08.combat-no-native", "也无原生请求");
                CombatGate.IsActive = false; NavMenu.EnemyLockUsable = true;
                Check(!BindingNative.CanRun(Cloud, true, BindingContext.World), "N08.lock-canrun", "活怪锁被占用时不抢云");
                NavMenu.EnemyLockUsable = false; SettingsMenu.IsOpen = true;
                Check(!BindingNative.CanRun(Cloud, true, BindingContext.Inventory), "N08.page-canrun", "非世界页面不执行"); SettingsMenu.IsOpen = false;
            }),
            NCase("N09","注册反证：资源存在不算注册、缺阶段不算注册、歧义不猜、两阶段只发一次", () => {
                Prepare(false, ("pad.kb.stance.heavy", "A:Triple"));
                BGW_GameDB.Set(FourRows());
                Check(Processor.TryGetInputAction(ActionNameFor(EInputActionType.SwitchWeaponPoseHeavy)) != null, "N09.resource", "测试替身可按实机口径给出缓存资源");
                Check(!BindingNative.CanRun(Heavy, true, BindingContext.World), "N09.unregistered-canrun", "只有资源、没注册不得可用");
                Check(BindingNative.UnavailableReason(Heavy, true, BindingContext.World)?.Contains("已注册", StringComparison.Ordinal) == true, "N09.reason", "给出缺注册原因");
                Check(!BindingNative.TryRun(Heavy, true), "N09.unregistered-run", "不向未注册动作注入"); Eq(Processor.Injections.Count, 0, "N09.unregistered-inject", "无注入");
                Check(Last().Refused && !Last().RequestSent, "N09.refused-stage", "拒绝和请求分离");
                var h = Row(7200, 10, EInputActionType.SwitchWeaponPoseHeavy);
                BGW_GameDB.Set(new[] { h });
                Processor.Register(h.ActionName, ETriggerEvent.Triggered, h.ID); // 处理表有资源/有回调，但阶段不是描述要求的 Started。
                Check(!BindingNative.CanRun(Heavy, true, BindingContext.World), "N09.wrong-phase", "阶段不匹配不视为注册可用"); Eq(Processor.Injections.Count, 0, "N09.wrong-phase-inject", "仍无注入");
                // 同类型两个不同 ActionName 都注册：不猜第一个，明确不可用。
                Prepare(false, ("pad.kb.stance.heavy", "A:Triple"));
                var a = Row(7300, 10, EInputActionType.SwitchWeaponPoseHeavy, "IA_SYNTH_AMBIG_A");
                var b = Row(7301, 10, EInputActionType.SwitchWeaponPoseHeavy, "IA_SYNTH_AMBIG_B");
                Install(new[] { a, b });
                Check(!BindingNative.CanRun(Heavy, true, BindingContext.World), "N09.ambiguous", "两个同类型候选不能盲选"); Eq(Processor.Injections.Count, 0, "N09.ambiguous-inject", "歧义无注入");
                // 同一动作同时有 Started 和 Triggered：只注入一个阶段一次，不照搬三事件。
                Prepare(false, ("pad.kb.stance.heavy", "A:Triple"));
                var s = Row(7400, 10, EInputActionType.SwitchWeaponPoseHeavy);
                var t = Row(7401, 10, EInputActionType.SwitchWeaponPoseHeavy, s.ActionName, ETriggerEvent.Triggered);
                Install(new[] { s, t }, register: false); Processor.Register(s.ActionName, ETriggerEvent.Started, 7400); Processor.Register(t.ActionName, ETriggerEvent.Triggered, 7401);
                GSG.GamePlayer.Stance = Stance.Prop; CoreTriple("A", 20, 150);
                Eq(Processor.Injections.Count, 1, "N09.one-event", "仅一发注入"); Eq(Processor.Injections[0].Trigger, ETriggerEvent.Started, "N09.phase", "取 Started 描述阶段"); Eq(NativeGame.Requests.Count, 1, "N09.one-native", "模板只收到一次");
            }),
            NCase("N10","重复回调/重入同一请求只执行一次，Reset后令牌作废", () => {
                // 一个 Injected 调用导致回调重复：处理器的第二声到旧闸门时被令牌拦下，原模板只进一次。
                Prepare(false, ("pad.kb.stance.heavy", "A:Triple")); Install(FourRows()); Processor.DuplicateCallbackOnce = true; GSG.GamePlayer.Stance = Stance.Prop;
                CoreTriple("A", 20, 150);
                Eq(Processor.Injections.Count, 1, "N10.dup.inject", "只调用处理器一次"); Eq(Processor.CallbackReached.Count, 2, "N10.dup.fake-twice", "替身故意同步回调两声");
                Eq(NativeGame.RawOriginalEntries.Count, 1, "N10.dup.template-once", "原模板仍只执行一次"); Eq(NativeGame.Requests.Count, 1, "N10.dup.request-once", "无第二请求"); Eq(SpeechCount("劈棍"), 1, "N10.dup.speech-once", "只读一次");
                // 在模板执行中重入 TryRun：拒绝，仍只一次。
                Prepare(false, ("pad.kb.stance.heavy", "A:Triple")); Install(FourRows()); GSG.GamePlayer.Stance = Stance.Prop;
                bool reentry = false, nested = true; NativeGame.OnTemplateEnter = () => { if (!reentry) { reentry = true; nested = BindingNative.TryRun(Heavy, true); } };
                CoreTriple("A", 20, 150);
                Check(reentry && !nested, "N10.reentry-refused", "同步重入被拒"); Eq(Processor.Injections.Count, 1, "N10.reentry-inject-once", "没有嵌套第二发"); Eq(NativeGame.Requests.Count, 1, "N10.reentry-request", "原模板仍一次");
                NativeGame.OnTemplateEnter = null;
                // Reset 清除本轮可观测状态与注入口令；之后还能正常开始下一轮，不被旧调用卡死。
                Check(BindingNative.CanRun(Heavy, true, BindingContext.World), "N10.before-reset", "复位前：新键+已注册可用");
                BindingNative.Reset();
                Check(BindingNative.LastAttempt == null, "N10.reset-clears-attempt", "复位清除上一轮证据，避免旧回调借新轮");
                Check(BindingNative.CanRun(Heavy, true, BindingContext.World), "N10.after-reset", "复位后可重新开始，不被旧调用卡死");
            }),
            NCase("N11","换角色：每次从当前角色重查，旧角色动作名不复用；新角色未注册则拒绝", () => {
                Prepare(false, ("pad.kb.stance.heavy", "A:Triple")); Install(FourRows(role: 10, idBase: 7500)); GSG.GamePlayer.Stance = Stance.Prop;
                CoreTriple("A", 20, 150);
                Eq(Processor.Injections.Count, 1, "N11.old-inject", "角色10一次"); string oldName = Processor.Injections[0].Action; Eq(oldName, "IA_SYNTH_10_SwitchWeaponPoseHeavy", "N11.old-name", "来自角色10行");
                var oldPawn = WkUtils.ControlledPawn; if (oldPawn != null) oldPawn.IsDestroyed = true;
                var p20 = new BGUCharacterCS { Name = "role20", ResId = 20 }; WkUtils.ControlledPawn = p20; var ev20 = new BUS_GSEventCollection(); BUS_EventCollectionCS.ByActor[p20] = ev20; Sim.UnitEvents = ev20;
                GSG.GamePlayer.Stance = Stance.Prop;
                StanceSwitchSpeech.Stop(); PlayerStanceFacts.Stop(); StanceSwitchSpeech.Start(); PlayerStanceFacts.Start();
                Install(FourRows(role: 20, idBase: 7600));
                CoreTriple("A", 3020, 150);
                Eq(Processor.Injections.Count, 2, "N11.new-inject", "角色20再一发"); string newName = Processor.Injections[1].Action;
                Check(newName == "IA_SYNTH_20_SwitchWeaponPoseHeavy" && newName != oldName, "N11.no-reuse", "新注入使用角色20当前行，不复用角色10：" + newName);
                Eq(NativeGame.Requests.Count, 2, "N11.two-requests", "两角色各一次"); Eq(SpeechCount("劈棍"), 2, "N11.two-speech", "两角色各实际成功播一次");
                var p30 = new BGUCharacterCS { Name = "role30", ResId = 30 }; p20.IsDestroyed = true; WkUtils.ControlledPawn = p30; var ev30 = new BUS_GSEventCollection(); BUS_EventCollectionCS.ByActor[p30] = ev30; Sim.UnitEvents = ev30;
                StanceSwitchSpeech.Stop(); PlayerStanceFacts.Stop(); StanceSwitchSpeech.Start(); PlayerStanceFacts.Start();
                BGW_GameDB.Set(new[] { Row(7700, 30, EInputActionType.SwitchWeaponPoseHeavy) }); // 当前角色有描述资源/行，但处理器没注册。
                CoreTriple("A", 6020, 150);
                Eq(Processor.Injections.Count, 2, "N11.unregistered-no-inject", "角色30无注册，不复用旧角色旧请求"); Check(Last().Refused, "N11.unregistered-refused", "明确拒绝");
                Eq(NativeGame.Requests.Count, 2, "N11.no-old-role-hit", "旧角色模板未再被调用");
            }),
            NCase("N12","重载/手动默认/损坏：实际有效值决定路径，配置不改对方设备", () => {
                Prepare(false, ("pad.kb.stance.heavy", "A:Triple"), ("pad.kb.stance.prop", ""), ("pad.kb.stance.poke", "not-a-binding")); Install(FourRows());
                Check(!BindingNative.UsesOriginalGesture(Heavy), "N12.explicit-rebound", "显式换键");
                Check(!BindingNative.UsesOriginalGesture(Prop), "N12.cleared", "明确清空不是默认");
                Check(!BindingNative.UsesOriginalGesture(Poke), "N12.corrupt", "损坏不猜手势"); Check(ModBindingCore.GetLabel(Poke, true) == null, "N12.corrupt-label", "损坏显示未绑定");
                ModBindingCore.Reload();
                Check(!BindingNative.UsesOriginalGesture(Heavy) && !BindingNative.UsesOriginalGesture(Prop) && !BindingNative.UsesOriginalGesture(Poke), "N12.reload-keeps-states", "同一存储 Reload 后状态保持");
                Check(ModBindingCore.SetGamepadBinding(Heavy, NP("Left", BindingGesture.Triple)).Ok, "N12.manual-same", "手动明确写回默认"); Check(BindingNative.UsesOriginalGesture(Heavy), "N12.manual-original", "手动同值与默认同路");
                Check(ModBindingCore.RestoreGamepadDefaults().Ok, "N12.restore", "恢复默认"); Check(BindingNative.UsesOriginalGesture(Heavy) && BindingNative.UsesOriginalGesture(Prop) && BindingNative.UsesOriginalGesture(Poke) && BindingNative.UsesOriginalGesture(Cloud), "N12.restored-all", "恢复后四动作都回原手势");
                Check(ModBindingCore.ClearGamepadBinding(Cloud).Ok, "N12.clear-cloud", "清云"); Check(!BindingNative.UsesOriginalGesture(Cloud), "N12.cloud-cleared", "云清空");
                Eq(ModBindingCore.GetLabel(Cloud, false), null, "N12.keyboard-unaffected", "清手柄不动键盘；该四个本无键盘条目，查询无错");
            }),
        };
        // 只有实际镜像才能证明走了 XInputPoller 的公共入口；主副本只跑前12个核心/闸门回放。
        if (DetectWiring())
        {
            list.Add(NCase("N13","真实 XInputPoller 入口：冷启动直接 A 三连→原闸放行→成功；旧 DPAD 与恢复默认再验", () => {
                Prepare(true, ("pad.kb.stance.heavy", "A:Triple")); Install(FourRows()); GSG.GamePlayer.Stance = Stance.Prop;
                Check(BindingInput.Modal == false, "N13.no-modal", "无页面阻塞");
                for (int i = 0; i < 3; i++) RawTap(EKeys.Gamepad_FaceButton_Bottom, 100 + i * 40);
                Eq(Processor.Injections.Count, 1, "N13.real-inject", "真实 XInputPoller→BindingInput→ModBindingCore→BindingNative 一次"); Eq(NativeGame.Requests.Count, 1, "N13.real-native", "原模板一次"); Eq(SpeechCount("劈棍"), 1, "N13.real-speech", "真实成功事件后读劈棍一次");
                Eq(NativeGame.RawOriginalEntries.Count, 1, "N13.real-entry-once", "旧 Dpad 计数未参与，只有注入到达模板");
                for (int i = 0; i < 3; i++) WiredTap(0, 300 + i * 170, 300 + i * 170 + 20);
                Eq(NativeGame.Requests.Count, 1, "N13.old-dpad-blocked", "旧左键不再触发改走的劈棍");
                Check(StanceReplay.Trace.Any(t => t.Contains("feedback.left", StringComparison.Ordinal)), "N13.old-scan-kept", "旧左键普通扫描/方向反馈还在");
                Check(ModBindingCore.ClearGamepadBinding(Heavy).Ok, "N13.clear", "清空");
                for (int i = 0; i < 3; i++) RawTap(EKeys.Gamepad_FaceButton_Bottom, 1000 + i * 40);
                for (int i = 0; i < 3; i++) WiredTap(0, 1300 + i * 170, 1300 + i * 170 + 20);
                Eq(NativeGame.Requests.Count, 1, "N13.clear-silent", "清空新、旧都不响应"); Eq(Processor.Injections.Count, 1, "N13.clear-no-new", "清空核心不再进原生桥");
                Check(ModBindingCore.RestoreGamepadDefaults().Ok, "N13.restore", "恢复默认"); GSG.GamePlayer.Stance = Stance.Prop;
                StanceSwitchSpeech.Stop(); PlayerStanceFacts.Stop(); StanceSwitchSpeech.Start(); PlayerStanceFacts.Start();
                for (int i = 0; i < 3; i++) WiredTap(0, 2000 + i * 170, 2000 + i * 170 + 20);
                Eq(NativeGame.Requests.Count, 2, "N13.restored-dpad", "恢复后旧三连原路径恢复"); Eq(SpeechCount("劈棍"), 2, "N13.restored-speech", "恢复成功后读一次");
                Eq(Processor.Injections.Count, 1, "N13.restored-no-inject", "恢复默认不重复注入");
            }, mirrorOnly: true));
            list.Add(NCase("N14","真实 XInputPoller 入口：云改到 Start 三连，成功上云，旧下键仍普通扫描且不吞下一次", () => {
                Prepare(true, ("pad.kb.cloud.toggle", "Start:Triple")); Install(FourRows()); CloudMoveGate.Clock = () => StanceReplay.NowMs;
                for (int i = 0; i < 3; i++) RawTap(EKeys.Gamepad_Special_Right, 100 + i * 40);
                Eq(Processor.Injections.Count, 1, "N14.real-inject", "真实入口云三连一次"); Eq(NativeGame.CloudRequests, 1, "N14.real-cloud", "原云模板一次");
                Check(WaitFor(() => SpeechCount("上云") == 1, 1000), "N14.real-speech", "状态真翻转才上云：" + SpeechTexts());
                Check(NativeGame.CloudOn, "N14.state", "假游戏云状态由原模板翻为在云");
                // 改绑后的物理下键只作原普通操作：短按一次应扫怪，不能被改键注入遗留的跳扫标记吞掉。
                long before = A11yLog.Infos.LongCount(x => x.Contains("[EnvScan] 怪物扫描触发", StringComparison.Ordinal));
                RawKeyDown(EKeys.Gamepad_DPad_Down, 500); HitCloudEntry(7103); RawKeyUp(EKeys.Gamepad_DPad_Down, 520);
                long after = A11yLog.Infos.LongCount(x => x.Contains("[EnvScan] 怪物扫描触发", StringComparison.Ordinal));
                Eq(after, before + 1, "N14.scan-not-swallowed", "下一次普通下键扫描照常触发"); Eq(NativeGame.CloudRequests, 1, "N14.old-down-not-cloud", "旧下键未被当作招云");
                Eq(NativeGame.RawCloudEntries.Count, 1, "N14.old-down-blocked", "旧下键原生回调被新归属挡住，不重复请求/反馈");
                // 再按一次普通下键也应立即扫描，不逐步变回旧三连。
                RawKeyDown(EKeys.Gamepad_DPad_Down, 700); HitCloudEntry(7103); RawKeyUp(EKeys.Gamepad_DPad_Down, 720);
                Eq(A11yLog.Infos.LongCount(x => x.Contains("[EnvScan] 怪物扫描触发", StringComparison.Ordinal)), after + 1, "N14.repeat-old-scan", "连续的旧下键每次仍只是普通扫描");
                RawKeyDown(EKeys.Gamepad_DPad_Down, 900); HitCloudEntry(7103); RawKeyUp(EKeys.Gamepad_DPad_Down, 920);
                Eq(A11yLog.Infos.LongCount(x => x.Contains("[EnvScan] 怪物扫描触发", StringComparison.Ordinal)), after + 2, "N14.third-old-scan", "旧下键第三下仍不凑改走的三连");
                Eq(NativeGame.CloudRequests, 1, "N14.old-triple-no-cloud", "旧下键连按多次也不得再招云");
                Eq(NativeGame.RawCloudEntries.Count, 1, "N14.old-triple-blocked-entry", "旧下键的原生回调始终被新归属挡住");
            }, mirrorOnly: true));
            list.Add(NCase("N15","真实输入入口恢复默认后云下键三连仍有效；新键不再抢占", () => {
                Prepare(true, ("pad.kb.cloud.toggle", "Start:Triple")); Install(FourRows());
                Check(ModBindingCore.RestoreGamepadDefaults().Ok, "N15.restore", "恢复默认"); Check(BindingNative.UsesOriginalGesture(Cloud), "N15.original", "恢复后为原手势");
                CloudMoveGate.Clock = () => StanceReplay.NowMs;
                for (int i = 0; i < 3; i++) RawTap(EKeys.Gamepad_Special_Right, 100 + i * 40);
                Eq(Processor.Injections.Count, 0, "N15.new-inactive", "恢复后 Start 不再触发改键");
                for (int i = 0; i < 3; i++) { RawKeyDown(EKeys.Gamepad_DPad_Down, 500 + i * 170); HitCloudEntry(7103); RawKeyUp(EKeys.Gamepad_DPad_Down, 520 + i * 170); }
                Eq(NativeGame.CloudRequests, 1, "N15.default-cloud-back", "恢复默认后下键三连由旧闸门放行"); Check(WaitFor(() => SpeechCount("上云") == 1, 1000), "N15.speech", "恢复默认上云反馈照旧：" + SpeechTexts());
            }, mirrorOnly: true));
        }
        AddJointCases(list);
        return list;
    }
}
