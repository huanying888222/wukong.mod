using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

/// <summary>
/// AD659-17/32 concise page help. No subscription, timer or worker: every fact is captured on an
/// explicit query or a key edge while the help owns input. This class itself only selects one short
/// row at a time and speaks it through the existing A11yTolk outlet. It never invokes an operation.
/// </summary>
internal static class PageHelpAction
{
    internal const string ActionId = "kb.ui.help";
    const int MaximumActionChars = 36;

    static bool _open, _viewPad;
    static object? _owner, _focus;
    static string _context = "";
    static bool _needsIsolation;
    static List<string> _rows = new();
    static int _index;
    static int _generation;
    static Func<PageHelpSnapshot>? _source;

    /// <summary>
    /// Teacher/student-5 adapter: valid MOD key label for (action ID, gamepad), or null when unbound.
    /// Resolve on each query. The profile overview labels unbound actions explicitly.
    /// </summary>
    public static Func<string, bool, string?>? ModKeyLabel { get; set; }

    /// <summary>Production installs these two from PageHelpFacts; tests can substitute the page boundary.</summary>
    internal static Func<object?, bool>? AcquireIsolation { get; set; }
    internal static Action<object?>? ReleaseIsolation { get; set; }

    public static bool IsOpen => _open;
    internal static int Generation => _generation;

    /// <summary>Pair with Stop. It resets state and installs the single factual source for this round.</summary>
    internal static void Start(Func<PageHelpSnapshot> source)
    {
        CloseCore();
        _generation++;
        _source = source ?? throw new ArgumentNullException(nameof(source));
        ModKeyLabel = null;
        AcquireIsolation = null;
        ReleaseIsolation = null;
    }

    /// <summary>DeInit/hot reload: no owner, provisional block, speaking or late old row remains.</summary>
    public static void Stop()
    {
        CloseCore();
        _generation++;
        _source = null;
        ModKeyLabel = null;
        AcquireIsolation = null;
        ReleaseIsolation = null;
    }

    /// <summary>Only an eligible page consumes the callback. True means the input is consumed, not that an action ran.</summary>
    public static bool TryOpen(bool gamepad)
    {
        try
        {
            if (_open) return true;
            var snapshot = Observe();
            if (snapshot == null || !snapshot.Eligible) return false;
            if (snapshot.NeedsIsolation)
            {
                bool allowed = false;
                try { allowed = AcquireIsolation != null && AcquireIsolation(snapshot.Owner); }
                catch (Exception ex) { Warn("isolate", ex); }
                if (!allowed)
                {
                    FailureLog.ReportCode("page-help", ActionId, "isolate", "Unavailable", "不朗读，保留原输入");
                    Speak("暂无可用操作");
                    return true;
                }
            }
            _open = true;
            _viewPad = gamepad;
            _owner = snapshot.Owner;
            _focus = snapshot.Focus;
            _context = snapshot.Context ?? "";
            _needsIsolation = snapshot.NeedsIsolation;
            _rows = Resolve(snapshot, _viewPad);
            _index = 0;
            Speak(_rows.Count == 0 ? "暂无可用操作" : _rows[0]);
            return true;
        }
        catch (Exception ex)
        {
            Warn("open", ex);
            CloseCore();
            return false;
        }
    }

    /// <summary>
    /// Navigation names are platform-neutral ("Up", "Down", "Left", "Right", "Escape",
    /// "BackSpace", "Home", "End", or the gamepad D-pad/B names). The FKey facade is PageHelpInput.
    /// While open every key returns true, including an ignored key and a context-invalidating edge.
    /// </summary>
    internal static bool Handle(string key, bool shift, bool ctrl, bool alt)
    {
        if (!_open) return false;
        try
        {
            var snapshot = Observe();
            if (snapshot == null || !snapshot.Eligible || !SameContext(snapshot))
            {
                CloseCore();
                return true;
            }

            // Resolve again from this live snapshot. This is what makes a rebound or cleared MOD
            // action leave the list immediately; snapshots and resolved rows are never a binding cache.
            var fresh = Resolve(snapshot, _viewPad);
            _rows = fresh;
            if (_rows.Count == 0) _index = 0;
            else if (_index >= _rows.Count) _index = _rows.Count - 1;

            if (shift || ctrl || alt) return true;
            if (key is "Escape" or "BackSpace" or "Backspace" or "Gamepad_FaceButton_Right") { CloseCore(); return true; }
            if (key is "Left" or "Right" or "Gamepad_DPad_Left" or "Gamepad_DPad_Right")
            {
                SwitchView(snapshot);
                return true;
            }
            if (key is "Home") { Jump(0); return true; }
            if (key is "End") { Jump(_rows.Count - 1); return true; }
            if (key is "Up" or "Gamepad_DPad_Up") { Step(-1); return true; }
            if (key is "Down" or "Gamepad_DPad_Down") { Step(1); return true; }
            return true;
        }
        catch (Exception ex)
        {
            Warn("navigate", ex);
            CloseCore();
            return true;
        }
    }

