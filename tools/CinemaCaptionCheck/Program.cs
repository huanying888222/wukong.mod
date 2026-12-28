using System.Text.Json;
using NAudio.Wave;

namespace CinemaCaptionCheck;

internal sealed class CaseResult
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Passed { get; set; }
    public string? Error { get; set; }
}

internal sealed class FakeWavePlayer : IWavePlayer
{
    public PlaybackState PlaybackState { get; private set; } = PlaybackState.Stopped;
    public float Volume { get; set; } = 1f;
    public WaveFormat? OutputWaveFormat => Provider?.WaveFormat;
    public event EventHandler<StoppedEventArgs>? PlaybackStopped;
    public IWaveProvider? Provider { get; private set; }
    public int InitCalls, PlayCalls, StopCalls, DisposeCalls;
    public void Init(IWaveProvider waveProvider) { Provider = waveProvider; InitCalls++; }
    public void Play() { PlayCalls++; PlaybackState = PlaybackState.Playing; }
    public void Pause() => PlaybackState = PlaybackState.Paused;
    public void Stop() { StopCalls++; PlaybackState = PlaybackState.Stopped; }
    public void Dispose() { DisposeCalls++; PlaybackState = PlaybackState.Stopped; PlaybackStopped = null; }
}

internal static class Program
{
    private static readonly List<CaseResult> Results = new();
    private static readonly Harmony H = new("wkaccess.cinema.caption.check");
    private static string ModRoot = "";
    private static FakeWavePlayer? Audio;
    private static readonly Dictionary<AudioLane, FakeWavePlayer> Outputs = new();
    private static void StartOutputs()
    {
        Outputs.Clear();
        Audio = null;
        ResidentAudio.Start(lane => Outputs[lane] = Audio = new FakeWavePlayer());
    }
    private static float[] StartRaw = Array.Empty<float>();
    private static float[] EndRaw = Array.Empty<float>();
    private const string StartSha = "8bda0db33c4f5018ee24a46a01e2e0fbce6fe4b8631dce074a31b57255d91ea2";
    private const string EndSha = "cc5cffcf832a1b44545c70cd13fd71bb98e2644b361403ca26d4596c20740806";

    private static BGS_GSEventCollection Events => BGS_EventCollectionCS.Events;
    private static FInputMappingContextProcessor Input => BGW_EnhancedInputMgrV2.Get(GSG.Context).InputMappingContextProcessor;
    private static BGW_PauseGameMgr Pause => BGW_PauseGameMgr.Get(GSG.Context);

