using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.BM.Features.Page;

namespace WkAccess.BM.UI;

/// <summary>
/// 背包物品/装备/天赋跟踪器 — 记录当前聚焦的可读对象，供"查看描述"（Y 键）等手动触发功能使用。
/// 每次聚焦实时更新（不缓存数据），天然免疫物品消耗/更换导致的数据过期。
/// </summary>
public static partial class BagItemTracker
{
    /// <summary>当前聚焦对象的类型</summary>
    public enum BagFocusKind
    {
        None,     // 未聚焦到可读对象
        BagItem,  // 行囊物品（含随身之物）
        Equip,    // 披挂装备（含珍玩槽）
        Talent,   // 修行天赋/技能
        SoulSkill,// 精魄（披挂页精魄槽/更换精魄列表，2026-08-14）
    }

    static BagFocusKind _currentKind = BagFocusKind.None;
    static int _currentItemId;
    static int _currentEquipId;
    static int _currentTalentId;
    static int _currentSoulSkillId;

    /// <summary>此刻聚焦的是不是披挂页的**葫芦槽**（<c>EEquipSlotType.EquipHulu</c>，槽位号 8）。
    /// 2026-12-14 加：葫芦要额外念「当前装的酒 + 背景典故」两段，其它装备不念
    /// （见 <see cref="AppendGourdExtras"/>）。只在 <see cref="UpdateFromEquipSlot"/> 里更新。</summary>
    static bool _isGourdSlot;

    /// <summary>当前聚焦背包物品的 ID（行囊物品/随身之物）</summary>
    public static int CurrentItemId => _currentItemId;

    /// <summary>当前聚焦精魄的 ID（披挂页精魄槽/更换精魄列表，2026-08-14）</summary>
    public static int CurrentSoulSkillId => _currentSoulSkillId;

    /// <summary>当前聚焦天赋的 ID（0＝此刻焦点不是天赋）。与 <see cref="ResolveCurrentName"/> 取的是
    /// <b>同一个</b> id（同走 <see cref="CurrentTalentIdOrReload"/>：变身/rank 天赋聚焦时容器名解析不到，
    /// 用页面上的 CurSelectedTalent 兜底），供 Y 键句尾补报"能不能学"用（见 <see cref="TalentLearnGate"/>）。</summary>
    public static int CurrentTalentId
        => _currentKind == BagFocusKind.Talent ? CurrentTalentIdOrReload() : 0;

    /// <summary>清除跟踪状态（离开行囊/披挂界面时调用，避免 Y 键读到残留对象）</summary>
    public static void Clear()
    {
        BeginFocus(BagFocusKind.None);
    }

    // 一个焦点仅属于一种对象。切换页面、空格和非葫芦装备不能继承旧槽信息。
    static void BeginFocus(BagFocusKind kind)
    {
        _currentKind = kind;
        _isGourdSlot = false;
        _currentItemId = 0;
        _currentEquipId = 0;
        _currentTalentId = 0;
        _currentSoulSkillId = 0;
    }

    /// <summary>聚焦行囊物品格时调用：解析并记录物品 ID</summary>
    public static void UpdateFromSlot(UUserWidget w)
    {
        BeginFocus(BagFocusKind.BagItem);
        _currentItemId = TryGetItemId(w);
    }

    /// <summary>聚焦精魄条目时调用：直接记录已解析出的精魄 ID
    /// （更换精魄列表/二级替换页条目，2026-08-14）。</summary>
    public static void UpdateFromSoulSkillEntry(int soulSkillId)
    {
        BeginFocus(BagFocusKind.SoulSkill);
        _currentSoulSkillId = soulSkillId;
    }

    /// <summary>聚焦二级替换列表条目时调用：直接记录已解析出的装备 ID
    /// （2026-08-09 修复：动态条目名含实例编号，槽位解析拿不到 ID → Y 键无描述）。</summary>
    public static void UpdateFromEquipEntry(int itemId)
    {
        BeginFocus(BagFocusKind.Equip);
        _currentEquipId = itemId;
    }

