using System;
using NAudio.Dsp;
using NAudio.Wave;

namespace WkAccess.A11y;

/// <summary>
/// 路标声呐专用的方位滤波器组。只读 <see cref="SpatialBeep"/> 载入的 72 组实测 HRIR，
/// 预先变换成频域系数；相邻方位可在两个 5° 节点之间连续插值，跨 0° 时按环形取邻项。
/// 不改动、也不供 <see cref="SpatialPingProvider"/> 使用。
/// </summary>
internal sealed class MarkerDirectionBank
{
    internal const int DirectionCount = 72;
    internal const double DegreesPerDirection = 5.0;
    internal const int FftPower = 10;
    internal const int FftSize = 1 << FftPower;
    internal const int FilterLength = 512;
    internal const int BlockFrames = 256;
    internal const int HistoryFrames = FilterLength - 1;
    internal const int OutputStart = HistoryFrames;

    readonly Complex[][] _spectra;

    /// <summary>建立方向滤波器组并保留源 HRIR 引用，供路标声呐判断重载后是否要重建。</summary>
    internal MarkerDirectionBank(float[][][] hrirs)
    {
        if (hrirs == null || hrirs.Length != DirectionCount)
            throw new InvalidDataException("路标方位 HRIR 必须为 72 组");
        Hrirs = hrirs;
        _spectra = new Complex[DirectionCount][];
        for (int az = 0; az < DirectionCount; az++)
        {
            var pair = hrirs[az];
            if (pair == null || pair.Length < 2 || pair[0] == null || pair[1] == null
                || pair[0].Length < FilterLength || pair[1].Length < FilterLength)
                throw new InvalidDataException("路标方位 HRIR 左右耳数据不完整");

            // 左右耳分别放在实部／虚部，一次复 FFT 乘法同时完成两耳卷积。
            // 按 NAudio 正变换的缩放预先补偿，FFT 系数之外的数组保持零。
            var h = _spectra[az] = new Complex[FftSize];
            for (int i = 0; i < FilterLength; i++)
            {
                h[i].X = pair[0][i] * FftSize;
                h[i].Y = pair[1][i] * FftSize;
            }
            FastFourierTransform.FFT(true, FftPower, h);
        }
    }

    internal float[][][] Hrirs { get; }

    internal Complex[] Spectrum(int direction)
    {
        return _spectra[direction];
    }
}

/// <summary>
/// 路标声呐的专职单发声源。
/// <para>参考协作版 RadarSound.Voice 的方向处理：首块从实际目标方向起振、相邻 5° 双耳响应插值、
/// 跨越 0°/360° 走短弧、逐块平滑转向；这里只借用方向部分。</para>
/// <para>它仍是我方路标声呐的一次性样本：保持 lubiao.wav 的单次播放长度、原距离增益曲线、
/// 设置音量倍数、ExtraFade 关闭和原有尾部时长。没有循环、音高、血量或新的扫描。</para>
/// <para>Read 在音频回调中只读写预分配数组并调用 FFT，不访问游戏对象、不分配托管数组。
/// SetTarget 只替换一个不可变目标快照，游戏线程与音频线程不共用正在写入的字段。</para>
/// </summary>
internal sealed class MarkerDirectionVoice : ISampleProvider
{
    sealed class Target
    {
        internal double Direction;
        internal double Gain;
    }

    readonly MarkerDirectionBank _bank;
    readonly float[] _sample;
    readonly float[] _history = new float[MarkerDirectionBank.HistoryFrames];
    readonly Complex[] _input = new Complex[MarkerDirectionBank.FftSize];
    readonly Complex[] _output = new Complex[MarkerDirectionBank.FftSize];
    readonly Complex[] _previous = new Complex[MarkerDirectionBank.FftSize];
    int _sampleIndex;
    int _cursor = MarkerDirectionBank.FftSize;
    int _remaining;
    bool _initialized;
    bool _finished;
    double _azimuth;
    volatile Target _target;