    private static int Main(string[] args)
    {
        string? jsonPath = null;
        string? tracePath = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--json" && i + 1 < args.Length) jsonPath = args[++i];
            else if (args[i] == "--trace" && i + 1 < args.Length) tracePath = args[++i];
            else if (args[i] == "--mod-root" && i + 1 < args.Length) ModRoot = Path.GetFullPath(args[++i]);
        }
        if (ModRoot.Length == 0)
        {
            Console.WriteLine("TOOL-ERROR: --mod-root is required");
            return 4;
        }
        try
        {
            StorySounds.Init(ModRoot);
            StartRaw = ReadExpected(Path.Combine(ModRoot, "sounds", "cine_start.wav"));
            EndRaw = ReadExpected(Path.Combine(ModRoot, "sounds", "cine_end.wav"));
            if (tracePath != null)
            {
                TraceAfter(tracePath);
                return 0;
            }
            RegisterTests();
            foreach (var item in Tests)
            {
                var result = new CaseResult { Id = item.Id, Name = item.Name };
                try
                {
                    ResetState();
                    item.Body();
                    result.Passed = true;
                    Console.WriteLine($"PASS {item.Id} {item.Name}");
                }
                catch (Exception ex)
                {
                    result.Error = ex.GetType().Name + ": " + ex.Message;
                    Console.WriteLine($"FAIL {item.Id} {item.Name}: {result.Error}");
                }
                Results.Add(result);
            }
            int passed = Results.Count(x => x.Passed);
            int failed = Results.Count - passed;
            Console.WriteLine($"RESULT total={Results.Count} passed={passed} failed={failed}");
            foreach (var w in A11yLog.Warnings) Console.WriteLine("WARNING-LAST-CASE " + w);
            if (jsonPath != null) WriteJson(jsonPath, passed, failed);
            return failed == 0 ? 0 : 3;
        }
        catch (Exception ex)
        {
            Console.WriteLine("TOOL-ERROR: " + ex);
            if (jsonPath != null)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(jsonPath))!);
                    File.WriteAllText(jsonPath, JsonSerializer.Serialize(new { toolError = ex.ToString() }, Options), Encoding.UTF8);
                }
                catch { }
            }
            return 4;
        }
    }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private static readonly List<(string Id, string Name, Action Body)> Tests = new();
    private static void Add(string id, string name, Action body) => Tests.Add((id, name, body));

    private static void WriteJson(string path, int passed, int failed)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var doc = new
        {
            tool = "CinemaCaptionCheck",
            offlineOnly = true,
            total = Results.Count,
            passed,
            failed,
            exitCode = failed == 0 ? 0 : 3,
            cases = Results,
            finalCaseWarnings = A11yLog.Warnings.ToArray(),
        };
        File.WriteAllText(path, JsonSerializer.Serialize(doc, Options), new UTF8Encoding(false));
    }

    private static bool PcmMatches(float[] actual, float[] raw, int volume)
    {
        if (actual.Length < raw.Length) return false;
        for (int i = 0; i < raw.Length; i++)
            if (Math.Abs(actual[i] - ExpectedSample(raw[i], volume)) > 2e-5f) return false;
        for (int i = raw.Length; i < actual.Length; i++)
            if (actual[i] != 0f) return false;
        return true;
    }

    private static string ClassifyAudio()
    {
        var actual = DrainAudio();
        if (actual.Length == 0) return "none";
        bool start = PcmMatches(actual, StartRaw, 100);
        bool end = PcmMatches(actual, EndRaw, 100);
        if (start && end) return "start+end";
        if (start) return "cine_start.wav";
        if (end) return "cine_end.wav";
        return "unexpected-waveform";
    }

    // Same six native movie identities/beginnings as before/BaselineProbe. The old
    // source produced old TTS words; final source produces only native cue waveforms.
    private static void TraceAfter(string path)
    {
        var cases = new List<object>();
        foreach (var item in new[]
        {
            (Seq: 3, Desc: "normal StorySequence"),
            (Seq: 41, Desc: "boss intro wording"),
            (Seq: 42, Desc: "boss phase wording"),
            (Seq: 43, Desc: "battle-finish asset token"),
            (Seq: 2, Desc: "InteractorSequence shrine"),
            (Seq: 1, Desc: "name card"),
        })
        {
            ResetState();
            BeginMovie(item.Seq, 1);
            string startCue = ClassifyAudio();
            bool takeover = StoryEvents.HasTakeover;
            string speechAtStart = string.Join("|", A11yTolk.Lines);
            EndMovie(item.Seq, 1);
            PumpIdle("after trace " + item.Seq);
            string endCue = ClassifyAudio();
            string speechAtEnd = string.Join("|", A11yTolk.Lines);
            cases.Add(new
            {
                sequence = item.Seq,
                description = item.Desc,
                startCue,
                endCue,
                takeover,
                speech = speechAtStart.Length == 0 ? speechAtEnd : speechAtStart + "|" + speechAtEnd,
                tasksAfterSettle = GameFrameTick.Count,
                combatMutedAfter = CombatTracker.Muted,
            });
            string spoken = speechAtStart + speechAtEnd;
            string speechLabel = spoken.Length == 0 ? "<silent>" : spoken;
            Console.WriteLine($"NEW seq={item.Seq} desc={item.Desc} start=[{startCue}] end=[{endCue}] takeover={takeover} speech=[{speechLabel}]");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            fixture = "final real production sources for AD659-36/37",
            invocation = "same native Evt_NotifyMovieBegin + real input block/end as baseline probe",
            offlineOnly = true,
            cases,
        }, Options), new UTF8Encoding(false));
    }

    private static void ResetState()
    {
        SubtitleSpeaker.Stop();
        StoryEvents.Stop();
        CgSpeaker.Stop();
        StorySounds.Stop();
        GameFrameTick.ResetForTests();
        H.UnpatchAll(H.Id);
        ResetGameState();
        StorySounds.SetEnabled(StoryCue.Start, true);
        StorySounds.SetEnabled(StoryCue.End, true);
        StorySounds.SetVolume(StoryCue.Start, 100);
        StorySounds.SetVolume(StoryCue.End, 100);
        StorySounds.ClearPreview();
        SubtitleSpeaker.SetEnabled(true);
        StartOutputs();
        StoryEvents.Apply(H);
        SubtitleSpeaker.Apply(H);
        CgSpeaker.TryInit(new UObject());
        CombatTracker.ResetProbe();
        A11yLog.Warnings.Clear();
        if (A11yLog.Warnings.Count != 0) throw new Exception("reset emitted warnings");
    }

    private static void ResetGameState()
    {
        BGS_EventCollectionCS.Events = new BGS_GSEventCollection();
        BGW_EnhancedInputMgrV2.Get(GSG.Context).InputMappingContextProcessor = new FInputMappingContextProcessor();
        Pause.IsBattlePaused = false;
        Pause.Loading = false;
        WkAccess.A11y.UE.WkUtils.ControlledPawn = new UObject();
        GameState.IsInGame = true;
        GameState.IsBattleMainShowing = true;
        GameState.Pages.Clear();
        MenuGate.WorldInputReady = true;
        GameWindow.Foreground = true;
        FThreading.GameThread = true;
        BGW_SettingMgrV2.Show = true;
        BGW_SettingMgrV2.Names = true;
        A11yTolk.Suppressed = false;
        A11yTolk.Lines.Clear();
        A11yTolk.Interrupts.Clear();
        A11yTolk.LastInterrupt = false;
        A11yTolk.BannerViolations = 0;
        A11yLog.Warnings.Clear();
        CombatTracker.ResetProbe();
    }

    private static void Fail(string message) => throw new Exception(message);
    private static T FailValue<T>(string message) => throw new Exception(message);

    private static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            Fail($"{what}: expected [{expected}], actual [{actual}]");
    }

    private static void True(bool condition, string what)
    {
        if (!condition) Fail(what);
    }

    private static void Sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual, string what)
    {
        var e = expected.ToArray();
        var a = actual.ToArray();
        if (!e.SequenceEqual(a))
            Fail($"{what}: expected [{string.Join("|", e)}], actual [{string.Join("|", a)}]");
    }

    private static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static float[] ReadExpected(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("missing cue", path);
        using var reader = new WaveFileReader(path);
        var source = reader.ToSampleProvider();
        if (source.WaveFormat.SampleRate != 44100) throw new InvalidDataException("unexpected reference sample rate");
        int channels = source.WaveFormat.Channels;
        if (channels != 1 && channels != 2) throw new InvalidDataException("unexpected reference channels");
        var samples = new List<float>();
        var block = new float[4096 * channels];
        int n;
        while ((n = source.Read(block, 0, block.Length)) > 0)
            for (int i = 0; i < n; i++) samples.Add(block[i]);
        int frames = samples.Count / channels;
        var stereo = new float[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            stereo[i * 2] = samples[i * channels];
            stereo[i * 2 + 1] = channels == 2 ? samples[i * channels + 1] : samples[i * channels];
        }
        return stereo;
    }

    private static float ExpectedSample(float raw, int volume)
    {
        float value = raw * (volume / 100f);
        if (float.IsNaN(value)) value = 0;
        else if (value > 1f) value = 1f;
        else if (value < -1f) value = -1f;
        return value;
    }

    private static float[] DrainAudio()
    {
        var parts = Outputs.Values.Select(DrainDevice).ToList();
        var result = new float[parts.Count == 0 ? 0 : parts.Max(p => p.Length)];
        foreach (var part in parts)
            for (int i = 0; i < part.Length; i++) result[i] += part[i];
        for (int i = 0; i < result.Length; i++) result[i] = Math.Clamp(result[i], -1, 1);
        return result;
    }

    private static float[] DrainDevice(FakeWavePlayer device)
    {
        using var bytes = new MemoryStream();
        var buffer = new byte[32768];
        for (int i = 0; i < 1000; i++)
        {
            Array.Fill(buffer, (byte)0xA5);
            int n = device.Provider!.Read(buffer, 0, buffer.Length);
            True(buffer.AsSpan(n).IndexOfAnyExcept((byte)0) < 0, "no stale tail");
            if (n == 0) break;
            bytes.Write(buffer, 0, n);
            if (i == 999) Fail("audio never drained");
        }
        byte[] raw = bytes.ToArray();
        var result = new float[raw.Length / 4];
        Buffer.BlockCopy(raw, 0, result, 0, result.Length * 4);
        return result;
    }

    private static void ExpectAudio(StoryCue cue, int volume = 100)
    {
        var actual = DrainAudio();
        var raw = cue == StoryCue.Start ? StartRaw : EndRaw;
        if (actual.Length < raw.Length)
            Fail($"{cue} PCM length expected at least {raw.Length}, actual {actual.Length}");
        for (int i = 0; i < raw.Length; i++)
        {
            float expected = ExpectedSample(raw[i], volume);
            if (Math.Abs(actual[i] - expected) > 2e-5f)
                Fail($"{cue} PCM differs at sample {i}: expected {expected:R}, actual {actual[i]:R}");
        }
        for (int i = raw.Length; i < actual.Length; i++)
            if (actual[i] != 0f) Fail($"{cue} unexpected non-zero padding at sample {i}");
    }

    private static void ExpectNoAudio()
    {
        var actual = DrainAudio();
        if (actual.Length != 0) Fail($"expected silence, actual {actual.Length} float samples");
    }

    private static void ExpectMix(params (StoryCue Cue, int Volume)[] parts)
    {
        var actual = DrainAudio();
        int length = StartRaw.Length;
        if (actual.Length < length) Fail($"mixed PCM length expected at least {length}, actual {actual.Length}");
        for (int i = 0; i < length; i++)
        {
            float expected = 0;
            foreach (var part in parts)
                expected += (part.Cue == StoryCue.Start ? StartRaw[i] : EndRaw[i]) * (part.Volume / 100f);
            expected = Math.Max(-1f, Math.Min(1f, expected));
            if (Math.Abs(actual[i] - expected) > 3e-5f)
                Fail($"mixed PCM differs at sample {i}: expected {expected:R}, actual {actual[i]:R}");
        }
        for (int i = length; i < actual.Length; i++)
            if (actual[i] != 0f) Fail($"mixed unexpected non-zero padding at sample {i}");
    }

    private static void ReadAndDiscard(int bytes)
    {
        var device = Audio ?? FailValue<FakeWavePlayer>("no audio device for partial read");
        var buffer = new byte[bytes];
        int got = device.Provider!.Read(buffer, 0, buffer.Length);
        if (got <= 0) Fail("partial read produced no audio");
    }

    private static void ExpectSpeech(string context, params string[] expected)
    {
        GameFrameTick.Dispatch();
        GameFrameTick.RequireIdle("subtitle " + context);
        Sequence(expected, A11yTolk.Lines, context + " speech");
        Equal(0, A11yTolk.BannerViolations, context + " must bypass banner backlog");
        ClearSpeech();
    }

    private static void ExpectInterrupt(string context, bool interrupt, params string[] expected)
    {
        GameFrameTick.Dispatch();
        GameFrameTick.RequireIdle("subtitle " + context);
        Sequence(expected, A11yTolk.Lines, context + " speech");
        Equal(interrupt, A11yTolk.LastInterrupt, context + " interrupt flag");
        Equal(0, A11yTolk.BannerViolations, context + " must bypass banner backlog");
        ClearSpeech();
    }

    private static void PumpIdle(string where)
    {
        GameFrameTick.Dispatch();
        GameFrameTick.RequireIdle(where);
    }

    private static void BeginMovie(int seq = 9, int movie = 1, bool block = true)
    {
        Events.Camera = seq;
        var begin = Events.Evt_NotifyMovieBegin ?? FailValue<b1.EventDelDefine.Del_Void_IntInt>("CgSpeaker did not subscribe movie begin");
        begin(seq, movie);
        if (block) Input.BeginBlockCinematicInput();
    }

    private static void EndMovie(int seq = 9, int movie = 1, bool unblock = true)
    {
        if (unblock) Input.EndBlockCinematicInput();
        Events.Camera = 0;
        var end = Events.Evt_NotifyMovieEnd ?? FailValue<b1.EventDelDefine.Del_Void_IntInt>("CgSpeaker did not subscribe movie end");
        end(seq, movie);
    }

    private static void StoryPair(int seq = 9, int movie = 1)
    {
        BeginMovie(seq, movie);
        ExpectAudio(StoryCue.Start);
        ExpectNoAudio();
        EndMovie(seq, movie);
        PumpIdle("story pair end");
        ExpectAudio(StoryCue.End);
    }

    private static void ClearSpeech()
    {
        A11yTolk.Lines.Clear();
        A11yTolk.Interrupts.Clear();
        A11yTolk.LastInterrupt = false;
    }

    private static List<string> TakeSpeech()
    {
        var lines = A11yTolk.Lines.ToList();
        ClearSpeech();
        return lines;
    }

    private static void RegisterTests()
    {
        Add("S01", "普通剧情：原生开始+真实接管一声，交还才一声，旧语音不再出现", () =>
        {
            BeginMovie();
            Equal(0, GameFrameTick.Count, "开始后不得登记轮询/延时");
            True(!A11yTolk.Lines.Any(line => line.Contains("进入剧情CG")), "旧整句不得再走读屏");
            True(CgSpeaker.IsInCg, "原生故事电影应进入CG闸");
            True(StoryEvents.IsStory(9, 1), "故事身份入集");
            True(StoryEvents.HasTakeover, "真实接管后 HasTakeover");
            True(StoryEvents.TryMovie(9, out var movie) && movie == 1, "TryMovie读回唯一影片");
            ExpectAudio(StoryCue.Start);
            ExpectNoAudio();
            EndMovie();
            Equal(1, GameFrameTick.Count, "结束后仅应有一个下一帧确认");
            ExpectNoAudio();
            PumpIdle("交还确认");
            ExpectAudio(StoryCue.End);
            ExpectNoAudio();
            True(!StoryEvents.HasTakeover && !CgSpeaker.IsInCg && !CombatTracker.Muted, "交还后状态清空");
            Sequence(Array.Empty<string>(), TakeSpeech(), "不应走读屏");
        });

        Add("S02", "重复原生回调、重复解除与重复帧确认不叠加声音", () =>
        {
            BeginMovie();
            Events.Evt_NotifyMovieBegin!(9, 1);
            Input.BeginBlockCinematicInput();
            ExpectAudio(StoryCue.Start);
            ExpectNoAudio();
            EndMovie();
            Input.EndBlockCinematicInput();
            Input.EndBlockCinematicInput();
            PumpIdle("first confirm");
            ExpectAudio(StoryCue.End);
            StoryEvents.Recheck();
            Input.EndBlockCinematicInput();
            PumpIdle("second confirm");
            ExpectNoAudio();
            Equal(0, GameFrameTick.Count, "no residual task");
        });

        Add("S03", "Boss战前与转阶段仍按原生故事接管各出一对，非故事交互表演不出声", () =>
        {
            foreach (int seq in new[] { 41, 42, 43 })
            {
                BeginMovie(seq, 2);
                ExpectAudio(StoryCue.Start);
                EndMovie(seq, 2);
                PumpIdle("boss story " + seq);
                ExpectAudio(StoryCue.End);
                True(TakeSpeech().Count == 0, "故事音不得产生旧读屏或新字幕");
            }
            foreach (int seq in new[] { 2, 20, 50 })
            {
                BeginMovie(seq, 2);
                ExpectNoAudio();
                True(!StoryEvents.IsStory(seq, 2), "交互表演不入故事集");
                EndMovie(seq, 2);
                PumpIdle("interaction " + seq);
                ExpectNoAudio();
            }
            True(TakeSpeech().Count == 0, "旧“进入剧情CG”不得在提战/阶段/交互播报");
        });

        Add("S04", "地名卡与被筛掉的原片不记账、不出声、不触发故事边界", () =>
        {
            int boundaries = 0;
            Action<int, int, bool> onBoundary = (_, _, _) => boundaries++;
            StoryMediaSignals.StoryBoundary += onBoundary;
            try
            {
                BeginMovie(0);
                BeginMovie(1);
                ExpectNoAudio();
                True(!StoryEvents.HasTakeover && !StoryEvents.IsStory(0, 1) && !StoryEvents.IsStory(1, 1), "排除项不进入接管/故事身份");
                EndMovie(0);
                EndMovie(1);
                PumpIdle("excluded ends");
                ExpectNoAudio();
                True(!CgSpeaker.IsInCg, "结束后CG闸清空");
                Equal(0, boundaries, "没有故事边界通知");
            }
            finally { StoryMediaSignals.StoryBoundary -= onBoundary; }
        });

        Add("S05", "只有原生故事请求、没有真实接管不出声；真正接管才开始", () =>
        {
            Events.Camera = 9;
            Events.Evt_NotifyMovieBegin!(9, 1);
            ExpectNoAudio();
            True(CgSpeaker.IsInCg, "movieActive仍供导航/战斗静默");
            True(!StoryEvents.HasTakeover, "还没接管，不能算已发出开始");
            Input.BeginBlockCinematicInput();
            ExpectAudio(StoryCue.Start);
            EndMovie();
            PumpIdle("return");
            ExpectAudio(StoryCue.End);
        });

        Add("S06", "嵌套两段只算一次连续接管，第一段结束不提前响，最后交还才响结束", () =>
        {
            BeginMovie(9, 1);
            ExpectAudio(StoryCue.Start);
            Events.Camera = 10;
            Events.Evt_NotifyMovieBegin!(10, 2);
            ExpectNoAudio();
            Events.Evt_NotifyMovieEnd!(9, 1);
            PumpIdle("first nested ends");
            ExpectNoAudio();
            True(CgSpeaker.IsInCg, "第二段仍在放");
            True(StoryEvents.HasTakeover, "仍处连续接管");
            True(StoryEvents.IsStory(10, 2) && !StoryEvents.IsStory(9, 1), "第一段身份已退出，第二段仍在");
            Input.EndBlockCinematicInput();
            PumpIdle("解除限制但第二段未结束");
            ExpectNoAudio();
            Events.Camera = 0;
            Events.Evt_NotifyMovieEnd!(10, 2);
            PumpIdle("last return");
            ExpectAudio(StoryCue.End);
        });

        Add("S07", "相邻两场或同一影片重进各成一对，无跨场静默/去重", () =>
        {
            StoryPair(9, 1);
            StoryPair(9, 1);
            StoryPair(11, 3);
            Equal(0, GameFrameTick.Count, "all settled");
            Equal(6, CombatTracker.Transitions, "mute/resume once per pair");
            True(!CombatTracker.Muted, "最终恢复战斗播报");
        });

        Add("S08", "交还前黑幕淡入/淡出/动画未结束都不得提前响结束", () =>
        {
            BeginMovie();
            ExpectAudio(StoryCue.Start);
            var black = new DSBlackOut();
            var page = new UIBlackOut(black);
            black.DoASetActiveBlackOut(true);
            EndMovie();
            PumpIdle("fade in");
            ExpectNoAudio();
            page.OnAnimFinish();
            PumpIdle("fully black");
            ExpectNoAudio();
            black.DoASetActiveBlackOut(false);
            PumpIdle("fade out, animation still playing");
            ExpectNoAudio();
            page.OnAnimFinish();
            PumpIdle("fade finished");
            ExpectAudio(StoryCue.End);
        });

        Add("S09", "结算、片尾、加载、死亡与战斗主界面暂离都拦住结束声", () =>
        {
            var blockPages = new[] { EnPageID.BossRushSettlement, EnPageID.BossIterationsAward, EnPageID.ChapterAward, EnPageID.EndCredits, EnPageID.LoadingAdaptor, EnPageID.Death };
            foreach (var page in blockPages)
            {
                ResetState();
                BeginMovie();
                ExpectAudio(StoryCue.Start);
                GameState.Pages.Add((int)page);
                EndMovie();
                PumpIdle("blocked by " + page);
                ExpectNoAudio();
                GameState.Pages.Remove((int)page);
                StoryEvents.PageChanged(page, false);
                PumpIdle("released " + page);
                ExpectAudio(StoryCue.End);
            }
            ResetState();
            BeginMovie();
            ExpectAudio(StoryCue.Start);
            GameState.IsBattleMainShowing = false;
            EndMovie();
            PumpIdle("not battle main");
            ExpectNoAudio();
            GameState.IsBattleMainShowing = true;
            StoryEvents.Recheck();
            PumpIdle("battle main back");
            ExpectAudio(StoryCue.End);
        });

        Add("S10", "暂停事件和未登记Move/失焦/死亡不会交出结束，条件恢复才响一次", () =>
        {
            BeginMovie();
            ExpectAudio(StoryCue.Start);
            Pause.Loading = true;
            EndMovie();
            PumpIdle("paused");
            ExpectNoAudio();
            Pause.Loading = false;
            Input.Move.RefreshSubsystem(false);
            StoryEvents.Recheck();
            PumpIdle("move unregistered");
            ExpectNoAudio();
            Input.Move.RefreshSubsystem(true);
            PumpIdle("move registered asynchronously");
            ExpectAudio(StoryCue.End);
            Equal(0, GameFrameTick.Count, "settled");

            ResetState();
            BeginMovie();
            ExpectAudio(StoryCue.Start);
            EndMovie();
            GameWindow.Foreground = false;
            Input.Move.RefreshSubsystem(true);
            PumpIdle("background pump");
            ExpectNoAudio();
            GameWindow.Foreground = true;
            StoryEvents.Recheck();
            PumpIdle("foreground");
            ExpectAudio(StoryCue.End);
        });

        Add("S11", "MovieSystem提前交镜头：无需等后到的电影结束，一次结束；迟到结束不重响", () =>
        {
            BeginMovie();
            ExpectAudio(StoryCue.Start);
            Input.EndBlockCinematicInput();
            new BGS_MovieSystem().ConvertToNoCameraMovie(new MovieInstance(9, 1));
            PumpIdle("giveback");
            ExpectAudio(StoryCue.End);
            Events.Evt_NotifyMovieEnd!(9, 1);
            PumpIdle("late native end");
            ExpectNoAudio();
            True(!StoryEvents.IsStory(9, 1) && !CgSpeaker.IsInCg, "identity retired");
        });

        Add("S14", "菜单/界面输入未就绪时不提前交还，退出遮挡后一次结束", () =>
        {
            BeginMovie();
            ExpectAudio(StoryCue.Start);
            MenuGate.WorldInputReady = false;
            EndMovie();
            PumpIdle("mod menu open");
            ExpectNoAudio();
            MenuGate.WorldInputReady = true;
            StoryEvents.Recheck();
            PumpIdle("menu closed");
            ExpectAudio(StoryCue.End);
            Equal(0, GameFrameTick.Count, "settled");
        });

        Add("S15", "后台开始不响，故事仍在屏上且回到前台时才补开始，随后正常交还结束成对", () =>
        {
            GameWindow.Foreground = false;
            BeginMovie();
            ExpectNoAudio();
            True(StoryEvents.HasTakeover && CgSpeaker.IsInCg, "takeover remembered while background");
            GameWindow.Foreground = true;
            StoryEvents.Recheck();
            ExpectAudio(StoryCue.Start);
            ExpectNoAudio();
            EndMovie();
            PumpIdle("deferred start then return");
            ExpectAudio(StoryCue.End);
            True(!StoryEvents.HasTakeover && !CombatTracker.Muted, "cleared after pair");
        });

        Add("S16", "全程后台的无开始接管在回到前台后只清状态，不得补单一结束声", () =>
        {
            GameWindow.Foreground = false;
            BeginMovie();
            ExpectNoAudio();
            True(StoryEvents.HasTakeover, "session pending");
            EndMovie();
            PumpIdle("ending while background");
            ExpectNoAudio();
            True(StoryEvents.HasTakeover, "cannot confirm return in background");
            GameWindow.Foreground = true;
            StoryEvents.Recheck();
            PumpIdle("foreground after story finished");
            ExpectNoAudio();
            True(!StoryEvents.HasTakeover && !CgSpeaker.IsInCg && !CombatTracker.Muted, "silently retired without lone end");
        });

        Add("S12", "MovieSystem通知全部终止/Reset清空接管并在下一场重新计对", () =>
        {
            BeginMovie();
            ExpectAudio(StoryCue.Start);
            Events.Evt_TerminateAllMovies!();
            PumpIdle("terminate");
            ExpectNoAudio();
            True(!CgSpeaker.IsInCg && !StoryEvents.HasTakeover && !CombatTracker.Muted, "terminate full reset");
            BeginMovie(10, 2);
            ExpectAudio(StoryCue.Start);
            CgSpeaker.Reset("map");
            PumpIdle("reset");
            ExpectNoAudio();
            True(!StoryEvents.HasTakeover, "reset clears");
            StoryEvents.Reset();
            StoryPair(12, 4);
        });

        Add("S13", "原生故事状态刷新现有战斗静默；媒体实际播放也静默，结束后恢复", () =>
        {
            True(!CombatTracker.Muted, "initial");
            BeginMovie();
            True(CombatTracker.Muted, "movie starts mute");
            ExpectAudio(StoryCue.Start);
            EndMovie();
            PumpIdle("end");
            True(!CombatTracker.Muted, "returned unmuted");
            ExpectAudio(StoryCue.End);
            CombatTracker.ResetProbe();

            var chapter = new UIChapterMovie();
            chapter.ChapterMovieData.OpenSource.Value = EOpenSource.ChapterMovie;
            chapter.BinkEDMoviePlayTargetMovieNowWithResObj();
            ExpectAudio(StoryCue.Start);
            True(CombatTracker.Muted && CgSpeaker.IsInCg && StoryEvents.MediaActive, "media mute/gate");
            chapter.EDMovieDoEnd();
            PumpIdle("chapter ended");
            ExpectAudio(StoryCue.End);
            True(!CombatTracker.Muted && !CgSpeaker.IsInCg && !StoryEvents.MediaActive, "media unmute/gate");
        });

        Add("M01", "回忆/手动回看不触发；ChapterMovie与Ending的原生Bink实际播放各起一段接管", () =>
        {
            var past = new UIChapterMovie();
            past.ChapterMovieData.OpenSource.Value = EOpenSource.PastMemory;
            past.BinkEDMoviePlayTargetMovieNowWithResObj();
            ExpectNoAudio();
            True(!StoryEvents.MediaActive && !StoryEvents.HasTakeover && !CgSpeaker.IsInCg, "PastMemory excluded");
            past.EDMovieDoEnd();
            PumpIdle("past ended");
            ExpectNoAudio();

            var chapter = new UIChapterMovie();
            chapter.ChapterMovieData.OpenSource.Value = EOpenSource.ChapterMovie;
            chapter.BinkEDMoviePlayTargetMovieNowWithResObj("/Movies/Story.bk2");
            ExpectAudio(StoryCue.Start);
            True(StoryEvents.MediaActive && StoryEvents.HasTakeover && CgSpeaker.IsInCg, "chapter confirmed active");
            chapter.EDMovieDoEnd();
            PumpIdle("chapter end");
            ExpectAudio(StoryCue.End);
            True(!StoryEvents.MediaActive && !StoryEvents.HasTakeover && !CgSpeaker.IsInCg, "chapter cleared");

            var ending = new UIChapterMovie();
            ending.ChapterMovieData.OpenSource.Value = EOpenSource.Ending;
            ending.BinkEDMoviePlayTargetMovieNowWithResObj("/Movies/Ending.bk2");
            ExpectAudio(StoryCue.Start);
            ending.OnUIPageDestructImpl();
            PumpIdle("ending destroyed");
            ExpectAudio(StoryCue.End);
            True(!StoryEvents.MediaActive, "ending cleared");
        });

        Add("M02", "章节异步媒体：只缓存未播放不算，真实Player成功读数才确认；再次Seek不重复起音", () =>
        {
            var chapter = new UIChapterMovie();
            chapter.ChapterMovieData.OpenSource.Value = EOpenSource.ChapterMovie;
            chapter.EDMoviePlayTargetMovieNowWithResObj(new UnrealEngine.MediaAssets.UFileMediaSource());
            ExpectNoAudio();
            True(!StoryEvents.MediaActive && !StoryEvents.HasTakeover && !CgSpeaker.IsInCg, "prepared only must not confirm");
            chapter.Player.Playing = true;
            UGSE_UMGFuncLib.IsMediaBeginPlay(chapter.Player);
            ExpectAudio(StoryCue.Start);
            True(StoryEvents.MediaActive && StoryEvents.HasTakeover, "confirmed by actual playing read");
            chapter.OnSeekComplete();
            ExpectNoAudio();
            chapter.OnSeekComplete();
            ExpectNoAudio();
            chapter.EDMovieDoEnd();
            PumpIdle("chapter async end");
            ExpectAudio(StoryCue.End);
        });

        Add("M03", "同页换片先结束旧片并再次确认新片，但连续接管只起一声；最终销毁只结一声", () =>
        {
            var chapter = new UIChapterMovie();
            chapter.ChapterMovieData.OpenSource.Value = EOpenSource.ChapterMovie;
            chapter.BinkEDMoviePlayTargetMovieNowWithResObj("/Movies/A.bk2");
            ExpectAudio(StoryCue.Start);
            chapter.OnSeekComplete();
            ExpectNoAudio();
            chapter.EDMoviePlayTargetMovieNowWithResObj(new UnrealEngine.MediaAssets.UFileMediaSource());
            ExpectNoAudio();
            True(StoryEvents.MediaActive && StoryEvents.HasTakeover, "new film active on same page");
            chapter.EDMovieDoEnd();
            PumpIdle("changed film end");
            ExpectAudio(StoryCue.End);
            chapter.OnUIPageDestructImpl();
            PumpIdle("duplicate destruction");
            ExpectNoAudio();
            Equal(0, GameFrameTick.Count, "settled");
        });

        Add("M04", "序列Bink仅缓存不确认；收到播放请求后才确认缓存路径并起音", () =>
        {
            var seq = new UISeqMediaPlayer();
            seq.BinkEDMovieCacheTargetMovieNowWithResObj("/Movies/Seq/Mock.bk2");
            ExpectNoAudio();
            True(!StoryEvents.MediaActive && !StoryEvents.HasTakeover && !CgSpeaker.IsInCg, "cache is not playback");
            seq.OnSeqMediaPlayerRequestPlay();
            ExpectAudio(StoryCue.Start);
            True(StoryEvents.MediaActive && StoryEvents.HasTakeover, "request play became confirmed playback");
            seq.EDMovieDoEnd();
            PumpIdle("sequence end");
            ExpectAudio(StoryCue.End);
            True(!StoryEvents.MediaActive && !CgSpeaker.IsInCg, "sequence cleared");
        });

        Add("M05", "序列异步播放：别的Player或未真正播放均不确认，匹配且IsPlaying为真才确认，重复读数不重响", () =>
        {
            var seq = new UISeqMediaPlayer();
            seq.EDMovieCacheTargetMovieNowWithResObj(new UnrealEngine.MediaAssets.UFileMediaSource());
            seq.OnSeqMediaPlayerRequestPlay();
            ExpectNoAudio();
            var requested = seq.Player;
            var unrelated = new MediaPlayer { Playing = true };
            unrelated.IsPlaying();
            UGSE_UMGFuncLib.IsMediaBeginPlay(unrelated);
            ExpectNoAudio();
            True(!StoryEvents.MediaActive && !StoryEvents.HasTakeover, "unrelated player must not confirm");
            requested.Playing = true;
            UGSE_UMGFuncLib.IsMediaBeginPlay(requested);
            ExpectAudio(StoryCue.Start);
            True(StoryEvents.MediaActive, "native media begin confirmed");
            requested.IsPlaying();
            UGSE_UMGFuncLib.IsMediaBeginPlay(requested);
            ExpectNoAudio();
            seq.EDMovieDoEnd();
            PumpIdle("async sequence end");
            ExpectAudio(StoryCue.End);
        });

        Add("M06", "序列请求后、确认前被EDMovieStop或换Player的旧对象迟到读数不得冒报", () =>
        {
            var seq = new UISeqMediaPlayer();
            var requested = seq.Player;
            seq.EDMovieCacheTargetMovieNowWithResObj(new UnrealEngine.MediaAssets.UFileMediaSource());
            seq.OnSeqMediaPlayerRequestPlay();
            ExpectNoAudio();
            seq.Player = new MediaPlayer();
            requested.Playing = true;
            requested.IsPlaying();
            UGSE_UMGFuncLib.IsMediaBeginPlay(requested);
            ExpectNoAudio();
            True(!StoryEvents.MediaActive && !StoryEvents.HasTakeover, "detached player cannot confirm");
            seq.Player = requested;
            seq.EDMovieStop();
            requested.IsPlaying();
            UGSE_UMGFuncLib.IsMediaBeginPlay(requested);
            ExpectNoAudio();
            seq.EDMovieDoEnd();
            PumpIdle("stopped pending");
            ExpectNoAudio();
            True(!StoryEvents.HasTakeover && !CgSpeaker.IsInCg, "skip left no takeover");
        });

        Add("M07", "同一页换Player后恢复匹配：只有当前Player读数才确认已缓存的序列", () =>
        {
            var seq = new UISeqMediaPlayer();
            var requested = seq.Player;
            seq.EDMovieCacheTargetMovieNowWithResObj(new UnrealEngine.MediaAssets.UFileMediaSource());
            seq.OnSeqMediaPlayerRequestPlay();
            var replacement = new MediaPlayer();
            seq.Player = replacement;
            requested.Playing = true;
            requested.IsPlaying();
            UGSE_UMGFuncLib.IsMediaBeginPlay(requested);
            ExpectNoAudio();
            True(!StoryEvents.MediaActive, "old player rejected while page now points elsewhere");
            seq.Player = requested;
            requested.IsPlaying();
            ExpectAudio(StoryCue.Start);
            seq.EDMovieStop();
            PumpIdle("accepted then ended");
            ExpectAudio(StoryCue.End);
        });

        Add("M08", "媒体页关闭/销毁：先移除页面身份，操作权与暂停闸满足后只结一声，迟到关闭不重响", () =>
        {
            var seq = new UISeqMediaPlayer();
            seq.BinkEDMovieCacheTargetMovieNowWithResObj("/Movies/Seq/Close.bk2");
            seq.OnSeqMediaPlayerRequestPlay();
            ExpectAudio(StoryCue.Start);
            Pause.IsBattlePaused = true;
            StoryEvents.PageChanged(EnPageID.SeqMediaPlayer, false);
            PumpIdle("page closed while paused");
            ExpectNoAudio();
            True(!StoryEvents.MediaActive, "page close removes media identity");
            Pause.IsBattlePaused = false;
            StoryEvents.Recheck();
            PumpIdle("pause cleared");
            ExpectAudio(StoryCue.End);
            seq.EDMovieDoEnd();
            seq.OnUIPageDestructImpl();
            PumpIdle("late close");
            ExpectNoAudio();
        });

        Add("M09", "章节与序列重叠只算一段接管，逐个结束且最后一个关闭才响结束", () =>
        {
            var chapter = new UIChapterMovie();
            chapter.ChapterMovieData.OpenSource.Value = EOpenSource.ChapterMovie;
            chapter.BinkEDMoviePlayTargetMovieNowWithResObj("/Movies/Ch.bk2");
            ExpectAudio(StoryCue.Start);
            var seq = new UISeqMediaPlayer();
            seq.BinkEDMovieCacheTargetMovieNowWithResObj("/Movies/Seq/Overlap.bk2");
            seq.OnSeqMediaPlayerRequestPlay();
            ExpectNoAudio();
            True(StoryEvents.MediaActive && CgSpeaker.IsInCg, "both active");
            chapter.EDMovieDoEnd();
            PumpIdle("chapter ends first");
            ExpectNoAudio();
            True(StoryEvents.MediaActive && CgSpeaker.IsInCg, "sequence keeps gate");
            seq.OnUIPageDestructImpl();
            PumpIdle("sequence last ends");
            ExpectAudio(StoryCue.End);
            True(!StoryEvents.MediaActive && !CgSpeaker.IsInCg, "both cleared");
        });

        Add("M10", "Media事实全链：原生开始/选中/确认/Seek/结束及Reset的顺序和参数", () =>
        {
            using var spy = new SignalLog();
            BeginMovie(9, 1);
            ExpectAudio(StoryCue.Start);
            EndMovie(9, 1);
            Sequence(new[] { "Boundary:9:1:True", "Closed:9:1", "Boundary:9:1:False" }, spy.Log.ToArray(), "native story signals");
            PumpIdle("story signals end");
            ExpectAudio(StoryCue.End);
            spy.Log.Clear();

            var chapter = new UIChapterMovie();
            chapter.ChapterMovieData.OpenSource.Value = EOpenSource.ChapterMovie;
            chapter.BinkEDMoviePlayTargetMovieNowWithResObj("/Movies/SignalA.bk2");
            ExpectAudio(StoryCue.Start);
            Equal("/Movies/SignalA.bk2", spy.LastChapterAsset, "chapter asset passed through");
            chapter.OnSeekComplete();
            chapter.EDMovieDoEnd();
            PumpIdle("chapter signals");
            ExpectAudio(StoryCue.End);
            Sequence(new[] { "ChapterConfirmed:UIChapterMovie:/Movies/SignalA.bk2", "FilmSeeked:UIChapterMovie", "ChapterEnded:UIChapterMovie" }, spy.Log.ToArray(), "chapter signals");
            spy.Log.Clear();

            var seq = new UISeqMediaPlayer();
            seq.BinkEDMovieCacheTargetMovieNowWithResObj("/Movies/Seq/SignalB.bk2");
            seq.OnSeqMediaPlayerRequestPlay();
            ExpectAudio(StoryCue.Start);
            seq.EDMovieDoEnd();
            PumpIdle("sequence signals");
            ExpectAudio(StoryCue.End);
            Sequence(new[] { "SequenceConfirmed:UISeqMediaPlayer:/Movies/Seq/SignalB.bk2", "ChapterEnded:UISeqMediaPlayer" }, spy.Log.ToArray(), "sequence signals");
            spy.Log.Clear();
            StoryEvents.PageChanged(EnPageID.Story, true);
            Sequence(new[] { "Page:Story:True" }, spy.Log.ToArray(), "page signal");
            spy.Log.Clear();
            StoryEvents.Reset();
            True(spy.Log.Contains("Reset"), "reset signal delivered");
        });

        Add("M11", "广播隔离：EnteredGame/Pause变化可达多个观察者，单个观察者异常不阻断其他观察者或游戏回调", () =>
        {
            int entered = 0, pauses = 0;
            bool? lastPause = null;
            Action badEntered = () => throw new InvalidOperationException("observer isolated");
            Action<bool> watchPause = value => { pauses++; lastPause = value; };
            StoryMediaSignals.EnteredGame += badEntered;
            Action goodEntered = () => entered++;
            StoryMediaSignals.EnteredGame += goodEntered;
            StoryMediaSignals.ChapterPauseChanged += watchPause;
            try
            {
                StoryMediaSignals.NotifyEnteredGame();
                StoryMediaSignals.NotifyChapterPauseChanged(true);
                StoryMediaSignals.NotifyChapterPauseChanged(false);
                Equal(1, entered, "second EnteredGame observer still called");
                Equal(2, pauses, "pause observers");
                Equal(false, lastPause, "last pause value");
                True(A11yLog.Warnings.Any(x => x.Contains("entered-game")), "throwing observer recorded, not rethrown");
            }
            finally
            {
                StoryMediaSignals.EnteredGame -= badEntered;
                StoryMediaSignals.EnteredGame -= goodEntered;
                StoryMediaSignals.ChapterPauseChanged -= watchPause;
            }
        });

        Add("J01", "剧情菜单连接实际两条音轨，静音可试听，收回试听不打断另一条", () =>
        {
            StoryCueMenu.Bind(new StoryCuePort());
            try
            {
                StoryCueMenu.SetEnabled(StoryMenuCue.Start, false);
                StoryCueMenu.SetVolume(StoryMenuCue.Start, 30);
                StorySounds.Play(StoryCue.Start);
                ExpectNoAudio();
                StoryCueMenu.Preview(StoryMenuCue.Start);
                ExpectAudio(StoryCue.Start, 30);
                StorySounds.Play(StoryCue.End);
                StoryCueMenu.Preview(StoryMenuCue.Start);
                StoryCueMenu.StopPreview();
                ExpectAudio(StoryCue.End);
                True(!StorySounds.IsEnabled(StoryCue.Start) && StorySounds.Volume(StoryCue.End)==100, "independent");
            }
            finally { StoryCueMenu.Bind(null); }
        });
        Add("J02", "同程序集重建设置时移除旧关闭项，字幕恢复默认开启", () =>
        {
            SubtitleSpeaker.SetEnabled(false);
            CaptionSettings.Register(new SettingGroup { Name = "字幕与口述" });
            True(SubtitleSpeaker.Enabled, "reset on reload");
        });
        Add("D01", "随包两份真实WAV的字节数/哈希与各自独立身份核对", () =>
        {
            string start = Path.Combine(ModRoot, "sounds", "cine_start.wav");
            string end = Path.Combine(ModRoot, "sounds", "cine_end.wav");
            Equal(130580L, new FileInfo(start).Length, "start bytes");
            Equal(130580L, new FileInfo(end).Length, "end bytes");
            Equal(StartSha, Sha256(start), "start sha256");
            Equal(EndSha, Sha256(end), "end sha256");
            True(StartSha != EndSha && !StartRaw.SequenceEqual(EndRaw), "start/end are distinct recordings");
            Equal(65268 * 2, StartRaw.Length, "start stereo frame count");
            Equal(65268 * 2, EndRaw.Length, "end stereo frame count");
        });

        Add("D02", "默认两声开、100音量；各播一次得到真实完整波形，无旧TTS", () =>
        {
            True(StorySounds.IsEnabled(StoryCue.Start) && StorySounds.IsEnabled(StoryCue.End), "defaults on");
            Equal(100, StorySounds.Volume(StoryCue.Start), "start default volume");
            Equal(100, StorySounds.Volume(StoryCue.End), "end default volume");
            ExpectNoAudio();
            True(Audio == null, "no device before first cue");
            StorySounds.Play(StoryCue.Start);
            True(Audio != null && Audio.PlayCalls == 1 && Audio.InitCalls == 1, "start opens WaveOut");
            ExpectAudio(StoryCue.Start);
            StorySounds.Play(StoryCue.End);
            Equal(1, Audio!.PlayCalls, "end opens its own output");
            ExpectAudio(StoryCue.End);
            ExpectNoAudio();
            Equal(0, A11yTolk.Lines.Count, "audio path never speaks text");
            True(A11yTolk.BannerViolations == 0, "no passive speech misuse");
        });

        Add("D03", "两声可分别调50%/25%，输出的每个采样与对应WAV乘增益一致", () =>
        {
            StorySounds.SetVolume(StoryCue.Start, 50);
            StorySounds.SetVolume(StoryCue.End, 25);
            Equal(50, StorySounds.Volume(StoryCue.Start), "start stored");
            Equal(25, StorySounds.Volume(StoryCue.End), "end stored");
            StorySounds.Play(StoryCue.Start);
            ExpectAudio(StoryCue.Start, 50);
            StorySounds.Play(StoryCue.End);
            ExpectAudio(StoryCue.End, 25);
            True(DrainAudio().Length == 0, "both physically exhausted");
        });

        Add("D04", "单路关闭只静该路、动态停已播声部；重新开启另一路可独立播", () =>
        {
            StorySounds.SetEnabled(StoryCue.Start, false);
            StorySounds.Play(StoryCue.Start);
            ExpectNoAudio();
            True(Audio == null, "disabled cue never restarts playback");
            StorySounds.Play(StoryCue.End);
            ExpectAudio(StoryCue.End);
            StorySounds.SetEnabled(StoryCue.End, false);
            StorySounds.Play(StoryCue.End);
            ExpectNoAudio();
            StorySounds.SetEnabled(StoryCue.Start, true);
            StorySounds.Play(StoryCue.Start);
            ReadAndDiscard(4096);
            StorySounds.SetEnabled(StoryCue.Start, false);
            ExpectNoAudio();
            StorySounds.SetEnabled(StoryCue.Start, true);
            StorySounds.Play(StoryCue.Start);
            ExpectAudio(StoryCue.Start);
        });

        Add("D05", "音量夹到0..100；0档不建声道/不出声，调到0立刻清掉正在播的该路", () =>
        {
            StorySounds.SetVolume(StoryCue.Start, -25);
            Equal(0, StorySounds.Volume(StoryCue.Start), "lower clamp");
            StorySounds.Play(StoryCue.Start);
            ExpectNoAudio();
            True(Audio == null, "zero volume never restarts playback");
            StorySounds.SetVolume(StoryCue.Start, 180);
            Equal(100, StorySounds.Volume(StoryCue.Start), "upper clamp");
            StorySounds.SetVolume(StoryCue.End, 0);
            Equal(0, StorySounds.Volume(StoryCue.End), "end zero");
            StorySounds.SetVolume(StoryCue.Start, 100);
            StorySounds.Play(StoryCue.Start);
            ReadAndDiscard(4096);
            StorySounds.SetVolume(StoryCue.Start, 0);
            ExpectNoAudio();
            StorySounds.SetVolume(StoryCue.Start, 100);
            StorySounds.Play(StoryCue.Start);
            ExpectAudio(StoryCue.Start, 100);
        });

        Add("D06", "预览忽略禁音但尊重音量，只占独立试听声道；清试听不碰世界路线，重复预览换下一条", () =>
        {
            StorySounds.SetEnabled(StoryCue.Start, false);
            StorySounds.Play(StoryCue.Start, preview: true);
            True(Audio != null, "disabled cue still previews");
            ExpectAudio(StoryCue.Start);
            StorySounds.SetEnabled(StoryCue.Start, true);
            StorySounds.SetVolume(StoryCue.End, 25);

            StorySounds.Play(StoryCue.Start);
            StorySounds.Play(StoryCue.End, preview: true);
            ExpectMix((StoryCue.Start, 100), (StoryCue.End, 25));

            StorySounds.Play(StoryCue.Start, preview: true);
            StorySounds.Play(StoryCue.End, preview: true);
            ExpectAudio(StoryCue.End, 25);

            StorySounds.Play(StoryCue.Start);
            StorySounds.Play(StoryCue.End, preview: true);
            StorySounds.ClearPreview();
            ExpectAudio(StoryCue.Start);
            ExpectNoAudio();
            StorySounds.SetVolume(StoryCue.Start, 0);
            StorySounds.Play(StoryCue.Start, preview: true);
            ExpectNoAudio();
        });

        Add("D07", "Stop停两路与试听、释放设备、保留配置；停后可重新开且不叠声部", () =>
        {
            StorySounds.SetVolume(StoryCue.Start, 50);
            StorySounds.SetEnabled(StoryCue.End, false);
            StorySounds.Play(StoryCue.Start);
            StorySounds.Play(StoryCue.End, preview: true);
            var first = Audio ?? FailValue<FakeWavePlayer>("no device");
            ReadAndDiscard(4096);
            StorySounds.Stop();
            ExpectNoAudio();
            ResidentAudio.Stop();
            Equal(1, first.DisposeCalls, "device disposed once");
            Equal(PlaybackState.Stopped, first.PlaybackState, "stopped state");
            ExpectNoAudio();
            True(StorySounds.Volume(StoryCue.Start) == 50 && !StorySounds.IsEnabled(StoryCue.End), "settings retained across Stop");
            StorySounds.Stop();
            ResidentAudio.Stop();
            Equal(1, first.DisposeCalls, "idempotent Stop");
            StartOutputs();
            StorySounds.Play(StoryCue.End);
            ExpectNoAudio();
            StorySounds.Play(StoryCue.Start);
            True(!ReferenceEquals(first, Audio) && Audio!.InitCalls == 1 && Audio.PlayCalls == 1, "fresh device on reopen");
            ExpectAudio(StoryCue.Start, 50);
        });

        Add("D08", "Init可重复调用：重读同一对文件、清调正在播的声部，不自动播放也不改配置", () =>
        {
            StorySounds.SetVolume(StoryCue.End, 25);
            StorySounds.Play(StoryCue.End);
            var first = Audio ?? FailValue<FakeWavePlayer>("no device");
            ReadAndDiscard(4096);
            StorySounds.Init(ModRoot);
            Equal(1, first.DisposeCalls, "cue reload releases old device");
            ExpectNoAudio();
            True(ReferenceEquals(Audio, first) && first.PlayCalls == 1, "Init must not create/autoplay another device");
            Equal(25, StorySounds.Volume(StoryCue.End), "settings survive re-init");
            StorySounds.Play(StoryCue.End);
            ExpectAudio(StoryCue.End, 25);
            StorySounds.Init(ModRoot);
            StorySounds.Init(ModRoot);
            ExpectNoAudio();
            Equal(0, A11yTolk.Lines.Count, "audio Init stays silent");
        });

        Add("E01", "CaptionSettings.Register：稳定键speech.subtitles，默认开，读写实际指向SubtitleSpeaker，重复注册幂等", () =>
        {
            var group = new SettingGroup { Name = "字幕与口述" };
            CaptionSettings.Register(group);
            CaptionSettings.Register(group);
            Equal(1, group.Items.Count, "registered once");
            var def = group.Items[0];
            Equal("speech.subtitles", def.Key, "stable key");
            Equal(SettingKind.Bool, def.Kind, "bool kind");
            True(def.DefaultBool, "default on");
            Equal("字幕与口述", group.Name, "caller owns the shared group; no duplicate menu");
            True(def.ReadBool!(), "reads current enabled");
            def.ApplyBool!(false);
            True(!SubtitleSpeaker.Enabled && !def.ReadBool!(), "write goes to real speaker");
            def.ApplyBool!(true);
            True(SubtitleSpeaker.Enabled && def.ReadBool!(), "re-enable");
            Equal("开启", def.OnText, "on label");
            Equal("关闭", def.OffText, "off label");
        });

        Add("C01", "对白只在可见提交后合并读一次；重复通知不重复，新的显示动作即使同文也重新读", () =>
        {
            var page = new UIStory();
            var line = new Caption("甲", "<em>上句</>\n[风声] 下句");
            page.Show(line);
            page.Show(line);
            ExpectInterrupt("same action", true, "甲，上句\n[风声] 下句");
            page.Show(line with { });
            ExpectInterrupt("new action identical words", true, "甲，上句\n[风声] 下句");
            True(SubtitleSpeaker.Observing, "dialogue and movie hooks installed");
        });

        Add("C02", "说话人姓名在画面上被隐藏时不读旧名字；恢复显示后才连同当前名字读", () =>
        {
            var page = new UIStory();
            page.Show(new Caption("乙", "名字预热"));
            ExpectSpeech("prime stale name", "乙，名字预热");
            BGW_SettingMgrV2.Names = false;
            page.Show(new Caption("乙", "隐藏人名"));
            ExpectSpeech("hidden speaker must not leak stale widget text", "隐藏人名");
            BGW_SettingMgrV2.Names = true;
            page.Show(new Caption("丙", "恢复显示"));
            ExpectSpeech("speaker visible again", "丙，恢复显示");
        });

        Add("C03", "无署名只读正文；纯标记或空白不读；不凭角色名/作品名拼句", () =>
        {
            var page = new UIStory();
            page.Show(new Caption("", "没有署名"));
            ExpectSpeech("no speaker", "没有署名");
            page.Show(new Caption("甲", "<i></>"));
            ExpectSpeech("markup-only empty");
            page.Show(new Caption("甲", "   \n\t "));
            ExpectSpeech("whitespace-only empty");
            True(A11yTolk.Lines.Count == 0, "nothing invented");
        });

        Add("C04", "电影SRT：同cue刷新一次、换idx同文再读、完成后同cue可重播、同idx换时段是新cue", () =>
        {
            var page = new UIStory();
            var movie = new VISubfixItem(page);
            var srt = new Srt(7, "乙", "影片");
            movie.ShowSubfixSrt(srt);
            movie.ShowSubfixSrt(srt);
            ExpectInterrupt("same SRT refresh", true, "乙，影片");
            movie.ShowSubfixSrt(srt with { IDX = 8 });
            ExpectInterrupt("new index identical text", true, "乙，影片");
            movie.CompleteSubfix();
            movie.ShowSubfixSrt(srt with { IDX = 8 });
            ExpectInterrupt("replay after complete", true, "乙，影片");
            movie.ShowSubfixSrt(srt with { IDX = 8, StartTime = 30, EndTime = 2000 });
            ExpectInterrupt("same index another interval", true, "乙，影片");
            movie.CompleteSubfix();
            ExpectSpeech("hide event has no speech of its own");
        });

        Add("C05", "换图/世界边界令待交付字幕失效；新场次重新读，不借用旧状态", () =>
        {
            var page = new UIStory();
            page.Show(new Caption("甲", "将被作废"));
            SubtitleSpeaker.Invalidate();
            ExpectSpeech("invalidated pending");
            page.Show(new Caption("甲", "作废后重说"));
            ExpectSpeech("fresh after invalidate", "甲，作废后重说");
        });

        Add("C06", "设置预览/非UIStory控件复用同一类组件时不读对白", () =>
        {
            var preview = new VISubfixItem(new GSUIPage());
            preview.ShowSubfixSrt(new Srt(7, "乙", "预览影片"));
            ExpectSpeech("settings preview not owned by UIStory");
            True(SubtitleSpeaker.Observing, "test hooks remain installed");
        });

        Add("C07", "游戏原生字幕显示关闭不读；重新开启后新的可见行恢复读取", () =>
        {
            var page = new UIStory();
            var line = new Caption("甲", "游戏关字幕");
            BGW_SettingMgrV2.Show = false;
            page.Show(line);
            ExpectSpeech("game subtitle setting off");
            BGW_SettingMgrV2.Show = true;
            page.Show(line);
            ExpectSpeech("game subtitle setting restored", "甲，游戏关字幕");
        });

        Add("C08", "F3字幕朗读关闭只静文字并丢掉待播；重新开启后新显示可读", () =>
        {
            var page = new UIStory();
            page.Show(new Caption("甲", "关闭前待播"));
            SubtitleSpeaker.SetEnabled(false);
            ExpectSpeech("pending discarded by toggle off");
            page.Show(new Caption("甲", "关着不读"));
            ExpectSpeech("disabled reads nothing");
            SubtitleSpeaker.SetEnabled(true);
            page.Show(new Caption("甲", "重新开启可读"));
            ExpectSpeech("enabled again", "甲，重新开启可读");
        });

        Add("C09", "页面隐藏时只保留待播、不轮询；真正显示激活时读一次，刷新同一行不重读", () =>
        {
            var page = new UIStory();
            var line = new Caption("甲", "<em>上句</>\n[风声] 下句");
            page.Active = false;
            page.GetRootUserWidget().Visible = false;
            page.Show(line);
            ExpectSpeech("hidden page waits without polling");
            Equal(0, GameFrameTick.Count, "held line must not reschedule itself");
            page.GetRootUserWidget().Visible = true;
            page.Active = true;
            SubtitleSpeaker.PageChanged(true);
            ExpectSpeech("first line on activation", "甲，上句\n[风声] 下句");
            SubtitleSpeaker.PageChanged(true);
            page.Show(line);
            ExpectSpeech("same delivered receipt does not replay");
        });

        Add("C10", "已销毁或不可见的字幕控件不读；未销毁的新控件恢复后正常提交", () =>
        {
            var page = new UIStory();
            var movie = new VISubfixItem(page);
            var srt = new Srt(7, "乙", "影片");
            movie.GetRootUserWidget().IsDestroyed = true;
            movie.ShowSubfixSrt(srt);
            ExpectSpeech("destroyed widget");
            movie.GetRootUserWidget().IsDestroyed = false;
            movie.ShowSubfixSrt(srt with { IDX = 8 });
            ExpectSpeech("live replacement", "乙，影片");
            movie.ShowSubfixSrt(srt with { IDX = 9 });
            movie.SubfixHiddenForTests();
            ExpectSpeech("hidden subtitle item");
        });

        Add("C11", "失焦、非游戏线程不读；恢复后新显示正常读，不把命令当内容", () =>
        {
            var page = new UIStory();
            var line = new Caption("甲", "前台限定");
            GameWindow.Foreground = false;
            page.Show(line);
            ExpectSpeech("unfocused");
            GameWindow.Foreground = true;
            FThreading.GameThread = false;
            page.Show(line);
            ExpectSpeech("background thread");
            FThreading.GameThread = true;
            page.Show(line);
            ExpectSpeech("restored focus/thread", "甲，前台限定");
        });

        Add("C12", "加载/确认/三选一原生模态页遮挡期间不读，关闭后恢复", () =>
        {
            foreach (var modal in new[] { EnPageID.LoadingAdaptor, EnPageID.Confirm, EnPageID.ConfirmThree })
            {
                GameState.Pages.Add((int)modal);
                var page = new UIStory();
                page.Show(new Caption("甲", "被模态页遮住"));
                ExpectSpeech("blocked by " + modal);
                GameState.Pages.Remove((int)modal);
                page.Show(new Caption("甲", "解除遮挡"));
                ExpectSpeech("restored after " + modal, "甲，解除遮挡");
            }
        });

        Add("C13", "读屏被抑制时新写入替换旧待播并取消；解除后只读之后真正的新显示", () =>
        {
            var page = new UIStory();
            var line = new Caption("甲", "<em>上句</>\n[风声] 下句");
            page.Show(new Caption("甲", "等待提交"));
            A11yTolk.Suppressed = true;
            page.Show(new Caption("乙", "菜单中替换"));
            ExpectSpeech("suppressed replacement");
            A11yTolk.Suppressed = false;
            ExpectSpeech("old request must stay cancelled");
            page.Show(line);
            ExpectSpeech("fresh resumed display", "甲，上句\n[风声] 下句");
        });

        Add("C14", "两个原生控件显示同一live cue只读一次；一个结束不影响余下，两个结束后才可重播", () =>
        {
            var page = new UIStory();
            var first = new VISubfixItem(page);
            var second = new VISubfixItem(page);
            var srt = new Srt(7, "乙", "影片");
            first.ShowSubfixSrt(srt);
            second.ShowSubfixSrt(srt);
            ExpectInterrupt("shared receipt", true, "乙，影片");
            first.CompleteSubfix();
            first.ShowSubfixSrt(srt);
            ExpectSpeech("remaining second copy still holds receipt");
            first.CompleteSubfix();
            second.CompleteSubfix();
            first.ShowSubfixSrt(srt);
            ExpectInterrupt("real replay only after both copies ended", true, "乙，影片");
        });

        Add("C15", "激活延迟期间同一控件改写，只读激活时仍可见的最新文本", () =>
        {
            var page = new UIStory();
            page.Active = false;
            page.GetRootUserWidget().Visible = false;
            page.Show(new Caption("甲", "过场第一句"));
            ExpectSpeech("first hidden pending");
            page.Show(new Caption("乙", "首句已替换"));
            ExpectSpeech("still hidden replacement waits");
            page.GetRootUserWidget().Visible = true;
            page.Active = true;
            SubtitleSpeaker.PageChanged(true);
            ExpectSpeech("only latest on activation", "乙，首句已替换");
        });

        Add("C16", "显示前已完成/跳过：不留到激活补读；随后新显示照常", () =>
        {
            var page = new UIStory();
            page.Active = false;
            page.GetRootUserWidget().Visible = false;
            page.Show(new Caption("甲", "跳过"));
            page.Current.CompleteSubfix();
            page.Active = true;
            page.GetRootUserWidget().Visible = true;
            SubtitleSpeaker.PageChanged(true);
            ExpectSpeech("completed before activation");
            True(GameFrameTick.Count == 0, "no pending");
            page.Show(new Caption("丙", "普通对白"));
            ExpectSpeech("after skip", "丙，普通对白");
        });

        Add("C17", "交付前关页/换图/世界失效都清理待播，不轮询也不补读旧句", () =>
        {
            var page = new UIStory();
            page.Show(new Caption("甲", "关页前待播"));
            SubtitleSpeaker.PageChanged(false);
            ExpectSpeech("page closed before delivery");
            page.Show(new Caption("甲", "重新进入"));
            ExpectSpeech("fresh page content", "甲，重新进入");
            page.Show(new Caption("甲", "世界失效前"));
            StoryEvents.Reset();
            ExpectSpeech("story reset invalidates pending subtitle");
        });

        Add("C18", "同一帧突发按提交次序合为一句新话；三行只打断一次，不分别插队", () =>
        {
            var page = new UIStory();
            var first = new VISubfixItem(page);
            var second = new VISubfixItem(page);
            var srt = new Srt(7, "乙", "影片");
            page.Show(new Caption("丙", "普通对白"));
            first.ShowSubfixSrt(srt);
            second.ShowSubfixSrt(new Srt(8, "丁", "另一行"));
            ExpectInterrupt("one batch in display order", true, "丙，普通对白\n乙，影片\n丁，另一行");
        });

        Add("C19", "后续拍出现并发叠加行：不打断仍在显示的上一句，只补读新增内容", () =>
        {
            var page = new UIStory();
            var first = new VISubfixItem(page);
            var second = new VISubfixItem(page);
            var srt = new Srt(7, "乙", "影片");
            page.Show(new Caption("丙", "普通对白"));
            first.ShowSubfixSrt(srt);
            second.ShowSubfixSrt(new Srt(8, "丁", "另一行"));
            ExpectInterrupt("initial batch", true, "丙，普通对白\n乙，影片\n丁，另一行");
            second.ShowSubfixSrt(new Srt(9, "丁", "下一拍"));
            ExpectInterrupt("overlap across adjacent dispatches", false, "丁，下一拍");
        });

        Add("C20", "同一控件在一次交付前被复用：只保留最新文本，普通替换重新抢占", () =>
        {
            var page = new UIStory();
            page.Show(new Caption("丙", "旧句"));
            page.Show(new Caption("丙", "替换"));
            ExpectInterrupt("reused widget before delivery", true, "丙，替换");
        });

        Add("C21", "说话人开关在显示后、提交前变化：读屏取交付时实际可见的值", () =>
        {
            var page = new UIStory();
            page.Show(new Caption("甲", "<em>上句</>\n[风声] 下句"));
            BGW_SettingMgrV2.Names = false;
            ExpectInterrupt("speaker option changed before delivery", true, "上句\n[风声] 下句");
            BGW_SettingMgrV2.Names = true;
        });

        Add("C22", "多个UIStory：旧页销毁不清新页，旧页/非当前页的消息不串到新页", () =>
        {
            var next = new UIStory();
            var discarded = new UIStory();
            discarded.Show(new Caption("甲", "旧对白"));
            new VISubfixItem(discarded).ShowSubfixSrt(new Srt(7, "乙", "旧影片"));
            discarded.DestroyPage();
            ExpectSpeech("destructed discarded page");
            var page = new UIStory();
            page.Show(new Caption("甲", "前一页"));
            next.Show(new Caption("乙", "新页面"));
            ExpectSpeech("only the newest page speaks", "乙，新页面");
            page.DestroyPage();
            next.Show(new Caption("乙", "新页继续"));
            ExpectSpeech("old page late destroy must not clear new page", "乙，新页继续");
        });

        Add("C23", "字幕朗读关闭时仍逐显示/结束/销毁发出观察通知，口述可继续避让", () =>
        {
            int shown = 0, hidden = 0, destroyed = 0;
            VISubfixItem? last = null;
            Action<VISubfixItem, bool> onCaption = (item, showing) =>
            {
                last = item;
                if (showing) shown++; else hidden++;
            };
            Action<GSUIPage> onDestroyed = _ => destroyed++;
            SubtitleSpeaker.StoryCaption += onCaption;
            SubtitleSpeaker.StoryPageDestroyed += onDestroyed;
            try
            {
                SubtitleSpeaker.SetEnabled(false);
                var page = new UIStory();
                page.Show(new Caption("甲", "关闭朗读仍观察"));
                Equal(1, shown, "visible observer call even when speech disabled");
                True(last != null && ReferenceEquals(last, page.Current), "observer got actual visible widget");
                page.Current.CompleteSubfix();
                Equal(1, hidden, "completion observer call");
                page.DestroyPage();
                Equal(1, destroyed, "destroy observer call");
                ExpectSpeech("disabled observer path speaks nothing");
            }
            finally
            {
                SubtitleSpeaker.StoryCaption -= onCaption;
                SubtitleSpeaker.StoryPageDestroyed -= onDestroyed;
            }
        });

        Add("C24", "卸载Stop作废待交付并阻止迟到原生回调；不再登记字幕任务或说话", () =>
        {
            var page = new UIStory();
            page.Show(new Caption("甲", "尚未交付"));
            True(GameFrameTick.Count == 1, "one pending frame while active");
            SubtitleSpeaker.Stop();
            Equal(0, GameFrameTick.Count, "Stop unregistered pending frame");
            ExpectSpeech("after unload");
            page.Show(new Caption("乙", "卸载后的迟到回调"));
            ExpectSpeech("late callback after unload");
            True(!SubtitleSpeaker.Observing && GameFrameTick.Count == 0, "unloaded observer inactive");
        });

        Add("C25", "给口述的Anchor/Matches只读实际可见正文，名字与标点差异不影响；隐藏后返回不可用", () =>
        {
            var page = new UIStory();
            var body = "天地不仁，以万物为刍狗！";
            page.Show(new Caption("甲", body));
            var item = page.Current;
            Equal("天地不仁以万物为刍狗", SubtitleSpeaker.DescriptionAnchor(item), "anchor ignores speaker/punctuation");
            True(SubtitleSpeaker.MatchesStoryCaption(item, "天地不仁 以万物为刍狗"), "matches ignoring punctuation/space and speaker");
            True(!SubtitleSpeaker.MatchesStoryCaption(item, "完全不同"), "wrong expected does not match");
            page.Active = false;
            True(SubtitleSpeaker.DescriptionAnchor(item) == null, "hidden page anchor unavailable");
            True(!SubtitleSpeaker.MatchesStoryCaption(item, body), "hidden page match unavailable");
            page.Active = true;
            page.Current.CompleteSubfix();
            True(SubtitleSpeaker.DescriptionAnchor(item) == null, "completed item anchor unavailable");
            ExpectSpeech("anchor queries do not themselves speak");
        });

        Add("E02", "重复完整初始化/卸载两轮：补丁/订阅/待播/音频不叠加，旧轮不可借新轮发声", () =>
        {
            ResetState();
            ResetState();
            StoryPair(31, 7);
            var page = new UIStory();
            page.Show(new Caption("甲", "仅说一次"));
            ExpectSpeech("after repeated initialization", "甲，仅说一次");
            BeginMovie(32, 8);
            ExpectAudio(StoryCue.Start);
            EndMovie(32, 8);
            SubtitleSpeaker.Stop();
            StoryEvents.Stop();
            Equal(0, GameFrameTick.Count, "Stop removes pending return check");
            ExpectNoAudio();
            True(!StoryEvents.HasTakeover && !CgSpeaker.IsInCg && !CombatTracker.Muted, "unloaded state cleared");
            page.Show(new Caption("甲", "卸载迟到"));
            ExpectSpeech("late subtitle after story stop");
        });
    }
}

