using UnrealEngine.InputCore;
using UnrealEngine.Runtime;
using UnrealEngine.SlateCore;
using UnrealEngine.UMG;
using WkAccess.A11y;
using WkAccess.BM.Navigation;

namespace WkAccess.A11yMod;

/// <summary>下一批 MOD 手柄改键界面的窄注入口：只接收“是否已接管”的委托，不提供绑定库或编辑器。</summary>
internal static class PadTableEditor
{
    static Func<bool>? _openForEdit;
    internal static Func<bool>? Handler => _openForEdit;
    public static bool IsBound => _openForEdit != null;

    /// <summary>在配置/设置模块初始化时登记。null 等同未就绪；重复登记先回退旧编辑器并恢复焦点。</summary>
    public static void Bind(Func<bool>? openForEdit)
    {
        PadTableRuntime.OnEditorBindingChanging();
        _openForEdit = openForEdit;
    }

    /// <summary>卸载、失败回退或不再使用编辑器时解除；不保留旧程序集回调。</summary>
    public static void Unbind() => Bind(null);

    /// <summary>编辑器关闭并释放自己的输入后调用；恢复原控制器入口焦点并释放临时输入屏蔽。</summary>
    public static bool Return() => PadTableRuntime.EditorReturned();

    internal static void ClearWithoutCallback() => _openForEdit = null;
}

/// <summary>
/// AD659-05 第27项：原生控制器页末尾三个入口的宿主、两份只读表的输入状态机和第三入口交接。
/// 仅在真实游戏焦点/按键回调时工作；不轮询、不起线程、不建语音引擎、不写游戏绑定或玩家配置。
/// </summary>
internal static class PadTableRuntime
{
    enum TableKind { TypeOne, TypeTwo, WkGamepad }
    enum Mode { None, Reading, Editor, Closing }

    const string LabelOne = "手柄类型一按键表";
    const string LabelTwo = "手柄类型二按键表";
    const string LabelEditor = "WK Access 手柄按键表";
    const string ReadHelp = "出厂默认，只读。左右切换分类，上下逐条浏览，Esc 或 B 返回。";

    sealed class Entry
    {
        public PageHost Host = null!;
        public TableKind Kind;
        public int Order;
        public string Label = "";
        public BUI_Button Button = null!;
        public BUI_Button? Inner;
        public UTextBlock Text = null!;
        public UUserWidget Widget = null!;
        public bool Attached;
        public bool Visible;
        public void Activated(int _) => TryActivate(this);
    }

    sealed class PageHost
    {
        public VISettingInput View = null!;
        public GSUIPage Page = null!;
        public UPanelWidget Panel = null!;
        public UUserWidget Template = null!;
        public readonly List<Entry> Entries = new();
        public BUI_Button? Anchor;
        public bool PageHidden;
        public bool Detached;
    }

    static readonly Dictionary<VISettingInput, PageHost> Hosts = new();
    static readonly Dictionary<IntPtr, Entry> EntryWidgets = new();
    static readonly HashSet<string> Held = new(StringComparer.Ordinal);
    static readonly HashSet<string> Warned = new(StringComparer.Ordinal);
    static Mode _mode;
    static PageHost? _activeHost;
    static Entry? _returnEntry;
    static NativeGamepadKeyList? _table;
    static GSUIPage? _blockPage;
    static bool _blockOwned;
    static string _closingKey = "";
    static long _closingAt;
    static long _generation;
    static IntPtr _lastAnnounceAddress;
    static string _lastAnnounceText = "";
    static long _lastAnnounceAt = -100000;

    internal static bool IsReading => _mode == Mode.Reading;
    internal static bool IsEditorActive => _mode == Mode.Editor;

    static string LabelOf(TableKind kind) => kind == TableKind.TypeOne ? LabelOne : kind == TableKind.TypeTwo ? LabelTwo : LabelEditor;

    static T? Field<T>(object? obj, string name) where T : class
        => obj == null ? null : AccessTools.Field(obj.GetType(), name)?.GetValue(obj) as T;

