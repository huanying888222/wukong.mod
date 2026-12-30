using System.Collections;
using System.Reflection;
using b1.Plugins.GSAnimationKeyBlender;
using WkAccess.A11y;
using WkAccess.BM.UI;
using static WkAccess.A11yMod.NativeUI.StartupWidgets;

namespace WkAccess.A11yMod.NativeUI;

/// <summary>Observe only native state commits that have no equivalent upstream output.</summary>
internal static class NativeEvents
{
    private static readonly PropertyInfo? Animations = typeof(BUI_Widget).GetProperty("GSAnimKeyStateBlenderObjMap",
        BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly MethodInfo? GuideNode = typeof(GameDBRuntime).GetMethod("GetGuideNodeDesc", new[] { typeof(int) });
    private static readonly MethodInfo? Sequence = typeof(BGW_GameDB).GetMethod("GetMovieSequenceDesc", new[] { typeof(int) });
    private static bool _running;
    private static readonly Dictionary<int, (string text, bool? done)> Rows = new();
    private static readonly HashSet<string> Reported = new();
    private static int _life;
    private static GameFrameTick.Entry? _pendingQuest;
    private static string? _skip;
    private static bool _cinematic;
    internal static bool Active => _running && FThreading.IsInGameThread() && GameWindow.IsForeground();

    internal static void Apply(Harmony harmony)
    {
        if (_running) return;
        _running = true;
        void Observe(string typeName, string methodName, string handler)
        {
            try
            {
                var type = typeof(DSGuide).Assembly.GetType("B1UI.GSUI." + typeName);
                var method = type == null ? null : AccessTools.DeclaredMethod(type, methodName);
                if (method == null) throw new MissingMethodException(typeName, methodName);
                harmony.Patch(method, postfix: new HarmonyMethod(typeof(NativeEvents), handler));
            }
            catch (Exception ex) { Warn(typeName + "." + methodName, ex); }
        }
        Observe("UIGuideQuest", "OnShowIn", nameof(NewQuest));
        Observe("UIGuideQuest", "UpdateNodeState", nameof(QuestChanged));
        Observe("UICommSkip", "OnSkipTypeChange", nameof(SkipChanged));
        Observe("UIMusicExport", "OnMusicExportStateChange", nameof(ExportChanged));
        InventoryChanges.Apply(harmony);
    }

    internal static void Stop()
    {
        _running = false;
        ++_life;
        GameFrameTick.Unregister(_pendingQuest);
        _pendingQuest = null;
        Rows.Clear();
        ResetStory();
        Reported.Clear();
    }

    internal static void Warn(string stage, Exception ex)
    {
        if (Reported.Add(stage))
            A11yLog.Warning("[NativeUI] " + stage + ": " + ex.GetType().Name + " " + ex.Message);
    }

    private static void NewQuest()
    {
        if (!_running || !FThreading.IsInGameThread()) return;
        Rows.Clear();
        QuestChanged();
    }

    // The page populates GuideItemDic after the row animation is set. Read once at
    // the end of the burst, after the final dictionary and parent visibility have committed.
    private static void QuestChanged()
    {
        if (!Active || _pendingQuest != null) return;
        int owner = _life;
        try
        {
            GameFrameTick.Entry? own = null;
            own = GameFrameTick.Register("NativeQuest", 1, () =>
            {
                GameFrameTick.Unregister(own);
                if (ReferenceEquals(_pendingQuest, own)) _pendingQuest = null;
                if (!Active || _life != owner) return;
                try { ReadQuest(); }
                catch (Exception ex) { Warn("quest", ex); }
            });
            _pendingQuest = own;
            own.Quiet = true;
        }
        catch (Exception ex) { Warn("quest.event", ex); }
    }

    private static bool? Completed(UUserWidget root)
    {
        const string key = "AKBQuestState";
        if (root is not BUI_Widget widget ||
            Animations?.GetValue(widget) is not TMapReadWrite<string, UGSAnimKeyStateBlender> map ||
            !map.ContainsKey(key) || map[key] is not { IsDestroyed: false } blender) return null;
        return blender.GetEndStateName().ToString() switch { "Finished" => true, "Unfinished" => false, _ => null };
    }

    private static string QuestText(GSUIView view, string id)
    {
        var widget = view.FindChildWidget(id);
        if (!Visible(widget)) return "";
        var raw = widget switch { UTextBlock t => t.GetText(), URichTextBlock rich => rich.GetText(), _ => null };
        return FocusReader.Plain(InputKeyDisplay.Resolve(raw));
    }

    private static void ReadQuest()
    {
        var page = Page(EnPageID.GuideQuest);
        if (page == null || Field(page, "State") is not (GuideUIState.Show or GuideUIState.Showing) ||
            Field(page, "GuideItemDic") is not IDictionary entries) return;
        var batch = new List<string>();
        var visible = new HashSet<int>();
        foreach (DictionaryEntry pair in entries)
        {
            if (pair.Key is not int id || pair.Value is not VIGuideQuest view ||
                view.GetRootUserWidget() is not { } root || !Visible(root)) continue;
            string title = QuestText(view, "TxtQuest"), body = QuestText(view, "TxtQuestDesc");
            if (title.Length == 0 && body.Length == 0) continue;
            string icon = "";
            if (Visible(view.FindChildWidget("InputIcon")))
            {
                var node = GuideNode?.Invoke(null, new object[] { id });
                var action = Value(node, "InputAction") as string;
                if (!string.IsNullOrWhiteSpace(action))
                {
                    // Node data can be either an inline decorator or a raw IA suffix.
                    string raw = action!.Contains("<") ? action : "<IA>" + action + "</>";
                    icon = FocusReader.Plain(InputKeyDisplay.Resolve(raw));
                    if (icon == action || title.Contains(icon) || body.Contains(icon)) icon = "";
                }
            }
            var done = Completed(root);
            var text = FocusReader.JoinFields("，", title, body, icon);
            visible.Add(id);
            if (Rows.TryGetValue(id, out var last) && last.text == text && (done == null || last.done == done)) continue;
            Rows[id] = (text, done);
            if (done == true) text = string.Format(Integration.Catalog.Labels["guidance.finished"], text);
            SpeechHistory.AddTarget(text);
            batch.Add(text);
        }
        foreach (var id in Rows.Keys.Where(id => !visible.Contains(id)).ToArray()) Rows.Remove(id);
        if (batch.Count > 0) A11yTolk.Speak(string.Join("\n", batch), interrupt: false);
    }

    private static void ExportChanged(GSUIPage __instance)
    {
        try
        {
            if (!Active || !ReferenceEquals(__instance, GSG.UIMgr?.GetStackTopUIPage()) ||
                !__instance.IsShowing.Value || !__instance.IsActiveShowing() || !Visible(__instance.GetRootBUIWidget())) return;
            var text = PresentationPages.Read(__instance, null, false);
            if (!string.IsNullOrWhiteSpace(text)) A11yTolk.Speak(text!, interrupt: false);
        }
        catch (Exception ex) { Warn("export", ex); }
    }

    // StoryEvents owns continuous cinematic takeovers and return to controllable play.
    internal static void ResetStory()
    {
        _cinematic = false;
        _skip = null;
    }

    internal static void Story(bool active)
    {
        try
        {
            if (!Active)
            {
                if (!active) ResetStory();
                return;
            }
            if (_cinematic == active) return;
            _cinematic = active;
            var labels = Integration.Catalog.Labels;
            _skip = null;
            if (active)
            {
                try { _skip = SkipMethod(); }
                catch (Exception ex) { Warn("skip", ex); }
            }
            A11yTolk.Speak(FocusReader.JoinFields("，", labels[active ? "guidance.start" : "guidance.end"], _skip),
                interrupt: false);
        }
        catch (Exception ex) { Warn("story", ex); }
    }

    private static void SkipChanged()
    {
        try
        {
            if (!_cinematic || !Active) return;
            string? next = SkipMethod();
            if (next == null || next == _skip) return;
            _skip = next;
            A11yTolk.Speak(next, interrupt: false);
        }
        catch (Exception ex) { Warn("skip", ex); }
    }

    private static string? SkipMethod()
    {
        var labels = Integration.Catalog.Labels;
        var control = GSG.UIMgr?.FindUIPage(GSG.Context, (int)EnPageID.CommSkip);
        var source = control != null && control.IsShowing.Value && control.IsActiveShowing()
            ? (Field(control, "CommSkipData") as DSCommSkip)?.SkipType.Value : null;
        var movie = BGU_DataUtil.GetGameStateReadonlyData<BGC_MovieData>(GSG.Context);
        if (movie?.IsPlaying() == true)
        {
            int id = movie.GetSequenceId();
            var instance = movie.CameraMovieInstance;
            if (id <= 0 || instance == null || instance.IsDestroyed || instance.FastForwardSkipStage != 0) return null;
            if (!movie.IsCanSkip()) return labels["guidance.blocked"];
            if (source == ESkipType.Sequence &&
                Value(Sequence?.Invoke(null, new object[] { id }), "SkipMode") is Enum mode)
                return labels[Convert.ToInt32(mode) == 1 ? "guidance.tap" : "guidance.hold"];
        }
        else if (source == ESkipType.Movie && Page(EnPageID.ChapterMovie) is { } page &&
            Visible(Field(page, "MovieMain")) && Field(page, "ChapterMovieData") is DSChapterMovie chapter &&
            chapter.MovieId.Value > 0 && !chapter.SkipMovie.Value) return labels["guidance.hold"];
        return null;
    }
}
