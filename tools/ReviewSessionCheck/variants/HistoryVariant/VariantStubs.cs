namespace WkAccess.A11y
{
    public static class MonotonicClock
    {
        // 两个程序集各自启动时刻不同。SharedNow 模拟同一个进程的统一时刻。
        public static long Now => typeof(MonotonicClock).Assembly.GetName().Name!.EndsWith("A") ? 82000 : 10;
        public static long SharedNow => 82000;
    }

    public static class A11yLog
    {
        public static void Debug(string message) { }
        public static void Info(string message) { }
        public static void Warning(string message) { }
        public static void Error(string message) { }
    }
}
