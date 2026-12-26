using NAudio.Wave;
using WkAccess.A11y;
using WkAccess.BM.Navigation;

namespace MarkerDirectionCheck;

internal static class AudioCases
{
    // FFT 浮点乘加与测试侧直接时域卷积的累计舍入不同；最坏实测约 1.8e-4（约 -67 dBFS 量级）。
    // 该容差只用于数值比较，方向/音量语义仍由离散能量、ILD 及更新前后判据单独断言。
    const double FftTolerance = 3e-4;
    const int FullFrames = 35280 + 512; // lubiao.wav mono 样本数 + 原单发尾部时长

    public static void RunAll()
    {
        Program.Case("A01", "初始化、72 组 HRIR 与各声音出口", InitializationAndExits);
        Program.Case("A02", "72 个整数方位脉冲与左右耳排列", IntegerDirections);
        Program.Case("A03", "相邻 5° 连续插值、负角与 360° 归一", FractionalDirections);
        Program.Case("A04", "脉冲尾部完整 flush 与结束契约", TailComplete);
        Program.Case("A05", "真实 lubiao.wav 首块直达 90°（对照旧版固定前端）", FirstBlockRealLubiao);
        Program.Case("A06", "真实样本首块 22° 非整角插值", FirstBlockFractional);
        Program.Case("A07", "同角重复更新不重启、不改变已渲染状态", SameAngleNoRestart);
        Program.Case("A08", "90°→95° 相邻方向逐块平滑转向", SmoothAdjacentTurn);
        Program.Case("A09", "359°→1° 跨零走正向短弧", CrossZeroForward);
        Program.Case("A10", "1°→359° 跨零走反向短弧", CrossZeroReverse);
        Program.Case("A11", "静态距离/设置音量与原距离曲线逐样本对照", StaticGainMatchesLegacy);
        Program.Case("A12", "播放中调音量：保留增益、0 静音并可恢复", VolumeUpdateMidPlayback);
        Program.Case("A13", "播放中改距离：更新增益且不累计衰减", DistanceUpdateGain);
        Program.Case("A14", "音量 0 不占声道；越界夹取、满档恢复", ZeroVolumeDoesNotOccupy);
        Program.Case("A15", "停止、重开、旧对象迟到更新不影响新声", StopReopenOldCallback);
        Program.Case("A16", "切换目标：旧声立刻退出、新声首块无残留", TargetSwitchNoResidual);
        Program.Case("A17", "NaN/无穷/非法距离忽略，之后负角更新仍有效", InvalidInputsIgnored);
        Program.Case("A18", "重复初始化换组、失败回退与恢复", RepeatedInitRecovery);
        Program.Case("A19", "输出设备 Init/Play/Stop 部分失败与干净恢复", PartialOutputFailure);
        Program.Case("A20", "首块读出前更新：首个非静音块直接是最新目标", UpdateBeforeFirstRead);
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
        Program.Require(AudioHarness.MaxAbsDiff(res, AudioHarness.DirectConvolve(Prod.MarkerSample,270,3,1,256)) < FftTolerance,
            "RELOAD_LEFT", "重启后方向不符");
        return ("播放中重载撤下旧声，恢复后新声首块来自左侧", null);
    }

