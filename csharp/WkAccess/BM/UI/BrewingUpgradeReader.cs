using System.Collections;
using System.Globalization;
using System.Reflection;
using UnrealEngine.UMG;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;

namespace WkAccess.BM.UI;

/// <summary>
/// 申猴升阶页（UIHuluStrength / UIWineStrength）的局部数据读取（AD659 功能 02、03）。
/// 这里只把游戏对象上的事实读成普通数据：页面种类、格子物品编号/实例 UID、
/// 详情身份与 DetailActionType、配置 NextId/ItemListCount、可见材料行、背包能否升阶。
/// 不决定是否播报，也不拼句子——那部分在 A11yMod 的 PageBrewingUpgradePolicy。
/// 所有读取都是一次性反射读数，不缓存、不订阅、不建定时器。
/// </summary>
public static class BrewingUpgradeReader
{
    static readonly BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Instance | BindingFlags.FlattenHierarchy;

    /// <summary>当前栈顶页面种类（以正式页面的运行时类型名为准）。</summary>
    public static BrewingPageKind CurrentPageKind()
    {
        try
        {
            var top = GSG.UIMgr?.GetStackTopUIPage();
            return top?.GetType().Name switch
            {
                "UIHuluStrength" => BrewingPageKind.HuluStrength,
                "UIWineStrength" => BrewingPageKind.WineStrength,
                "UISoakingMain" => BrewingPageKind.Soaking,
                _ => BrewingPageKind.None,
            };
        }
        catch { return BrewingPageKind.None; }
    }

    /// <summary>
    /// 读取当前聚焦升阶格子的完整升阶事实。
    /// 当前格子（CurEntryItemObj.DataStore）是身份与物品编号的第一来源；
    /// 详情只有在物品编号一致（葫芦还要求实例 UID 一致）时才标为 DetailConfirmed。
    /// 非升阶页、空格、占位或读不到物品编号时返回 null（策略层保持原播报）。
    /// </summary>
    public static BrewingUpgradeFacts? ReadUpgradeFacts(UUserWidget focusWidget)
    {
        try
        {
            var page = CurrentPageKind();
            if (page != BrewingPageKind.HuluStrength && page != BrewingPageKind.WineStrength) return null;

            var row = BagItemTracker.TryGetEntryDataStore(focusWidget);
            if (row == null) return null;
            var itemId = BagItemTracker.TryGetIdFromDataStore(row);
            if (itemId <= 0) return null;
            var uid = ReadUlong(row, "Uid") ?? 0UL;

            var top = GSG.UIMgr?.GetStackTopUIPage();
            var pageDataStore = ReadField(top, "DataStore");
            var detailName = page == BrewingPageKind.HuluStrength ? "GourdDetail" : "WineDetail";
            var detail = ReadField(pageDataStore, detailName);
            var detailItemId = ReadInt(detail, "ItemId") ?? 0;
            var detailUid = ReadUlong(detail, "Uid") ?? 0UL;
            var action = ReadActionName(detail);

            var confirmed = DetailBelongsTo(detail, detailItemId, itemId, detailUid, uid, page);

            object? config = null;
            try
            {
                config = page == BrewingPageKind.HuluStrength
                    ? GameDBRuntime.GetHuluDesc(itemId)
                    : GameDBRuntime.GetWineDesc(itemId);
            }
            catch { config = null; }

            var nextId = 0;
            var nextReadable = false;
            if (config != null)
            {
                var read = ReadInt(config, "NextId");
                if (read.HasValue)
                {
                    nextId = read.Value;
                    nextReadable = true;
                }
            }
            var configKnown = config != null && nextReadable;

            object? nextConfig = null;
            if (configKnown && nextId > 0)
            {
                try
                {
                    nextConfig = page == BrewingPageKind.HuluStrength
                        ? GameDBRuntime.GetHuluDesc(nextId)
                        : GameDBRuntime.GetWineDesc(nextId);
                }
                catch { nextConfig = null; }
            }
            var nextKnown = configKnown && nextId > 0 && nextConfig != null;

            var bag = GSG.GamePlayer?.BagHelper;
            var bagReadable = bag != null;
            bool? canUpgrade = null;
            if (bag != null)
            {
                try
                {
                    // UID 查不到时游戏也返回 false，不能据此宣称缺料。
                    if (page == BrewingPageKind.HuluStrength && uid != 0 && bag.GetEquipIdByUid(uid) != itemId)
                        return null;
                    canUpgrade = page == BrewingPageKind.HuluStrength
                        ? (uid != 0 ? bag.CheckHuluCanUpgrade(uid) : bag.CheckHuluCanUpgrade(itemId))
                        : bag.CheckWineCanUpgrade(itemId);
                }
                catch { canUpgrade = null; }
            }

            var costs = new List<BrewingCostFacts>();
            var costsMatchConfig = false;
            if (confirmed && configKnown)
            {
                var configured = ReadConfiguredCosts(config);

                var costList = EnumerateList(ReadMember(detail, "CostItemList"));
                foreach (var rowCost in costList)
                {
                    costs.Add(ReadCost(rowCost));
                }

                // 只拿与当前物品配置吻合的可见材料行当证据：快速切换时详情可能已经换了 ItemId，
                // 但 DetailActionType / CostItemList 还停留在上一件（游戏用 DelayInvoke 更新）。
                // 行与当前配置的 (Id, Num) 对不上时，不接受整份材料证据，避免把上一件的材料名念出来。
                costsMatchConfig = true;
                foreach (var cost in costs)
                {
                    if (!cost.CanVisable) continue;
                    if (cost.ItemId <= 0 || cost.CostNum <= 0
                        || configured == null || !configured.Contains((cost.ItemId, cost.CostNum)))
                    {
                        costsMatchConfig = false;
                        break;
                    }
                }
            }

            return new BrewingUpgradeFacts
            {
                Page = page,
                ItemId = itemId,
                Uid = uid,
                ConfigKnown = configKnown,
                NextId = nextId,
                NextKnown = nextKnown,
                DetailConfirmed = confirmed,
                DetailAction = confirmed ? action : null,
                BagCanUpgrade = canUpgrade,
                BagReadable = bagReadable,
                CostsMatchConfig = costsMatchConfig,
                Costs = costs,
            };
        }
        catch { return null; }
    }

