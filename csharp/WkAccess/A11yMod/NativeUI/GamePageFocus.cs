using static WkAccess.A11yMod.NativeUI.StartupWidgets;
using System.Reflection;
namespace WkAccess.A11yMod.NativeUI;

/// <summary>Read visible fields from the active page only. All engine references stay on the game thread.</summary>
internal static class GamePageFocus
{
    // These two concrete page classes and the detail view are internal in B1UI_GSE.Script.
    private static class Fields
    {
        private static FieldInfo? Field(string owner, string name) =>
            typeof(DSBagMain).Assembly.GetType("B1UI.GSUI." + owner)?.GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic);

        public static readonly FieldInfo? Bag = Field("UIBagMain", "DataStore");
        public static readonly FieldInfo? Grid = Field("UIBagMain", "ItemPanel");
        public static readonly FieldInfo? Entries = Grid?.FieldType.GetField("ItemEntryDic",
            BindingFlags.Instance | BindingFlags.NonPublic);
        public static readonly FieldInfo? Tab = Field("UIBagMain", "TxtDesc");
        public static readonly FieldInfo? Panel = Field("UIBagMain", "BIItemDetail");
        public static readonly FieldInfo? Detail = Field("UIBagMain", "ItemDetail");
        public static readonly FieldInfo? Name = Field("VIItemDetail", "TxtName");
        public static readonly FieldInfo? Tier = Field("VIItemDetail", "TxtTier");
        public static readonly FieldInfo? ItemType = Field("VIItemDetail", "TxtItemType");
        public static readonly FieldInfo? Effect = Field("VIItemDetail", "TxtEffectDesc");
        public static readonly FieldInfo? Story = Field("VIItemDetail", "TxtStory");
        public static readonly FieldInfo? CountPanel = Field("VIItemDetail", "ItemQuntityCurCon");
        public static readonly FieldInfo? Limit = Field("VIItemDetail", "TxtNumMax");
        public static readonly FieldInfo? StoredPanel = Field("VIItemDetail", "ItemQuntityStoredCon");
        public static readonly FieldInfo? Stored = Field("VIItemDetail", "TxtNumStored");
        public static readonly FieldInfo? StoredZero = Field("VIItemDetail", "TxtNumStoredZero");
    }

    private static string Text(object owner, FieldInfo? field) => StartupWidgets.Text(field?.GetValue(owner));

    private static BagUse QueryBagUse(int id, out string? reason)
    {
        reason = null;
        var use = BagUse.Unknown;
        try
        {
            // The same read-only check used by UpdateInputTipsType. Never invoke the click or tip handlers.
            if (DSBagMain.GetCanUse(id, out var state)) return BagUse.Available;
            if (state == DSBagMain.EItemUseStat.CantUse) return BagUse.Indirect;
            use = state switch
            {
                DSBagMain.EItemUseStat.OnlyConfig => BagUse.ShortcutOnly,
                DSBagMain.EItemUseStat.Disable or DSBagMain.EItemUseStat.ChapterView => BagUse.Disabled,
                _ => BagUse.Unknown
            };
            if (use != BagUse.Unknown)
                reason = OwnedGameText.UiWord(EUIWordID.BAG_MAIN_CANT_USE_ITEM);
        }
        catch (Exception error) { A11y.A11yLog.Warning("[UI.Bag] " + error.Message); }
        return use;
    }

    internal static string? Details(GSUIPage page, BUI_Button button)
    {
        var labels = Integration.Catalog.Labels;
        if (page.GetType().FullName != "B1UI.GSUI.UIBagMain") return null;
        if (Fields.Bag?.GetValue(page) is not DSBagMain data ||
            !Visible(Fields.Panel?.GetValue(page)) || Fields.Detail?.GetValue(page) is not object view)
            return null;
        var focused = data.ItemPanelDS.InnerActiveItem.Value;
        var selected = data.ItemPanelDS.ActiveItem.Value;
        var tab = data.SecTabList.ActiveTab.Value;
        if (focused == null || !ReferenceEquals(focused, selected) ||
            tab == null || !tab.Visable.Value || tab.Id.Value != (int)data.WorkingTab.Value ||
            !FocusReader.BagReady(data.FocusArea.Value == EBagArea.List, data.EnterConfig.Value,
                data.IsInAiming.Value, focused.ItemId, data.GetActiveItemId(), data.ItemDetail.ItemId.Value))
            return null;
        int id = focused.ItemId;
        // Match the live widget and its recycled row directly, as VIItemPanel.NavigateToItem does.
        if (Fields.Grid?.GetValue(page) is not object grid ||
            Fields.Entries?.GetValue(grid) is not Dictionary<int, IItemEntry<DSBagItem, CommB1.DSRoleItem>> rows ||
            !rows.TryGetValue(button.GetHashCode(), out var entry) ||
            !ReferenceEquals(entry.GetBUIButton(), button) || !ReferenceEquals(entry.GetDataStore(), focused))
            return null;
        var state = entry.GetEntryDS();
        if (state == null || state.IsEmpty.Value || state.IsNull.Value || !state.IsVisable.Value) return null;
        // VIItemDetail may still be bound to the previous inventory record.
        int? boundId = data.ItemDetail.RoleItem.Value?.ItemId ?? data.ItemDetail.WineItem.Value?.WineId ??
            data.ItemDetail.SoulSkillItem.Value?.SoulSkillId;
        if (boundId.HasValue && boundId.Value != id) return null;
        if (!BagPageText.MatchesTab((int)data.WorkingTab.Value, tab.Id.Value,
            (int)data.GetEBagTab(id, out _))) return null;
        int? count = focused.Num >= 0 ? focused.Num : null;
        string label = Text(view, Fields.Name);
        if (label.Length == 0) return null;
        var restriction = BagPageText.Restriction(count, state.IsDisable.Value, state.IsLock.Value);
        string position = FocusReader.Position(labels, data.ItemPanelDS.ItemList.Value, focused);
        string? reason = null;
        var use = restriction == BagUse.Unknown && count.HasValue ? QueryBagUse(id, out reason) : restriction;
        string limit = Visible(Fields.CountPanel?.GetValue(view)) ? Text(view, Fields.Limit) : "";
        string stored = "";
        if (Visible(Fields.StoredPanel?.GetValue(view)))
        {
            stored = Text(view, Fields.Stored);
            if (stored.Length == 0) stored = Text(view, Fields.StoredZero);
        }
        string details = BagPageText.Details(labels, Text(view, Fields.Tier), Text(page, Fields.Tab),
            Text(view, Fields.ItemType), use, reason, limit, stored,
            Text(view, Fields.Effect), Text(view, Fields.Story));
        return FocusReader.Join(label, position, details);
    }
}
