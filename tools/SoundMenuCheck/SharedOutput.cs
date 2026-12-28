using NAudio.Wave;
using static NAudio.Wave.SoundMenuAudioProbe;

namespace WkAccess.SoundMenuCheck;

internal sealed class LaneProbe(AudioLane lane)
{
    internal ISampleProvider? SampleProvider => ResidentAudio.Output?.Source(lane);
    internal bool IsPlaying => SampleProvider != null;
    internal float[] ReadInterleaved(int frames)
    {
        var output = new float[frames * 2];
        int n = SampleProvider?.Read(output, 0, output.Length) ?? 0;
        Array.Resize(ref output, n);
        return output;
    }
}

internal static partial class Program
{
    static void SharedPlayback()
    {
        var w = NewWorld();
        // 本工具用同名内存 WaveOutEvent 替代硬件，直接走正式设备工厂核对选择和缓冲参数。
        ResidentAudio.Start();
        var initial = WaveOutEvent.Instances.Count;
        EnemyRadarAudio.Update(90, 2, 100);
        var firstRadar = Device;
        for (int i = 0; i < 500; i++) EnemyRadarAudio.Update(i % 360, 2, 100);
        Check("WaveOut-Radar", "持续转向只开一次雷达设备，三块缓冲", WaveOutEvent.Instances.Count == initial + 1 &&
            firstRadar.IsPlaying && firstRadar.NumberOfBuffers == 3 && firstRadar.DesiredLatency == 120);
        EnemyRadarAudio.Silence();
        Check("WaveOut-Reset", "解锁清空队列且释放一次", firstRadar.StopCalls == 1 && firstRadar.DisposeCalls == 1);
        w = NewWorld();
        foreach (var key in new[] { "nav.scanVolEnemy", "battle.attackAlertVolume", "nav.beaconVolume", "nav.markerVolume", "audio.combat.killVolume" })
            SettingsRegistry.SetInt(w.Def(key), 20);
        StorySounds.Init(Fixtures);
        StorySounds.SetVolume(StoryCue.Start, 20);
        StorySounds.SetVolume(StoryCue.End, 20);
        // 用本地 WAV 代替口述录音，走真实解码、重采样和旁白入口。
        var clip = NarrationAudio.Clip.Load(Path.Combine(Fixtures, "sounds", "death.wav")).ForMix();
        var triggers = new Dictionary<AudioLane, Action>
        {
            [AudioLane.Dodge] = () => SpatialBeep.PlayDodge(0, 0),
            [AudioLane.EnemyHealth] = () => EnemyHealthAlerts.Play(false),
            [AudioLane.Radar] = () => EnemyRadarAudio.Update(270, 3, 100),
            [AudioLane.Kill] = () => KillCueAudio.Submit(90),
            [AudioLane.Scan] = () => SpatialBeep.PlayScan(ScanKind.Enemy, 0, 0),
            [AudioLane.TargetSonar] = () => SpatialBeep.PlayMarkerDedicated(30, 0),
            [AudioLane.RouteSonar] = () => SpatialBeep.PlaySampleDedicated(270, 0),
            [AudioLane.StoryStart] = () => StorySounds.Play(StoryCue.Start),
            [AudioLane.StoryEnd] = () => StorySounds.Play(StoryCue.End),
            [AudioLane.Description] = () => NarrationAudio.Submit(clip),
            [AudioLane.Preview] = () => SpatialBeep.PlayScanPreview(ScanKind.Enemy)
        };
        void ClearAll() { EnemyRadarAudio.Silence(); foreach (var lane in triggers.Keys) ResidentAudio.Clear(lane); }
        var radar = new LaneProbe(AudioLane.Radar);
        EnemyRadarAudio.Update(90, 2, 100);
        var right = radar.ReadInterleaved(120000);
        static double Balance(float[] a) => a.Select((v, i) => v*(double)v * (i%2 == 0 ? -1 : 1)).Sum();
        Check("Radar1", "右侧雷达持续跨过原音周期，右耳更响", right.Length == 240000 && Balance(right) > 0 && Rms(right.Skip(215000).ToArray()) > 1e-6);
        var owner = radar.SampleProvider;
        EnemyRadarAudio.Update(270, 2, 100);
        radar.ReadInterleaved(24000);
        Check("Radar2", "移动到左侧，原声源连续转向", ReferenceEquals(owner, radar.SampleProvider) && Balance(radar.ReadInterleaved(20000)) < 0);
        SettingsRegistry.SetBool(w.Def("audio.combat.radar"), false);
        EnemyRadarAudio.Update(90, 2, 100);
        w.Def("audio.combat.radar").PreviewAction!();
        var preview = Preview.ReadInterleaved(44100 * 4);
        Check("Radar3", "关闭时实战静音，手动试听限时三秒", !radar.IsPlaying && preview.Length == 44100 * 6 && Rms(preview) > 1e-6 && Preview.ReadInterleaved(64).Length == 0);
        w = RestartKeepingConfig();
        Check("Radar4", "重启保持关闭，扫描保留自定音量", !EnemyRadarAudio.Enabled && SpatialBeep.ScanVolumeEnemy == 20);
        SettingsRegistry.SetBool(w.Def("audio.combat.radar"), true);
        EnemyRadarAudio.Update(90, 2, 100);
        double defaultRadar = Rms(radar.ReadInterleaved(24000));
        EnemyRadarAudio.Silence();
        SettingsRegistry.SetInt(w.Def("audio.combat.radarVolume"), 100);
        EnemyRadarAudio.Update(90, 2, 100);
        Check("Radar5", "默认80档幅度是100档的八成", defaultRadar > 0 && Math.Abs(defaultRadar / Rms(radar.ReadInterleaved(24000)) - .8) < 1e-5);
        SettingsRegistry.SetInt(w.Def("audio.combat.radarVolume"), 0);
        Check("Radar6", "零音量只撤雷达", !radar.IsPlaying);
        SettingsRegistry.SetInt(w.Def("audio.combat.radarVolume"), 80);
        var hp = new LaneProbe(AudioLane.EnemyHealth);
        var enabled = w.Def("audio.combat.enemyHealth");
        var volume = w.Def("audio.combat.enemyHealthVolume");
        EnemyHealthAlerts.Play(false);
        enabled.PreviewAction!();
        var halfCue = Preview.ReadInterleaved(110000);
        volume.PreviewAction!();
        var critical = Preview.ReadInterleaved(110000);
        Check("HP-Wav", "默认实战静音，两个菜单行可分辨两段完整原音", !hp.IsPlaying && halfCue.Length > 0 &&
            critical.Length > halfCue.Length && Rms(halfCue) > 1e-6 && Rms(critical) > 1e-6 && Preview.ReadInterleaved(1).Length == 0);
        SettingsRegistry.SetBool(enabled, true);
        EnemyHealthAlerts.Play(false);
        Check("HP-Half", "半血原音一次完整播放后结束", hp.ReadInterleaved(110000).SequenceEqual(halfCue) && hp.ReadInterleaved(1).Length == 0);
        SettingsRegistry.SetInt(volume, 100);
        EnemyHealthAlerts.Play(true);
        var full = hp.ReadInterleaved(110000);
        Check("HP-Gain", "危急原音默认增益恰为满音量一半", full.Length > 0 && full.Select(x => x * .5f).SequenceEqual(critical));
        enabled.PreviewAction!();
        SoundMenuPreview.Stop();
        Check("HP-Stop", "退出试听保留实战轨", !Preview.IsPlaying && hp.IsPlaying);
        SettingsRegistry.SetInt(volume, 0);
        EnemyHealthAlerts.Play(false);
        Check("HP-Mute", "零音量立即撤下实战轨", !hp.IsPlaying);
        SettingsRegistry.SetInt(volume, 20);
        EnemyHealthAlerts.Play(true);
        SettingsRegistry.SetBool(enabled, false);
        Check("HP-Off", "关掉提示音停止当前声音", !hp.IsPlaying);
        SettingsRegistry.SetBool(enabled, true);
        const int frames = 4096;
        var reference = new Dictionary<AudioLane, float[]>();
        bool Active(AudioLane lane) => ResidentAudio.Output?.Source(lane) != null;
        foreach (var pair in triggers)
        {
            ClearAll();
            pair.Value();
            bool isolated = triggers.Keys.All(l => Active(l) == (l == pair.Key));
            var single = Outputs[pair.Key].ReadInterleaved(frames);
            Check("Mix-" + pair.Key, "单路 WaveOut 输出有效样本", isolated && single.Length == frames * 2 && Rms(single) > 1e-6);
            reference[pair.Key] = single;
        }
        ClearAll();
        foreach (var play in triggers.Values) play();
        Check("Mix-All", "十一路同时独立播放，各路逐样本等于单独播放",
            PlayingCount == triggers.Count && Outputs.Values.Distinct().Count() == triggers.Count &&
            triggers.Keys.All(l => Outputs[l].InitCalls == 1 && Outputs[l].PlayCalls == 1 &&
                Outputs[l].ReadInterleaved(frames).SequenceEqual(reference[l])));
        SoundMenuPreview.Stop();
        Check("Mix-Preview", "退出试听只停试听轨", triggers.Keys.All(l => Active(l) == (l != AudioLane.Preview)));
        SpatialBeep.Stop();
        SpatialBeep.StopMarkerDedicated();
        NarrationAudio.Clear();
        Check("Mix-Stop", "停止扫描、路标和旁白，保留预警、击杀、导航及剧情首尾提示",
            !Shared.IsPlaying && !MarkerDevice.IsPlaying && !NarrationAudio.IsPlaying && Dodge.IsPlaying &&
            Kill.IsPlaying && BeaconDevice.IsPlaying && Active(AudioLane.StoryStart) && Active(AudioLane.StoryEnd));
        EnemyRadarAudio.Silence();
        var stopped = Outputs[AudioLane.Radar];
        Check("Radar-Stop", "解锁只停雷达，已复用的三块缓冲随后十秒静音",
            !radar.IsPlaying && stopped.StopCalls == 1 && stopped.DisposeCalls == 1 &&
            Dodge.IsPlaying && SilentAfterStop(stopped));
        ClearAll();
        Check("Mix-Silence", "所有旧设备回调均无残音", PlayingCount == 0 &&
            Outputs.Values.All(d => d.StopCalls == 1 && d.DisposeCalls == 1 && SilentAfterStop(d)));

        foreach (var play in triggers.Values) play();
        var count = WaveOutEvent.Instances.Count;
        ResidentAudio.Stop();
        ResidentAudio.Stop();
        Check("Mix-Unload", "卸载每路只释放一次，迟到请求不再启动设备", PlayingCount == 0 &&
            Outputs.Values.All(d => d.StopCalls == 1 && d.DisposeCalls == 1 && SilentAfterStop(d)) &&
            !KillCueAudio.Submit(null) && !NarrationAudio.Submit(clip) && WaveOutEvent.Instances.Count == count);
    }

    static bool SilentAfterStop(WaveOutEvent player)
    {
        var blocks = Enumerable.Range(0, 3).Select(_ => new byte[1764 * 8]).ToArray();
        for (int i = 0; i < 250; i++)
        {
            var block = blocks[i % 3];
            Array.Fill(block, (byte)0xA5);
            if (player.ByteProvider!.Read(block, 0, block.Length) != 0 ||
                block.AsSpan().IndexOfAnyExcept((byte)0) >= 0) return false;
        }
        return true;
    }
}
