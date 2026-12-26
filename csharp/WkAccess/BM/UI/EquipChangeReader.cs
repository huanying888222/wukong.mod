using System.Collections;
using System.Reflection;

namespace WkAccess.BM.UI;

/// <summary>AD659 05：产生原生换装结算结果的两种 RPC。</summary>
internal enum EquipChangeOperation
{
    Wear,
    UnWear,
}

/// <summary>AD659 06：只依据可信实例 UID 与真实穿戴列表给出的三态。</summary>
internal enum EquipFocusState
{
    Unknown,
    Equipped,
    NotEquipped,
}

/// <summary>穿戴列表里的一件装备；Id 是配置/物品 ID，Uid 是这一件的实例 ID。</summary>
internal readonly struct EquipWornEntry
{
    internal EquipWornEntry(int itemId, ulong uid)
    {
        ItemId = itemId;
        Uid = uid;
    }

    internal int ItemId { get; }
    internal ulong Uid { get; }
}

/// <summary>一个实际生效的套装档位。档位只由配置的 TriggerNum 与当前穿戴件数决定。</summary>
internal readonly struct EquipSuitTier : IEquatable<EquipSuitTier>
{
    internal EquipSuitTier(int suitId, int required, string suitName)
    {
        SuitId = suitId;
        Required = required;
        SuitName = suitName;
    }

    internal int SuitId { get; }
    internal int Required { get; }
    internal string SuitName { get; }

    public bool Equals(EquipSuitTier other)
        => SuitId == other.SuitId && Required == other.Required;

    public override bool Equals(object? obj)
        => obj is EquipSuitTier other && Equals(other);

    public override int GetHashCode() => (SuitId * 397) ^ Required;
}

/// <summary>
/// 穿戴快照保存角色与穿戴对象身份，并复制装备与套装值，不缓存原生列表视图。
/// SameContext 用来区分同一角色/地图内的正常变化与换角色、换图、重载后的新基线。
/// </summary>
internal sealed class EquipChangeSnapshot
{
    internal EquipChangeSnapshot(object player, object wear, ulong roleId, string mapName,
        EquipWornEntry[] worn, EquipSuitTier[] activeTiers)
    {
        Player = player;
        Wear = wear;
        RoleId = roleId;
        MapName = mapName;
        Worn = worn;
        ActiveTiers = activeTiers;
    }

    internal object Player { get; }
    internal object Wear { get; }
    internal ulong RoleId { get; }
    internal string MapName { get; }
    internal EquipWornEntry[] Worn { get; }
    internal EquipSuitTier[] ActiveTiers { get; }

    internal bool SameContext(EquipChangeSnapshot other)
        => SameContext(other.Player, other.Wear, other.RoleId, other.MapName);

    internal bool SameContext(object player, object? wear, ulong roleId, string map)
        => ReferenceEquals(Player, player) && ReferenceEquals(Wear, wear)
           && RoleId == roleId && string.Equals(MapName, map, StringComparison.Ordinal);
}

/// <summary>
/// AD659 05/06 的 BM 读取层：只回答游戏里的事实，不决定是否发声、不持有生命周期。
/// 05 从实际穿戴列表读取 ID/UID，再用游戏自己的 RoleAttrHelper 计数并逐档读取 SuitInfo.TriggerNum；
/// 06 只按条目数据里的实例 UID 对照真实穿戴列表，选中/高亮/拥有都不参与判断。
/// 所有读取失败均保守返回 false/Unknown，不把读取失败当成“空”或“未装备”。
/// </summary>
internal static class EquipChangeReader
{
    // 常规焦点移动只检查身份，避免每次都反射遍历装备和套装表。
    internal static bool StillCurrent(EquipChangeSnapshot previous)
    {
        var player = GSG.GamePlayer;
        return player != null && previous.SameContext(player, player.Actor?.Wear,
            player.OnlineRoleId, GameState.CurrentMapName ?? string.Empty);
    }

    enum EntryKind
    {
        Equip,
        SoulSkill,
    }

