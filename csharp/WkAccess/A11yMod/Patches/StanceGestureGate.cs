using System.Reflection;
using b1.Plugins.GSInput;
using HarmonyLib;
using WkAccess.A11y;
using WkAccess.A11yMod.Features.Control;
using ETriggerEvent = UnrealEngine.Plugins.EnhancedInput.ETriggerEvent;

namespace WkAccess.A11yMod.Patches;

/// <summary>
/// 第 42 项的原生棍式动作闸门与运行接线。
///
/// <para><b>拦在哪里（来自本副本随附游戏程序集的反编译，不是猜类名）</b>：
/// <c>b1.BUIASwitchWeaponPoseHeavy / Prop / Poke</c> 都继承
/// <c>b1.BUIASwitchWeaponPoseBase</c>，基类 override 了
/// <c>OnTriggerInputAction(int,ETriggerEvent,ref FInputActionValue,GSPredictionKey)</c>；
/// 三个子类没有各自 override。它先过游戏自己的“可接收战斗输入 / 按动作类型允许 / 控制器 /
/// 变身标签 / 棍式已解锁”检查，成功才发 <c>Evt_SwitchWeaponPoseByType</c> 请求。
/// 本闸门只抑制来自已识别的左/上/右十字键按住的那几次原生调用。</para>
///
/// <para><b>为什么不直接发事件</b>：第三下有效短按的松开沿重放的是本次按下沿捕获的
/// 同一个原生动作调用（原实例、原 InputActionID、ETriggerEvent、FInputActionValue）；
/// 游戏的输入限制、天赋限制和全部原逻辑仍由游戏自己执行。闸门从不调用
/// <c>Evt_SwitchWeaponPoseByType</c>，不写棍式，不模拟全局键盘。请求是否成功只由
/// <see cref="WkAccess.BM.Battle.PlayerStanceFacts"/> 监听 Success 后决定。</para>
///
/// <para><b>为何等到松开沿</b>：原生动作通常在按下沿就回调。短按与否只有松开时才能确定；
/// 所以按住期间先只记账并拦下，第三次有效短按松开才重放一次。前两次从不重放。
/// 若这版游戏在松开沿才发原生动作，则第三次请求由尾部的一次放行给游戏原逻辑（同一规则）。</para>
///
/// <para><b>来源边界</b>：只有 <see cref="XInputPoller"/> 接到游戏手柄十字键左/上/右的
/// KeyDown 才把对应 bit 记在 <c>_heldMask</c>；键盘 Z/X/C 在输入层就走另一条
/// <see cref="NoteNonGamepadKey"/>，不会被当作这三个手柄键。回调时还要求原始键序列与游戏
/// 的“最近输入设备”都仍指向手柄；因此键盘/其他设备单独触发完全走原路径。
/// 若其他设备与这三个十字键同时按住并人工注入同一原生动作，回调本身不带来源键，二者无法区分；
/// 此并发边界留实机确认（不声称已实机证实）。</para>
///
/// <para>无轮询、无定时器、无任务、无订阅、无音频。只在已有输入事件的沿上动；时间只用来
/// 量释放间隔（运行层从 <see cref="MonotonicClock.Now"/> 取一次）。锁和字段都在游戏线程读写。</para>
/// </summary>
internal static class StanceGestureGate
{
    const string TargetTypeName = "b1.BUIASwitchWeaponPoseBase";
    const string TargetMethodName = "OnTriggerInputAction";
    /// <summary>原生相同动作的迟到重复/松开沿尾部的极短归类窗，不是三连窗口；不触发任何动作。</summary>
    const long NativeTailMs = 80;

    static readonly StanceGesturePolicy Policy = new();
    static Harmony? _harmony;
    static MethodInfo? _targetMethod;
    static bool _active;
    static int _heldMask;
    static bool _lastKeyWasGamepad;
    static Captured? _captured;
    static StanceDirection? _tailDirection;
    static long _tailAtMs;
    static bool _tailMayRunOriginal;
    static int _replayDepth;
    static bool _warned;

    /// <summary>测试可替换时钟；生产恒为单调进程时钟。只在按下/松开/原生尾部归类时读。</summary>
    internal static Func<long> Clock = () => MonotonicClock.Now;

    internal static StanceGesturePolicy Ledger => Policy;
    internal static bool Active => _active;