    static void Warn(string where, Exception ex)
    {
        string key = where + ":" + ex.GetType().Name;
        if (!Warned.Add(key)) return;
        try { A11yLog.Warning($"[PadTable] {where} 异常：{ex.GetType().Name}"); } catch { }
    }

    static void Say(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        try { A11yTolk.Speak(text, interrupt: true); }
        catch (Exception ex) { Warn("speak", ex); }
    }

    // ── 页面宿主与三行入口 ──────────────────────────────────────────────

    internal static void Sync(VISettingInput view)
    {
        if (view == null) return;
        try
        {
            var template = Field<UUserWidget>(view, "BISettingFixedItem");
            var panel = template?.GetParent() as UPanelWidget;
            if (template == null || panel == null)
            {
                if (Hosts.TryGetValue(view, out var old)) RemoveHost(view);
                Warn("template", new MissingMemberException("BI_SettingFixedItem 或容器缺失"));
                return;
            }
            if (!Hosts.TryGetValue(view, out var host) || !ReferenceEquals(host.Template, template) || !ReferenceEquals(host.Panel, panel))
            {
                if (host != null) RemoveHost(view);
                host = CreateHost(view, template, panel);
                Hosts.Add(view, host);
            }
            RefreshHost(host);
        }
        catch (Exception ex)
        {
            if (Hosts.TryGetValue(view, out var broken)) RemoveHost(view);
            Warn("sync", ex);
        }
    }

    static PageHost CreateHost(VISettingInput view, UUserWidget template, UPanelWidget panel)
    {
        var page = view.GetOwnerPage() ?? throw new InvalidOperationException("设置页缺失");
        var host = new PageHost { View = view, Page = page, Panel = panel, Template = template };
        try
        {
            for (int i = 0; i < 3; i++)
            {
                var entry = CreateEntry(host, (TableKind)i, i);
                host.Entries.Add(entry);
            }
            return host;
        }
        catch
        {
            foreach (var entry in host.Entries.ToArray()) DetachEntry(entry);
            host.Entries.Clear();
            throw;
        }
    }

    static Entry CreateEntry(PageHost host, TableKind kind, int order)
    {
        var widget = UGSE_UMGFuncLib.CreateUserWidgetWithClass(host.Template, new TSubclassOf<UObject>(host.Template.GetClass()))
            ?? throw new InvalidOperationException("入口控件创建失败");
        if (ReferenceEquals(widget, host.Template))
            throw new InvalidOperationException("拒绝复用活模板");
        try
        {
            var button = widget as BUI_Button ?? throw new InvalidOperationException("入口不是按钮");
            var inner = GSUIUtil.FindChildWidget(widget, "BI_Btn") as BUI_Button;
            var text = GSUIUtil.FindChildWidget(inner ?? widget, "TxtName") as UTextBlock
                ?? throw new InvalidOperationException("入口标签缺失");
            if (button.Address == host.Template.Address || EntryWidgets.ContainsKey(button.Address)
                || (inner != null && (EntryWidgets.ContainsKey(inner.Address) || inner.Address == host.Template.Address || inner.Address == button.Address)))
                throw new InvalidOperationException("入口与已有控件共享地址");
            var entry = new Entry
            {
                Host = host, Kind = kind, Order = order, Label = LabelOf(kind),
                Button = button, Inner = inner, Text = text, Widget = widget, Attached = true, Visible = true
            };
            host.Panel.AddChild(widget);
            GSUIPanelSlotHelper.WidgetSlotCopy(host.Template, widget);
            widget.SetVisibility(ESlateVisibility.SelfHitTestInvisible);
            if (inner != null) button.InitBindSetBtnState(inner);
            BindNavigation(button);
            if (inner != null && inner.Address != button.Address) BindNavigation(inner);
            button.OnGSButtonActived += entry.Activated;
            if (inner != null && inner.Address != button.Address) inner.OnGSButtonActived += entry.Activated;
            text.SetText(FText.FromString(entry.Label));
            EntryWidgets[button.Address] = entry;
            if (inner != null && inner.Address != button.Address) EntryWidgets[inner.Address] = entry;
            A11yLog.Info($"[PadTable] 已加入只读/交接入口：{entry.Label}");
            return entry;
        }
        catch
        {
            try { widget.RemoveFromParent(); } catch { }
            throw;
        }
    }