    static readonly BindingFlags InstanceMember = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>
    /// 取当前可信穿戴快照。GSG/角色/穿戴/列表任一缺失、列表项为空、装备表或当前生效套装的
    /// 描述表缺失、RoleAttrHelper 抛错，均返回 false；列表可读但没有任何 ID 是合法的空快照。
    /// </summary>
    internal static bool TryCaptureSnapshot(out EquipChangeSnapshot snapshot)
    {
        snapshot = null!;
        try
        {
            var player = GSG.GamePlayer;
            if (player == null) return false;
            var actor = player.Actor;
            if (actor == null) return false;
            var wear = actor.Wear;
            if (wear == null) return false;
            var equipList = ReadMember(wear, "EquipList");
            if (equipList == null || ReadMember(equipList, "ValueList") is not IEnumerable nativeWorn) return false;

            var ids = new List<int>();
            var worn = new List<EquipWornEntry>();
            foreach (var raw in nativeWorn)
            {
                if (raw == null) return false;
                if (!TryReadInt(ReadMember(raw, "Id"), out int itemId) ||
                    !TryReadUlong(ReadMember(raw, "Uid"), out ulong uid)) return false;
                if (itemId < 0) return false;
                if (itemId == 0) continue;
                if (GameDBRuntime.GetEquipDesc(itemId) == null) return false;
                ids.Add(itemId);
                worn.Add(new EquipWornEntry(itemId, uid));
            }

            var counts = RoleAttrHelper.CalcEquipSuitList(ids);
            if (counts == null) return false;
            var tiers = new List<EquipSuitTier>();
            var seen = new HashSet<EquipSuitTier>();
            foreach (var pair in counts)
            {
                if (pair.Key <= 0 || pair.Value < 0) return false;
                if (pair.Value == 0) continue;
                var suit = BGW_GameDB.GetSuitDesc(pair.Key);
                if (suit == null || suit.SuitInfo == null) return false;
                string? suitName = null;
                foreach (var info in suit.SuitInfo)
                {
                    if (info == null) return false;
                    int need = info.TriggerNum;
                    if (need <= 0 || pair.Value < need) continue;
                    suitName ??= B1WidgetResolvers.CleanEquipName(suit.SuitName);
                    if (string.IsNullOrWhiteSpace(suitName)) return false;
                    var tier = new EquipSuitTier(pair.Key, need, suitName!);
                    if (seen.Add(tier)) tiers.Add(tier);
                }
            }
            tiers.Sort((a, b) => a.SuitId != b.SuitId ? a.SuitId.CompareTo(b.SuitId) : a.Required.CompareTo(b.Required));

            ulong roleId = player.OnlineRoleId;
            snapshot = new EquipChangeSnapshot(player, wear, roleId, GameState.CurrentMapName ?? string.Empty,
                worn.ToArray(), tiers.ToArray());
            return true;
        }
        catch
        {
            snapshot = null!;
            return false;
        }
    }

    /// <summary>
    /// 仅当请求 UID 与结算后实际穿戴列表一致时才接受这次成功应答。
    /// 穿戴要求实例在身上，卸下要求实例不在身上。调用方还要验证基线中该实例状态相反。
    /// </summary>
    internal static bool MatchesReceipt(EquipChangeOperation operation, ulong requestUid, EquipChangeSnapshot snapshot)
    {
        if (requestUid == 0) return false;
        bool present = false;
        foreach (var entry in snapshot.Worn)
            if (entry.Uid == requestUid && entry.ItemId > 0)
            {
                present = true;
                break;
            }
        return operation == EquipChangeOperation.Wear ? present : !present;
    }

    /// <summary>正从披挂主页面的装备槽进入标准二级更换列表（装备/法宝/葫芦/精魄/珍玩）。</summary>
    internal static bool IsEquipReplacementListContext()
    {
        try
        {
            var page = GSG.UIMgr?.GetStackTopUIPage();
            if (page == null || page.GetType().Name != "UIEquipMain") return false;
            var ds = ReadMember(page, "DataStore");
            if (!TryReadInt(ReadMember(ds, "EquipPageType"), out int pageType)) return false;
            // EEquipPageType.EquipItem=1（普通更换列表），EquipItemJewelry=2（珍玩更换列表）；
            // EquipSlot=0 是主页面。别的页面即使复用同一控件/数据对象也不在范围内。
            return pageType == 1 || pageType == 2;
        }
        catch { return false; }
    }

    /// <summary>
    /// AD659 06 的提取分支入口：先核对当前是披挂二级更换列表，再以条目自身的数据对象取
    /// 可靠实例 UID；没有 UID、数据对象不认识或实际穿戴列表读取失败时返回 Unknown。
    /// </summary>
    internal static EquipFocusState ReadReplacementEntryStatus(object? dataStore, int itemId)
    {
        try
        {
            if (dataStore == null || itemId <= 0 || !IsEquipReplacementListContext()) return EquipFocusState.Unknown;
            if (!TryReadEntryIdentity(dataStore, 0, out var kind, out int dsItemId, out ulong uid)) return EquipFocusState.Unknown;
            if (dsItemId != itemId || uid == 0) return EquipFocusState.Unknown;
            return ReadEquippedState(kind, dsItemId, uid);
        }
        catch { return EquipFocusState.Unknown; }
    }

