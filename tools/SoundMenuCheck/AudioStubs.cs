// 只模拟外部输出设备与 WAV 读取。生产 SpatialBeep/KillCueAudio 的采样选择、增益、HRTF、混音与收尾全部真实执行。
using NAudio.Wave;

namespace NAudio.Wave
{
    /// <summary>内存设备：记录 Init/Play/Stop，接收真实生产 provider 的 float PCM；不打开任何声卡。</summary>
    public sealed class WaveOutEvent : IWavePlayer, IDisposable
    {
        public static readonly List<WaveOutEvent> Instances = new();
        public ISampleProvider? SampleProvider;
        public IWaveProvider? ByteProvider;
        public int DesiredLatency { get; set; }
        public int NumberOfBuffers { get; set; }
        public int InitCalls, PlayCalls, StopCalls, DisposeCalls;
        public float Volume { get; set; } = 1f;
        public PlaybackState PlaybackState { get; private set; }
        public WaveFormat? OutputWaveFormat => ByteProvider?.WaveFormat ?? SampleProvider?.WaveFormat;
        public bool IsPlaying => PlaybackState == PlaybackState.Playing;
#pragma warning disable CS0067
        public event EventHandler<StoppedEventArgs>? PlaybackStopped;
#pragma warning restore CS0067

        public WaveOutEvent(bool track = true)
        {
            if (track) Instances.Add(this);
        }
        public void Init(IWaveProvider provider)
        {
            InitCalls++; ByteProvider = provider; SampleProvider = null; PlaybackState = PlaybackState.Stopped;
        }
        public void Init(ISampleProvider provider)
        {
            InitCalls++; SampleProvider = provider; ByteProvider = null; PlaybackState = PlaybackState.Stopped;
        }
        public void Play()
        {
            PlayCalls++;
            if (ByteProvider == null && SampleProvider == null) throw new InvalidOperationException("test device: provider not initialized");
            PlaybackState = PlaybackState.Playing;
        }
        public void Pause() => PlaybackState = PlaybackState.Paused;
        public void Stop() { StopCalls++; PlaybackState = PlaybackState.Stopped; }
        public void Dispose() { DisposeCalls++; PlaybackState = PlaybackState.Stopped; }

        public void ResetCounters() { InitCalls = PlayCalls = StopCalls = DisposeCalls = 0; }

        /// <summary>从真实 provider 读立体声 float 帧；字节 provider 为 IEEE float 小端（KillCuePcmProvider/NAudio core）。</summary>
        public float[] ReadInterleaved(int frames)
        {
            if (SampleProvider != null)
            {
                var result = new float[frames * 2];
                int got = 0;
                while (got < result.Length)
                {
                    int n = SampleProvider.Read(result, got, result.Length - got);
                    if (n <= 0) break;
                    got += n;
                }
                if (got == result.Length) return result;
                Array.Resize(ref result, got);
                return result;
            }
            if (ByteProvider != null)
            {
                var bytes = new byte[frames * 8];
                int got = 0;
                while (got < bytes.Length)
                {
                    int n = ByteProvider.Read(bytes, got, bytes.Length - got);
                    if (n <= 0) break;
                    got += n;
                }
                int samples = got / 4;
                var result = new float[samples];
                for (int i = 0; i < samples; i++) result[i] = BitConverter.ToSingle(bytes, i * 4);
                return result;
            }
            return Array.Empty<float>();
        }
    }

    public sealed class AudioFileReader : ISampleProvider, IDisposable
    {
        readonly float[] _samples;
        int _position;
        public WaveFormat WaveFormat { get; }
        public AudioFileReader(string path)
        {
            using var reader = new WaveFileReader(path);
            var sourceFormat = reader.WaveFormat;
            if (sourceFormat.Encoding != WaveFormatEncoding.Pcm || sourceFormat.BitsPerSample != 16)
                throw new InvalidDataException("test AudioFileReader only accepts PCM16 WAV");
            var bytes = new byte[reader.Length];
            int read = 0;
            while (read < bytes.Length)
            {
                int n = reader.Read(bytes, read, bytes.Length - read);
                if (n <= 0) break;
                read += n;
            }
            int channels = sourceFormat.Channels;
            _samples = new float[read / 2];
            for (int i = 0; i < _samples.Length; i++) _samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sourceFormat.SampleRate, channels);
        }
        public ISampleProvider ToSampleProvider() => this;
        public int Read(float[] buffer, int offset, int count)
        {
            int n = Math.Min(count, _samples.Length - _position);
            if (n <= 0) return 0;
            Array.Copy(_samples, _position, buffer, offset, n);
            _position += n;
            return n;
        }
        public void Dispose() { }
    }

    public static class SoundMenuAudioProbe
    {
        public static float[] Slice(float[] all, int startFrame, int frames)
        {
            int start = startFrame * 2;
            if (start >= all.Length) return Array.Empty<float>();
            int n = Math.Min(frames * 2, all.Length - start);
            var r = new float[n];
            Array.Copy(all, start, r, 0, n);
            return r;
        }
        public static double Rms(float[] pcm)
        {
            double sum = 0; int n = 0;
            for (int i = 0; i < pcm.Length; i++) { sum += (double)pcm[i] * pcm[i]; n++; }
            return n == 0 ? 0 : Math.Sqrt(sum / n);
        }
        public static bool Same(float[] a, float[] b, double eps = 1e-7)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > eps) return false;
            return true;
        }
    }
}
