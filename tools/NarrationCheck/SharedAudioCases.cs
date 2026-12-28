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
            Check.True(Harness.LastDevice.Events.SequenceEqual(new[] { "init", "play", "stop", "dispose" }), "跳过清空设备队列");
            CheckSilent(Harness.LastDevice);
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

        Program.Case("M03", "按需开 WaveOut，断线后重开同一路只播新提示音", () =>
        {
            var tries = new List<AudioLane>();
            ResidentAudio.Start(lane => { tries.Add(lane); return Harness.CreateDevice(); });
            Check.Equal(0, tries.Count, "不预开声卡");
            Harness.Apply();
            Play();
            var prior = Harness.LastDevice;
            prior.Stop();
            prior.StopSignal();
            Check.True(prior.Events.Contains("dispose") && !NarrationAudio.IsPlaying, "断线清旧声部");
            ResidentAudio.Submit(AudioLane.Description, new Input { Value = 0.25f });
            Check.Sequence(new[] { AudioLane.Description, AudioLane.Description }, tries, "仅按需开两次");
            Check.True(Harness.LastDevice.ReadFrames(4096).SequenceEqual(Enumerable.Repeat(.25f, 8192)), "只有新音");
            CheckSilent(prior);
        });

        Program.Case("M04", "分路限幅、清旁白不清提示音、旧句结束不清新句", () =>
        {
            ResidentAudio.Submit(AudioLane.StoryEnd, new Input { Value = .25f });
            var cue = Harness.LastDevice;
            ResidentAudio.Submit(AudioLane.Description, new Input { Value = 1.5f });
            var device = Harness.LastDevice;
            Check.True(device != cue && device.ReadFrames(4096).SequenceEqual(Enumerable.Repeat(1f, 8192)), "独立限幅");
            NarrationAudio.Clear();
            Check.True(cue.ReadFrames(64).SequenceEqual(Enumerable.Repeat(.25f, 128)), "保留提示音");
            ResidentAudio.Submit(AudioLane.Description, new Input {
                OnRead = () => ResidentAudio.Submit(AudioLane.Description, new Input { Value = .5f })
            });
            var old = Harness.LastDevice;
            var late = old.CaptureStop(new IOException());
            Check.Equal(0, old.ReadFrames(64).Length, "旧声部结束");
            var fresh = Harness.LastDevice;
            late();
            Check.True(fresh.ReadFrames(64).SequenceEqual(Enumerable.Repeat(.5f, 128)), "旧声部没有清掉新提交");
            ResidentAudio.Submit(AudioLane.StoryStart, new Input { OnRead = () => throw new IOException() });
            Check.Equal(0, Harness.LastDevice.ReadFrames(64).Length, "坏声部独立清理");
            StorySounds.Stop();
            Check.True(fresh.ReadFrames(64).SequenceEqual(Enumerable.Repeat(.5f, 128)), "提示音回收独立");
            ResidentAudio.Stop();
            Check.True(!ResidentAudio.Submit(AudioLane.Description, new Input { Value = 1 }), "卸载后不重建设备");
            CheckSilent(fresh);
        });

        Program.Case("M05", "序章原声自然结束，三块复用缓冲尾部与随后十秒无残音", () =>
        {
            Harness.Apply();
            Play();
            var device = Harness.LastDevice;
            var blocks = Enumerable.Range(0, 3).Select(_ => new byte[1764 * 8]).ToArray();
            int total = 0;
            bool heard = false;
            for (int i = 0; i < 1000; i++)
            {
                var b = blocks[i % 3];
                int n = device.Provider!.Read(b, 0, b.Length);
                Check.True(b.Skip(n).All(x => x == 0), "短读尾部清零");
                if (n == 0) break;
                total += n;
                heard |= b.Any(x => x != 0);
            }
            Check.True(heard && total > 0 && !NarrationAudio.IsPlaying, "有效录音播完停流");
            device.StopSignal();
            Check.True(device.Events.Count(x => x == "dispose") == 1, "自然结束释放一次");
            CheckSilent(device);
        });

        Program.Case("M06", "雷达声卡异步失败只退避本路，迟到旧事件不清新声", () =>
        {
            var radar = new Input { Value = .1f };
            Check.True(ResidentAudio.Submit(AudioLane.Radar, radar), "雷达起声");
            var first = Harness.LastDevice;
            var failure = first.CaptureStop(new IOException());
            failure();
            Check.True(first.Events.Count(x => x == "dispose") == 1, "故障设备回收");
            Check.True(ResidentAudio.Submit(AudioLane.Description, new Input { Value = .2f }), "旁白仍可播放");
            var voice = Harness.LastDevice;
            Harness.Advance(1999);
            Check.True(!ResidentAudio.Submit(AudioLane.Radar, radar) && Harness.Devices.Count == 2, "不反复打开故障设备");
            Harness.Advance(1);
            Check.True(ResidentAudio.Submit(AudioLane.Radar, radar), "下次更新恢复");
            failure();
            Check.True(Harness.LastDevice.ReadFrames(64).SequenceEqual(Enumerable.Repeat(.1f, 128)) &&
                voice.ReadFrames(64).SequenceEqual(Enumerable.Repeat(.2f, 128)), "两路互不干扰");
            Check.True(first.Events.Count(x => x == "dispose") == 1, "旧事件无副作用");
        });

        Program.Case("M07", "读到半块时换声，旧回调不能交出前半块或清掉新声", () =>
        {
            var next = new Input { Value = .3f };
            int calls = 0;
            var old = new Input { Value = .2f, OnRead = () => {
                if (++calls == 2) ResidentAudio.Submit(AudioLane.Preview, next);
            }};
            ResidentAudio.Submit(AudioLane.Preview, old);
            var stale = Harness.LastDevice;
            var bytes = Enumerable.Repeat((byte)0xA5, 16384).ToArray();
            Check.True(stale.Provider!.Read(bytes, 0, bytes.Length) == 0 && bytes.All(b => b == 0), "没有旧样本");
            ResidentAudio.ClearIf(AudioLane.Preview, old);
            Check.True(Harness.LastDevice.ReadFrames(64).SequenceEqual(Enumerable.Repeat(.3f, 128)), "新试听完整");
        });
    }

    static void CheckSilent(FakeWavePlayer device)
    {
        var bytes = new byte[1764 * 8 + 16];
        for (int i = 0; i < 250; i++)
        {
            Array.Fill(bytes, (byte)0xA5);
            Check.Equal(0, device.Provider!.Read(bytes, 8, bytes.Length - 16), "不再送声 " + i);
            Check.True(bytes.AsSpan(8, bytes.Length - 16).IndexOfAnyExcept((byte)0) < 0 &&
                bytes[7] == 0xA5 && bytes[^8] == 0xA5, "静音与边界 " + i);
        }
    }
}
