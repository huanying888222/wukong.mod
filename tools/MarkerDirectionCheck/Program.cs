using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using NAudio.Wave;
using WkAccess.A11y;

namespace MarkerDirectionCheck;

public sealed class CaseResult
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public bool Passed { get; set; }
    public string Detail { get; set; } = "";
    public object? Data { get; set; }
}

public sealed class CaseFailure : Exception
{
    public CaseFailure(string message) : base(message) { }
}

public sealed class Observation
{
    public string Name { get; set; } = "";
    public string Build { get; set; } = "";
    public string Description { get; set; } = "";
    public List<long> TickAtMs { get; set; } = new();
    public List<double> DistanceAtTickMeters { get; set; } = new();
    public List<string> TickKinds { get; set; } = new();
    public List<long> PlayAtMs { get; set; } = new();
    public List<long> StopAtMs { get; set; } = new();
    public List<int> ActualGapsMs { get; set; } = new();
    public List<int> TheoreticalIntervalAtPlayMs { get; set; } = new();
    public int TotalTicks { get; set; }
    public int PlayCount { get; set; }
    public int NonPlayPollCount { get; set; }
    public Dictionary<string, object?> Extra { get; set; } = new();
}

internal static class Program
{
    public static string Root = "";
    public static string DataDir = "";
    public static string OutDir = "";
    public static string? Selection;
    static readonly List<CaseResult> Results = new();
    static readonly List<Observation> AllObservations = new();
    static bool _selectedSeen;

    public static IReadOnlyList<CaseResult> ResultList => Results;
    public static IReadOnlyList<Observation> Observations => AllObservations;
    public static string BuildTag =>
#if BASELINE_AUDIO
        "before-snapshot";
#else
        "after-candidate";
#endif

    public static int Main(string[] args)
    {
        try
        {
            if (!Parse(args)) return 4;
            Directory.CreateDirectory(OutDir);
            if (!Initialize()) return 4;
#if BASELINE_AUDIO
            TimingCases.RunAll();
#else
            AudioCases.RunAll();
            TimingCases.RunAll();
            if (Selection == null && Results.All(r => r.Passed)) Artifacts.Generate();
#endif
            if (Selection != null && !_selectedSeen)
            {
                Console.Error.WriteLine("未知用例编号：" + Selection);
                return 4;
            }
            return Save();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("工具错误：" + ex.GetType().Name + ": " + ex.Message);
            try
            {
                Directory.CreateDirectory(OutDir);
                File.WriteAllText(Path.Combine(OutDir, "tool-error.txt"), ex.ToString());
            }
            catch { }
            return 4;
        }
    }

    static bool Parse(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--root" && i + 1 < args.Length) Root = Path.GetFullPath(args[++i]);
            else if (args[i] == "--data" && i + 1 < args.Length) DataDir = Path.GetFullPath(args[++i]);
            else if (args[i] == "--out" && i + 1 < args.Length) OutDir = Path.GetFullPath(args[++i]);
            else if (args[i] == "--case" && i + 1 < args.Length) Selection = args[++i];
            else
            {
                Console.Error.WriteLine("未知或缺少参数：" + args[i]);
                return false;
            }
        }
        if (Root == "" || DataDir == "" || OutDir == "")
        {
            Console.Error.WriteLine("需要 --root、--data、--out");
            return false;
        }
        return true;
    }

    static bool Initialize()
    {
        if (!SpatialBeep.TryInit(DataDir))
        {
            Console.Error.WriteLine("SpatialBeep.TryInit 失败，数据目录：" + DataDir);
            return false;
        }
        string sample = Path.Combine(Root, "csharp", "WkAccess", "lubiao.wav");
        if (!SpatialBeep.TryLoadMarkerSample(sample))
        {
            Console.Error.WriteLine("真实 lubiao.wav 未能加载：" + sample);
            return false;
        }
        return true;
    }

    public static void Case(string id, string title, Func<(string detail, object? data)> body)
    {
        if (Selection != null && Selection != id) return;
        _selectedSeen = true;
        var result = new CaseResult { Id = id, Title = title };
        try
        {
            var (detail, data) = body();
            result.Passed = true;
            result.Detail = detail;
            result.Data = data;
            Console.WriteLine($"通过 {id} {title} — {detail}");
        }
        catch (CaseFailure ex)
        {
            result.Passed = false;
            result.Detail = ex.Message;
            Console.WriteLine($"失败 {id} {title} — {ex.Message}");
        }
        catch (Exception ex)
        {
            result.Passed = false;
            result.Detail = "未预期异常 " + ex.GetType().Name + ": " + ex.Message;
            Console.WriteLine($"失败 {id} {title} — {result.Detail}");
        }
        Results.Add(result);
    }

    public static void Require(bool condition, string token, string detail)
    {
        if (!condition) throw new CaseFailure(token + " | " + detail);
    }

    public static void Observe(Observation observation)
    {
        observation.Build = BuildTag;
        AllObservations.Add(observation);
    }

    static int Save()
    {
        int passed = Results.Count(r => r.Passed);
        int failed = Results.Count - passed;
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        var root = new
        {
            build = BuildTag,
            total = Results.Count,
            passed,
            failed,
            results = Results,
        };
        File.WriteAllText(Path.Combine(OutDir, "results.json"), JsonSerializer.Serialize(root, options));
        File.WriteAllText(Path.Combine(OutDir, "observations.json"), JsonSerializer.Serialize(AllObservations, options));
        var lines = new List<string>
        {
            $"MarkerDirectionCheck [{BuildTag}] 通过 {passed}/{Results.Count}，失败 {failed}",
        };
        foreach (var r in Results)
            lines.Add($"{(r.Passed ? "通过" : "失败")} {r.Id} {r.Title} — {r.Detail}");
        File.WriteAllLines(Path.Combine(OutDir, "results.txt"), lines);
        Console.WriteLine($"用例：{passed}/{Results.Count} 通过；观测场景：{AllObservations.Count}");
        Console.WriteLine("报告目录：" + OutDir);
        return failed == 0 ? 0 : 3;
    }
}