    static void BindNavigation(BUI_Button button)
    {
        button.InitCustomWidgetNavigationDelegate();
        button.SetCustomWidgetNavigation(EUINavigation.Up);
        button.SetCustomWidgetNavigation(EUINavigation.Down);
    }

    static void RefreshHost(PageHost host)
    {
        if (host.Detached) return;
        var data = Field<DSSettingInput>(host.View, "DataStore");
        bool show = !host.PageHidden && data?.SettingInputStat.Value == ESettingInputStat.Gamepad;
        try { host.Anchor = NativeGamepadSettings.CurrentRows(host.View).LastOrDefault()?.GetBUIButton(); }
        catch (Exception ex) { Warn("anchor", ex); host.Anchor = null; }
        int count = NativeGamepadSettings.CurrentRowCount(host.View);
        foreach (var entry in host.Entries)
        {
            if (!entry.Attached) continue;
            if (!show) { HideEntry(entry); continue; }
            entry.Visible = true;
            try { entry.Widget.SetVisibility(ESlateVisibility.SelfHitTestInvisible); }
            catch (Exception ex) { Warn("show", ex); }
            position(entry, count);
        }
    }

    static void position(Entry entry, int nativeCount)
    {
        int row = nativeCount + entry.Order;
        try
        {
            if (entry.Widget.Slot is UGridSlot grid)
            {
                grid.SetRow(row);
                grid.SetColumn(0);
            }
            else
            {
                // 当前原生控制器页是网格布局；其它宿主保留复制来的槽，只做可预期的纵向错开。
                entry.Widget.SetRenderTranslation(new FVector2D(0, 80 * (entry.Order + 1)));
                Warn("slot", new InvalidOperationException("非网格槽"));
            }
        }
        catch (Exception ex) { Warn("position", ex); }
    }

    static void HideEntry(Entry entry)
    {
        entry.Visible = false;
        try { entry.Widget.SetVisibility(ESlateVisibility.Collapsed); }
        catch (Exception ex) { Warn("hide", ex); }
    }

    static void DetachEntry(Entry entry)
    {
        entry.Attached = false;
        entry.Visible = false;
        if (EntryWidgets.TryGetValue(entry.Button.Address, out var mapped) && ReferenceEquals(mapped, entry)) EntryWidgets.Remove(entry.Button.Address);
        if (entry.Inner != null && entry.Inner.Address != entry.Button.Address
            && EntryWidgets.TryGetValue(entry.Inner.Address, out var mappedInner) && ReferenceEquals(mappedInner, entry)) EntryWidgets.Remove(entry.Inner.Address);
        try { entry.Button.OnGSButtonActived -= entry.Activated; } catch { }
        if (entry.Inner != null && entry.Inner.Address != entry.Button.Address)
            try { entry.Inner.OnGSButtonActived -= entry.Activated; } catch { }
        try { entry.Widget.RemoveFromParent(); } catch { }
    }

    static void RemoveHost(VISettingInput view)
    {
        if (!Hosts.TryGetValue(view, out var host)) return;
        if (_activeHost == host) CancelActive(false);
        Hosts.Remove(view);
        host.Detached = true;
        foreach (var entry in host.Entries.ToArray()) DetachEntry(entry);
        host.Entries.Clear();
    }

    internal static void OnSettingHidden()
    {
        CancelActive(false);
        Held.Clear();
        foreach (var host in Hosts.Values.ToArray())
        {
            host.PageHidden = true;
            foreach (var entry in host.Entries) HideEntry(entry);
        }
    }

    internal static void OnSettingShown(VISettingInput view)
    {
        try
        {
            if (Hosts.TryGetValue(view, out var host)) host.PageHidden = false;
            Sync(view);
        }
        catch (Exception ex) { Warn("shown", ex); }
    }

