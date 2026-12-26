using System;

namespace WkAccess.A11yMod;

/// <summary>
/// AD659-06：玩家能听到的键名只从当前有效绑定取值。已交给 ModBindingCore 的动作只读
/// <see cref="ModBindingCore.GetLabel"/>（含“已清空 = null”，绝不回退旧 KeyTable 的同名行）；
/// 只有尚未迁入核心的设备条目才临时沿用原固定绑定，迁移完成后自动让位。
/// 本类只格式化文本，不保存配置、不执行动作、不订阅事件。
/// </summary>
internal static class BindingKeyText
{
    /// <summary>完整键名，等于 GetLabel：如“Shift+I键”“十字键左，单次短按”；当前未绑定或设备不支持时 null。</summary>
    internal static string? Label(string id, bool gamepad)
    {
        if (string.IsNullOrEmpty(id)) return null;

        bool known = false, coreDevice = false;
        foreach (var action in ModBindingCore.Actions)
        {
            if (!string.Equals(action.Id, id, StringComparison.Ordinal)) continue;
            known = true;
            if (action.Supports(gamepad ? BindingDevice.Gamepad : BindingDevice.Keyboard)) coreDevice = true;
            break;
        }

        // 已迁移：有效、损坏、清空三种状态全以核心为准；null 就是不能播的未绑定。
        if (coreDevice) return ModBindingCore.GetLabel(id, gamepad);

        if (gamepad)
        {
            // 第六批前手柄试听与路标是固定 LT；其他手柄条目在第五批已在核心。
            if (!known && id == "kb.sound.preview") return "LT扳机，单次短按";
            return null;
        }

        // 旧键盘路标尚未迁入核心时的唯一已知固定值；迁入后由核心给出玩家新键或清空。
        if (id == "kb.sonar.waypoint") return "退格键";

        // 旧 KeyTable 只兜住尚未迁入核心的键盘动作，绝不先于核心生效。
        if (known) return null;
        var entry = KeyTable.Get(id);
        return entry == null ? null : KeyTable.Describe(entry);
    }

    /// <summary>嵌进短句的紧凑键名：默认 V→“V”、LT→“LT”、Shift+I→“Shift+I”；未绑定 null。</summary>
    internal static string? Short(string id, bool gamepad)
    {
        string? label = Label(id, gamepad);
        if (string.IsNullOrWhiteSpace(label)) return null;
        if (!gamepad)
        {
            string key = label!.Trim();
            return key.Length > 1 && key.EndsWith("键", StringComparison.Ordinal) ? key.Substring(0, key.Length - 1) : key;
        }

        string text = label!.Trim();
        int comma = text.IndexOf('，');
        if (comma < 0) return NormalizePad(text);
        string prefix = NormalizePad(text.Substring(0, comma));
        string gesture = text.Substring(comma + 1);
        // 单次短按是单键手柄手势的默认含义，短句只说控制名；其余手势原样保留，避免把长按/双击说成短按。
        return gesture == ModPadBinding.GestureLabels[(int)BindingGesture.Tap] ? prefix : prefix + "，" + gesture;
    }

    static string NormalizePad(string prefix)
    {
        prefix = prefix.Replace("扳机", "");
        foreach (string token in new[] { "RB", "RT", "LT", "LB", "A", "B", "X", "Y", "L3", "R3", "Start", "Back" })
            prefix = prefix.Replace(token + "键", token);
        return prefix;
    }
}