internal static class Prod
{
    const BindingFlags Flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    public static T Field<T>(string name)
    {
        var field = typeof(SpatialBeep).GetField(name, Flags)
                    ?? throw new MissingFieldException(typeof(SpatialBeep).FullName, name);
        return (T)(field.GetValue(null) ?? throw new InvalidOperationException("field null: " + name));
    }

    public static T? FieldOrNull<T>(string name) where T : class
    {
        var field = typeof(SpatialBeep).GetField(name, Flags)
                    ?? throw new MissingFieldException(typeof(SpatialBeep).FullName, name);
        return field.GetValue(null) as T;
    }

    public static float[][][] Hrirs => Field<float[][][]>("_hrirs");
    public static float[] MarkerSample => Field<float[]>("_sampleMarker");
    public static WaveOutEvent MarkerPlayer => Field<WaveOutEvent>("_markerPlayer");
    public static WaveOutEvent BeaconPlayer => Field<WaveOutEvent>("_beaconPlayer");
    public static WaveOutEvent SharedPlayer => Field<WaveOutEvent>("_player");
    public static MarkerDirectionVoice? CurrentVoice => FieldOrNull<MarkerDirectionVoice>("_markerProvider");
    public static MarkerDirectionBank? CurrentBank => FieldOrNull<MarkerDirectionBank>("_markerDirectionBank");
}

internal static class AudioHarness
{
    public const double SampleRate = 44100.0;
    public const double MarkerNear = 0.85;
    public const double MarkerFloor = MarkerNear * 0.5706;

    public static void Reset()
    {
        SpatialBeep.SetMarkerVolume(100);
        SpatialBeep.StopMarkerDedicated();
        foreach (var device in WaveOutEvent.Instances) device.ResetForTest();
    }

    public static MarkerDirectionVoice Play(double az, double dist, int volume = 100)
    {
        SpatialBeep.SetMarkerVolume(volume);
        bool started = SpatialBeep.PlayMarkerDedicated(az, dist);
        Program.Require(started, "PLAY_RETURN_TRUE", $"PlayMarkerDedicated({az},{dist}) 返回 false");
        var voice = Prod.CurrentVoice;
        Program.Require(voice != null, "PLAYER_VOICE_PRESENT", "_markerProvider 未指向新 voice");
        return voice!;
    }

    public static float[] ReadFrames(ISampleProvider provider, int frames)
    {
        var buffer = new float[frames * 2];
        int got = 0;
        while (got < buffer.Length)
        {
            int n = provider.Read(buffer, got, buffer.Length - got);
            if (n <= 0) break;
            got += n;
        }
        if (got != buffer.Length) Array.Resize(ref buffer, got);
        return buffer;
    }

    public static float[] ReadAll(ISampleProvider provider, int expectedFrames)
    {
        return ReadFrames(provider, expectedFrames);
    }

    public static float[] Slice(float[] stereo, int startFrame, int frames)
    {
        var result = new float[frames * 2];
        Array.Copy(stereo, startFrame * 2, result, 0, frames * 2);
        return result;
    }

    public static double MaxAbsDiff(float[] a, float[] b)
    {
        int n = Math.Min(a.Length, b.Length);
        double max = 0;
        for (int i = 0; i < n; i++)
        {
            double d = Math.Abs((double)a[i] - b[i]);
            if (d > max) max = d;
        }
        return max;
    }

