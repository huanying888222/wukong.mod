using WkAccess.A11y.UE;
using WkAccess.BM;

namespace WkAccess.KillCueCheck;

/// <summary>所有用例的共同起点与可观察替身；不会创建 WaveOutEvent，不会访问真实屏幕阅读器/游戏。</summary>
internal static class Harness
{
    internal const int FramesToDrain = 70000;
    static long _nextAddress = 0x100000;
    internal static string SourceRoot = "";
    internal static string RepoRoot = "";
    internal static string GoodAudio = "";
    internal static string NoHrirAudio = "";
    internal static string MissingAudio = "";
    internal static string CorruptAudio = "";
    internal static float[] OriginalStereo = Array.Empty<float>();
    static readonly Dictionary<(int az, int ear), float[]> HrirCache = new();

    internal static UWorld World = new UWorld();
    internal static APawn Player = new APawn();
    internal static AController Controller = new AController();

    internal static IntPtr NewAddress() => new IntPtr(Interlocked.Increment(ref _nextAddress));
    internal static string NewTag() => Guid.NewGuid().ToString("N");

    internal static void Initialize(string? sourceRoot)
    {
        SourceRoot = Path.GetFullPath(sourceRoot ?? RepoRootGuess());
        RepoRoot = Directory.GetParent(SourceRoot)!.Parent!.FullName;
        string fixture = Path.Combine(AppContext.BaseDirectory, "_fixtures");
        if (Directory.Exists(fixture)) Directory.Delete(fixture, true);
        Directory.CreateDirectory(fixture);
        string sourceSample = Path.Combine(SourceRoot, "sounds", "death.wav");
        string hrirSource = Path.Combine(RepoRoot, "tools", "soundtest2", "thirdparty", "MITfull", "elev0");
        if (!File.Exists(sourceSample)) throw new FileNotFoundException("production death.wav", sourceSample);
        if (!Directory.Exists(hrirSource)) throw new DirectoryNotFoundException("offline HRIR fixture " + hrirSource);
        GoodAudio = Path.Combine(fixture, "audio-good");
        Directory.CreateDirectory(Path.Combine(GoodAudio, "sounds"));
        File.Copy(sourceSample, Path.Combine(GoodAudio, "sounds", "death.wav"));
        Directory.CreateDirectory(Path.Combine(GoodAudio, "hrtf"));
        foreach (var f in Directory.GetFiles(hrirSource, "*.wav"))
            File.Copy(f, Path.Combine(GoodAudio, "hrtf", Path.GetFileName(f)));
        NoHrirAudio = Path.Combine(fixture, "audio-no-hrir");
        Directory.CreateDirectory(Path.Combine(NoHrirAudio, "sounds"));
        File.Copy(sourceSample, Path.Combine(NoHrirAudio, "sounds", "death.wav"));
        MissingAudio = Path.Combine(fixture, "audio-missing");
        Directory.CreateDirectory(MissingAudio);
        CorruptAudio = Path.Combine(fixture, "audio-corrupt");
        Directory.CreateDirectory(Path.Combine(CorruptAudio, "sounds"));
        File.WriteAllBytes(Path.Combine(CorruptAudio, "sounds", "death.wav"), new byte[] { 1, 2, 3, 4, 5, 6, 7 });
        OriginalStereo = AudioProbe.DecodeStereo(Path.Combine(GoodAudio, "sounds", "death.wav"));
    }

