namespace WkAccess.BM.Battle;

/// <summary>
/// AD659-48 给 ControlBoundaryCheck 补的唯一链接依赖：正式 GameTargetLock 在直接调原生锁定/清锁时
/// 只加了一层来源标记供新专项使用；旧回归不执行新观察器，因此这里只提供无副作用的空作用域。
/// 不改任何旧断言、替身读数或 ControlBoundaryCheck 的行为判断。
/// </summary>
internal static class NativeLockObserver
{
    internal readonly struct ProgrammaticSourceScope : IDisposable
    {
        public void Dispose() { }
    }

    internal static ProgrammaticSourceScope UseProgrammaticSource() => default;
}
