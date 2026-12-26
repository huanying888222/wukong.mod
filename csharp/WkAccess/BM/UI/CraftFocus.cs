using System.Collections;
using System.Reflection;

namespace WkAccess.BM.UI;

/// <summary>AD659 功能 16 的页面种类。WeaponSwitch 是共用 UIWeaponBuild 的纯更换分支，不带状态。</summary>
public enum CraftFocusPageKind
{
    None,
    WeaponForge,
    ArmorForge,
    EquipEnhance,
    WeaponSwitch,
}

/// <summary>一条材料行的原样事实；是否足够、能不能报名字由 A11yMod 的策略决定。</summary>
public sealed class CraftCostFacts
{
    public int ItemId { get; set; }
    public int CostNum { get; set; }
    public int? OwnNum { get; set; }
    public bool? IsEnough { get; set; }
    public bool Visible { get; set; }
    public bool? ShowUnknown { get; set; }
    public string? Name { get; set; }
}

/// <summary>当前候选件（绝不是身上参照件）的铸造/强化事实。所有值都在本次调用实时读取。</summary>
public sealed class CraftFocusFacts
{
    public CraftFocusPageKind Page { get; set; }
    public int CandidateId { get; set; }
    public ulong CandidateUid { get; set; }
    /// <summary>true=已解锁，false=未解锁，null=字段读不到。</summary>
    public bool? IsUnlock { get; set; }
    /// <summary>游戏 DetailActionType 的枚举名；null=读不到。只在身份和本轮详情已核对后使用。</summary>
    public string? Action { get; set; }
    /// <summary>披挂强化时 DSEquipBuild.IsCanEquipBuild(id,out _) 的实时结果；读不到/异常为 null。</summary>
    public bool? CanEnhance { get; set; }
    public List<CraftCostFacts> Costs { get; set; } = new();
    /// <summary>只在格子、实例、当前选择、候选详情全部互相对上时为 true。</summary>
    public bool IdentityConfirmed { get; set; }
}

/// <summary>
/// AD659 功能 16 的数据读取（BM 层只读游戏事实，不决定是否出声或拼句）。
///
/// <para>候选来源只有一个：披挂强化是 <c>EquipDetailCompare.SelectEquipDetail</c> 且必须与当前焦点格
/// <c>CurEntryItemObj.DataStore</c>、<c>ItemPanelDS.ActiveItem</c> 的物品编号和实例 UID 相同；
/// 兵器页是 <c>SelectEquipDetail</c> 且必须与 <c>ActiveDetailData.GetValue()</c> 的 EquipId、实例 UID 相符。
/// <c>CompareEquipDetail</c> 只当窗外背景，本文件完全不读它来做判断。</para>
///
/// <para>所有读取都是一次性反射，不缓存、不订阅、不设定时器。读到一半不一致返回 null，
/// 让策略层保持原播报而不是拿上一个格子的详情作答。</para>
/// </summary>
public static class CraftFocus
{
    static readonly BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Instance | BindingFlags.Static;

    /// <summary>
    /// 由 A11yMod 的详情刷新钩子在挂成功后置 true。它只说明“本程序集能收到游戏的
    /// DSEquipDetail.UpdateDetailActionType 事件”，不包含任何游戏状态。
    /// 钩子没挂上时播报器退回收到的原游戏选中/聚焦回调立即播原名，不冒险等待。
    /// </summary>
    public static bool DetailUpdatesObserved { get; set; }

    /// <summary>当前栈顶的 UIWeaponBuild 是否是披挂里的纯武器更换（不是兵器铸造）。</summary>
    public static bool IsWeaponSwitchPage(GSUIPage? page)
    {
        try
        {
            if (page == null || page.GetType().Name != "UIWeaponBuild") return false;
            var ds = ReadMember(page, "DataStore");
            if (ds == null) return false;
            if (ReadBoolExact(ds, "IsInRole") == true) return true;
            var detail = ReadSelectedDetail(ds);
            return detail != null && ReadBoolExact(detail, "IsInRole") == true;
        }
        catch { return false; }
    }

