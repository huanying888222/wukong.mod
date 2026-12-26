using System.Globalization;
using System.Text;
using NAudio.Wave;
using WkAccess.A11y;

namespace MarkerDirectionCheck;

/// <summary>只在最终干净全量运行时生成离线试听WAV、72+方位能量/到达差表和切换块数据。</summary>
internal static class Artifacts
{
    const int FullFrames = 35280 + 512;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static void Generate()
    {
        string dir = Path.Combine(Program.OutDir, "samples");
        Directory.CreateDirectory(dir);
        var bank = new MarkerDirectionBank(Prod.Hrirs);
        var sample = Prod.MarkerSample;

        // 0.8秒单发完整输出，未经后期归一化；用 PCM16 写成本地可试听文件。
        var samples = new (double angle, string name)[]
        {
            (0, "front_000"), (45, "front_right_045"), (90, "right_090"),
            (180, "back_180"), (270, "left_270"), (22, "fractional_022"),
        };
        foreach (var (angle, name) in samples)
        {
            var voice = new MarkerDirectionVoice(bank, sample, angle, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
            var output = AudioHarness.ReadFrames(voice, FullFrames);
            WriteWav(Path.Combine(dir, "new_" + name + ".wav"), output, FullFrames);
        }
        var old = new SpatialPingProvider(Prod.Hrirs, sample) { ExtraFade = false };
        old.SetTarget(90, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
        var oldOutput = AudioHarness.ReadFrames(old, FullFrames);
        WriteWav(Path.Combine(dir, "before_090_front_slide.wav"), oldOutput, FullFrames);

        // 方位表：真实 HRIR 的脉冲响应，输出的是生产 MarkerDirectionVoice 的样本结果。
        var pulse = new float[1024];
        pulse[100] = 1f;
        var angles = new List<double>();
        for (int i = 0; i < 72; i++) angles.Add(i * 5.0);
        angles.AddRange(new[] { 1.0, 22.0, 22.5, 37.5, 45.5, 90.25, 123.4, 179.0, 181.0, 359.0 });
        var csv = new StringBuilder();
        csv.AppendLine("angle_deg,direction_index,energy_left,energy_right,energy_total,ild_right_over_left_db,right_leads_left_samples,itd_microseconds,peak_left,peak_right,first_audible_frame_over_1e-6,first_block_energy_left,first_block_energy_right");
        foreach (double angle in angles)
        {
            var voice = new MarkerDirectionVoice(bank, pulse, angle, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
            var got = AudioHarness.ReadFrames(voice, 1024 + 512);
            int frames = got.Length / 2;
            var (el, er) = AudioHarness.EarEnergy(got);
            double ild = el > 0 && er > 0 ? 10 * Math.Log10(er / el) : double.NaN;
            int corrLag = BestLag(got, frames, 100, 512, 128);
            // sum L[n] * R[n+lag] 在 lag=-d 最大，表示右耳响应比左耳提前 d 个采样到达。
            int rightLeads = -corrLag;
            double peakL = 0, peakR = 0;
            for (int i = 0; i < frames; i++)
            {
                peakL = Math.Max(peakL, Math.Abs(got[i * 2]));
                peakR = Math.Max(peakR, Math.Abs(got[i * 2 + 1]));
            }
            var (fl, fr) = AudioHarness.EarEnergy(got, 0, Math.Min(256, frames));
            int first = AudioHarness.FirstFrameAbove(got, 1e-6);
            csv.AppendLine(string.Join(",", new[]
            {
                F(angle), F(voice.RenderedDirection), F(el), F(er), F(el + er), F(ild), rightLeads.ToString(Inv),
                F(rightLeads / 44100.0 * 1_000_000.0), F(peakL), F(peakR), first.ToString(Inv), F(fl), F(fr),
            }));
        }
        File.WriteAllText(Path.Combine(Program.OutDir, "azimuth-table.csv"), csv.ToString(), new UTF8Encoding(false));

        // 首个256帧的左右耳采样：新版、旧版和独立时域直接卷积三者并列。
        var firstNew = new MarkerDirectionVoice(bank, sample, 90, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
        var newFirst = AudioHarness.ReadFrames(firstNew, 256);
        var oldFirstVoice = new SpatialPingProvider(Prod.Hrirs, sample) { ExtraFade = false };
        oldFirstVoice.SetTarget(90, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
        var oldFirst = AudioHarness.ReadFrames(oldFirstVoice, 256);
        var direct = AudioHarness.DirectConvolve(sample, 90, 3, 1, 256);
        var firstCsv = new StringBuilder();
        firstCsv.AppendLine("frame,new_left,new_right,before_left,before_right,direct_left,direct_right");
        for (int i = 0; i < 256; i++)
        {
            firstCsv.AppendLine(string.Join(",", new[]
            {
                i.ToString(Inv), F(newFirst[i * 2]), F(newFirst[i * 2 + 1]),
                F(oldFirst[i * 2]), F(oldFirst[i * 2 + 1]), F(direct[0][i * 2]), F(direct[1][i * 2 + 1]),
            }));
        }
        File.WriteAllText(Path.Combine(Program.OutDir, "first-block-090-samples.csv"), firstCsv.ToString(), new UTF8Encoding(false));

        WriteSwitch(bank, sample, 90, 95, Path.Combine(Program.OutDir, "switch-90-to-95.csv"));
        WriteSwitch(bank, sample, 359, 1, Path.Combine(Program.OutDir, "switch-359-to-1.csv"));
        File.WriteAllText(Path.Combine(dir, "README.txt"),
            "MarkerDirectionCheck 离线试听样本\r\n" +
            "全部由真实 lubiao.wav + tools/soundtest2 HRIR 经生产 MarkerDirectionVoice / 未改的旧 SpatialPingProvider 渲染。\r\n" +
            "只写本地 PCM16 立体声 WAV，未打开声卡、未播放设备。distance=3m, volume=100, 44.1kHz, 35792帧(约0.8115秒)。\r\n" +
            "new_*.wav 是新路标声呐；before_090_front_slide.wav 是修前同输入旧方向实现，供对照从正前滑入。\r\n",
            new UTF8Encoding(false));
    }

    static string F(double value) => value.ToString("G9", Inv);

    static int BestLag(float[] stereo, int frames, int responseStart, int responseLength, int maxLag)
    {
        int best = 0;
        double bestValue = double.NegativeInfinity;
        for (int lag = -maxLag; lag <= maxLag; lag++)
        {
            double sum = 0;
            for (int n = 0; n < responseLength; n++)
            {
                int r = n + lag;
                if (r < 0 || r >= responseLength) continue;
                int li = responseStart + n, ri = responseStart + r;
                if (li >= frames || ri >= frames) continue;
                sum += stereo[li * 2] * stereo[ri * 2 + 1];
            }
            if (sum > bestValue)
            {
                bestValue = sum;
                best = lag;
            }
        }
        return best;
    }

    static void WriteSwitch(MarkerDirectionBank bank, float[] sample, double from, double to, string path)
    {
        var voice = new MarkerDirectionVoice(bank, sample, from, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
        var csv = new StringBuilder();
        csv.AppendLine("block,raw_direction_index,unwrapped_direction_degrees,block_energy_left,block_energy_right,block_peak");
        double prev = AudioHarness.DirectionIndex(from), unwrapped = prev;
        for (int block = 0; block < 24; block++)
        {
            if (block == 1) voice.SetTarget(to, 3, AudioHarness.MarkerFloor, 1.0, AudioHarness.MarkerNear);
            var output = AudioHarness.ReadFrames(voice, 256);
            double raw = voice.RenderedDirection;
            if (block > 0)
            {
                double diff = (raw - prev + 36.0) % 72.0;
                if (diff < 0) diff += 72.0;
                diff -= 36.0;
                unwrapped += diff;
            }
            prev = raw;
            var (el, er) = AudioHarness.EarEnergy(output);
            csv.AppendLine(string.Join(",", new[]
            {
                block.ToString(Inv), F(raw), F(unwrapped * 5.0), F(el), F(er), F(AudioHarness.Peak(output)),
            }));
        }
        File.WriteAllText(path, csv.ToString(), new UTF8Encoding(false));
    }

    static void WriteWav(string path, float[] stereo, int frames)
    {
        int dataBytes = frames * 4;
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var bw = new BinaryWriter(fs, Encoding.ASCII, leaveOpen: false);
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)2);
        bw.Write(44100);
        bw.Write(44100 * 4);
        bw.Write((short)4);
        bw.Write((short)16);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);
        for (int i = 0; i < frames * 2; i++)
        {
            double v = Math.Max(-1.0, Math.Min(1.0, stereo[i]));
            short s = v >= 0 ? (short)Math.Round(v * 32767.0) : (short)Math.Round(v * 32768.0);
            bw.Write(s);
        }
    }
}
