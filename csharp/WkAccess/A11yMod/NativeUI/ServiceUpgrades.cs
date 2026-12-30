using static WkAccess.A11yMod.NativeUI.StartupWidgets;
using System.Collections;
namespace WkAccess.A11yMod.NativeUI;

internal sealed partial class ServicePages
{
    private static object? Wine(ServiceText text, GSUIPage page, DSWineStrength data, bool details)
    {
        var item = data.WineItemPanelDS.ActiveItem.Value;
        if (item == null || !ReferenceEquals(item, data.WineItemPanelDS.InnerActiveItem.Value)) return null;
        return Upgrade(text, page, item, item.WineId, data.WineDetail, "wine", details);
    }

    private static object? Gourd(ServiceText text, GSUIPage page, DSHuluStrength data, bool details)
    {
        var item = data.HuluItemPanelDS.ActiveItem.Value;
        if (item == null || !ReferenceEquals(item, data.HuluItemPanelDS.InnerActiveItem.Value) ||
            item.Uid != data.GourdDetail.Uid.Value) return null;
        return Upgrade(text, page, item, item.EquipId, data.GourdDetail, "hulu", details);
    }

    private static object? Spirit(ServiceText text, GSUIPage page, DSSoulSkillStrength data, bool details)
    {
        var item = data.ItemPanelDS.ActiveItem.Value;
        if (item == null || !ReferenceEquals(item, data.ItemPanelDS.InnerActiveItem.Value) ||
            item.Uid != data.RZDDetail.Uid.Value) return null;
        return Upgrade(text, page, item, item.SoulSkillId, data.RZDDetail, "soul", details);
    }

    private static object? Upgrade(ServiceText text, GSUIPage page, object item, int id,
        DSUpgradeDetail detail, string mode, bool details)
    {
        if (id <= 0 || detail.ItemId.Value != id || !detail.CanVisable.Value || !detail.Visable.Value) return null;
        string name = Name(id);
        if (name.Length == 0) return null;
        text.Heading(mode, name);
        if (details)
        {
            text.Level(detail.CurLevel.Value, detail.MaxLevel.Value);
            var view = Field(page, mode == "soul" ? "RZDDetail" : mode == "wine" ? "WineDetail" : "GourdDetail");
            if (mode == "soul")
            {
                text.Detail(Text(view, "TxtSkillName"));
                text.Detail(Text(view, "TxtSkillDesc"));
            }
            else text.Detail(Text(view, mode == "wine" ? "TxtWineDesc" : "TxtHuluDesc"));
            if (detail.EffectDescList.Value is { } effects)
                foreach (var effect in effects) text.Detail(effect.EffectDesc.Value?.ToString());
            Costs(text, detail.CostItemList.ValueList);
        }
        return item;
    }

    private static object? Collect(ServiceText text, GSUIPage page, DSSoulSkillCollect data, bool details)
    {
        var selected = data.ItemPanelDS.InnerActiveItem.Value;
        if (selected == null || selected.SoulSkillId <= 0) return null;
        string name = Text(page, "TxtItemName");
        if (name.Length == 0 || Name(selected.SoulSkillId) != name) return null;
        text.Heading("collect", name);
        return selected;
    }

    // The concrete VIMaterialDesc<T> is internal. GetBUIButton returns the existing button.
    private static bool IsButton(object? view, object button) => view != null &&
        ReferenceEquals(view.GetType().GetMethod("GetBUIButton", Type.EmptyTypes)?.Invoke(view, null), button);

