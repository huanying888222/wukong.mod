using System.Reflection;
using System.Text.RegularExpressions;
using ResB1;
using WkAccess.A11y;
using WkAccess.A11yMod;

namespace WkAccess.BM.UI;

/// <summary>
/// 第 37 项：读原生对白控件最终显示的内容。只在完成写入后的游戏线程回调里登记，
/// 每个事件突发的下一帧合并一次；没有轮询、后台队列或驻留线程。
/// 关闭只影响说话，不影响 StoryCaption/StoryPageDestroyed 给口述的避让通知。
/// </summary>
internal static class SubtitleSpeaker
{
    private enum Delivery { Pending, AwaitingPage, Checked }
    private sealed class Receipt { internal string? Text; }
    private sealed class Line
    {
        internal readonly int Epoch;
        internal readonly WeakReference<VISubfixItem> Item;
        internal readonly WeakReference<object>? Action;
        internal readonly (int, int, int)? Cue;
        internal readonly Receipt Receipt;
        internal Delivery State = Delivery.Pending;

        internal Line(VISubfixItem item, object? action, (int, int, int)? cue, Receipt receipt, int epoch)
        {
            Epoch = epoch;
            Item = new WeakReference<VISubfixItem>(item);
            Action = action == null ? null : new WeakReference<object>(action);
            Cue = cue;
            Receipt = receipt;
        }
    }

    private static readonly List<Line> _lines = new();
    private static WeakReference<GSUIPage>? _page;
    private static GameFrameTick.Entry? _dispatch;
    private static FieldInfo? _body, _panel, _extra, _namePanel, _name;
    private static Type? _storyPage;
    private static bool _running;
    private static int _epoch;
    private static int _debugBudget;
    internal static bool Enabled { get; private set; } = true;
    internal static event Action<VISubfixItem, bool>? StoryCaption;
    internal static event Action<GSUIPage>? StoryPageDestroyed;
    internal static bool Observing { get; private set; }

    internal static void SetEnabled(bool value)
    {
        Enabled = value;
        Reset();
    }

    private static void Reset()
    {
        GameFrameTick.Unregister(_dispatch);
        _dispatch = null;
        _page = null;
        _lines.Clear();
        _epoch++;
    }

    /// <summary>场景/世界边界只作废待播，不产生说话或口述事件；旧一轮回调不能借同一静态类复活。</summary>
    internal static void Invalidate() => Reset();

    internal static void Stop() { _running = Observing = false; Reset(); }

