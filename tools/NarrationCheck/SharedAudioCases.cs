using NAudio.Wave;
using System.Runtime.CompilerServices;
using static OpeningCases;

// 和游戏中两个标记来源同名、同字段类型。真实 Harmony 补丁通过程序集查找并挂到以下方法。
namespace b1
{
    internal sealed class BUS_AKMgrComp
    {
        private uint CurSubtitleReqID;
        private int CurSubtitle_BindPlayingID = -1;
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal void OnAkEventCallBack_Marker(uint request, int bound, int playing)
        { CurSubtitleReqID = request; CurSubtitle_BindPlayingID = bound; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal void StopSubtitle() => CurSubtitle_BindPlayingID = -1;
    }
}
namespace B1UI.GSUI
{
    internal sealed class PrueUISoundPlayHelper
    {
        private uint CurSubtitleReqID;
        private int CurSubtitle_BindPlayingID = -1;
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal void OnAkEventCallBack_Marker(uint request, int bound, int playing)
        { CurSubtitleReqID = request; CurSubtitle_BindPlayingID = bound; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal void StopSubtitle() => CurSubtitle_BindPlayingID = -1;
    }
}

internal static class SharedAudioCases
{
    private sealed class Input : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);
        internal Action? OnRead;
        internal float Value;
        public int Read(float[] data, int start, int count)
        {
            OnRead?.Invoke();
            if (Value == 0) return 0;
            Array.Fill(data, Value, start, count);
            return count;
        }
    }

    private static MovieInstance Play()
    {
        var m = Opening();
        m.Move(EMoviePlayState.StartSequencePlaying);
        Harness.Advance(0);
        TickTo(m, 0.9);
        Check.True(NarrationAudio.IsPlaying, "旁白已开始");
        return m;
    }

    internal static void Run()
    {
        Program.Case("M01", "二郎神过场第二句中途跳过，随后十秒无残音或复播", () =>
        {
            Harness.Apply();
            var m = Opening(1102031, 3, DescriptionBank.TrialDirectory +
                "LS_mgd_start_cpt020_seq030.LS_mgd_start_cpt020_seq030");
            m.Player.Duration = 28.333f;
            m.Move(EMoviePlayState.StartSequencePlaying);
            Harness.Advance(0);
            float peak = 0;
            for (int i = 0; i < 92; i++) peak = Math.Max(peak, Harness.LastDevice.PeakOfFrames(1764));
            Check.True(peak > 0, "首句有声");
            TickTo(m, 3.7);
            Check.True(Harness.LastDevice.PeakOfFrames(11025) > 0 && NarrationAudio.IsPlaying, "第二句正在出声");
            m.Move(EMoviePlayState.Skipping);
            Check.Equal(0, GameFrameTick.Entries.Count, "立即撤销进度检查");
            Check.True(!NarrationAudio.IsPlaying, "立即清空旁白");
            AudioDescriptionHandler.Closed(1102031, 3);
            for (int i = 0; i < 250; i++)
            {
                Harness.Advance(40);
                var block = Harness.LastDevice.ReadFrames(1764);
                Check.True(block.Length == 3528 && block.All(v => v == 0), "跳过后静音块 " + i);
            }
            Check.Equal(0, A11yTolk.Spoken.Count, "无补读");
        });

        Program.Case("M02", "字幕隐藏时两个对白源都能打断，最后一个人结束才放行", () =>
        {
            Harness.Apply();
            var m = Play();
            var actor = new b1.BUS_AKMgrComp();
            var ui = new B1UI.GSUI.PrueUISoundPlayHelper();
            actor.OnAkEventCallBack_Marker(1, 5, 6);
            actor.OnAkEventCallBack_Marker(1, 5, 5);
            Check.True(NarrationAudio.IsPlaying, "播放编号不符或请求没变时保持原句");
            actor.OnAkEventCallBack_Marker(2, 5, 5);
            Check.True(!NarrationAudio.IsPlaying, "有效标记立即停声");
            ui.OnAkEventCallBack_Marker(7, 3, 3);
            actor.StopSubtitle();
            TickTo(m, 4.5);
            Check.True(!NarrationAudio.IsPlaying, "第二个说话人仍在场");
            ui.StopSubtitle();
            TickTo(m, 4.8);
            Check.True(!NarrationAudio.IsPlaying, "不补过期句");
            TickTo(m, 8.4); // 第三句 8190 ms，在允许的 600 ms 窗口内。
            Check.True(NarrationAudio.IsPlaying, "新的正常句可以开始");
            ui.OnAkEventCallBack_Marker(8, 8, 8);
            Check.True(!NarrationAudio.IsPlaying, "UI 对白也能立即停声");
            m.Move(EMoviePlayState.Skipping);
            Play();
            GC.KeepAlive(ui);
        });

        Program.Case("M03", "主输出失败自动切兼容，断线后只播新提示音", () =>
        {
            var tries = new List<bool>();
            ResidentAudio.Start(compat => {
                tries.Add(compat);
                var d = Harness.CreateDevice();
                d.ThrowPlay = !compat;
                return d;
            });
            Check.Sequence(new[] { false, true }, tries, "先首选后兼容");
            Harness.Apply();
            Play();
            var prior = Harness.LastDevice;
            prior.Stop();
            ResidentAudio.Submit(AudioLane.StoryEnd, new Input { Value = 0.25f });
            Check.True(prior.Events.Contains("dispose") && !NarrationAudio.IsPlaying, "断线清旧声部");
            Check.Sequence(new[] { false, true, true }, tries, "后续直接兼容");
            Check.True(Harness.LastDevice.ReadFrames(4096).All(x => x == 0.25f), "只有新音");
        });

        Program.Case("M04", "混音限幅、清旁白不清提示音、旧句结束不清新句", () =>
        {
            var device = Harness.LastDevice;
            ResidentAudio.Submit(AudioLane.StoryEnd, new Input { Value = .25f });
            ResidentAudio.Submit(AudioLane.Description, new Input { Value = .9f });
            Check.True(device.ReadFrames(4096).All(x => x == 1), "混音限幅");
            NarrationAudio.Clear();
            Check.True(device.ReadFrames(64).All(x => x == .25f), "保留提示音");
            ResidentAudio.Submit(AudioLane.Description, new Input {
                OnRead = () => ResidentAudio.Submit(AudioLane.Description, new Input { Value = .5f })
            });
            device.ReadFrames(64);
            Check.True(device.ReadFrames(64).All(x => x == .75f), "旧声部结束没有清掉新提交");
            ResidentAudio.Submit(AudioLane.StoryStart, new Input { OnRead = () => throw new IOException() });
            Check.True(device.ReadFrames(64).All(x => x == .75f), "坏声部独立清理");
            StorySounds.Stop();
            Check.True(device.ReadFrames(64).All(x => x == .5f), "提示音回收独立");
            ResidentAudio.Stop();
            Check.True(!ResidentAudio.Submit(AudioLane.Description, new Input { Value = 1 }), "卸载后不重建设备");
            Check.True(device.ReadFrames(64).All(x => x == 0), "旧设备无残留");
        });
    }
}
