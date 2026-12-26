namespace WkAccess.A11yMod.Features.Control;

/// <summary>本项接管的三个十字键；左右还可能是既有传送双击的来源，上键没有传送双击。</summary>
internal enum StanceDirection
{
    Left = 0,
    Up = 1,
    Right = 2,
}

/// <summary>一次有效松开在纯手势账本里的结果；真正的请求/播报由运行层和游戏成功事件决定。</summary>
internal enum StanceGestureOutcome
{
    None = 0,
    Counted = 1,
    Request = 2,
}

/// <summary>
/// 第 42 项的手势账本：只接短按的“松开沿”，不读设备、不读游戏对象、不发请求、不发声。
///
/// <para><b>口径</b>：同一方向连续三次有效短按；相邻两次有效松开的单调间隔均 &lt;= 200ms
/// （闭区间）。第三次有效松开给出一次 <see cref="StanceGestureOutcome.Request"/> 并从头计数；
/// 四、五、六连按因此为第一组三次请求一次，第四起重新算。改变方向先清旧方向账。
/// 长按、组合、菜单等在运行层的 <c>eligible</c>/<c>shortPress</c> 判为假时，不计数且清账；
/// 已锁定的双击传送在松开沿由既有 400ms 规则先判定，<c>teleportRequested=true</c> 立即清账，
/// 它优先于三连，不等待第三下。</para>
///
/// <para><b>时间</b>：所有 <c>nowMs</c> 必须来自同一单调时钟（生产为
/// <see cref="global::WkAccess.A11y.MonotonicClock.Now"/>）；不是墙钟，也不使用有符号
/// <c>Environment.TickCount</c> 回绕口径。本账本不取时间：运行层在真正的按下/松开沿各取一次。
/// 时间倒退视为跨上下文，绝不算有效间隔。</para>
///
/// <para>不存定时器、线程、取消令牌；一个静态实例只在内存里保留当前按住的键、上一方向、
/// 已计次数和上一有效松开时刻。运行层在失焦清账、设备变化、组合闸门、换图、卸载和重载时
/// 调 <see cref="Cancel"/>。</para>
/// </summary>
internal sealed class StanceGesturePolicy
{
    internal const long ReleaseWindowMs = 200;
    internal const int PressesNeeded = 3;

    StanceDirection? _pendingDirection;
    long _pendingAtMs;
    bool _pendingEligible;

    StanceDirection? _streakDirection;
    int _streakCount;
    bool _hasLastRelease;
    long _lastReleaseMs;

    internal int Count => _streakCount;
    internal StanceDirection? Pending => _pendingDirection;
    internal StanceDirection? StreakDirection => _streakDirection;

    /// <summary>按下沿：只记起点与当时是否属于可计上下文；不改已有的已松开计数（换方向除外）。</summary>
    internal void Down(StanceDirection direction, long nowMs, bool eligible)
    {
        if (_pendingDirection.HasValue)
        {
            // 同方向重复 Down 是输入层已挡住的重复；异方向同时按住是组合，整笔作废。
            // 两者都不允许其后的 Up 续接旧三连。
            Cancel();
            _pendingDirection = direction;
            _pendingAtMs = nowMs;
            _pendingEligible = false;
            return;
        }

        if (!_streakDirection.HasValue || _streakDirection.Value != direction)
            ClearStreak();
        if (!eligible) ClearStreak();

        _pendingDirection = direction;
        _pendingAtMs = nowMs;
        _pendingEligible = eligible;
    }

    /// <summary>
    /// 松开沿：<paramref name="shortPress"/> 来自既有输入层对本次按住的判定（长按/丢沿为假）；
    /// <paramref name="eligible"/> 是松开当时复核的上下文；<paramref name="teleportRequested"/>
    /// 是既有左右 400ms 双击判定本轮已发起的传送询问。只有完整三次计数才返回 Request。
    /// </summary>
    internal StanceGestureOutcome Up(StanceDirection direction, long nowMs, bool shortPress, bool eligible, bool teleportRequested)
    {
        if (!_pendingDirection.HasValue || _pendingDirection.Value != direction)
        {
            // 没记到匹配的按下沿（例如失焦/设备变化先清了账）：不允许凭残留向上计数。
            if (teleportRequested) Cancel();
            return StanceGestureOutcome.None;
        }

        long downAt = _pendingAtMs;
        bool downEligible = _pendingEligible;
        _pendingDirection = null;
        _pendingEligible = false;

        if (teleportRequested)
        {
            // 传送询问优先：发起即清，第三下若进确认框只能按确认框规则处理，不能借这半截凑三连。
            ClearStreak();
            return StanceGestureOutcome.None;
        }
        if (!eligible || !shortPress || !downEligible || nowMs < downAt)
        {
            ClearStreak();
            return StanceGestureOutcome.None;
        }

        if (!_streakDirection.HasValue || _streakDirection.Value != direction
            || !_hasLastRelease || nowMs < _lastReleaseMs || nowMs - _lastReleaseMs > ReleaseWindowMs)
            _streakCount = 1;
        else
            _streakCount++;

        _streakDirection = direction;
        _hasLastRelease = true;
        _lastReleaseMs = nowMs;

        if (_streakCount < PressesNeeded) return StanceGestureOutcome.Counted;

        // 满三下一次；第四下从新一组第一下算。即使随后的游戏请求失败，也不会拿同一笔重复发。
        ClearStreak();
        return StanceGestureOutcome.Request;
    }

    /// <summary>换方向、组合、长按/菜单失效、传送优先、失焦/设备/场景/停止等边界清掉所有半截账。</summary>
    internal void Cancel()
    {
        _pendingDirection = null;
        _pendingAtMs = 0;
        _pendingEligible = false;
        ClearStreak();
    }

    void ClearStreak()
    {
        _streakDirection = null;
        _streakCount = 0;
        _hasLastRelease = false;
        _lastReleaseMs = 0;
    }
}