    public static double Energy(float[] stereo, int startFrame = 0, int frames = -1)
    {
        if (frames < 0) frames = stereo.Length / 2 - startFrame;
        double sum = 0;
        for (int i = 0; i < frames * 2; i++)
        {
            double s = stereo[startFrame * 2 + i];
            sum += s * s;
        }
        return sum;
    }

    public static (double left, double right) EarEnergy(float[] stereo, int startFrame = 0, int frames = -1)
    {
        if (frames < 0) frames = stereo.Length / 2 - startFrame;
        double l = 0, r = 0;
        for (int i = 0; i < frames; i++)
        {
            double a = stereo[(startFrame + i) * 2];
            double b = stereo[(startFrame + i) * 2 + 1];
            l += a * a;
            r += b * b;
        }
        return (l, r);
    }

    public static double Peak(float[] stereo, int frames = -1)
    {
        if (frames < 0) frames = stereo.Length / 2;
        double p = 0;
        for (int i = 0; i < frames * 2; i++)
        {
            double a = Math.Abs(stereo[i]);
            if (a > p) p = a;
        }
        return p;
    }

    public static int FirstFrameAbove(float[] stereo, double threshold, int limitFrames = -1)
    {
        int frames = limitFrames < 0 ? stereo.Length / 2 : Math.Min(limitFrames, stereo.Length / 2);
        for (int i = 0; i < frames; i++)
            if (Math.Abs(stereo[i * 2]) > threshold || Math.Abs(stereo[i * 2 + 1]) > threshold) return i;
        return -1;
    }

    public static double Gain(double distMeters, double gainScale, double gainMin = MarkerFloor, double compress = MarkerNear)
    {
        double raw = (1.0 - (distMeters - 3.0) * 0.06) * compress;
        double clamped = raw < gainMin ? gainMin : (raw > compress ? compress : raw);
        double scale = gainScale < 0 ? 0 : (gainScale > 1 ? 1 : gainScale);
        return clamped * scale;
    }

    public static double DirectionIndex(double azimuthDeg)
    {
        double n = azimuthDeg % 360.0;
        if (n < 0) n += 360.0;
        return n / 5.0;
    }

    public static float[][] InterpolatedHrir(double azimuthDeg)
    {
        double d = DirectionIndex(azimuthDeg);
        int lower = (int)d;
        double fraction = d - lower;
        int upper = (lower + 1) % 72;
        var hrirs = Prod.Hrirs;
        var result = new float[2][];
        for (int ear = 0; ear < 2; ear++)
        {
            result[ear] = new float[512];
            for (int k = 0; k < 512; k++)
                result[ear][k] = (float)(hrirs[lower][ear][k] * (1 - fraction) + hrirs[upper][ear][k] * fraction);
        }
        return result;
    }

    /// <summary>独立时域直接卷积，只在测试里作对照；不使用被测 FFT/overlap-save 代码。</summary>
    public static float[][] DirectConvolve(float[] mono, double azimuthDeg, double dist, double gainScale, int frames)
    {
        var h = InterpolatedHrir(azimuthDeg);
        double gain = Gain(dist, gainScale);
        var l = new float[frames * 2];
        var r = new float[frames * 2];
        for (int n = 0; n < frames; n++)
        {
            double sl = 0, sr = 0;
            int maxK = Math.Min(511, n);
            for (int k = 0; k <= maxK; k++)
            {
                double x = mono[n - k];
                sl += x * h[0][k];
                sr += x * h[1][k];
            }
            l[n * 2] = (float)(sl * gain);
            l[n * 2 + 1] = (float)(sr * gain);
            r[n * 2] = (float)(sl * gain);
            r[n * 2 + 1] = (float)(sr * gain);
        }
        return new[] { l, r };
    }

    public static float[] StereoFromDirect(float[][] direct)
    {
        int frames = direct[0].Length / 2;
        var result = new float[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            result[i * 2] = direct[0][i * 2];
            result[i * 2 + 1] = direct[1][i * 2 + 1];
        }
        return result;
    }

    public static double MaxAbsDiff(float[] a, float[][] direct)
    {
        int frames = Math.Min(a.Length / 2, direct[0].Length / 2);
        double max = 0;
        for (int i = 0; i < frames; i++)
        {
            double dl = Math.Abs(a[i * 2] - direct[0][i * 2]);
            double dr = Math.Abs(a[i * 2 + 1] - direct[1][i * 2 + 1]);
            if (dl > max) max = dl;
            if (dr > max) max = dr;
        }
        return max;
    }
}
