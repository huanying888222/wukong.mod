using static WkAccess.A11yMod.NativeUI.StartupWidgets;
namespace WkAccess.A11yMod.NativeUI;

/// <summary>Read only the native service page at the top of the UI stack and its current subview.</summary>
internal sealed partial class ServicePages
{
    public static bool Handles(int page) => (EnPageID)page is EnPageID.NpcInteract or EnPageID.Shop or EnPageID.EquipShop or
        EnPageID.WeaponBuild or EnPageID.RoleWeaponBuild or EnPageID.EquipBuild or EnPageID.MedicineRecipe or
        EnPageID.Alchemy or EnPageID.SoakingMain or EnPageID.WineStrength or EnPageID.HuluStrength or
        EnPageID.SoulSkillCollect or EnPageID.SoulSkillStrength or EnPageID.Farm;

    private static string Name(int id) => id > 0 ? Word(GameDBRuntime.GetItemDesc(id)?.Name) : "";

    internal static string? Details(GSUIPage page)
    {
        var labels = Integration.Catalog.Labels;
        if (page.PageID == (int)EnPageID.NpcInteract)
        {
            if (NativeMenu.Selection<ENpcInteractMenuTag>(Field(page, "_menuHelper"), page.GetFocusWidgetBtn(),
                labels) is not { } selected) return null;
            string tips = Text(page, "TxtDesc");
            return tips == FocusReader.Plain(selected.Entry.GetDataStore().Tips.Value?.ToString()) ?
                FocusReader.Join(Text(page, "TxtNpcName"), selected.Label, tips) : null;
        }
        var text = new ServiceText(labels);
        const bool details = true;
        var store = Field(page, "DataStore");
        object? row = store switch
        {
            DSShop shop => Shop(text, shop, details),
            DSEquipShop shop => EquipmentShop(text, shop, details),
            DSWeaponBuild weapon => Weapon(text, page, weapon, details),
            DSEquipBuild armor => Armor(text, armor, details),
            DSMedicineRecipe recipe => Recipe(text, page, recipe, details),
            DSAlchemy alchemy => Alchemy(text, page, alchemy, details),
            DSSoakingMain soaking => Soaking(text, page, soaking, details),
            DSWineStrength wine => Wine(text, page, wine, details),
            DSHuluStrength hulu => Gourd(text, page, hulu, details),
            DSSoulSkillStrength soul => Spirit(text, page, soul, details),
            DSSoulSkillCollect collect => Collect(text, page, collect, details),
            DSFarm farm => Farm(text, page, farm, details),
            _ => null
        };
        if (row == null || text.Label.Length == 0) return null;
        string? position = store switch
        {
            DSShop shop => FocusReader.Position(labels, shop.ItemPanelDS.ItemList.Value, row),
            DSEquipShop shop => FocusReader.Position(labels, shop.ItemPanelDS.ItemList.Value, row),
            DSEquipBuild armor => FocusReader.Position(labels, armor.ItemPanelDS.ItemList.Value, row),
            DSSoakingMain soaking => FocusReader.Position(labels, soaking.ItemPanelDS.ItemList.Value, row),
            DSWineStrength wine => FocusReader.Position(labels, wine.WineItemPanelDS.ItemList.Value, row),
            DSHuluStrength gourd => FocusReader.Position(labels, gourd.HuluItemPanelDS.ItemList.Value, row),
            DSSoulSkillStrength soul => FocusReader.Position(labels, soul.ItemPanelDS.ItemList.Value, row),
            DSSoulSkillCollect collect => FocusReader.Position(labels, collect.ItemPanelDS.ItemList.Value, row),
            DSMedicineRecipe recipe when recipe.IsPrescriptionPage.Value =>
                FocusReader.Position(labels, recipe.ItemPanelDS.ItemList.Value, recipe.ItemPanelDS.ActiveItem.Value),
            DSWeaponBuild weapon when weapon.WeaponBuildPageType.Value == EWeaponBuildPageType.ScrollList &&
                weapon.ItemPanel?.InnerActiveItem.Value is { } active =>
                FocusReader.Position(labels, weapon.ItemPanel.ItemList.Value, active),
            DSFarm farm => FocusReader.Position(labels, farm.ItemPanelDS.ItemList.Value, row),
            _ => null
        };
        return FocusReader.Join(position, text.Details);
    }

