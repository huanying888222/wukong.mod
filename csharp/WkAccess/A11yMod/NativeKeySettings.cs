using UnrealEngine.InputCore;
using UnrealEngine.SlateCore;
using UnrealEngine.UMG;
using WkAccess.A11y;
using WkAccess.BM.Locale;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

/// <summary>
/// 原生键盘改键页的单项清空适配。只订页面、行、录入和键盘事件；
/// 绑定唯一真相仍是游戏跟踪器，这里不保存第二份映射、不轮询、不建语音通道。
/// </summary>
internal static partial class NativeKeySettings
{
    static readonly NativeKeyModel Model = new();
    static readonly Dictionary<VISettingKeyConfigItem, Row> Rows = new();
    static readonly Dictionary<IntPtr, Row> Widgets = new();
    static Row? _focus, _capture, _suppressFocusRow, _pendingClearRow;
    static object? _page;
    static bool _armed, _pageActive, _dialogPending;
    static long _suppressFocusUntil;
    static long _lastSpeechAt;
    static string _lastSpeech = "";
    static long _browseGeneration;
    [ThreadStatic] static Row? _attemptRow;
    [ThreadStatic] static FKey _attemptKey;
    static long _lastHeldActivity;
    const long HeldStaleMs = 2000;

    internal sealed class Row
    {
        public VISettingKeyConfigItem View = null!;
        public DSConfigReplaceKeyData Config = null!;
        public DSSettingKeyConfigItem Store = null!;
        public FInputSettingTracker Tracker = null!;
        // 控件可能复用，冻结登记时的动作名，避免把旧焦点当成下一项。
        public string Id = "";
        public string Name => NativeKeyText.Resolve(Config.ConfigName.Value, Config.KeyConfig.UIWordID, preferOriginal: !Unlocked);
        public FKey Key => Tracker.KeyboardSetting.GetCurKey(Config.MappableName);
        public bool Unlocked => Tracker.KeyboardSetting.IsUnlock(Config.KeyConfig.UnlockCondition);
        public bool Disabled => Config.ConfigDisableState.Value;
    }

    static T? Field<T>(object value, string name) where T : class
        => AccessTools.Field(value.GetType(), name)?.GetValue(value) as T;

    public static void Arm()
    {
        Stop();
        _armed = true;
        unchecked { ++_browseGeneration; }
    }

    /// <summary>卸载、失败回退和重新挂载前作废本轮状态；迟到投递凭代次和页面/行身份拒绝。</summary>
    public static void Stop()
    {
        _armed = false;
        unchecked { ++_browseGeneration; }
        ResetBrowsing();
        CancelCapture(false);
        Rows.Clear();
        Widgets.Clear();
        UnboundVisuals.Clear();
        Model.Reset();
        _focus = null;
        _page = null;
        _pageActive = false;
        _dialogPending = false;
        _suppressFocusRow = null;
        _suppressFocusUntil = 0;
        _lastSpeech = "";
        _lastSpeechAt = 0;
        _attemptRow = null;
        _lastHeldActivity = 0;
    }

    internal static bool Live => _armed;
    internal static bool HookActive => Live;
    public static bool Capturing => _armed && Model.Capturing;
    static DSSettingInputKeyBoard? PageStore
        => _page == null ? null : Field<DSSettingInputKeyBoard>(_page, "DataStore");

    static void Say(string text, bool interrupt = true)
    {
        if (!Live || !GameWindow.IsForeground() || string.IsNullOrEmpty(text)) return;
        long now = MonotonicClock.Now;
        if (text == _lastSpeech && now - _lastSpeechAt < 180) return;
        _lastSpeech = text;
        _lastSpeechAt = now;
        A11yTolk.Speak(text, interrupt);
    }

    static void Warn(string where, Exception ex)
    {
        try { A11yLog.Warning($"[NativeUnbind] {where}: {ex.GetType().Name}: {ex.Message}"); } catch { }
    }

