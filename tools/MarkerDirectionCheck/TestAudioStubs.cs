// 本工具只在内存里模拟输出设备和 WAV 读取，不打开任何真实声卡，也不链接正式游戏程序集。
using NAudio.Wave;

namespace NAudio.Wave
{
    /// <summary>只模拟外部输出设备：记录 Init/Play/Stop，可由测试主动读取活动流。</summary>
    public sealed class WaveOutEvent : IDisposable
    {
        public static readonly List<WaveOutEvent> Instances = new();
        readonly List<ISampleProvider> _active = new();

        public ISampleProvider? Provider;
        public int InitCalls;
        public int PlayCalls;
        public int StopCalls;
        public int DisposeCalls;
        public int FailNextInit;
        public int FailNextPlay;
        public int FailNextStop;
        public bool IsPlaying => _active.Count > 0;
        public int ActiveCount => _active.Count;
        public IReadOnlyList<ISampleProvider> Active => _active;

        public WaveOutEvent()
        {
            Instances.Add(this);
        }

        public void Init(ISampleProvider provider)
        {
            InitCalls++;
            if (FailNextInit > 0)
            {
                FailNextInit--;
                throw new InvalidOperationException("test-device: Init failed");
            }
            Provider = provider;
        }

        public void Play()
        {
            PlayCalls++;
            if (FailNextPlay > 0)
            {
                FailNextPlay--;
                throw new InvalidOperationException("test-device: Play failed");
            }
            if (Provider == null) throw new InvalidOperationException("test-device: no provider");
            _active.Add(Provider);
        }

        public void Stop()
        {
            StopCalls++;
            if (FailNextStop > 0)
            {
                FailNextStop--;
                throw new InvalidOperationException("test-device: Stop failed");
            }
            _active.Clear();
        }

        public void Dispose()
        {
            DisposeCalls++;
            _active.Clear();
        }

        public void ResetForTest()
        {
            _active.Clear();
            Provider = null;
            InitCalls = PlayCalls = StopCalls = DisposeCalls = 0;
            FailNextInit = FailNextPlay = FailNextStop = 0;
        }

        /// <summary>把当前真正处于 Play 状态的流相加；Stop 后旧流便不在其中。</summary>
        public float[] MixActive(int count)
        {
            var mixed = new float[count];
            foreach (var provider in _active)
            {
                var part = new float[count];
                int n = provider.Read(part, 0, count);
                for (int i = 0; i < n; i++) mixed[i] += part[i];
            }
            return mixed;
        }
    }

    /// <summary>只替代 Windows 文件读取层，把实际 PCM16 WAV 解成浮点样本供正式 LoadSampleFile 使用。</summary>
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
            for (int i = 0; i < _samples.Length; i++)
                _samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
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
}

namespace WkAccess.A11y
{
    internal static class A11yLog
    {
        public static readonly List<string> Messages = new();
        public static void Debug(string message) => Messages.Add("DEBUG " + message);
        public static void Info(string message) => Messages.Add("INFO " + message);
        public static void Warning(string message) => Messages.Add("WARN " + message);
        public static void Error(string message) => Messages.Add("ERROR " + message);
    }
}
