using System.Reflection;
using UnrealEngine.InputCore;
using WkAccess.A11y;
using WkAccess.A11yMod;

namespace WkAccess.A11yMod.Patches;

/// <summary>
/// 第26项原生 Delete 单项清空的窄挂点。全部补丁带事务式回滚；挂载失败就停用并写明首错，
/// 原游戏的改键、保存、取消与其它页面继续走原路径。卸载由 ModMain 的统一 UnpatchAll 负责。
/// </summary>
internal static class NativeKeySettingsPatch
{
    public static bool Mounted { get; private set; }
    static readonly List<(MethodBase Target, MethodInfo Patch)> Installed = new();

    public static void Apply(Harmony harmony)
    {
        Installed.Clear();
        Mounted = false;
        NativeKeySettings.Stop();
        try
        {
            var row = typeof(VISettingKeyConfigItem);
            var page = AccessTools.TypeByName("B1UI.GSUI.UISettingInputKeyBoard")
                ?? throw new MissingMemberException("UISettingInputKeyBoard");
            Hook(harmony, AccessTools.Constructor(row, new[] { typeof(UUserWidget), typeof(GSUIView), typeof(DSConfigReplaceKeyData) }), nameof(RowCreated));
            Hook(harmony, AccessTools.Method(row, "MainButton_OnGSButtonFocused"), nameof(RowFocused));
            Hook(harmony, AccessTools.Method(row, "OnChangeStartChange"), nameof(CaptureChanged));
            Hook(harmony, AccessTools.Method(row, "TryChangeKey"), nameof(BeforeTryKey), prefix: true);
            Hook(harmony, AccessTools.Method(row, "TryChangeKey"), nameof(AfterTryKey));
            Hook(harmony, AccessTools.Method(row, "TryChangeKey"), nameof(TryKeyFinally), finalizer: true);
            Hook(harmony, AccessTools.Method(row, "UpdateKey"), nameof(PrepareRowKey), prefix: true);
            Hook(harmony, AccessTools.Method(row, "UpdateKey"), nameof(RefreshRowKey));
            Hook(harmony, AccessTools.Method(page, "DoUIAsTopingImpl"), nameof(PageTop));
            Hook(harmony, AccessTools.Method(page, "OnUITempHide"), nameof(PageHidden));
            Hook(harmony, AccessTools.Method(page, "OnUIPageDestructImpl"), nameof(PageDestroyed));
            Hook(harmony, AccessTools.Method(page, "DontHideEvent"), nameof(ConflictDialog));
            Hook(harmony, AccessTools.Method(page, "OnUIActionReset"), nameof(ResetDialog));

            var tracker = typeof(FInputSettingTracker.FKeyboardTracker);
            Hook(harmony, AccessTools.Method(tracker, "IsInWhiteList", new[] { typeof(FName) }), nameof(EmptyWhitelist), prefix: true);
            Hook(harmony, AccessTools.Method(tracker, "GetConflictType", new[] { typeof(FName) }), nameof(EmptyConflict), prefix: true);
            Hook(harmony, AccessTools.Method(tracker, "GetConflictType", new[] { typeof(FName), typeof(EGSInputTab) }), nameof(EmptyConflict), prefix: true);
            Hook(harmony, AccessTools.Method(tracker, "GetMappableKeyNum", new[] { typeof(FName) }), nameof(EmptyCount), prefix: true);
            Hook(harmony, AccessTools.Method(tracker, "CheckAllKeysHasConflict"), nameof(BoundConflicts), prefix: true);
            NativeKeySettings.Arm();
            Mounted = true;
            A11yLog.Info($"[NativeUnbind] 已挂载原生 Delete 单项清空 {Installed.Count} 个事件钩子");
        }
        catch (Exception ex)
        {
            foreach (var item in Installed)
                try { harmony.Unpatch(item.Target, item.Patch); } catch { }
            Installed.Clear();
            NativeKeySettings.Stop();
            A11yLog.Error("[NativeUnbind] 原生单项清空未启用：" + ex.GetType().Name + ": " + ex.Message);
        }
    }

    static void Hook(Harmony harmony, MethodBase? target, string name, bool prefix = false, bool finalizer = false)
    {
        if (target == null) throw new MissingMethodException(name);
        var patch = AccessTools.Method(typeof(NativeKeySettingsPatch), name)
            ?? throw new MissingMethodException(name);
        var method = new HarmonyMethod(patch);
        harmony.Patch(target, prefix: prefix ? method : null, postfix: !prefix && !finalizer ? method : null, finalizer: finalizer ? method : null);
        Installed.Add((target, patch));
    }

    static void Safe(Action action)
    {
        try { action(); }
        catch (Exception ex) { A11yLog.Warning($"[NativeUnbind] hook: {ex.GetType().Name}: {ex.Message}"); }
    }

    static void RowCreated(VISettingKeyConfigItem __instance) => Safe(() => NativeKeySettings.Register(__instance));
    static void RowFocused(VISettingKeyConfigItem __instance) => Safe(() => NativeKeySettings.FocusView(__instance));
    static void CaptureChanged(VISettingKeyConfigItem __instance, bool __2) => Safe(() => NativeKeySettings.CaptureChanged(__instance, __2));
    static void BeforeTryKey(VISettingKeyConfigItem __instance) => Safe(() => NativeKeySettings.BeforeTryKey(__instance));
    static void AfterTryKey(VISettingKeyConfigItem __instance, FKey __0) => Safe(() => NativeKeySettings.AfterTryKey(__instance, __0));
    static Exception? TryKeyFinally(Exception? __exception)
    {
        if (__exception != null) Safe(() => NativeKeySettings.TryKeyFinally(__exception));
        return __exception;
    }
    static void PrepareRowKey(VISettingKeyConfigItem __instance) => Safe(() => NativeKeySettings.PrepareRowKey(__instance));
    static void RefreshRowKey(VISettingKeyConfigItem __instance) => Safe(() => NativeKeySettings.RefreshRowKey(__instance));
    static void PageTop(object __instance) => Safe(() => NativeKeySettings.PageTop(__instance));
    static void PageHidden() => Safe(NativeKeySettings.PageHidden);
    static void PageDestroyed() => Safe(NativeKeySettings.PageDestroyed);
    static void ConflictDialog() => Safe(() => NativeKeySettings.PrepareDialog(true));
    static void ResetDialog() => Safe(() => NativeKeySettings.PrepareDialog(false));

    static bool EmptyWhitelist(object __instance, FName __0, ref bool __result)
    {
        if (!NativeKeySettings.AllowEmptyKey(__instance, __0)) return true;
        __result = true;
        return false;
    }

    static bool EmptyConflict(FName __0, ref EConflictType __result)
    {
        if (!NativeKeySettings.HookActive || !NativeKeySettings.EmptyKey(__0)) return true;
        __result = EConflictType.NoConflict;
        return false;
    }

    static bool EmptyCount(FName __0, ref int __result)
    {
        if (!NativeKeySettings.HookActive || !NativeKeySettings.EmptyKey(__0)) return true;
        __result = 0;
        return false;
    }

    static bool BoundConflicts(object __instance, ref bool __result)
    {
        try
        {
            if (NativeKeySettings.HookActive && NativeKeySettings.TryCheckBoundConflicts(__instance, out var conflict))
            {
                __result = conflict;
                return false;
            }
        }
        catch (Exception ex) { A11yLog.Warning($"[NativeUnbind] conflicts: {ex.GetType().Name}: {ex.Message}"); }
        return true;
    }
}