    internal static void Apply(Harmony harmony)
    {
        Stop();
        _debugBudget = 40;
        try
        {
            var item = typeof(VISubfixItem);
            _storyPage = item.Assembly.GetType("B1UI.GSUI.UIStory", true);
            _body = Field(item, "SubfixTxt");
            _panel = Field(item, "SubfixSizeBox");
            _extra = Field(item, "ExItem");
            _namePanel = Field(_extra.FieldType, "NameCon");
            _name = Field(_extra.FieldType, "TxtName");
            // The settings preview reuses the same kind of widget. Only the story page owns dialogue.
            Hook(item, "CompleteSubfix", nameof(Completed));
            _running = true;
            bool dialogue = TryHook(_storyPage!, "ShowOneSubfix", nameof(Dialogue));
            bool movie = TryHook(item, "ShowSubfixSrt", nameof(Movie));
            TryHook(_storyPage!, "OnUIPageDestructImpl", nameof(Destroyed));
            Observing = dialogue && movie;
        }
        catch (Exception ex) { Stop(); Warn("init", ex); }

        static FieldInfo Field(Type type, string name) =>
            AccessTools.Field(type, name) ?? throw new MissingFieldException(type.FullName, name);
        void Hook(Type type, string method, string after)
        {
            var target = AccessTools.DeclaredMethod(type, method) ?? throw new MissingMethodException(type.FullName, method);
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(SubtitleSpeaker), after));
        }
        bool TryHook(Type type, string method, string after)
        {
            try { Hook(type, method, after); return true; }
            catch (Exception ex) { Warn(method, ex); return false; }
        }
    }

    // UIStory can detach its native skip and SRT listeners without completing
    // each widget. A late teardown must not discard the next page's first line.
    private static void Destroyed(GSUIPage __instance)
    {
        try
        {
            if (!_running || !FThreading.IsInGameThread()) return;
            if (_page != null && (!_page.TryGetTarget(out var page) || ReferenceEquals(page, __instance)))
                Reset();
            StoryPageDestroyed?.Invoke(__instance);
        }
        catch (Exception ex) { Warn("destroy", ex); }
    }

    private static void Completed(VISubfixItem __instance)
    {
        NotifyCaption(__instance, false);
        Forget(__instance);
    }

    private static void Forget(VISubfixItem item)
    {
        _lines.RemoveAll(line => !line.Item.TryGetTarget(out var widget) || ReferenceEquals(widget, item));
        if (_lines.Count == 0) Reset();
    }

    private static void NotifyCaption(VISubfixItem item, bool showing)
    {
        if (StoryCaption == null || !_running) return;
        try
        {
            if (FThreading.IsInGameThread() && _storyPage!.IsInstanceOfType(item.GetOwnerPage()))
                StoryCaption.Invoke(item, showing);
        }
        catch (Exception ex) { Warn("observer", ex); }
    }

    private static void Dialogue(object __0, VISubfixItem ___SubfixItem) => Shown(___SubfixItem, __0);
    private static void Movie(VISubfixItem __instance) => Shown(__instance, null);

    private static bool CanRead() => GameWindow.IsForeground() && !A11yTolk.Suppressed &&
        !GameState.IsPageOpen((int)EnPageID.LoadingAdaptor) &&
        !GameState.IsPageOpen((int)EnPageID.Confirm) && !GameState.IsPageOpen((int)EnPageID.ConfirmThree);

    private static (int, int, int) Cue(VISubfixItem item)
    {
        var srt = item.PlayingSrt;
        return (srt.IDX, srt.StartTime, srt.EndTime);
    }

    private static void Shown(VISubfixItem item, object? action)
    {
        NotifyCaption(item, true);
        try
        {
            if (!_running || !Enabled || item == null || !FThreading.IsInGameThread()) return;
            // A muted update still replaces any previous text on this widget.
            if (!CanRead()) { Forget(item); return; }
            var owner = item.GetOwnerPage();
            if (!_storyPage!.IsInstanceOfType(owner) || !item.IsSubfixInShowing()) return;
            if (_page == null || !_page.TryGetTarget(out var current) || !ReferenceEquals(current, owner))
            {
                Reset();
                _page = new WeakReference<GSUIPage>(owner);
            }
            _lines.RemoveAll(line => line.Epoch != _epoch || !line.Item.TryGetTarget(out _));
            var prior = _lines.Find(line => line.Item.TryGetTarget(out var w) && ReferenceEquals(w, item));
            (int, int, int)? cue = action == null ? Cue(item) : null;
            if (prior != null)
            {
                bool same = cue.HasValue ? prior.Cue == cue :
                    prior.Action != null && prior.Action.TryGetTarget(out var previous) && ReferenceEquals(previous, action);
                if (same)
                {
                    prior.State = Delivery.Pending;
                    Schedule();
                    return;
                }
                _lines.Remove(prior);
            }
            // UIStory allocates another widget when the old one is still displaying this cue.
            // Share the receipt only until the last copy completes, never across a replay.
            var copy = cue.HasValue ? _lines.Find(line => line.Cue == cue) : null;
            _lines.Add(new Line(item, action, cue, copy?.Receipt ?? new Receipt(), _epoch));
            Schedule();
        }
        catch (Exception ex) { Warn("show", ex); }
    }

    internal static void PageChanged(bool active)
    {
        if (!active) { Reset(); return; }
        foreach (var line in _lines)
        {
            if (line.State == Delivery.AwaitingPage) line.State = Delivery.Pending;
        }
        if (_lines.Exists(line => line.State == Delivery.Pending)) Schedule();
    }

    // One dispatch per burst of widget events. The first execution unregisters itself.
    private static void Schedule()
    {
        if (_dispatch != null) return;
        int epoch = _epoch;
        GameFrameTick.Entry? own = null;
        own = GameFrameTick.Register("Subtitle", 1, () => Deliver(own, epoch));
        _dispatch = own;
    }

    private static void Deliver(GameFrameTick.Entry? own, int epoch)
    {
        GameFrameTick.Unregister(own);
        if (ReferenceEquals(_dispatch, own)) _dispatch = null;
        if (epoch != _epoch || !_running || !Enabled || !FThreading.IsInGameThread() ||
            !CanRead() || _page == null || !_page.TryGetTarget(out var page)) { if (epoch == _epoch) Reset(); return; }
        _lines.RemoveAll(line => line.Epoch != _epoch || !line.Item.TryGetTarget(out _));
        if (_lines.Count == 0) { Reset(); return; }
        // An unrelated subtitle must not release a hidden page's pending text.
        if (!page.IsActiveShowing() || !Visible(page.GetRootUserWidget()))
        {
            foreach (var line in _lines)
            {
                if (line.State == Delivery.Pending) line.State = Delivery.AwaitingPage;
            }
            return;
        }

        _lines.RemoveAll(line => line.Epoch != _epoch || !line.Item.TryGetTarget(out var item) ||
            !ReferenceEquals(item.GetOwnerPage(), page) || !item.IsSubfixInShowing() ||
            (line.Cue.HasValue && line.Cue.Value != Cue(item)) || !Visible(item.GetRootUserWidget()));
        var batch = new List<string>();
        bool overlap = false;
        var delivered = new HashSet<Receipt>();
        foreach (var line in _lines)
        {
            try
            {
                if (line.State == Delivery.AwaitingPage || !line.Item.TryGetTarget(out var item)) continue;
                bool pending = line.State == Delivery.Pending;
                line.State = Delivery.Checked;
                if (delivered.Contains(line.Receipt)) continue;
                if (!pending && line.Receipt.Text == null) continue;
                var text = ReadVisible(item, out var spoken);
                if (text == null) continue;
                if (text == line.Receipt.Text) { overlap = true; continue; }
                if (!pending) continue;
                line.Receipt.Text = text;
                delivered.Add(line.Receipt);
                batch.Add(spoken ?? text);
            }
            catch (Exception ex) { Warn("read", ex); }
        }
        if (batch.Count == 0) return;
        Trace(overlap ? "overlap" : batch.Count > 1 ? "batch" : "line");
        // Concurrent lines share one utterance. A later overlay must not cut off a
        // still-visible line. An ordinary replacement starts a new utterance.
        foreach (var entry in batch) SpeechHistory.AddDialogue(entry);
        A11yTolk.Speak(string.Join("\n", batch), interrupt: !overlap, bypassBannerHold: true);
    }

    internal static string? DescriptionAnchor(VISubfixItem item)
    {
        if (!_running || !CanRead() || _storyPage?.IsInstanceOfType(item.GetOwnerPage()) != true ||
            !item.GetOwnerPage().IsActiveShowing() || !item.IsSubfixInShowing()) return null;
        var text = ReadVisible(item, includeSpeaker: false);
        if (text == null) return null;
        var plain = Regex.Replace(text, @"[\p{P}\p{C}\s]", "");
        return plain.Substring(0, Math.Min(16, plain.Length));
    }

    internal static bool MatchesStoryCaption(VISubfixItem item, string? expected)
    {
        if (string.IsNullOrEmpty(expected) || !_running || !CanRead() ||
            _storyPage?.IsInstanceOfType(item.GetOwnerPage()) != true ||
            !item.GetOwnerPage().IsActiveShowing() || !item.IsSubfixInShowing()) return false;
        var text = ReadVisible(item, includeSpeaker: false);
        // The body excludes speaker names. Punctuation and space can differ by text style.
        return text != null && Regex.Replace(text, @"[\p{P}\s]", "") ==
                               Regex.Replace(expected!, @"[\p{P}\s]", "");
    }

    private static string? ReadVisible(VISubfixItem item, bool includeSpeaker)
        => ReadVisible(item, out _, includeSpeaker);

    private static string? ReadVisible(VISubfixItem item, out string? spoken, bool includeSpeaker = true)
    {
        spoken = null;
        var root = item.GetRootUserWidget();
        if (!Visible(root) || !Visible(_panel!.GetValue(item)) ||
            _body!.GetValue(item) is not URichTextBlock body || !Visible(body)) return null;
        var settings = BGW_SettingMgrV2.Get(root);
        if (settings == null || !settings.GetCVBoolByType(UISettingConfigType.SubtitleShow)) return null;
        string content = Clean(body.GetText());
        if (content.Length == 0) return null;
        if (!includeSpeaker) return content;
        string speaker = "";
        if (settings.GetCVBoolByType(UISettingConfigType.SubtitleRoleShow) && _extra!.GetValue(item) is object extra &&
            Visible(_namePanel!.GetValue(extra)) && _name!.GetValue(extra) is UTextBlock label && Visible(label))
            speaker = Clean(label.GetText()).TrimEnd(':', '：').TrimEnd();
        var extras = _extra!.GetValue(item);
        if (A11yMod.NativeUI.StartupWidgets.Field(extras, "IsSupportSoundDirection") is true &&
            A11yMod.NativeUI.StartupWidgets.Visible(A11yMod.NativeUI.StartupWidgets.Field(extras, "ImgDirection")))
        {
            var ui = BGW_UIMgr.Get(GSG.Context);
            if (ui != null && !ui.IsDestroyed && ui.GetSubtitleSpeakerDir() is float angle &&
                angle is >= 0 and <= 360 &&
                Integration.Catalog.Labels.TryGetValue("guidance.directions", out var names))
            {
                var sectors = names.Split('|');
                if (sectors.Length == 8)
                    spoken = Core.Interface.FocusReader.JoinFields("，", speaker, sectors[(int)Math.Floor((angle + 22.5) / 45) % 8], content);
            }
        }
        return speaker.Length == 0 ? content : speaker + "，" + content;
    }

    private static bool Visible(object? widget) => widget is UWidget w && !w.IsDestroyed && w.IsVisible();
    private static string Clean(string? text) =>
        Regex.Replace(text ?? "", @"</>|</?[a-zA-Z_][^<>\r\n]*>", "").Trim();

    private static void Trace(string result)
    {
        if (_debugBudget > 0)
        {
            _debugBudget--;
            A11yLog.Debug("[Subtitle] " + result);
        }
    }

    private static void Warn(string source, Exception ex) =>
        A11yLog.Warning($"[Subtitle] {source}: {ex.GetType().Name}");
}
