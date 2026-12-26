using System.Reflection;
using B1UI.GSUI;
using CraftFocusCheck;
using WkAccess.A11yMod;
using WkAccess.BM.UI;

public sealed class DSRoleEquip
{
    public int EquipId;
    public ulong Uid;
    public DSRoleEquip(int equipId, ulong uid) { EquipId = equipId; Uid = uid; }
}

public sealed class DSBuildEquipItem
{
    public GSUIBiProp<int> EquipId = new(0);
    public GSUIBiProp<bool> IsBuild = new(false);
    public GSUIBiProp<ulong> CurEquipUid = new(0UL);
}

public sealed class FakeEntry
{
    public object? DataStore;
}

public sealed class FakeCell : UnrealEngine.UMG.UUserWidget
{
    public FakeEntry? CurEntryItemObj;
}

public sealed class FakeTileView
{
    public readonly List<object> Items = new();
    public int Columns = 4;
    public int GetIndexForItem(object entry) => Items.IndexOf(entry);
    public int GetColumnNum() => Columns;
}

public sealed class EquipPanel
{
    public GSUIBiProp<DSRoleEquip?> InnerActiveItem = new(null);
    public GSUIBiProp<DSRoleEquip?> ActiveItem = new(null);
}

public sealed class WeaponPanel
{
    public GSUIBiProp<DSBuildEquipItem?> InnerActiveItem = new(null);
    public GSUIBiProp<DSBuildEquipItem?> ActiveItem = new(null);
}

public sealed class UITalentMain : GSUIPage
{
    public object? DataStore;
}

public sealed class UIWineStrength : GSUIPage
{
    public object? DataStore;
}

public sealed class UIHuluStrength : GSUIPage
{
    public object? DataStore;
}

public sealed class UISoulSkillStrength : GSUIPage
{
    public object? DataStore;
}

public sealed class TestWorld : IDisposable
{
    public readonly List<string> EquipSaid = new();
    public readonly List<string> WeaponSaid = new();
    readonly Action<string> _onEquip;
    readonly Action<string> _onWeapon;

    public TestWorld()
    {
        EquipBuildAnnouncer.Stop();
        WeaponBuildAnnouncer.Stop();
        GSG.UIMgr = new UIManagerStub();
        GSG.GamePlayer = new GamePlayerStub();
        GameDBRuntime.ClearAll();
        DSEquipBuild.CanEquipBuildResult = true;
        DSEquipBuild.ThrowOnCanEquipBuild = false;
        DSEquipBuild.CanEquipBuildCalls = 0;
        var store = ShareDStoreRef<DSSpellDetail>.GetRefInstance().GetInstance();
        store.CurSelectedSpell.Value = null;
        store.CurSelectedTalent.Value = null;
        CraftFocus.DetailUpdatesObserved = true;
        TestLog.Reset();
        _onEquip = text => EquipSaid.Add(text);
        _onWeapon = text => WeaponSaid.Add(text);
        EquipBuildAnnouncer.OnAnnounce += _onEquip;
        WeaponBuildAnnouncer.OnAnnounce += _onWeapon;
    }

    public void Dispose()
    {
        EquipBuildAnnouncer.OnAnnounce -= _onEquip;
        WeaponBuildAnnouncer.OnAnnounce -= _onWeapon;
        EquipBuildAnnouncer.Stop();
        WeaponBuildAnnouncer.Stop();
    }

    public void Item(int id, string name, string? effect = null)
        => GameDBRuntime.Items[id] = new ItemDescConfig { Id = id, Name = name, EffectDesc = effect };

    public void AddEquip(int id, string name, string? tier = null, string? attr = null,
        string? suit = null, string? effect = null)
        => GameDBRuntime.Equips[id] = new EquipDescConfig
        {
            Id = id,
            EquipName = name,
            Tier = tier,
            AttrText = attr,
            SuitText = suit,
            EquipEffectDesc = effect,
        };

    public EquipStage Equip()
    {
        var stage = new EquipStage();
        GSG.UIMgr!.Top = stage.Page;
        return stage;
    }

    public WeaponStage Weapon()
    {
        var stage = new WeaponStage();
        GSG.UIMgr!.Top = stage.Page;
        return stage;
    }

