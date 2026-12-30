using System.Reflection;
using b1.UI;
using GSE.GSUI;

namespace WkAccess.A11yMod;

// Verify that a final ailment is visible on the current player HUD.
internal static class VisibleEffectHud
{
    private static FieldInfo? Field<T>(string name) =>
        typeof(T).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? Main = Field<UIBattleMainCon>("BattleMainData");
    private static readonly FieldInfo? MainPanel = Field<UIBattleMainCon>("MainCon");
    private static readonly FieldInfo? OuterPanel = Field<UIBattleMainCon>("MainConT");
    private static readonly FieldInfo? Panel = Field<UIBattleMainCon>("PlayerStCon");
    private static readonly FieldInfo? Icons = Field<UIBattleMainCon>("PlayerStateBox");
    private static readonly FieldInfo? BoxBinding = Field<BI_PlayerStateBoxCS>("BattleMainInfoData");
    private static readonly FieldInfo? ItemBinding = Field<BI_PlayerStateItemCS>("BattleMainInfoData");
    private static readonly FieldInfo? Info = Field<DS_IBPC_BattleMainInfoData>("Data");
    private static readonly FieldInfo? Buffs = Field<BI_PlayerStateBoxCS>("BuffItemList");
    private static readonly FieldInfo? Debuffs = Field<BI_PlayerStateBoxCS>("DebuffItemList");
    private static readonly FieldInfo? BuffPanel = Field<BI_PlayerStateBoxCS>("BuffCon");
    private static readonly FieldInfo? DebuffPanel = Field<BI_PlayerStateBoxCS>("DebuffCon");
    private static readonly FieldInfo? Hiding = Field<BI_PlayerStateItemCS>("IsHiding");
    private static readonly FieldInfo? Icon = Field<BI_PlayerStateItemCS>("ImgIcon");

    internal static bool Visible(object? value) => value is UWidget widget && !widget.IsDestroyed &&
        widget.IsVisible() && widget.GetRenderOpacity() > 0 && UGSE_UMGFuncLib.IsWidgetVisiableWithParent(widget);

    internal static UIBattleMainCon? Page()
    {
        if (GSG.Context == null || GSG.Context.IsDestroyed || !GSG.IsPlayerReady() || GSG.UIMgr == null ||
            GSG.UIMgr.FindUIPage(GSG.Context, (int)EnPageID.BattleMainCon) is not UIBattleMainCon page ||
            !page.IsShowing.Value || !page.IsActiveShowing() || !Visible(page.GetRootBUIWidget()) ||
            Main?.GetValue(page) is not DSBattleMain main || main.IsTempHide.Value ||
            main.ShowState.Value is not (EnMainShowState.SHOW or EnMainShowState.SHOWAREA) ||
            !Visible(OuterPanel?.GetValue(page)) || !Visible(MainPanel?.GetValue(page))) return null;
        return page;
    }

    internal static BI_PlayerStateBoxCS? Box(UIBattleMainCon page, BPC_BattleMainInfoData? data, APawn pawn) =>
        data != null && ReferenceEquals(data.OwnerCharacter, pawn) && Visible(Panel?.GetValue(page)) &&
        Icons?.GetValue(page) is BI_PlayerStateBoxCS box && Visible(box) &&
        BoxBinding?.GetValue(box) is { } binding && ReferenceEquals(Info?.GetValue(binding), data) ? box : null;

    // UpdateItem uses BuffItemList for both 1xxx and 3xxx. Pooled widgets can keep an old
    // visibility flag while detached or moving back to StateBox. Verify their actual container.
    internal static bool Collect(BI_PlayerStateBoxCS box, BPC_BattleMainInfoData data, List<int> output)
    {
        output.Clear();
        if (data.BuffIconList == null || data.BuffIconInfo == null || data.BattleMainBuffInstDic == null ||
            Buffs?.GetValue(box) is not List<BI_PlayerStateItemCS> buffs ||
            Debuffs?.GetValue(box) is not List<BI_PlayerStateItemCS> debuffs ||
            BuffPanel?.GetValue(box) is not UHorizontalBox positive ||
            DebuffPanel?.GetValue(box) is not UHorizontalBox negative) return false;
        Add(debuffs, negative, data, output);
        Add(buffs, positive, data, output);
        return true;
    }

    private static void Add(List<BI_PlayerStateItemCS> items, UHorizontalBox panel, BPC_BattleMainInfoData data,
        List<int> output)
    {
        if (items.Count == 0 || !Visible(panel)) return;
        foreach (var item in items)
        {
            if (item == null || item.IsDestroyed || item.GetItemID() <= 0 || !Visible(item) ||
                !ReferenceEquals(item.GetParent(), panel) || Hiding?.GetValue(item) is not false ||
                !Visible(Icon?.GetValue(item)) || ItemBinding?.GetValue(item) is not { } binding ||
                !ReferenceEquals(Info?.GetValue(binding), data)) continue;
            int id = item.GetItemID();
            if (!output.Contains(id)) output.Add(id);
        }
    }
}