    /// <summary>
    /// 武器更换复用 UIWeaponBuild 的列表选中回调时用：必须是披挂角色武器页
    /// （DSWeaponBuild.IsInRole=true）、ScrollList 模式、选中详情的 ItemId/实例 UID 与本次名称一致。
    /// 兵器铸造（IsInRole=false）、武器树、详情被占或 UID 不可信时一律返回 false，调用方保留原文。
    /// </summary>
    internal static bool TryReadWeaponSwitchStatus(object? page, int itemId, out bool equipped)
    {
        equipped = false;
        try
        {
            if (page == null || itemId <= 0 || page.GetType().Name != "UIWeaponBuild") return false;
            var ds = ReadMember(page, "DataStore");
            if (ds == null || !ReferenceEquals(page, GSG.UIMgr?.GetStackTopUIPage())) return false;
            var inRole = UnwrapScalar(ReadMember(ds, "IsInRole"));
            if (!(inRole is bool roleFlag) || !roleFlag) return false;
            if (!TryReadInt(ReadMember(ds, "WeaponBuildPageType"), out int pageType) || pageType != 0) return false;
            var detail = ReadMember(ReadMember(ds, "EquipDetailCompare"), "SelectEquipDetail");
            if (detail == null) return false;
            int selectedId = ReadIntOrZero(ReadMember(detail, "GoodsId"));
            if (selectedId <= 0) selectedId = ReadIntOrZero(ReadMember(detail, "ItemId"));
            if (selectedId != itemId || !TryReadUlong(ReadMember(detail, "Uid"), out ulong uid) || uid == 0) return false;
            var bagId = GSG.GamePlayer?.BagHelper?.GetEquipIdByUid(uid) ?? 0;
            if (bagId > 0 && bagId != itemId) return false;
            var state = ReadEquippedState(EntryKind.Equip, itemId, uid);
            if (state == EquipFocusState.Unknown) return false;
            equipped = state == EquipFocusState.Equipped;
            return true;
        }
        catch { return false; }
    }

    // 只给角色武器列表用。Uid 在 ItemId 之前更新，背包中此实例确属同款才能使用早到的回调。
    internal static bool IsRoleWeaponPage(object page)
        => UnwrapScalar(ReadMember(ReadMember(page, "DataStore"), "IsInRole")) is true;

    internal static ulong ReadRoleWeaponUid(object page, int itemId)
    {
        try
        {
            if (itemId <= 0 || !IsRoleWeaponPage(page)) return 0;
            var ds = ReadMember(page, "DataStore");
            if (!TryReadInt(ReadMember(ds, "WeaponBuildPageType"), out var view) || view != 0) return 0;
            var detail = ReadMember(ReadMember(ds, "EquipDetailCompare"), "SelectEquipDetail");
            if (!TryReadUlong(ReadMember(detail, "Uid"), out var uid) || uid == 0) return 0;
            return GSG.GamePlayer?.BagHelper?.GetEquipIdByUid(uid) == itemId ? uid : 0;
        }
        catch { return 0; }
    }

    static bool TryReadEntryIdentity(object? ds, int depth, out EntryKind kind, out int itemId, out ulong uid)
    {
        kind = EntryKind.Equip;
        itemId = 0;
        uid = 0;
        if (ds == null || depth > 2) return false;
        string typeName = ds.GetType().Name;
        if (typeName == "DSUniqueItem`1")
            return TryReadEntryIdentity(ReadMember(ds, "Item"), depth + 1, out kind, out itemId, out uid);
        if (typeName == "DSEquipSlot")
        {
            var equip = ReadMember(ds, "EquipSlot");
            if (equip != null) return TryReadEntryIdentity(equip, depth + 1, out kind, out itemId, out uid);
            var soul = ReadMember(ds, "SoulSkillSlot");
            if (soul != null) return TryReadEntryIdentity(soul, depth + 1, out kind, out itemId, out uid);
            return false;
        }
        if (typeName == "DSRoleSoulSkill")
        {
            kind = EntryKind.SoulSkill;
            return TryReadInt(ReadMember(ds, "SoulSkillId"), out itemId) && itemId > 0
                   && TryReadUlong(ReadMember(ds, "Uid"), out uid) && uid > 0;
        }
        if (typeName == "DSRoleEquip" || typeName == "DSWearEquip" || typeName == "DSBuildEquipItem")
        {
            kind = EntryKind.Equip;
            object? idRaw = typeName == "DSWearEquip" ? ReadMember(ds, "Id") : ReadMember(ds, "EquipId");
            if (!TryReadInt(idRaw, out itemId) || itemId <= 0) return false;
            object? uidRaw = typeName == "DSBuildEquipItem" ? ReadMember(ds, "CurEquipUid") : ReadMember(ds, "Uid");
            return TryReadUlong(uidRaw, out uid) && uid > 0;
        }
        if (typeName == "DSAccessoryProp")
        {
            kind = EntryKind.Equip;
            return TryReadInt(ReadMember(ds, "Id"), out itemId) && itemId > 0
                   && TryReadUlong(ReadMember(ds, "Uid"), out uid) && uid > 0;
        }
        return false;
    }