    private static void Material(ServiceText text, DSCostItem? cost)
    {
        if (cost == null || !cost.CanVisable.Value || !cost.Visable.Value || cost.ItemId.Value <= 0 ||
            cost.RealCostNum.Value <= 0 || cost.CostType.Value != CostItemType.Item) return;
        int own = cost.OwnNum.Value;
        int id = cost.ItemId.Value;
        bool hidden = id != 1002 && !cost.IsShowUnkownItem.Value &&
            GSG.GamePlayer?.BagHelper?.FindBagItem(id) == null;
        string name = id == 1002 ? text.SpiritName :
            hidden ? OwnedGameText.UiWord((EUIWordID)1100) : Name(id);
        // DSCostItem already applies the quantity rate and subtracts pending commitments.
        text.Material(name, cost.RealCostNum.Value, own >= 0 ? own : null);
    }

    private static void Costs(ServiceText text, IEnumerable<DSCostItem> costs)
    {
        foreach (var cost in costs) Material(text, cost);
    }

    private static object? Shop(ServiceText text, DSShop data, bool details)
    {
        var type = data.ShopType.Value;
        if (type is not (EShopType.Buy or EShopType.BuyConfirm or EShopType.Sell or EShopType.SellConfirm)) return null;
        bool confirm = type is EShopType.BuyConfirm or EShopType.SellConfirm;
        bool sell = type is EShopType.Sell or EShopType.SellConfirm;
        var goods = data.ItemPanelDS.ActiveItem.Value;
        if (goods == null || goods.ShopId != data.ShopId.Value || goods.IsSellType != sell ||
            !ReferenceEquals(goods, data.ItemPanelDS.InnerActiveItem.Value))
            return null;
        var popup = data.SecConfirm;
        if (confirm && (!popup.CanInput.Value || !ReferenceEquals(popup.Goods.Value, goods))) return null;
        return Goods(text, goods, confirm ? popup : null, details);
    }

    private static object? EquipmentShop(ServiceText text, DSEquipShop data, bool details)
    {
        var goods = data.ItemPanelDS.ActiveItem.Value;
        if (goods == null || goods.ShopId != data.ShopId.Value || goods.IsSellType ||
            !ReferenceEquals(goods, data.ItemPanelDS.InnerActiveItem.Value)) return null;
        return Goods(text, goods, null, details);
    }

    private static object? Goods(ServiceText text, DSGoodsItem goods, DSShopSecConfirm? popup, bool details)
    {
        int id = goods.ItemId.Value;
        string name = Name(id);
        if (name.Length == 0) return null;
        int? unit = null;
        if (details)
        {
            if (goods.IsSellType)
            {
                if (GameDBRuntime.GetItemDesc(id) is { } item && item.SellPrice <= int.MaxValue) unit = (int)item.SellPrice;
            }
            else if (GameDBRuntime.GetShopItemDesc(goods.Id.Value) is { } shop && shop.ItemId == id)
                unit = GSG.GamePlayer?.ShopHelper?.CalcItemSellPrice(shop, 1);
        }
        text.Shop(name, goods.IsSellType, popup != null, unit, goods.StoreNum.Value,
            popup?.QuantitySelector.Num.Value, popup?.MoneyCostItem.RealCostNum.Value);
        if (details && !goods.IsSellType && popup == null && goods.ShopId > 0 && GSG.GamePlayer != null)
        {
            // Same checks and word IDs as UIShop.OnGSButtonClicked. Never invoke the click.
            int reason = DSShop.CalBuyStat(goods.ShopId, goods.Id.Value) switch
            {
                DSShop.ECheckBuyStat.HasLimit => 491,
                DSShop.ECheckBuyStat.MatNotEnough => 490,
                DSShop.ECheckBuyStat.GoodsNotEnough => 938,
                _ => 0
            };
            if (reason > 0) text.Detail(OwnedGameText.UiWord((EUIWordID)reason));
        }
        if (details && popup?.ShowCostItems.Value == true) Costs(text, popup.CostItems.ValueList);
        return goods;
    }

