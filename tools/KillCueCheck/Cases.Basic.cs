using b1.EventDelDefine;

namespace WkAccess.KillCueCheck;

internal static partial class Program
{
    static void RegisterCoreCases()
    {
        Add("A01", "玩家本体击杀普通小怪：一声、有向、旧登记保留、零朗读/零复查", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var v = Harness.Victim("巡山小妖", 100, 0);
            Harness.Emit(v, Harness.Player);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "one real voice submitted");
            Check.Equal(1, device.PlayCount, "dedicated device started once");
            Check.Sequence(new[] { "巡山小妖" }, SoundHintSpeaker.Kills, "old NoteKill unchanged");
            Check.Equal(0, CombatGate.Notified + CombatTracker.Notified, "ordinary mob old Boss-only branches not notified");
            Check.Equal(0, SpeechHistory.Count, "no review entry");
            Check.Equal(0, A11yTolk.Calls.Count, "no spoken monster name");
            var pcm = device.Pump(Harness.FramesToDrain);
            Check.True(Harness.IsDirectional(pcm, 0), "front directional render matches HRIR index0");
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "voice drained");
            Check.Equal(0, SpeechHistory.Count, "still no review after audio");
        });

        Add("A02", "本机 PlayerController 直接是最后一击：一声，左侧方向", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var v = Harness.Victim("小妖", 0, -100);
            Harness.Emit(v, Harness.Controller);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "controller kill accepted");
            var pcm = device.Pump(Harness.FramesToDrain);
            Check.True(Harness.IsDirectional(pcm, 270), "azimuth270 maps to left HRIR");
            Check.True(AudioProbe.Rms(pcm, 0) > AudioProbe.Rms(pcm, 1) * 1.2, "left channel clearly louder than right");
        });

        Add("A03", "技能投射物 Instigator=本机 Pawn：一声", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var proj = new AActor { Address = Harness.NewAddress(), Name = "技能弹", World = Harness.World };
            proj.InstigatorFn = () => Harness.Player;
            Harness.Emit(Harness.Victim(), proj);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "instigator pawn relation");
            Check.Equal(1, device.PlayCount, "play once");
        });

        Add("A04", "技能投射物仅 InstigatorController=本机控制器：一声", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var proj = new AActor { Address = Harness.NewAddress(), Name = "技能弹", World = Harness.World };
            proj.InstigatorControllerFn = () => Harness.Controller;
            Harness.Emit(Harness.Victim(), proj);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "instigator controller relation");
            Check.Equal(1, device.PlayCount, "play once");
        });

        Add("A05", "投射物→武器→玩家 的 Owner 链：一声", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var weapon = new AActor { Address = Harness.NewAddress(), World = Harness.World };
            weapon.OwnerFn = () => Harness.Player;
            var proj = new AActor { Address = Harness.NewAddress(), World = Harness.World };
            proj.OwnerFn = () => weapon;
            Harness.Emit(Harness.Victim(), proj);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "owned chain reaches local pawn");
            Check.Equal(1, device.PlayCount, "play once");
        });

        Add("A06", "分身技能：Instigator 分身的 Controller=本机控制器（不是玩家本体）", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var clone = new APawn { Address = Harness.NewAddress(), World = Harness.World, Controller = Harness.Controller };
            var proj = new AActor { Address = Harness.NewAddress(), World = Harness.World };
            proj.InstigatorFn = () => clone;
            Harness.Emit(Harness.Victim(), proj);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "clone through instigator.GetController");
            Check.Equal(1, device.PlayCount, "play once");
        });

        Add("A07", "分身本身是受本机控制器控制的 Pawn：一声", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var clone = new APawn { Address = Harness.NewAddress(), World = Harness.World, Controller = Harness.Controller };
            Harness.Emit(Harness.Victim(), clone);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "pawn.GetController local");
            Check.Equal(1, device.PlayCount, "play once");
        });

        Add("A08", "分身 Owner 链到玩家本体：一声", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var clone = new APawn { Address = Harness.NewAddress(), World = Harness.World };
            clone.OwnerFn = () => Harness.Player;
            Harness.Emit(Harness.Victim(), clone);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "clone owner player");
            Check.Equal(1, device.PlayCount, "play once");
        });

        Add("A09", "归属链有界：第 8 个节点到达本机玩家仍接受", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var nodes = Enumerable.Range(0, 7).Select(_ => new AActor { Address = Harness.NewAddress(), World = Harness.World }).ToArray();
            for (int i = 0; i < nodes.Length - 1; i++) { var next = nodes[i + 1]; nodes[i].OwnerFn = () => next; }
            nodes[^1].OwnerFn = () => Harness.Player;
            Harness.Emit(Harness.Victim(), nodes[0]);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "depth8 accepted");
            Check.Equal(1, device.PlayCount, "play once");
        });

        Add("A10", "归属链有界：需第 9 个节点才到玩家则静默", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var nodes = Enumerable.Range(0, 8).Select(_ => new AActor { Address = Harness.NewAddress(), World = Harness.World }).ToArray();
            for (int i = 0; i < nodes.Length - 1; i++) { var next = nodes[i + 1]; nodes[i].OwnerFn = () => next; }
            nodes[^1].OwnerFn = () => Harness.Player;
            Harness.Emit(Harness.Victim(), nodes[0]);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "depth9 not guessed");
            Check.Equal(0, AudioProbe.NonZero(device.Pump(512)), "silent: no device start");
            Check.Sequence(new[] { "巡山小妖" }, SoundHintSpeaker.Kills, "old kill registration still done");
        });

        Add("A11", "归属关系成环且不达玩家：防环、静默、旧分支继续", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var a = new AActor { Address = Harness.NewAddress(), World = Harness.World };
            var b = new AActor { Address = Harness.NewAddress(), World = Harness.World };
            a.OwnerFn = () => b; b.OwnerFn = () => a; a.InstigatorFn = () => a as APawn;
            Harness.Emit(Harness.Victim(), a);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "cycle drops no voice");
            Check.Equal(0, AudioProbe.NonZero(device.Pump(512)), "silent: device not started");
            Check.Sequence(new[] { "巡山小妖" }, SoundHintSpeaker.Kills, "old branch after cycle");
        });

        Add("A12", "归属链中途为空：静默", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var child = new AActor { Address = Harness.NewAddress(), World = Harness.World };
            var parent = new AActor { Address = Harness.NewAddress(), World = Harness.World };
            child.OwnerFn = () => parent; parent.OwnerFn = () => null;
            Harness.Emit(Harness.Victim(), child);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "null owner means unknown");
            Check.Equal(0, AudioProbe.NonZero(device.Pump(512)), "silent: no play");
        });

        Add("A13", "最后一击来源为 null：静默", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            b1.BGW_EventCollection.Instance.Raise(Harness.Victim(), null!);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "null killer no play");
            Check.Equal(0, AudioProbe.NonZero(device.Pump(512)), "silent: no play");
            Check.Sequence(new[] { "巡山小妖" }, SoundHintSpeaker.Kills, "old registration remains");
        });

        Add("A14", "自杀（killer==victim）即使 victim 有归属字段也不算玩家击杀", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var v = Harness.Victim("自爆怪");
            v.OwnerFn = () => Harness.Player; // 极端：即便对象自己带着到玩家的关系，自杀也必须先拒绝
            Harness.Emit(v, v);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "suicide rejected");
            Check.Equal(0, AudioProbe.NonZero(device.Pump(512)), "silent: no play");
        });

        Add("A15", "环境/无主来源 actor：静默", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var trap = new AActor { Address = Harness.NewAddress(), Name = "落石", World = Harness.World };
            Harness.Emit(Harness.Victim(), trap);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "environment not owned");
            Check.Equal(0, AudioProbe.NonZero(device.Pump(512)), "silent: no play");
        });
        AddAttributionRemaining();
    }

    static partial void AddAttributionRemaining();
}