    // 延迟换格时可见行也可能仍属于上一件，按当前物品的材料编号和需要数核实。
    internal static HashSet<(int Id, int Num)>? DetailCosts(bool wine, int itemId)
    {
        if (itemId <= 0) return null;
        try
        {
            return ReadConfiguredCosts(wine ? GameDBRuntime.GetWineDesc(itemId) : GameDBRuntime.GetHuluDesc(itemId));
        }
        catch { return null; }
    }

    static HashSet<(int Id, int Num)>? ReadConfiguredCosts(object? config)
    {
        if (ReadMember(config, "CostItem") is not IEnumerable rows) return null;
        var items = new HashSet<(int, int)>();
        foreach (var row in rows)
        {
            var id = ReadInt(row, "Id");
            var num = ReadInt(row, "Num");
            if (!id.HasValue || !num.HasValue) return null;
            items.Add((id.Value, num.Value));
        }
        return items;
    }

    // 焦点和 N/Y 共用同一份材料事实。游戏会保留上一件多出的行，仅改变可见性。
    internal static BrewingCostFacts ReadCost(object row)
    {
        int id = ReadInt(row, "ItemId") ?? 0;
        bool showUnknown = ReadBool(row, "IsShowUnkownItem") == true;
        bool? owned = null;
        if (!showUnknown && id > 0)
        {
            try { owned = GSG.GamePlayer?.BagHelper?.FindBagItem(id) != null; }
            catch { }
        }

        string? name = null;
        if (id > 0 && (showUnknown || owned == true))
        {
            try
            {
                name = id == 1002 ? "灵蕴" : BagItemTracker.ResolveItemName(id);
                if (string.IsNullOrWhiteSpace(name)) name = BagItemTracker.ResolveEquipName(id);
            }
            catch { }
        }
        return new BrewingCostFacts
        {
            ItemId = id,
            CostNum = ReadInt(row, "CostNum") ?? 0,
            OwnNum = ReadInt(row, "OwnNum"),
            IsEnough = ReadBool(row, "IsEnough"),
            CanVisable = ReadBool(row, "CanVisable") == true && ReadBool(row, "Visable") == true,
            Name = name,
        };
    }

