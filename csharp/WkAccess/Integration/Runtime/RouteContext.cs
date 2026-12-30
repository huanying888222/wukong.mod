using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.BM.UI;
using WkAccess.BM.Navigation;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Speech;
using WkAccess.Core.Settings;
using WkAccess.Integration;
namespace WkAccess.Core.Settings
{
    internal sealed class RouteOptions
    {
        public static bool Ahead = true, Align = true, Easy = true;
        public int this[string key] => key switch
        {
            "route.preference" => 2, // Compare the two verified walks with the direct distance.
            "scan.radius" => 1000,
            "interaction.range" => 50,
            _ => throw new ArgumentException(key)
        };
        public bool Enabled(string key) => key switch
        {
            "route.sonar" => NavigationBeacon.IsEnabled,
            "route.camera" => Align,
            "interaction.easy" => Easy,
            "scan.animals" => EnvironmentScanner.ScanAmbientCreatures,
            "scan.ahead" => Ahead,
            _ => throw new ArgumentException(key)
        };
    }
}
namespace WkAccess.Speech
{
    internal sealed class RouteContext
    {
        internal readonly RouteOptions Choices = new();
        internal readonly StationCommands Stations = new();
        internal IReadOnlyDictionary<string,string> Labels => Catalog.Labels;
        internal bool Ready => !Stopped;
        internal bool Stopped;
        private readonly RouteOutput _output = new();
        internal bool Post(Action<RouteOutput> submit)
        {
            if (Stopped || !FThreading.IsInGameThread()) return false;
            submit(_output);
            return true;
        }
    }
}
namespace WkAccess.Core.Speech
{
    public sealed class RouteOutput
    {
        internal readonly DirectionText Directions = new(Catalog.Labels);
        public readonly RouteSpeech Queue = new();
        public RouteOutput Menu => this;
        internal bool IsOpen => SettingsMenu.IsOpen || ReviewMode.IsOpen || NavMenu.CurrentMode != NavMenu.Mode.Idle;
        internal bool Ready => !A11yTolk.Suppressed && GameWindow.IsForeground();
    }

    // Synchronous adapter. Upstream Tolk owns output and interruption.
    public sealed class RouteSpeech
    {
        internal (SpeechPriority Priority, AmbientCue? Cue, string Source)? Current { get; private set; }
        internal void EnqueueAmbient(string source, string text, AmbientCue cue) => Enqueue(SpeechPriority.Ambient, source, text, cue);
        internal void Enqueue(SpeechPriority priority, string source, string text, AmbientCue? cue = null)
        {
            if (string.IsNullOrWhiteSpace(text) || A11yTolk.Suppressed || !GameWindow.IsForeground())
            { cue?.Discard(); return; }
            if (cue != null && !cue.TryStart()) return;
            Current?.Cue?.End();
            Current = (priority, cue, source);
            A11yTolk.Speak(text, priority is SpeechPriority.Action or SpeechPriority.Urgent);
        }
        internal void Cancel(string source)
        {
            if (Current?.Source != source) return;
            Current?.Cue?.Cancel();
            Current = null;
        }
    }
}
