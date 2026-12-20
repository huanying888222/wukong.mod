using WkAccess.LifecycleCheck;

namespace WkAccess.A11y;

/// <summary>
/// 仅替代日志输出。每一条日志都记入当前场景的原始事件，便于与真实回调区分。
/// </summary>
public static class A11yLog
{
    public static void Info(string message) => Log("Info", message);
    public static void Warning(string message) => Log("Warning", message);
    public static void Error(string message) => Log("Error", message);
    public static void Deinit() { }

    static void Log(string level, string message)
    {
        EventRecorder.Current?.Record("log", level, message);
    }
}