    /// <summary>按键时先读格子。InnerActiveItem 立即更新，ActiveItem 和详情可能晚一拍。</summary>
    internal static int SelectedId(object top, bool wine, out bool stale)
    {
        var ds = ReadField(top, "DataStore");
        var panel = ReadField(ds, wine ? "WineItemPanelDS" : "HuluItemPanelDS");
        var row = ReadMember(panel, "InnerActiveItem") ?? ReadMember(panel, "ActiveItem");
        var id = BagItemTracker.TryGetIdFromDataStore(row);
        var detail = ReadField(ds, wine ? "WineDetail" : "GourdDetail");
        var detailId = ReadInt(detail, "ItemId") ?? 0;
        var wineId = wine && detail != null ? ReadWineId(detail) : 0;
        stale = row != null && id <= 0;
        if (stale) return 0;
        if (id <= 0)
        {
            // 没有活动格子的旧版页面仍读原详情。两种酒 ID 矛盾时不附加槽位。
            if (detailId > 0 && wineId > 0 && detailId != wineId) return 0;
            return detailId > 0 ? detailId : wineId;
        }

        var page = wine ? BrewingPageKind.WineStrength : BrewingPageKind.HuluStrength;
        stale = !DetailBelongsTo(detail, detailId, id, ReadUlong(detail, "Uid") ?? 0,
                    ReadUlong(row, "Uid") ?? 0, page) || (wine && wineId > 0 && wineId != id);
        return id;
    }

    /// <summary>
    /// 读取当前酒品升阶详情对应的泡酒物槽位事实（功能 02）。
    /// 使用与本次详情相同的酒品编号。空缺或异常的数量不按零处理。
    /// </summary>
    internal static BrewingWineSlotFacts? ReadWineSlotFacts(int itemId)
    {
        if (itemId <= 0) return null;
        try
        {
            object? current = null;
            try { current = GameDBRuntime.GetWineDesc(itemId); }
            catch { current = null; }

            int? currentCount = null;
            int? nextCount = null;
            if (current != null)
            {
                currentCount = ReadInt(current, "ItemListCount");
                var nextId = ReadInt(current, "NextId");
                if (nextId.HasValue && nextId.Value > 0)
                {
                    object? next = null;
                    try { next = GameDBRuntime.GetWineDesc(nextId.Value); }
                    catch { next = null; }
                    if (next != null) nextCount = ReadInt(next, "ItemListCount");
                }
            }

            return new BrewingWineSlotFacts
            {
                Page = BrewingPageKind.WineStrength,
                ItemId = itemId,
                CurrentCount = currentCount >= 0 ? currentCount : null,
                NextCount = nextCount >= 0 ? nextCount : null,
            };
        }
        catch { return null; }
    }

    /// <summary>详情身份核对：物品编号必须一致；焦点有实例 UID 时，葫芦还必须 UID 一致。
    /// 酒品详情被游戏 SetItemId(..., IsClearUid:true) 清掉 Uid，所以酒品只在详情 UID 非零时比对。
    /// </summary>
    static bool DetailBelongsTo(object? detail, int detailItemId, int itemId, ulong detailUid, ulong rowUid,
        BrewingPageKind page)
    {
        if (detail == null || detailItemId <= 0 || detailItemId != itemId) return false;
        if (rowUid == 0) return true;
        if (page == BrewingPageKind.HuluStrength) return detailUid == rowUid;
        return detailUid == 0 || detailUid == rowUid;
    }

    static string? ReadActionName(object? detail)
    {
        try
        {
            var value = ReadMember(detail, "DetailActionType");
            return value?.ToString();
        }
        catch { return null; }
    }

    /// <summary>酒品详情对应的酒 ID：沿用既有 ReadWineIdFromData 的 BagWine.WineId 路径，
    /// 取不到再看详情自身的 ItemId。</summary>
    static int ReadWineId(object detail)
    {
        try
        {
            var bagWine = Unwrap(ReadRawMember(detail, "BagWine"));
            if (bagWine != null)
            {
                var wineId = ReadInt(bagWine, "WineId");
                if (wineId.HasValue && wineId.Value > 0) return wineId.Value;
                var backedId = ReadInt(bagWine, "_WineId");
                if (backedId.HasValue && backedId.Value > 0) return backedId.Value;
            }
        }
        catch { }
        return ReadInt(detail, "ItemId") ?? 0;
    }

    static object? ReadField(object? obj, string name)
    {
        if (obj == null) return null;
        try
        {
            for (var type = obj.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(name,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (field != null) return field.GetValue(obj);
            }
        }
        catch { }
        return null;
    }

    static object? ReadRawMember(object? obj, string name)
    {
        if (obj == null) return null;
        try
        {
            var property = obj.GetType().GetProperty(name, Flags);
            if (property != null && property.GetIndexParameters().Length == 0)
                return property.GetValue(obj);
        }
        catch { }
        try
        {
            for (var type = obj.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(name,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (field != null) return field.GetValue(obj);
            }
        }
        catch { }
        return null;
    }

    static object? ReadMember(object? obj, string name) => Unwrap(ReadRawMember(obj, name));

