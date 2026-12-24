using WkAccess.BM.Features.Page;

namespace WkAccess.A11yMod.Features.Page;

/// <summary>
/// 物品/装备列表条目归属判断（从 <c>BagItemTracker.UpdateFromDataStore</c> 提纯，2026-12）：
/// 给定条目数据对象类型名与三张描述表是否命中，判断这一格属于精魄、装备还是普通物品。
///
/// 判定顺序与冻结版一致：精魄最前（<c>DSEquipSlot</c> 包装内含 <c>DSRoleSoulSkill</c> 时不能被装备分支抢走），
/// 其次装备，最后物品。描述表命中通过委托传入，保留原有的短路与查询次数，
/// 不在本策略里访问游戏数据。
/// </summary>
internal sealed class PageItemFocusPolicy : IItemFocusPolicy
{
    public PageItemFocusKind Classify(
        string? dataStoreTypeName,
        Func<bool> hasEquipDesc,
        Func<bool> hasSoulSkillDesc,
        Func<bool> hasItemDesc)
    {
        if (string.IsNullOrEmpty(dataStoreTypeName)) return PageItemFocusKind.None;

        if (dataStoreTypeName is "DSRoleSoulSkill"
            || (!hasEquipDesc() && hasSoulSkillDesc()))
            return PageItemFocusKind.SoulSkill;

        if (dataStoreTypeName is "DSRoleEquip" or "DSEquipSlot" or "DSAccessoryProp"
            || hasEquipDesc())
            return PageItemFocusKind.Equip;

        if (dataStoreTypeName is "DSRoleItem" or "DSShortcutItem"
            || hasItemDesc())
            return PageItemFocusKind.BagItem;

        return PageItemFocusKind.None;
    }
}