    public SpellStage Spell(int id, FakeSpellType type, string name, string? brief, string? desc,
        string? inputDesc = null, int passive = 0, params float[] energy)
    {
        GameDBRuntime.Items[id] = new ItemDescConfig
        {
            Id = id,
            Name = name,
            BriefDesc = brief,
            Desc = desc,
            Quality = 2,
        };
        GameDBRuntime.Spells[id] = new SpellDescConfig
        {
            Name = name,
            Type = type,
            IsPassive = passive,
            FloatParam = energy.Length == 0 ? new List<float>() : energy.ToList(),
            InputDesc = inputDesc,
        };
        var store = ShareDStoreRef<DSSpellDetail>.GetRefInstance().GetInstance();
        store.CurSelectedSpell.Value = new SelectedSpellRef { SpellId = new IntValue { Value = id } };
        var page = new UITalentMain { Root = null, DataStore = new { ShowType = "SpellConfig" } };
        GSG.UIMgr!.Top = page;
        return new SpellStage(page, id);
    }
}

public sealed class SpellStage
{
    public readonly UITalentMain Page;
    public readonly int Id;
    public SpellStage(UITalentMain page, int id) { Page = page; Id = id; }
    public string? ReadDetail() => SpellBuildAnnouncer.GetCurrentDescription();
}

public sealed class EquipStage
{
    public readonly UIEquipBuild Page = new();
    public readonly EquipPanel Panel = new();
    public readonly FakeTileView Tile = new();
    public DSEquipBuild Ds => Page.DataStore;
    public DSEquipDetail Select => Ds.EquipDetailCompare.SelectEquipDetail;
    public DSEquipDetail Compare => Ds.EquipDetailCompare.CompareEquipDetail;

    public EquipStage()
    {
        Ds.ItemPanelDS = Panel;
        Page.TileView = Tile;
    }

    public void ResetDetail(DSEquipDetail detail, int id, ulong uid, string? action = "LongPressAction", bool? unlock = true)
    {
        detail.GoodsId = new GSUIBiProp<int>(id);
        detail.ItemId = new GSUIBiProp<int>(id);
        detail.Uid = new GSUIBiProp<ulong>(uid);
        detail.IsUnlock = unlock.HasValue ? new GSUIBiProp<bool>(unlock.Value) : null!;
        detail.DetailActionType = action == null ? null! : new GSUIBiProp<string>(action);
        detail.IsInRole = false;
        detail.CostItemList = new GSUIBiList<DSCostItem>();
        detail.KeyCostItemList = new GSUIBiList<DSCostItem>();
    }

    public void ResetSelect(int id, ulong uid, string? action = "LongPressAction", bool? unlock = true)
        => ResetDetail(Select, id, uid, action, unlock);
    public void ResetCompare(int id, ulong uid, string? action, bool? unlock)
        => ResetDetail(Compare, id, uid, action, unlock);

    public FakeCell MakeCell(int id, ulong uid)
    {
        var cell = new FakeCell { CurEntryItemObj = new FakeEntry { DataStore = new DSRoleEquip(id, uid) } };
        Tile.Items.Add(cell.CurEntryItemObj!);
        return cell;
    }

    public static DSRoleEquip Goods(FakeCell cell) => (DSRoleEquip)cell.CurEntryItemObj!.DataStore!;

    public void PointSelection(FakeCell cell, bool inner = true, bool active = true)
    {
        if (inner) Panel.InnerActiveItem.Value = Goods(cell);
        if (active) Panel.ActiveItem.Value = Goods(cell);
    }

    public void Focus(FakeCell cell)
    {
        PointSelection(cell);
        EquipBuildAnnouncer.NotifyCellFocus(cell);
    }

    public void Finalize() => TestHooks.EquipDetailUpdated(Select);

    public DSCostItem AddCost(int id, int cost, int own, bool? enough = null, bool visible = true,
        bool showUnknown = true, bool? isVisibleFlag = null, bool key = false)
    {
        var row = new DSCostItem
        {
            ItemId = new GSUIBiProp<int>(id),
            CostNum = new GSUIBiProp<int>(cost),
            OwnNum = new GSUIBiProp<int>(own),
            IsEnough = new GSUIBiProp<bool>(enough ?? (own >= cost)),
            CanVisable = new GSUIBiProp<bool>(visible),
            Visable = new GSUIBiProp<bool>(isVisibleFlag ?? visible),
            IsShowUnkownItem = new GSUIBiProp<bool>(showUnknown),
        };
        (key ? Select.KeyCostItemList : Select.CostItemList).ValueList.Add(row);
        return row;
    }

