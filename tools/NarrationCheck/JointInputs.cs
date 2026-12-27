// Engine facts for the real signal, settings, audio description and feedback bridge.
static class StoryEvents
{
    public static bool IsStory(int s,int m)=>Harness.Stories.Contains((s,m));
    public static bool TryMovie(int s,out int m)=>Harness.TryMovie(s,out m);
    public static bool HasTakeover=>false;
    public static bool MediaActive=>Harness.MediaActive;
}
static class SubtitleSpeaker
{
    public static bool Enabled=true;
    public static void SetEnabled(bool value)=>Enabled=value;
    public static bool Observing=>true;
    public static bool MatchesStoryCaption(VISubfixItem item,string text)=>item.Text==text;
    public static string? DescriptionAnchor(VISubfixItem item)=>item.Anchor;
    public static event Action<VISubfixItem,bool>? StoryCaption;
    public static event Action<GSUIPage>? StoryPageDestroyed;
    public static int CaptionSubscribers => StoryCaption?.GetInvocationList().Length ?? 0;
    public static int DestroyedSubscribers => StoryPageDestroyed?.GetInvocationList().Length ?? 0;
    public static void RaiseDestroyed(GSUIPage page) => StoryPageDestroyed?.Invoke(page);
    public static void Raise(VISubfixItem item,bool show)=>StoryCaption?.Invoke(item,show);
}
static class BindingKeyText
{
    internal static string? Label(string key, bool pad) =>
        !pad && key == "kb.menu.descriptionExport" ? "F8键" : null;
    internal static string? Short(string key, bool pad) => Label(key, pad);
}
