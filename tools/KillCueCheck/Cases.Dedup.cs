namespace WkAccess.KillCueCheck;

internal static partial class Program
{
    static void RegisterDedupCases()
    {
        Add("B01", "同一敌人的同一死亡重复回包：只一声；出声后迟到副本仍静默", () =>
        {
            Harness.Reset();
            var d = Harness.Start();
            var v = Harness.Victim();
            Harness.Emit(v); Harness.Emit(v); Harness.Emit(v);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "duplicate suppression before drain");
            Check.Equal(1, d.PlayCount, "single output start");
            Check.Equal(1, KillCueRuntime.PolicySeenCount, "one entity ledger entry");
            var first = d.Pump(Harness.FramesToDrain);
            Check.True(Harness.IsDirectional(first, 0), "exactly one front voice audible");
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "drained");
            Harness.Emit(v, Harness.Controller);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "late duplicate with another accepted owner still suppressed");
            var second = d.Pump(512);
            Check.Equal(0, AudioProbe.NonZero(second), "late duplicate writes only silence");
        });

        Add("B02", "同名不同实例各响一次（不能按名字合并）", () =>
        {
            Harness.Reset();
            var d = Harness.Start();
            var a = Harness.Victim("同名小妖", 100, 0);
            var b = Harness.Victim("同名小妖", 100, 0);
            Harness.Emit(a);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "first identical name accepted");
            Harness.Emit(b);
            Check.Equal(2, KillCueAudio.ActiveVoiceCount, "second same-name distinct instance also accepted");
            Check.Equal(1, d.PlayCount, "one shared output device, two voices");
            Check.Equal(2, KillCueRuntime.PolicySeenCount, "two separate identity entries");
            var pcm = d.Pump(Harness.FramesToDrain);
            Check.True(AudioProbe.Peak(pcm) > 0.9f, "two simultaneous voices audibly mix (sum peak)");
        });

        Add("B03", "一次范围技能杀三个同名敌人：三个声部同时进入独立混音器，不互相取消", () =>
        {
            Harness.Reset();
            var d = Harness.Start();
            var a = Harness.Victim("猴群", 100, 0);            // 正前
            var b = Harness.Victim("猴群", 0, 100);            // 右
            var c = Harness.Victim("猴群", 0, -100);           // 左
            Harness.Emit(a); Harness.Emit(b); Harness.Emit(c);
            Check.Equal(3, KillCueAudio.ActiveVoiceCount, "AOE keeps all 3 voices queued in mixer");
            Check.Equal(1, d.PlayCount, "device started once");
            var pcm = d.Pump(Harness.FramesToDrain);
            Check.True(AudioProbe.Rms(pcm, 0) > 0.03 && AudioProbe.Rms(pcm, 1) > 0.03, "both ears carry the three-voice mix");
            Check.True(AudioProbe.Peak(pcm) > 0.8f, "constructive three-voice sum exceeds a single voice's headroom");
            Check.True(AudioProbe.Peak(pcm) <= 0.98001f, "mixer clamps output ceiling");
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "all voices finish once");
            Check.Equal(3, KillCueRuntime.PolicySeenCount, "three entity ledgers");
            Check.Equal(0, SpeechHistory.Count, "AOE writes zero review history");
        });

        Add("B04", "对象复用：同一原生地址先后 A、B，A/B 各一次，迟到 A/B 都不再响（ABA）", () =>
        {
            Harness.Reset();
            var d = Harness.Start();
            var address = Harness.NewAddress();
            var a = Harness.Victim("前身", 100, 0, address: address);
            var b = Harness.Victim("后身", 100, 0, address: address);
            Check.True(!ReferenceEquals(a, b), "fixture is different managed references at same native address");
            Harness.Emit(a); Check.Equal(1, KillCueAudio.ActiveVoiceCount, "A first death accepted");
            Harness.Emit(b); Check.Equal(2, KillCueAudio.ActiveVoiceCount, "reused address new reference is a new entity");
            Harness.Emit(a); Harness.Emit(b); Harness.Emit(a);
            Check.Equal(2, KillCueAudio.ActiveVoiceCount, "ABA stale callbacks both suppressed");
            Check.Equal(2, KillCueRuntime.PolicySeenCount, "per-reference ledger retains both identities");
            d.Pump(Harness.FramesToDrain);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "both real entities finished");
        });

        Add("B05", "换世界（同一敌人引用在新世界重生）：场景账清空，第二场再响一次", () =>
        {
            Harness.Reset();
            var d = Harness.Start();
            var v = Harness.Victim();
            Harness.Emit(v); Check.Equal(1, KillCueAudio.ActiveVoiceCount, "old world first death");
            d.Pump(Harness.FramesToDrain); Check.Equal(0, KillCueAudio.ActiveVoiceCount, "drained");
            Harness.NewWorld("other-map", 202);
            v.World = Harness.World; // 模拟同一引用在新一轮场景重生（极端身份测试）
            Harness.Emit(v);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "new world resets scene ledger");
            Check.Equal(1, KillCueRuntime.PolicySeenCount, "only new scene death ledger");
            Check.True(Harness.IsDirectional(d.Pump(Harness.FramesToDrain), 0), "new scene front voice once");
        });

        Add("B06", "仅地图名改变（同世界/同关卡号相邻场景）：清账，同一引用再响", () =>
        {
            Harness.Reset();
            var d = Harness.Start();
            var v = Harness.Victim();
            Harness.Emit(v); d.Pump(Harness.FramesToDrain);
            GameState.CurrentMapName = "adjacent-map";
            Harness.Emit(v);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "map change starts new scene ledger");
            d.Pump(Harness.FramesToDrain);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "drained");
        });

        Add("B07", "仅关卡号改变（同世界）：清账，同一引用再响", () =>
        {
            Harness.Reset();
            var d = Harness.Start();
            var v = Harness.Victim();
            Harness.Emit(v); d.Pump(Harness.FramesToDrain);
            GameState.CurrentLevelId = 102;
            Harness.Emit(v);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "level change starts new scene ledger");
            d.Pump(Harness.FramesToDrain);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "drained");
        });

        Add("B08", "同场景换受控角色不重置台账：同一敌人迟到重复仍静默", () =>
        {
            Harness.Reset();
            var d = Harness.Start();
            var v = Harness.Victim();
            Harness.Emit(v); d.Pump(Harness.FramesToDrain);
            var newPawn = new APawn { Address = Harness.NewAddress(), World = Harness.World, Controller = Harness.Controller };
            WkAccess.A11y.UE.WkUtils.Controlled = Harness.Player = newPawn;
            Harness.Emit(v, newPawn);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "scene identity not keyed to current pawn");
            Check.Equal(0, AudioProbe.NonZero(d.Pump(512)), "still silence");
        });

        Add("B09", "旧世界残留受害对象（World 不匹配）：静默；改回当前世界后才可响", () =>
        {
            Harness.Reset();
            var d = Harness.Start();
            var stale = Harness.Victim("旧世界残影");
            Harness.NewWorld("new-map", 303);
            Harness.Emit(stale);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "stale old-world victim rejected");
            Check.Equal(0, AudioProbe.NonZero(d.Pump(512)), "silent: device not started for stale object");
            stale.World = Harness.World;
            Harness.Emit(stale);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "current-world object now accepted");
        });

        Add("B10", "不同敌人按实体各响一次，不按全局冷却吞掉后续", () =>
        {
            Harness.Reset();
            var d = Harness.Start();
            for (int i = 0; i < 5; i++)
            {
                Harness.Emit(Harness.Victim("小妖", 100 + i, 0));
                Check.Equal(1, KillCueAudio.ActiveVoiceCount, $"enemy {i} gets its own voice immediately");
                d.Pump(Harness.FramesToDrain);
                Check.Equal(0, KillCueAudio.ActiveVoiceCount, $"enemy {i} drained");
            }
            Check.Equal(5, KillCueRuntime.PolicySeenCount, "five distinct entities");
            Check.Equal(1, d.InitCount, "reuse one output device");
            Check.Equal(1, d.PlayCount, "five separated kills use one resident output");
        });
    }
}
