using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace WkAccess.A11y;

// 音频线程只接触双耳滤波器和数值快照，永远不持有游戏对象。
internal static class EnemyRadarAudio
{
    static RadarSound? sound;
    static RadarSound.Voice? live, preview;
    internal static bool Enabled { get; private set; } = true;
    internal const int DefaultVolume = 80;
    internal static int Volume { get; private set; } = DefaultVolume;
    internal static event Action? SettingsChanged;

    internal static void SetEnabled(bool on)
    {
        Enabled = on;
        if (!on) Silence();
        SettingsChanged?.Invoke();
    }

    internal static void SetVolume(int volume)
    {
        Volume = Math.Max(0, Math.Min(100, volume));
        if (Volume == 0) { Silence(); StopPreview(); }
        SettingsChanged?.Invoke();
    }

    internal static void Init(string directory)
    {
        Stop();
        try
        {
            var filters = SpatialBeep.RadarHrirs;
            if (filters == null) throw new InvalidDataException("双耳方向数据未加载");
            sound = new RadarSound(LoadLoop(Path.Combine(directory, "sounds", "enemy_aura.wav")), filters);
        }
        catch (Exception ex) { A11yLog.Warning("[敌人雷达] 加载失败 " + ex.Message); }
    }

    // AD659 原音 48 kHz 单声道。重采样三个连续周期，只取中间完整周期，避免每圈接缝杂音。
    static float[] LoadLoop(string path)
    {
        using var wav = new WaveFileReader(path);
        var format = wav.WaveFormat;
        if (format.Channels != 1 || wav.Length < 4 || wav.Length > 8 * 1024 * 1024)
            throw new InvalidDataException("雷达音效格式错误");
        int bytes = checked((int)wav.Length);
        var data = new byte[3 * bytes];
        int pos = 0;
        while (pos < bytes)
        {
            int read = wav.Read(data, pos, bytes - pos);
            if (read <= 0) throw new EndOfStreamException();
            pos += read;
        }
        Array.Copy(data, 0, data, bytes, bytes);
        Array.Copy(data, 0, data, bytes * 2, bytes);
        using var stream = new RawSourceWaveStream(new MemoryStream(data), format);
        var resampled = new WdlResamplingSampleProvider(stream.ToSampleProvider(), SpatialBeep.SR);
        int length = checked((int)Math.Round((bytes / format.BlockAlign) * (double)SpatialBeep.SR / format.SampleRate));
        var period = new float[length];
        for (int i = 0; i < 2; i++)
            for (pos = 0; pos < length;)
            {
                int read = resampled.Read(period, pos, Math.Min(4096, length - pos));
                if (read <= 0) throw new EndOfStreamException();
                pos += read;
            }
        return period;
    }

    internal static void Update(double angle, double meters, double life)
    {
        if (!Enabled || Volume == 0 || sound == null || double.IsNaN(angle) || double.IsInfinity(angle)
            || !(meters >= 0 && meters < double.PositiveInfinity)) { Silence(); return; }
        var voice = live ??= new RadarSound.Voice(sound, false);
        voice.SetTarget(angle, meters, life, Volume / 100.0);
        if (!ReferenceEquals(ResidentAudio.Output?.Bus.Source(AudioLane.Radar), voice))
            ResidentAudio.Submit(AudioLane.Radar, voice);
    }

    internal static void Silence()
    {
        live?.Cut();
        ResidentAudio.ClearIf(AudioLane.Radar, live);
        live = null;
    }

    internal static void Preview()
    {
        StopPreview();
        if (sound == null || Volume == 0) return;
        preview = new RadarSound.Voice(sound, true);
        preview.SetTarget(0, 2, 100, Volume / 100.0);
        ResidentAudio.Submit(AudioLane.Preview, preview);
    }

    internal static void StopPreview()
    {
        preview?.Cut();
        ResidentAudio.ClearIf(AudioLane.Preview, preview);
        preview = null;
    }

    internal static void Stop()
    {
        Silence();
        StopPreview();
        sound = null;
    }
}
