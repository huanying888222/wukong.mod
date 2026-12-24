namespace WkAccess.BM.Features.Control;

/// <summary>
/// 手柄「短按 / 长按 / 双击 / 三连」的时间判据（纯函数，不读设备、不存状态）。
/// <para><b>2026-12-24（模块化重构·Control 第三步）</b>：从
/// <see cref="WkAccess.BM.Navigation.XInputPoller"/> 里散落的各处内联比较原样抽出。
/// 比较符、边界含义、时间戳 0 表示「没有前一按」的口径都保持原样：</para>
/// <list type="bullet">
/// <item>长按：按下时刻没记到（<c>&lt; 0</c>）或按住<b>严格超过</b>阈值才算长按；恰好等于阈值仍算短按
/// （原式 <c>heldMs &lt; 0 || heldMs &gt; LONG_PRESS_MS</c>）。</item>
/// <item>短按：按住时长<b>不超过</b>上限（原式 <c>heldMs &gt;= 0 &amp;&amp; heldMs &lt;= 上限</c>）。</item>
/// <item>双击：上一次有效松开时刻非 0，且两次松开间隔<b>小于等于</b>窗口（原式
/// <c>last != 0 &amp;&amp; now - last &lt;= 窗口</c>）。三连在双击成立之上再看「上一次与上上次」也在窗口内。</item>
/// <item>长按看门狗的重挂间隔：输入型页面挡着时重挂整段长按时长，其它守卫挡着重挂复查间隔
/// （与原 <c>blockedByUi ? LONG_PRESS_MS : LONG_RECHECK_MS</c> 一致）。</item>
/// </list>
/// <para>调用方（XInputPoller）仍持有各自的按下时刻/松开时刻/已触发标志与全部守卫条件；
/// 本类只回答「这个数落在不属于它的那一边吗」。</para>
/// </summary>
public static class ControlGestureRules
{
    /// <summary>这次松开是否构成「短按」：记到过按下沿且按住不超过上限。</summary>
    public static bool IsShortTap(long heldMs, long maxMs) => heldMs >= 0 && heldMs <= maxMs;

    /// <summary>这次松开是不是「按住不放」：没记到按下沿，或按住严格超过长按阈值。</summary>
    public static bool IsLongHold(long heldMs, long longPressMs) => heldMs < 0 || heldMs > longPressMs;

    /// <summary>两次有效松开的间隔是否落在双击窗口内（窗口含端点）。<paramref name="lastReleaseMs"/>
    /// 为 0 表示没有待配对的前一按。</summary>
    public static bool IsDoublePress(long nowMs, long lastReleaseMs, long windowMs)
        => lastReleaseMs != 0 && nowMs - lastReleaseMs <= windowMs;

    /// <summary>三连：本次与上一次在窗口内，且上一次与上上一次也在窗口内（两段相邻间隔都含端点）。</summary>
    public static bool IsTriplePress(long nowMs, long lastReleaseMs, long previousReleaseMs, long windowMs)
        => IsDoublePress(nowMs, lastReleaseMs, windowMs)
           && previousReleaseMs != 0 && lastReleaseMs - previousReleaseMs <= windowMs;

    /// <summary>长按看门狗到点但守卫挡着时，下一次复查要等多久。</summary>
    public static long LongWatchRearmDelay(bool blockedByInputPage, long longPressMs, long recheckMs)
        => blockedByInputPage ? longPressMs : recheckMs;

    /// <summary>「按着」账是否已经陈旧：距上一次按键事件<b>严格超过</b>阈值（原式
    /// <c>now - last &gt; StaleClearMs</c>）。切窗口丢 KeyUp 时用它在下一拍整表清空，
    /// 免得回来后的第一下被吞掉。键盘侧（KeyboardPoller）与手柄侧（XInputPoller）共用这一句。</summary>
    public static bool IsStale(long nowMs, long lastEventMs, long staleMs)
        => nowMs - lastEventMs > staleMs;
}
