using UnrealEngine.InputCore;

namespace WkAccess.A11yMod;

/// <summary>
/// AD659 第 41 项的手柄窄入口：只在已经进入「无障碍提示音」子组时接管十字、A、B 与 LT 预览。
/// 其它菜单、菜单外的按键/扳机和两档手柄方案原有处理完全不动。仅事件沿，不注册轮询/定时器。
/// </summary>
internal static class SoundMenuGamepadInput
{
    static readonly HashSet<string> Held = new HashSet<string>(StringComparer.Ordinal);
    static bool _previewHeld;

    static string NameOf(FKey key)
    {
        if (key.Equals(EKeys.Gamepad_DPad_Up)) return "up";
        if (key.Equals(EKeys.Gamepad_DPad_Down)) return "down";
        if (key.Equals(EKeys.Gamepad_DPad_Left)) return "left";
        if (key.Equals(EKeys.Gamepad_DPad_Right)) return "right";
        if (key.Equals(EKeys.Gamepad_FaceButton_Bottom)) return "enter";
        if (key.Equals(EKeys.Gamepad_FaceButton_Right)) return "back";
        return "";
    }

    /// <summary>返回 true 表示这一下已由提示音子菜单消费；false 必须原样落回既有处理。</summary>
    internal static bool OnKeyDown(FKey key)
    {
        string name = NameOf(key);
        if (Held.Contains(name)) return true;
        if (!SettingsMenu.IsSoundMenuActive && !(name == "enter" && SettingsMenu.IsNarrationPreviewRow)) return false;
        if (name.Length == 0) return false;
        if (!Held.Add(name)) return true;      // 系统重复按只处理一个沿，不连翻/连开关
        switch (name)
        {
            case "up": SettingsMenu.OnUp(); break;
            case "down": SettingsMenu.OnDown(); break;
            case "left": SettingsMenu.OnLeft(); break;
            case "right": SettingsMenu.OnRight(); break;
            case "enter": SettingsMenu.OnEnter(); break;
            case "back": SettingsMenu.OnBack(); break;
        }
        return true;
    }

    internal static bool OnKeyUp(FKey key)
    {
        string name = NameOf(key);
        return name.Length != 0 && Held.Remove(name);
    }

    /// <summary>
    /// LT 只走已有的 XInput 直读拍：从松到按且在可试听行上才触发一次；
    /// 若这一按被试听消费，则它的松开沿不再交给路标声呐；门外按下从不置位，仍走原路。
    /// </summary>
    internal static bool ObserveLeftTrigger(bool down, bool wasDown, bool previewAllowed)
    {
        if (down && !wasDown && previewAllowed)
        {
            _previewHeld = true;
            SettingsMenu.PreviewCurrentSound();
        }
        if (!down)
        {
            bool consumed = _previewHeld;
            _previewHeld = false;
            return consumed;
        }
        return _previewHeld;
    }

    /// <summary>丢键沿时清掉按键账，不动扳机“这一次松开仍归试听”的账。</summary>
    internal static void ResetKeys() => Held.Clear();

    /// <summary>丢手柄/卸载时连同扳机账一起作废，不留下待消费的松开。</summary>
    internal static void ResetTrigger() => _previewHeld = false;

    internal static void Reset() { ResetKeys(); ResetTrigger(); }
}
