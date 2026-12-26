namespace WkAccess.BM.Navigation;

public static partial class NavMenu
{
    /// <summary>AD659-61：确认时按引用核对仍是原来的活锁槽，不能拿已解锁或换锁后的旧请求继续。</summary>
    internal static bool IsCurrentLockReference(NavPoint? target)
        => target != null && (ReferenceEquals(target, _landmarkLock) || ReferenceEquals(target, _enemyLock)
            || ReferenceEquals(target, _interactLock) || ReferenceEquals(target, _storyLock));
}
