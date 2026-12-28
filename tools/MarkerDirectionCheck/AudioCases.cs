#if !BASELINE_AUDIO
using NAudio.Wave;
using Old = WkAccess.A11y.V186.SpatialBeep;
using WkAccess.A11y;
using WkAccess.BM.Navigation;

namespace MarkerDirectionCheck;

internal static class AudioCases
{
    const double MatchTolerance = 1e-12;
    const int FullFrames = 35280 + 512; // lubiao.wav mono 样本数 + 原单发尾部时长

    public static void RunAll()
    {
        Program.Case("A01", "初始化、72 组 HRIR 与各声音出口", InitializationAndExits);
        Program.Case("A02", "72个整数方位", () => CompareAngles(Enumerable.Range(0,72).Select(i => 5.0*i)));
        Program.Case("A03", "临界角、负角与跨圈", () => CompareAngles(Fractional));
        Program.Case("A04", "路标完整尾音", TailComplete);
        Program.Case("A05", "真实路标首声90°", () => CompareAngles(new[]{90.0}));
        Program.Case("A06", "真实路标首声22°", () => CompareAngles(new[]{22.0}));
        Program.Case("A07", "重复更新", () => Turn(90,90));
        Program.Case("A08", "相邻转向", () => Turn(90,95));
        Program.Case("A09", "跨零正向", () => Turn(355,5));
        Program.Case("A10", "跨零反向", () => Turn(5,355));
        Program.Case("A11", "静态距离和音量", StaticGainMatchesLegacy);
        Program.Case("A12", "播放中调音量", () => UpdateGain(true));
        Program.Case("A13", "播放中改距离", () => UpdateGain(false));
        foreach (var kind in Enum.GetValues<ScanKind>())
            Program.Case("Scan-" + kind, "三类扫描与 v1.8.6 实际入口对照", () => Scan(kind));
        Program.Case("A14", "音量 0 不占声道；越界夹取、满档恢复", ZeroVolumeDoesNotOccupy);
        Program.Case("A15", "停止、重开、旧对象迟到更新不影响新声", StopReopenOldCallback);
        Program.Case("A16", "切换目标：旧声立刻退出、新声首块无残留", TargetSwitchNoResidual);
        Program.Case("A17", "NaN/无穷/非法距离忽略，之后负角更新仍有效", InvalidInputsIgnored);
        Program.Case("A18", "重复初始化换组、失败回退与恢复", RepeatedInitRecovery);
        Program.Case("A19", "输出设备 Init/Play/Stop 部分失败与干净恢复", PartialOutputFailure);
        Program.Case("A20", "首块读取前更新", () => Turn(90,270,0));
        Program.Case("A21", "Read 音频路径无逐样本大数组分配", NoManagedAllocationInRead);
        Program.Case("A22", "文件头静音与首个可听输出区分", FirstAudibleAndHeader);
        Program.Case("A23", "播放途中重新初始化成功", () => ActiveReload(true));
        Program.Case("A24", "播放途中重新初始化失败", () => ActiveReload(false));
        Program.Case("A25", "主动关声时设备停止异常", FailedStop);
        Program.Case("A26", "非整块和非零偏移读完整波形", Fragmented);
        Program.Case("A27", "手柄待命、建筑、换图、交互物、退格与总开关", Switches);
        Program.Case("A28", "换目标、卸载、重启与旧事件", TargetEvents);
    }

