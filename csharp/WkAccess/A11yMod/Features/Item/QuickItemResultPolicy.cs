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
        return $"{name!.Trim()}剩余{remaining}";
    }
}

/// <summary>
/// 使用结算的去重边界。只记录游戏背包确认过的数量变化：
/// 增加只清该物品的旧记录（补货后可再次 1→0）；减少按 (Before, After) 判重；
/// 不同物品互不干扰。换玩家/存档/世界或模组重挂时整体清空，不按时间屏蔽。
/// </summary>
internal sealed class QuickItemUseGate
{
    readonly object _gate = new object();
    readonly Dictionary<int, LastUse> _last = new Dictionary<int, LastUse>();
    object? _player;
    object? _root;
    object? _world;
    int _levelId;
    bool _hasSession;

    readonly struct LastUse
    {
        internal readonly int Before;
        internal readonly int After;
        internal LastUse(int before, int after) { Before = before; After = after; }
    }

    internal void Reset()
    {
        lock (_gate)
        {
            _last.Clear();
            _player = null;
            _root = null;
            _world = null;
            _levelId = 0;
            _hasSession = false;
        }
    }

    /// <summary>换人、换档、换世界或读图时清空；返回 true 表示旧会话记录已作废。</summary>
    internal bool NoteSession(object? player, object? root, object? world, int levelId)
    {
        lock (_gate)
        {
            if (_hasSession
                && ReferenceEquals(_player, player)
                && ReferenceEquals(_root, root)
                && ReferenceEquals(_world, world)
                && _levelId == levelId)
                return false;
            _last.Clear();
            _player = player;
            _root = root;
            _world = world;
            _levelId = levelId;
            _hasSession = true;
            return true;
        }
    }

    /// <summary>
    /// 只在实际背包余量已经等于 NewValue 后调用。eligible 表示已确认为本机、合法耗材、
    /// 原生使用原因且 OldValue&gt;NewValue。返回 true 才是应该播报的新一次使用。
    /// </summary>
    internal bool ObserveUse(int itemId, int before, int after, bool eligible)
    {
        lock (_gate)
        {
            if (itemId <= 0 || before < 0 || after < 0 || before == after) return false;
            if (after > before)
            {
                _last.Remove(itemId);
                return false;
            }
            if (!eligible) return false;
            if (_last.TryGetValue(itemId, out var last) && last.Before == before && last.After == after)
                return false;
            _last[itemId] = new LastUse(before, after);
            return true;
        }
    }
}
