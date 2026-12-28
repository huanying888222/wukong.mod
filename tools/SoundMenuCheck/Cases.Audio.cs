using NAudio.Wave;
using static NAudio.Wave.SoundMenuAudioProbe;

namespace WkAccess.SoundMenuCheck;

internal static partial class Program
{

    static bool SameAudio(float[] a, float[] b) => a.Length >= 2000 && a.Length == b.Length && Same(a, b) && Rms(a) > 1e-6;

    static void AudioPlayback()
    {
        // 修后每一路的专用试听与实际入口，用相同方位/距离/音量取真实 PCM 对账。
        var w = NewWorld();
        bool scanSame = true; var scanRms = new List<double>();
        foreach (ScanKind kind in Enum.GetValues(typeof(ScanKind)))
        {
            if (!SpatialBeep.PlayScan(kind, 0, 0)) scanSame = false;
            float[] actual = Shared.ReadInterleaved(3000);
            SpatialBeep.PlayScanPreview(kind);
            var scanPv = Preview;
            float[] preview = scanPv.ReadInterleaved(3000);
            if (!SameAudio(actual, preview)) scanSame = false;
            scanRms.Add(Rms(preview));
        }
        Check("A01a", "三类扫描实际与试听在同一输入(正前/0米/音量100)逐样本一致；三路音色互不相同", scanSame && scanRms.Distinct().Count() == 3);
        Check("A01b", "三类扫描与试听各只保留最后一路", PlayingCount == 2 && Shared.IsPlaying && WaveOutEvent.Instances.Count == InitialDeviceCount + 6 && Preview.IsPlaying && Device.PlayCalls == 1);

        w = NewWorld();
        bool near = SpatialBeep.PlayRadar(0, 0);
        float[] nearActual = Shared.ReadInterleaved(2000);
        SpatialBeep.PlayNearPreview();
        var nearPv = Preview;
        Check("A02", "近距方位音实际 PlayRadar 与试听同音色/同增益（正前0米），逐样本一致", near && SameAudio(nearActual, nearPv.ReadInterleaved(2000)) && nearPv.IsPlaying && Device.PlayCalls == 1);

        w = NewWorld();
        SpatialBeep.PlaySampleDedicated(0, 0);
        float[] beaconActual = BeaconDevice.ReadInterleaved(3000);
        SpatialBeep.PlayBeaconPreview();
        var beaconPv = Preview;
        Check("A03", "导航声呐低沉的专用试听与实际 PlaySampleDedicated 逐样本一致", SameAudio(beaconActual, beaconPv.ReadInterleaved(3000)) && beaconPv.IsPlaying && Device.PlayCalls == 1);

        w = NewWorld();
        SpatialBeep.PlayDodge(0, 0);
        float[] dodgeActual = Dodge.ReadInterleaved(2500);
        SpatialBeep.PlayDodgePreview();
        var dodgePv = Preview;
        Check("A04", "攻击预警自然音色：试听复用 PlayDodge 的样本/压缩增益/音量；相同输入逐样本一致", SameAudio(dodgeActual, dodgePv.ReadInterleaved(2500)) && dodgePv.IsPlaying && Device.PlayCalls == 1);

        w = NewWorld();
        bool markerActualOk = SpatialBeep.PlayMarkerDedicated(0, 0);
        float[] markerActual = MarkerDevice.ReadInterleaved(3000);
        SpatialBeep.PlayMarkerPreview();
        var markerPv = Preview;
        Check("A05", "路标声呐试听使用同一个 lubiao 样本和 SpatialPingProvider 方向渲染/增益：实际正前0米逐样本一致", markerActualOk && SameAudio(markerActual, markerPv.ReadInterleaved(3000)) && markerPv.IsPlaying && Device.PlayCalls == 1);

        w = NewWorld();
        bool killActualOk = KillCueAudio.Submit(null);
        var kd = Device;
        Check("A06a", "击杀实际无方向提交成功，独立设备已启动且有1个实战声部", killActualOk && kd != null && kd.IsPlaying && KillCueAudio.ActiveVoiceCount == 1 && KillCueAudio.ActivePreviewVoiceCount == 0);
        float[] killActual = kd!.ReadInterleaved(4096);
        KillCueAudio.ClearVoices();
        bool killPreviewOk = KillCueAudio.PlayPreview();
        var kd2 = Device;
        float[] killPreview = kd2!.ReadInterleaved(4096);
        Check("A06b", "击杀试听与实战 Submit(null) 同用 death.wav 原始立体声/音量/混音器：逐样本一致且各自独立", killPreviewOk && !ReferenceEquals(kd, kd2) && kd.DisposeCalls == 1 && SameAudio(killActual, killPreview) && KillCueAudio.ActivePreviewVoiceCount == 1);

        // 单项开关只挡实战入口，主动试听不查开关。
        w = NewWorld();
        SettingsRegistry.SetBool(w.Def("audio.nav.scanEnemy"), false);
        bool enemyOffBlocked = !SpatialBeep.PlayScan(ScanKind.Enemy, 0, 0) && !Shared.IsPlaying;
        SpatialBeep.PlayScanPreview(ScanKind.Enemy);
        var pv = Preview;
        bool enemySavedOk = WkConfig.TryGetBool("audio.nav.scanEnemy", out bool enemySaved) && !enemySaved;
        Check("A07a", "关闭扫怪提示音：实战 PlayScan(Enemy) 直接 false 不占共享声道；主动试听仍响且不改回开关/音量", enemyOffBlocked && WaveOutEvent.Instances.Count == InitialDeviceCount + 1 && pv.IsPlaying && Device.PlayCalls == 1 && !SoundCueState.IsScanEnabled(ScanKind.Enemy) && !SettingsRegistry.ReadBool(w.Def("audio.nav.scanEnemy")) && enemySavedOk && SpatialBeep.ScanVolumeEnemy == 50);
        Check("A07b", "扫怪开关关闭不串到扫建筑/扫交互物：它们仍能实战发声", SpatialBeep.PlayScan(ScanKind.Building, 0, 0) && Shared.IsPlaying && SpatialBeep.PlayScan(ScanKind.Interact, 0, 0) && Shared.IsPlaying && SoundCueState.IsScanEnabled(ScanKind.Enemy) == false && SoundCueState.IsScanEnabled(ScanKind.Building) && SoundCueState.IsScanEnabled(ScanKind.Interact));

        w = NewWorld();
        SettingsRegistry.SetBool(w.Def("audio.nav.near"), false);
        bool nearOff = !SpatialBeep.PlayRadar(0, 0) && !Shared.IsPlaying;
        SpatialBeep.PlayNearPreview();
        pv = Preview;
        Check("A08", "关闭近距方位提示音：实战 PlayRadar false 不占声道；主动试听仍响且不改回开关", nearOff && WaveOutEvent.Instances.Count == InitialDeviceCount + 1 && pv.IsPlaying && !SoundCueState.NearEnabled && !SettingsRegistry.ReadBool(w.Def("audio.nav.near")));

        w = NewWorld();
        SettingsRegistry.SetBool(w.Def("audio.combat.kill"), false);
        bool killPreviewOff = KillCueAudio.PlayPreview();
        bool killSavedOk = WkConfig.TryGetBool("audio.combat.kill", out bool killSaved) && !killSaved;
        Check("A09a", "击杀关闭态主动试听：仍可形成独立声部，KillCueSettings 仍关且落盘 false", killPreviewOff && KillCueAudio.ActiveVoiceCount == 1 && KillCueAudio.ActivePreviewVoiceCount == 1 && !KillCueSettings.Enabled && !SettingsRegistry.ReadBool(w.Def("audio.combat.kill")) && killSavedOk);
        SettingsRegistry.SetBool(w.Def("audio.combat.kill"), true);
        Check("A09b", "把击杀重新开只为后续实战恢复资格，不重播/不清掉试听，也不伪造实战声部", KillCueSettings.Enabled && KillCueAudio.ActiveVoiceCount == 1 && KillCueAudio.ActivePreviewVoiceCount == 1 && KillCueAudio.Submit(null) && KillCueAudio.ActiveVoiceCount == 2 && KillCueAudio.ActivePreviewVoiceCount == 1);
        KillCueAudio.ClearPreviewVoices();
        Check("A09c", "ClearPreviewVoices 只摘试听：已恢复后的实战声部仍留1个", KillCueAudio.ActiveVoiceCount == 1 && KillCueAudio.ActivePreviewVoiceCount == 0);

        w = NewWorld();
        foreach (var key in new[] { "nav.scanVolEnemy", "battle.attackAlertVolume", "nav.beaconVolume", "nav.markerVolume", "audio.nav.nearVolume", "audio.combat.killVolume" })
            SettingsRegistry.SetInt(w.Def(key), 0);
        SpatialBeep.PlayScanPreview(ScanKind.Enemy); SpatialBeep.PlayDodgePreview(); SpatialBeep.PlayBeaconPreview(); SpatialBeep.PlayMarkerPreview(); SpatialBeep.PlayNearPreview();
        bool killZero = !KillCueAudio.PlayPreview();
        Check("A10a", "六路音量0：试听都不新建/占用设备，击杀零音量也不创建声部或设备", WaveOutEvent.Instances.Count == InitialDeviceCount && KillCueAudio.ActiveVoiceCount == 0 && killZero && !Kill.IsPlaying && !Preview.IsPlaying);
        Check("A10b", "音量0不改变原开关：导航/预警/击杀仍开；实际 PlayScan false、PlayRadar false", !SpatialBeep.PlayScan(ScanKind.Enemy, 0, 0) && !SpatialBeep.PlayRadar(0, 0) && NavigationBeacon.IsEnabled && AttackAlertMonitor.Enabled && KillCueSettings.Enabled && !Shared.IsPlaying);

        w = NewWorld();
        SettingsRegistry.SetInt(w.Def("nav.scanVolEnemy"), 50);
        SpatialBeep.PlayScanPreview(ScanKind.Enemy); pv = Preview;
        double r50 = Rms(pv.ReadInterleaved(4000));
        SettingsRegistry.SetInt(w.Def("nav.scanVolEnemy"), 100);
        SpatialBeep.PlayScanPreview(ScanKind.Enemy); pv = Preview;
        double r100 = Rms(pv.ReadInterleaved(4000));
        Check("A11a", "扫怪音量50%的试听幅度约为100%的一半（不是只读数值或固定音量）", r50 > 1e-6 && Math.Abs(r50 / r100 - 0.5) < 0.02);
        SpatialBeep.PlayNearPreview();
        double nearDefault = Rms(Preview.ReadInterleaved(2000));
        SettingsRegistry.SetInt(w.Def("audio.nav.nearVolume"), 100);
        SpatialBeep.PlayNearPreview();
        Check("A11c", "近距提示音默认50档幅度是满档的一半", nearDefault > 0 &&
            Math.Abs(nearDefault / Rms(Preview.ReadInterleaved(2000)) - .5) < .001);
        SettingsRegistry.SetInt(w.Def("battle.attackAlertVolume"), 100);
        SpatialBeep.PlayDodgePreview(); pv = Preview;
        double d100 = Rms(pv.ReadInterleaved(3000));
        SettingsRegistry.SetInt(w.Def("battle.attackAlertVolume"), 50);
        SpatialBeep.PlayDodgePreview(); pv = Preview;
        double d50 = Rms(pv.ReadInterleaved(3000));
        Check("A11b", "攻击预警音量50%与100%的试听比例约一半，且与扫怪音量互不影响", d50 > 1e-6 && Math.Abs(d50 / d100 - 0.5) < 0.02 && SpatialBeep.ScanVolumeEnemy == 100);

        w = NewWorld();
        SettingsRegistry.SetInt(w.Def("audio.combat.killVolume"), 100);
        Check("A12a", "击杀100%实际声部", KillCueAudio.Submit(null) && Kill.IsPlaying);
        double k100 = Rms(Device!.ReadInterleaved(4096));
        KillCueAudio.ClearVoices();
        SettingsRegistry.SetInt(w.Def("audio.combat.killVolume"), 50);
        bool k50ok = KillCueAudio.PlayPreview();
        double k50 = Rms(Device.ReadInterleaved(4096));
        Check("A12b", "击杀音量50%的声部幅度确为100%一半；同一个真实混合器读取，未用另一份样本", k50ok && k100 > 1e-6 && Math.Abs(k50 / k100 - 0.5) < 0.02);

        // 实战多声道同时响着时，逐类试听再收尾；不能停掉或改写任何实战 provider/声部。
        w = NewWorld();
        SpatialBeep.PlayDodge(0, 0);
        var sharedProvider = Dodge.SampleProvider;
        int sharedStops = Device.StopCalls;
        SpatialBeep.PlaySampleDedicated(0, 0);
        var beaconProvider = BeaconDevice.SampleProvider;
        int beaconStops = Device.StopCalls;
        bool mStarted = SpatialBeep.PlayMarkerDedicated(0, 0);
        var markerProvider = MarkerDevice.SampleProvider;
        int markerStops = Device.StopCalls;
        bool kStarted = KillCueAudio.Submit(null);
        var kdRunning = Device;
        Check("A13a", "背景：实战预警、信标、路标、独立击杀四个真实声道同时播放", Dodge.IsPlaying && BeaconDevice.IsPlaying && MarkerDevice.IsPlaying && mStarted && kStarted && kdRunning != null && kdRunning.IsPlaying && sharedProvider != null && beaconProvider != null && markerProvider != null && KillCueAudio.ActiveVoiceCount == 1);
        SpatialBeep.PlayScanPreview(ScanKind.Enemy); SpatialBeep.PlayScanPreview(ScanKind.Building); SpatialBeep.PlayNearPreview();
        SpatialBeep.PlayDodgePreview(); SpatialBeep.PlayBeaconPreview(); SpatialBeep.PlayMarkerPreview();
        KillCueAudio.PlayPreview();
        StoryCueMenu.Preview(StoryMenuCue.Start); StoryCueMenu.Preview(StoryMenuCue.End);
        Check("A13b", "逐类试听只写试听轨：实战预警、信标、路标未被Stop/换provider", Dodge.IsPlaying && ReferenceEquals(Dodge.SampleProvider, sharedProvider) && Outputs[AudioLane.Dodge].StopCalls == sharedStops && BeaconDevice.IsPlaying && ReferenceEquals(BeaconDevice.SampleProvider, beaconProvider) && Outputs[AudioLane.RouteSonar].StopCalls == beaconStops && MarkerDevice.IsPlaying && ReferenceEquals(MarkerDevice.SampleProvider, markerProvider) && Outputs[AudioLane.TargetSonar].StopCalls == markerStops);
        Check("A13c", "击杀实战声部与试听声部分开输出，总数2、预览数1", KillCueAudio.ActiveVoiceCount == 2 && KillCueAudio.ActivePreviewVoiceCount == 1 && kdRunning != null && !ReferenceEquals(Device, kdRunning) && kdRunning.IsPlaying && kdRunning.InitCalls == 1 && kdRunning.PlayCalls == 1);
        Check("A13d", "测试接收器收到剧情两次明确预览请求，没有另造剧情播放器", Story.PreviewCalls.SequenceEqual(new[] { StoryMenuCue.Start, StoryMenuCue.End }));
        SoundMenuPreview.Stop();
        Check("A13e", "统一收尾：试听轨停、击杀只摘预览(实战仍1)、剧情端口收到StopPreview；实战各轨及provider原样", !Preview.IsPlaying && !Device.IsPlaying && KillCueAudio.ActiveVoiceCount == 1 && KillCueAudio.ActivePreviewVoiceCount == 0 && Story.StopPreviewCalls == 1 && Dodge.IsPlaying && ReferenceEquals(Dodge.SampleProvider, sharedProvider) && BeaconDevice.IsPlaying && ReferenceEquals(BeaconDevice.SampleProvider, beaconProvider) && MarkerDevice.IsPlaying && ReferenceEquals(MarkerDevice.SampleProvider, markerProvider) && kdRunning!.IsPlaying);
        Check("A13f", "收尾不改任何开关/音量/配置：预警/信标/路标/击杀仍开，WkConfig 不存在被预听写入", NavigationBeacon.IsEnabled && WaypointSonar.Enabled && AttackAlertMonitor.Enabled && KillCueSettings.Enabled && !File.Exists(WkConfig.FilePath));
    }
}
