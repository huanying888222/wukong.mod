using System.Threading;

namespace WkAccess.BM.Features.Control;

/// <summary>
/// 战斗锁敌「这一次请求」的序号令牌：新的锁定/解锁请求一进来就开新号，旧号上的
/// 「转镜头完成回调 / 延迟重试原生锁」一律判废。
/// <para><b>2026-12-24（模块化重构·Control 第三步）</b>：<see cref="WkAccess.A11yMod.GameTargetLock"/>
/// 在「锁 A」→ 10 米外强行锁定 → 转镜头（<c>CameraTurnKeys.SeekTo</c>）→ 转好后重试原生锁
/// （<c>CameraTurnKeys.RunAfter</c> 300ms 后再试一次）这条链路上原本没有任何身份标识：
/// 用户在这几百毫秒里改锁同名的 B、再按一次解锁或 Alt+回车全解，旧链路的迟到回调仍会执行，
/// 只能靠 <c>NavMenu.IsEnemyLockedOn(A)</c> 等下游守卫事后挡住；一旦槽位仍留在 A 上，
/// 旧回调就会重新去锁 A，抢新目标。</para>
/// <para>这里只提供「开新号 / 判旧号」这一条纯身份规则：<see cref="Begin"/> 在新请求入口调用，
/// <see cref="Cancel"/> 在解锁请求入口调用，被投递的回调捕获自己的号并在执行时核对
/// <see cref="IsCurrent"/>。它不保存目标、不保存锁状态、不读游戏数据——真正的目标仍由
/// 调用方参数携带（<c>CancelSeek(string why)</c> 的签名不因此改变）。</para>
/// </summary>
internal sealed class ControlLockAttemptToken
{
    internal static readonly ControlLockAttemptToken Shared = new();
    int _current;

    // 允许第一把锁之前执行全解。新请求、解锁或镜头停机都会使已排队的旧操作失效。
    internal int Snapshot => Volatile.Read(ref _current);

    /// <summary>开一个新号并返回（新请求从这里开始）。</summary>
    public int Begin() => Interlocked.Increment(ref _current);

    /// <summary>作废当前号（有新请求或解锁请求不需要继续旧链路时调用）。</summary>
    public void Cancel() => Interlocked.Increment(ref _current);

    /// <summary>这个号还是最新的那个吗（0 永远不算，旧回调拿到的号必然不等于新号）。</summary>
    public bool IsCurrent(int token) => token != 0 && Volatile.Read(ref _current) == token;
}
