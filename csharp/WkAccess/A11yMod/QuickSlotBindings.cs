using WkAccess.A11y;

namespace WkAccess.A11yMod;

internal static partial class QuickSlotAction
{
    // 列表顺序是玩家看到的左、上、右、下；最后一项才是游戏原生槽索引。
    internal static readonly (string Id, string Direction, int Position)[] Slots =
    {
        ("kb.item.left",  "左", 3),
        ("kb.item.up",    "上", 0),
        ("kb.item.right", "右", 1),
        ("kb.item.down",  "下", 2),
    };

    internal static void RegisterBindings()
    {
        foreach (var slot in Slots)
        {
            string id = slot.Id;
            ModBindingCore.SetHandler(id, pad => !pad && TryUse(id));
        }
    }

    /// <summary>
    /// 四个 ID 分别返回本次输入是否已由本动作处理。
    /// 未知 ID 或模块未挂载返回 false，不抢输入；模块在岗时，合法 ID 即使因界面闸、空槽、
    /// 库存为零、读取失败、冷却或游戏拒绝而未使用物品，也返回 true，绝不透传给另一个动作。
    /// true 只表示输入已消费，不表示原生使用成功。
    /// </summary>
    internal static bool TryUse(string actionId)
    {
        int position = -1;
        for (int i = 0; i < Slots.Length; i++)
        {
            if (string.Equals(actionId, Slots[i].Id, StringComparison.Ordinal))
            {
                position = Slots[i].Position;
                break;
            }
        }
        if (position < 0 || !_mounted) return false;
        try
        {
            Use(position);
        }
        catch (Exception ex)
        {
            A11yLog.Warning(LogPrefix + "快捷动作异常，已隔离，不影响后续输入：" + ex.GetType().Name);
        }
        return true;
    }
}