    static EquipFocusState ReadEquippedState(EntryKind kind, int itemId, ulong uid)
    {
        var player = GSG.GamePlayer;
        if (player == null) return EquipFocusState.Unknown;
        var actor = player.Actor;
        if (actor == null) return EquipFocusState.Unknown;
        var wear = actor.Wear;
        if (wear == null) return EquipFocusState.Unknown;

        if (kind == EntryKind.SoulSkill)
        {
            var worn = ReadMember(wear, "WearSoulSkill");
            if (worn == null) return EquipFocusState.Unknown;
            if (!TryReadUlong(ReadMember(worn, "Uid"), out ulong wornUid) ||
                !TryReadInt(ReadMember(worn, "SoulSkillId"), out int wornId)) return EquipFocusState.Unknown;
            if (wornUid == 0 && wornId > 0) return EquipFocusState.Unknown;
            if (wornUid == uid) return wornId == itemId ? EquipFocusState.Equipped : EquipFocusState.Unknown;
            return EquipFocusState.NotEquipped;
        }

        var position = GameDBRuntime.GetEquipPosition(itemId);
        if (position == BtlB1.EquipPosition.Accessory)
        {
            var accessory = ReadMember(wear, "WearAccessory");
            if (accessory == null) return EquipFocusState.Unknown;
            return MatchWornList(ReadMember(accessory, "Accessorylist"), itemId, uid);
        }
        // Head/Upwear/Arm/Foot/Hulu/Weapon/Fabao 都在 EquipList；位置未知或越界时不自作判断。
        int pos = (int)position;
        if (pos < 0 || pos > (int)BtlB1.EquipPosition.Fabao) return EquipFocusState.Unknown;
        return MatchWornList(ReadMember(wear, "EquipList"), itemId, uid);
    }

    static EquipFocusState MatchWornList(object? listObject, int itemId, ulong uid)
    {
        if (listObject == null || ReadMember(listObject, "ValueList") is not IEnumerable rows) return EquipFocusState.Unknown;
        bool incomplete = false;
        foreach (var row in rows)
        {
            if (row == null) return EquipFocusState.Unknown;
            if (!TryReadUlong(ReadMember(row, "Uid"), out ulong rowUid) ||
                !TryReadInt(ReadMember(row, "Id"), out int rowId)) return EquipFocusState.Unknown;
            if (rowUid == 0 && rowId == itemId) incomplete = true;
            if (rowUid != uid) continue;
            return rowId == itemId ? EquipFocusState.Equipped : EquipFocusState.Unknown;
        }
        return incomplete ? EquipFocusState.Unknown : EquipFocusState.NotEquipped;
    }

    static int ReadIntOrZero(object? raw)
        => TryReadInt(raw, out int value) ? value : 0;

    static bool TryReadInt(object? raw, out int value)
    {
        value = 0;
        try
        {
            var v = UnwrapScalar(raw);
            if (v == null) return false;
            value = Convert.ToInt32(v);
            return true;
        }
        catch { value = 0; return false; }
    }

    static bool TryReadUlong(object? raw, out ulong value)
    {
        value = 0;
        try
        {
            var v = UnwrapScalar(raw);
            if (v == null) return false;
            value = Convert.ToUInt64(v);
            return true;
        }
        catch { value = 0; return false; }
    }

    static object? UnwrapScalar(object? raw)
    {
        if (raw == null) return null;
        var type = raw.GetType();
        if (type.IsPrimitive || type.IsEnum || raw is string || raw is decimal) return raw;
        var value = ReadMember(raw, "Value");
        if (value != null && !ReferenceEquals(value, raw)) return value;
        var mvalue = ReadMember(raw, "MValue");
        if (mvalue != null) return mvalue;
        return raw;
    }

    /// <summary>按继承链读取游戏包装对象的属性或字段；读不到/取值抛错均返回 null。</summary>
    static object? ReadMember(object? target, string name)
    {
        if (target == null) return null;
        try
        {
            for (var type = target.GetType(); type != null; type = type.BaseType)
            {
                var property = type.GetProperty(name, InstanceMember);
                if (property != null && property.GetIndexParameters().Length == 0)
                {
                    try { return property.GetValue(target); } catch { return null; }
                }
                var field = type.GetField(name, InstanceMember);
                if (field != null)
                {
                    try { return field.GetValue(target); } catch { return null; }
                }
            }
        }
        catch { }
        return null;
    }
}