    static (string, object?) ActiveReload(bool success)
    {
        AudioHarness.Reset();
        var first = AudioHarness.Play(90, 3);
        AudioHarness.ReadFrames(first, 128);
        var old = Prod.MarkerPlayer;
        try
        {
            bool ok = SpatialBeep.TryInit(success ? Program.DataDir : Path.Combine(Program.OutDir, "absent"));
            SpatialBeep.UpdateMarkerAzimuth(180, 3);
            Program.Require(ok == success && old.ActiveCount == 0 && Prod.CurrentVoice == null,
                "RELOAD_ACTIVE", $"初始化结果={ok}，旧设备活动数={old.ActiveCount}，旧声源仍可更新={Prod.CurrentVoice != null}");
            if (!ok) Program.Require(!SpatialBeep.PlayMarkerDedicated(90, 3), "RELOAD_BLOCK", "缺数据仍能播放");
        }
        finally
        {
            SpatialBeep.StopMarkerDedicated();
            if (!SpatialBeep.IsReady) Program.Require(SpatialBeep.TryInit(Program.DataDir), "RELOAD_RECOVER", "初始化未恢复");
        }
        var next = AudioHarness.Play(270, 3);
        var res = AudioHarness.ReadFrames(next, 256);
        Program.Require(AudioHarness.MaxAbsDiff(res, Expected(270)) < MatchTolerance,
            "RELOAD_LEFT", "重启后方向不符");
        return ("播放中重载撤下旧声，恢复后新声首块来自左侧", null);
    }

    static (string, object?) FailedStop()
    {
        AudioHarness.Reset();
        AudioHarness.Play(90,3);
        var player = Prod.MarkerPlayer;
        var device = ProbeOutput.Last;
        device.FailStop = true;
        SpatialBeep.StopMarkerDedicated();
        Program.Require(player.ActiveCount == 0 && Prod.CurrentVoice == null, "STOP_ACTIVE",
            $"关声后旧设备活动数={player.ActiveCount}");
        Program.Require(device.StopCalls == 1 && device.DisposeCalls == 1, "STOP_ISOLATED", "关路标应清空队列并释放");
        AudioHarness.Reset();
        AudioHarness.Play(270,3);
        Program.Require(Prod.MarkerPlayer.ActiveCount == 1 && device.DisposeCalls == 1, "STOP_RESTART", "设备未恢复");
        return ("关声失败时释放异常设备，随后可恢复", null);
    }

    static (string, object?) Fragmented()
    {
        AudioHarness.Reset();
        var expected = AudioHarness.ReadFrames(AudioHarness.Play(312.5,9),FullFrames);
        var actual = AudioHarness.Play(312.5,9);
        int[] sizes = {1,255,257,6615,31,512,127};
        int pos=0, i=0;
        while(pos < 2*FullFrames)
        {
            int count=2*sizes[i++%sizes.Length];
            var buf = Enumerable.Repeat(77f,count+10).ToArray();
            int n = actual.Read(buf, 6, count);
            Program.Require(n==Math.Min(count,expected.Length-pos) && n>0 &&
                buf.AsSpan(6,n).SequenceEqual(expected.AsSpan(pos,n)) &&
                buf.Take(6).All(x=>x==77f) && buf.Skip(6+n).All(x=>x==77f), "FRAGMENT", $"第{pos}个样本不一致或越界");
            pos+=n;
        }
        Program.Require(actual.Read(new float[2],0,2)==0, "FRAGMENT_END", "播放没有结束");
        return ($"非整块读取{i}次，{pos/2}帧逐样本一致，缓冲区两端未变", null);
    }