    private static object? Weapon(ServiceText text, GSUIPage page, DSWeaponBuild data, bool details)
    {
        var selected = data.EquipDetailCompare.SelectEquipDetail;
        if (selected == null || !selected.CanVisable.Value || !selected.Visable.Value) return null;
        var active = data.ItemPanel?.InnerActiveItem.Value;
        if (active != null && active.EquipId.Value != selected.ItemId.Value &&
            data.WeaponBuildPageType.Value == EWeaponBuildPageType.ScrollList) return null;
        bool prepare = Field(page, "EquipDetailCompareCommDStore") is DSEquipDetailCompareComm state &&
            state.PrepareBuild.Value;
        return Equipment(text, selected, "weapon", prepare, details);
    }

    private static object? Armor(ServiceText text, DSEquipBuild data, bool details)
    {
        var item = data.ItemPanelDS.ActiveItem.Value;
        var selected = data.EquipDetailCompare.SelectEquipDetail;
        if (item == null || item.Uid == 0 || !ReferenceEquals(item, data.ItemPanelDS.InnerActiveItem.Value) ||
            !selected.CanVisable.Value || !selected.Visable.Value || selected.Uid.Value != item.Uid) return null;
        return Equipment(text, selected, "armor", false, details) == null ? null : item;
    }

    private static object? Equipment(ServiceText text, DSEquipDetail selected, string mode, bool prepare, bool details)
    {
        string name = Name(selected.ItemId.Value);
        if (name.Length == 0) return null;
        text.Heading(mode, FocusReader.Join(name, text.Format(prepare ? "prepare" : "preview")));
        if (details)
        {
            text.Level(selected.CurLevel.Value, selected.MaxLevel.Value);
            Costs(text, selected.KeyCostItemList.ValueList);
            Costs(text, selected.CostItemList.ValueList);
        }
        return selected;
    }

    private static object? Recipe(ServiceText text, GSUIPage page, DSMedicineRecipe data, bool details)
    {
        bool confirm = !data.IsPrescriptionPage.Value;
        var active = data.ItemPanelDS.ActiveItem.Value;
        if (!confirm && (active == null || active.ItemId != data.TargetRecipeItem.ItemId.Value ||
            !ReferenceEquals(active, data.ItemPanelDS.InnerActiveItem.Value))) return null;
        return Medicine(text, page, data.RecipeDetail, data.TargetRecipeItem, true, confirm, details);
    }

    private static object? Alchemy(ServiceText text, GSUIPage page, DSAlchemy data, bool details)
    {
        var state = data.AlchemyState.Value;
        if (state == EAlchemyState.Reset)
        {
            text.Heading("reset", Text(page, "TxtResetNum"));
            return data.ResetItem;
        }
        if (state is not (EAlchemyState.Cook or EAlchemyState.Start)) return null;
        return Medicine(text, page, data.RecipeDetail, data.TargetRecipeItem, false, state == EAlchemyState.Cook, details);
    }

    private static object? Medicine(ServiceText text, GSUIPage page, DSRecipeDetail detail, DSMedicineSecConfirm popup,
        bool prescription, bool confirm, bool details)
    {
        int id = detail.RecipeId.Value;
        if (id <= 0 || popup.ItemId.Value != id || confirm && !popup.CanInput.Value) return null;
        int target = GameDBRuntime.GetItemRecipeDesc(id)?.TargetItem?.Id ?? 0;
        string name = Name(target);
        if (name.Length == 0) return null;
        var view = Field(page, "RecipeDetail");
        string title = Text(view, "TxtRecipeTitle");
        if (title.Length > 0 && title != name) return null;
        text.Medicine(name, prescription, confirm, popup.QuantitySelector.MaxNum.Value, popup.QuantitySelector.Num.Value);
        if (details)
        {
            text.Detail(Text(view, "TxtRecipeEffectDesc"));
            Material(text, confirm ? popup.MoneyCostItem : detail.MoneyCostItem);
            if (confirm && popup.ShowCostItems.Value) Costs(text, popup.CostItems.ValueList);
            else if (!confirm) Costs(text, detail.MaterialList.ValueList);
        }
        return detail;
    }
}
