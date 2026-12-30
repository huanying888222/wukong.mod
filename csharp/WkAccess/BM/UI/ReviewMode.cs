using UnrealEngine.InputCore;
using WkAccess.A11y;

namespace WkAccess.BM.UI;

/// <summary>F3 复查记录。上下翻阅，左右切分类，PageUp/Down 每次翻二十条。</summary>
public static class ReviewMode
{
    static readonly object Gate = new();
    static readonly HistoryCursor Cursor = new(key => global::WkAccess.Integration.Catalog.Labels[key]);
    static volatile bool _alive;
    static volatile bool _open;
    static Func<bool>? _parent;

    public static bool IsOpen => _alive && _open && SpeechHistory.IsCurrentSession;
    public static void Start() => Reset(true);
    public static void Stop() => Reset(false);

    static void Reset(bool alive)
    {
        lock (Gate)
        {
            _open = false;
            _parent = null;
            Cursor.Reset();
            _alive = alive;
        }
    }

    public static bool OpenAtLatest() => SetOpen(toggle: false);
    internal static bool FromSettings(Func<bool> parent) => SetOpen(toggle: false, parent);
    public static void Toggle() => SetOpen(toggle: true);

    internal static void Back()
    {
        Func<bool>? parent;
        lock (Gate)
        {
            if (!IsOpen) return;
            parent = _parent;
            _parent = null;
            _open = false;
            Cursor.Reset();
        }
        // Reopen only the original parent and announce it once, outside the history lock.
        if (parent?.Invoke() != true) Speak("复查关闭");
    }

    static bool SetOpen(bool toggle, Func<bool>? parent = null)
    {
        try
        {
            string speech;
            lock (Gate)
            {
                var log = SpeechHistory.Current;
                if (!_alive || log?.Active != true) return false;
                if (_open && !toggle) return true;
                Cursor.Reset();
                if (_open) speech = "复查关闭";
                else
                {
                    int count = log.Count();
                    speech = count == 0 ? "复查，没有记录" :
                        $"复查，共{count}条。{Cursor.Move(log, HistoryAction.Newest)}";
                }
                _open = !_open;
                _parent = _open ? parent : null;
            }
            Speak(speech);
            return true;
        }
        catch (Exception ex)
        {
            A11yLog.Error($"[Review] 开关异常: {ex.Message}");
            return IsOpen;
        }
    }

    public static void Prev() => Navigate(HistoryAction.Older);
    public static void Next() => Navigate(HistoryAction.Newer);
    public static void PreviousCategory() => Navigate(HistoryAction.PreviousCategory);
    public static void NextCategory() => Navigate(HistoryAction.NextCategory);
    public static void ReadCurrent() => Navigate(HistoryAction.Read);

    static void Navigate(HistoryAction action)
    {
        try
        {
            string? text;
            lock (Gate)
            {
                if (!IsOpen || SpeechHistory.Current is not { } log) return;
                text = Cursor.Move(log, action);
            }
            if (IsOpen && text != null) Speak(text);
        }
        catch (Exception ex) { A11yLog.Error($"[Review] 翻阅异常: {ex.Message}"); }
    }

    // 在普通键位表之前处理，修饰组合不透传。
    internal static bool TryHandleKey(FKey key, bool shift, bool ctrl, bool alt)
    {
        if (!IsOpen) return false;
        HistoryAction action;
        if (key.Equals(EKeys.Up)) action = HistoryAction.Older;
        else if (key.Equals(EKeys.Down)) action = HistoryAction.Newer;
        else if (key.Equals(EKeys.Left)) action = HistoryAction.PreviousCategory;
        else if (key.Equals(EKeys.Right)) action = HistoryAction.NextCategory;
        else if (key.Equals(EKeys.PageUp)) action = HistoryAction.PageOlder;
        else if (key.Equals(EKeys.PageDown)) action = HistoryAction.PageNewer;
        else if (key.Equals(EKeys.Home)) action = HistoryAction.Oldest;
        else if (key.Equals(EKeys.End)) action = HistoryAction.Newest;
        else if (key.Equals(EKeys.Enter)) action = HistoryAction.Read;
        else return false;
        if (!(shift || ctrl || alt)) Navigate(action);
        return true;
    }

    static void Speak(string text)
    {
        if (_alive && SpeechHistory.IsCurrentSession) A11yTolk.Speak(text, interrupt: true);
    }
}