    private static object? Soaking(ServiceText text, GSUIPage page, DSSoakingMain data, bool details)
    {
        if (data.ShowType.Value is ESoakingShowType.MatConfig or ESoakingShowType.WineConfig)
        {
            var item = data.ItemPanelDS.InnerActiveItem.Value;
            if (item?.Item == null || item.Item.ItemId <= 0 || !ReferenceEquals(item, data.ItemPanelDS.ActiveItem.Value))
                return null;
            bool mat = data.ShowType.Value == ESoakingShowType.MatConfig;
            DSDetailBase panel = mat ? data.MatDetail : data.WineDetail;
            if (panel.ItemId.Value != item.Item.ItemId || panel.Uid.Value != item.Uid || !panel.CanVisable.Value ||
                !panel.Visable.Value) return null;
            string name = Name(item.Item.ItemId);
            if (name.Length == 0) return null;
            text.Heading(mat ? "matChoice" : "wineChoice", name);
            // MatDetail is a separately hosted view. Never fall back to the main page text.
            if (details && mat) Mat(text, page, "MatDetail", name);
            if (details && !mat) text.Detail(Text(Field(page, "WineDetail"), "TxtWineDesc"));
            return item;
        }
        if (data.ShowType.Value != ESoakingShowType.MainPage ||
            Field(page, "SoakingDStore") is not DSSoaking main || page.GetFocusWidgetBtn() is not { } button ||
            !Visible(button) || Field(page, "MaterialDescList") is not IList items) return null;
        bool wine = IsButton(Field(page, "WineDesc"), button);
        var current = main.SteepWineData.RealItem.Value;
        string drink = current == null ? "" : Name(current.WineId);
        if (drink.Length > 0)
        {
            if (wine) text.Heading("drink", drink);
            else if (details) text.Detail(FocusReader.Join(text.Format("drink"), drink));
        }
        for (int i = 0; i < main.SteepDataList.Count && i < items.Count; i++)
        {
            var slot = main.SteepDataList[i];
            if (!slot.Visable.Value) continue;
            bool focused = !wine && IsButton(items[i], button);
            if (!focused && !details) continue;
            var equipped = slot.RealItem.Value;
            string name = equipped == null ? "" : Name(equipped.Item.ItemId);
            if (equipped != null && name.Length == 0) continue;
            text.Slot(i + 1, name, focused);
            if (focused && details && equipped != null && data.MatSlotDetail.ItemId.Value == equipped.Item.ItemId &&
                data.MatSlotDetail.Uid.Value == equipped.Uid) Mat(text, page, "MatSlotDetail", name);
        }
        return button;
    }

    private static void Mat(ServiceText text, GSUIPage page, string host, string name)
    {
        var view = Field(page, host);
        if (Text(view, "TxtName") != name) return;
        text.Detail(Text(view, "TxtTier"));
        text.Detail(Text(view, "TxtEffectDesc"));
    }

    private static object? Farm(ServiceText text, GSUIPage page, DSFarm data, bool details)
    {
        if (data.IsDisplaySeedInfo.Value)
        {
            var button = page.GetFocusWidgetBtn();
            if (!Visible(button) || Field(page, "SeedItemList") is not List<VISeedItem> seeds) return null;
            foreach (var seed in seeds)
            {
                if (!ReferenceEquals(button, seed.GetBUIButton())) continue;
                string name = Text(seed, "TxtName");
                if (name.Length == 0) return null;
                text.Heading("seed", name);
                if (details) text.Detail(Text(seed, "TxtDesc"));
                return seed;
            }
            return null;
        }
        if (data.CurFarmFocusType.Value == EFarmFocusType.LongPressButton)
        {
            text.Heading("harvest", Text(page, "LongButtonTxt"));
            if (Field(page, "IsFarmEmpty") is bool empty) text.Detail(text.Format(empty ? "unavailable" : "available"));
            text.Detail(Text(page, "TxtNumAllOutput"));
            return data.BtnLongPress;
        }
        if (data.CurFarmFocusType.Value is not (EFarmFocusType.MedicineItem or EFarmFocusType.MedicineItemZero))
            return null;
        var active = data.ItemPanelDS.ActiveItem.Value;
        if (active == null || active.ItemId <= 0 || !ReferenceEquals(active, data.ItemPanelDS.InnerActiveItem.Value) ||
            data.SelectedItemOutputNum.Value != active.Num) return null;
        string crop = Text(page, "TxtName");
        if (crop.Length == 0 || Name(active.ItemId) != crop) return null;
        text.Crop(crop, data.SelectedItemNumOwn.Value, data.SelectedItemOutputNum.Value, data.SelectedItemOutputMax.Value);
        if (details) text.Detail(Text(page, "TxtEffectDesc"));
        return active;
    }
}