    static object? Unwrap(object? value)
    {
        for (var depth = 0; depth < 3 && value != null; depth++)
        {
            if (!value.GetType().Name.StartsWith("GSUIBiProp", StringComparison.Ordinal)) break;
            try
            {
                var property = value.GetType().GetProperty("Value", Flags);
                if (property == null || property.GetIndexParameters().Length != 0) return null;
                value = property.GetValue(value);
            }
            catch { return null; }
        }
        return value;
    }

    static int? ReadInt(object? obj, string name)
    {
        try
        {
            var value = ReadMember(obj, name);
            switch (value)
            {
                case int i: return i;
                case long l when l >= int.MinValue && l <= int.MaxValue: return (int)l;
                case uint ui when ui <= int.MaxValue: return (int)ui;
                case ulong ul when ul <= int.MaxValue: return (int)ul;
                case short s: return s;
                case byte b: return b;
                case null: return null;
                default:
                    return int.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                        ? parsed
                        : null;
            }
        }
        catch { return null; }
    }

    static ulong? ReadUlong(object? obj, string name)
    {
        try
        {
            var value = ReadMember(obj, name);
            switch (value)
            {
                case ulong ul: return ul;
                case long l when l >= 0: return (ulong)l;
                case int i when i >= 0: return (ulong)i;
                case uint ui: return ui;
                case null: return null;
                default:
                    return ulong.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                        ? parsed
                        : null;
            }
        }
        catch { return null; }
    }

    static bool? ReadBool(object? obj, string name)
    {
        try
        {
            var value = ReadMember(obj, name);
            return value is bool b ? b : null;
        }
        catch { return null; }
    }

    /// <summary>枚举 GSUIBiList 包装与普通 IEnumerable。与 NpcInteractAnnouncer 的既有解包顺序一致。</summary>
    static List<object> EnumerateList(object? value)
    {
        var result = new List<object>();
        if (value == null) return result;
        try
        {
            if (value is IEnumerable enumerable && value is not string)
            {
                foreach (var item in enumerable) if (item != null) result.Add(item);
                return result;
            }
            var inner = ReadRawMember(value, "ValueList") ?? ReadField(value, "MValueList");
            if (inner is IEnumerable wrapped && inner is not string)
            {
                foreach (var item in wrapped) if (item != null) result.Add(item);
                return result;
            }
            foreach (var name in new[] { "Value", "List", "ItemList" })
            {
                inner = ReadRawMember(value, name);
                if (inner is IEnumerable fallback && fallback is not string)
                {
                    foreach (var item in fallback) if (item != null) result.Add(item);
                    return result;
                }
            }
        }
        catch { }
        return result;
    }
}

public enum BrewingPageKind
{
    None,
    HuluStrength,
    WineStrength,
    Soaking,
}

public sealed class BrewingCostFacts
{
    public int ItemId { get; set; }
    public int CostNum { get; set; }
    public int? OwnNum { get; set; }
    public bool? IsEnough { get; set; }
    public bool CanVisable { get; set; }
    /// <summary>物品表（灵蕴为固定名）解析出的名字；解析不到为 null。</summary>
    public string? Name { get; set; }
}

public sealed class BrewingUpgradeFacts
{
    public BrewingPageKind Page { get; set; }
    public int ItemId { get; set; }
    public ulong Uid { get; set; }
    /// <summary>当前配置存在且 NextId 可读（NextId=0 是有效的已满阶，不是读取失败）。</summary>
    public bool ConfigKnown { get; set; }
    public int NextId { get; set; }
    /// <summary>NextId&gt;0 且下一阶配置也能读到。</summary>
    public bool NextKnown { get; set; }
    /// <summary>当前详情已通过物品编号（葫芦还含实例 UID）核对，属于当前格子。</summary>
    public bool DetailConfirmed { get; set; }
    public string? DetailAction { get; set; }
    /// <summary>CheckHuluCanUpgrade / CheckWineCanUpgrade 的返回值；背包对象为空或抛异常时为 null（不是 false）。</summary>
    public bool? BagCanUpgrade { get; set; }
    public bool BagReadable { get; set; }
    /// <summary>当前详情全部可见材料行的 (ItemId, CostNum) 都能在当前物品配置里找到同值项。</summary>
    public bool CostsMatchConfig { get; set; }
    public List<BrewingCostFacts> Costs { get; set; } = new();
}

public sealed class BrewingWineSlotFacts
{
    public BrewingPageKind Page { get; set; }
    public int ItemId { get; set; }
    public int? CurrentCount { get; set; }
    public int? NextCount { get; set; }
}
