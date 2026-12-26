using WkAccess.A11y;

namespace WkAccess.A11yMod;

/// <summary>
/// 学生 1 独占的录入增量：只补普通核心录入口有意不接收的两类键。
/// 1. Insert 开始的特殊键盘录入可交回 BackSpace/Insert 等键；2. 右 Shift/右 Ctrl 可作持续动作主键。
/// 冲突、保存失败、继续等待、按值生效的规则与既有 OnKeyboardKey 完全相同。
/// </summary>
internal static partial class ModBindingCore
{
    static ModBindingCore()
    {
        // 只在专用录入里作为主键写入；普通 OnKeyboardKey 仍先按 IsKeyboardModifier 走修饰键分支。
        // 放这里是为了重载/冷启动：读到已保存的 RightShift 或 RightControl 时也必须认作可读键。
        KnownKeys.Add("RightShift");
        KnownKeys.Add("RightControl");
    }

    internal static bool EditorLiteralKeyboard(string keyName, bool shift, bool ctrl, bool alt)
    {
        lock (Gate)
        {
            if (!_started || _captureDevice != BindingDevice.Keyboard) return false;
            if (!KnownKeys.Contains(keyName))
            {
                SetCaptureFailureUnsafe(BindingResultCode.InvalidBinding, "这个键暂不支持，请再按一个键");
                Speak(_lastCaptureMessage);
                return true;
            }
            int bits = _captureModifierBits | (shift ? 1 : 0) | (ctrl ? 2 : 0) | (alt ? 4 : 0);
            var chord = new ModKeyChord(keyName,
                (bits & 1) != 0 ? BindingModifier.Yes : BindingModifier.No,
                (bits & 2) != 0 ? BindingModifier.Yes : BindingModifier.No,
                (bits & 4) != 0 ? BindingModifier.Yes : BindingModifier.No);
            if (!_byId.TryGetValue(_captureActionId ?? "", out var action)) { ResetCaptureTransientUnsafe(); return true; }
            var conflict = FindConflictKeyboardUnsafe(action, chord);
            if (conflict != null)
            {
                _lastCaptureCode = BindingResultCode.Conflict;
                _lastCaptureMessage = BindingEditor.Pretty($"{DescribeChord(chord)}，{conflict.Name}在用，换个键");
                A11yLog.Info($"[绑定核心] 拒绝专用录入：{_lastCaptureMessage}；旧绑定未覆盖，仍等新键");
                Speak(_lastCaptureMessage);
                return true;
            }
            var result = SetKeyboardBinding(action.Id, chord);
            _lastCaptureCode = result.Code;
            _lastCaptureMessage = BindingEditor.Pretty(result.Message);
            if (result.Ok) ResetCaptureTransientUnsafe();
            Speak(_lastCaptureMessage);
            return true;
        }
    }
}