    public static string KeyName(FKey key)
    {
        string name = KeyTable.KeyName(key);
        if (string.IsNullOrEmpty(name) || name == "None" || name == "Invalid") return "未绑定";
        if (KeyNameLocale.KeyNameMap.TryGetValue("Icon_Keyboard_" + name, out var localized)) return localized;
        return name switch
        {
            "ThumbMouseButton" => "鼠标侧键一",
            "ThumbMouseButton2" => "鼠标侧键二",
            "MouseScrollUp" => "滚轮上",
            "MouseScrollDown" => "滚轮下",
            _ => KeyTable.KeyText(key),
        };
    }

    public static void Register(VISettingKeyConfigItem view)
    {
        if (!Live) return;
        var config = Field<DSConfigReplaceKeyData>(view, "ConfigDStore");
        var store = Field<DSSettingKeyConfigItem>(view, "DataStore");
        var tracker = Field<FInputSettingTracker>(view, "InputSettingTracker");
        if (config == null || store == null || tracker == null) return;
        string id = config.MappableName.ToString();
        if (!Rows.TryGetValue(view, out var row) || !ReferenceEquals(row.Config, config)
            || !ReferenceEquals(row.Store, store) || !ReferenceEquals(row.Tracker, tracker) || row.Id != id)
        {
            if (row != null)
            {
                if (ReferenceEquals(_focus, row)) { _focus = null; ResetBrowsing(); }
                if (ReferenceEquals(_capture, row)) { _capture = null; Model.Finish(); }
                foreach (var address in Widgets.Where(p => ReferenceEquals(p.Value, row)).Select(p => p.Key).ToArray())
                    Widgets.Remove(address);
            }
            Rows[view] = row = new Row { View = view, Config = config, Store = store, Tracker = tracker, Id = id };
        }
        var root = view.GetRootUserWidget();
        var button = view.GetBUIButton();
        if (root != null) Widgets[root.Address] = row;
        if (button != null) Widgets[button.Address] = row;
    }

    static Row? Find(UUserWidget? widget)
    {
        UObject? node = widget;
        for (int i = 0; node != null && i < 5; i++, node = node.GetOuter())
            if (Widgets.TryGetValue(node.Address, out var row))
            {
                if (!IsCurrentBinding(row)) Register(row.View);
                return Widgets.TryGetValue(node.Address, out var current) && IsCurrentBinding(current) ? current : null;
            }
        return null;
    }

    static bool IsCurrentBinding(Row row) =>
        ReferenceEquals(Field<DSConfigReplaceKeyData>(row.View, "ConfigDStore"), row.Config)
        && row.Id == row.Config.MappableName.ToString()
        && ReferenceEquals(Field<DSSettingKeyConfigItem>(row.View, "DataStore"), row.Store)
        && ReferenceEquals(Field<FInputSettingTracker>(row.View, "InputSettingTracker"), row.Tracker);

    static IEnumerable<string> Conflicts(Row row)
    {
        var key = row.Key;
        if (row.Tracker.KeyboardSetting.GetConflictType(key.GetFName(), row.Config.KeyConfig.InputTab) == EConflictType.NoConflict)
            return Array.Empty<string>();
        return Rows.Values.Where(other => ReferenceEquals(other.Tracker, row.Tracker)
            && NativeKeyModel.SameContext((int)other.Config.KeyConfig.InputTab, (int)row.Config.KeyConfig.InputTab)
            && other.Key.Equals(key) && other.Id != row.Id).Select(other => other.Name).Distinct().ToArray();
    }

    static string Describe(Row row)
        => NativeKeyModel.Row(row.Name, KeyName(row.Key), row.Unlocked, row.Disabled, Conflicts(row));

    public static string? DescribeWidget(UUserWidget? widget)
    {
        if (!Live) return null;
        var row = Find(widget);
        return row == null ? null : Describe(row);
    }

    /// <summary>焦点落在原生按键行时由既有按钮焦点钩子转发；返回真则旧通用提取链不再重复朗读。</summary>
    public static bool OnFocus(UUserWidget? widget)
    {
        if (!Live) return false;
        var row = Find(widget);
        if (row == null) return false;
        Focus(row);
        return true;
    }

