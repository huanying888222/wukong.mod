using System.Collections;
using System.Reflection;
using UnrealEngine.Runtime;
using UnrealEngine.Plugins.EnhancedInput;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.BM;
using WkAccess.BM.Battle;
using WkAccess.BM.Navigation;
using WkAccess.A11yMod.Patches;
using FInputActionValue = b1.FInputActionValue;
using FInputActionInstance = b1.FInputActionInstance;
using RuntimeVector = UnrealEngine.Runtime.FVector;

namespace WkAccess.A11yMod;

/// <summary>
/// AD659 第六批学生 5：四个原本由 DPad 三连调用的原生动作。
/// 只接收学生 4 已判好的一个动作候选；重新从当前角色与游戏注册表找目标，不缓存动作、角色、
/// 处理器或历史 InputAction。通过真实的 FInputActionProcessor 回调交给原游戏模板，因此天赋、
/// 武器、角色、道具、战斗、禁飞等条件仍由 <c>BUIASwitchWeaponPoseBase</c> /
/// <c>BUIAToggleCloudMove</c> 自己判断。这里不调用事件、不写棍式、不写云状态、不预报成功。
/// </summary>
internal static class BindingNative
{
    const string Heavy = "kb.stance.heavy";
    const string Prop = "kb.stance.prop";
    const string Poke = "kb.stance.poke";
    const string Cloud = "kb.cloud.toggle";
    const BindingContext World = BindingContext.World;

