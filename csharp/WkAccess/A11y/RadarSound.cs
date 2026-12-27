using NAudio.Dsp;
using Complex = NAudio.Dsp.Complex;

namespace WkAccess.A11y;

// AD659 的雷达循环。这里只有一只锁定目标，切换时直接撤下旧音轨。
// 512 个历史样本 + 512 个新样本。左右耳分别放实部和虚部，一次逆变换还原双耳。
internal sealed class RadarSound
{
    const int Power = 10, Size = 1 << Power, Block = Size / 2;
    readonly Complex[][] directions;
    readonly float[] loop;

    public RadarSound(float[] source, float[][][] filters)
    {
        if (source.Length < 4 || filters.Length != 72) throw new InvalidDataException("Invalid radar audio");
        // 原音本身首尾连续。完整保留周期，跨界时保留双耳卷积历史。
        loop = source;
        directions = new Complex[filters.Length][];
        for (int az = 0; az < filters.Length; az++)
        {
            var pair = filters[az];
            var h = directions[az] = new Complex[Size];
            // NAudio 的正变换会除以 Size，预先补偿滤波器的系数。
            for (int i = 0; i < Block; i++)
            {
                h[i].X = pair[0][i] * Size;
                h[i].Y = pair[1][i] * Size;
            }
            FastFourierTransform.FFT(true, Power, h);
        }
    }

    internal sealed class Voice : NAudio.Wave.ISampleProvider
    {
        public NAudio.Wave.WaveFormat WaveFormat { get; } = NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(SpatialBeep.SR, 2);
        int remaining;
        public Voice(RadarSound sound, bool preview)
        {
            this.sound = sound;
            remaining = preview ? SpatialBeep.SR * 3 * 2 : -1;
        }
        public int Read(float[] buffer, int offset, int count)
        {
            int n = (remaining < 0 ? count : Math.Min(remaining, count)) & ~1;
            if (cut || n == 0) return 0;
            Array.Clear(buffer, offset, n);
            Mix(buffer, offset, n);
            if (remaining >= 0)
            {
                const int fade = SpatialBeep.SR / 20 * 2;
                for (int i = Math.Max(0, remaining - fade); i < n; i += 2)
                {
                    float scale = (remaining - i - 2f) / fade;
                    buffer[offset+i] *= scale;
                    buffer[offset+i+1] *= scale;
                }
                remaining -= n;
            }
            return n;
        }

        readonly RadarSound sound;
        readonly float[] history = new float[Block];
        readonly Complex[] input = new Complex[Size], output = new Complex[Size], previous = new Complex[Size];
        int cursor = Size;
        double azimuth, phase, rate = 1;
        float gain;
        bool initialized;
        volatile bool cut;
        sealed class Target
        {
            public double Direction, Rate;
            public float Gain;
        }
        volatile Target target = new Target { Rate = 1 };
        public void Cut() => cut = true;

        // 角度以相邻的 5 度双耳响应为插值节点；不把位置四舍五入到节点上。
        public void SetTarget(double angle, double meters, double life, double volume)
        {
            var last = target;
            if (double.IsNaN(angle) || double.IsInfinity(angle)) return;
            double direction = ((angle % 360 + 360) % 360) / 5;
            double pitch = life >= 0 && life <= 100 ? Math.Pow(2, life / 100 - 1) : last.Rate;
            double distance = meters >= 0 ? Math.Min(20, meters) : 20;
            double distanceGain = Math.Max(0.04, Math.Min(1, 1 - (distance - 3) * 0.06));
            double fade = 1 - 0.7 * Math.Max(0, Math.Min(0.55, (distance - 8) * 0.03));
            float level = (float)(volume * distanceGain * fade);
            if (last.Direction == direction && last.Rate == pitch && last.Gain == level) return;
            target = new Target { Direction = direction, Rate = pitch, Gain = level };
        }

        void Mix(float[] buffer, int offset, int count)
        {
            for (int i = offset; i < offset + count; i += 2)
            {
                if (cut) return;
                if (cursor == Size) Render();
                buffer[i] += output[cursor].X;
                buffer[i+1] += output[cursor++].Y;
            }
        }

        void Render()
        {
            var next = target;
            var wave = sound.loop;
            if (!initialized) { azimuth = next.Direction; rate = next.Rate; initialized = true; }
            // 过正北取最短方向，音高与距离在多个音频块内平滑收敛。
            double delta = (next.Direction - azimuth + 108) % 72 - 36;
            double endAz = Math.Abs(delta) < 0.002 ? next.Direction : (azimuth + delta * 0.45 + 72) % 72;
            double endRate = rate + (next.Rate - rate) * 0.2;
            if (Math.Abs(next.Rate-endRate) < 1e-6) endRate = next.Rate;
            double step = (endRate - rate) / Block;
            float endGain = gain + (next.Gain - gain) * 0.32f;
            if (Math.Abs(next.Gain - endGain) < 1e-6f) endGain = next.Gain;
            for (int i = 0; i < Block; i++)
            {
                int a = (int)phase;
                int b = a + 1 == wave.Length ? 0 : a + 1;
                float s = (float)(wave[a] + (wave[b] - wave[a]) * (phase - a));
                phase += rate += step;
                if (phase >= wave.Length) phase -= wave.Length;
                input[i].X = history[i];
                input[Block+i].X = history[i] = s;
                input[i].Y = input[Block+i].Y = 0;
            }
            rate = endRate;
            FastFourierTransform.FFT(true, Power, input);
            Filter(endAz, output);
            bool turning = azimuth != endAz;
            if (turning) Filter(azimuth, previous);
            for (int i = Block; i < Size; i++)
            {
                float t = (i - Block + 1f) / Block;
                float g = gain + (endGain - gain) * t;
                if (turning)
                {
                    output[i].X = previous[i].X * (1-t) + output[i].X * t;
                    output[i].Y = previous[i].Y * (1-t) + output[i].Y * t;
                }
                output[i].X *= g;
                output[i].Y *= g;
            }
            azimuth = endAz;
            gain = endGain;
            cursor = Block;
        }

        void Filter(double direction, Complex[] result)
        {
            int lower = (int)direction;
            float fraction = (float)(direction - lower);
            var a = sound.directions[lower];
            var b = sound.directions[(lower + 1) % sound.directions.Length];
            for (int i = 0; i < Size; i++)
            {
                float x = a[i].X + (b[i].X - a[i].X) * fraction;
                float y = a[i].Y + (b[i].Y - a[i].Y) * fraction;
                result[i].X = input[i].X * x - input[i].Y * y;
                result[i].Y = input[i].X * y + input[i].Y * x;
            }
            FastFourierTransform.FFT(false, Power, result);
        }
    }
}