    internal static void OnSettingDestroyed()
    {
        CancelActive(false);
        foreach (var host in Hosts.Values.ToArray())
        {
            host.Detached = true;
            foreach (var entry in host.Entries.ToArray()) DetachEntry(entry);
            host.Entries.Clear();
        }
        Hosts.Clear();
        EntryWidgets.Clear();
        Held.Clear();
        _lastAnnounceText = "";
        _lastAnnounceAddress = IntPtr.Zero;
    }

    // ── 焦点与导航 ──────────────────────────────────────────────────────

    internal static bool OnFocus(BUI_Button? widget)
    {
        if (widget == null) return false;
        if (!EntryWidgets.TryGetValue(widget.Address, out var entry) || !entry.Attached || !entry.Visible
            || entry.Host.Detached || entry.Host.PageHidden) return false;
        if (_mode != Mode.None) return true;   // 表内或已交接时焦点回调不再重复读入口名称
        ResetAnnouncement();
        AnnounceEntry(entry);
        return true;
    }

    static void ResetAnnouncement()
    {
        _lastAnnounceAddress = IntPtr.Zero;
        _lastAnnounceText = "";
        _lastAnnounceAt = -100000;
    }

    static void AnnounceEntry(Entry entry)
    {
        if (!entry.Attached || !entry.Visible) return;
        long now = MonotonicClock.Now;
        if (_lastAnnounceAddress == entry.Button.Address && _lastAnnounceText == entry.Label && now - _lastAnnounceAt < 180) return;
        _lastAnnounceAddress = entry.Button.Address;
        _lastAnnounceText = entry.Label;
        _lastAnnounceAt = now;
        Say(entry.Label);
    }

    static void RestoreEntryFocus(Entry? entry)
    {
        if (entry == null || !entry.Attached) return;
        ResetAnnouncement();
        try { entry.Button.SetFocusOn(EFocusReason.ManualSet); }
        catch (Exception ex) { Warn("refocus", ex); }
        // 引擎可能因焦点值没变而不派发回调；这里兜底补读入口名，同一次同步回调靠 AnnounceEntry 去重。
        AnnounceEntry(entry);
    }

    internal static bool TryNavigate(BUI_Button source, EUINavigation direction, out UWidget target)
    {
        target = source;
        if (source == null) return false;
        if (_mode != Mode.None) return true;     // 表内/收尾/编辑器期间绝不允许再把原生焦点挪走
        if (EntryWidgets.TryGetValue(source.Address, out var entry))
        {
            if (!entry.Attached || !entry.Visible) return false;
            if (direction == EUINavigation.Up)
                target = Previous(entry) ?? (BUI_Button?)entry.Host.Anchor ?? source;
            else if (direction == EUINavigation.Down)
                target = Next(entry) ?? source;
            return true;                         // 自己的方向键不落回原生池的回调
        }
        foreach (var host in Hosts.Values)
        {
            if (host.Detached || host.PageHidden || host.Anchor == null) continue;
            if (host.Anchor.Address != source.Address || direction != EUINavigation.Down) continue;
            var first = host.Entries.FirstOrDefault(e => e.Attached && e.Visible);
            if (first != null) { target = first.Button; return true; }
        }
        return false;
    }

    static BUI_Button? Previous(Entry entry)
    {
        for (int i = entry.Order - 1; i >= 0; i--)
        {
            var candidate = entry.Host.Entries.FirstOrDefault(e => e.Order == i && e.Attached && e.Visible);
            if (candidate != null) return candidate.Button;
        }
        return null;
    }

    static BUI_Button? Next(Entry entry)
    {
        for (int i = entry.Order + 1; i < 3; i++)
        {
            var candidate = entry.Host.Entries.FirstOrDefault(e => e.Order == i && e.Attached && e.Visible);
            if (candidate != null) return candidate.Button;
        }
        return null;
    }

    // ── 第三入口：只转交，不假装打开编辑器 ──────────────────────────────

