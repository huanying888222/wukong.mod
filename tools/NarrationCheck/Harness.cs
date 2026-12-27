using HarmonyLib;
using NAudio.Wave;

/// <summary>离线游戏事实/时钟/设备控制。生产处理器、读表、音频模块均直接链接。</summary>
internal static class Harness
{
    internal static long Clock = 1000;
    internal static string ModRoot = "";
    internal static Harmony? Patcher;
    private const string HarmonyId = "WkAccess.NarrationCheck";
    internal static readonly List<FakeWavePlayer> Devices = new();
    internal static Action<FakeWavePlayer>? ConfigureNextDevice;
    internal static bool ThrowCreate;
    internal static int Created;
    internal static Action<string>? FeedbackSink;

    internal static readonly List<string> Feedback = new();
    internal static readonly HashSet<(int Seq, int Movie)> Stories = new();
    internal static readonly Dictionary<int, int> ActiveMovies = new();
    internal static bool StoryObserving = true;
    internal static bool MediaActive;
    internal static int CameraSequence;
    internal static bool CameraReleased;
    internal static bool IsStoryCalls;

    internal static void OnFeedback(string line)
    {
        Feedback.Add(line);
        FeedbackSink?.Invoke(line);
    }

    internal static void Reset(string? modRoot = null)
    {
        // 先让上一场景正常卸载，再拆掉 Harmony 与本测试桩状态。
        AudioDescriptionHandler.Stop();
        ResidentAudio.Stop();
        AudioDescriptionHandler.ResetForConfigLoad();
        NarrationStoryWiring.Remove();
        if (Patcher != null)
        {
            Patcher.UnpatchAll(HarmonyId);
            Patcher = null;
        }
        if (FeedbackSink != null) Feedback.Clear();
        AudioDescriptionHandler.FeedbackLine -= OnFeedback;
        Feedback.Clear();
        FeedbackSink = null;

        Clock = 1000;
        NarrationClock.Source = () => Clock;
        Devices.Clear();
        ConfigureNextDevice = null;
        ThrowCreate = false;
        Created = 0;
        StartOutput();

        GameFrameTick.Reset();
        GameState.IsInGame = true;
        GameState.OpenPages.Clear();
        GameWindow.Foreground = true;
        A11yTolk.Suppressed = false;
        A11yTolk.Speaking = false;
        A11yTolk.Spoken.Clear();
        A11yLog.Warnings.Clear();
        A11yLog.Infos.Clear();
        NarrationLog.Reset();
        BGW_PauseGameMgr.Current = new BGW_PauseGameMgr();
        UInternationalizationLibrary.Language = "zh-Hans";

        Stories.Clear();
        ActiveMovies.Clear();
        StoryObserving = true;
        MediaActive = false;
        CameraSequence = 0;
        CameraReleased = false;
        NarrationStory.Bind(
            (seq, movie) => { IsStoryCalls = true; return Stories.Contains((seq, movie)); },
            TryMovie,
            () => MediaActive,
            () => false,
            () => StoryObserving,
            () => CameraSequence,
            () => CameraReleased,
            (item, expected) => string.Equals(item.Text, expected, StringComparison.Ordinal),
            item => item.Anchor);
        if (modRoot != null) ModRoot = modRoot;
    }

    internal static bool TryMovie(int seq, out int movie) => ActiveMovies.TryGetValue(seq, out movie);

    internal static void StartOutput() => ResidentAudio.Start(_ => CreateDevice());

    internal static FakeWavePlayer CreateDevice()
    {
        if (ThrowCreate) throw new InvalidOperationException("probe create");
        var p = new FakeWavePlayer();
        ConfigureNextDevice?.Invoke(p);
        ConfigureNextDevice = null;
        Devices.Add(p);
        Created++;
        return p;
    }

    internal static void InstallFeedback()
    {
        Feedback.Clear();
        AudioDescriptionHandler.FeedbackLine -= OnFeedback;
        AudioDescriptionHandler.FeedbackLine += OnFeedback;
    }

    internal static void Apply()
    {
        if (string.IsNullOrEmpty(ModRoot)) throw new InvalidOperationException("mod root missing");
        Patcher = new Harmony(HarmonyId);
        AudioDescriptionHandler.Apply(Patcher, ModRoot);
        Check.True(AudioDescriptionHandler.Available, "真实四表加载后 Available");
    }

    internal static void ApplyRaw()
    {
        if (string.IsNullOrEmpty(ModRoot)) throw new InvalidOperationException("mod root missing");
        Patcher = new Harmony(HarmonyId);
        AudioDescriptionHandler.Apply(Patcher, ModRoot);
    }

    internal static FakeWavePlayer LastDevice => Devices.Count > 0 ? Devices[^1] : throw new InvalidOperationException("no device");

    /// <summary>模拟音频线程消费当前声部到静音，返回实际浮点输出与峰值。</summary>
    internal static (float[] Samples, float Peak, int Calls) DrainCurrent()
    {
        var p = LastDevice;
        var all = new List<float>();
        int calls = 0;
        float peak = 0;
        while (NarrationAudio.IsPlaying && calls++ < 10000)
        {
            var block = p.ReadFrames(2048);
            foreach (float v in block)
            {
                peak = Math.Max(peak, Math.Abs(v));
                all.Add(v);
            }
        }
        if (NarrationAudio.IsPlaying) throw new InvalidOperationException("probe did not reach end");
        return (all.ToArray(), peak, calls);
    }

    internal static void Advance(long ms) => GameFrameTick.Advance(ms);

    /// <summary>让后台 Task.Run 解码完成；只在专项等待任务，不进入生产。</summary>
    internal static void WaitForTask(Task task)
    {
        if (!task.Wait(5000)) throw new TimeoutException("background decode");
    }
}