    /// <summary>读兵器铸造页的当前候选事实。纯更换页、候选不唯一或任一身份不一致返回 null。</summary>
    public static CraftFocusFacts? ReadWeaponForge(GSUIPage? page, out bool noCandidate)
    {
        noCandidate = false;
        try
        {
            if (page == null || page.GetType().Name != "UIWeaponBuild") return null;
            var ds = ReadMember(page, "DataStore");
            if (ds == null || ReadBoolExact(ds, "IsInRole") == true) return null;
            var detail = ReadSelectedDetail(ds);
            if (detail == null || ReadBoolExact(detail, "IsInRole") == true) return null;
            int selectId = ReadGoodsId(detail);
            if (selectId <= 0) return null;
            ulong detailUid = ReadUlong(detail, "Uid") ?? 0UL;

            // 游戏列表与树节点共享 ActiveDetailData。树上移动不一定更改列表光标。
            var stack = ReadMember(page, "ActiveDetailData");
            object? candidate;
            if (stack != null)
                candidate = stack.GetType().GetMethod("GetValue", Flags, null, Type.EmptyTypes, null)?.Invoke(stack, null);
            else if (ReadInt(ds, "WeaponBuildPageType") == 0)
            {
                var panel = ReadMember(ds, "ItemPanel");
                candidate = Unwrap(ReadMember(panel, "InnerActiveItem")) ?? Unwrap(ReadMember(panel, "ActiveItem"));
            }
            else candidate = null;
            if (candidate == null) { noCandidate = true; return null; }
            if (ReadInt(candidate, "EquipId") != selectId) return null;
            ulong? expected = ExpectedWeaponDetailUid(candidate);
            if (!expected.HasValue || expected.Value != detailUid) return null;

            return BuildFacts(CraftFocusPageKind.WeaponForge, selectId, detailUid, detail);
        }
        catch { return null; }
    }

    /// <summary>读披挂强化页当前焦点格的候选事实。格子、实例、当前选择、候选详情缺一不可。</summary>
    public static CraftFocusFacts? ReadEquipEnhance(GSUIPage? page, object? cellGoods)
    {
        try
        {
            if (page == null || page.GetType().Name != "UIEquipBuild") return null;
            var ds = ReadMember(page, "DataStore");
            if (ds == null) return null;
            int cellId = ReadCellId(cellGoods);
            ulong cellUid = ReadUid(cellGoods);
            if (cellId <= 0 || cellUid == 0UL) return null;

            var panel = ReadMember(ds, "ItemPanelDS");
            if (panel == null) return null;
            object? inner = Unwrap(ReadMember(panel, "InnerActiveItem"));
            object? active = Unwrap(ReadMember(panel, "ActiveItem"));
            // UIEquipBuild 的当前选择绑定是 ItemPanelDS.ActiveItem（其 OnChangeActiveItem
            // 用 NewValue.Uid 驱动 SelectEquipDetail）；仅读不到它时才回退到 InnerActiveItem。
            object? selected = active ?? inner;
            if (selected == null) return null;
            if (ReadCellId(selected) != cellId || ReadUid(selected) != cellUid) return null;

            var detail = ReadSelectedDetail(ds);
            if (detail == null) return null;
            if (ReadGoodsId(detail) != cellId) return null;
            if ((ReadUlong(detail, "Uid") ?? 0UL) != cellUid) return null;

            return BuildFacts(CraftFocusPageKind.EquipEnhance, cellId, cellUid, detail);
        }
        catch { return null; }
    }

    /// <summary>格子条目 DataStore 的装备编号（EquipId/GoodsId/ItemId 族，GSUIBiProp 或裸值）。</summary>
    public static int ReadCellId(object? goods)
    {
        if (goods == null) return 0;
        foreach (var field in new[] { "EquipId", "_EquipId", "GoodsId", "ItemId", "_ItemId", "_GoodsId" })
        {
            int id = ReadInt(goods, field) ?? 0;
            if (id > 0) return id;
        }
        return 0;
    }

    /// <summary>格子条目实例 UID（DSRoleEquip.Uid 或包装字段）。</summary>
    public static ulong ReadUid(object? goods)
    {
        if (goods == null) return 0UL;
        return ReadUlong(goods, "Uid") ?? ReadUlong(goods, "_Uid") ?? 0UL;
    }

    static CraftFocusFacts BuildFacts(CraftFocusPageKind kind, int id, ulong uid, object detail)
    {
        bool? canEnhance = null;
        if (kind == CraftFocusPageKind.EquipEnhance)
        {
            try { canEnhance = DSEquipBuild.IsCanEquipBuild(id, out _); }
            catch { canEnhance = null; }
        }
        return new CraftFocusFacts
        {
            Page = kind,
            CandidateId = id,
            CandidateUid = uid,
            IsUnlock = ReadBoolExact(detail, "IsUnlock"),
            Action = ReadEnumName(detail, "DetailActionType"),
            CanEnhance = canEnhance,
            Costs = ReadCosts(detail),
            IdentityConfirmed = true,
        };
    }

    // DSEquipDetail 在 WeaponBuild 中选择时：有实际已拥有实例则带其 UID，否则清除为 0。
    // DSBuildEquipItem.ToRoleEquip/GetUid 的同一条件：CurEquipUid 对应到当前 EquipId 时 IsBuild==true。
    static ulong? ExpectedWeaponDetailUid(object candidate)
    {
        bool? isBuild = ReadBoolExact(candidate, "IsBuild");
        ulong? curUid = ReadUlong(candidate, "CurEquipUid");
        if (!isBuild.HasValue || !curUid.HasValue) return null;
        return isBuild.Value ? curUid.Value : 0UL;
    }