    /// <summary>通过真实入口建立一发声源。初始目标就是首块方向与增益，不从正前方起播。</summary>
    internal MarkerDirectionVoice(MarkerDirectionBank bank, float[] sample,
        double azimuthDeg, double distMeters, double gainMin, double gainScale, double compress)
    {
        if (bank == null) throw new ArgumentNullException(nameof(bank));
        if (sample == null || sample.Length == 0) throw new ArgumentException("路标声呐样本为空", nameof(sample));
        if (!IsFiniteTarget(azimuthDeg, distMeters) || !IsFinite(gainMin) || !IsFinite(gainScale) || !IsFinite(compress))
            throw new ArgumentOutOfRangeException("路标声呐方位或增益不是有限数");

        _bank = bank;
        _sample = sample;
        _target = MakeTarget(azimuthDeg, distMeters, gainMin, gainScale, compress);
        // 与原 SpatialPingProvider 的收尾口径一致：样本之后仍交出整整 FilterLength 帧，
        // 足够覆盖 511 个 FIR 尾样；最后由 Read 返回 0 结束本次单发。
        _remaining = sample.Length + MarkerDirectionBank.FilterLength;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(SpatialBeep.SR, 2);
    }

    public WaveFormat WaveFormat { get; }

    /// <summary>用于离线校验当前已渲染块的方向位置（单位为 5° 索引，0..72）。</summary>
    internal double RenderedDirection => _azimuth;

    /// <summary>播放中每 33ms 位置更新只改目标；非法输入安静忽略，保留上一份可信目标。</summary>
    internal void SetTarget(double azimuthDeg, double distMeters, double gainMin, double gainScale, double compress)
    {
        if (!IsFiniteTarget(azimuthDeg, distMeters) || !IsFinite(gainMin) || !IsFinite(gainScale) || !IsFinite(compress))
            return;
        var next = MakeTarget(azimuthDeg, distMeters, gainMin, gainScale, compress);
        var last = _target;
        if (last.Direction == next.Direction && last.Gain == next.Gain) return;
        _target = next;
    }

    internal static bool IsFiniteTarget(double azimuthDeg, double distMeters)
    {
        return IsFinite(azimuthDeg) && IsFinite(distMeters);
    }

    static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    static Target MakeTarget(double azimuthDeg, double distMeters, double gainMin, double gainScale, double compress)
    {
        double raw = (1.0 - (distMeters - 3.0) * 0.06) * compress;
        double gain = Clamp(raw, gainMin, 1.0 * compress) * Clamp(gainScale, 0.0, 1.0);
        return new Target
        {
            Direction = NormalizeDirection(azimuthDeg),
            Gain = gain,
        };
    }

    /// <summary>角度归一化到 [0,360)，再除以 5 得到可插值的连续方向索引。</summary>
    static double NormalizeDirection(double azimuthDeg)
    {
        double normalized = azimuthDeg % 360.0;
        if (normalized < 0) normalized += 360.0;
        return normalized / MarkerDirectionBank.DegreesPerDirection;
    }

    static double Clamp(double value, double lo, double hi)
    {
        return value < lo ? lo : (value > hi ? hi : value);
    }

    public int Read(float[] buffer, int offset, int count)
    {
        if (_finished) return 0;
        int frames = count / 2;
        int written = 0;
        for (int i = 0; i < frames; i++)
        {
            if (_remaining <= 0)
            {
                _finished = true;
                break;
            }
            if (_cursor >= MarkerDirectionBank.OutputStart + MarkerDirectionBank.BlockFrames)
            {
                if (!Render())
                {
                    _finished = true;
                    break;
                }
            }
            buffer[offset + i * 2] = _output[_cursor].X;
            buffer[offset + i * 2 + 1] = _output[_cursor].Y;
            _cursor++;
            _remaining--;
            written++;
        }
        if (_remaining == 0) _finished = true;
        return written * 2;
    }

