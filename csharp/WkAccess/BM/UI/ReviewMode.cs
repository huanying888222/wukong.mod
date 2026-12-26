using UnrealEngine.InputCore;
using WkAccess.A11y;

namespace WkAccess.BM.UI;

/// <summary>
/// 语音复查门（AD659 第 21 项，沿用原 F3 入口，不新增打开快捷键）。
///
/// <para><b>翻阅口径</b>：打开时从最新一条开始；↑/← 向旧一条，↓/→ 向新一条；
/// PageUp/PageDown 每次向旧/向新 20 条，不足 20 条时停在首/尾；Home 到最早，End 到最新，
/// 回车重读当前条。游标按记录 ID 定位，打开后新增记录不会让当前条漂移；
/// 当前条被 200 条上限挤出时，下一次动作明确提示并从剩余最旧一条继续。</para>
///
/// <para><b>入口与关闭不变</b>：仍由 F3 设置首页的「复查记录」或既有 F3 复查分支打开；
/// F3、ESC、退格照原分支关闭，关闭后方向键、PageUp/PageDown、回车各归原绑定，
/// 复查自身不写 F2、不打开暂停、不改任何键位表项、不写 SpeechHistory。</para>
///
/// <para><b>输入细节</b>：翻页不再用旧 120ms 节流；键盘边沿去重和按住丢弃由既有
/// KeyboardPoller 负责。带 Shift/Ctrl/Alt 的翻阅键/回车在门内静默吞下，不触发旧清空，
/// 也不透传到游戏；F3/ESC/退格的修饰键口径沿用各自原分支。</para>
///
/// <para><b>生命周期</b>：Start/Stop 只复位本实例的门与游标；记录容器在 SpeechHistory，
/// 同域新程序集接管后旧实例的 IsOpen/方法均因所有者令牌失效而静默。</para>
/// </summary>
public static class ReviewMode
{
    enum CursorAction { Read, Older, Newer, PageOlder, PageNewer, Oldest, Newest }

    static readonly object Gate = new();
    static readonly HistoryCursor Cursor = new();
    static volatile bool _alive;
    static volatile bool _open;

    public static bool IsOpen => _alive && _open && SpeechHistory.IsCurrentSession;

    /// <summary>Init/热重载：门先关，游标复位；历史由同一个 SpeechHistory 会话保留。</summary>
    public static void Start()
    {
        lock (Gate)
        {
            _alive = true;
            _open = false;
            Cursor.Reset();
        }
    }

    /// <summary>DeInit/卸载：本实例立即静默，旧按键回调不再翻动任何东西。</summary>
    public static void Stop()
    {
        lock (Gate)
        {
            _alive = false;
            _open = false;
            Cursor.Reset();
        }
    }

    /// <summary>
    /// 幂等打开（AD659-05 第 23 项：独立快捷入口复用原复查，不另开记录或界面）。
    /// 门未开时执行与 <see cref="Toggle"/> 完全相同的“从最新一条开始”流程；门已经开着时
    /// 只返回 true，不重复朗读、不重排游标、更不会把第二次来路变成关闭。返回 false 只表示
    /// 本实例尚未启动/已失效，此时不改门、不朗读。F3、ESC、退格的原有开关语义仍走 Toggle。
    /// </summary>
    public static bool OpenAtLatest()
    {
        if (!_alive || !SpeechHistory.IsCurrentSession) return false;
        string? speech = null;
        int n = 0;
        try
        {
            lock (Gate)
            {
                if (!_alive || !SpeechHistory.IsCurrentSession) return false;
                if (_open) return true;
                if (!OpenInsideGate(out speech, out n)) return false;
            }
            A11yLog.Info(n == 0
                ? "[Review] 打开复查：没有记录（空会话保持打开）"
                : $"[Review] 打开复查：共 {n} 条，从最新一条开始");
            if (speech != null) Speak(speech);
            return true;
        }
        catch (Exception ex)
        {
            A11yLog.Error($"[Review] 幂等打开异常: {ex.Message}");
            return _open;
        }
    }

    // 调用方已持有 Gate，并已在锁内核对存活与会话。Toggle 与 OpenAtLatest 共用这一小段，
    // 因此两个入口得到的是同一份记录、同一个游标复位和同一句开场白。
    static bool OpenInsideGate(out string? speech, out int n)
    {
        speech = null;
        n = 0;
        if (!_alive || _open || !SpeechHistory.IsCurrentSession) return false;
        var entries = SpeechHistory.Snapshot();
        _open = true;
        n = entries.Length;
        Cursor.Latest(entries);
        if (n == 0)
        {
            Cursor.Reset();
            speech = "复查，没有记录";
        }
        else
        {
            speech = $"复查，共{n}条。{Cursor.Read(entries)}";
        }
        return true;
    }