    public static void AdvanceClock(int milliseconds)
    {
        var field = typeof(EquipBuildAnnouncer).GetField("_lastCellAnnounceTick",
            BindingFlags.NonPublic | BindingFlags.Static)!;
        int old = (int)field.GetValue(null)!;
        field.SetValue(null, old - milliseconds);
    }
}

public sealed class WeaponStage
{
    public readonly UIWeaponBuild Page = new();
    public readonly WeaponPanel Panel = new();
    public DSWeaponBuild Ds => Page.DataStore;
    public DSEquipDetail Select => Ds.EquipDetailCompare.SelectEquipDetail;
    public DSEquipDetail Compare => Ds.EquipDetailCompare.CompareEquipDetail;

    public WeaponStage() => Ds.ItemPanel = Panel;

    public void ResetDetail(DSEquipDetail detail, int id, ulong uid, string? action = "LongPressAction", bool? unlock = true)
    {
        detail.GoodsId = new GSUIBiProp<int>(id);
        detail.ItemId = new GSUIBiProp<int>(id);
        detail.Uid = new GSUIBiProp<ulong>(uid);
        detail.IsUnlock = unlock.HasValue ? new GSUIBiProp<bool>(unlock.Value) : null!;
        detail.DetailActionType = action == null ? null! : new GSUIBiProp<string>(action);
        detail.IsInRole = Ds.IsInRole;
        detail.CostItemList = new GSUIBiList<DSCostItem>();
        detail.KeyCostItemList = new GSUIBiList<DSCostItem>();
    }

    public void ResetSelect(int id, ulong uid, string? action = "LongPressAction", bool? unlock = true)
        => ResetDetail(Select, id, uid, action, unlock);
    public void ResetCompare(int id, ulong uid, string? action = "CostNotEnough", bool? unlock = true)
        => ResetDetail(Compare, id, uid, action, unlock);

    public void Built() => WeaponBuildAnnouncer.NotifyPageBuilt(Page);

    public DSBuildEquipItem Candidate(int id, ulong curUid = 0, bool isBuilt = false, bool inner = true, bool active = true)
    {
        var item = new DSBuildEquipItem
        {
            EquipId = new GSUIBiProp<int>(id),
            IsBuild = new GSUIBiProp<bool>(isBuilt),
            CurEquipUid = new GSUIBiProp<ulong>(curUid),
        };
        if (inner) Panel.InnerActiveItem.Value = item;
        if (active) Panel.ActiveItem.Value = item;
        return item;
    }

    public void Selection() => WeaponBuildAnnouncer.NotifySelectionChanged(Page);
    public void Finalize() => TestHooks.WeaponDetailUpdated(Select);
    public void PageType(int type)
    {
        Ds.WeaponBuildPageType.Value = type;
        WeaponBuildAnnouncer.NotifyPageTypeChanged(Page);
    }

    public DSCostItem AddCost(int id, int cost, int own, bool? enough = null, bool visible = true,
        bool showUnknown = true, bool? isVisibleFlag = null, bool key = false)
    {
        var row = new DSCostItem
        {
            ItemId = new GSUIBiProp<int>(id),
            CostNum = new GSUIBiProp<int>(cost),
            OwnNum = new GSUIBiProp<int>(own),
            IsEnough = new GSUIBiProp<bool>(enough ?? (own >= cost)),
            CanVisable = new GSUIBiProp<bool>(visible),
            Visable = new GSUIBiProp<bool>(isVisibleFlag ?? visible),
            IsShowUnkownItem = new GSUIBiProp<bool>(showUnknown),
        };
        (key ? Select.KeyCostItemList : Select.CostItemList).ValueList.Add(row);
        return row;
    }
}

/// <summary>
/// 修前对照构建（PRECHANGE）只把原三钩与原始 Announcer 链接进来，后者没有新详情完成入口；
/// 测试里的“本轮详情完成”调用因此无动作。正式/故障/修后构建直接调用真实新入口。
/// </summary>
public static class TestHooks
{
    public static void EquipDetailUpdated(object? detail)
    {
#if !PRECHANGE
        EquipBuildAnnouncer.NotifyDetailUpdated(detail);
#endif
    }

    public static void WeaponDetailUpdated(object? detail)
    {
#if !PRECHANGE
        WeaponBuildAnnouncer.NotifyDetailUpdated(detail);
#endif
    }
}
