using System.Collections.Generic;
using UnrealEngine.UMG;

public sealed class TestRoot : UUserWidget
{
    public readonly Dictionary<string, UWidget> Fields = new();
    public string Name = "Root";
    public override object GetFName() => Name;
}

public sealed class GSUIBiProp<T>
{
    public GSUIBiProp(T value) => Value = value;
    public T Value { get; set; }
}

/// <summary>配置表条目替身（字段/属性名与游戏 ResB1.WineDesc / HuluDesc / ItemOne 对齐）。</summary>
public sealed class ItemOne
{
    public int Id { get; set; }
    public int Num { get; set; }
}

public sealed class WineConfig
{
    int _itemListCount;
    public int Id { get; set; }
    public int NextId { get; set; }
    public bool ThrowOnItemListCount { get; set; }

    public int ItemListCount
    {
        get
        {
            if (ThrowOnItemListCount) throw new InvalidOperationException("simulated ItemListCount read failure");
            return _itemListCount;
        }
        set => _itemListCount = value;
    }

    public List<ItemOne> CostItem { get; } = new();
}

public sealed class HuluConfig
{
    public int Id { get; set; }
    public int NextId { get; set; }
    public List<ItemOne> CostItem { get; } = new();
}

public sealed class BrewWorld
{
    public static BrewWorld? Current;

    readonly Dictionary<int, WineConfig> _wines = new();
    readonly Dictionary<int, HuluConfig> _hulus = new();
    readonly Dictionary<int, ItemDesc> _items = new();
    readonly Dictionary<int, EquipDesc> _equips = new();
    readonly HashSet<int> _throwWine = new();
    readonly HashSet<int> _throwHulu = new();

    public readonly UIManager UI = new();
    public readonly PlayerBag Bag = new();

    public BrewWorld()
    {
        Current = this;
        TestLog.Reset();
        GameState.Reset();
        GSG.UIMgr = UI;
        GSG.GamePlayer = new GamePlayer { BagHelper = Bag };
    }

    public void DisconnectBag() => GSG.GamePlayer = new GamePlayer { BagHelper = null };

    public WineConfig AddWine(int id, string name, int nextId, int count, params (int Id, int Num)[] costs)
    {
        var cfg = new WineConfig { Id = id, NextId = nextId, ItemListCount = count };
        foreach (var (cid, num) in costs) cfg.CostItem.Add(new ItemOne { Id = cid, Num = num });
        _wines[id] = cfg;
        _items[id] = new ItemDesc { Name = name, Quality = 3, EffectDesc = name + "的效果" };
        return cfg;
    }

    public HuluConfig AddHulu(int id, string name, int nextId, params (int Id, int Num)[] costs)
    {
        var cfg = new HuluConfig { Id = id, NextId = nextId };
        foreach (var (cid, num) in costs) cfg.CostItem.Add(new ItemOne { Id = cid, Num = num });
        _hulus[id] = cfg;
        _equips[id] = new EquipDesc { EquipName = name };
        _items[id] = new ItemDesc { Name = name, Quality = 2, EffectDesc = name + "的效果" };
        return cfg;
    }

    public void AddItem(int id, string name, int quality = 1, string? effect = null)
        => _items[id] = new ItemDesc { Name = name, Quality = quality, EffectDesc = effect };

    public void AddEquip(int id, string name) => _equips[id] = new EquipDesc { EquipName = name };

    public void ThrowWineDesc(int id) => _throwWine.Add(id);
    public void ThrowHuluDesc(int id) => _throwHulu.Add(id);

    public WineConfig? GetWine(int id)
    {
        if (_throwWine.Contains(id)) throw new InvalidOperationException("simulated GetWineDesc failure: " + id);
        return _wines.TryGetValue(id, out var v) ? v : null;
    }

    public HuluConfig? GetHulu(int id)
    {
        if (_throwHulu.Contains(id)) throw new InvalidOperationException("simulated GetHuluDesc failure: " + id);
        return _hulus.TryGetValue(id, out var v) ? v : null;
    }

