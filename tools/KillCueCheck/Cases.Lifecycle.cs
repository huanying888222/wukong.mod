using b1.EventDelDefine;

namespace WkAccess.KillCueCheck;

internal static partial class Program
{
    static void RegisterLifecycleCases()
    {
        Add("E01", "未接线的实际主树形态：只有原订阅/旧分支，新窄门空，不发音", () =>
        {
            Harness.Reset();
            Check.True(KillCueSignal.Handler == null, "no runtime started => narrow gate empty");
            Check.True(!KillCueRuntime.Active, "runtime inactive before someone calls Start");
            DefeatSpeaker.TryInit(Harness.World);
            var v = Harness.Victim("头目旧链", 100, 0);
            ((b1.BUC_UnitBarInfoData)v.Bar!).BarType = BtlShare.EBGUBloodBarType.BossBar;
            Harness.Emit(v);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "unwired: no new audio at all");
            Check.Sequence(new[] { "头目旧链" }, SoundHintSpeaker.Kills, "unwired: old NoteKill still one");
            Check.Equal(1, CombatGate.Notified, "unwired: old CombatGate still one");
            Check.Equal(1, CombatTracker.Notified, "unwired: old CombatTracker still one");
            Check.Equal(0, SpeechHistory.Count, "unwired: no new review entry");
            Check.Equal(0, A11yTolk.Calls.Count, "unwired: no speech side effect");
            DefeatSpeaker.Stop();
        });

