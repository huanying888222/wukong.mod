using NAudio.Wave;
using System.Threading;

namespace WkAccess.A11y;

internal enum AudioLane
{
    Dodge, Kill, Radar, Scan, TargetSonar, RouteSonar,
    StoryStart, StoryEnd, Description, EnemyHealth, AttackRange, NavigationCue, Preview
}

// 常驻的只有本轮通道表。每路按需打开 WaveOut，播完释放，互不抢占。
internal static class ResidentAudio
{
    private static ResidentOutput? _output;
    internal static ResidentOutput? Output => Volatile.Read(ref _output);

    internal static void Start(Func<AudioLane, IWavePlayer>? factory = null)
    {
        Interlocked.Exchange(ref _output, new ResidentOutput(factory))?.Dispose();
        A11yLog.Info("[ResidentAudio] WaveOut 按需独立输出 44100Hz stereo float");
    }

    internal static bool Submit(AudioLane lane, ISampleProvider source) =>
        Output?.Submit(lane, source) == true;
    internal static void Clear(AudioLane lane) => Output?.Clear(lane);
    internal static void ClearIf(AudioLane lane, ISampleProvider? owner)
    {
        if (owner != null) Output?.Clear(lane, owner);
    }
    internal static bool DescriptionPlaying => Output?.Source(AudioLane.Description) != null;
    internal static void Stop() => Interlocked.Exchange(ref _output, null)?.Dispose();
}

internal sealed class ResidentOutput : IDisposable
{
    readonly Func<AudioLane, IWavePlayer> create;
    readonly Channel[] channels = new Channel[(int)AudioLane.Preview + 1];
    volatile bool disposed;

    internal ResidentOutput(Func<AudioLane, IWavePlayer>? factory)
    {
        create = factory ?? CreateDevice;
        for (int i = 0; i < channels.Length; i++) channels[i] = new Channel();
    }

    static IWavePlayer CreateDevice(AudioLane lane) => lane switch
    {
        // 老版空间单发直接从第一块起播，使用 WaveOutEvent 原参数。
        AudioLane.Scan or AudioLane.Dodge or AudioLane.RouteSonar or AudioLane.TargetSonar
            => new WaveOutEvent(),
        // 旁白、提示音和击杀沿用原来的三缓冲，雷达和血量提示也按这组参数。
        _ => new WaveOutEvent { DesiredLatency = 120, NumberOfBuffers = 3 }
    };

    sealed class Channel
    {
        internal Playback? Current;
        internal long RetryAfter;
    }

    internal ISampleProvider? Source(AudioLane lane)
    {
        if (BM.SceneMonitor.LoadingLocked) return null;
        var item = Volatile.Read(ref channels[(int)lane].Current);
        return item != null && !item.Ended && item.Device.PlaybackState == PlaybackState.Playing
            ? item.Input : null;
    }

    internal bool Submit(AudioLane lane, ISampleProvider source)
    {
        int generation = A11yTolk.OutputGeneration;
        var channel = channels[(int)lane];
        lock (channel)
        {
            if (disposed || !A11yTolk.CanDeliver(generation) || MonotonicClock.Now < channel.RetryAfter) return false;
            // 换声先清驱动里尚未放完的队列。旧回调始终只持有它自己那次的录音。
            Interlocked.Exchange(ref channel.Current, null)?.Close();
            try
            {
                var item = new Playback(channel, source, create(lane) ??
                    throw new InvalidOperationException("WaveOut unavailable"));
                Volatile.Write(ref channel.Current, item);
                item.Start();
                return true;
            }
            catch (Exception ex)
            {
                Interlocked.Exchange(ref channel.Current, null)?.Close();
                channel.RetryAfter = MonotonicClock.Now + 2000;
                Warn("audio:output:WaveOut:" + lane, ex);
                return false;
            }
        }
    }

    internal void Clear(AudioLane lane, ISampleProvider? owner = null)
    {
        var channel = channels[(int)lane];
        lock (channel)
        {
            var current = Volatile.Read(ref channel.Current);
            if (owner != null && !ReferenceEquals(owner, current?.Input)) return;
            Interlocked.Exchange(ref channel.Current, null)?.Close();
        }
    }

    public void Dispose()
    {
        disposed = true;
        ClearAll();
    }

    internal void ClearAll()
    {
        for (int i = 0; i < channels.Length; i++) Clear((AudioLane)i);
    }

    static void Warn(string stage, Exception ex)
    {
        try { A11yLog.Warning($"[ResidentAudio] {stage} {ex.GetType().Name}"); } catch { }
    }

    // 直接交付字节给 WinMM。绝不把设备复用的 byte[] 当作 float[] 清零。
    sealed class Playback : IWaveProvider
    {
        readonly Channel channel;
        readonly float[] scratch = new float[2048];
        internal readonly ISampleProvider Input;
        internal readonly IWavePlayer Device;
        internal volatile bool Ended;
        public WaveFormat WaveFormat => Input.WaveFormat;

        internal Playback(Channel channel, ISampleProvider input, IWavePlayer device)
        {
            this.channel = channel;
            Input = input;
            Device = device;
        }

        internal void Start()
        {
            Device.Init(this);
            Device.PlaybackStopped += Stopped;
            Device.Play();
        }

        void Stopped(object sender, StoppedEventArgs args)
        {
            // 自然结束或声卡断开。旧设备迟到的结束通知不能停掉同一路的新声音。
            lock (channel)
            {
                if (Interlocked.CompareExchange(ref channel.Current, null, this) != this) return;
                // 有的驱动在 Play 返回之后才报错，雷达的下一次位置更新也要遵守退避。
                if (args.Exception != null) channel.RetryAfter = MonotonicClock.Now + 2000;
            }
            Close();
            if (args.Exception != null) Warn("audio:stopped", args.Exception);
        }

        internal void Close()
        {
            Ended = true;
            try { Device.PlaybackStopped -= Stopped; } catch (Exception ex) { Warn("audio:detach", ex); }
            try { Device.Stop(); } catch (Exception ex) { Warn("audio:stop", ex); }
            try { Device.Dispose(); } catch (Exception ex) { Warn("audio:dispose", ex); }
        }

        public int Read(byte[] buffer, int offset, int count)
        {
            Array.Clear(buffer, offset, count);
            if (BM.SceneMonitor.LoadingLocked) return 0;
            int written = 0;
            while (!Ended && count - written >= 8)
            {
                int size = Math.Min(scratch.Length, (count - written) / 8 * 2);
                Array.Clear(scratch, 0, size);
                int n;
                try { n = Input.Read(scratch, 0, size); }
                catch (Exception ex) { Warn("audio:read", ex); n = 0; }
                if (n <= 0 || n > size || (n & 1) != 0)
                {
                    Ended = true;
                    break;
                }
                for (int i = 0; i < n; i++)
                {
                    float v = scratch[i];
                    scratch[i] = float.IsNaN(v) ? 0f : Math.Max(-1f, Math.Min(1f, v));
                }
                Buffer.BlockCopy(scratch, 0, buffer, offset + written, n * sizeof(float));
                written += n * sizeof(float);
            }
            // 读取期间可能恰好发生跳过、换目标或卸载，丢弃本轮已经渲染的整块。
            if (written != 0 && (BM.SceneMonitor.LoadingLocked || !ReferenceEquals(Volatile.Read(ref channel.Current), this)))
            {
                Array.Clear(buffer, offset, count);
                return 0;
            }
            // 最后一段即使不足整块也必须交出去，下一次才返回 0 让设备自然停播。
            return written;
        }
    }
}
