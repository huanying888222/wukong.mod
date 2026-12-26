using WkAccess.A11y;

namespace WkAccess.A11yMod;

internal sealed class StoryCuePort : IStoryCueMenuPort
{
    internal StoryCuePort()
    {
        foreach (var cue in new[] { StoryCue.Start, StoryCue.End })
        {
            StorySounds.SetEnabled(cue, true);
            StorySounds.SetVolume(cue, StorySounds.DefaultVolume);
        }
    }
    public bool IsEnabled(StoryMenuCue cue) => StorySounds.IsEnabled((StoryCue)cue);
    public int Volume(StoryMenuCue cue) => StorySounds.Volume((StoryCue)cue);
    public void SetEnabled(StoryMenuCue cue, bool enabled) => StorySounds.SetEnabled((StoryCue)cue, enabled);
    public void SetVolume(StoryMenuCue cue, int volume) => StorySounds.SetVolume((StoryCue)cue, volume);
    public void Preview(StoryMenuCue cue) => StorySounds.Play((StoryCue)cue, preview: true);
    public void StopPreview() => StorySounds.ClearPreview();
}