        Add("E02", "正常接线后 Boss 仍保留旧三条转交且新音效仅一声，小怪零复查", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            var boss = Harness.Victim("黄风大圣", 100, 0);
            ((b1.BUC_UnitBarInfoData)boss.Bar!).BarType = BtlShare.EBGUBloodBarType.BossBar;
            Harness.Emit(boss);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "new Boss cue one");
            Check.Sequence(new[] { "黄风大圣" }, SoundHintSpeaker.Kills, "old NoteKill one");
            Check.Equal(1, CombatGate.Notified, "old CombatGate one");
            Check.Equal(1, CombatTracker.Notified, "old CombatTracker one");
            Check.Equal(0, SpeechHistory.Count, "new cue never writes review");
            Check.Equal(0, A11yTolk.Calls.Count, "never reads the name aloud");
            var c = Harness.Victim("小妖", 0, -100);
            Harness.Emit(c);
            Check.Equal(2, KillCueAudio.ActiveVoiceCount, "ordinary kill also accepted");
            Check.Equal(0, SpeechHistory.Count, "ordinary and Boss kills still zero history here");
            Check.Equal(1, CombatGate.Notified, "ordinary kill did not invoke Boss-only old gate");
            Check.Equal(1, CombatTracker.Notified, "ordinary kill did not invoke old tracker");
        });

        Add("E03", "DefeatSpeaker.TryInit 重复：原事件订阅仍只有一份，不重复出声", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            int token = DefeatSpeaker.CallbackRegistration;
            Check.Equal(1, b1.BGW_EventCollection.Instance.SubscriberCount, "one raw event subscription");
            DefeatSpeaker.TryInit(Harness.World);
            DefeatSpeaker.TryInit(Harness.World);
            Check.Equal(1, b1.BGW_EventCollection.Instance.SubscriberCount, "still one after repeated TryInit");
            Check.Equal(token, DefeatSpeaker.CallbackRegistration, "same active callback token");
            Harness.Emit(Harness.Victim());
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "one voice only");
            Check.Equal(1, d.PlayCount, "one Play start");
            Check.Sequence(new[] { "巡山小妖" }, SoundHintSpeaker.Kills, "old handler also still once");
        });

        Add("E04", "KillCueRuntime.Start 重复（原 DefeatSpeaker 订阅仍在）：旧声卡释放，新设备只响一次", () =>
        {
            Harness.Reset(); var old = Harness.Start();
            Harness.Emit(Harness.Victim("启动旧轮"));
            Check.Equal(1, old.PlayCount, "old round played once");
            old.Pump(512); // 仅确认旧设备确实被使用
            var fresh = new RecordingWavePlayer();
            Harness.StartOutput(Harness.GoodAudio, () => fresh);
            Check.Equal(1, old.StopCount, "old output Stop called on re-init");
            Check.Equal(1, old.DisposeCount, "old output disposed on re-init");
            DefeatSpeaker.TryInit(Harness.World); // already subscribed => still one
            Check.Equal(1, b1.BGW_EventCollection.Instance.SubscriberCount, "still one game subscription after runtime restart");
            Harness.Emit(Harness.Victim("启动新轮", 0, 100));
            Check.Equal(1, fresh.PlayCount, "fresh output Play once");
            Check.Equal(1, old.PlayCount, "old disposed output gets no new call");
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "new policy has only new voice");
        });

        Add("E05", "Runtime.Stop 关闸但未退游戏订阅：旧事件仍到 DefeatSpeaker，旧分支继续、新声全静、设备释放", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            var oldDelegate = (Del_Void_ActorActor)b1.BGW_EventCollection.Instance.Handlers.Single();
            Harness.Emit(Harness.Victim("停前", 100, 0)); // 创建并启动设备
            Check.Equal(1, d.PlayCount, "device was used before stop");
            KillCueRuntime.Stop(); ResidentAudio.Stop();
            Check.True(!KillCueRuntime.Active && KillCueSignal.Handler == null, "narrow gate closed");
            Check.Equal(1, d.StopCount, "output Stop once");
            Check.Equal(1, d.DisposeCount, "output disposed once");
            Check.Equal(1, b1.BGW_EventCollection.Instance.SubscriberCount, "DefeatSpeaker raw subscription still owned by baseline until its own Stop");
            int oldS = SoundHintSpeaker.Kills.Count;
            Harness.Emit(Harness.Victim("停后"), Harness.Player);
            oldDelegate(Harness.Victim("直接旧委托"), Harness.Player);
            Check.Equal(oldS + 2, SoundHintSpeaker.Kills.Count, "old DefeatSpeaker branches still run after runtime stop");
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "no new voice after stop");
            Check.Equal(1, d.PlayCount, "old output never started again");
            Harness.Emit(Harness.Victim("停后"), Harness.Player);
            Check.Equal(1, d.PlayCount, "still no new call to disposed output");
            DefeatSpeaker.Stop();
        });

        Add("E06", "卸载重启后的旧订阅委托不能借新轮复活：旧闭包登记次数不匹配当前轮", () =>
        {
            Harness.Reset(); var d1 = Harness.Start();
            int firstToken = DefeatSpeaker.CallbackRegistration;
            var stale = (Del_Void_ActorActor)b1.BGW_EventCollection.Instance.Handlers.Single();
            KillCueRuntime.Stop(); ResidentAudio.Stop();
            DefeatSpeaker.Stop();
            Check.Equal(0, b1.BGW_EventCollection.Instance.SubscriberCount, "old raw delegate removed");
            Check.Equal(0, DefeatSpeaker.CallbackRegistration, "old registration invalidated");
            var d2 = new RecordingWavePlayer();
            Harness.StartOutput(Harness.GoodAudio, () => d2);
            DefeatSpeaker.TryInit(Harness.World);
            int secondToken = DefeatSpeaker.CallbackRegistration;
            Check.True(secondToken != firstToken, "new subscription has distinct monotonic token");
            int oldBefore = SoundHintSpeaker.Kills.Count;
            stale(Harness.Victim("旧闭包"), Harness.Player);
            Check.Equal(oldBefore + 1, SoundHintSpeaker.Kills.Count, "baseline old branch is still on the stale DefeatSpeaker method (unchanged legacy behavior)");
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "but new feature rejects stale registration token");
            Check.Equal(0, AudioProbe.NonZero(d2.Pump(512)), "silent: new output untouched by old callback");
            Harness.Emit(Harness.Victim("新闭包", 0, 100));
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "new current delegate accepted");
            Check.Equal(1, d2.PlayCount, "new current delegate plays on new device");
            Check.Equal(0, AudioProbe.NonZero(d1.Pump(512)), "silent: very first never-used round device remains unused");
        });

        Add("E07", "Stop 幂等 + 设备 Stop/Dispose 抛错隔离：重复卸载不抛，下一轮仍能新建设备", () =>
        {
            Harness.Reset();
            var d = new RecordingWavePlayer { ThrowOnStop = true, ThrowOnDispose = true };
            Harness.StartOutput(Harness.GoodAudio, () => d);
            DefeatSpeaker.TryInit(Harness.World);
            Harness.Emit(Harness.Victim());
            Check.Equal(1, d.PlayCount, "voice started before faulty teardown");
            KillCueRuntime.Stop(); ResidentAudio.Stop();
            KillCueRuntime.Stop(); ResidentAudio.Stop();
            Check.Equal(1, d.StopCount, "Stop not repeated after released");
            Check.Equal(1, d.DisposeCount, "Dispose attempted exactly once despite throw");
            Check.True(!KillCueRuntime.Active && KillCueSignal.Handler == null, "runtime fully inactive");
            var d2 = new RecordingWavePlayer();
            Harness.StartOutput(Harness.GoodAudio, () => d2); DefeatSpeaker.TryInit(Harness.World);
            Harness.Emit(Harness.Victim("重启后", 0, 100));
            Check.Equal(1, d2.PlayCount, "new round works after faulty teardown");
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "new voice queued");
        });

        Add("E08", "关闭开关不释放/破坏设备，仅切声；重复开同样值无副作用", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            Harness.Emit(Harness.Victim("甲", 100, 0));
            KillCueSettings.SetEnabled(false);
            KillCueSettings.SetEnabled(false);
            Check.Equal(0, d.DisposeCount, "switch off does not dispose dedicated device");
            Check.Equal(0, d.StopCount, "switch off does not stop whole device");
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "voices cleared");
            KillCueSettings.SetEnabled(true);
            KillCueSettings.SetEnabled(true);
            Check.True(KillCueSettings.Enabled, "enabled state true");
            Check.Equal(0, d.DisposeCount + d.StopCount, "still no teardown from setting toggles");
        });

        Add("E10", "世界已清空时不再接受旧死者", () =>
        {
            Harness.Reset(); var d = Harness.Start(); var old = Harness.Victim();
            WkAccess.A11y.UE.WkUtils.World = null;
            Harness.Emit(old);
            Check.Equal(0, AudioProbe.NonZero(d.Pump(512)), "silent: world gone");
        });
        Add("E11", "声尾读完后混音器持续静音，下一次击杀可重新发声", () =>
        {
            Harness.Reset(); var d = Harness.Start(); Harness.Emit(Harness.Victim());
            d.Pump(Harness.FramesToDrain);
            Check.True(d.Pump(32) is { Length: 64 } block && block.All(x => x == 0), "resident output idle silence");
            Check.True(!ResidentAudio.Output!.Bus.HasSource(AudioLane.Kill), "idle audio must end");
            Harness.Emit(Harness.Victim());
            Check.True(AudioProbe.NonZero(d.Pump(Harness.FramesToDrain)) > 0, "fresh playback");
        });
        Add("E12", "重启后旧转发委托不能借当前订阅号发声", () =>
        {
            Harness.Reset(); Harness.Start(); var stale = KillCueSignal.Handler!;
            var d = new RecordingWavePlayer();
            Harness.StartOutput(Harness.GoodAudio, () => d);
            stale(Harness.Victim(), Harness.Player, DefeatSpeaker.CallbackRegistration);
            Check.Equal(0, AudioProbe.NonZero(d.Pump(512)), "silent: stale runtime signal");
        });
        Add("E13", "播放尾帧后立刻再击杀仍能响", () =>
        {
            Harness.Reset(); var d = Harness.Start(); Harness.Emit(Harness.Victim());
            d.Pump(Harness.OriginalStereo.Length / 2 + Harness.Hrir(0, 0).Length - 1);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "end of first cue");
            Harness.Emit(Harness.Victim());
            Check.Equal(1,d.PlayCount,"still on the same stream");
            Check.True(AudioProbe.NonZero(d.Pump(8192)) > 0,"second cue audible");
        });
        Add("E09", "生命周期中无任何复查写入/朗读；多轮 Start/Stop 后旧对象不会额外响", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            for (int i = 0; i < 3; i++)
            {
                Harness.Emit(Harness.Victim("轮次怪", 100 + i, 0));
                Check.Equal(0, SpeechHistory.Count, "no review after kill " + i);
                Check.Equal(0, A11yTolk.Calls.Count, "no speech after kill " + i);
                Harness.Pump(d);
            }
            Check.Equal(3, KillCueRuntime.PolicySeenCount, "three scene kills");
            Harness.StartOutput(Harness.GoodAudio, () => new RecordingWavePlayer());
            Check.Equal(0, KillCueRuntime.PolicySeenCount, "new runtime resets ledger");
            Check.Equal(0, SpeechHistory.Count, "restart itself never adds review");
            Check.Equal(0, A11yTolk.Calls.Count, "restart itself never speaks");
        });
    }
}