    static (string, object?) FailedStop()
    {
        AudioHarness.Reset();
        AudioHarness.Play(90,3);
        var player = Prod.MarkerPlayer;
        player.FailNextStop = 1;
        SpatialBeep.StopMarkerDedicated();
        Program.Require(player.ActiveCount == 0 && Prod.CurrentVoice == null, "STOP_ACTIVE",
            $"关声后旧设备活动数={player.ActiveCount}");
        AudioHarness.Play(270,3);
        Program.Require(Prod.MarkerPlayer.ActiveCount == 1 && player.ActiveCount == 0, "STOP_RESTART", "设备未恢复");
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
            Program.Require(AudioHarness.MaxAbsDiff(right, AudioHarness.DirectConvolve(Prod.MarkerSample,90,3,1,256))<FftTolerance,
                "BUILDING","建筑方向或水平距离有误");
            World.MapId=2;
            for(int i=0;i<30;++i){TestClock.NowMs+=33; WaypointSonar.Poll();}
            Program.Require(!WaypointSonar.NeedsTick,"MAP","换图仍跟踪");
            World.AzimuthDeg=270;
            var item=new ScanTarget { Actor=new AActor { Location=new FVector(0,-300,0) } };
            WaypointSonar.OnTargetSpoken(ScanKind.Interact,item);
            WaypointSonar.Poll();
            Program.Require(Prod.MarkerPlayer.ActiveCount==1 && AudioHarness.MaxAbsDiff(Prod.MarkerPlayer.MixActive(512),
                AudioHarness.DirectConvolve(Prod.MarkerSample,270,3,1,256))<FftTolerance,"ITEM","换图重扫交互物方向有误");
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
        Program.Require(voice.GetType().Name == "MarkerDirectionVoice", "MARKER_DEDICATED_TYPE", voice.GetType().Name);

        // 路线导航信标、三类扫描/近距叮、攻击预警出口仍由原 SpatialPingProvider 承担。
        SpatialBeep.StopMarkerDedicated();
        SpatialBeep.PlaySampleDedicated(90, 10);
        Program.Require(Prod.BeaconPlayer.Provider is SpatialPingProvider, "ROUTE_STILL_LEGACY_PROVIDER",
            "beacon=" + Prod.BeaconPlayer.Provider?.GetType().Name);
        bool scan = SpatialBeep.PlayScan(ScanKind.Enemy, 90, 10);
        Program.Require(scan && Prod.SharedPlayer.Provider is SpatialPingProvider, "SCAN_STILL_LEGACY_PROVIDER",
            "scan=" + Prod.SharedPlayer.Provider?.GetType().Name);
        SpatialBeep.PlayDodge(90, 10);
        Program.Require(Prod.SharedPlayer.Provider is SpatialPingProvider, "DODGE_STILL_LEGACY_PROVIDER",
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

    static float[] Pulse(int length, int at, float amplitude = 1f)
    {
        var result = new float[length];
        result[at] = amplitude;
        return result;
    }

    static double MaxErrorAgainstImpulseResponse(float[] got, double azimuth, int sampleLength, int impulseAt, double gain)
    {
        var h = AudioHarness.InterpolatedHrir(azimuth);
        int frames = sampleLength + 512;
        double max = 0;
        for (int n = 0; n < frames; n++)
        {
            int k = n - impulseAt;
            float el = k >= 0 && k < 512 ? (float)(h[0][k] * gain) : 0f;
            float er = k >= 0 && k < 512 ? (float)(h[1][k] * gain) : 0f;
            max = Math.Max(max, Math.Abs(got[n * 2] - el));
            max = Math.Max(max, Math.Abs(got[n * 2 + 1] - er));
        }
        return max;
    }

    static (string, object?) IntegerDirections()
    {
        AudioHarness.Reset();
        var bank = new MarkerDirectionBank(Prod.Hrirs);
        var pulse = Pulse(256, 100);
        double maxError = 0;
        double gain = AudioHarness.Gain(3, 1);
        double ild90 = 0, ild270 = 0;
        for (int i = 0; i < 72; i++)
        {
            var voice = new MarkerDirectionVoice(bank, pulse, i * 5.0, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
            var got = AudioHarness.ReadFrames(voice, 256 + 512);
            Program.Require(got.Length == (256 + 512) * 2, "INTEGER_OUTPUT_LENGTH", $"dir={i * 5} gotFrames={got.Length / 2}");
            double err = MaxErrorAgainstImpulseResponse(got, i * 5.0, 256, 100, gain);
            if (err > maxError) maxError = err;
            if (i == 18 || i == 54)
            {
                var (l, r) = AudioHarness.EarEnergy(got, 0, 256);
                double ild = 10 * Math.Log10(r / l);
                if (i == 18) ild90 = ild; else ild270 = ild;
            }
        }
        Program.Require(ild90 > 6.0, "RIGHT_DIRECTION_RIGHT_EAR", $"90° ILD={ild90:F2} dB（右耳应明显更响）");
        Program.Require(ild270 < -6.0, "LEFT_DIRECTION_LEFT_EAR", $"270° ILD={ild270:F2} dB（左耳应明显更响）");
        Program.Require(maxError < FftTolerance, "INTEGER_HRIR_MATCH",
            $"72方向各512抽头与直接查表最大误差={maxError:E3}");
        return ($"72/72整数方位各512抽头对照最大误差 {maxError:E3}；90° ILD {ild90:F2} dB、270° ILD {ild270:F2} dB",
            new { directions = 72, maxError, ild90Db = ild90, ild270Db = ild270, impulseGain = gain });
    }

    static (string, object?) FractionalDirections()
    {
        AudioHarness.Reset();
        var bank = new MarkerDirectionBank(Prod.Hrirs);
        var pulse = Pulse(256, 100);
        double gain = AudioHarness.Gain(3, 1);
        double[] angles = { 22.0, 37.5, 123.4, -10.0, 359.0, 361.0, 721.25, -0.5 };
        double maxError = 0;
        foreach (double angle in angles)
        {
            var voice = new MarkerDirectionVoice(bank, pulse, angle, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
            var got = AudioHarness.ReadFrames(voice, 256 + 512);
            double err = MaxErrorAgainstImpulseResponse(got, angle, 256, 100, gain);
            if (err > maxError) maxError = err;
            Program.Require(err < FftTolerance, "FRACTION_INTERPOLATION",
                $"角度{angle}：连续插值对照误差{err:E3}，预期<{FftTolerance:E1}");
        }

        // 22° 在 20°/25° 之间，必须真正是 0.4 插值，而不是取整到任一端。
        var at22 = new MarkerDirectionVoice(bank, pulse, 22, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
        var got22 = AudioHarness.ReadFrames(at22, 768);
        double errInterpolated = MaxErrorAgainstImpulseResponse(got22, 22, 256, 100, gain);
        double err20 = MaxErrorAgainstImpulseResponse(got22, 20, 256, 100, gain);
        double err25 = MaxErrorAgainstImpulseResponse(got22, 25, 256, 100, gain);
        double roundedError = Math.Min(err20, err25);
        Program.Require(errInterpolated < FftTolerance && roundedError > 50 * Math.Max(errInterpolated, 1e-7),
            "NOT_ROUNDED_TO_NODE",
            $"22°：插值误差{errInterpolated:E3}；到20°={err20:E3}、到25°={err25:E3}");
        return ($"8个非整角/负角/绕圈角度均匹配连续插值，最大误差 {maxError:E3}；22°到最近节点误差 {roundedError:E3} 远大于插值误差",
            new { angles, maxError, at22InterpolatedError = errInterpolated, at22ErrorRounded20 = err20, at22ErrorRounded25 = err25 });
    }

    static (string, object?) TailComplete()
    {
        AudioHarness.Reset();
        var bank = new MarkerDirectionBank(Prod.Hrirs);
        var pulse = Pulse(64, 0);
        double gain = AudioHarness.Gain(3, 1);
        var voice = new MarkerDirectionVoice(bank, pulse, 0, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
        int total = 64 + 512;
        var got = AudioHarness.ReadFrames(voice, total);
        Program.Require(got.Length == total * 2, "TAIL_COMPLETE",
            $"期望{total}帧，实际{got.Length / 2}帧");
        double maxError = MaxErrorAgainstImpulseResponse(got, 0, 64, 0, gain);
        Program.Require(maxError < FftTolerance, "TAIL_COMPLETE", $"滤波器512抽头尾部误差{maxError:E3}");
        int nonzeroTail = 0;
        double tailPeak = 0;
        for (int n = 64; n < total; n++)
        {
            double p = Math.Max(Math.Abs(got[n * 2]), Math.Abs(got[n * 2 + 1]));
            if (p > 1e-7) nonzeroTail++;
            if (p > tailPeak) tailPeak = p;
        }
        Program.Require(nonzeroTail > 100, "TAIL_CONTENT_PRESENT", $"样本结束后尾段非零帧={nonzeroTail}");
        int after = voice.Read(new float[512], 0, 512);
        Program.Require(after == 0, "READ_END_CONTRACT", "尾部交付后下一次Read返回" + after);
        return ($"64点脉冲输出{total}帧，512抽头尾部完整、最大误差 {maxError:E3}；样本结束后非零尾段{nonzeroTail}帧，随后Read=0",
            new { sampleLength = 64, outputFrames = total, maxError, nonzeroTail, tailPeak });
    }

    static (string, object?) FirstBlockRealLubiao()
    {
        AudioHarness.Reset();
        var voice = AudioHarness.Play(90, 3);
        var got = AudioHarness.ReadFrames(voice, 256);
        var reference = AudioHarness.DirectConvolve(Prod.MarkerSample, 90, 3, 1, 256);
        double newError = AudioHarness.MaxAbsDiff(got, reference);
        var fresh = new MarkerDirectionVoice(new MarkerDirectionBank(Prod.Hrirs), Prod.MarkerSample, 90, 3,
            AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
        var freshGot = AudioHarness.ReadFrames(fresh, 256);
        double freshError = AudioHarness.MaxAbsDiff(freshGot, reference);
        double actualVsFresh = AudioHarness.MaxAbsDiff(got, freshGot);
        Program.Require(newError < FftTolerance, "FIRST_BLOCK_TARGET",
            $"新版首块对90°独立直接卷积误差{newError:E3}；实际峰值{PeakOf(got):G9}参考峰值{PeakOfRef(reference):G9}；fresh误差{freshError:E3} 实际vs新实例{actualVsFresh:E3}");

        var old = new SpatialPingProvider(Prod.Hrirs, Prod.MarkerSample) { ExtraFade = false };
        old.SetTarget(90, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
        var oldFirst = AudioHarness.ReadFrames(old, 256);
        double oldError = AudioHarness.MaxAbsDiff(oldFirst, reference);
        var (nl, nr) = AudioHarness.EarEnergy(got, 0, 256);
        var (ol, or) = AudioHarness.EarEnergy(oldFirst, 0, 256);
        double newIld = 10 * Math.Log10(nr / nl);
        double oldIld = 10 * Math.Log10(or / ol);
        Program.Require(oldError > 0.01 && newIld > oldIld + 1.5, "FIRST_BLOCK_LEGACY_CONTRAST",
            $"旧首块对目标误差={oldError:E3}, ILD旧{oldIld:F2} dB/新{newIld:F2} dB");
        return ($"同输入首256帧：新版对90°直接卷积误差{newError:E3}，旧版误差{oldError:E3}；能量 ILD 旧{oldIld:F2}→新{newIld:F2} dB",
            new
            {
                newBlockMaxError = newError,
                oldBlockMaxError = oldError,
                newEnergyLeft = nl,
                newEnergyRight = nr,
                oldEnergyLeft = ol,
                oldEnergyRight = or,
                newIldDb = newIld,
                oldIldDb = oldIld,
            });
    }

    static double PeakOf(float[] stereo)
    {
        double p = 0;
        foreach (float v in stereo) p = Math.Max(p, Math.Abs((double)v));
        return p;
    }

    static double PeakOfRef(float[][] direct)
    {
        double p = 0;
        for (int ear = 0; ear < 2; ear++) foreach (float v in direct[ear]) p = Math.Max(p, Math.Abs((double)v));
        return p;
    }

    static (string, object?) FirstBlockFractional()
    {
        AudioHarness.Reset();
        var voice = AudioHarness.Play(22, 3);
        var got = AudioHarness.ReadFrames(voice, 256);
        var reference = AudioHarness.DirectConvolve(Prod.MarkerSample, 22, 3, 1, 256);
        double err = AudioHarness.MaxAbsDiff(got, reference);
        Program.Require(err < FftTolerance, "FIRST_BLOCK_FRACTIONAL",
            $"首块22°直接插值卷积误差{err:E3}");
        Program.Require(Math.Abs(voice.RenderedDirection - 4.4) < 1e-9, "FIRST_BLOCK_FRACTIONAL",
            $"首块方向索引={voice.RenderedDirection:R}，预期4.4");
        return ($"22°首256帧匹配相邻20°/25°按0.4权重直接卷积，误差{err:E3}；首块索引4.4而非整数节点",
            new { azimuth = 22.0, firstBlockError = err, renderedDirectionIndex = voice.RenderedDirection });
    }

    static (string, object?) SameAngleNoRestart()
    {
        AudioHarness.Reset();
        var voice = AudioHarness.Play(90, 3);
        var first = AudioHarness.ReadFrames(voice, 256);
        var marker = Prod.MarkerPlayer;
        int init = marker.InitCalls, play = marker.PlayCalls;
        for (int i = 0; i < 10; i++) SpatialBeep.UpdateMarkerAzimuth(90, 3);
        Program.Require(marker.PlayCalls == play && marker.InitCalls == init && ReferenceEquals(marker.Provider, voice),
            "SAME_ANGLE_NO_RESTART", $"更新10次后 Init={marker.InitCalls}, Play={marker.PlayCalls}");
        var second = AudioHarness.ReadFrames(voice, 256);

        var bank = new MarkerDirectionBank(Prod.Hrirs);
        var control = new MarkerDirectionVoice(bank, Prod.MarkerSample, 90, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
        AudioHarness.ReadFrames(control, 256);
        var controlSecond = AudioHarness.ReadFrames(control, 256);
        double diff = AudioHarness.MaxAbsDiff(second, controlSecond);
        Program.Require(diff < 1e-7, "SAME_ANGLE_FILTER_STATE",
            $"重复同角更新后第二块与未更新对照差{diff:E3}");
        return ($"10次同角更新 Init/Play仍为{init}/{play}，Provider同一实例；第二块与无更新对照差{diff:E3}",
            new { initCalls = init, playCalls = play, secondBlockDiff = diff });
    }

    static (string, object?) SmoothAdjacentTurn()
    {
        AudioHarness.Reset();
        var voice = AudioHarness.Play(90, 3);
        AudioHarness.ReadFrames(voice, 256);
        Program.Require(Math.Abs(voice.RenderedDirection - 18.0) < 1e-9, "ADJACENT_SMOOTH_INITIAL",
            "初角索引=" + voice.RenderedDirection);
        SpatialBeep.UpdateMarkerAzimuth(95, 3);
        double expected = 18.0;
        var directions = new List<double>();
        for (int block = 0; block < 12; block++)
        {
            var output = AudioHarness.ReadFrames(voice, 256);
            Program.Require(output.Length == 512 && output.All(float.IsFinite), "ADJACENT_SMOOTH_FINITE",
                $"第{block + 1}块长度或数值异常");
            expected = Math.Abs(19.0 - expected) < 0.002
                ? 19.0
                : expected + (19.0 - expected) * 0.45;
            double actual = voice.RenderedDirection;
            directions.Add(actual);
            Program.Require(Math.Abs(actual - expected) < 1e-9, "ADJACENT_SMOOTH_STEP",
                $"第{block + 1}块实际索引{actual:R}，预期{expected:R}");
            if (block == 0)
                Program.Require(Math.Abs(actual - 18.45) < 1e-9 && actual > 18 && actual < 19,
                    "ADJACENT_NOT_SNAPPED", $"更新后首块索引={actual:R}");
        }
        Program.Require(Math.Abs(directions[^1] - 19.0) < 0.02, "ADJACENT_CONVERGES",
            $"12块后索引={directions[^1]:R}");
        return ($"90°→95°每块只走余差45%：索引18→{directions[0]:F3}→{directions[1]:F3}…→{directions[^1]:F6}（连续非取整）",
            new { targetDeg = 95.0, steps = directions });
    }

    static (string, object?) CrossZeroForward()
    {
        return CrossZero(359, 1, true);
    }

    static (string, object?) CrossZeroReverse()
    {
        return CrossZero(1, 359, false);
    }

    static (string, object?) CrossZero(double from, double to, bool forward)
    {
        AudioHarness.Reset();
        var voice = AudioHarness.Play(from, 3);
        AudioHarness.ReadFrames(voice, 256);
        double prev = voice.RenderedDirection;
        double expectedStart = AudioHarness.DirectionIndex(from);
        Program.Require(Math.Abs(prev - expectedStart) < 1e-9, forward ? "WRAP_SHORT_FORWARD" : "WRAP_SHORT_REVERSE",
            $"初角索引{prev:R}，预期{expectedStart:R}");
        SpatialBeep.UpdateMarkerAzimuth(to, 3);
        double unwrapped = prev;
        var changes = new List<double>();
        for (int block = 0; block < 40; block++)
        {
            AudioHarness.ReadFrames(voice, 256);
            double now = voice.RenderedDirection;
            double diff = (now - prev + 36.0) % 72.0;
            if (diff < 0) diff += 72.0;
            diff -= 36.0;
            if (forward)
                Program.Require(diff > -1e-9, "WRAP_SHORT_FORWARD", $"第{block + 1}块反向走了{diff:R}，应正向跨零");
            else
                Program.Require(diff < 1e-9, "WRAP_SHORT_REVERSE", $"第{block + 1}块反向走了{diff:R}，应反向跨零");
            unwrapped += diff;
            changes.Add(diff);
            prev = now;
        }
        double target = forward ? 72.0 + 0.2 : -0.2;
        Program.Require(Math.Abs(unwrapped - target) < 0.002, forward ? "WRAP_SHORT_FORWARD" : "WRAP_SHORT_REVERSE",
            $"累计走到{unwrapped:R}，短路径目标{target:R}");
        if (forward)
            Program.Require(unwrapped > 72.0, "WRAP_SHORT_FORWARD", "未从72索引正向越过0°");
        else
            Program.Require(unwrapped < 0.0, "WRAP_SHORT_REVERSE", "未从0索引反向越过360°");
        string token = forward ? "WRAP_SHORT_FORWARD" : "WRAP_SHORT_REVERSE";
        return ($"{from}°→{to}°：首块位移{changes[0].ToString("+0.000;-0.000")}索引、累计{unwrapped:F4}（目标{target:F4}），40块全程走短弧；前5步[{string.Join(", ", changes.Take(5).Select(x => x.ToString("+0.000;-0.000")))}]",
            new { fromDeg = from, toDeg = to, firstStep = changes[0], firstEightSteps = changes.Take(8), unwrappedFinal = unwrapped, targetUnwrapped = target });
    }

    static (string, object?) StaticGainMatchesLegacy()
    {
        AudioHarness.Reset();
        double[] distances = { 0, 3, 7, 10.2, 15, 50 };
        int[] volumes = { 100, 50 };
        double maxError = 0, minRmsRatio = 9, maxRmsRatio = 0;
        var rows = new List<object>();
        foreach (int volume in volumes)
        {
            foreach (double dist in distances)
            {
                AudioHarness.Reset();
                var voice = AudioHarness.Play(0, dist, volume);
                var got = AudioHarness.ReadAll(voice, FullFrames);
                var old = new SpatialPingProvider(Prod.Hrirs, Prod.MarkerSample) { ExtraFade = false };
                old.SetTarget(0, dist, AudioHarness.MarkerFloor, volume / 100.0, AudioHarness.MarkerNear);
                var expected = AudioHarness.ReadAll(old, FullFrames);
                Program.Require(got.Length == FullFrames * 2 && expected.Length == FullFrames * 2,
                    "STATIC_GAIN_UNCHANGED", $"0° d={dist} vol={volume} 长度 新{got.Length / 2}/旧{expected.Length / 2}");
                double err = AudioHarness.MaxAbsDiff(got, expected);
                double rmsNew = Math.Sqrt(AudioHarness.Energy(got) / FullFrames);
                double rmsOld = Math.Sqrt(AudioHarness.Energy(expected) / FullFrames);
                double ratio = rmsNew / rmsOld;
                if (err > maxError) maxError = err;
                if (ratio < minRmsRatio) minRmsRatio = ratio;
                if (ratio > maxRmsRatio) maxRmsRatio = ratio;
                Program.Require(err < 2e-4, "STATIC_GAIN_UNCHANGED",
                    $"0° d={dist} vol={volume}：与旧版逐样本最大差{err:E3}");
                Program.Require(Math.Abs(ratio - 1) < 2e-4, "STATIC_GAIN_LEVEL",
                    $"0° d={dist} vol={volume}：新旧RMS比{ratio:R}");
                rows.Add(new { distMeters = dist, volume, maxAbsError = err, rmsNew, rmsOld, rmsRatio = ratio });
                SpatialBeep.StopMarkerDedicated();
            }
        }
        return ($"0°静态12组(距离{string.Join('/', distances)} × 音量100/50)：新版与旧版逐样本最大差{maxError:E3}，RMS比{minRmsRatio:F7}..{maxRmsRatio:F7}",
            new { maxAbsError = maxError, minRmsRatio, maxRmsRatio, cases = rows });
    }

    static (string, object?) VolumeUpdateMidPlayback()
    {
        AudioHarness.Reset();
        var control = AudioHarness.Play(90, 3, 100);
        AudioHarness.ReadFrames(control, 256);
        SpatialBeep.UpdateMarkerAzimuth(90, 3);
        var c2 = AudioHarness.ReadFrames(control, 256);
        var c3 = AudioHarness.ReadFrames(control, 256);
        var c4 = AudioHarness.ReadFrames(control, 256);

        AudioHarness.Reset();
        var voice = AudioHarness.Play(90, 3, 100);
        var marker = Prod.MarkerPlayer;
        AudioHarness.ReadFrames(voice, 256);
        SpatialBeep.SetMarkerVolume(50);
        SpatialBeep.UpdateMarkerAzimuth(90, 3);
        var v2 = AudioHarness.ReadFrames(voice, 256);
        double errHalf = ScaledDiff(v2, c2, 0.5);
        Program.Require(errHalf < 1e-6, "UPDATE_VOLUME_PRESERVED",
            $"100→50后第二块与对照×0.5最大差{errHalf:E3}");

        SpatialBeep.SetMarkerVolume(0);
        SpatialBeep.UpdateMarkerAzimuth(90, 3);
        var v3 = AudioHarness.ReadFrames(voice, 256);
        double zeroPeak = AudioHarness.Peak(v3);
        Program.Require(zeroPeak == 0, "ZERO_VOLUME_IMMEDIATE_MUTE",
            $"音量为0后的块峰值{zeroPeak:E3}");

        SpatialBeep.SetMarkerVolume(50);
        SpatialBeep.UpdateMarkerAzimuth(90, 3);
        var v4 = AudioHarness.ReadFrames(voice, 256);
        double errRestore = ScaledDiff(v4, c4, 0.5);
        Program.Require(errRestore < 1e-6, "UPDATE_VOLUME_RESTORED",
            $"0→50恢复后第四块与对照×0.5最大差{errRestore:E3}");
        Program.Require(marker.InitCalls == 1 && marker.PlayCalls == 1, "VOLUME_UPDATE_NO_RESTART",
            $"音量更新期间 Init={marker.InitCalls} Play={marker.PlayCalls}");
        return ($"100→50：块输出恰为满档对照×0.5（误差{errHalf:E3}）；0档峰值{zeroPeak:F1}；回50：恢复×0.5（误差{errRestore:E3}），全程未重启",
            new { halfError = errHalf, zeroPeak, restoreError = errRestore, initCalls = marker.InitCalls, playCalls = marker.PlayCalls });
    }

    static double ScaledDiff(float[] actual, float[] control, double scale)
    {
        double max = 0;
        for (int i = 0; i < Math.Min(actual.Length, control.Length); i++)
            max = Math.Max(max, Math.Abs(actual[i] - control[i] * scale));
        return max;
    }

    static (string, object?) DistanceUpdateGain()
    {
        AudioHarness.Reset();
        var voice = AudioHarness.Play(0, 3, 100);
        var old = new SpatialPingProvider(Prod.Hrirs, Prod.MarkerSample) { ExtraFade = false };
        old.SetTarget(0, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
        // 另一条从头到尾保持 3m 的旧provider作同相位对照，避免把lubiao自身包络的强弱误当增益。
        var steady3m = new SpatialPingProvider(Prod.Hrirs, Prod.MarkerSample) { ExtraFade = false };
        steady3m.SetTarget(0, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
        AudioHarness.ReadFrames(steady3m, 256);
        var n1 = AudioHarness.ReadFrames(voice, 256);
        var o1 = AudioHarness.ReadFrames(old, 256);
        double e1 = AudioHarness.MaxAbsDiff(n1, o1);
        var control2 = AudioHarness.ReadFrames(steady3m, 256);

        SpatialBeep.UpdateMarkerAzimuth(0, 12);
        old.SetTarget(0, 12, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
        var n2 = AudioHarness.ReadFrames(voice, 256);
        var o2 = AudioHarness.ReadFrames(old, 256);
        double e2 = AudioHarness.MaxAbsDiff(n2, o2);
        double rms1 = Rms(n1), rms2 = Rms(n2), rmsControl2 = Rms(control2);
        Program.Require(e1 < FftTolerance && e2 < 2e-4, "DISTANCE_UPDATE_GAIN",
            $"3m块误差{e1:E3}；更新12m块误差{e2:E3}");
        double expectedRatio = AudioHarness.Gain(12, 1) / AudioHarness.Gain(3, 1);
        double observedRatio = rms2 / rmsControl2;
        Program.Require(Math.Abs(observedRatio - expectedRatio) < 0.002, "DISTANCE_UPDATE_AUDIBLY_LOWER",
            $"同相位3m对照RMS={rmsControl2:G6}，更新12m RMS={rms2:G6}，比值{observedRatio:F6}，原曲线预期{expectedRatio:F6}");

        SpatialBeep.UpdateMarkerAzimuth(0, 3);
        old.SetTarget(0, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
        var n3 = AudioHarness.ReadFrames(voice, 256);
        var o3 = AudioHarness.ReadFrames(old, 256);
        var control3 = AudioHarness.ReadFrames(steady3m, 256);
        double e3 = AudioHarness.MaxAbsDiff(n3, o3);
        double rmsRestored = Rms(n3), rmsControl3 = Rms(control3);
        Program.Require(e3 < FftTolerance && Math.Abs(rmsRestored - rmsControl3) < 2e-4, "DISTANCE_UPDATE_RESTORED",
            $"回3m块误差{e3:E3}，RMS={rmsRestored:G6} vs同相位3m对照{rmsControl3:G6}");
        return ($"0°播放中3m→12m→3m：各块对照旧曲线最大差{e1:E3}/{e2:E3}/{e3:E3}；同相位3m对照 RMS {rmsControl2:G6}→12m {rms2:G6}（比{observedRatio:F6}，原曲线{expectedRatio:F6}）→回3m {rmsRestored:G6}/对照{rmsControl3:G6}，无累计衰减",
            new
            {
                blockError3m = e1,
                blockError12m = e2,
                restoredError3m = e3,
                rms3mFirstBlock = rms1,
                rms12mUpdated = rms2,
                rmsControlAt12mPhase = rmsControl2,
                expectedRatio,
                observedRatio,
                rmsRestored,
                rmsControlRestored = rmsControl3,
            });
    }

    static double Rms(float[] stereo)
    {
        int frames = stereo.Length / 2;
        return frames == 0 ? 0 : Math.Sqrt(AudioHarness.Energy(stereo) / frames);
    }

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
        var got = AudioHarness.ReadFrames(second, 256);
        var reference = AudioHarness.DirectConvolve(Prod.MarkerSample, 270, 3, 1, 256);
        double err = AudioHarness.MaxAbsDiff(got, reference);
        Program.Require(err < FftTolerance, "REOPEN_FIRST_BLOCK_NEW_TARGET",
            $"重开后首块对270°直接卷积误差{err:E3}");
        double dirBefore = second.RenderedDirection;
        first.SetTarget(180, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
        AudioHarness.ReadFrames(second, 256);
        Program.Require(Math.Abs(second.RenderedDirection - 54.0) < 1e-9 && Math.Abs(dirBefore - 54.0) < 1e-9,
            "OLD_OBJECT_CANNOT_RETARGET_NEW", $"旧voice更新后新voice方向={second.RenderedDirection:R}（应54）");
        return ($"停止后Active=0且Provider清空，迟到Update无声；重开为新voice，首块270°误差{err:E3}；旧对象改180°后新voice方向仍54",
            new { stoppedActive = 0, reopenError = err, newDirectionIndex = second.RenderedDirection });
    }

    static (string, object?) TargetSwitchNoResidual()
    {
        AudioHarness.Reset();
        var old = AudioHarness.Play(90, 3);
        AudioHarness.ReadFrames(old, 128);
        var current = AudioHarness.Play(270, 3);
        var marker = Prod.MarkerPlayer;
        Program.Require(marker.PlayCalls == 2 && ReferenceEquals(marker.Provider, current) && marker.ActiveCount == 1
                        && ReferenceEquals(marker.Active[0], current),
            "SWITCH_NO_RESIDUAL", $"切换后应只有一个活动voice：PlayCalls={marker.PlayCalls}, Provider={marker.Provider?.GetType().Name}, ActiveCount={marker.ActiveCount}");
        var mixed = marker.MixActive(512);
        var reference270 = AudioHarness.DirectConvolve(Prod.MarkerSample, 270, 3, 1, 256);
        var reference90 = AudioHarness.DirectConvolve(Prod.MarkerSample, 90, 3, 1, 256);
        double toNew = AudioHarness.MaxAbsDiff(mixed, reference270);
        double toOld = AudioHarness.MaxAbsDiff(mixed, reference90);
        Program.Require(toNew < FftTolerance, "SWITCH_NO_RESIDUAL",
            $"切到270°后的实际活动输出对270°误差{toNew:E3}，对旧90°误差{toOld:E3}");
        Program.Require(toOld > 0.01, "SWITCH_OLD_ACTUALLY_GONE", $"活动输出仍像旧90°（误差{toOld:E3}）");
        return ($"90°播到128帧后切270°：PlayCalls=2、仅1个活动voice；设备活动输出对270°误差{toNew:E3}，无旧声残留（对旧90°差{toOld:E3}）",
            new { playCalls = marker.PlayCalls, activeVoices = marker.ActiveCount, errorToNew = toNew, errorToOld = toOld });
    }

    static (string, object?) InvalidInputsIgnored()
    {
        AudioHarness.Reset();
        var voice = AudioHarness.Play(90, 3);
        AudioHarness.ReadFrames(voice, 256);
        var marker = Prod.MarkerPlayer;
        int plays = marker.PlayCalls;
        bool nanPlay = SpatialBeep.PlayMarkerDedicated(double.NaN, 3);
        bool infPlay = SpatialBeep.PlayMarkerDedicated(double.PositiveInfinity, 3);
        Program.Require(!nanPlay && !infPlay && marker.PlayCalls == plays && marker.ActiveCount == 1
                        && ReferenceEquals(marker.Provider, voice), "INVALID_PLAY_DOES_NOT_INTERRUPT",
            $"NaN Play={nanPlay}, Inf Play={infPlay}, PlayCalls={marker.PlayCalls}, Active={marker.ActiveCount}");
        SpatialBeep.UpdateMarkerAzimuth(double.NaN, 3);
        SpatialBeep.UpdateMarkerAzimuth(double.NegativeInfinity, 3);
        SpatialBeep.UpdateMarkerAzimuth(90, double.NaN);
        SpatialBeep.UpdateMarkerAzimuth(90, double.PositiveInfinity);
        Program.Require(Math.Abs(voice.RenderedDirection - 18.0) < 1e-9, "INVALID_UPDATE_IGNORED",
            "多次非法更新后方向索引=" + voice.RenderedDirection);
        var next = AudioHarness.ReadFrames(voice, 256);
        Program.Require(next.All(float.IsFinite) && Math.Abs(voice.RenderedDirection - 18.0) < 1e-9,
            "INVALID_INPUT_IGNORED", "非法更新破坏输出或方向");
        SpatialBeep.UpdateMarkerAzimuth(-90, 3);
        for (int i = 0; i < 40; i++) AudioHarness.ReadFrames(voice, 256);
        double final = voice.RenderedDirection;
        double ring = Math.Abs((final - 54.0 + 36.0) % 72.0 - 36.0);
        Program.Require(ring < 0.01, "INVALID_INPUT_IGNORED_RECOVERS",
            $"非法更新后合法-90°未收敛到270°，final索引{final:R}");
        return ($"NaN/±Inf方位、NaN/Inf距离全部忽略：Play返回false且不打断当前声；8次非法更新后方向仍18，随后合法-90°收敛到索引{final:F4}",
            new { nanPlay, infPlay, directionAfterInvalid = 18.0, finalIndexAfterNegative = final });
    }

    static (string, object?) RepeatedInitRecovery()
    {
        AudioHarness.Reset();
        var v1 = AudioHarness.Play(90, 3);
        var bank1 = Prod.CurrentBank;
        var hrirs1 = Prod.Hrirs;
        Program.Require(bank1 != null, "BANK_CREATED_ONCE", "首次播放未创建方向组");
        SpatialBeep.StopMarkerDedicated();
        Program.Require(SpatialBeep.TryInit(Program.DataDir), "REINIT_SUCCESS", "第二次 TryInit 失败");
        Program.Require(SpatialBeep.TryLoadMarkerSample(Path.Combine(Program.Root, "csharp", "WkAccess", "lubiao.wav")),
            "REINIT_SAMPLE", "重载 lubiao 失败");
        var hrirs2 = Prod.Hrirs;
        Program.Require(!ReferenceEquals(hrirs1, hrirs2), "REINIT_FRESH_HRIRS", "TryInit 未替换 HRIR 引用");
        AudioHarness.Reset();
        var v2 = AudioHarness.Play(90, 3);
        var bank2 = Prod.CurrentBank;
        Program.Require(bank2 != null && !ReferenceEquals(bank1, bank2), "REINIT_REBUILDS_BANK",
            "重载后仍复用旧方向滤波器组");
        var v3 = AudioHarness.Play(270, 3);
        Program.Require(ReferenceEquals(bank2, Prod.CurrentBank) && !ReferenceEquals(v2, v3), "BANK_REUSED_PER_PING",
            "同一轮第二次播放没有复用组或未建新voice");
        var first = AudioHarness.ReadFrames(v3, 256);
        var ref270 = AudioHarness.DirectConvolve(Prod.MarkerSample, 270, 3, 1, 256);
        double err = AudioHarness.MaxAbsDiff(first, ref270);
        Program.Require(err < FftTolerance, "REINIT_AUDIO_CORRECT", $"重载后270°首块误差{err:E3}");

        SpatialBeep.StopMarkerDedicated();
        int playsBefore = Prod.MarkerPlayer.PlayCalls;
        bool badInit = SpatialBeep.TryInit(Path.Combine(Program.OutDir, "missing-hrtf-dir"));
        Program.Require(!badInit && !SpatialBeep.IsReady, "PARTIAL_INIT_FAILS_CLEAR", $"缺HRTF TryInit={badInit}, IsReady={SpatialBeep.IsReady}");
        bool blocked = SpatialBeep.PlayMarkerDedicated(90, 3);
        Program.Require(!blocked && Prod.MarkerPlayer.PlayCalls == playsBefore && Prod.CurrentVoice == null,
            "PARTIAL_INIT_NO_STALE_AUDIO", $"HRIR缺失时 Play={blocked}, PlayCalls={Prod.MarkerPlayer.PlayCalls}");

        Program.Require(SpatialBeep.TryInit(Program.DataDir) && SpatialBeep.TryLoadMarkerSample(
            Path.Combine(Program.Root, "csharp", "WkAccess", "lubiao.wav")), "RECOVER_INIT", "恢复 TryInit/加载失败");
        AudioHarness.Reset();
        var recovered = AudioHarness.Play(270, 3);
        var firstRecovered = AudioHarness.ReadFrames(recovered, 256);
        var recoveredRef = AudioHarness.DirectConvolve(Prod.MarkerSample, 270, 3, 1, 256);
        double recoverError = AudioHarness.MaxAbsDiff(firstRecovered, recoveredRef);
        Program.Require(recoverError < FftTolerance, "RECOVER_AUDIO", $"恢复后270°首块误差{recoverError:E3}");
        return ($"重复 TryInit：新HRIR引用→新方向组只建一次并跨声复用；缺HRTF失败后 Play=false、不出旧声，恢复成功且270°首块误差{recoverError:E3}",
            new { hrirsReplaced = true, bankRebuilt = true, bankReusedAcrossPings = true, recoverError, deviceInstances = WaveOutEvent.Instances.Count });
    }

    static (string, object?) PartialOutputFailure()
    {
        AudioHarness.Reset();
        var initial = AudioHarness.Play(90, 3);
        AudioHarness.ReadFrames(initial, 256);
        var marker = Prod.MarkerPlayer;

        marker.FailNextInit = 1;
        bool initFailed = SpatialBeep.PlayMarkerDedicated(270, 3);
        Program.Require(!initFailed && marker.ActiveCount == 0 && Prod.CurrentVoice == null,
            "PARTIAL_FAILURE_CLEAN", $"Init失败后返回{initFailed}, Active={marker.ActiveCount}, VoiceNull={Prod.CurrentVoice == null}");
        var afterInit = AudioHarness.Play(270, 3);
        var ref270 = AudioHarness.DirectConvolve(Prod.MarkerSample, 270, 3, 1, 256);
        var block = AudioHarness.ReadFrames(afterInit, 256);
        Program.Require(AudioHarness.MaxAbsDiff(block, ref270) < FftTolerance, "PARTIAL_FAILURE_CLEAN", "Init失败后恢复音频不正确");

        marker.FailNextPlay = 1;
        bool playFailed = SpatialBeep.PlayMarkerDedicated(90, 3);
        Program.Require(!playFailed && marker.ActiveCount == 0 && Prod.CurrentVoice == null,
            "PARTIAL_FAILURE_CLEAN", $"Play失败后返回{playFailed}, Active={marker.ActiveCount}, VoiceNull={Prod.CurrentVoice == null}");
        var afterPlay = AudioHarness.Play(90, 3);
        var ref90 = AudioHarness.DirectConvolve(Prod.MarkerSample, 90, 3, 1, 256);
        var block90 = AudioHarness.ReadFrames(afterPlay, 256);
        Program.Require(AudioHarness.MaxAbsDiff(block90, ref90) < FftTolerance, "PARTIAL_FAILURE_CLEAN", "Play失败后恢复音频不正确");

        marker.FailNextStop = 1;
        bool stopFailed = SpatialBeep.PlayMarkerDedicated(270, 3);
        Program.Require(!stopFailed && marker.ActiveCount == 0 && Prod.CurrentVoice == null,
            "PARTIAL_FAILURE_CLEAN", $"首次Stop失败后返回{stopFailed}, Active={marker.ActiveCount}, VoiceNull={Prod.CurrentVoice == null}");
        var afterStop = AudioHarness.Play(270, 3);
        var blockAfterStop = AudioHarness.ReadFrames(afterStop, 256);
        Program.Require(AudioHarness.MaxAbsDiff(blockAfterStop, ref270) < FftTolerance, "PARTIAL_FAILURE_CLEAN", "Stop失败后恢复音频不正确");
        return ($"设备Init/Play/Stop各注入1次异常：Play均返回false、当前voice清空、Active=0；清除后各次270°/90°/270°恢复首块均匹配直接卷积；错误日志{DiagCount()}条",
            new { initFailed, playFailed, stopFailed, errorLogs = DiagCount() });
    }

    static int DiagCount() => WkAccess.A11y.A11yLog.Messages.Count(x => x.StartsWith("ERROR"));

    static (string, object?) UpdateBeforeFirstRead()
    {
        AudioHarness.Reset();
        var voice = AudioHarness.Play(90, 3);
        SpatialBeep.UpdateMarkerAzimuth(270, 3);
        var got = AudioHarness.ReadFrames(voice, 256);
        var ref270 = AudioHarness.DirectConvolve(Prod.MarkerSample, 270, 3, 1, 256);
        var ref90 = AudioHarness.DirectConvolve(Prod.MarkerSample, 90, 3, 1, 256);
        double to270 = AudioHarness.MaxAbsDiff(got, ref270);
        double to90 = AudioHarness.MaxAbsDiff(got, ref90);
        Program.Require(to270 < FftTolerance && Math.Abs(voice.RenderedDirection - 54.0) < 1e-9,
            "FIRST_BLOCK_LATEST_TARGET", $"首块读出前改270°：对270°误差{to270:E3}、对旧90°误差{to90:E3}、索引{voice.RenderedDirection:R}");
        return ($"Play(90°)后、第一次Read前Update(270°)：首个有效块直接匹配270°（误差{to270:E3}），不会先滑过90°或正前",
            new { errorLatest = to270, errorOld90 = to90, directionIndex = voice.RenderedDirection });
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
        var voice = AudioHarness.Play(90, 3);
        var got = AudioHarness.ReadFrames(voice, 256);
        var reference = AudioHarness.DirectConvolve(Prod.MarkerSample, 90, 3, 1, 256);
        var directStereo = AudioHarness.StereoFromDirect(reference);
        int gotFirst = AudioHarness.FirstFrameAbove(got, 1e-6);
        int expectedFirst = AudioHarness.FirstFrameAbove(directStereo, 1e-6);
        int sourceFirst = Array.FindIndex(Prod.MarkerSample, x => x != 0f);
        double before = 0;
        for (int i = 0; i < Math.Max(0, expectedFirst) * 2 && i < got.Length; i++) before = Math.Max(before, Math.Abs(got[i]));
        Program.Require(sourceFirst == 67 && gotFirst >= 0 && gotFirst == expectedFirst && before < 2e-6,
            "FIRST_AUDIBLE_HEADER", $"源首非零{sourceFirst}，输出首>1e-6帧{gotFirst}，直接卷积预期{expectedFirst}，此前最大{before:E3}（阈值需高于FFT舍入噪声）");
        return ($"lubiao原始文件头{sourceFirst}帧严格为零；新版输出>1e-6的首帧={gotFirst}（与直接卷积独立预期一致），此前最大{before:E3}（约-121dBFS浮点舍入，非信号），首个256帧块已含真实目标方向",
            new { sourceFirstNonzero = sourceFirst, firstOutputAbove1e6 = gotFirst, expectedFirst, maxBeforeFirst = before, threshold = 1e-6 });
    }
}