    static void InitWorld()
    {
        WaypointSonar.Stop();
        AudioHarness.Reset();
        World.Reset();
        World.MapId=1;
        TestClock.NowMs=1000000;
        WaypointSonar.SetEnabled(true);
    }
    static (string, object?) Switches()
    {
        InitWorld();
        try
        {
            WaypointSonar.HandleGamepadTap();
            WaypointSonar.Poll();
            Program.Require(!WaypointSonar.NeedsTick && Prod.MarkerPlayer.PlayCalls==0,"WAIT","无目标时发声");
            var building = new ScanTarget { Position=new FVector(0,300,9999) };
            World.AzimuthDeg=90;
            WaypointSonar.OnTargetSpoken(ScanKind.Building,building);
            WaypointSonar.Poll();
            var right=Prod.MarkerPlayer.MixActive(512);
            Program.Require(AudioHarness.MaxAbsDiff(right, Expected(90))<MatchTolerance,
                "BUILDING","建筑方向或水平距离有误");
            World.MapId=2;
            for(int i=0;i<30;++i){TestClock.NowMs+=33; WaypointSonar.Poll();}
            Program.Require(!WaypointSonar.NeedsTick,"MAP","换图仍跟踪");
            World.AzimuthDeg=270;
            var item=new ScanTarget { Actor=new AActor { Location=new FVector(0,-300,0) } };
            WaypointSonar.OnTargetSpoken(ScanKind.Interact,item);
            WaypointSonar.Poll();
            Program.Require(Prod.MarkerPlayer.ActiveCount==1 && AudioHarness.MaxAbsDiff(Prod.MarkerPlayer.MixActive(512),
                Expected(270))<MatchTolerance,"ITEM","换图重扫交互物方向有误");
            Program.Require(WaypointSonar.HandleBackspace() && !WaypointSonar.NeedsTick && Prod.MarkerPlayer.ActiveCount==0,
                "KEY_OFF","退格没有关声");
            EnvironmentScanner.LastSpokenKind=ScanKind.Building;
            EnvironmentScanner.LastSpokenBuilding=building;
            WaypointSonar.HandleGamepadTap();
            WaypointSonar.Poll();
            Program.Require(Prod.MarkerPlayer.ActiveCount==1,"PAD_ON","手柄未重开");
            WaypointSonar.SetEnabled(false);
            WaypointSonar.HandleGamepadTap();
            Program.Require(!WaypointSonar.HandleBackspace() && !WaypointSonar.NeedsTick && Prod.MarkerPlayer.ActiveCount==0,
                "MASTER","总开关未生效");
            return ("无目标待命，建筑右、交互左，换图清除，两个操作入口及总开关有效",null);
        }
        finally { WaypointSonar.Stop(); }
    }
    static (string, object?) TargetEvents()
    {
        InitWorld();
        try
        {
            var ea=new BUS_GSEventCollection();
            var eb=new BUS_GSEventCollection();
            var a=new AActor { Events=ea };
            var b=new AActor { Events=eb };
            WaypointSonar.HandleBackspace();
            WaypointSonar.OnTargetSpoken(ScanKind.Enemy,new ScanTarget { Actor=a });
            WaypointSonar.Poll();
            Prod.MarkerPlayer.Observe();
            var dead=ea.CaptureDeath();
            WaypointSonar.OnTargetSpoken(ScanKind.Interact,new ScanTarget { Actor=b });
            var finish=eb.CaptureFinish();
            Program.Require(dead!=null && finish!=null && ea.CaptureDeath()==null,"EVENT_SWAP","未退订旧目标或未挂新目标");
            dead!(a,0,0,false,0,0,false,0);
            WaypointSonar.Poll();
            Program.Require(WaypointSonar.NeedsTick && Prod.MarkerPlayer.PlayCalls==2,"OLD_DEATH","旧死亡事件清掉新目标");
            finish!(b);
            TestClock.NowMs+=2000;
            WaypointSonar.Poll();
            Program.Require(!WaypointSonar.NeedsTick && eb.CaptureFinish()==null && Prod.MarkerPlayer.PlayCalls==2,"FINISH","交互结束后仍发令或未退订");
            WaypointSonar.Stop();
            WaypointSonar.SetEnabled(true);
            WaypointSonar.HandleGamepadTap();
            WaypointSonar.OnTargetSpoken(ScanKind.Enemy,new ScanTarget { Actor=a });
            finish(b);
            WaypointSonar.Poll();
            Program.Require(WaypointSonar.NeedsTick && Prod.MarkerPlayer.PlayCalls==3,"OLD_FINISH","旧交互事件误清新敌人");
            WaypointSonar.Stop();
            Program.Require(ea.CaptureDeath()==null && Prod.MarkerPlayer.ActiveCount==0,"STOP_EVENTS","卸载残留");
            return ("换目标和重启后旧对象通知不影响新对象，当前交互完成退订并停止后续发令",null);
        }
        finally { WaypointSonar.Stop(); }
    }

