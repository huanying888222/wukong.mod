using UnrealEngine.InputCore;
using UnrealEngine.SlateCore;
using UnrealEngine.UMG;
using WkAccess.A11y;

namespace WkAccess.A11yMod;

internal static partial class NativeKeySettings
{
    // 临时允许空值的范围只属于当前线程的一次 ReplaceKey 调用；成功或异常都由 finally 收回。
    [ThreadStatic] static object? _clearTracker;

    internal static bool EmptyKey(FName key)
        => string.IsNullOrEmpty(key.ToString()) || key.ToString() is "None" or "Invalid";

    public static bool AllowEmptyKey(object tracker, FName key)
        => ReferenceEquals(tracker, _clearTracker) && EmptyKey(key);

    static Dictionary<FName, FName>? CurrentMapping(object tracker)
        => AccessTools.Property(tracker.GetType(), "CurMappableKeyDic")?.GetValue(tracker) as Dictionary<FName, FName>;

    /// <summary>
    /// 存在空绑定时替代原生未跳过空键的全会话冲突判断。只比较非空绑定，仍按原生冲突域；
    /// 没有空键或读不到原生数据时返回 false，交回游戏原判断。
    /// </summary>
    public static bool TryCheckBoundConflicts(object tracker, out bool conflicts)
    {
        conflicts = false;
        var map = CurrentMapping(tracker);
        if (map == null || !map.Values.Any(EmptyKey)) return false;
        var configs = AccessTools.Property(tracker.GetType(), "MappableCustomizedKeyConfigs")?.GetValue(tracker)
            as Dictionary<FName, FCustomizedKeyConfig>;
        if (configs == null) return false;
        var bound = map.Where(x => !EmptyKey(x.Value) && configs.ContainsKey(x.Key)).ToArray();
        for (int i = 0; i < bound.Length; i++)
            for (int j = i + 1; j < bound.Length; j++)
                if (bound[i].Value.Equals(bound[j].Value) && NativeKeyModel.SameContext(
                    (int)configs[bound[i].Key].InputTab, (int)configs[bound[j].Key].InputTab))
                {
                    conflicts = true;
                    return true;
                }
        return true;
    }

    static void RestoreMapping(Dictionary<FName, FName> map, FName id, FName previous)
    {
        try { map[id] = previous; }
        catch (Exception ex) { Warn("restore-mapping", ex); }
    }

    /// <summary>在游戏线程清空本次焦点所指向的原生一行；只改当前允许操作的那一项。</summary>
    static void ClearFocusedBinding(Row row)
    {
        if (!IsCurrentBinding(row)) return;
        var root = row.View.GetRootUserWidget();
        var button = row.View.GetBUIButton();
        var page = PageStore;
        if (page == null || root == null || button == null
            || page.WorkingTab.Value != (int)row.Config.KeyConfig.InputTab
            || !root.IsVisible() || !button.IsVisible()) return;
        if (!row.Unlocked || row.Disabled) { Say(Describe(row)); return; }
        if ((int)row.Config.KeyConfig.ChangeType == 1) { Say(row.Name + "，不可清空。"); return; }
        if (EmptyKey(row.Key.GetFName())) { Say(Describe(row)); return; }

        var tracker = row.Tracker.KeyboardSetting;
        var map = CurrentMapping(tracker);
        var id = row.Config.MappableName;
        if (map == null || !map.TryGetValue(id, out var previous))
        {
            Say("此操作无法清空按键。");
            return;
        }
        var setting = Field<DSSetting>(row.View, "SettingDStore");
        if (setting == null) { Say("此操作无法清空按键。"); return; }

        bool changed;
        EUIWordID message = 0;
        try
        {
            _clearTracker = tracker;
            changed = tracker.ReplaceKey(id, new FName("None"), out message);
        }
        catch (Exception ex)
        {
            RestoreMapping(map, id, previous);
            Warn("replace-threw", ex);
            Say("清空失败，请重新尝试。");
            return;
        }
        finally { _clearTracker = null; }

        if (!changed || !EmptyKey(row.Key.GetFName()))
        {
            RestoreMapping(map, id, previous);
            Say("此操作无法清空按键。");
            return;
        }

        bool refreshed = false;
        try
        {
            setting.UpdateKeyStat();
            foreach (var other in Rows.Values.Where(r => ReferenceEquals(r.Tracker, row.Tracker)).ToArray())
                other.View.UpdateKey();
            refreshed = true;
            SuppressFocus(row);
            try { button.SetFocusOn(EFocusReason.ManualSet); }
            catch (Exception ex) { Warn("focus-after-clear", ex); }
            Say(Describe(row));
            A11yLog.Info($"[NativeUnbind] clear {row.Id}=None (pending native save)");
        }
        catch (Exception ex)
        {
            if (!refreshed)
            {
                RestoreMapping(map, id, previous);
                try
                {
                    setting.UpdateKeyStat();
                    foreach (var other in Rows.Values.Where(r => ReferenceEquals(r.Tracker, row.Tracker)).ToArray())
                        other.View.UpdateKey();
                }
                catch (Exception repair) { Warn("restore-visual", repair); }
            }
            Warn("refresh-after-clear", ex);
            Say("清空失败，请重新尝试。");
        }
    }

    // 原生 KeyMap 只预建白名单中的物理键。补空键 DSKey，使图标/冲突标识也跟随原生绑定刷新。
    public static void PrepareRowKey(VISettingKeyConfigItem view)
    {
        var setting = Field<DSSetting>(view, "SettingDStore");
        if (setting == null) return;
        var empty = UGSE_UMGFuncLib.GetKeyWithName(new FName("None"));
        if (!setting.KeyMap.ContainsKey(empty)) setting.KeyMap.Add(empty, new DSKey(empty));
    }

    sealed class UnboundVisual
    {
        public ESlateVisibility Icon, Text;
        public string Caption = "";
    }

    static readonly Dictionary<VISettingKeyConfigItem, UnboundVisual> UnboundVisuals = new();

    /// <summary>
    /// 原生 UpdateKey 后同步显示：空绑定隐藏旧键帽并写“未绑定”；重新绑定时恢复原文本/可见性。
    /// 正常非空行不改动；状态键是原生当前绑定，不在这里缓存映射。
    /// </summary>
    public static void RefreshRowKey(VISettingKeyConfigItem view)
    {
        var config = Field<DSConfigReplaceKeyData>(view, "ConfigDStore");
        var tracker = Field<FInputSettingTracker>(view, "InputSettingTracker");
        var icon = Field<UImage>(view, "ImgKeyIcon");
        var text = Field<UTextBlock>(view, "TxtKeyName");
        if (config == null || tracker == null || icon == null || text == null) return;
        bool empty = EmptyKey(tracker.KeyboardSetting.GetCurKey(config.MappableName).GetFName());
        if (empty)
        {
            if (!UnboundVisuals.ContainsKey(view))
                UnboundVisuals[view] = new() { Icon = icon.GetVisibility(), Text = text.GetVisibility(), Caption = text.GetText().ToString() ?? "" };
            icon.SetVisibility(ESlateVisibility.Collapsed);
            text.SetText(FText.FromString("未绑定"));
            text.SetVisibility(ESlateVisibility.HitTestInvisible);
        }
        else if (UnboundVisuals.TryGetValue(view, out var old))
        {
            UnboundVisuals.Remove(view);
            icon.SetVisibility(old.Icon);
            text.SetText(FText.FromString(old.Caption));
            text.SetVisibility(old.Text);
        }
    }
}
