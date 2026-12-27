using NAudio.CoreAudioApi;
using NAudio.Wave;
using System.Threading;

namespace WkAccess.A11y;

// 沿用 AD659 CombatMixer 的分轨方式。当前模组只注册启用的功能，所有试听共用最后一轨。
internal enum AudioLane
{
    Dodge, Kill, Radar, Scan, TargetSonar, RouteSonar,
    StoryStart, StoryEnd, Description, EnemyHealth, Preview
}

internal static class ResidentAudio
{
    internal static ResidentOutput? Output => Volatile.Read(ref _output);
    private static ResidentOutput? _output;
    internal static void Start(Func<bool, IWavePlayer>? factory = null)
    {
        var sink = new ResidentOutput(new ResidentMixer(), factory);
        Interlocked.Exchange(ref _output, sink)?.Dispose();
        sink.EnsurePlaying();
    }
    internal static bool Submit(AudioLane lane, ISampleProvider source)
    {
        return Output?.Submit(lane, source) == true;
    }
    internal static void Clear(AudioLane lane) => Output?.Bus.Set(lane, null);
    internal static void ClearIf(AudioLane lane, ISampleProvider? owner)
    {
        if (owner != null) Output?.Bus.ClearIf(lane, owner);
    }
    internal static bool DescriptionPlaying => Output?.Bus.HasSource(AudioLane.Description) == true;
    internal static void Stop()
    {
        Interlocked.Exchange(ref _output, null)?.Dispose();
    }
}

// Producers exchange individual slots. Only the audio thread advances samples.
internal sealed class ResidentMixer : ISampleProvider
{
    const int Preview = (int)AudioLane.Preview;
    readonly ISampleProvider?[] slots = new ISampleProvider?[Preview + 1];
    readonly float[] scratch = new float[2048];
    readonly double[] sum = new double[2048];
    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);

    public void Set(AudioLane lane, ISampleProvider? source)
        => Interlocked.Exchange(ref slots[(int)lane], source);

    internal ISampleProvider? Source(AudioLane lane) => Volatile.Read(ref slots[(int)lane]);
    internal bool HasSource(AudioLane lane) => Source(lane) != null;
    internal void ClearIf(AudioLane lane, ISampleProvider owner) =>
        Interlocked.CompareExchange(ref slots[(int)lane], null, owner);

    public void StopWorld()
    {
        for (int i = 0; i < Preview; i++) Interlocked.Exchange(ref slots[i], null);
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int total = count & ~1;
        for (int done = 0; done < total; )
        {
            int size = Math.Min(total - done, sum.Length);
            Array.Clear(sum, 0, size);
            for (int i = 0; i < slots.Length; i++)
            {
                var input = Volatile.Read(ref slots[i]);
                if (input == null) continue;
                int read;
                // A broken optional source must not terminate the shared output callback.
                try { read = input.Read(scratch, 0, size); }
                catch { Interlocked.CompareExchange(ref slots[i], null, input); continue; }
                if (read == 0)
                {
                    Interlocked.CompareExchange(ref slots[i], null, input);
                    continue;
                }
                for (int j = 0; j < read; j++) sum[j] += scratch[j];
            }
            // Unity gain: 100% preserves source level, including solo playback.
            // Bound only overloaded samples; never duck or rescale other cues.
            for (int j = 0; j < size; j++)
                buffer[offset+done+j] = (float)Math.Max(-1, Math.Min(1, sum[j]));
            done += size;
        }
        return total; // Silence is not end of stream.
    }
}

internal sealed class ResidentOutput : IDisposable
{
    readonly Func<bool,IWavePlayer> create;
    IWavePlayer? device;
    long retryAfter;
    bool fallback;
    public ResidentMixer Bus { get; }

    public ResidentOutput(ResidentMixer bus, Func<bool,IWavePlayer>? factory)
    {
        Bus = bus;
        create = factory ?? CreateDevice;
    }

    static IWavePlayer CreateDevice(bool compatibility) => compatibility
        ? new WaveOutEvent { DesiredLatency = 60, NumberOfBuffers = 3 }
        : new WasapiOut(AudioClientShareMode.Shared, true, 30);

    readonly object deviceGate = new();
    bool disposed;
    public bool EnsurePlaying()
    {
        lock (deviceGate) return !disposed && EnsurePlayingCore();
    }
    internal bool Submit(AudioLane lane, ISampleProvider source)
    {
        lock (deviceGate)
        {
            if (disposed || !EnsurePlayingCore()) return false;
            Bus.Set(lane, source);
            return true;
        }
    }

    bool EnsurePlayingCore()
    {
        if (device?.PlaybackState == PlaybackState.Playing) return true;
        if (device != null)
        {
            // Do not replay stale dialogue after endpoint loss.
            Close();
            Bus.StopWorld();
            Bus.Set(AudioLane.Preview, null);
            fallback = true;
        }
        if (MonotonicClock.Now < retryAfter) return false;
        if (!fallback && Open(false)) return true;
        fallback = true;
        if (Open(true)) return true;
        retryAfter = MonotonicClock.Now + 2000;
        return false;
    }

    bool Open(bool compatibility)
    {
        string backend = compatibility ? "WaveOut" : "WASAPI shared";
        try
        {
            device = create(compatibility);
            device.Init(Bus);
            device.Play();
            A11yLog.Info($"[ResidentAudio] {backend} {Bus.WaveFormat.SampleRate}Hz stereo float");
            return true;
        }
        catch (Exception ex)
        {
            Close();
            Warn("audio:output:" + backend, ex);
            return false;
        }
    }

    static void Warn(string stage, Exception ex)
    {
        try { A11yLog.Warning($"[ResidentAudio] {stage} {ex.GetType().Name}"); } catch { }
    }

    void Close()
    {
        var old = device;
        device = null;
        try { old?.Stop(); } catch (Exception ex) { Warn("audio:stop", ex); }
        try { old?.Dispose(); } catch (Exception ex) { Warn("audio:dispose", ex); }
    }
    public void Dispose()
    {
        lock (deviceGate) { disposed = true; Close(); Bus.StopWorld(); Bus.Set(AudioLane.Preview, null); }
    }
}