    static (string, object?) InitializationAndExits()
    {
        AudioHarness.Reset();
        var hrirs = Prod.Hrirs;
        Program.Require(SpatialBeep.IsReady, "READY_HRIRS", "SpatialBeep.IsReady=false");
        Program.Require(hrirs.Length == 72, "READY_72_DIRECTIONS", "方向数=" + hrirs.Length);
        Program.Require(hrirs.All(x => x.Length == 2 && x[0].Length == 512 && x[1].Length == 512),
            "READY_HRIR_LENGTHS", "HRIR 不是 72×2×512");
        var sample = Prod.MarkerSample;
        int first = Array.FindIndex(sample, x => x != 0f);
        double peak = sample.Max(x => Math.Abs((double)x));
        Program.Require(sample.Length == 35280, "REAL_LUBIAO_LENGTH", "样本长度=" + sample.Length);
        Program.Require(Math.Abs(first - 67) <= 0, "REAL_LUBIAO_HEADER", "首个非零=" + first);
        Program.Require(Math.Abs(peak - 0.4175415) < 1e-5, "REAL_LUBIAO_PEAK", "峰值=" + peak);

        var voice = AudioHarness.Play(90, 3);
        var player = Prod.MarkerPlayer;
        Program.Require(player.ActiveCount == 1 && ReferenceEquals(player.Provider, voice),
            "MARKER_DEVICE_VOICE", $"active={player.ActiveCount}");
        Program.Require(voice.WaveFormat.SampleRate == 44100 && voice.WaveFormat.Channels == 2,
            "MARKER_FORMAT", voice.WaveFormat.ToString());
        Program.Require(voice.GetType().Name == "SpatialPingProvider", "MARKER_DEDICATED_TYPE", voice.GetType().Name);

        // 路线导航信标、三类扫描/近距叮、攻击预警出口仍由原 SpatialPingProvider 承担。
        SpatialBeep.StopMarkerDedicated();
        SpatialBeep.PlaySampleDedicated(90, 10);
        Program.Require(Prod.BeaconPlayer.Provider is SpatialPingProvider, "ROUTE_STILL_LEGACY_PROVIDER",
            "beacon=" + Prod.BeaconPlayer.Provider?.GetType().Name);
        bool scan = SpatialBeep.PlayScan(ScanKind.Enemy, 90, 10);
        Program.Require(scan && Prod.SharedPlayer.Provider is SpatialPingProvider, "SCAN_STILL_LEGACY_PROVIDER",
            "scan=" + Prod.SharedPlayer.Provider?.GetType().Name);
        SpatialBeep.PlayDodge(90, 10);
        Program.Require(ResidentAudio.Output!.Source(AudioLane.Dodge) is SpatialPingProvider && Prod.SharedPlayer.Provider is SpatialPingProvider, "DODGE_STILL_LEGACY_PROVIDER",
            "dodge=" + Prod.SharedPlayer.Provider?.GetType().Name);
        SpatialBeep.StopDedicated();
        SpatialBeep.Stop();
        SpatialBeep.StopMarkerDedicated();
        return ("72×2×512 HRIR；lubiao 单声道35280点、峰值0.4175415、文件头67帧零；路标/路线/共享三出口归属正确",
            new
            {
                hrirs = hrirs.Length,
                taps = hrirs[0][0].Length,
                lubiaoSamples = sample.Length,
                sourceFirstNonzero = first,
                samplePeak = peak,
                markerType = voice.GetType().Name,
            });
    }

