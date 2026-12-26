using UnrealEngine.InputCore;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Features.Control;
using WkAccess.A11yMod.Patches;
using WkAccess.BM;

namespace WkAccess.BM.Navigation;

/// <summary>
/// AD659 第六批学生 4：真实 XInputPoller 到 BindingPad 的窄接线。
/// 只在 BindingPad 安装后走这里；主副本没有安装时原第五批/第四批路径原样保留。
/// 数字键来自原有游戏按键事件，扳机来自 TickFrame 的原 33ms 手柄采样；本文件没有新循环。
/// </summary>
public static partial class XInputPoller
{
    static string? PadBindingControl(FKey key)
    {
        if (key.Equals(EKeys.Gamepad_DPad_Up)) return "Up";
        if (key.Equals(EKeys.Gamepad_DPad_Down)) return "Down";
        if (key.Equals(EKeys.Gamepad_DPad_Left)) return "Left";
        if (key.Equals(EKeys.Gamepad_DPad_Right)) return "Right";
        if (key.Equals(EKeys.Gamepad_FaceButton_Bottom)) return "A";
        if (key.Equals(EKeys.Gamepad_FaceButton_Right)) return "B";
        if (key.Equals(EKeys.Gamepad_FaceButton_Left)) return "X";
        if (key.Equals(EKeys.Gamepad_FaceButton_Top)) return "Y";
        if (key.Equals(EKeys.Gamepad_RightShoulder)) return "RB";
        if (key.Equals(EKeys.Gamepad_LeftThumbstick)) return "L3";
        if (key.Equals(EKeys.Gamepad_RightThumbstick)) return "R3";
        if (key.Equals(EKeys.Gamepad_Special_Right)) return "Start";
        if (key.Equals(EKeys.Gamepad_Special_Left)) return "Back";
        return null;
    }

    /// <summary>保留旧组合静默/扳机搭档判定所需的按键现况，不再由这些位触发旧动作。</summary>
    static void MarkInstalledHeld(string control, bool down)
    {
        switch (control)
        {
            case "Up": _dpUpHeld = down; break;
            case "Down": _dpDownHeld = down; break;
            case "Left": _dpLeftHeld = down; break;
            case "Right": _dpRightHeld = down; break;
            case "A": _aHeld = down; break;
            case "B": _bHeld = down; break;
            case "X": _xHeld = down; break;
            case "Y": _yHeld = down; break;
            case "RB": _rbHeld = down; break;
            case "L3": _l3Held = down; break;
            case "R3": _r3Held = down; break;
            case "Start": _startHeld = down; break;
            case "Back": _backHeld = down; break;
        }
    }

    static void InstalledDirectionDown(StanceDirection stance)
    {
        // 即使已改绑也必须记录旧方向按下，原生闸才知道应拦住哪一次请求。
        // 是否计入三连、是否允许重放由 StanceGestureGate 按当前有效绑定决定。
        StanceGestureGate.NoteDirectionDown(stance, StanceGestureEligible(EnvironmentScanSpeaker.IsInputPageBlocked()));
    }

    static void InstalledKeyDownNativeHooks(FKey key)
    {
        if (key.Equals(EKeys.Gamepad_DPad_Left)) InstalledDirectionDown(StanceDirection.Left);
        else if (key.Equals(EKeys.Gamepad_DPad_Up)) InstalledDirectionDown(StanceDirection.Up);
        else if (key.Equals(EKeys.Gamepad_DPad_Right)) InstalledDirectionDown(StanceDirection.Right);
        else if (BindingPad.HasAnyOriginalGesture()) StanceGestureGate.NoteOtherGamepadKey();
    }

    static void InstalledKeyUpNativeHooks(FKey key, BindingPadOutcome outcome)
    {
        StanceDirection dir;
        if (key.Equals(EKeys.Gamepad_DPad_Left)) { dir = StanceDirection.Left; }
        else if (key.Equals(EKeys.Gamepad_DPad_Up)) { dir = StanceDirection.Up; }
        else if (key.Equals(EKeys.Gamepad_DPad_Right)) { dir = StanceDirection.Right; }
        else return;
        StanceGestureGate.NoteDirectionUp(dir, outcome.ShortPress,
            StanceGestureEligible(EnvironmentScanSpeaker.IsInputPageBlocked()), outcome.TeleportRequested);
    }

    /// <summary>已安装统一引擎时，世界/背包的 13 个数字手柄键只从这里走一次。</summary>
    static void InstalledBindingKey(FKey key, bool down, long now)
    {
        string? control = PadBindingControl(key);
        if (control == null) return;
        var context = BindingInput.CurrentBindingContext();
        bool active = context != BindingContext.None;
        if (!active)
        {
            // 已经从世界切进菜单/确认/录入/失焦：撤销本轮，松开尾沿不再落到旧表。
            if (BindingPad.HasLiveState) BindingPad.Reset();
            MarkInstalledHeld(control, false);
            return;
        }

        bool begin = down && (context & BindingContext.World) != 0 && !BindingPad.IsControlHeld(control);

        string? skipAction = null;
        bool cloudFire = false;
        if (!down && (context & BindingContext.World) != 0 && key.Equals(EKeys.Gamepad_DPad_Down) && BindingPad.UsesOriginalGesture("kb.cloud.toggle"))
        {
            // 默认招云仍是旧 CloudMoveGate 按原生回调计数；这里只沿用原来那张跳过扫怪的牌。
            if (CloudMoveGate.ConsumeCloudPress(out cloudFire)) skipAction = "kb.scan.enemy";
        }

        var outcome = BindingPad.ButtonDetailed(control, down, now, context, skipAction);
        // 页面或布局变化可能在 ButtonDetailed 中清掉上一轮归属。清理完成后才记本轮方向。
        if (begin) InstalledKeyDownNativeHooks(key);
        MarkInstalledHeld(control, down);
        if (!down)
        {
            if ((context & BindingContext.World) != 0 && outcome.HadCycle) InstalledKeyUpNativeHooks(key, outcome);
            if (cloudFire) FThreading.RunOnGameThread(EnvironmentScanSpeaker.CancelCurrentScan);
        }
    }
}