    public static void FocusView(VISettingKeyConfigItem view)
    {
        if (!Live) return;
        Register(view);
        if (Rows.TryGetValue(view, out var row)) Focus(row);
    }

    static void Focus(Row row)
    {
        bool changed = !ReferenceEquals(_focus, row);
        _focus = row;
        if (changed)
        {
            unchecked { ++_browseGeneration; }
            _pendingClearRow = null;
        }
        if (!_pageActive || Capturing) return;
        if (ReferenceEquals(row, _suppressFocusRow) && MonotonicClock.Now < _suppressFocusUntil) return;
        Say(Describe(row));
    }

    public static void PageTop(object page)
    {
        if (!Live) return;
        if (!ReferenceEquals(_page, page)) _focus = null;
        _page = page;
        _pageActive = true;
        _dialogPending = false;
        ResetBrowsing();
    }

    public static void PageHidden()
    {
        _pageActive = false;
        _dialogPending = false;
        ResetBrowsing();
        CancelCapture(false);
        Model.ReleaseHeld();
        _lastHeldActivity = 0;
    }

    public static void PageDestroyed()
    {
        PageHidden();
        Rows.Clear();
        Widgets.Clear();
        UnboundVisuals.Clear();
        _focus = null;
        _page = null;
        _suppressFocusRow = null;
    }

    static void ResetBrowsing()
    {
        unchecked { ++_browseGeneration; }
        _pendingClearRow = null;
    }

    static void CancelCapture(bool refocus)
    {
        var row = _capture;
        _capture = null;
        if (row == null) { Model.Finish(); return; }
        Model.Cancel();
        try { row.Store.SetStartChange(false); }
        catch (Exception ex) { Warn("cancel-capture", ex); }
        if (refocus)
        {
            try
            {
                SuppressFocus(row);
                row.View.GetBUIButton()?.SetFocusOn(EFocusReason.ManualSet);
            }
            catch (Exception ex) { Warn("restore-focus", ex); }
        }
    }

    static void SuppressFocus(Row row)
    {
        _suppressFocusRow = row;
        _suppressFocusUntil = MonotonicClock.Now + 180;
    }

    public static void CaptureChanged(VISettingKeyConfigItem view, bool on)
    {
        if (!Live) return;
        Register(view);
        if (!Rows.TryGetValue(view, out var row)) return;
        if (on)
        {
            _capture = row;
            _focus = row;
            ResetBrowsing();
            _ = Model.Begin(row.Id, row.Name, KeyName(row.Key));
        }
        else if (ReferenceEquals(row, _capture))
        {
            _capture = null;
            Model.Finish();
        }
    }

    /// <summary>原生 TryChangeKey 入口只记录这一下是否属于正在进行的原生录入。</summary>
    public static void BeforeTryKey(VISettingKeyConfigItem view)
    {
        _attemptRow = null;
        if (!Live || !_pageActive || _dialogPending || !Rows.TryGetValue(view, out var row) ||
            !ReferenceEquals(row, _capture) || !row.Store.StartChange.Value) return;
        _attemptKey = row.Key;
        _attemptRow = row;
    }

