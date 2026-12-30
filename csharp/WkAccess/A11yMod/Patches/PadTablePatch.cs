using System.Reflection;
using UnrealEngine.SlateCore;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod.Patches;

/// <summary>
/// AD659-05 第27项的窄挂点：原生控制器设置页的生命周期、原生行值变化、三行入口导航和只读表返回。
/// 全部是原生事件/属性回调；不新增轮询、线程、定时器，不调用改键、保存或恢复默认。挂载失败整组回滚。
/// </summary>
internal static class PadTablePatch
{
    public static bool Mounted { get; private set; }
    static readonly List<(MethodBase Target, MethodInfo Patch)> Installed = new();

    public static void Apply(Harmony harmony)
    {
        Mounted = false;
        PadTableRuntime.ResetForMount();
        NativeGamepadSettings.Boundary(true);
        Installed.Clear();
        try
        {
            var inputType = typeof(VISettingInput);
            var pageType = AccessTools.TypeByName("B1UI.GSUI.UISetting") ?? throw new MissingMemberException("UISetting");
            var fixedType = typeof(DSConfigFixedItemData);
            Hook(harmony, AccessTools.Method(inputType, "OnChangeKeyConfigDataList"), nameof(Refreshed));
            Hook(harmony, AccessTools.Method(inputType, "UpdatePageSwitch"), nameof(Refreshed));
            Hook(harmony, AccessTools.Method(inputType, "OnReset"), nameof(Refreshed));
            Hook(harmony, AccessTools.Method(fixedType, "ChangeCurSelectedItemWithIdx"), nameof(ValueChanged));
            Hook(harmony, AccessTools.Method(typeof(FInputSettingTracker.FGamepadTracker), "Apply"), nameof(Applied));
            Hook(harmony, AccessTools.Method(typeof(BUI_Button), "OnCustomWidgetNavigation", new[] { typeof(EUINavigation) }), nameof(Navigation), prefix: true);
            Hook(harmony, AccessTools.Method(pageType, "DoUIActionBack"), nameof(Back), prefix: true);
            Hook(harmony, AccessTools.Method(pageType, "DoUIAsTopingImpl"), nameof(Shown));
            Hook(harmony, AccessTools.Method(pageType, "OnUITempHide"), nameof(Hidden), prefix: true);
            Hook(harmony, AccessTools.Method(pageType, "OnUIPageDestructImpl"), nameof(Destroyed), prefix: true);
            Mounted = true;
            A11yLog.Info("[PadTable] 原生控制器页只读表/编辑器交接钩子已挂载；不修改游戏手柄绑定");
        }
        catch (Exception ex)
        {
            foreach (var pair in Installed)
                try { harmony.Unpatch(pair.Target, pair.Patch); } catch { }
            Installed.Clear();
            PadTableRuntime.Stop();
            NativeGamepadSettings.Boundary(true);
            A11yLog.Warning($"[PadTable] 原生控制器页适配未启用：{ex.GetType().Name}");
        }
    }

    static void Hook(Harmony harmony, MethodBase? target, string name, bool prefix = false)
    {
        if (target == null) throw new MissingMethodException(name);
        var patch = AccessTools.Method(typeof(PadTablePatch), name) ?? throw new MissingMethodException(name);
        var attribute = new HarmonyMethod(patch);
        harmony.Patch(target, prefix: prefix ? attribute : null, postfix: prefix ? null : attribute);
        Installed.Add((target, patch));
    }

    static void Warn(string where, Exception ex)
    {
        try { A11yLog.Warning($"[PadTable] {where} 回调异常：{ex.GetType().Name}"); } catch { }
    }

    static void Refreshed(VISettingInput __instance)
    {
        if (BindingInput.Loading || !NativeGamepadSettings.IsShown(__instance)) return;
        try { NativeGamepadSettings.Refresh(__instance); } catch (Exception ex) { Warn("refresh-native", ex); }
        try { PadTableRuntime.Sync(__instance); } catch (Exception ex) { Warn("refresh-entries", ex); }
    }

    static void ValueChanged(DSConfigFixedItemData __instance)
    {
        try { NativeGamepadSettings.Changed(__instance, ChangeReason.UiClick); } catch (Exception ex) { Warn("value", ex); }
    }

    static void Applied(object __instance)
    {
        try { NativeGamepadSettings.Applied(__instance); } catch (Exception ex) { Warn("applied", ex); }
    }

    static bool Navigation(BUI_Button __instance, EUINavigation __0, ref UWidget __result)
    {
        try
        {
            if (PadTableRuntime.TryNavigate(__instance, __0, out var target))
            {
                __result = target;
                return false;
            }
        }
        catch (Exception ex) { Warn("navigation", ex); }
        return true;
    }

    static bool Back()
    {
        try { return !PadTableRuntime.HandleNativeBack(); }
        catch (Exception ex) { Warn("back", ex); return true; }
    }

    static void Shown(object __instance)
    {
        try
        {
            if (__instance == null || BindingInput.Loading) return;
            var input = AccessTools.Field(__instance.GetType(), "SettingInput")?.GetValue(__instance) as VISettingInput;
            if (input == null) return;
            NativeGamepadSettings.Refresh(input);
            PadTableRuntime.OnSettingShown(input);
        }
        catch (Exception ex) { Warn("shown", ex); }
    }

    static void Hidden(object __instance)
    {
        try { NativeGamepadSettings.Boundary(false, __instance); } catch (Exception ex) { Warn("hidden-native", ex); }
        try { PadTableRuntime.OnSettingHidden(__instance); } catch (Exception ex) { Warn("hidden-entries", ex); }
    }

    static void Destroyed(object __instance)
    {
        try { NativeGamepadSettings.Boundary(true, __instance); } catch (Exception ex) { Warn("destroyed-native", ex); }
        try { PadTableRuntime.OnSettingDestroyed(__instance); } catch (Exception ex) { Warn("destroyed-entries", ex); }
    }
}
