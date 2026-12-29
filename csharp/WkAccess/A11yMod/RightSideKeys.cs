using System.Runtime.InteropServices;
using UnrealEngine.InputCore;
using WkAccess.A11y;

namespace WkAccess.A11yMod;

/// <summary>
/// 模拟左 Shift 和左 Ctrl，只接受改键系统分发的持续动作。两项默认未绑定。
/// 按住期间与模拟鼠标共用前台和菜单判断，切换场景或失焦时由 BindingHold 释放。
/// </summary>
internal static class RightSideKeys
{
    // 注入用的扫描码（UE 最认这个；与玩家那份 lua/ps 脚本同一套值）
    const ushort SC_LSHIFT = 0x2A;
    const ushort SC_LCTRL = 0x1D;

    const uint KEYEVENTF_KEYUP = 0x0002;
    const uint KEYEVENTF_SCANCODE = 0x0008;

    static volatile bool _running;
    /// <summary>离线回放唯一输出口；null 时正式路径仍调 SendInput。参数：是否 Shift（否则 Ctrl）、是否按下。</summary>
    internal static Func<bool, bool, bool>? OutputSink { get; set; }
    static volatile bool _syntheticShiftHeld, _syntheticCtrlHeld;
    static int _syntheticShiftReleasedAt, _syntheticCtrlReleasedAt;
    const uint SyntheticEchoWindowMs = 500;

    /// <summary>进程级槽位：放着"当前活着的那个实例的令牌"（热重载防双响）。</summary>
    const string SlotInstance = "WkAccess.RightSideKeys.Instance";
    static readonly object _token = new();

    static bool IsSlotOwner()
    {
        try { return ReferenceEquals(AppDomain.CurrentDomain.GetData(SlotInstance), _token); }
        catch { return true; }
    }

    public static void Start()
    {
        if (_running) return;
        _running = true;
        _syntheticShiftHeld = _syntheticCtrlHeld = false;
        _syntheticShiftReleasedAt = _syntheticCtrlReleasedAt = 0;
        BindingHold.Register(BindingHold.LeftShift, () => HoldStart(true), CanStayHold, () => HoldStop(true));
        BindingHold.Register(BindingHold.LeftCtrl, () => HoldStart(false), CanStayHold, () => HoldStop(false));
        try { AppDomain.CurrentDomain.SetData(SlotInstance, _token); } catch { }
    }

    public static void Stop()
    {
        BindingHold.CancelActions(BindingHold.LeftShift, BindingHold.LeftCtrl);
        BindingHold.Unregister(BindingHold.LeftShift); BindingHold.Unregister(BindingHold.LeftCtrl);
        _running = false;
        _syntheticShiftHeld = _syntheticCtrlHeld = false;
        _syntheticShiftReleasedAt = _syntheticCtrlReleasedAt = 0;
        try
        {
            if (ReferenceEquals(AppDomain.CurrentDomain.GetData(SlotInstance), _token))
                AppDomain.CurrentDomain.SetData(SlotInstance, null);
        }
        catch { }
    }

    static bool CanStayHold() => _running && IsSlotOwner() && MouseHoldKeys.Allowed();

    static bool HoldStart(bool shift)
    {
        if (!CanStayHold())
        {
            A11yLog.Info($"[右侧键] {(shift ? "模拟左 Shift" : "模拟左 Ctrl")}未开始，当前不允许模拟按键");
            return false;
        }
        // 先立合成标记再送出：同步回送或下一帧回送的下沿都只属于替玩家按的左键，不能再去触发别的绑定。
        if (shift) { _syntheticShiftHeld = true; _syntheticShiftReleasedAt = 0; }
        else { _syntheticCtrlHeld = true; _syntheticCtrlReleasedAt = 0; }
        bool ok = Inject(shift ? SC_LSHIFT : SC_LCTRL, true,
            shift ? "模拟左Shift 按下（疾奔；持续键）" : "模拟左Ctrl 按下（跳跃；持续键）");
        if (!ok)
        {
            if (shift) _syntheticShiftHeld = false; else _syntheticCtrlHeld = false;
        }
        return ok;
    }

    static bool HoldStop(bool shift)
    {
        bool ok = Inject(shift ? SC_LSHIFT : SC_LCTRL, false,
            shift ? "模拟左Shift 松开（持续键）" : "模拟左Ctrl 松开（持续键）");
        if (shift) { _syntheticShiftHeld = false; _syntheticShiftReleasedAt = Environment.TickCount; }
        else { _syntheticCtrlHeld = false; _syntheticCtrlReleasedAt = Environment.TickCount; }
        return ok;
    }

    /// <summary>
    /// 模拟送出的 LeftShift/LeftControl 事件只在 MOD 输入层忽略（原生游戏仍收到用于疾奔/跳跃）；
    /// 回送窗口只覆盖异步返回的下沿，不是轮询、不起计时器。
    /// </summary>
    internal static bool IsSyntheticEcho(FKey key)
    {
        if (key.Equals(EKeys.LeftShift))
            return _syntheticShiftHeld || (_syntheticShiftReleasedAt != 0
                && unchecked((uint)(Environment.TickCount - _syntheticShiftReleasedAt)) < SyntheticEchoWindowMs);
        if (key.Equals(EKeys.LeftControl))
            return _syntheticCtrlHeld || (_syntheticCtrlReleasedAt != 0
                && unchecked((uint)(Environment.TickCount - _syntheticCtrlReleasedAt)) < SyntheticEchoWindowMs);
        return false;
    }

    /// <summary>注入一个键盘按键（扫描码）；返回是否真正送出。</summary>
    static bool Inject(ushort scan, bool down, string what)
    {
        try
        {
            if (OutputSink != null)
            {
                bool delivered = OutputSink(scan == SC_LSHIFT, down);
                A11yLog.Info($"[右侧键] {what}（离线记录输出，{(delivered ? "已发出" : "被拒")}）");
                return delivered;
            }
            INPUT[] a = new INPUT[1];
            a[0].type = 1;   // INPUT_KEYBOARD
            a[0].U.ki.wScan = scan;
            a[0].U.ki.wVk = 0;
            a[0].U.ki.dwFlags = KEYEVENTF_SCANCODE | (down ? 0u : KEYEVENTF_KEYUP);
            a[0].U.ki.time = 0;
            a[0].U.ki.dwExtraInfo = IntPtr.Zero;
            uint sent = SendInput(1, a, Marshal.SizeOf(typeof(INPUT)));
            // Info 级：用户报"按了没反应"时，有这一行 = 注入发出去了、没有 = 被闸挡了
            if (sent == 1) A11yLog.Info($"[右侧键] {what}");
            else A11yLog.Warning($"[右侧键] {what} 发送失败，错误码 {Marshal.GetLastWin32Error()}");
            return sent == 1;
        }
        catch (Exception ex) { A11yLog.Warning($"[右侧键] {what} 注入失败: {ex.Message}"); return false; }
    }

    // ── SendInput 的结构体（cbSize 必须是 40，所以 Mouse/Hardware 那两段也得在）──
    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT
    {
        public int dx; public int dy; public uint mouseData; public uint dwFlags;
        public uint time; public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT
    {
        public ushort wVk; public ushort wScan; public uint dwFlags;
        public uint time; public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct HARDWAREINPUT
    {
        public uint uMsg; public ushort wParamL; public ushort wParamH;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct INPUTUNION
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct INPUT
    {
        public uint type;
        public INPUTUNION U;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
}