    /// <summary>通用条目数据对象更新 tracker（2026-08-13 修复：葫芦替换页条目类名未注册
    /// extractor，UIScreenTextProvider 通用兜底能解析 ID/名字但不更新 tracker →
    /// 替换页里光标切换装备后 Y 键仍读旧装备）。装备/物品按数据对象类型或 ID 归属判定。
    /// 2026-08-14 再修：精魄判定提到最前——更换精魄条目数据是 DSEquipSlot 包装（内含
    /// SoulSkillSlot(DSRoleSoulSkill)），原顺序被装备分支抢先命中 → Y 键误走装备表。</summary>
    public static void UpdateFromDataStore(object? ds, int itemId)
    {
        try
        {
            if (ds == null || itemId <= 0) return;
            var typeName = ds.GetType().Name;
            var kind = PageRules.Current.Items.Classify(
                typeName,
                () => GameDBRuntime.GetEquipDesc(itemId) != null,
                () => GameDBRuntime.GetSoulSkillDesc(itemId) != null,
                () => GameDBRuntime.GetItemDesc(itemId) != null);
            if (kind == PageItemFocusKind.SoulSkill)
            {
                // 精魄（2026-08-14）：更换精魄列表条目/精魄槽数据 → 精魄 kind，Y 键走精魄描述
                BeginFocus(BagFocusKind.SoulSkill);
                _currentSoulSkillId = itemId;
            }
            else if (kind == PageItemFocusKind.Equip)
            {
                BeginFocus(BagFocusKind.Equip);
                _currentEquipId = itemId;
            }
            else if (kind == PageItemFocusKind.BagItem)
            {
                BeginFocus(BagFocusKind.BagItem);
                _currentItemId = itemId;
            }
        }
        catch { }
    }

    /// <summary>按商品 ID 更新 tracker（2026-08-13：披挂铸造/装备商店页切分类后格子聚焦事件
    /// 延迟 1-2 秒才触发，期间 Y 键读旧分类残留——商店轮询每 100ms 已读到当前选中商品，
    /// 直接同步 tracker 让 Y 键立即正确）。装备/物品按 ID 归属判定。</summary>
    public static void UpdateFromShopGoods(int itemId)
    {
        try
        {
            if (itemId <= 0) return;
            if (GameDBRuntime.GetEquipDesc(itemId) != null)
            {
                BeginFocus(BagFocusKind.Equip);
                _currentEquipId = itemId;
            }
            else if (GameDBRuntime.GetItemDesc(itemId) != null)
            {
                BeginFocus(BagFocusKind.BagItem);
                _currentItemId = itemId;
            }
        }
        catch { }
    }
    /// <summary>
    /// 从行囊格子控件解析物品 ID。
    /// 链路：格子控件 → CurEntryItemObj(UserObjectListEntryParams) → DataStore(DSRoleItem) → ItemId
    /// </summary>
    public static int TryGetItemId(UUserWidget w)
    {
        return TryGetIdFromDataStore(TryGetEntryDataStore(w));
    }

