namespace WkAccess.KillCueCheck;

internal static partial class Program
{
    static void RegisterAttributionCases()
    {
        Add("A16", "其他玩家本体/控制器不算：既有归属边都指向远端玩家", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var remoteController = new AController { Address = Harness.NewAddress(), World = Harness.World };
            var remotePawn = new APawn { Address = Harness.NewAddress(), World = Harness.World, Controller = remoteController };
            var proj = new AActor { Address = Harness.NewAddress(), World = Harness.World };
            proj.InstigatorFn = () => remotePawn; proj.InstigatorControllerFn = () => remoteController;
            proj.OwnerFn = () => remotePawn;
            Harness.Emit(Harness.Victim(), remotePawn);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "remote player direct not local");
            Harness.Emit(Harness.Victim(), remoteController);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "remote controller not local");
            Harness.Emit(Harness.Victim(), proj);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "remote skill not local");
            Check.Equal(0, AudioProbe.NonZero(device.Pump(512)), "silent: never started device");
        });

        Add("A17", "友军/中立来源没有本机玩家归属关系：静默", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var ally = new BGUCharacterCS { Address = Harness.NewAddress(), World = Harness.World, Name = "友军" };
            Harness.Emit(Harness.Victim(), ally);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "friendly unowned not player");
            Check.Equal(0, AudioProbe.NonZero(device.Pump(512)), "silent: no play");
        });

        Add("A18", "死者就是本机玩家或控制器：不作为敌人击杀", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            Harness.Emit(Harness.Player, Harness.Player);
            Harness.Emit(Harness.Controller, Harness.Player);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "player victim excluded");
            Check.Equal(0, AudioProbe.NonZero(device.Pump(512)), "silent: no play");
        });

        Add("A19", "死者不是角色实体（只有 AActor 替身）：静默", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var odd = new AActor { Address = Harness.NewAddress(), World = Harness.World, Name = "非敌方实体" };
            Harness.Emit(odd, Harness.Player);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "non-character victim ignored");
            Check.Equal(0, AudioProbe.NonZero(device.Pump(512)), "silent: no play");
        });

        Add("A20", "敌我判断非敌对（游戏 BGUIsEnemyTeam=false）：静默", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            BGUFunctionLibraryCS.Hostility = (self, other) => false;
            Harness.Emit(Harness.Victim("被误伤友军"), Harness.Player);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "non-hostile victim ignored");
            Check.Equal(0, AudioProbe.NonZero(device.Pump(512)), "silent: no play");
        });

        Add("A21", "最后一击来源已销毁/关系读取抛错：拿不准静默，不破坏旧登记", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var dead = new AActor { Address = Harness.NewAddress(), World = Harness.World, IsDestroyed = true };
            Harness.Emit(Harness.Victim(), dead);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "destroyed source not read");
            var broken = new AActor { Address = Harness.NewAddress(), World = Harness.World };
            broken.OwnerFn = () => throw new InvalidOperationException("broken ownership");
            Harness.Emit(Harness.Victim(), broken);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "throwing ownership edge ignored");
            Check.Equal(0, AudioProbe.NonZero(device.Pump(512)), "silent: no play");
            Check.Equal(2, SoundHintSpeaker.Kills.Count, "old kill registration still ran twice");
            Check.Equal(0, A11yTolk.Calls.Count, "no exception speech");
        });

        Add("A22", "直接身份匹配在关系读取前成立：玩家本人即使其他 getter 抛错也接受", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            Harness.Player.OwnerFn = () => throw new InvalidOperationException("not needed");
            Harness.Player.InstigatorFn = () => throw new InvalidOperationException("not needed");
            Harness.Emit(Harness.Victim(), Harness.Player);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "identity is enough");
            Check.Equal(1, device.PlayCount, "play once");
        });

        Add("A23", "Boss/头目旧分支在每次归属失败时仍原样转交", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var boss = Harness.Victim("头目甲");
            ((b1.BUC_UnitBarInfoData)boss.Bar!).BarType = BtlShare.EBGUBloodBarType.BossBar;
            var no = new AActor { Address = Harness.NewAddress(), World = Harness.World };
            Harness.Emit(boss, no);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "not owned -> no kill cue");
            Check.Equal(1, CombatGate.Notified, "old CombatGate Notification still one");
            Check.Equal(1, CombatTracker.Notified, "old CombatTracker Notification still one");
            Check.Sequence(new[] { "头目甲" }, SoundHintSpeaker.Kills, "old NoteKill still once");
            Check.Equal(0, SpeechHistory.Count, "new path wrote no review history");
            Check.Equal(0, AudioProbe.NonZero(device.Pump(512)), "silent: no audio");
        });

        Add("A24", "私有多跳关系同时存在时，优先直接身份，不因远处噪声 owner 改变结论", () =>
        {
            Harness.Reset();
            var device = Harness.Start();
            var unrelated = new AActor { Address = Harness.NewAddress(), World = Harness.World };
            unrelated.OwnerFn = () => throw new InvalidOperationException("must not be followed first");
            Harness.Player.OwnerFn = () => unrelated;
            Harness.Emit(Harness.Victim(), Harness.Player);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "direct local player wins");
            Check.Equal(1, device.PlayCount, "play once");
        });
    }
}