internal sealed class SignalLog : IDisposable
{
    public readonly List<string> Log = new();
    public string? LastChapterAsset;

    public SignalLog()
    {
        StoryMediaSignals.Reset += OnReset;
        StoryMediaSignals.EnteredGame += OnEnteredGame;
        StoryMediaSignals.PageChanged += OnPageChanged;
        StoryMediaSignals.StoryBoundary += OnBoundary;
        StoryMediaSignals.Closed += OnClosed;
        StoryMediaSignals.ChapterConfirmed += OnChapter;
        StoryMediaSignals.SequenceConfirmed += OnSequence;
        StoryMediaSignals.ChapterEnded += OnEnded;
        StoryMediaSignals.FilmSeeked += OnSeek;
        StoryMediaSignals.ChapterPauseChanged += OnPause;
    }

    public void Dispose()
    {
        StoryMediaSignals.Reset -= OnReset;
        StoryMediaSignals.EnteredGame -= OnEnteredGame;
        StoryMediaSignals.PageChanged -= OnPageChanged;
        StoryMediaSignals.StoryBoundary -= OnBoundary;
        StoryMediaSignals.Closed -= OnClosed;
        StoryMediaSignals.ChapterConfirmed -= OnChapter;
        StoryMediaSignals.SequenceConfirmed -= OnSequence;
        StoryMediaSignals.ChapterEnded -= OnEnded;
        StoryMediaSignals.FilmSeeked -= OnSeek;
        StoryMediaSignals.ChapterPauseChanged -= OnPause;
    }

    private void OnReset() => Log.Add("Reset");
    private void OnEnteredGame() => Log.Add("EnteredGame");
    private void OnPageChanged(EnPageID page, bool active) => Log.Add($"Page:{page}:{active}");
    private void OnBoundary(int sequence, int movie, bool opening) => Log.Add($"Boundary:{sequence}:{movie}:{opening}");
    private void OnClosed(int sequence, int movie) => Log.Add($"Closed:{sequence}:{movie}");
    private void OnChapter(UIChapterMovie page, string? asset)
    {
        LastChapterAsset = asset;
        Log.Add($"ChapterConfirmed:{page.GetType().Name}:{asset ?? "<null>"}");
    }
    private void OnSequence(UISeqMediaPlayer page, string asset) => Log.Add($"SequenceConfirmed:{page.GetType().Name}:{asset}");
    private void OnEnded(object page) => Log.Add($"ChapterEnded:{page.GetType().Name}");
    private void OnSeek(object page) => Log.Add($"FilmSeeked:{page.GetType().Name}");
    private void OnPause(bool paused) => Log.Add($"Pause:{paused}");
}