    sealed class Captured
    {
        internal object Instance = null!;
        internal int ActionId;
        internal ETriggerEvent TriggerEvent;
        internal FInputActionValue Value = null!;
    }

    /// <summary>公共初始化镜像在 PatchAll 之后调用。失败只记日志，游戏原逻辑照常。</summary>
    internal static void Apply(Harmony harmony)
    {
        Stop();
        try
        {
            var type = AccessTools.TypeByName(TargetTypeName);
            if (type == null) { Warn("[棍式闸门] 找不到 b1.BUIASwitchWeaponPoseBase，原生三连闸门未启用（游戏原逻辑照旧）"); return; }
            var target = AccessTools.Method(type, TargetMethodName);
            if (target == null) { Warn($"[棍式闸门] 找不到 {TargetTypeName}.{TargetMethodName}，原生三连闸门未启用"); return; }
            var prefix = AccessTools.Method(typeof(StanceGestureGate), nameof(Prefix));
            if (prefix == null) { Warn("[棍式闸门] 找不到自身 Prefix，原生三连闸门未启用"); return; }
            harmony.Patch(target, prefix: new HarmonyMethod(prefix));
            _harmony = harmony;
            _targetMethod = target;
            _active = true;
            _warned = false;
            _lastKeyWasGamepad = true;
            A11yLog.Info("[棍式闸门] 已挂载 BUIASwitchWeaponPoseBase.OnTriggerInputAction：三方向 DPad 短按满三次松开才重放一次原生请求");
            // 失焦：借游戏自己处理应用激活变化的回调做 postfix，不读真实焦点接口、不加轮询。
            try
            {
                var receiver = AccessTools.TypeByName("b1.UInputActionEventReceiver");
                var activation = receiver == null ? null : AccessTools.Method(receiver, "PostApplicationActivationChanged_Implementation");
                var after = AccessTools.Method(typeof(StanceGestureGate), nameof(AfterApplicationActivationChanged));
                if (activation != null && after != null)
                {
                    harmony.Patch(activation, postfix: new HarmonyMethod(after));
                    A11yLog.Info("[棍式闸门] 已挂应用激活失焦收尾：失焦即清半截手势");
                }
                else A11yLog.Warning("[棍式闸门] 未找到应用激活回调，失焦只由既有陈旧清账兜底");
            }
            catch (Exception ex)
            {
                A11yLog.Warning($"[棍式闸门] 失焦清账挂载失败（手势主闸门仍已启用）: {ex.GetType().Name}: {ex.Message}");
            }
        }
        catch (Exception ex)
        {
            _active = false; _harmony = null; _targetMethod = null;
            Warn($"[棍式闸门] 挂载异常（未启用，游戏原逻辑照旧）: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>ModMain.DeInit：作废半截手势、捕获的原生调用和尾部放行；Harmony 本体由 ModMain 统一摘。</summary>
    internal static void Stop()
    {
        _active = false;
        _harmony = null;
        _targetMethod = null;
        _heldMask = 0;
        _captured = null;
        _tailDirection = null;
        _tailMayRunOriginal = false;
        _replayDepth = 0;
        Policy.Cancel();
        try { BindingNative.Reset(); } catch { }
    }

    // ── 以下 Note* 只由完整接线镜像的 XInputPoller 在已有按键事件沿上调用 ──

    internal static void NoteDirectionDown(StanceDirection direction, bool eligible)
    {
        if (!_active) return;
        long now = SafeNow();
        _heldMask |= 1 << (int)direction;
        _lastKeyWasGamepad = true;
        _captured = null;
        _tailDirection = null;
        _tailMayRunOriginal = false;
        // 有效绑定已经改走别处（或清空）时，旧方向键仍须被下方 Prefix 拦住原生动作，
        // 但绝不能继续累计旧三连、在第三下重放。有效绑定仍是原生默认时原路径一字不改。
        if (UsesOriginal(direction)) Policy.Down(direction, now, eligible);
        else Policy.Cancel();
    }

    internal static void NoteDirectionUp(StanceDirection direction, bool shortPress, bool eligible, bool teleportRequested)
    {
        if (!_active) return;
        long now = SafeNow();
        _heldMask &= ~(1 << (int)direction);
        _lastKeyWasGamepad = true;
        bool hadCapture = _captured != null;
        bool original = UsesOriginal(direction);
        var outcome = original ? Policy.Up(direction, now, shortPress, eligible, teleportRequested) : StanceGestureOutcome.None;
        if (!original) Policy.Cancel();
        if (outcome == StanceGestureOutcome.Request)
        {
            if (_captured != null)
            {
                ReplayCaptured();
            }
            else
            {
                // 该版本若把原生动作放到 Completed/松开沿：给接下来的同一次调用放行一次，仍是游戏原逻辑。
            }
            A11yLog.Info($"[棍式闸门] {direction} 第三次有效短按松开：请求目标={StanceName(direction)}，"
                         + (hadCapture ? "重放本次捕获的原生调用一次" : "等待本次松开沿原生调用放行一次")
                         + "（是否切换成功只看 Success 事件）");
        }

        _captured = null;
        _tailDirection = direction;
        _tailAtMs = now;
        _tailMayRunOriginal = outcome == StanceGestureOutcome.Request && !hadCapture;
    }

    /// <summary>既有组合闸门成立时清手势，但仍保留已按住的来源 bit 供原生回调拦截。</summary>
    internal static void NoteChordBlocked()
    {
        if (!_active) return;
        _captured = null;
        _tailDirection = null;
        _tailMayRunOriginal = false;
        Policy.Cancel();
    }

    /// <summary>另外的手柄键（非左/上/右）参与了这一拍：清手势，不冒充这三个来源。</summary>
    internal static void NoteOtherGamepadKey()
    {
        if (!_active) return;
        _lastKeyWasGamepad = true;
        _captured = null;
        _tailDirection = null;
        _tailMayRunOriginal = false;
        Policy.Cancel();
    }

    /// <summary>原始键事件是键盘/鼠标等非手柄键：清手势；并发触发的原生回调按非 DPad 来源放行。</summary>
    internal static void NoteNonGamepadKey()
    {
        if (!_active) return;
        _lastKeyWasGamepad = false;
        _captured = null;
        _tailDirection = null;
        _tailMayRunOriginal = false;
        Policy.Cancel();
    }

    /// <summary>失焦陈旧清账 / 设备变化 / 换图 / 停止等统一入口：半截全丢。</summary>
    internal static void Cancel(string reason)
    {
        if (!_active) return;
        _heldMask = 0;
        _captured = null;
        _tailDirection = null;
        _tailMayRunOriginal = false;
        Policy.Cancel();
        A11yLog.Debug($"[棍式闸门] 手势清账（{reason}）");
    }

    /// <summary>
    /// 游戏自己的 <c>UInputActionEventReceiver.PostApplicationActivationChanged_Implementation</c>
    /// postfix（只在完整镜像用真实 Harmony 挂上）。失焦就清按压/计数/捕获/尾调；恢复激活不动任何账。
    /// </summary>
    internal static void AfterApplicationActivationChanged(bool __0)
    {
        if (__0) return;
        try { Cancel("失焦（应用激活变化）"); } catch { }
        BindingInput.Reset();
    }

    // ── Harmony 前缀：只处理已确认来自相应 DPad 按住的调用；其他来源原样放行 ──

    static bool Prefix(object __instance, int __0, ETriggerEvent __1, ref FInputActionValue __2, ref bool __result)
    {
        if (BindingInput.Loading) return true;
        try
        {
            if (_replayDepth > 0) return true;
            if (!_active || __instance == null || !TryDirection(__instance, out var direction)) return true;
            // 改绑新键由本组 BindingNative 经真实注册处理器送入同一个原生模板。
            // 本次同步令牌只放行第一次到达，不触碰旧 DPad 的计数、捕获与尾部窗口。
            if (BindingNative.IsInjectedCallback(NativeActionType(direction), out bool allowInjected))
            {
                if (!allowInjected) __result = false;
                return allowInjected;
            }
            if (!LooksLikeGamepadSource()) return true;

            int bit = 1 << (int)direction;
            if ((_heldMask & bit) != 0)
            {
                // 该 DPad 仍按着：只截获这一次原生请求。按住期间先只留本次调用用于三连第三下松开时重放；
                // 第一/二下与长按/组合/菜单/双传确认全部不重放。重复的原生回调不能篡改/重复捕获。
                if (_captured == null && Policy.Pending == direction)
                    _captured = new Captured { Instance = __instance, ActionId = __0, TriggerEvent = __1, Value = __2 };
                __result = false;
                return false;
            }

            if (_tailDirection.HasValue && _tailDirection.Value == direction)
            {
                long elapsed = SafeNow() - _tailAtMs;
                if (elapsed >= 0 && elapsed <= NativeTailMs)
                {
                    bool run = _tailMayRunOriginal;
                    _tailMayRunOriginal = false;
                    // 同一松开沿可能重复回调。只消耗放行资格，保留方向到窗口结束或下一次按下。
                    if (run) return true;      // 第三下松开沿才来的原生调用：原逻辑恰好这一次
                    __result = false;
                    return false;              // 前两下/长按/重复回调：不偷跑
                }
                _tailDirection = null;
                _tailMayRunOriginal = false;
            }
            return true;
        }
        catch (Exception ex)
        {
            // 闸门自身出错不能把正常键盘/其他设备卡死；放行游戏原逻辑，保留首次证据。
            if (!_warned) { _warned = true; try { A11yLog.Warning($"[棍式闸门] 前缀异常，本次放行原逻辑: {ex.GetType().Name}: {ex.Message}"); } catch { } }
            return true;
        }
    }

    static void ReplayCaptured()
    {
        var call = _captured;
        var target = _targetMethod;
        _captured = null;
        if (call == null || target == null) return;
        _replayDepth++;
        try
        {
            // 原方法是实例 protected override，MethodInfo.Invoke 会走真实 override；重新进入本 Prefix 时
            // _replayDepth>0 直接放行。参数就是按下沿捕获的同一份，不伪造输入或全局键。
            target.Invoke(call.Instance, new object?[] { call.ActionId, call.TriggerEvent, call.Value, null });
        }
        catch (TargetInvocationException ex)
        {
            Warn($"[棍式闸门] 重放原生动作时游戏逻辑抛异常（未当成功）: {ex.InnerException?.GetType().Name}: {ex.InnerException?.Message}");
        }
        catch (Exception ex)
        {
            Warn($"[棍式闸门] 重放原生动作失败（未当成功）: {ex.GetType().Name}: {ex.Message}");
        }
        finally { _replayDepth--; }
    }

    static bool TryDirection(object instance, out StanceDirection direction)
    {
        switch (instance.GetType().FullName)
        {
            case "b1.BUIASwitchWeaponPoseHeavy": direction = StanceDirection.Left; return true;
            case "b1.BUIASwitchWeaponPoseProp": direction = StanceDirection.Up; return true;
            case "b1.BUIASwitchWeaponPosePoke": direction = StanceDirection.Right; return true;
            default: direction = default; return false;
        }
    }

    static EInputActionType NativeActionType(StanceDirection direction) => direction switch
    {
        StanceDirection.Left => EInputActionType.SwitchWeaponPoseHeavy,
        StanceDirection.Up => EInputActionType.SwitchWeaponPoseProp,
        StanceDirection.Right => EInputActionType.SwitchWeaponPosePoke,
        _ => default,
    };

    static bool UsesOriginal(StanceDirection direction)
    {
        string id = direction switch
        {
            StanceDirection.Left => "kb.stance.heavy",
            StanceDirection.Up => "kb.stance.prop",
            StanceDirection.Right => "kb.stance.poke",
            _ => "",
        };
        try { return BindingNative.UsesOriginalGesture(id); } catch { return false; }
    }

    static string StanceName(StanceDirection direction) => direction switch
    {
        StanceDirection.Left => "劈棍",
        StanceDirection.Up => "立棍",
        StanceDirection.Right => "戳棍",
        _ => "?",
    };

    static long SafeNow()
    {
        try { return Clock(); } catch { return long.MinValue / 4; }
    }

    static bool LooksLikeGamepadSource()
    {
        if (!_lastKeyWasGamepad) return false;
        try { return BGW_EnhancedInputMgrV2.GetCurrentInputType() == EGSInputType.Gamepad; }
        catch { return true; }   // 与云闸门同口径：设备属性异常时宁可护住已识别 DPad，不误伤键盘
    }

    static void Warn(string line)
    {
        try { A11yLog.Warning(line); } catch { }
    }
}
