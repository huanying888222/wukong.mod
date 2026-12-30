using UnrealEngine.InputCore;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

/// <summary>
/// AD659-05 第 23 项：复查门的专用手柄适配（只负责门已打开后的方向、确认、返回）。
///
/// <para><b>入口</b>：由公共接线在 <c>XInputPoller.OnKeyDown/OnKeyUp</c> 的旧分支之前询问；
/// 开门动作仍由统一绑定层回调 <see cref="ReviewShortcutAction.TryOpen"/>。本类不看绑定，
/// 所以无论复查由 F3 还是独立快捷入口打开，同一门内习惯都一致；门关且无尾巴时恒不接管。</para>
///
/// <para><b>映射沿用现有菜单/复查浏览语义</b>：十字上下翻阅，左右切分类；
/// A 重读当前条，B 返回关闭。只在按下沿动作，重复按下和按住丢弃；X/Y/肩键/摇杆键/Start/Back
/// 在门内只吞下，不串扫描、锁定、切棍、选药或原生确认。所有动作都调用原 <see cref="ReviewMode"/>，
/// 共用本次游戏的复查记录、游标、空表/边界原文和原有读屏出口，不另建历史或语音通道。</para>
///
/// <para><b>尾巴与恢复</b>：门内按下的键一直记到对应松开；B 关门的同一按下也已记账，
/// 之后松开的 B、邻键或仍按着的方向都不会落回原世界分支。尚未全部松开时新按只吞不动作。
/// 主副本单独编译；公共 XInputPoller 补丁在 Start/Unbind/清账时调用 <see cref="Reset"/>，
/// 重复初始化、卸载、失焦清账后不保留旧按住账。</para>
/// </summary>
internal static class ReviewShortcutGamepad
{
    static readonly object Gate = new();
    static readonly HashSet<FKey> Held = new();
    static bool _suppressOpeningPress;

    /// <summary>
    /// 公共 XInputPoller 接线时装配：“刚用快捷入口开门，清掉旧手柄按住账/长按看门狗”。
    /// 主副本单独编译不赋值；门内适配自身仍可测试，接线镜像会把旧账与 Reset 一起清。
    /// </summary>
    internal static Action? ResetWorldInput { get; set; }

    /// <summary>由 <see cref="ReviewShortcutAction.TryOpen"/> 在本次刚打开门后调用；标记同一输入的尾巴。</summary>
    public static void OnOpened(bool fromGamepad)
    {
        try { ResetWorldInput?.Invoke(); }
        catch (Exception ex) { A11yLog.Warning($"[ReviewShortcut] 清理旧手柄按住账异常: {ex.GetType().Name}"); }
        lock (Gate)
        {
            Held.Clear();
            _suppressOpeningPress = fromGamepad;
        }
    }

    /// <summary>Stop/失焦清账：释放所有按住账和本次开门标记。</summary>
    public static void Reset()
    {
        lock (Gate)
        {
            Held.Clear();
            _suppressOpeningPress = false;
        }
    }

    /// <summary>
    /// 公共 XInputPoller 的按下/松开入口。返回 true = 这一下归复查门，调用方立即 return；
    /// false = 照原分发。只处理手柄键，键盘等其它键永远不接管。
    /// </summary>
    public static bool HandleKey(FKey key, bool down)
    {
        if (!IsGamepadKey(key)) return false;
        lock (Gate)
        {
            bool open = ReviewMode.IsOpen;
            if (!open && Held.Count == 0)
            {
                _suppressOpeningPress = false;
                return false;
            }
            if (!down)
            {
                // 门内或关门后的尾巴：只清自己的账，绝不交给原 OnKeyUp 触发扫描/锁定/状态。
                Held.Remove(key);
                return true;
            }
            if (!Held.Add(key)) return true;             // 门内自动重复只算一下
            if (_suppressOpeningPress)
            {
                // 这一下是刚打开复查的同一输入：记入待松开的账，但绝不再当确认/返回/翻阅。
                _suppressOpeningPress = false;
                A11yLog.Info("[ReviewShortcut] 手柄开门这一下不重复消费为门内动作");
                return true;
            }
            if (!open) return true;                       // 关门后仍有未松开的手柄键：只吞不动作
            return Dispatch(key);
        }
    }

    static bool Dispatch(FKey key)
    {
        if (key.Equals(EKeys.Gamepad_DPad_Left)) ReviewMode.PreviousCategory();
        else if (key.Equals(EKeys.Gamepad_DPad_Right)) ReviewMode.NextCategory();
        else if (key.Equals(EKeys.Gamepad_DPad_Up))
        {
            A11yLog.Info("[ReviewShortcut] 手柄复查：上一条");
            ReviewMode.Prev();
        }
        else if (key.Equals(EKeys.Gamepad_DPad_Down))
        {
            A11yLog.Info("[ReviewShortcut] 手柄复查：下一条");
            ReviewMode.Next();
        }
        else if (key.Equals(EKeys.Gamepad_FaceButton_Bottom))
        {
            A11yLog.Info("[ReviewShortcut] 手柄复查：重读当前条");
            ReviewMode.ReadCurrent();
        }
        else if (key.Equals(EKeys.Gamepad_FaceButton_Right))
        {
            // 只在门确实开着时关；Held 保留到对应松开，关门后尾巴仍由本适配器吞掉。
            ReviewMode.Back();
            A11yLog.Info("[ReviewShortcut] 手柄复查：返回");
        }
        // 其余手柄键（X/Y/肩键/摇杆按下/Start/Back）在门内只吞下，绝不落回原世界分支。
        return true;
    }

    // 只收手柄按键。键盘字母/数字/F 键即使也从 XInputPoller 这条游戏事件流经过，也立刻放行。
    static bool IsGamepadKey(FKey key)
    {
        // 与实际键表同一套 FKey → 名 的反查，避免依赖 FKey.ToString() 的实现格式。
        return KeyTable.KeyName(key).StartsWith("Gamepad_", StringComparison.Ordinal);
    }
}
