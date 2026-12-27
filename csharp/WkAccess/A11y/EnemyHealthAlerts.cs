namespace WkAccess.A11y;

// 两个独立出口共用现有锁敌血量事件。声音只占一轨，危急提示可以替换仍在响的半血提示。
internal static class EnemyHealthAlerts
{
    internal static volatile bool SpeechEnabled;
    internal const int DefaultVolume = 50;
    static readonly object Gate = new();
    static NarrationAudio.Clip? half, critical;
    static NarrationAudio.Clip.Cursor? previewVoice;
    internal static bool Enabled { get; private set; }
    internal static int Volume { get; private set; } = DefaultVolume;

    internal static void Init(string modDir)
    {
        NarrationAudio.Clip? Load(string file)
        {
            try { return NarrationAudio.Clip.Load(Path.Combine(modDir, "sounds", file)).ForMix(); }
            catch (Exception ex)
            {
                A11yLog.Warning($"[EnemyHealth] {file}: {ex.GetType().Name}");
                return null;
            }
        }
        lock (Gate)
        {
            ResidentAudio.Clear(AudioLane.EnemyHealth);
            StopPreview();
            half = Load("health50.wav");
            critical = Load("health20.wav");
        }
    }

    internal static void SetEnabled(bool on)
    {
        lock (Gate)
        {
            Enabled = on;
            if (!on) ResidentAudio.Clear(AudioLane.EnemyHealth);
        }
    }

    internal static void SetVolume(int value)
    {
        lock (Gate)
        {
            Volume = Math.Max(0, Math.Min(100, value));
            if (Volume != 0) return;
            ResidentAudio.Clear(AudioLane.EnemyHealth);
            StopPreview();
        }
    }

    internal static void Play(bool urgent, bool preview = false)
    {
        lock (Gate)
        {
            if ((!preview && !Enabled) || Volume == 0) return;
            var clip = urgent ? critical : half;
            if (clip == null) return;
            var voice = clip.Player(Volume / 100f);
            if (ResidentAudio.Submit(preview ? AudioLane.Preview : AudioLane.EnemyHealth, voice) && preview)
                previewVoice = voice;
        }
    }

    internal static void StopPreview()
    {
        lock (Gate)
        {
            ResidentAudio.ClearIf(AudioLane.Preview, previewVoice);
            previewVoice = null;
        }
    }
}
