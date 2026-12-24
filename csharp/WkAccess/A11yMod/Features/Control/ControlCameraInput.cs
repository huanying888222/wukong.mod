using System.Runtime.InteropServices;

namespace WkAccess.A11yMod.Features.Control;

/// <summary>
/// 方向键的原始按下状态读取（<c>GetAsyncKeyState</c> 的唯一入口）。
/// <para><b>2026-12-24（模块化重构·Control 第三步）</b>：从
/// <see cref="WkAccess.A11yMod.CameraTurnKeys"/> 末尾那个私有 P/Invoke 原样搬出，读法与
/// 异常兜底（读不到 = 没按）不变。CameraTurnKeys 只负责「这拍谁有资格转镜头、转多少」，
/// 设备状态归这里。</para>
/// <para><b>为什么只是搬一个方法也要单列</b>：离线验证必须能模拟方向键按下而不向真实系统
/// 发键/读真实设备状态——本类就是那条可以整体替换的边界（测试项目用同名的模拟实现替身，
/// 正式源码不动）。只读，不发送任何输入。</para>
/// </summary>
internal static class ControlCameraInput
{
    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int vKey);

    /// <summary>虚拟键当前是否处于按下状态（读不到按「没按」处理）。</summary>
    public static bool IsKeyDown(int virtualKey)
    {
        try { return (GetAsyncKeyState(virtualKey) & 0x8000) != 0; }
        catch { return false; }
    }
}