    static readonly object Gate = new();
    static readonly PropertyInfo? InstanceMap = typeof(FInputActionProcessor).GetProperty(
        "InputActionMap", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly PropertyInfo? CallbackMap = typeof(FInputActionInstance).GetProperty(
        "TriggerCallbackDic", BindingFlags.Instance | BindingFlags.NonPublic);

    sealed class Target
    {
        internal string Id = "";
        internal EInputActionType ActionType;
        internal bool Cloud;
        internal ModPadBinding? Default;
    }

    sealed class Candidate
    {
        internal string ActionName = "";
        internal ETriggerEvent Trigger;
        internal int DescriptorId;
        internal FInputActionProcessor Processor = null!;
    }

    sealed class Pending
    {
        internal Target Target = null!;
        internal string ActionName = "";
        internal ETriggerEvent Trigger;
        internal bool Entered;
    }

    /// <summary>单次尝试的只读证据；返回 true 只表示已送进真实注册回调，不表示游戏动作成功。</summary>
    internal sealed class Attempt
    {
        internal string ActionId { get; set; } = "";
        internal string ActionName { get; set; } = "";
        internal string Trigger { get; set; } = "";
        internal int DescriptorId { get; set; }
        internal bool RequestSent { get; set; }
        internal bool CallbackReached { get; set; }
        internal bool Refused { get; set; }
        internal string Reason { get; set; } = "";
    }

    static Pending? _pending;
    static bool _injecting;
    static long _generation;
    static Attempt? _lastAttempt;

    static readonly Target[] Targets =
    {
        new() { Id = Heavy, ActionType = EInputActionType.SwitchWeaponPoseHeavy, Default = ModPadBinding.Create("Left", null, BindingGesture.Triple) },
        new() { Id = Prop, ActionType = EInputActionType.SwitchWeaponPoseProp, Default = ModPadBinding.Create("Up", null, BindingGesture.Triple) },
        new() { Id = Poke, ActionType = EInputActionType.SwitchWeaponPosePoke, Default = ModPadBinding.Create("Right", null, BindingGesture.Triple) },
        new() { Id = Cloud, ActionType = EInputActionType.ToggleCloudMove, Cloud = true, Default = ModPadBinding.Create("Down", null, BindingGesture.Triple) },
    };

    /// <summary>最近一次 TryRun 的分阶段结果。只有同步调用本次产生，不保存输入值或角色对象。</summary>
    internal static Attempt? LastAttempt
    {
        get { lock (Gate) return _lastAttempt; }
    }

    /// <summary>
    /// 仅当有效手柄绑定正好仍是该动作的原生默认三连时为真。比较的是核心从当前生效配置算出的
    /// 显示串（控制、修饰、手势都在内），不是文件里的原始值：显式改回默认与恢复默认同样为真，
    /// 清空、损坏、换键或仅换手势为假。键盘原生 Z/X/C、G 不受这四个手柄 ID 影响。
    /// </summary>
    internal static bool UsesOriginalGesture(string id)
    {
        var target = Find(id);
        if (target?.Default == null) return false;
        try
        {
            string? effective = ModBindingCore.GetLabel(id, true);
            return effective != null && string.Equals(effective, target.Default.Describe(), StringComparison.Ordinal);
        }
        catch { return false; }
    }

    /// <summary>给编辑器/诊断的明确不可用原因；null 表示此条件可交给原生动作，并不保证游戏会成功。</summary>
    internal static string? UnavailableReason(string id, bool pad, BindingContext context)
        => TryPrepare(id, pad, context, out _, out var why) ? null : why;

    /// <summary>先查生效绑定、场景、旧闸门和当前角色注册；不发送输入，不检查天赋/冷却等真实结果。</summary>
    internal static bool CanRun(string id, bool pad, BindingContext context)
    {
        try
        {
            if (TryPrepare(id, pad, context, out _, out var reason)) return true;
            lock (Gate)
                if (!_injecting) _lastAttempt = new Attempt { ActionId = id, Refused = true, Reason = reason };
            return false;
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[原生改键] 检查条件异常，不承诺可用：{ex.GetType().Name}");
            return false;
        }
    }

    /// <summary>
    /// 由学生 4 在已判成一次合法三连后调用。每次重新查当前角色、动作类型、阶段与注册表；
    /// 只向注册的处理器注入描述的阶段一次。过时/缺注册/重入/仍为默认或已清空均不发送。
    /// true 仅表示本次已送进真实原生回调，成功必须另看游戏切换成功/云状态与既有读屏。
    /// </summary>
    internal static bool TryRun(string id, bool pad)
    {
        Attempt attempt = new() { ActionId = id ?? "" };
        if (!TryPrepare(id, pad, World, out var target, out var candidate, out var why))
        {
            attempt.Refused = true; attempt.Reason = why;
            lock (Gate) _lastAttempt = attempt;
            A11yLog.Info($"[原生改键] {id ?? "(null)"} 未发起：{why}");
            return false;
        }

        Pending pending = new() { Target = target, ActionName = candidate.ActionName, Trigger = candidate.Trigger };
        attempt.ActionName = candidate.ActionName;
        attempt.Trigger = candidate.Trigger.ToString();
        attempt.DescriptorId = candidate.DescriptorId;
        long generation;
        lock (Gate)
        {
            if (_injecting)
            {
                attempt.Refused = true; attempt.Reason = "已有原生请求正在同步执行，拒绝重入";
                _lastAttempt = attempt;
                A11yLog.Info("[原生改键] 已在同步注入中，忽略重入，不派发第二次。");
                return false;
            }
            generation = ++_generation;
            _pending = pending;
            _injecting = true;
            attempt.RequestSent = true;
            _lastAttempt = attempt;
        }

        try
        {
            A11yLog.Info($"[原生改键] {id} 发起一次原生请求：{candidate.ActionName}/{candidate.Trigger}/desc#{candidate.DescriptorId}（不报告成功）");
            var pressed = new FInputActionValue(EInputActionValueType.Boolean, new RuntimeVector(1, 0, 0));
            var value = candidate.Trigger == ETriggerEvent.Completed ? FInputActionValue.CompletedValue : pressed;
            candidate.Processor.InjectInputTriggerEvent(candidate.ActionName, candidate.Trigger, value);
            bool entered;
            lock (Gate) entered = pending.Entered && _pending == pending;
            attempt.CallbackReached = entered;
            attempt.Reason = entered ? "" : "已调用注入入口，但本次未到达目标原生回调";
            A11yLog.Info(entered
                ? $"[原生改键] {id} 已到达原生动作入口；是否真正切换/招云由游戏结果事件决定。"
                : $"[原生改键] {id} 的注入没有到达原生动作入口，不报成功、不再试第二下。");
            return entered;
        }
        catch (Exception ex)
        {
            attempt.Reason = "原生派发异常：" + ex.GetType().Name;
            A11yLog.Warning($"[原生改键] {id} 原生派发异常，不当成功、不再试第二下：{ex.GetType().Name}");
            return false;
        }
        finally
        {
            lock (Gate)
            {
                if (_pending == pending) _pending = null;
                if (generation == _generation) _injecting = false;
                _lastAttempt = attempt;
            }
        }
    }

    /// <summary>失焦、断连、改绑、切图、重载等统一清账。作废旧令牌但不打断已经同步进入的原生调用。</summary>
    internal static void Reset()
    {
        lock (Gate)
        {
            _generation++;
            _pending = null;
            _lastAttempt = null;
        }
        try { StanceGestureGate.Cancel("原生绑定复位"); } catch { }
        try { CloudMoveGate.ResetBindingState(); } catch { }
    }

    /// <summary>
    /// 仅供本组两个原生闸门在其 Harmony Prefix 中调用。令牌只匹配当前同步注入的动作类型；
    /// 第一次回调放行，同一请求的重入/重复回调一律拦下。令牌在 Inject 返回的 finally 中撤掉，
    /// 不吸收返回后的任意原生事件。
    /// </summary>
    internal static bool IsInjectedCallback(EInputActionType actionType, out bool allow)
    {
        allow = false;
        lock (Gate)
        {
            var pending = _pending;
            if (pending == null || pending.Target.ActionType != actionType) return false;
            if (pending.Entered) return true;
            pending.Entered = true;
            allow = true;
            return true;
        }
    }

    static Target? Find(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (var target in Targets) if (target.Id == id) return target;
        return null;
    }

    static bool TryPrepare(string? id, bool pad, BindingContext context, out Target target, out Candidate candidate, out string why)
    {
        target = null!; candidate = null!; why = "";
        if (BindingInput.Loading) { why = "加载中"; return false; }
        var found = Find(id);
        if (found == null) { why = "不是本组四个原生动作"; return false; }
        target = found;
        if (!pad) { why = "原生桥只接已判好的手柄新键；键盘原键由游戏处理"; return false; }
        string? label;
        try { label = ModBindingCore.GetLabel(id!, true); }
        catch { label = null; }
        if (label == null) { why = "该动作的手柄绑定已清空、损坏或不可用"; return false; }
        if (UsesOriginalGesture(id!)) { why = "有效手势仍是原生默认，沿用旧计数/捕获路径，不重复注入"; return false; }
        if ((context & World) == 0) { why = "当前不是世界主动操作场景"; return false; }
        if (target.Cloud && !CloudMoveGate.AllowsRebound(out why)) return false;
        if (target.Cloud ? !CloudMoveGate.Active : !StanceGestureGate.Active)
        { why = "对应的原生闸门未挂载，不能确认回调归属"; return false; }
        lock (Gate) if (_injecting || _pending != null) { why = "已有原生请求正在执行"; return false; }
        try { return TryResolve(target, out candidate, out why); }
        catch (Exception ex)
        {
            why = "读取当前角色原生注册时异常：" + ex.GetType().Name;
            return false;
        }
    }

    static bool TryPrepare(string? id, bool pad, BindingContext context, out Target target, out string why)
        => TryPrepare(id, pad, context, out target, out _, out why);

    static bool TryResolve(Target target, out Candidate candidate, out string why)
    {
        candidate = null!; why = "";
        if (GSG.Context == null) { why = "没有当前游戏世界上下文"; return false; }
        var player = WkUtils.GetControlledPawn() as BGUCharacterCS;
        if (player == null || player.IsDestroyed) { why = "当前游戏角色尚未就绪"; return false; }
        int resId = player.GetResID();
        var all = BGW_GameDB.GetAllEnhancedInputActionDesc();
        if (all == null || all.Count == 0) { why = "增强输入动作描述尚未载入"; return false; }
        var manager = BGW_EnhancedInputMgrV2.Get(GSG.Context);
        var processor = manager?.InputActionProcessor;
        if (processor == null) { why = "当前没有输入动作处理器"; return false; }
        if (InstanceMap == null || CallbackMap == null) { why = "当前游戏输入处理器没有可确认的注册表"; return false; }

        var found = new List<Candidate>();
        foreach (var pair in all)
        {
            var desc = pair.Value;
            if (desc == null || desc.InputActionType != target.ActionType) continue;
            string name = desc.ActionName ?? "";
            if (name.Length == 0) continue;
            ETriggerEvent trigger = (ETriggerEvent)desc.EnhancedTriggerEvent;
            // 正向类型候选必须能由当前角色的反向查询取回同一行；别的角色或别的阶段不算。
            var reverse = BGW_GameDB.GetDescByInputActionNameAndTriggerEvent(resId, name, trigger);
            if (reverse == null || reverse.ID != desc.ID || reverse.InputActionType != target.ActionType) continue;
            if (!IsRegistered(processor, name, trigger, out _)) continue;
            found.Add(new Candidate { ActionName = name, Trigger = trigger, DescriptorId = desc.ID, Processor = processor });
        }
        if (found.Count == 0) { why = $"当前角色/动作类型未找到已注册且已绑定回调的原生动作（{target.ActionType}）"; return false; }
        // 同一动作可能同时登记多个阶段；只取一个阶段各注入一次，不能把 Started/Triggered/Completed 照搬齐全。
        var names = found.Select(c => c.ActionName).Distinct(StringComparer.Ordinal).ToList();
        if (names.Count != 1) { why = "当前角色存在多个同类型原生候选，无法无歧义地确定目标"; return false; }
        candidate = found.OrderBy(c => TriggerPriority(c.Trigger)).ThenBy(c => c.DescriptorId).First();
        return true;
    }

    static int TriggerPriority(ETriggerEvent trigger) => trigger switch
    {
        ETriggerEvent.Started => 0,
        ETriggerEvent.Triggered => 1,
        ETriggerEvent.Completed => 2,
        ETriggerEvent.Canceled => 3,
        ETriggerEvent.Ongoing => 4,
        _ => 5,
    };

    static bool IsRegistered(FInputActionProcessor processor, string actionName, ETriggerEvent trigger, out FInputActionInstance? instance)
    {
        instance = null;
        object? mapObject;
        try { mapObject = InstanceMap?.GetValue(processor); } catch { return false; }
        if (mapObject is not IDictionary map || !map.Contains(actionName)) return false;
        instance = map[actionName] as FInputActionInstance;
        if (instance == null) return false;
        object? callbacks;
        try { callbacks = CallbackMap?.GetValue(instance); } catch { return false; }
        if (callbacks is not IDictionary outer || !outer.Contains(trigger)) return false;
        if (outer[trigger] is not IDictionary inner) return false;
        // 只要这一阶段存在实际回调即可；注入后还必须真正到达模板才算本次成功送交（见 pending.Entered）。
        return inner.Count > 0;
    }
}