    static string RepoRootGuess()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "csharp", "WkAccess"))) dir = dir.Parent;
        if (dir == null) throw new DirectoryNotFoundException("cannot locate copy root");
        return Path.Combine(dir.FullName, "csharp", "WkAccess");
    }

    internal static float[] Hrir(int az, int ear)
    {
        az = ((az % 360) + 360) % 360;
        if (!HrirCache.TryGetValue((az, ear), out var data))
        {
            string name = (ear == 0 ? "L" : "R") + "0e" + az.ToString("D3") + "a.wav";
            data = AudioProbe.DecodeMono(Path.Combine(GoodAudio, "hrtf", name));
            HrirCache[(az, ear)] = data;
        }
        return data;
    }

    internal static void Reset()
    {
        KillCueRuntime.Stop();
        ResidentAudio.Stop();
        DefeatSpeaker.Stop();
        KillCueSignal.Handler = null;
        KillCueSettings.ResetForConfigLoad();
        A11yLog.Clear();
        A11yTolk.Clear();
        SoundHintSpeaker.Kills.Clear();
        CombatGate.Notified = 0;
        CombatTracker.Notified = 0;
        SpeechHistory.Clear();
        WipeConfig();
        WkConfig.Load();
        WkUtils.World = World = new UWorld { Address = NewAddress(), Tag = NewTag(), World = null };
        World.World = World;
        WkUtils.Controller = Controller = new AController { Address = NewAddress(), World = World, Rotation = new FRotator(0f) };
        WkUtils.Controlled = Player = new APawn { Address = NewAddress(), World = World, Location = new FVector(0, 0, 0), Controller = Controller };
        GameState.CurrentMapName = "test-map";
        GameState.CurrentLevelId = 101;
        BGUFunctionLibraryCS.Hostility = (self, other) => other is BGUCharacterCS && !ReferenceEquals(other, WkUtils.Controlled);
        EnvironmentScanner.Resolve = null;
    }

    internal static void WipeConfig()
    {
        string dir = Path.GetDirectoryName(WkConfig.FilePath)!;
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    internal static void NewWorld(string map = "test-map", int level = 101)
    {
        World = new UWorld { Address = NewAddress(), Tag = NewTag() };
        World.World = World;
        WkUtils.World = World;
        Player.World = World;
        Controller.World = World;
        GameState.CurrentMapName = map;
        GameState.CurrentLevelId = level;
    }

    internal static BGUCharacterCS Victim(string name = "巡山小妖", float x = 100, float y = 0,
        float z = 0, IntPtr? address = null, UWorld? world = null)
        => new BGUCharacterCS
        {
            Address = address ?? NewAddress(), Name = name, World = world ?? World,
            Location = new FVector(x, y, z), Bar = new b1.BUC_UnitBarInfoData { BarType = BtlShare.EBGUBloodBarType.EnemyBar }
        };

    internal static void Place(AActor actor, double angleDeg, double distance = 100, float z = 0)
    {
        double r = angleDeg * Math.PI / 180.0;
        actor.Location = new FVector((float)(Math.Cos(r) * distance), (float)(Math.Sin(r) * distance), z);
    }

    internal static void LocalYaw(float yaw) => Controller.Rotation = new FRotator(yaw);

    internal static void StartOutput(string root, Func<RecordingWavePlayer> factory)
    {
        MonotonicClock.Now = 1000;
        KillCueRuntime.Start(root);
        ResidentAudio.Start(_ => factory());
    }

    internal static RecordingWavePlayer Start(string audio = "", bool subscribe = true)
    {
        var device = new RecordingWavePlayer();
        RecordingWavePlayer Current() => device;
        StartOutput(string.IsNullOrEmpty(audio) ? GoodAudio : audio, Current);
        if (subscribe) DefeatSpeaker.TryInit(World);
        return device;
    }

    internal static void Emit(AActor victim, AActor? killer = null)
        => b1.BGW_EventCollection.Instance.Raise(victim, killer ?? Player);

    internal static void Pump(RecordingWavePlayer device)
    {
        device.Pump(FramesToDrain);
    }

    internal static float[] PlayAndCapture(float? expectedPeak = null)
    {
        var d = Start();
        Emit(Victim());
        Check.Equal(1, d.PlayCount, "device started once");
        var pcm = d.Pump(FramesToDrain);
        return pcm;
    }

    internal static bool IsOriginalStereo(float[] pcm)
        => pcm.Length >= OriginalStereo.Length && AudioProbe.EqualSamples(OriginalStereo, pcm, OriginalStereo.Length);

    internal static bool IsDirectional(float[] pcm, int az)
    {
        int frames = Math.Min(pcm.Length, OriginalStereo.Length + 600);
        var expected = AudioProbe.ExpectedDirectional(OriginalStereo, Hrir(az, 0), Hrir(az, 1), frames, KillCueAudio.DirectionalGain);
        return AudioProbe.EqualSamples(expected, pcm, frames, 3e-5);
    }
}