    static void TryActivate(Entry entry)
    {
        if (!entry.Attached || !entry.Visible || entry.Host.Detached || entry.Host.PageHidden) return;
        if (_mode != Mode.None) return;
        try
        {
            if (entry.Kind == TableKind.WkGamepad) OpenEditor(entry);
            else OpenTable(entry);
        }
        catch (Exception ex)
        {
            Warn("activate", ex);
            CancelActive(false);
            if (entry.Attached) { KeepOriginalFocus(entry); Say("无法打开按键表，请稍后再试。"); }
        }
    }

    static void OpenTable(Entry entry)
    {
        if (!AcquireBlock(entry.Host)) return;
        _returnEntry = entry;
        _activeHost = entry.Host;
        _table = new NativeGamepadKeyList(entry.Kind == TableKind.TypeTwo);
        _mode = Mode.Reading;
        Held.Clear();
        unchecked { ++_generation; }
        ResetAnnouncement();
        Say(entry.Label + "。" + ReadHelp + _table.Current);
        A11yLog.Info($"[PadTable] 打开只读表：{entry.Label}，{_table.Count}项");
    }

    static void OpenEditor(Entry entry)
    {
        var handler = PadTableEditor.Handler;
        if (handler == null)
        {
            KeepOriginalFocus(entry);
            Say("MOD 手柄改键界面尚未就绪。");
            return;
        }
        if (!AcquireBlock(entry.Host)) return;
        bool taken;
        try { taken = handler(); }
        catch (Exception ex)
        {
            ReleaseBlock();
            Warn("editor-open", ex);
            KeepOriginalFocus(entry);
            Say("无法打开 MOD 手柄改键界面，请稍后再试。");
            return;
        }
        if (!taken)
        {
            ReleaseBlock();
            KeepOriginalFocus(entry);
            Say("MOD 手柄改键界面暂未接管。");
            return;
        }
        _returnEntry = entry;
        _activeHost = entry.Host;
        _table = null;
        _mode = Mode.Editor;
        Held.Clear();
        A11yLog.Info("[PadTable] 第三入口已交给 MOD 手柄按键表编辑器");
    }

    static void KeepOriginalFocus(Entry entry)
    {
        try { entry.Button.SetFocusOn(EFocusReason.ManualSet); }
        catch (Exception ex) { Warn("keep-focus", ex); }
    }

    internal static void OnEditorBindingChanging()
    {
        if (_mode != Mode.Editor) return;
        var entry = _returnEntry;
        ClearActiveState();
        if (entry != null && entry.Attached) RestoreEntryFocus(entry);
    }

    internal static bool EditorReturned()
    {
        if (_mode != Mode.Editor) return false;
        var entry = _returnEntry;
        ClearActiveState();
        if (entry != null && entry.Attached) RestoreEntryFocus(entry);
        A11yLog.Info("[PadTable] 编辑器已回退，焦点还给 WK Access 手柄按键表入口");
        return true;
    }

    // ── 页面输入屏蔽与退出收尾 ──────────────────────────────────────────

    static bool AcquireBlock(PageHost host)
    {
        try
        {
            host.Page.SetBlockInput(EBlockInputReason.Manual, true);
            _blockPage = host.Page;
            _blockOwned = true;
            return true;
        }
        catch (Exception ex)
        {
            Warn("block", ex);
            Say("无法打开按键表，请稍后再试。");
            return false;
        }
    }

    static void ReleaseBlock()
    {
        if (!_blockOwned) return;
        var page = _blockPage;
        _blockOwned = false;
        _blockPage = null;
        if (page == null) return;
        try { page.SetBlockInput(EBlockInputReason.Manual, false); }
        catch (Exception ex) { Warn("unblock", ex); }
    }

    static void ClearActiveState()
    {
        _mode = Mode.None;
        _activeHost = null;
        _returnEntry = null;
        _table = null;
        _closingKey = "";
        ReleaseBlock();
        unchecked { ++_generation; }
    }

    static void CancelActive(bool restoreFocus)
    {
        var entry = _returnEntry;
        ClearActiveState();
        Held.Clear();
        if (restoreFocus && entry != null && entry.Attached) RestoreEntryFocus(entry);
    }