    public static void Close()
    {
        CloseCore();
        _generation++;
    }

    static PageHelpSnapshot? Observe()
    {
        try { return _source?.Invoke() ?? PageHelpSnapshot.Unavailable; }
        catch (Exception ex)
        {
            Warn("facts", ex);
            return null;
        }
    }

    static bool SameContext(PageHelpSnapshot s)
        => ReferenceEquals(_owner, s.Owner) && ReferenceEquals(_focus, s.Focus)
           && string.Equals(_context, s.Context ?? "", StringComparison.Ordinal);

    static void SwitchView(PageHelpSnapshot snapshot)
    {
        _viewPad = !_viewPad;
        _rows = Resolve(snapshot, _viewPad);
        _index = 0;
        string device = _viewPad ? "手柄" : "键盘";
        Speak(_rows.Count == 0 ? device + "，暂无可用操作" : device + "，" + _rows[0]);
    }

    static void Step(int delta)
    {
        if (_rows.Count == 0) return;
        int next = _index + delta;
        if (next < 0 || next >= _rows.Count) return;
        _index = next;
        Speak(_rows[_index]);
    }

    static void Jump(int index)
    {
        if (_rows.Count == 0 || index < 0 || index >= _rows.Count) return;
        _index = index;
        Speak(_rows[_index]);
    }

    static List<string> Resolve(PageHelpSnapshot snapshot, bool gamepad)
    {
        var offers = gamepad ? snapshot.Gamepad : snapshot.Keyboard;
        if (offers == null) return new List<string>();
        var result = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var lines = new HashSet<string>(StringComparer.Ordinal);
        foreach (var offer in offers.Where(x => x != null).OrderBy(x => x.Priority))
        {
            if (!offer.Available) continue;
            string id = (offer.Id ?? "").Trim();
            if (id.Length > 0 && !ids.Add(id)) continue;
            string? key;
            if (offer.Kind == PageHelpKeyKind.ModAction)
            {
                try { key = ModKeyLabel?.Invoke(offer.Key ?? "", gamepad); }
                catch (Exception ex)
                {
                    Warn("mod-key", ex);
                    continue;
                }
            }
            else key = offer.Key;
            key = CompactKey(key);
            if (key == null && offer.ShowUnbound && offer.Kind == PageHelpKeyKind.ModAction)
                key = "未绑定";
            if (key == null) continue;
            string action = CompactAction(offer.Action);
            if (action.Length == 0) continue;
            string line = key + " " + action;
            if (!lines.Add(line)) continue;
            result.Add(line);
        }
        return result;
    }

    static string? CompactKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string key = string.Join(" ", raw!.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (key is "未绑定" or "未设置" or "无" or "None" or "Invalid") return null;
        if (key.Length > 32) key = key.Substring(0, 32);
        if (key.Length > 1 && key.EndsWith("键", StringComparison.Ordinal)) key = key.Substring(0, key.Length - 1).TrimEnd();
        return key.Length == 0 ? null : key;
    }

    static string CompactAction(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string action = string.Join(" ", raw!.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        action = action.TrimEnd('。', '，', ',', ';', '；');
        if (action.Length > MaximumActionChars) action = action.Substring(0, MaximumActionChars - 1).TrimEnd() + "…";
        return action;
    }

    static void Speak(string text)
    {
        try { A11yTolk.Speak(text, interrupt: true, bypassSuppress: true, bypassBannerHold: true); }
        catch (Exception ex) { Warn("speak", ex); }
    }

    static void Warn(string stage, Exception ex) => FailureLog.Report("page-help", ActionId, stage, ex, "不朗读，保留原输入");

    static void CloseCore()
    {
        if (!_open) { _rows = new List<string>(); _index = 0; _owner = _focus = null; return; }
        object? owner = _owner;
        bool release = _needsIsolation;
        _open = false;
        _rows = new List<string>();
        _index = 0;
        _owner = _focus = null;
        _context = "";
        _needsIsolation = false;
        if (release)
        {
            try { ReleaseIsolation?.Invoke(owner); }
            catch (Exception ex) { Warn("release-isolation", ex); }
        }
    }
}