    /// <summary>
    /// 原生 TryChangeKey 已结束：成功由真实映射与 StartChange 变化确认；
    /// 白名单拒绝或暂不可用而原生退出捕获时，保持原录入态，不把它误当成清空或已重绑。
    /// </summary>
    public static void AfterTryKey(VISettingKeyConfigItem view, FKey attempted)
    {
        var row = _attemptRow;
        _attemptRow = null;
        if (row == null || !Live || !_pageActive || _dialogPending || !Rows.TryGetValue(view, out var current)
            || !ReferenceEquals(current, row) || (_capture != null && !ReferenceEquals(_capture, row))) return;
        try
        {
            // A recycled view or a conflict dialog may now represent another action.
            if (!ReferenceEquals(row.Store, Field<DSSettingKeyConfigItem>(view, "DataStore"))
                || !ReferenceEquals(row.Config, Field<DSConfigReplaceKeyData>(view, "ConfigDStore"))
                || !ReferenceEquals(row.Tracker, Field<FInputSettingTracker>(view, "InputSettingTracker"))
                || row.Config.MappableName.ToString() != row.Id) return;
            var key = row.Key;
            if (key.Equals(attempted) || !key.Equals(_attemptKey)) return;
            _capture = row;
            if (!Model.Capturing) _ = Model.Begin(row.Id, row.Name, KeyName(row.Key));
            if (!row.Store.StartChange.Value) row.Store.SetStartChange(true);
        }
        catch (Exception ex) { Warn("resume-capture-after-reject", ex); }
    }

    public static Exception? TryKeyFinally(Exception? error)
    {
        if (error == null) return null;
        bool wasCapturing = _attemptRow != null && ReferenceEquals(_capture, _attemptRow);
        _attemptRow = null;
        if (wasCapturing && Live)
        {
            CancelCapture(false);
            Say("修改失败，请重新选择按键。");
        }
        return error;
    }

    internal static void BeginLoading()
    {
        ResetBrowsing();
        Model.ReleaseHeld();
        _lastHeldActivity = 0;
    }

    public static bool SuppressModKey(FKey key) => BindingInput.Loading || BrowseKey(key);
    public static void ReleaseKey(FKey key)
    {
        _lastHeldActivity = MonotonicClock.Now;
        Model.Release(KeyTable.KeyName(key));
    }

    static bool CanBrowse()
    {
        var store = PageStore;
        return Live && _pageActive && _page != null && _focus != null
            && !Capturing && !_dialogPending && GameWindow.IsForeground()
            && store != null && store.IsShowBlock.Value == false;
    }

    /// <summary>
    /// 键盘入口：捕获态吞掉全部键以保护原生录入；非捕获态仅接管 Delete 并投到游戏线程。
    /// 其它键、其它页面、后台窗口一律不接管，原样交回既有路径。
    /// </summary>
    static bool BrowseKey(FKey key)
    {
        if (!Live) return false;
        // 与原键盘入口同样的防“丢 KeyUp”兜底：失焦或按键陈旧时只清按住账，不碰录入/页面身份。
        if (!GameWindow.IsForeground() || MonotonicClock.Now - _lastHeldActivity > HeldStaleMs)
            Model.ReleaseHeld();
        string name = KeyTable.KeyName(key);
        if (Model.Suppress(name))
        {
            _lastHeldActivity = MonotonicClock.Now;
            return true;
        }
        if (name != "Delete" || !CanBrowse()) return false;
        Model.Hold(name);
        _lastHeldActivity = MonotonicClock.Now;
        var row = _focus;
        if (row == null || ReferenceEquals(_pendingClearRow, row)) return true;
        _pendingClearRow = row;
        long generation = _browseGeneration;
        var page = _page;
        try
        {
            FThreading.RunOnGameThread(() =>
            {
                if (ReferenceEquals(_pendingClearRow, row)) _pendingClearRow = null;
                if (BindingInput.Loading || generation != _browseGeneration || !ReferenceEquals(page, _page)
                    || !ReferenceEquals(row, _focus) || !CanBrowse()) return;
                try { ClearFocusedBinding(row); }
                catch (Exception ex)
                {
                    Warn("clear", ex);
                    Say("清空失败，请重新尝试。");
                }
            });
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(_pendingClearRow, row)) _pendingClearRow = null;
            Model.Release(name);
            Warn("dispatch", ex);
        }
        return true;
    }

    public static void PrepareDialog(bool conflict)
    {
        if (!Live || !_pageActive || Capturing) return;
        _dialogPending = true;
        ResetBrowsing();
    }

    /// <summary>确认弹窗关闭时释放防穿透闸；不读、不改弹窗内容。</summary>
    public static void NotifyDialogClosed() => _dialogPending = false;
}
