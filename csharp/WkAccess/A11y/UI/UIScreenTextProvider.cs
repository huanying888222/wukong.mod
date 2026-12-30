using WkAccess.A11yMod.NativeUI;
using CommB1;
using WkAccess.A11y.UE;
using WkAccess.BM.UI;

namespace WkAccess.A11y.UI;

/// <summary>
/// UI 屏幕文本提供器 — 等效于 Lua 的 GetTextFuncMap。
/// 直接按名称搜索已知的文本控件。
/// 控件提取器通过 Register() 注入（由 B1 层的 B1WidgetExtractors.RegisterAll 完成）。
/// </summary>
public static class UIScreenTextProvider
{
    static readonly Dictionary<string, Func<UUserWidget, string?>> _providers = new();

    public static void Register(string className, Func<UUserWidget, string?> extractor)
    {
        _providers[className] = extractor;
    }

    public static string? Extract(UUserWidget? rootWidget)
    {
        if (BM.SceneMonitor.LoadingLocked || rootWidget is not { IsDestroyed:false } ||
            rootWidget.Address == IntPtr.Zero || !FThreading.IsInGameThread() || !rootWidget.IsValidLowLevel())
            return null;

        var cn = WkUtils.GetClassName(rootWidget);
        if (_providers.TryGetValue(cn, out var func))
            return func(rootWidget);
        foreach (var kv in _providers)
            if (cn.StartsWith(kv.Key, StringComparison.Ordinal))
                return kv.Value(rootWidget);

        // 通用兜底 1：TileView/列表条目（VIItemEntry 系，含披挂二级替换列表）——
        // 行囊同款链路：条目控件 → CurEntryItemObj(UserObjectListEntryParams) → DataStore
        // （DSRoleItem/DSShortcutItem/DSAccessoryProp/DSEquipSlot→DSRoleEquip）→ 物品/装备 ID → 表名字。
        // 背包/谢礼/装备列表共用条目机制，ItemId 链路一致。
        var ds = BagItemTracker.TryGetEntryDataStore(rootWidget);
        var itemId = BagItemTracker.TryGetIdFromDataStore(ds);
        if (itemId > 0)
        {
            // 2026-08-13 修复：通用兜底同步更新 tracker——未注册 extractor 的条目类
            // （葫芦替换页等）能解析 ID 但原本不更新 tracker → 替换页 Y 键读旧装备
            BagItemTracker.UpdateFromDataStore(ds, itemId);
            try
            {
                var desc = GameDBRuntime.GetItemDesc(itemId);
                var name = desc != null ? B1WidgetResolvers.CleanEquipName(desc.Name) : null;
                if (string.IsNullOrEmpty(name))
                {
                    var edesc = GameDBRuntime.GetEquipDesc(itemId);
                    name = edesc != null ? B1WidgetResolvers.CleanEquipName(edesc.EquipName) : null;
                }
                if (!string.IsNullOrEmpty(name)) return name;
            }
            catch { }
        }

        // 通用兜底 2：反射调用 GetItemId()（managed 条目类暴露到 UE 包装的方法，少数类存在）
        itemId = TryGetItemId(rootWidget);
        if (itemId > 0)
        {
            try
            {
                var desc = GameDBRuntime.GetItemDesc(itemId);
                var name = desc != null ? B1WidgetResolvers.CleanEquipName(desc.Name) : null;
                if (!string.IsNullOrEmpty(name)) return name;
            }
            catch { }
        }

        return FindAnyText(rootWidget);
    }

    /// <summary>反射调用 VIItemEntry.GetItemId()（列表条目通用接口）。</summary>
    public static int TryGetItemId(UUserWidget w)
    {
        try
        {
            var m = w.GetType().GetMethod("GetItemId", Type.EmptyTypes);
            if (m != null)
            {
                var v = m.Invoke(w, null);
                if (v is int id && id > 0) return id;
            }
        }
        catch { }
        return 0;
    }

    static readonly string[] CommonTextNames = { "TxtName", "TxtTab", "Content", "TxtDesc", "BI_TextLoop",
        "TxtTips", "TxtNum", "TxtLevel", "TxtSpellType", "TxtSpellDesc",
        "TxtAbilityTitle", "TxtAbilityDesc", "TxtAbilityTypeTitle" };

    // Only inspect the focused subtree. Unknown templates sometimes nest their
    // label several panels deep, or put it behind the active switcher branch.
    public static string? FindAnyText(UUserWidget root)
    {
        try
        {
            if (BM.SceneMonitor.LoadingLocked || root is not { IsDestroyed:false } || root.Address == IntPtr.Zero ||
                !FThreading.IsInGameThread() || !StartupWidgets.Visible(root)) return null;
            int budget = 96;
            string? Visit(UWidget? widget, int depth)
            {
                if (widget is not { IsDestroyed:false } || widget.Address == IntPtr.Zero ||
                    depth > 12 || budget-- <= 0 || !StartupWidgets.Visible(widget)) return null;
                if (widget is UTextBlock or URichTextBlock)
                {
                    string text = StartupWidgets.Text(widget);
                    return text.Length > 0 ? text : null;
                }
                if (widget is UWidgetSwitcher switcher) return Visit(switcher.GetActiveWidget(), depth + 1);
                if (widget is UUserWidget user) return Visit(UGSE_UMGFuncLib.GetRootWidget(user), depth + 1);
                if (widget is UPanelWidget panel)
                {
                    int count = panel.GetChildrenCount();
                    for (int i = 0; i < count && budget > 0; i++)
                        if (Visit(panel.GetChildAt(i), depth + 1) is { } line) return line;
                }
                return null;
            }
            foreach (var name in CommonTextNames)
            {
                var widget = GSUIUtil.FindChildWidget(root, name);
                if (widget is UTextBlock or URichTextBlock or UUserWidget && Visit(widget, 1) is { } line)
                    return line;
            }
            return Visit(root, 0);
        }
        catch { return null; }
    }
}