    internal static bool HandleNativeBack()
    {
        if (_mode == Mode.None) return false;
        if (_mode == Mode.Reading)
        {
            BeginClose("");
            CompleteClose();
            return true;
        }
        // Closing：这次返回已经由表消费，等松键后解除页面屏蔽；Editor：原生页面的返回不能越过接管者。
        return true;
    }

    static void BeginClose(string raw)
    {
        if (_mode != Mode.Reading) return;
        var entry = _returnEntry;
        _mode = Mode.Closing;
        _closingKey = raw;
        _closingAt = MonotonicClock.Now;
        _table = null;
        unchecked { ++_generation; }
        Held.Remove(raw);
        RestoreEntryFocus(entry);
    }

    static void CompleteClose()
    {
        if (_mode != Mode.Closing) return;
        ClearActiveState();
    }

    static string CommandOf(FKey key)
    {
        if (key.Equals(EKeys.Up) || key.Equals(EKeys.Gamepad_DPad_Up)) return "Up";
        if (key.Equals(EKeys.Down) || key.Equals(EKeys.Gamepad_DPad_Down)) return "Down";
        if (key.Equals(EKeys.Left) || key.Equals(EKeys.Gamepad_DPad_Left)) return "Left";
        if (key.Equals(EKeys.Right) || key.Equals(EKeys.Gamepad_DPad_Right)) return "Right";
        if (key.Equals(EKeys.Enter) || key.Equals(EKeys.Gamepad_FaceButton_Bottom)) return "Enter";
        if (key.Equals(EKeys.Escape) || key.Equals(EKeys.BackSpace) || key.Equals(EKeys.Gamepad_FaceButton_Right)) return "Escape";
        return "";
    }

    /// <summary>KeyboardPoller 与 XInputPoller 的事件沿入口。Reading/Closing 时由表独占；Editor 时一律原样交给编辑器与既有路径。</summary>
    internal static bool OnGameKeyDown(FKey key)
    {
        if (_mode == Mode.None)
        {
            if (Held.Count > 0) Held.Clear();   // 上一轮丢 KeyUp 的残留，不让下一次正常按被吞
            return false;
        }
        if (_mode == Mode.Editor) return false;
        string raw = key.ToString() ?? "";
        if (_mode == Mode.Closing)
        {
            if (raw == _closingKey) return true;
            CompleteClose();
            return false;   // 松键后出现的新按键立即还给原路径；不能因上一轮收尾一直吞键
        }
        if (!Held.Add(raw)) return true;        // 系统自动重复只算一个沿
        string command = CommandOf(key);
        if (command == "Escape") { BeginClose(raw); return true; }
        if (_table == null) return true;
        if (command == "Up" || command == "Down" || command == "Left" || command == "Right")
            Say(_table.Browse(command));
        else if (command == "Enter")
            Say("只读。" + _table.Current);
        return true;
    }

    /// <summary>返回真表示这个松开沿由表（含刚要解除的最后屏蔽）消费；编辑器不消费任何输入的松开。</summary>
    internal static bool OnGameKeyUp(FKey key)
    {
        if (_mode == Mode.Editor) return false;
        if (_mode == Mode.None && Held.Count == 0) return false;
        string raw = key.ToString() ?? "";
        bool wasHeld = Held.Remove(raw);
        if (_mode == Mode.Closing)
        {
            if (raw == _closingKey) CompleteClose();
            return true;
        }
        if (_mode == Mode.Reading) return true;
        return wasHeld;
    }

    /// <summary>ModMain 初始化挂载前复位本轮状态；重复调用不会叠加宿主或旧回调。</summary>
    internal static void ResetForMount()
    {
        Stop();
        Warned.Clear();
    }

    /// <summary>ModMain 卸载/挂载失败回退：关闭活动会话、释放临时屏蔽、撤掉三行入口并解除编辑器委托。</summary>
    public static void Stop()
    {
        CancelActive(false);
        OnSettingDestroyed();
        NativeGamepadSettings.Boundary(true);
        PadTableEditor.ClearWithoutCallback();
        Warned.Clear();
        _mode = Mode.None;
        _blockOwned = false;
        _blockPage = null;
    }
}
