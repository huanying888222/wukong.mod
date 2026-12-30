using System.Reflection;
using UnrealEngine.SlateCore;
using WkAccess.A11y;

namespace WkAccess.A11yMod.Patches;

/// <summary>
/// 本组独占的新入口钩子：仅原生 VISettingKeyboard 的页面显示、焦点归还、导航和页面收尾。
/// 挂载失败只撤本组新增入口与本组已挂方法；既有原生改键、Delete 清空和控制器三行继续走原路径。
/// </summary>
internal static class BindingEditorPatch
{
    internal static bool Mounted { get; private set; }
    static readonly List<(MethodBase Target, MethodInfo Patch)> Installed = new();

    internal static void Apply(Harmony harmony)
    {
        Mounted = false;
        BindingEditorHost.ResetForMount();
        Installed.Clear();
        try
        {
            var keyboard = typeof(VISettingKeyboard);
            var page = AccessTools.TypeByName("B1UI.GSUI.UISetting") ?? throw new MissingMemberException("UISetting");
            Hook(harmony, AccessTools.Method(keyboard, "AsTopping", Type.EmptyTypes), nameof(Shown));
            Hook(harmony, AccessTools.Method(keyboard, "ResetFocus"), nameof(RestoreFocus), prefix: true);
            Hook(harmony, AccessTools.Method(keyboard, "UISettingInput_OnGSButtonActived"), nameof(OriginalActivated), prefix: true);
            Hook(harmony, AccessTools.Method(typeof(BUI_Button), "OnCustomWidgetNavigation", new[] { typeof(EUINavigation) }), nameof(Navigation), prefix: true);
            Hook(harmony, AccessTools.Method(page, "DoUIActionBack"), nameof(Back), prefix: true);
            Hook(harmony, AccessTools.Method(page, "OnUITempHide"), nameof(Hidden), prefix: true);
            Hook(harmony, AccessTools.Method(page, "OnUIPageDestructImpl"), nameof(Destroyed), prefix: true);
            BindingEditorHost.Start();
            Mounted = true;
            A11yLog.Info($"[改键表] 原生键鼠独立入口与编辑器宿主 {Installed.Count} 个钩子已挂载");
        }
        catch (Exception ex)
        {
            foreach (var item in Installed) try { harmony.Unpatch(item.Target, item.Patch); } catch { }
            Installed.Clear();
            BindingEditorHost.Stop();
            A11yLog.Warning("[改键表] 原生入口未启用：" + ex.GetType().Name + ": " + ex.Message);
        }
    }

    static void Hook(Harmony harmony, MethodBase? target, string name, bool prefix = false)
    {
        if (target == null) throw new MissingMethodException(name);
        var patch = AccessTools.Method(typeof(BindingEditorPatch), name) ?? throw new MissingMethodException(name);
        harmony.Patch(target, prefix: prefix ? new HarmonyMethod(patch) : null, postfix: prefix ? null : new HarmonyMethod(patch));
        Installed.Add((target, patch));
    }

    static void Shown(VISettingKeyboard __instance)
    {
        if (BindingInput.Loading) return;
        try { BindingEditorHost.Attach(__instance); }
        catch (Exception ex) { A11yLog.Warning("[改键表] 入口创建失败，已只撤本组新控件：" + ex.GetType().Name); }
    }

    static bool RestoreFocus(VISettingKeyboard __instance)
    {
        try { return BindingEditorHost.RestoreFocus(__instance); }
        catch (Exception ex) { A11yLog.Warning("[改键表] 返回焦点异常：" + ex.GetType().Name); return true; }
    }

    static bool OriginalActivated(VISettingKeyboard __instance)
    {
        try { return BindingEditorHost.OriginalActivated(__instance); }
        catch { return true; }
    }

    static bool Navigation(BUI_Button __instance, EUINavigation __0, ref UWidget __result)
    {
        try
        {
            if (BindingEditorHost.TryNavigate(__instance, __0, out var target))
            {
                __result = target;
                return false;
            }
        }
        catch (Exception ex) { A11yLog.Warning("[改键表] 导航异常：" + ex.GetType().Name); }
        return true;
    }

    static bool Back()
    {
        try { return !BindingEditorHost.NativeBack(MonotonicClock.Now); }
        catch (Exception ex) { A11yLog.Warning("[改键表] 返回异常：" + ex.GetType().Name); return !BindingEditor.IsOpen; }
    }

    static void Hidden(object __instance)
    {
        try { BindingEditorHost.OnSettingHidden(__instance); }
        catch (Exception ex) { A11yLog.Warning("[改键表] 隐藏清理异常：" + ex.GetType().Name); }
    }

    static void Destroyed(object __instance)
    {
        try { BindingEditorHost.OnSettingDestroyed(__instance); }
        catch (Exception ex) { A11yLog.Warning("[改键表] 销毁清理异常：" + ex.GetType().Name); }
    }
}