    bool Render()
    {
        var next = _target;
        if (!_initialized)
        {
            // 首块必须直接落在当前目标的方向；初始化没有任何从 0° 或上一目标滑入的过程。
            _azimuth = next.Direction;
            _initialized = true;
        }

        // 跨 0° 时在环形 72 个节点上取最短有符号差；随后每块向目标推进 45%，
        // 相邻 5° 之间连续插值，不四舍五入到某个 HRIR 节点。
        double delta = (next.Direction - _azimuth + 108.0) % 72.0 - 36.0;
        double endAz = Math.Abs(delta) < 0.002
            ? next.Direction
            : (_azimuth + delta * 0.45 + 72.0) % 72.0;
        bool turning = _azimuth != endAz;

        // 标准 overlap-save：前 511 帧是上一次真实输入，接着 256 帧新输入，其后补零。
        // 因此 511..766 位置是当前 256 帧的完整无混叠线性卷积。
        for (int i = 0; i < MarkerDirectionBank.HistoryFrames; i++)
        {
            _input[i].X = _history[i];
            _input[i].Y = 0f;
        }
        for (int i = 0; i < MarkerDirectionBank.BlockFrames; i++)
        {
            int index = _sampleIndex + i;
            float value = index < _sample.Length ? _sample[index] : 0f;
            int at = MarkerDirectionBank.HistoryFrames + i;
            _input[at].X = value;
            _input[at].Y = 0f;
        }
        for (int i = MarkerDirectionBank.HistoryFrames + MarkerDirectionBank.BlockFrames; i < MarkerDirectionBank.FftSize; i++)
        {
            _input[i].X = 0f;
            _input[i].Y = 0f;
        }

        // 保存下一块的 511 帧历史：丢掉最旧的 256 帧，追加这 256 帧新输入。
        for (int i = 0; i < MarkerDirectionBank.HistoryFrames - MarkerDirectionBank.BlockFrames; i++)
            _history[i] = _history[i + MarkerDirectionBank.BlockFrames];
        for (int i = 0; i < MarkerDirectionBank.BlockFrames; i++)
            _history[i + MarkerDirectionBank.HistoryFrames - MarkerDirectionBank.BlockFrames] = _input[MarkerDirectionBank.HistoryFrames + i].X;
        _sampleIndex += MarkerDirectionBank.BlockFrames;

        FastFourierTransform.FFT(true, MarkerDirectionBank.FftPower, _input);
        Filter(endAz, _output);
        if (turning) Filter(_azimuth, _previous);

        double gain = next.Gain;
        for (int i = MarkerDirectionBank.OutputStart; i < MarkerDirectionBank.OutputStart + MarkerDirectionBank.BlockFrames; i++)
        {
            float t = (i - MarkerDirectionBank.OutputStart + 1f) / MarkerDirectionBank.BlockFrames;
            double left = _output[i].X, right = _output[i].Y;
            if (turning)
            {
                left = _previous[i].X * (1f - t) + left * t;
                right = _previous[i].Y * (1f - t) + right * t;
            }
            _output[i].X = (float)(left * gain);
            _output[i].Y = (float)(right * gain);
        }

        _azimuth = endAz;
        _cursor = MarkerDirectionBank.OutputStart;
        return true;
    }

    void Filter(double direction, Complex[] result)
    {
        int lower = (int)direction;
        if (lower < 0) lower = 0;
        if (lower >= MarkerDirectionBank.DirectionCount) lower = MarkerDirectionBank.DirectionCount - 1;
        int upper = (lower + 1) % MarkerDirectionBank.DirectionCount;
        float fraction = (float)(direction - lower);
        var a = _bank.Spectrum(lower);
        var b = _bank.Spectrum(upper);
        for (int i = 0; i < MarkerDirectionBank.FftSize; i++)
        {
            float hx = a[i].X + (b[i].X - a[i].X) * fraction;
            float hy = a[i].Y + (b[i].Y - a[i].Y) * fraction;
            float ix = _input[i].X;
            float iy = _input[i].Y;
            result[i].X = ix * hx - iy * hy;
            result[i].Y = ix * hy + iy * hx;
        }
        FastFourierTransform.FFT(false, MarkerDirectionBank.FftPower, result);
    }
}