    // 两个版本分别从自己的入口创建声音。参照端来自哈希锁定的 v1.8.6，只有命名空间不同。
    internal static ISampleProvider OldSource(string name) =>
        (ISampleProvider)typeof(Old).GetField(name, System.Reflection.BindingFlags.Static |
            System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;

    internal static ISampleProvider OldMarker(double az, double dist, int volume = 100)
    {
        Old.SetMarkerVolume(volume);
        Program.Require(Old.PlayMarkerDedicated(az, dist), "BASELINE_START", "旧路标无法起声");
        return OldSource("_markerProvider");
    }

    static float[] Expected(double az, int frames = 256) =>
        AudioHarness.ReadFrames(OldMarker(az, 3), frames);

    static void EqualAudio(ISampleProvider current, ISampleProvider old, int frames, string token)
    {
        var a = AudioHarness.ReadFrames(current, frames);
        var b = AudioHarness.ReadFrames(old, frames);
        Program.Require(a.Length == 2 * frames && a.AsSpan().SequenceEqual(b), token,
            $"与 v1.8.6 输出不同，期望{frames}帧，实得{a.Length/2}帧");
    }

    static (string, object?) CompareAngles(IEnumerable<double> angles)
    {
        AudioHarness.Reset();
        int count = 0;
        foreach (double angle in angles)
        {
            var current = AudioHarness.Play(angle, 3);
            var got = Prod.MarkerPlayer.MixActive(2048);
            var expected = Expected(angle, 1024);
            Program.Require(got.AsSpan().SequenceEqual(expected) && AudioHarness.Peak(got) > 0,
                "DIRECTION_MATCH", $"路标角度{angle}与旧版不同");
            count++;
        }
        return ($"{count}个方向的前1024帧左右耳输出与旧版一致", null);
    }

    static (string, object?) TailComplete()
    {
        AudioHarness.Reset();
        var voice = AudioHarness.Play(270, 3);
        EqualAudio(voice, OldMarker(270, 3), FullFrames, "TAIL_COMPLETE");
        Program.Require(voice.Read(new float[10], 0, 10) == 0, "TAIL_COMPLETE", "尾音超长");
        return ("单发35792帧与旧版一致，读完后结束", null);
    }

    static (string, object?) Turn(double start, double end, int firstFrames = 1700)
    {
        AudioHarness.Reset();
        var current = AudioHarness.Play(start, 3);
        var old = OldMarker(start, 3);
        EqualAudio(current, old, firstFrames, "START_MATCH");
        SpatialBeep.UpdateMarkerAzimuth(end, 3);
        Old.UpdateMarkerAzimuth(end, 3);
        EqualAudio(current, old, 1600, "TURN_MATCH");
        return ($"{start}°转至{end}°，与旧版一致", null);
    }

    static (string, object?) StaticGainMatchesLegacy()
    {
        AudioHarness.Reset();
        foreach (double dist in new[] {0, 3, 8, 12, 60, 500})
        foreach (int vol in new[] {20, 65, 100})
            EqualAudio(AudioHarness.Play(90, dist, vol), OldMarker(90, dist, vol), 1024, "GAIN_MATCH");
        return ("6种距离、3档音量逐样本对照", null);
    }

    static (string, object?) UpdateGain(bool changeVolume)
    {
        AudioHarness.Reset();
        var current = AudioHarness.Play(90, 3);
        var old = OldMarker(90, 3);
        foreach (int step in new[] {100, 50, 0, 100})
        {
            int vol = changeVolume ? step : 100;
            double dist = changeVolume ? 3 : step / 4.0;
            SpatialBeep.SetMarkerVolume(vol);
            Old.SetMarkerVolume(vol);
            SpatialBeep.UpdateMarkerAzimuth(90, dist);
            Old.UpdateMarkerAzimuth(90, dist);
            EqualAudio(current, old, 1024, "UPDATE_GAIN");
        }
        return ("播放中改变增益，与旧版逐样本一致", null);
    }

    static (string, object?) Scan(ScanKind kind)
    {
        AudioHarness.Reset();
        var beforeKind = (WkAccess.A11y.V186.ScanKind)(int)kind;
        int comparisons = 0;
        try
        {
            foreach (int vol in new[] {65, 100})
            {
                SpatialBeep.SetScanVolume(kind, vol);
                Old.SetScanVolume(beforeKind, vol);
                foreach (double angle in Enumerable.Range(0,72).Select(i => 5.0*i).Concat(Fractional))
                {
                    double dist = comparisons % 3 == 0 ? 3 : comparisons % 3 == 1 ? 12 : 50;
                    Program.Require(SpatialBeep.PlayScan(kind, angle, dist) && Old.PlayScan(beforeKind, angle, dist),
                        "SCAN_START", $"无法开始{kind}扫描");
                    var old = OldSource("_provider");
                    var bus = ResidentAudio.Output!;
                    var raw = bus.Source(AudioLane.Scan)!;
                    var got = AudioHarness.ReadFrames(raw, 1024);
                    var expected = AudioHarness.ReadFrames(old, 1024);
                    Program.Require(got.AsSpan().SequenceEqual(expected) && AudioHarness.Peak(got) > 0,
                        "SCAN_MATCH", $"{kind} {angle}° {dist}米 音量{vol} 与旧版不同");
                    SpatialBeep.UpdateAzimuth(angle + 105, dist);
                    Old.UpdateAzimuth(angle + 105, dist);
                    EqualAudio(raw, old, 768, "SCAN_TURN");
                    // 最终输出按独立通道限幅。上面先逐样本确认限幅前的原始声源。
                    SpatialBeep.PlayScan(kind, angle, dist);
                    var mixed = Prod.SharedPlayer.MixActive(2048);
                    for (int i = 0; i < expected.Length; i++)
                        expected[i] = Math.Clamp(expected[i], -1f, 1f);
                    Program.Require(mixed.AsSpan().SequenceEqual(expected), "SCAN_OUTPUT", $"输出错误 {kind} {angle}°");
                    comparisons++;
                }
            }
            SpatialBeep.PlayScan(kind, 90, 3);
            Old.PlayScan(beforeKind, 90, 3);
            var reference = AudioHarness.ReadFrames(OldSource("_provider"), 44100);
            var full = Prod.SharedPlayer.MixActive(88200);
            for (int i = 0; i < reference.Length; i++) reference[i] = Math.Clamp(reference[i], -1f, 1f);
            Program.Require(reference.Length > 0 && full.AsSpan(0, reference.Length).SequenceEqual(reference) &&
                full.Skip(reference.Length).All(v => v == 0) && ResidentAudio.Output!.Source(AudioLane.Scan) == null,
                "SCAN_TAIL", "单发结束或静音异常");
            return ($"{comparisons}组起声和转向，完整尾音及结束静音通过", null);
        }
        finally
        {
            SpatialBeep.Stop();
            SpatialBeep.SetScanVolume(kind, 100);
            Old.SetScanVolume(beforeKind, 100);
        }
    }

    static readonly double[] Fractional = { -90, -2.5, 1, 2.5, 22, 22.5, 37.5, 90.25, 179, 181, 359, 360, 721 };

    static (string, object?) ZeroVolumeDoesNotOccupy()
    {
        AudioHarness.Reset();
        var marker = Prod.MarkerPlayer;
        SpatialBeep.SetMarkerVolume(0);
        bool atZero = SpatialBeep.PlayMarkerDedicated(90, 3);
        Program.Require(!atZero && marker.PlayCalls == 0 && marker.ActiveCount == 0,
            "ZERO_VOLUME_NO_CHANNEL", $"零音量 Play返回{atZero}, PlayCalls={marker.PlayCalls}, Active={marker.ActiveCount}");
        SpatialBeep.SetMarkerVolume(-25);
        bool negative = SpatialBeep.PlayMarkerDedicated(90, 3);
        Program.Require(!negative && marker.PlayCalls == 0, "VOLUME_NEGATIVE_CLAMP_ZERO",
            $"负档 Play返回{negative}, PlayCalls={marker.PlayCalls}");
        SpatialBeep.SetMarkerVolume(250);
        var voice = AudioHarness.Play(90, 3);
        var got = AudioHarness.ReadFrames(voice, 256);
        Program.Require(marker.PlayCalls == 1 && AudioHarness.Peak(got) > 0.01, "VOLUME_OVER_CLAMP_FULL",
            $"高档后 PlayCalls={marker.PlayCalls}, Peak={AudioHarness.Peak(got):G6}");
        return ($"音量0/负数：Play=false、不占播放器（PlayCalls=0）；250夹到满档后正常起声，首块峰值{AudioHarness.Peak(got):G4}",
            new { atZero, negative, coercedPeak = AudioHarness.Peak(got), playCalls = marker.PlayCalls });
    }

    static (string, object?) StopReopenOldCallback()
    {
        AudioHarness.Reset();
        var first = AudioHarness.Play(90, 3);
        AudioHarness.ReadFrames(first, 256);
        var marker = Prod.MarkerPlayer;
        int playBefore = marker.PlayCalls;
        SpatialBeep.StopMarkerDedicated();
        Program.Require(marker.ActiveCount == 0 && !marker.IsPlaying, "STOP_SILENCES_DEVICE",
            $"停止后 Active={marker.ActiveCount}");
        Program.Require(Prod.CurrentVoice == null, "STOP_CLEARS_UPDATE_TARGET", "停止后 _markerProvider 仍非空");
        SpatialBeep.UpdateMarkerAzimuth(180, 3);
        Program.Require(marker.PlayCalls == playBefore && marker.ActiveCount == 0, "STOP_LATE_UPDATE_SILENT",
            $"停止后更新导致 PlayCalls={marker.PlayCalls}, Active={marker.ActiveCount}");

        var second = AudioHarness.Play(270, 3);
        Program.Require(!ReferenceEquals(first, second) && ReferenceEquals(marker.Provider, second),
            "REOPEN_FRESH_VOICE", "重开未创建独立新 voice");
        var control = OldMarker(270, 3);
        EqualAudio(second, control, 256, "REOPEN_FIRST_BLOCK_NEW_TARGET");
        first.SetTarget(180, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
        EqualAudio(second, control, 1024, "OLD_OBJECT_CANNOT_RETARGET_NEW");
        return ("停止清理、重开及旧对象迟到更新通过", null);
    }

    static (string, object?) TargetSwitchNoResidual()
    {
        AudioHarness.Reset();
        var old = AudioHarness.Play(90, 3);
        AudioHarness.ReadFrames(old, 128);
        var current = AudioHarness.Play(270, 3);
        var marker = Prod.MarkerPlayer;
        Program.Require(marker.PlayCalls == 2 && ReferenceEquals(marker.Provider, current) && marker.ActiveCount == 1
                        && ReferenceEquals(Prod.CurrentVoice, current),
            "SWITCH_NO_RESIDUAL", $"切换后应只有一个活动voice：PlayCalls={marker.PlayCalls}, Provider={marker.Provider?.GetType().Name}, ActiveCount={marker.ActiveCount}");
        var mixed = marker.MixActive(512);
        var reference270 = Expected(270);
        var reference90 = Expected(90);
        double toNew = AudioHarness.MaxAbsDiff(mixed, reference270);
        double toOld = AudioHarness.MaxAbsDiff(mixed, reference90);
        Program.Require(toNew < MatchTolerance, "SWITCH_NO_RESIDUAL",
            $"切到270°后的实际活动输出对270°误差{toNew:E3}，对旧90°误差{toOld:E3}");
        Program.Require(toOld > 0.01, "SWITCH_OLD_ACTUALLY_GONE", $"活动输出仍像旧90°（误差{toOld:E3}）");
        return ($"90°播到128帧后切270°：PlayCalls=2、仅1个活动voice；设备活动输出对270°误差{toNew:E3}，无旧声残留（对旧90°差{toOld:E3}）",
            new { playCalls = marker.PlayCalls, activeVoices = marker.ActiveCount, errorToNew = toNew, errorToOld = toOld });
    }

    static (string, object?) InvalidInputsIgnored()
    {
        AudioHarness.Reset();
        var current = AudioHarness.Play(90, 3);
        var old = OldMarker(90, 3);
        foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Program.Require(!SpatialBeep.PlayMarkerDedicated(bad, 3) && !SpatialBeep.PlayMarkerDedicated(90, bad),
                "INVALID_START", "无效方位或距离不应播放");
            SpatialBeep.UpdateMarkerAzimuth(bad,3);
            SpatialBeep.UpdateMarkerAzimuth(90,bad);
            EqualAudio(current, old, 512, "INVALID_UPDATE");
        }
        return Turn(90,-90);
    }

    static (string, object?) RepeatedInitRecovery()
    {
        var hrirs = Prod.Hrirs;
        ActiveReload(true);
        Program.Require(!ReferenceEquals(hrirs,Prod.Hrirs), "NEW_HRIRS", "重载后仍使用旧方向数据");
        return ActiveReload(false);
    }

    static (string, object?) PartialOutputFailure()
    {
        AudioHarness.Reset();
        var initial = AudioHarness.Play(90, 3);
        AudioHarness.ReadFrames(initial, 256);
        var marker = Prod.MarkerPlayer;

        foreach (bool init in new[] { true, false })
        {
            var failed = new ProbeOutput { FailInit = init, FailPlay = !init };
            ProbeOutput.Last.Pause();
            ResidentAudio.Start(_ => failed);
            Program.Require(!SpatialBeep.PlayMarkerDedicated(270, 3) && marker.ActiveCount == 0 &&
                Prod.CurrentVoice == null && failed.DisposeCalls == 1, "PARTIAL_FAILURE_CLEAN", "WaveOut失败后仍有声部");
            failed.FailInit = failed.FailPlay = false;
            MonotonicClock.Now += 1999;
            Program.Require(!SpatialBeep.PlayMarkerDedicated(270, 3), "PARTIAL_FAILURE_CLEAN", "过早重试");
            MonotonicClock.Now++;
            var restored = AudioHarness.Play(270, 3);
            Program.Require(AudioHarness.MaxAbsDiff(AudioHarness.ReadFrames(restored, 256),
                Expected(270)) < MatchTolerance,
                "PARTIAL_FAILURE_CLEAN", "恢复后的方位错误");
            failed.FailStop = true;
            failed.Pause();
            AudioHarness.Play(90, 3);
            Program.Require(failed.DisposeCalls == 2 && marker.ActiveCount == 1, "PARTIAL_FAILURE_CLEAN", "断线未释放");
        }
        return ("模拟初始化、播放、停止异常，验证独立输出、退避与恢复", null);
    }

    static (string, object?) NoManagedAllocationInRead()
    {
        AudioHarness.Reset();
        var voice = AudioHarness.Play(90, 3);
        var buffer = new float[512];
        for (int i = 0; i < 4; i++) voice.Read(buffer, 0, 512);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) voice.Read(buffer, 0, 512);
        long after = GC.GetAllocatedBytesForCurrentThread();
        long delta = after - before;
        Program.Require(delta <= 1024, "READ_ZERO_ALLOC", $"100次Read期间托管分配{delta} bytes");
        return ($"预热后连续100次Read（25600帧，约0.58秒音频）线程分配{delta} bytes；无逐采样大数组分配",
            new { reads = 100, frames = 25600, allocatedBytes = delta });
    }

    static (string, object?) FirstAudibleAndHeader()
    {
        AudioHarness.Reset();
        var got = AudioHarness.ReadFrames(AudioHarness.Play(90, 3), 256);
        int first = AudioHarness.FirstFrameAbove(got, 1e-6);
        Program.Require(first >= 67 && first == AudioHarness.FirstFrameAbove(Expected(90), 1e-6),
            "FIRST_AUDIBLE_HEADER", $"首帧{first}");
        return ($"路标首帧{first}与旧版一致", null);
    }
}
#endif