    /// <summary>
    /// 从列表条目控件解析"条目数据对象"。
    /// 链路：条目控件 → CurEntryItemObj(UserObjectListEntryParams) → DataStore。
    /// 行囊/披挂二级替换列表/随身之物等 TileView 列表条目通用（USharp 包装字段，反射读取）。
    /// </summary>
    public static object? TryGetEntryDataStore(UUserWidget w)
    {
        try
        {
            var entryField = w.GetType().GetField("CurEntryItemObj",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var entry = entryField?.GetValue(w);
            if (entry == null) return null;

            var dsField = entry.GetType().GetField("DataStore",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            return dsField?.GetValue(entry);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 从条目数据对象解析物品/装备 ID（按运行时类型名分派，兼容各列表数据源）：
    /// DSRoleItem.ItemId / DSShortcutItem.ItemId / DSAccessoryProp.Id /
    /// DSEquipSlot.EquipSlot(DSRoleEquip).EquipId / DSRoleEquip.EquipId / DSRoleSoulSkill.SoulSkillId。
    /// </summary>
    public static int TryGetIdFromDataStore(object? ds)
    {
        if (ds == null) return 0;
        try
        {
            var typeName = ds.GetType().Name;
            var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

            switch (typeName)
            {
                case "DSRoleItem":
                case "DSShortcutItem":
                case "DSRoleEquip":
                case "DSAccessoryProp":
                    var id = ReadIntProperty(ds, typeName == "DSAccessoryProp" ? "Id" : "ItemId")
                             ?? ReadIntProperty(ds, "EquipId")
                             ?? ReadIntField(ds, "_ItemId")
                             ?? ReadIntField(ds, "_EquipId")
                             ?? ReadIntField(ds, "_Id");
                    return id != null && id > 0 ? id.Value : 0;
                case "DSRoleSoulSkill":
                    var soulId = ReadIntProperty(ds, "SoulSkillId") ?? ReadIntField(ds, "_SoulSkillId");
                    return soulId != null && soulId > 0 ? soulId.Value : 0;
                case "DSEquipSlot":
                    // 槽位数据：EquipSlot(DSRoleEquip) → EquipId
                    var equipField = ds.GetType().GetField("EquipSlot", flags);
                    if (equipField?.GetValue(ds) is object inner)
                        return TryGetIdFromDataStore(inner);
                    var soulField = ds.GetType().GetField("SoulSkillSlot", flags);
                    if (soulField?.GetValue(ds) is object inner2)
                        return TryGetIdFromDataStore(inner2);
                    return 0;
                case "DSGoodsItem":
                    // 披挂铸造/装备商店商品条目（2026-08-13 探针实测：ItemId 是 GSUIBiProp 字段，
                    // 通用 default 分支只查属性/_ItemId 字段会漏 → 格子聚焦提取为空、名字靠商店
                    // 轮询延迟播报、Y 键 tracker 无记录）
                    var goodsId = ReadIntProperty(ds, "ItemId") ?? ReadIntField(ds, "ItemId");
                    return goodsId != null && goodsId > 0 ? goodsId.Value : 0;
                case "DSRoleWine":
                    // 酒升阶页格子条目（2026-08-14 反编译实锤：WineId 公开 int 属性 /
                    // _WineId 私有 GSUIBiProp 字段；default 分支只认 ItemId/EquipId 全漏
                    // → 酒格子聚焦 ID 恒 0、名字恒读不出（用户实测"一个都没播报"））
                    var wineId = ReadIntProperty(ds, "WineId") ?? ReadIntField(ds, "_WineId");
                    return wineId != null && wineId > 0 ? wineId.Value : 0;
                case "DSUniqueItem`1":
                    // 泡制更换子视图（WineConfig/MatConfig）列表条目包装（2026-08-14 反编译
                    // 实锤：Uid + Item(T) 两个公开字段，真实数据在 Item 里，可能再包一层
                    // 或直接是 DSRoleWine/DSRoleItem）→ 递归解包
                    var itemField = ds.GetType().GetField("Item", flags);
                    if (itemField?.GetValue(ds) is object innerItem)
                        return TryGetIdFromDataStore(innerItem);
                    return 0;
                default:
                    return ReadIntProperty(ds, "ItemId") ?? ReadIntProperty(ds, "EquipId")
                           ?? ReadIntField(ds, "_ItemId") ?? ReadIntField(ds, "_EquipId") ?? 0;
            }
        }
        catch
        {
            return 0;
        }
    }

    static int? ReadIntProperty(object obj, string name)
    {
        try
        {
            var p = obj.GetType().GetProperty(name);
            return p?.GetValue(obj) is int v && v > 0 ? v : null;
        }
        catch { return null; }
    }

    /// <summary>沿继承链查找字段（2026-08-14：DSCostItem.ItemId 声明在基类 DSShowTips，
    /// GetField 默认不搜基类 → 必须逐层 BaseType 查找，否则材料读不到）。</summary>
    static object? GetFieldInHierarchy(object? obj, string name)
    {
        if (obj == null) return null;
        try
        {
            var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                        | System.Reflection.BindingFlags.Instance;
            for (var t = obj.GetType(); t != null; t = t.BaseType)
            {
                var f = t.GetField(name, flags);
                if (f != null) return f.GetValue(obj);
            }
        }
        catch { }
        return null;
    }

    static int? ReadBiPropInt(object? prop)
    {
        if (prop == null) return null;
        try
        {
            object? v = null;
            var p = prop.GetType().GetProperty("Value");
            if (p != null) { try { v = p.GetValue(prop); } catch { } }
            if (v == null)
            {
                var f = prop.GetType().GetField("MValue",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (f != null) { try { v = f.GetValue(prop); } catch { } }
            }
            if (v is int i) return i;
            return null;
        }
        catch { return null; }
    }

    static bool ReadBoolProp(object? prop)
    {
        if (prop == null) return false;
        try
        {
            var p = prop.GetType().GetProperty("Value");
            var v = p?.GetValue(prop);
            if (v is bool b) return b;
            var f = prop.GetType().GetField("MValue",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            v = f?.GetValue(prop);
            return v is bool b2 && b2;
        }
        catch { return false; }
    }

    /// <summary>
    /// 判断成本条目是否已被游戏隐藏（2026-08-16 灵蕴重复播报根因）：
    /// 详情 CostItemList（GSUIBiList）在切换精魄/装备时复用旧 DSCostItem 条目，
    /// 对多余条目只调 SetCanVisable(false) 而不从 ValueList 移除——旧条目仍留在列表里。
    /// 不按 CanVisable 过滤会把上一个目标的成本（常为同样的灵蕴）再读一遍。
    /// 游戏自身 GetIsShowCost 也只认 CanVisable 字段（反编译 IL 实锤）。
    /// </summary>
    static bool IsCostItemHidden(object? item)
    {
        if (item == null) return false;
        try
        {
            var prop = GetFieldInHierarchy(item, "CanVisable");
            if (prop == null) return false;   // 读不到字段时当作可见，避免误吞正常成本
            var p = prop.GetType().GetProperty("Value");
            if (p?.GetValue(prop) is bool b) return !b;
            var f = prop.GetType().GetField("MValue",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            return f?.GetValue(prop) is bool b2 && !b2;
        }
        catch { return false; }
    }

    static int GetIntField(object? obj, string name)
    {
        try
        {
            var v = GetFieldInHierarchy(obj, name);
            return v is int i ? i : 0;
        }
        catch { return 0; }
    }

    static int? ReadIntField(object obj, string name)
    {
        try
        {
            var f = obj.GetType().GetField(name,
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var v = f?.GetValue(obj);
            if (v is int iv && iv > 0) return iv;
            // GSUIBiProp`1<int> 包装：先取 .Value/.GetValue()
            if (v != null)
            {
                var prop = v.GetType().GetProperty("Value");
                if (prop?.GetValue(v) is int pv && pv > 0) return pv;
                var m = v.GetType().GetMethod("GetValue", Type.EmptyTypes);
                if (m?.Invoke(v, null) is int mv && mv > 0) return mv;
            }
            return null;
        }
        catch { return null; }
    }

    /// <summary>解析当前聚焦对象的名称（实时查询）</summary>
    public static string? ResolveCurrentName()
    {
        switch (_currentKind)
        {
            case BagFocusKind.BagItem: return ResolveItemName(_currentItemId);
            case BagFocusKind.Equip: return ResolveEquipName(_currentEquipId);
            case BagFocusKind.Talent: return ResolveTalentName(CurrentTalentIdOrReload());
            case BagFocusKind.SoulSkill: return ResolveSoulSkillName(_currentSoulSkillId);
            default: return null;
        }
    }

    /// <summary>此刻焦点是不是披挂页的葫芦槽（2026-12-14，当前酒/泡酒物那条链路用）。</summary>
    public static bool IsGourdSlotFocused => _isGourdSlot;

    /// <summary>解析当前聚焦对象的描述（实时查询）</summary>
    public static string? ResolveCurrentDescription()
    {
        switch (_currentKind)
        {
            case BagFocusKind.BagItem: return ResolveItemDescription(_currentItemId);
            // 葫芦槽（2026-12-14）：先走通用装备描述，再补「当前装的酒」和「背景典故」两段
            // （用户要求"锁听即锁见"：面板上显出来的那两行就得念；背景那句面板上不显示，
            //  但它是这条物品唯一有味道的文字，用户拍板一起念）。
            case BagFocusKind.Equip: return _isGourdSlot
                ? AppendGourdExtras(ResolveEquipDescription(_currentEquipId), _currentEquipId)
                : ResolveEquipDescription(_currentEquipId);
            case BagFocusKind.Talent: return ResolveTalentDescription(CurrentTalentIdOrReload());
            case BagFocusKind.SoulSkill: return ResolveSoulSkillDescription(_currentSoulSkillId);
            default: return null;
        }
    }
    /// <summary>
    /// 从详情数据读锻造材料文本（DSEquipDetail.CostItemList，游戏 UI 同源实时计算：
    /// 武器=CalcBuildWeaponCostItem、商店商品=ShopItemDesc.CostItem+灵蕴，反编译 IL 实锤 2026-08-14）。
    /// 返回如"需要：蚕丝3个（已有5），灵蕴2700（已有15907，不足）"。
    /// </summary>
    public static string? BuildEquipCostTextFromDetail(object? detail)
    {
        try
        {
            if (detail == null) return null;
            var list = GetFieldInHierarchy(detail, "CostItemList");
            var valueList = list?.GetType().GetProperty("ValueList")?.GetValue(list) as System.Collections.IList;
            if (valueList == null || valueList.Count == 0) return null;

            var parts = new List<string>();
            foreach (var c in valueList)
            {
                if (c == null) continue;
                // 跳过游戏已隐藏的复用条目（切换目标后旧条目 SetCanVisable(false) 但仍在 ValueList 里）
                if (IsCostItemHidden(c)) continue;
                int itemId = ReadBiPropInt(GetFieldInHierarchy(c, "ItemId")) ?? 0;
                int cost = ReadBiPropInt(GetFieldInHierarchy(c, "CostNum")) ?? 0;
                int own = ReadBiPropInt(GetFieldInHierarchy(c, "OwnNum")) ?? 0;
                if (itemId <= 0 || cost <= 0) continue;
                var matName = itemId == 1002 ? "灵蕴" : ResolveItemName(itemId);
                if (string.IsNullOrEmpty(matName)) continue;
                var s = own > 0 ? $"{matName}{cost}个（已有{own}）" : $"{matName}{cost}个";
                if (!ReadBoolProp(GetFieldInHierarchy(c, "IsEnough"))) s += "，不足";
                parts.Add(s);
            }
            return parts.Count > 0 ? "需要：" + string.Join("，", parts) : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// 从详情数据读关键道具文本（DSEquipDetail.KeyCostItemList，与 CostItemList 同结构）。
    /// 关键道具 = WeaponBuildDesc.KeyItemList，是"解锁该武器"所需的特殊材料（如鳞棍·蟠龙的蟠龙鳞），
    /// 普通材料（CostItemList）不含它 → 之前 Y 键漏报，用户以为材料齐了却造不了。
    /// 返回如"关键道具：蟠龙鳞1个（已有0，不足）"。
    /// </summary>
    public static string? BuildKeyCostTextFromDetail(object? detail)
    {
        try
        {
            if (detail == null) return null;
            var list = GetFieldInHierarchy(detail, "KeyCostItemList");
            var valueList = list?.GetType().GetProperty("ValueList")?.GetValue(list) as System.Collections.IList;
            if (valueList == null || valueList.Count == 0) return null;

            var parts = new List<string>();
            foreach (var c in valueList)
            {
                if (c == null) continue;
                if (IsCostItemHidden(c)) continue;
                int itemId = ReadBiPropInt(GetFieldInHierarchy(c, "ItemId")) ?? 0;
                int cost = ReadBiPropInt(GetFieldInHierarchy(c, "CostNum")) ?? 0;
                int own = ReadBiPropInt(GetFieldInHierarchy(c, "OwnNum")) ?? 0;
                if (itemId <= 0 || cost <= 0) continue;
                var matName = itemId == 1002 ? "灵蕴" : ResolveItemName(itemId);
                if (string.IsNullOrEmpty(matName)) continue;
                var s = own > 0 ? $"{matName}{cost}个（已有{own}）" : $"{matName}{cost}个";
                if (!ReadBoolProp(GetFieldInHierarchy(c, "IsEnough"))) s += "，不足";
                parts.Add(s);
            }
            return parts.Count > 0 ? "关键道具：" + string.Join("，", parts) : null;
        }
        catch { return null; }
    }

}
