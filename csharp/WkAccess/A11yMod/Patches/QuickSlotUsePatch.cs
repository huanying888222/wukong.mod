using System.Reflection;
using b1.Plugins.GSInput;
using UnrealEngine.InputCore;
using UnrealEngine.Plugins.EnhancedInput;
using UnrealEngine.Runtime;
using WkAccess.A11y;
using FInputActionInstance = b1.FInputActionInstance;

namespace WkAccess.A11yMod.Patches;

/// <summary>
/// AD659 第五批第 11 项的“本次使用”专用补丁，只由本组 Apply/Stop 成对管理。
///
/// <para>1. <c>FInputActionInstance.TriggerEventImpl(ETriggerEvent, EInputActionValueType, FVector,
/// EInputActionTriggerReason)</c> 前缀只做原生冲突避让，不拦注入，也不改输入实例字段。</para>
/// <para>2. <c>b1.BUS_PlayerInputActionComp.TryCastConsumeItemSkill(int,int)</c> 前缀只在本次注入
/// 令牌存活时限制放行次数、槽和物品；平时完全放行，不改冷却、库存、背包或角色。</para>
/// <para>两个目标都挂成功才启闸。任一失败会撤掉本次已挂的另一个；重复 Apply 先撤旧挂再建新轮。
/// 不新增事件订阅、每帧任务、线程或定时器。</para>
/// </summary>
internal static class QuickSlotUsePatch
{
    const string LogPrefix = "[快捷物品] ";
    static readonly object LifecycleGate = new object();
    static Harmony? _harmony;
    static MethodBase? _inputTarget;
    static MethodBase? _castTarget;
    static MethodInfo? _inputPrefix;
    static MethodInfo? _castPrefix;

    /// <summary>ModMain.Init 在 _harmony.PatchAll 之后调用；返回是否两项都已挂上且已启用。</summary>
    internal static bool Apply(Harmony harmony)
    {
        lock (LifecycleGate)
        {
            StopLocked();
            UnpatchLocked();
            if (harmony == null) return false;
            _harmony = harmony;
            _inputPrefix = AccessTools.Method(typeof(QuickSlotUsePatch), nameof(Input));
            _castPrefix = AccessTools.Method(typeof(QuickSlotUsePatch), nameof(Cast));
            if (_inputPrefix == null || _castPrefix == null)
            {
                A11yLog.Warning(LogPrefix + "找不到自身补丁方法，未启用。");
                _harmony = null;
                return false;
            }

            bool input = false, cast = false;
            try
            {
                var target = AccessTools.Method(typeof(FInputActionInstance), "TriggerEventImpl",
                    new[] { typeof(ETriggerEvent), typeof(EInputActionValueType), typeof(FVector), typeof(EInputActionTriggerReason) });
                if (target == null) throw new MissingMethodException(typeof(FInputActionInstance).FullName, "TriggerEventImpl");
                harmony.Patch(target, prefix: new HarmonyMethod(_inputPrefix));
                _inputTarget = target;
                input = true;
            }
            catch (Exception ex)
            {
                A11yLog.Warning(LogPrefix + "原生输入避让钩子未挂上：" + ex.GetBaseException().Message);
            }

            try
            {
                var type = AccessTools.TypeByName("b1.BUS_PlayerInputActionComp");
                var target = type == null ? null : AccessTools.Method(type, "TryCastConsumeItemSkill",
                    new[] { typeof(int), typeof(int) });
                if (target == null) throw new MissingMethodException("b1.BUS_PlayerInputActionComp", "TryCastConsumeItemSkill");
                harmony.Patch(target, prefix: new HarmonyMethod(_castPrefix));
                _castTarget = target;
                cast = true;
            }
            catch (Exception ex)
            {
                A11yLog.Warning(LogPrefix + "本次使用去重钩子未挂上：" + ex.GetBaseException().Message);
            }

            if (!input || !cast)
            {
                UnpatchLocked();
                A11yLog.Warning(LogPrefix + "两项未全部挂上，已撤销本次部分挂载并保持停用；游戏原始输入不受影响。");
                return false;
            }
            QuickSlotAction.Mount();
            A11yLog.Info(LogPrefix + "已挂载本次使用补丁：原生冲突避让 + 指定槽一次性防重；不新增轮询。");
            return true;
        }
    }

    /// <summary>
    /// ModMain.DeInit 先调用本方法闭闸并作废本轮令牌；随后既有的 UnpatchAll(HarmonyId) 拆前缀。
    /// 这里不自行拆前缀：若恰在注入的原生回调内卸载，保留的前缀仍能拒绝旧请求的后续阶段。
    /// 下一次 Apply 会在重挂之前撤销旧实例的前缀。
    /// </summary>
    internal static void Stop()
    {
        lock (LifecycleGate) StopLocked();
    }

    static void StopLocked()
    {
        bool wasMounted = QuickSlotAction.IsMounted;
        QuickSlotAction.Stop();
        if (wasMounted) A11yLog.Info(LogPrefix + "已停用；本轮令牌作废，迟到或尚未结束的旧请求不再通过本次使用闸。");
    }

    static void UnpatchLocked()
    {
        var harmony = _harmony;
        var inputTarget = _inputTarget;
        var castTarget = _castTarget;
        var inputPrefix = _inputPrefix;
        var castPrefix = _castPrefix;
        _harmony = null;
        _inputTarget = null;
        _castTarget = null;
        _inputPrefix = null;
        _castPrefix = null;
        if (harmony == null) return;
        if (inputTarget != null && inputPrefix != null)
        {
            try { harmony.Unpatch(inputTarget, inputPrefix); } catch { }
        }
        if (castTarget != null && castPrefix != null)
        {
            try { harmony.Unpatch(castTarget, castPrefix); } catch { }
        }
    }

    // Harmony prefix（按位置取参数名，避免游戏 DLL 的参数名或重载差异）。
    static bool Input(FInputActionInstance __instance, ETriggerEvent __0, EInputActionTriggerReason __3)
    {
        try
        {
            return __instance == null || QuickSlotAction.AllowNative(__instance.ActionName, __0, __3);
        }
        catch (Exception ex)
        {
            A11yLog.Warning(LogPrefix + "原生输入避让异常，本次原生输入放行：" + ex.GetType().Name);
            return true;
        }
    }

    static bool Cast(int __0, int __1)
    {
        try { return QuickSlotAction.BeforeCast(__0, __1); }
        catch (Exception ex)
        {
            A11yLog.Warning(LogPrefix + "本次使用防重异常，本次原生请求放行：" + ex.GetType().Name);
            return true;
        }
    }
}
