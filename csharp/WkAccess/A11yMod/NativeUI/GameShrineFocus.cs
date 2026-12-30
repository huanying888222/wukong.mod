using WkAccess.Core.Exploration;
using static WkAccess.A11yMod.NativeUI.StartupWidgets;
using System.Reflection;
using b1.Plugins.GSAnimationKeyBlender;
namespace WkAccess.A11yMod.NativeUI;

// Shrine, NPC and settlement menus share the game's registered button model.
internal static class NativeMenu
{
    public static (VIBtnEntry<DSMenuBtnEntry<T>> Entry, string Key, string Label)? Selection<T>(
        object? menu, BUI_Button? button, IReadOnlyDictionary<string, string> labels) where T : Enum
    {
        if (button == null || !Visible(button) || button.IsInHide() || menu is not FMenuHelper<T> ||
            Field(menu, "_menuBtnDic") is not Dictionary<T, Dictionary<string, VIBtnEntry<DSMenuBtnEntry<T>>>> rows)
            return null;
        foreach (var group in rows.Values)
        foreach (var pair in group)
        {
            var entry = pair.Value;
            if (!ReferenceEquals(entry.GetBUIButton(), button)) continue;
            var state = entry.GetEntryDS();
            var data = entry.GetDataStore();
            if (data == null || state == null || !state.IsVisable.Value || !state.IsNeedVisable.Value ||
                data.RegisterInfo.Value.BtnHashCode != pair.Key) continue;
            string name = Text(entry.FindChildWidget("TxtName"));
            if (name.Length == 0 || name != FocusReader.Plain(data.Name.Value?.ToString())) continue;
            string label = ShrineFocusText.Label(labels, name, state.IsLock.Value || button.IsInLocked(),
                state.IsDisable.Value || button.IsInDisabled(), false);
            return (entry, pair.Key, label);
        }
        return null;
    }
}

/// <summary>Observe the two native shrine layouts. Never focus, click or call an action delegate.</summary>
internal static class GameShrineFocus
{
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo? Store = typeof(UIShrineMain).GetField("DataStore", Private);
    private static readonly FieldInfo? Main = typeof(UIShrineMain).GetField("ShrineMenuHelper", Private);
    private static readonly FieldInfo? Transfer = typeof(UIShrineMain).GetField("TeleportMenuHelper", Private);
    private static readonly PropertyInfo? Animations = typeof(BUI_Widget).GetProperty("GSAnimKeyStateBlenderObjMap", Private);

    internal static string? Read(UIShrineMain page, BUI_Button button, bool details)
    {
        if (Store?.GetValue(page) is not DSShrineMain data) return null;
        return data.ShrineType.Value switch
        {
            EShrineType.Main => Find<EShrineMenuTag>(page, Main, button, details),
            EShrineType.Teleport => Find<ETeleportMenuTag>(page, Transfer, button, details),
            _ => null
        };
    }

    private static string? Find<T>(UIShrineMain page, FieldInfo? field, BUI_Button button, bool describe) where T : Enum
    {
        var labels = Integration.Catalog.Labels;
        if (NativeMenu.Selection<T>(field?.GetValue(page), button, labels) is not { } selected)
            return null;
        var entry = selected.Entry;
        var data = entry.GetDataStore();
        int here = (Field(page, "ShrineDStore") as DSShrine)?.PlayerCurShrineId.Value ?? 0;
        int id = ShrineFocusText.PointId(selected.Key);
        string label = id > 0 && id == here ? FocusReader.Join(selected.Label, labels["shrine.current"]) : selected.Label;
        if (!describe) return label;
        string tips = Text(page.FindChildWidget("TxtTips"));
        if (tips != FocusReader.Plain(data.Tips.Value?.ToString())) tips = "";
        int? icons = id > 0 ? ShrineFocusText.Icons(Marker(button), Visible(entry.FindChildWidget("ImgNPCIcon_Ck"))) : null;
        var point = here > 0 ? PointDesc?.Invoke(null, new object[] { here }) : null;
        string location = "";
        if (Value(point, "ID") is int actual && actual == here)
        {
            var area = Value(point, "GroupAreaID") is int group && group > 0
                ? AreaDesc?.Invoke(null, new object[] { group }) : null;
            location = FocusReader.Join(Word(Value(area, "Name") as string), Word(Value(point, "Name") as string));
        }
        return ShrineFocusText.Details(labels, location, label, id > 0, icons, tips);
    }

    private static readonly MethodInfo? PointDesc = typeof(BGW_GameDB).GetMethod("GetRebirthPointDesc", new[] { typeof(int) });
    private static readonly MethodInfo? AreaDesc = typeof(BGW_GameDB).GetMethod("GetRebirthAreaDesc", new[] { typeof(int) });

    private static string? Marker(BUI_Button button)
    {
        // FindAnimKeyStateBlender creates missing entries. Only read the state already set by the game.
        if (Animations?.GetValue(button) is TMapReadWrite<string, UGSAnimKeyStateBlender> states &&
            states.TryGetValue("AKBMarkerState", out var animation) && animation != null && !animation.IsDestroyed)
            return animation.GetEndStateName().ToString();
        return null;
    }

}
