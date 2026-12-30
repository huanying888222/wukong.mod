using WkAccess.A11y;
using WkAccess.Core.Settings;
namespace WkAccess.Audio;

internal sealed class RouteAudio
{
    public string SoundsDirectory { get; }
    readonly Dictionary<VolumeGroup, NarrationAudio.Clip> _clips = new();
    private static readonly int[] Volumes = Enumerable.Repeat(50, Enum.GetValues(typeof(VolumeGroup)).Length).ToArray();
    internal static int Get(VolumeGroup group) => Volumes[(int)group];
    internal static void Set(VolumeGroup group, int value) => Volumes[(int)group] = Math.Max(0, Math.Min(100, value));
    internal void Play(VolumeGroup group, AudioLane lane)
    {
        int volume = Get(group);
        if (volume > 0 && _clips.TryGetValue(group, out var clip))
            ResidentAudio.Submit(lane, clip.Player(volume / 100f));
    }
    public RouteAudio(string modDir)
    {
        SoundsDirectory = Path.Combine(modDir, "sounds");
        foreach (var item in new[] { (VolumeGroup.Arrival, "arrival"), (VolumeGroup.Turn, "turn"),
            (VolumeGroup.RouteFail, "guide_nopath"), (VolumeGroup.RouteStart, "guide_press") })
        {
            try { _clips[item.Item1] = NarrationAudio.Clip.Load(Path.Combine(SoundsDirectory,item.Item2 + ".wav")).ForMix(); }
            catch (Exception e) { A11yLog.Warning(item.Item2 + " " + e.Message); }
        }
    }
}

internal sealed class OneShotDevice : IDisposable
{
    readonly RouteAudio _audio;
    public OneShotDevice(RouteAudio audio) => _audio = audio;
    public void PlayOnce(VolumeGroup group) => _audio.Play(group, AudioLane.NavigationCue);
    public void Stop() => ResidentAudio.Clear(AudioLane.NavigationCue);
    public void Dispose() => Stop();
}