    public ItemDesc? GetItem(int id) => _items.TryGetValue(id, out var v) ? v : null;
    public EquipDesc? GetEquip(int id) => _equips.TryGetValue(id, out var v) ? v : null;
    public string? ItemName(int id) => GetItem(id)?.Name;
    public string? ItemEffect(int id) => GetItem(id)?.EffectDesc;
    public string? EquipName(int id) => GetEquip(id)?.EquipName;
}

/// <summary>升阶格子的 DataStore 替身：运行时类型名必须是正式 BagItemTracker 分派认得的 DSRoleEquip / DSRoleWine。</summary>
public sealed class DSRoleEquip
{
    public DSRoleEquip(int equipId, ulong uid)
    {
        EquipId = equipId;
        Uid = uid;
    }

    public int EquipId { get; }
    public ulong Uid { get; }
}

public sealed class DSRoleWine
{
    public DSRoleWine(int wineId, ulong uid)
    {
        WineId = wineId;
        Uid = uid;
    }

    public int WineId { get; }
    public ulong Uid { get; }
}

public sealed class FakePlaceholder
{
}

public sealed class FakeEntry
{
    public object? DataStore;
}

public sealed class FakeTileView
{
    public readonly List<object> Items = new();
    public int Columns = 4;
    public int GetIndexForItem(object entry) => Items.IndexOf(entry);
    public int GetColumnNum() => Columns;
}

public sealed class FakeEntryWidget : UUserWidget
{
    public object? CurEntryItemObj;
}

public sealed class NoEntryWidget : UUserWidget
{
}

// ── 详情/材料数据对象：字段名与 B1UI.GSUI.DSUpgradeDetail / DSCostItem 对齐 ──

public sealed class FakeEffectDesc
{
    public GSUIBiProp<string>? EffectDesc = new("");
}

public sealed class FakeCostItem
{
    public GSUIBiProp<int>? ItemId = new(0);
    public GSUIBiProp<int>? CostNum = new(0);
    public GSUIBiProp<int>? OwnNum = new(0);
    public GSUIBiProp<bool>? IsEnough = new(false);
    public GSUIBiProp<bool>? Visable = new(true);
    public GSUIBiProp<bool>? CanVisable = new(true);
    public GSUIBiProp<bool>? IsShowUnkownItem = new(true);
}

public sealed class DSGourdDetail
{
    public GSUIBiProp<int>? ItemId = new(0);
    public GSUIBiProp<ulong>? Uid = new(0UL);
    public GSUIBiProp<string>? DetailActionType = new("Hide");
    public List<FakeCostItem>? CostItemList = new();
    public GSUIBiProp<List<FakeEffectDesc>>? EffectDescList = new(new());
    public GSUIBiProp<int>? CurLevel = new(1);
    public GSUIBiProp<int>? MaxLevel = new(1);
}

public sealed class DSWineDetail
{
    public GSUIBiProp<int>? ItemId = new(0);
    public GSUIBiProp<ulong>? Uid = new(0UL);
    public GSUIBiProp<string>? DetailActionType = new("Hide");
    public List<FakeCostItem>? CostItemList = new();
    public GSUIBiProp<List<FakeEffectDesc>>? EffectDescList = new(new());
    public GSUIBiProp<DSRoleWine?>? BagWine = new(null);
    public GSUIBiProp<int>? CurLevel = new(1);
    public GSUIBiProp<int>? MaxLevel = new(1);
}

public sealed class DSHuluStrength
{
    public SelectionPanel? HuluItemPanelDS;
    public DSGourdDetail? GourdDetail;
}

public sealed class DSWineStrength
{
    public SelectionPanel? WineItemPanelDS;
    public DSWineDetail? WineDetail;
}

public sealed class UIHuluStrength : B1UI.GSUI.GSUIPage
{
    public DSHuluStrength DataStore = new();
    public FakeTileView TileView = new();
}

public sealed class UIWineStrength : B1UI.GSUI.GSUIPage
{
    public DSWineStrength DataStore = new();
    public FakeTileView TileView = new();
}

public sealed class UISoakingMain : B1UI.GSUI.GSUIPage
{
    public object DataStore = new();
}

/// <summary>其他页面复用同一 BI_GearItem_Forge_C 控件类：这里没有升阶页类型名。</summary>
public sealed class OtherPage : B1UI.GSUI.GSUIPage
{
    public DSWineStrength DataStore = new();
}