    static object? ReadSelectedDetail(object? ds)
    {
        var cmp = ReadMember(ds, "EquipDetailCompare");
        return cmp == null ? null : ReadMember(cmp, "SelectEquipDetail");
    }

    // 现有两处详情读取都用 GoodsId，旧的/简化的数据对象可能只给 ItemId；与正式代码口径一致。
    static int ReadGoodsId(object? detail)
    {
        if (detail == null) return 0;
        int id = ReadInt(detail, "GoodsId") ?? 0;
        return id > 0 ? id : (ReadInt(detail, "ItemId") ?? 0);
    }

    static List<CraftCostFacts> ReadCosts(object detail)
    {
        var rows = new List<CraftCostFacts>();
        AppendCosts(detail, "CostItemList", rows);
        AppendCosts(detail, "KeyCostItemList", rows);
        return rows;
    }

    static void AppendCosts(object detail, string listName, List<CraftCostFacts> rows)
    {
        var list = ReadMember(detail, listName);
        if (list == null || list is string) return;
        IEnumerable? items = null;
        if (list is IEnumerable direct) items = direct;
        else items = ReadMember(list, "ValueList") as IEnumerable;
        if (items == null) return;
        foreach (var row in items)
        {
            if (row == null) continue;
            int id = ReadInt(row, "ItemId") ?? 0;
            int need = ReadInt(row, "CostNum") ?? 0;
            bool canVisible = ReadBoolExact(row, "CanVisable") == true;
            bool? visible = ReadBoolExact(row, "Visable");
            string? name = null;
            if (id > 0)
            {
                if (id == 1002) name = "灵蕴";
                else
                {
                    try
                    {
                        name = BagItemTracker.ResolveItemName(id);
                        if (string.IsNullOrWhiteSpace(name)) name = BagItemTracker.ResolveEquipName(id);
                    }
                    catch { name = null; }
                }
            }
            rows.Add(new CraftCostFacts
            {
                ItemId = id,
                CostNum = need,
                OwnNum = ReadInt(row, "OwnNum"),
                IsEnough = ReadBoolExact(row, "IsEnough"),
                Visible = canVisible && visible == true,
                ShowUnknown = ReadBoolExact(row, "IsShowUnkownItem"),
                Name = string.IsNullOrWhiteSpace(name) ? null : name,
            });
        }
    }

    // ── 反射取值工具：只读，不调用会改游戏状态的 setter ──

    static object? ReadMember(object? obj, string name)
    {
        if (obj == null) return null;
        for (var type = obj.GetType(); type != null; type = type.BaseType)
        {
            try
            {
                var property = type.GetProperty(name,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                    | BindingFlags.Static | BindingFlags.DeclaredOnly);
                if (property != null && property.GetIndexParameters().Length == 0)
                    return property.GetValue(obj);
            }
            catch { }
            try
            {
                var field = type.GetField(name,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                    | BindingFlags.Static | BindingFlags.DeclaredOnly);
                if (field != null) return field.GetValue(obj);
            }
            catch { }
        }
        return null;
    }

    static object? Unwrap(object? value)
    {
        for (int depth = 0; depth < 5 && value != null; depth++)
        {
            var type = value.GetType();
            if (!type.IsGenericType || !type.Name.StartsWith("GSUIBiProp", StringComparison.Ordinal)) break;
            value = ReadMember(value, "Value");
        }
        return value;
    }

    static object? ReadValue(object? obj, string name) => Unwrap(ReadMember(obj, name));

    static int? ReadInt(object? obj, string name)
    {
        try
        {
            var value = ReadValue(obj, name);
            if (value == null) return null;
            switch (value)
            {
                case int i: return i;
                case long l when l >= int.MinValue && l <= int.MaxValue: return (int)l;
                case uint ui when ui <= int.MaxValue: return (int)ui;
                case short s: return s;
                case byte b: return b;
                default:
                    return int.TryParse(value.ToString(), out var parsed) ? parsed : null;
            }
        }
        catch { return null; }
    }

    static ulong? ReadUlong(object? obj, string name)
    {
        try
        {
            var value = ReadValue(obj, name);
            if (value == null) return null;
            switch (value)
            {
                case ulong ul: return ul;
                case long l when l >= 0: return (ulong)l;
                case int i when i >= 0: return (ulong)i;
                case uint ui: return ui;
                default:
                    return ulong.TryParse(value.ToString(), out var parsed) ? parsed : null;
            }
        }
        catch { return null; }
    }

    static bool? ReadBoolExact(object? obj, string name)
    {
        try
        {
            var value = ReadValue(obj, name);
            return value is bool b ? b : null;
        }
        catch { return null; }
    }

    static string? ReadEnumName(object? obj, string name)
    {
        try
        {
            var value = ReadValue(obj, name);
            if (value == null) return null;
            var text = value.ToString();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch { return null; }
    }
}
