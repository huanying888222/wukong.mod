using CsB1;
using ResB1;
using b1.GSSvc;
using WkAccess.A11y.UE;

namespace WkAccess.BM.UI;

/// <summary>
/// 第 07、10 项只读数据入口：随身物品当前槽位、实际余量、名称和归属。
/// 不写游戏字段，不发 RPC，也不保存可被旧场景/旧存档沿用的游戏对象。
/// </summary>
internal static class QuickItemResultReader
{
    /// <summary>读当前玩家某个快捷槽真正指向的物品编号。null=这一拍读不到；0=空槽。</summary>
    internal static int? ReadSlotItemId(int position)
    {
        try
        {
            if (position < 0 || position > 3) return null;
            var player = GSG.GamePlayer;
            if (player == null) return null;
            var slots = player.Actor.Wear.ShortcutsList.ValueList;
            if (slots == null) return null;
            int? value = null;
            foreach (var slot in slots)
            {
                if (slot == null || slot.Position != position) continue;
                if (value.HasValue || slot.ItemId < 0) return null;
                value = slot.ItemId;
            }
            return value; // 取消操作将 ItemId 置零。读不到该行不能当作清空。
        }
        catch { return null; }
    }

    /// <summary>从当前玩家背包读物品真实余量。读取异常返回 false，不能当作数量 0。</summary>
    internal static bool TryReadRemaining(int itemId, out int remaining)
    {
        remaining = 0;
        try
        {
            if (itemId <= 0 || GameDBRuntime.GetItemDesc(itemId) == null) return false;
            var player = GSG.GamePlayer;
            if (player == null) return false;
            var bag = player.BagHelper;
            if (bag == null) return false;
            remaining = bag.GetBagItemNum(itemId);
            return true;
        }
        catch
        {
            remaining = 0;
            return false;
        }
    }

    internal static string? ResolveItemName(int itemId)
    {
        if (itemId <= 0) return null;
        try { return BagItemTracker.ResolveItemName(itemId); }
        catch { return null; }
    }

    /// <summary>
    /// 只认原生使用会触发物品效果的两种原因，并要求物品是可用于快捷使用的消耗品。
    /// Wine / WinePartner 走葫芦泡制体系，不属于这里的使用结果。
    /// </summary>
    internal static bool IsNativeUse(ChangeReason? reason)
    {
        try
        {
            if (reason == null) return false;
            var serverReason = CSRpc.GetServerOPReason(reason);
            return serverReason == OPReason.ItemUse || serverReason == OPReason.PlayerCostItem;
        }
        catch { return false; }
    }

    /// <summary>核对物品配置与耗材类型，防止拿普通材料、装备、酒品的数量变化冒充使用。</summary>
    internal static bool IsUsableConsumable(int itemId)
    {
        try
        {
            if (itemId <= 0) return false;
            var item = GameDBRuntime.GetItemDesc(itemId);
            if (item == null || item.ItemType != ItemType.Consume) return false;
            var consume = GameDBRuntime.GetConsumeDesc(itemId);
            if (consume == null) return false;
            return consume.Type == ConsumeType.Elixir
                || consume.Type == ConsumeType.RecoverHp
                || consume.Type == ConsumeType.RecoverMp;
        }
        catch { return false; }
    }

    /// <summary>背包数量通知属于当前本机玩家：PlayerState 未销毁，其 Pawn 就是当前受控 Pawn。</summary>
    internal static bool IsLocalPlayerBag(BagItemBlind? instance, APlayerState? state)
    {
        try
        {
            if (instance == null || state == null || state.IsDestroyed) return false;
            var controlled = WkUtils.GetControlledPawn();
            if (controlled == null || controlled.IsDestroyed) return false;
            var pawn = state.GetPawn();
            return pawn != null && !pawn.IsDestroyed && ReferenceEquals(pawn, controlled);
        }
        catch { return false; }
    }

    /// <summary>会话身份补充：同一个 GamePlayer 对象换存档时 RoleDataCS 也会换。</summary>
    internal static object? ReadSessionRoot()
    {
        try { return GSG.GamePlayer?.DSRoleDataCS; }
        catch { return null; }
    }

    internal static object? ReadSessionWorld()
    {
        try { return WkUtils.GetWorld(); }
        catch { return null; }
    }
}