    /// <summary>开/关复查（原 F3 入口与 ESC/退格分支调用）。回调里不发表新增录音，只读记录并朗读。</summary>
    public static void Toggle()
    {
        if (!_alive || !SpeechHistory.IsCurrentSession) return;
        string? speech = null;
        int n = 0;
        bool closing = false;
        try
        {
            lock (Gate)
            {
                if (!_alive || !SpeechHistory.IsCurrentSession) return;
                if (_open)
                {
                    _open = false;
                    Cursor.Reset();
                    closing = true;
                    speech = "复查关闭";
                }
                else
                {
                    if (!OpenInsideGate(out speech, out n)) return;
                }
            }
            if (closing)
            {
                A11yLog.Info("[Review] 关闭复查");
            }
            else
            {
                A11yLog.Info(n == 0 ? "[Review] 打开复查：没有记录（空会话保持打开）" : $"[Review] 打开复查：共 {n} 条，从最新一条开始");
            }
            if (speech != null) Speak(speech);
        }
        catch (Exception ex)
        {
            A11yLog.Error($"[Review] 开关异常: {ex.Message}");
        }
    }

    /// <summary>↑：向旧一条。</summary>
    public static void Prev() => Navigate(CursorAction.Older);

    /// <summary>↓：向新一条。</summary>
    public static void Next() => Navigate(CursorAction.Newer);

    /// <summary>PageUp：向旧跳 20 条（到最早为止）。</summary>
    public static void PageOlder() => Navigate(CursorAction.PageOlder);

    /// <summary>PageDown：向新跳 20 条（到最新为止）。</summary>
    public static void PageNewer() => Navigate(CursorAction.PageNewer);

    /// <summary>Home：最早一条。</summary>
    public static void Oldest() => Navigate(CursorAction.Oldest);

    /// <summary>End：最新一条。</summary>
    public static void Newest() => Navigate(CursorAction.Newest);

    /// <summary>回车：重读当前条（若当前条已被挤出，按 HistoryCursor 的失效提示落到剩余最旧一条）。</summary>
    public static void ReadCurrent() => Navigate(CursorAction.Read);

    static void Navigate(CursorAction action)
    {
        if (!_alive || !SpeechHistory.IsCurrentSession) return;
        string? text = null;
        int n = 0;
        try
        {
            lock (Gate)
            {
                if (!_alive || !_open || !SpeechHistory.IsCurrentSession) return;
                var entries = SpeechHistory.Snapshot();
                n = entries.Length;
                text = action switch
                {
                    CursorAction.Read => Cursor.Read(entries),
                    CursorAction.Older => Cursor.Older(entries),
                    CursorAction.Newer => Cursor.Newer(entries),
                    CursorAction.PageOlder => Cursor.Older(entries, 20),
                    CursorAction.PageNewer => Cursor.Newer(entries, 20),
                    CursorAction.Oldest => Cursor.Oldest(entries),
                    CursorAction.Newest => Cursor.Newest(entries),
                    _ => null
                };
            }
            if (text == null) return;
            A11yLog.Info($"[Review] {action}（{n} 条）");
            Speak(text);
        }
        catch (Exception ex)
        {
            A11yLog.Error($"[Review] 翻阅异常: {ex.Message}");
        }
    }

    /// <summary>
    /// 复查门开着时由 KeyboardPoller 在 KeyTable 匹配之前调用：命中门内导航键返回 true，
    /// 防止 PageUp/PageDown 继续走丹药格滚轮/改键后的其它动作。门关着时恒为 false，
    /// 不改变全局键位表、改键架构或原有绑定。带修饰键时门内只吞下、不动作。
    /// </summary>
    internal static bool TryHandleKey(FKey key, bool shift, bool ctrl, bool alt)
    {
        if (!IsOpen) return false;
        bool up = key.Equals(EKeys.Up) || key.Equals(EKeys.Left);
        bool down = key.Equals(EKeys.Down) || key.Equals(EKeys.Right);
        bool pageUp = key.Equals(EKeys.PageUp);
        bool pageDown = key.Equals(EKeys.PageDown);
        bool home = key.Equals(EKeys.Home);
        bool end = key.Equals(EKeys.End);
        bool enter = key.Equals(EKeys.Enter);
        if (!(up || down || pageUp || pageDown || home || end || enter)) return false;
        if (shift || ctrl || alt) return true;

        if (up) Prev();
        else if (down) Next();
        else if (pageUp) PageOlder();
        else if (pageDown) PageNewer();
        else if (home) Oldest();
        else if (end) Newest();
        else if (enter) ReadCurrent();
        return true;
    }

    /// <summary>复查翻阅只走既有 A11yTolk 读屏出口；不调用 SpeechHistory.Add，不另开暂停或副语音。</summary>
    static void Speak(string text) => A11yTolk.Speak(text, interrupt: true);
}
