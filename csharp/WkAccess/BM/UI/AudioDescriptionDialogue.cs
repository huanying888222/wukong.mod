using WkAccess.A11y;

namespace WkAccess.BM.UI;

internal static partial class AudioDescriptionHandler
{
    // The game commits a subtitle request on an accepted dialogue marker even
    // when the UI setting suppresses the widget. No text comes from this path.
    private static readonly List<WeakReference<object>> _speakers = new();

    private static void ObserveDialogue(Harmony harmony, Type anchor, string typeName)
    {
        try
        {
            var type = anchor.Assembly.GetType(typeName, true)!;
            var marker = AccessTools.DeclaredMethod(type, "OnAkEventCallBack_Marker");
            var stop = AccessTools.DeclaredMethod(type, "StopSubtitle");
            if (marker == null || stop == null || marker.GetParameters().Length != 3 ||
                marker.GetParameters()[2].ParameterType != typeof(int) || stop.GetParameters().Length != 0 ||
                AccessTools.Field(type, "CurSubtitleReqID")?.FieldType != typeof(uint) ||
                AccessTools.Field(type, "CurSubtitle_BindPlayingID")?.FieldType != typeof(int))
                throw new MissingMemberException(typeName, "dialogue markers");

            // Install the release path first. A missing adapter leaves the visible
            // caption handling intact and cannot leave a permanent speech veto.
            HarmonyMethod Handler(string name) => new(typeof(AudioDescriptionHandler), name);
            harmony.Patch(stop, postfix: Handler(nameof(DialogueStopped)));
            harmony.Patch(marker, prefix: Handler(nameof(BeforeMarker)), postfix: Handler(nameof(AfterMarker)));
        }
        catch (Exception ex) { NarrationLog.WarningLimited("description:dialogue:" + typeName, ex); }
    }

    private static void BeforeMarker(uint ___CurSubtitleReqID, out uint __state) => __state = ___CurSubtitleReqID;

    private static void AfterMarker(object __instance, int __2, int ___CurSubtitle_BindPlayingID,
        uint ___CurSubtitleReqID, uint __state)
    {
        try
        {
            if (!_running || !ObserveCurrent || !FThreading.IsInGameThread() ||
                (_shot == null && _chapter == null) || ___CurSubtitleReqID == 0 || ___CurSubtitleReqID == __state ||
                __2 != ___CurSubtitle_BindPlayingID) return;
            RemoveSpeaker(__instance);
            _speakers.Add(new WeakReference<object>(__instance));
            ClearVoice();
        }
        catch (Exception ex) { NarrationLog.WarningLimited("description:voice-start", ex); }
    }

    private static void DialogueStopped(object __instance, int ___CurSubtitle_BindPlayingID)
    {
        try
        {
            // StopSubtitle handles both the matching end marker and end-of-event.
            if (_running && ___CurSubtitle_BindPlayingID == -1 && FThreading.IsInGameThread())
                RemoveSpeaker(__instance);
        }
        catch (Exception ex) { NarrationLog.WarningLimited("description:voice-end", ex); }
    }

    private static void RemoveSpeaker(object source) =>
        _speakers.RemoveAll(w => !w.TryGetTarget(out var target) || ReferenceEquals(source, target));

    private static bool DialogueActive()
    {
        _speakers.RemoveAll(w => !w.TryGetTarget(out _));
        return _speakers.Count != 0;
    }
}
