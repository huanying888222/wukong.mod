using WkAccess.BM.UI;

namespace WkAccess.A11yMod.Features.Item;

/// <summary>第 07、10 项的固定文案与成功条件；不访问游戏对象、不发声。</summary>
internal static class QuickItemResultPolicy
{
    internal const string CanceledText = "已取消随身物品配置。";

    /// <summary>
    /// 配置成功必须同时满足：方向槽有效、请求编号有效、当前槽位实际指向该编号、名称可读。
    /// 这里比较的是槽位索引 Position，不是物品编号；名称缺失不拼半句。
    /// </summary>
    internal static string? SetSuccessText(int position, int requestedItemId, int actualItemId, string? name)
    {
        if (position < 0 || position > 3 || requestedItemId <= 0) return null;
        if (actualItemId != requestedItemId) return null;
        if (string.IsNullOrWhiteSpace(name)) return null;
        var direction = EquipLayout.ShortcutDirection(position);
        if (direction == null) return null;
        return $"随身物品{direction}，已配置{name!.Trim()}。";
    }

    /// <summary>实际使用后的整句；这里才加需求指定的“剩余”，负数或无名不生成句子。</summary>
    internal static string? UseText(string? name, int remaining)
    {
        if (remaining < 0 || string.IsNullOrWhiteSpace(name)) return null;
        return $"{name!.Trim()}；{remaining}";
    }
}
