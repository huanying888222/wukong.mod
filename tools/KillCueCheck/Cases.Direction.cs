namespace WkAccess.KillCueCheck;

internal static partial class Program
{
    static void RegisterDirectionCases()
    {
        Add("D01", "正前方：HRIR index0，左右均衡且不是普通立体声", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            Harness.Emit(Harness.Victim("小妖", 100, 0));
            var pcm = d.Pump(Harness.FramesToDrain);
            Check.True(KillCueAudio.HasDirectionalBank, "144 HRIR taps loaded");
            Check.True(Harness.IsDirectional(pcm, 0), "front matches L/R 000 HRIR convolution");
            Check.True(!Harness.IsOriginalStereo(pcm), "directional is not ordinary stereo fallback");
            Check.True(AudioProbe.Rms(pcm, 0) > 0.01 && AudioProbe.Rms(pcm, 1) > 0.01, "both ears audible");
        });

        Add("D02", "正右方：HRIR index18，右耳明显强于左耳", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            Harness.Emit(Harness.Victim("小妖", 0, 100));
            var pcm = d.Pump(Harness.FramesToDrain);
            Check.True(Harness.IsDirectional(pcm, 90), "right matches HRIR index18");
            Check.True(AudioProbe.Rms(pcm, 1) > AudioProbe.Rms(pcm, 0) * 1.2, "right ear louder");
        });

        Add("D03", "正左方：HRIR index54，左耳明显强于右耳", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            Harness.Emit(Harness.Victim("小妖", 0, -100));
            var pcm = d.Pump(Harness.FramesToDrain);
            Check.True(Harness.IsDirectional(pcm, 270), "left matches HRIR index54");
            Check.True(AudioProbe.Rms(pcm, 0) > AudioProbe.Rms(pcm, 1) * 1.2, "left ear louder");
        });

        Add("D04", "正后方：HRIR index36；与正前/普通立体声均不同", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            Harness.Emit(Harness.Victim("小妖", -100, 0));
            var pcm = d.Pump(Harness.FramesToDrain);
            Check.True(Harness.IsDirectional(pcm, 180), "back matches HRIR index36");
            Check.True(!Harness.IsOriginalStereo(pcm), "not ordinary stereo");
            var front = AudioProbe.ExpectedDirectional(Harness.OriginalStereo, Harness.Hrir(0, 0), Harness.Hrir(0, 1), 1000, KillCueAudio.DirectionalGain);
            Check.True(AudioProbe.MaxDifference(front, pcm, 2000) > 0.0005, "front/back are distinct HRIR spectra");
        });

        Add("D05", "听者当时朝右（Yaw=90）时目标在右侧世界方向：方位换算为相对右方", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            Harness.LocalYaw(90); // 世界180°，朝右90° => 相对右90°
            var v = Harness.Victim("小妖"); Harness.Place(v, 180, 100);
            var az = KillCueFacts.Bearing(v, Harness.Player, Harness.Controller);
            Check.True(az.HasValue, "bearing available");
            Check.Near(90, az!.Value, 1e-4, "relative azimuth");
            Harness.Emit(v);
            Check.True(Harness.IsDirectional(d.Pump(Harness.FramesToDrain), 90), "uses relative right HRIR");
        });

        Add("D06", "听者朝右（Yaw=90）时目标在正前世界方向：相对为左270", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            Harness.LocalYaw(90);
            var v = Harness.Victim("小妖", 100, 0);
            var az = KillCueFacts.Bearing(v, Harness.Player, Harness.Controller);
            Check.True(az.HasValue, "bearing available");
            Check.Near(270, az!.Value, 1e-4, "relative left");
            Harness.Emit(v);
            Check.True(Harness.IsDirectional(d.Pump(Harness.FramesToDrain), 270), "HRIR index54 left");
        });

        Add("D07", "斜前方45°：吸附到最近5° HRIR格（45°）", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            var v = Harness.Victim("小妖", 100, 100);
            Check.Near(45, KillCueFacts.Bearing(v, Harness.Player, Harness.Controller)!.Value, 1e-4, "raw azimuth45");
            Harness.Emit(v);
            Check.True(Harness.IsDirectional(d.Pump(Harness.FramesToDrain), 45), "HRIR45");
        });

        Add("D08", "方位角归一/就近格边界：负角、超360、357/358°", () =>
        {
            Check.Equal(54, KillCueAudio.AzimuthIndex(-90), "-90 -> left index54");
            Check.Equal(18, KillCueAudio.AzimuthIndex(450), "450 -> right index18");
            Check.Equal(71, KillCueAudio.AzimuthIndex(357), "357 -> 355 index71");
            Check.Equal(0, KillCueAudio.AzimuthIndex(358), "358 -> 0 index0");
            Check.Equal(0, KillCueAudio.AzimuthIndex(720), "720 wraps to 0");
        });

        Add("D09", "敌我同位置：归属已确认，方位不可信 → 仍响原始立体声普通音", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            var v = Harness.Victim("贴脸怪", 0, 0, 0);
            Check.True(!KillCueFacts.Bearing(v, Harness.Player, Harness.Controller).HasValue, "same point has no direction");
            Harness.Emit(v);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "kill confirmed still sounds");
            var pcm = d.Pump(Harness.FramesToDrain);
            Check.True(Harness.IsOriginalStereo(pcm), "ordinary cue is untouched stereo clip");
        });

        Add("D10", "仅高度不同（水平同点）：无水平方位 → 普通音仍响", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            var v = Harness.Victim("头顶怪", 0, 0, 200);
            Check.True(!KillCueFacts.Bearing(v, Harness.Player, Harness.Controller).HasValue, "vertical-only undefined");
            Harness.Emit(v);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "sounds normally");
            Check.True(Harness.IsOriginalStereo(d.Pump(Harness.FramesToDrain)), "normal stereo");
        });

        Add("D11", "敌人坐标 NaN/Infinity（位置不可信）：不丢击杀，普通音", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            var nan = Harness.Victim("坏坐标甲", 100, 0); nan.Location = new FVector(float.NaN, 100, 0);
            var inf = Harness.Victim("坏坐标乙", 100, 0); inf.Location = new FVector(100, float.PositiveInfinity, 0);
            Check.True(!KillCueFacts.Bearing(nan, Harness.Player, Harness.Controller).HasValue, "NaN invalid");
            Check.True(!KillCueFacts.Bearing(inf, Harness.Player, Harness.Controller).HasValue, "Infinity invalid");
            Harness.Emit(nan);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "NaN victim still sounds");
            var pcm = d.Pump(Harness.FramesToDrain);
            Check.True(Harness.IsOriginalStereo(pcm), "NaN falls back to normal stereo");
            Harness.Emit(inf);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "Infinity victim still sounds");
            Check.True(Harness.IsOriginalStereo(d.Pump(Harness.FramesToDrain)), "Infinity falls back to normal stereo");
        });

        Add("D12", "玩家朝向 Yaw=NaN：方向未知但击杀归属成立 → 普通音", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            Harness.LocalYaw(float.NaN);
            var v = Harness.Victim("小妖", 100, 0);
            Check.True(!KillCueFacts.Bearing(v, Harness.Player, Harness.Controller).HasValue, "invalid yaw");
            Harness.Emit(v);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "still sounds");
            Check.True(Harness.IsOriginalStereo(d.Pump(Harness.FramesToDrain)), "normal stereo");
        });

        Add("D13", "控制器缺失：玩家本人直接击杀仍归属明确，方向缺失 → 普通音", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            WkAccess.A11y.UE.WkUtils.Controller = null;
            Harness.Emit(Harness.Victim("小妖", 100, 0), Harness.Player);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "direct player attribution independent of bearing");
            Check.True(Harness.IsOriginalStereo(d.Pump(Harness.FramesToDrain)), "ordinary stereo without controller");
        });

        Add("D14", "HRIR 数据缺失：有可信方位仍响普通音，不因方向文件坏而静音", () =>
        {
            Harness.Reset(); var d = Harness.Start(Harness.NoHrirAudio);
            Check.True(!KillCueAudio.HasDirectionalBank, "no directional bank");
            Harness.Emit(Harness.Victim("小妖", 0, 100));
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "still one ordinary voice");
            Check.True(Harness.IsOriginalStereo(d.Pump(Harness.FramesToDrain)), "falls back original stereo");
        });

        Add("D15", "death.wav 缺失：不抛异常、不中断旧处理、不伪造声音；策略仍记账防重", () =>
        {
            Harness.Reset(); var d = Harness.Start(Harness.MissingAudio);
            var v = Harness.Victim();
            Harness.Emit(v); Harness.Emit(v);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "no fake audio without clip");
            Check.Equal(0, AudioProbe.NonZero(d.Pump(512)), "silent: device never initialized");
            Check.Equal(2, SoundHintSpeaker.Kills.Count, "old NoteKill still runs for both raw callbacks");
            Check.Equal(1, KillCueRuntime.PolicySeenCount, "kill was still confirmed and deduped");
            Check.True(A11yLog.Warnings.Any(s => s.Contains("提示音资源不可用")), "one stable resource warning");
        });

        // 上一条走的是两次真实回包：旧 DefeatSpeaker 本身没有去重，所以旧登记两次都执行；
        // 这里用独立用例固定该基线事实，避免把新功能“应静默”误写成旧登记也只一次。
        Add("D15B", "文件缺失时旧 NoteKill 对两次原始回调各执行一次（新功能不改变旧规则）", () =>
        {
            Harness.Reset(); Harness.Start(Harness.MissingAudio);
            var v = Harness.Victim();
            Harness.Emit(v); Harness.Emit(v);
            Check.Equal(2, SoundHintSpeaker.Kills.Count, "old raw registration not deduped by new feature");
            Check.Equal(0, SpeechHistory.Count, "no history from missing-sample path");
            Check.Equal(0, A11yTolk.Calls.Count, "no speech");
        });

        Add("D16", "death.wav 文件损坏：同样隔离为无声，旧分支继续", () =>
        {
            Harness.Reset(); var d = Harness.Start(Harness.CorruptAudio);
            Harness.Emit(Harness.Victim());
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "corrupt clip drops cue");
            Check.Equal(0, AudioProbe.NonZero(d.Pump(512)), "silent: no device");
            Check.Equal(1, SoundHintSpeaker.Kills.Count, "old registration intact");
            Check.True(A11yLog.Warnings.Any(s => s.Contains("提示音资源不可用")), "corrupt logs stable warning");
            Check.Equal(0, SpeechHistory.Count, "no review side effect");
        });

        Add("D17", "输出设备 Init 抛错：第一次隔离无声并释放，修正后下一只新敌人正常响", () =>
        {
            Harness.Reset();
            var d = new RecordingWavePlayer { ThrowOnInit = true };
            Harness.StartOutput(Harness.GoodAudio, () => d);
            DefeatSpeaker.TryInit(Harness.World);
            Harness.Emit(Harness.Victim("一"));
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "failed init produces no voice");
            Check.Equal(2, d.InitCount, "both backends tried");
            Check.Equal(2, d.DisposeCount, "both failed attempts disposed");
            Check.Equal(1, SoundHintSpeaker.Kills.Count, "old branch unaffected");
            d.ThrowOnInit = false;
            MonotonicClock.Now += 2000;
            Harness.Emit(Harness.Victim("二", 0, 100));
            Check.Equal(3, d.InitCount, "next distinct kill retries output init");
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "recovered init contributes one voice");
            Check.Equal(1, d.PlayCount, "recovered output starts once");
            var pcm = d.Pump(Harness.FramesToDrain);
            Check.True(Harness.IsDirectional(pcm, 90), "recovered device renders actual right-direction voice");
        });

        Add("D18", "输出设备 Play 抛错：第一声用错误隔离，释放后下一只新敌人可恢复播放", () =>
        {
            Harness.Reset();
            var d = new RecordingWavePlayer { ThrowOnPlay = true };
            Harness.StartOutput(Harness.GoodAudio, () => d);
            DefeatSpeaker.TryInit(Harness.World);
            Harness.Emit(Harness.Victim("一"));
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "play failure clears voice");
            Check.Equal(2, d.PlayCount, "both attempts failed");
            Check.Equal(2, d.DisposeCount, "both failed attempts disposed");
            Check.Equal(1, SoundHintSpeaker.Kills.Count, "old branch continues after device error");
            Check.True(A11yLog.Warnings.Any(s => s.Contains("audio:output:")), "device failure has stable warning");
            d.ThrowOnPlay = false;
            MonotonicClock.Now += 2000;
            Harness.Emit(Harness.Victim("二", 0, 100));
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "next distinct enemy plays after recovery");
            Check.Equal(3, d.InitCount, "new output initialized for second event");
            Check.Equal(3, d.PlayCount, "retry succeeded");
            var pcm = d.Pump(Harness.FramesToDrain);
            Check.True(Harness.IsDirectional(pcm, 90), "recovered device got the real right-direction voice");
        });

        Add("D19", "输出工厂返回 null：不抛异常、不崩溃，后续不同敌人可再尝试", () =>
        {
            Harness.Reset();
            RecordingWavePlayer? chosen = null;
            Harness.StartOutput(Harness.GoodAudio, () => chosen!);
            DefeatSpeaker.TryInit(Harness.World);
            Harness.Emit(Harness.Victim("一"));
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "null factory yields no voice");
            Check.Equal(1, SoundHintSpeaker.Kills.Count, "old branch survives null device");
            chosen = new RecordingWavePlayer();
            MonotonicClock.Now += 2000;
            Harness.Emit(Harness.Victim("二", 0, 100));
            Check.Equal(1, chosen.PlayCount, "next distinct kill creates/outputs sound");
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "one voice queued");
        });

        Add("D20", "普通立体声回退保真：左右样本与 death.wav 完全一致，不是单声道复制或 HRIR", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            Harness.Emit(Harness.Victim("同点", 0, 0));
            var pcm = d.Pump(Harness.FramesToDrain);
            Check.True(Harness.IsOriginalStereo(pcm), "full original interleaved stereo");
            Check.Equal(Harness.OriginalStereo.Length, pcm.Length >= Harness.OriginalStereo.Length ? Harness.OriginalStereo.Length : pcm.Length, "fixture length sanity");
            bool differs = false;
            for (int i = 0; i + 1 < Harness.OriginalStereo.Length; i += 2)
                if (Math.Abs(Harness.OriginalStereo[i] - Harness.OriginalStereo[i + 1]) > 1e-6f) { differs = true; break; }
            Check.True(differs, "source really has stereo difference; fallback preserves it");
        });

        Add("D21", "方向声部完整包含 HRIR 尾音，输出限幅，不漏帧", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            Harness.Emit(Harness.Victim("小妖", 100, 0));
            int expected = Harness.OriginalStereo.Length / 2 + Harness.Hrir(0, 0).Length - 1;
            var beforeTail = d.Pump(expected - 1);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "voice still active before the last convolution tail frame");
            var tail = d.Pump(64);
            Check.Equal((expected - 1 + 64) * 2, beforeTail.Length + tail.Length, "fake audio callback got full continuous frames");
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "voice released only after full FIR tail");
            var pcm = beforeTail.Concat(tail).ToArray();
            Check.True(AudioProbe.Peak(pcm) <= 0.98001f, "ceiling clamp respected");
        });
    }
}
