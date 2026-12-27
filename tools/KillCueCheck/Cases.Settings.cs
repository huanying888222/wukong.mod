using System.Reflection;

namespace WkAccess.KillCueCheck;

internal static partial class Program
{
    static SettingDef KillDef() => SettingsRegistry.Groups.SelectMany(g => g.AllSettings())
        .Single(d => d.Key == KillCueSettings.Key);

    static void Press(string key)
    {
        // 只替代时间：把真实菜单的每键防抖时戳归零，再走原 OnDown/OnEnter/OnBack 判断。
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        string field = key switch
        {
            "down" => "_lastDownAt", "up" => "_lastUpAt", "left" => "_lastLeftAt",
            "right" => "_lastRightAt", "enter" => "_lastEnterAt", "back" => "_lastBackAt",
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        };
        typeof(SettingsMenu).GetField(field, flags)!.SetValue(null, 0);
        switch (key)
        {
            case "down": SettingsMenu.OnDown(); break;
            case "up": SettingsMenu.OnUp(); break;
            case "left": SettingsMenu.OnLeft(); break;
            case "right": SettingsMenu.OnRight(); break;
            case "enter": SettingsMenu.OnEnter(); break;
            case "back": SettingsMenu.OnBack(); break;
        }
    }

    static void GotoKill()
    {
        Press("down"); Press("down"); Press("enter"); Press("enter");
    }

    static string LastTolk() => A11yTolk.Calls.Count == 0 ? "" : A11yTolk.Calls[^1];

    static void RegisterSettingsCases()
    {
        Add("C08", "从击杀开关退回导航，建筑选到固定500米后重载仍互不影响", () =>
        {
            Harness.Reset();
            SettingsRegistry.TestBeginReload();
            SettingsMenu.Toggle();
            GotoKill();
            Press("enter");
            Press("back"); Press("back"); Press("up"); Press("enter");
            Press("down"); Press("down");
            Check.True(LastTolk().Contains("建筑扫描距离"), "returned to flat navigation group");
            for (int i = 0; i < 6; i++) Press("enter");
            Press("back"); Press("back");
            SettingsRegistry.TestBeginReload();
            Check.True(!KillCueSettings.Enabled, "reload preserved off");
            Check.Equal("固定，当前500米", WkAccess.BM.Navigation.ScanRadiusPolicy.BuildingDisplayText, "reload preserved fixed 500");
            SettingsRegistry.SetBool(KillDef(), true);
            SettingsRegistry.TestBeginReload();
            Check.True(KillCueSettings.Enabled, "reload preserved on");
            Check.Equal(500d, WkAccess.BM.Navigation.ScanRadiusPolicy.BuildingRadiusMeters, "toggle left scan untouched");
        });
        Add("C01", "配置缺项默认开启；稳定键、唯一栏目路径、独立注册幂等", () =>
        {
            Harness.Reset();
            SettingsRegistry.TestBeginReload();
            var groups = SettingsRegistry.Groups;
            Check.Equal(4, groups.Count, "three pre-existing slots plus one minimal sound root in reduced init harness");
            Check.Sequence(new[] { "战斗辅助", "导航辅助", "无障碍提示音", "剧情站点" }, groups.Select(g => g.Name), "minimal sound root inserted after original battle/navigation slots");
            var root = groups.Single(g => g.Name == "无障碍提示音");
            Check.Equal(1, root.Children.Count, "only one child under sound root");
            Check.Equal("战斗", root.Children[0].Name, "child is the requested 战斗 branch");
            Check.Equal(1, root.Children[0].Items.Count, "minimal entry only under 战斗");
            Check.Equal(0, groups[0].Items.Count, "not mistakenly put into old 战斗辅助");
            var def = KillDef();
            Check.Equal("audio.combat.kill", def.Key, "stable persisted key shared with item41");
            Check.Equal("击杀提示音效", def.Name, "exact F3 display name");
            Check.Equal(SettingKind.Bool, def.Kind, "existing Bool definition/read/write path");
            Check.True(def.DefaultBool, "definition default enabled");
            Check.Equal("开启", def.OnText, "on text");
            Check.Equal("关闭", def.OffText, "off text");
            Check.True(KillCueSettings.Enabled, "missing key initializes enabled");
            Check.Equal("开启", SettingsRegistry.ValueText(def), "menu's real ValueText says 开启");
            Check.Equal(1, SettingsRegistry.Groups.SelectMany(g => g.AllSettings()).Count(d => d.Key == def.Key), "only one registration in hierarchy");
            var g = new SettingGroup { Name = "战斗" };
            var d1 = KillCueSettings.Register(g); var d2 = KillCueSettings.Register(g);
            Check.True(ReferenceEquals(d1, d2), "independent Register returns same instance on repeat");
            Check.Equal(1, g.Items.Count, "repeat Register does not add duplicate");
        });

        Add("C02", "F3 真实菜单：顶层进子组进条目、回车关闭、退格回三级、关闭重开仍关、再开恢复开启", () =>
        {
            Harness.Reset();
            SettingsRegistry.TestBeginReload();
            A11yTolk.Clear();
            SettingsMenu.Toggle();
            Check.True(SettingsMenu.IsOpen, "F3 toggle opens real menu");
            Check.Equal("设置菜单，战斗辅助 1/4", LastTolk(), "opens at existing first group, existing format");
            Press("down"); Check.Equal("导航辅助 2/4", LastTolk(), "old nav auxiliary remains second");
            Press("down"); Check.Equal("无障碍提示音 3/4", LastTolk(), "new top-level group name/path with ordinary index");
            Press("enter"); Check.Equal("战斗", LastTolk(), "child group prompt only its name (sound branch hidden index)");
            Press("enter"); Check.Equal("击杀提示音效，开启", LastTolk(), "boolean entry shows name + current on value");
            Press("enter");
            Check.True(!KillCueSettings.Enabled, "Enter toggles kill cue off through real SettingsRegistry.SetBool");
            Check.Equal("击杀提示音效：关闭", LastTolk(), "real speaker text after toggle");
            Check.True(WkConfig.TryGetBool(KillCueSettings.Key, out bool saved) && !saved, "saved false to real WkConfig.json");
            string json = File.ReadAllText(WkConfig.FilePath);
            Check.True(json.Contains("\"audio.combat.kill\": false"), "real file contains fixed key false");
            Press("back"); Check.Equal("战斗", LastTolk(), "back from item returns to 战斗 child");
            Press("back"); Check.Equal("无障碍提示音 3/4", LastTolk(), "back from child returns restored top index");
            Press("back"); Check.True(!SettingsMenu.IsOpen, "back at root closes");
            Check.Equal("设置菜单关闭", LastTolk(), "normal close speech");
            Check.True(!A11yTolk.Suppressed, "suppression released");
            A11yTolk.Clear();
            SettingsMenu.Toggle();
            GotoKill();
            Check.Equal("击杀提示音效，关闭", LastTolk(), "open again reads persisted false into menu");
            Press("right"); Check.Equal("击杀提示音效，关闭", LastTolk(), "Left/Right on Bool never mutate state; just reannounce off");
            Check.True(!KillCueSettings.Enabled, "still off after Right");
            Press("enter"); Check.True(KillCueSettings.Enabled, "second Enter turns back on");
            Check.Equal("击杀提示音效：开启", LastTolk(), "on speech");
            Check.True(WkConfig.TryGetBool(KillCueSettings.Key, out saved) && saved, "saved true to same key");
            Press("back"); Press("back"); Press("back");
            Check.True(!SettingsMenu.IsOpen && !A11yTolk.Suppressed, "all levels cleanly closed");
        });

        Add("C03", "关闭落盘 → 同进程重建注册表重载仍关；无键/删键恢复默认开启；保存真值重启仍真", () =>
        {
            Harness.Reset();
            SettingsRegistry.TestBeginReload();
            SettingsRegistry.SetBool(KillDef(), false);
            Check.True(!KillCueSettings.Enabled && File.Exists(WkConfig.FilePath), "off persisted");
            A11yTolk.Clear(); // 清掉刚才用户切换的播报；下面验证重载本身静默
            SettingsRegistry.TestBeginReload();
            Check.True(!KillCueSettings.Enabled, "reload applies saved false through AllSettings recursion");
            var def = KillDef();
            Check.Equal("关闭", SettingsRegistry.ValueText(def), "new definition reads false after reload");
            Check.Equal(0, A11yTolk.Calls.Count, "reload itself is silent (not a user toggle)");
            WkConfig.Remove(KillCueSettings.Key);
            SettingsRegistry.TestBeginReload();
            Check.True(KillCueSettings.Enabled, "removed key restores default true");
            Check.Equal("开启", SettingsRegistry.ValueText(KillDef()), "rebuilt menu reads true");
            SettingsRegistry.SetBool(KillDef(), true);
            SettingsRegistry.TestBeginReload();
            Check.True(KillCueSettings.Enabled, "explicit saved true reloads true");
            Check.True(WkConfig.TryGetBool(KillCueSettings.Key, out bool saved) && saved, "value is bool true");
        });

        Add("C04", "配置坏类型/坏 JSON 都回退默认开启，不覆写损坏文件，不抛到菜单", () =>
        {
            Harness.Reset();
            Directory.CreateDirectory(Path.GetDirectoryName(WkConfig.FilePath)!);
            File.WriteAllText(WkConfig.FilePath, "{\n  \"audio.combat.kill\": \"false\"\n}\n");
            string before = File.ReadAllText(WkConfig.FilePath);
            SettingsRegistry.TestBeginReload();
            Check.True(KillCueSettings.Enabled, "string false is not accepted as bool; default remains on");
            Check.Equal(before, File.ReadAllText(WkConfig.FilePath), "bad type file not overwritten during load");
            File.WriteAllText(WkConfig.FilePath, "{not json");
            string broken = File.ReadAllText(WkConfig.FilePath);
            SettingsRegistry.TestBeginReload();
            Check.True(KillCueSettings.Enabled, "broken JSON falls back default true");
            Check.Equal(broken, File.ReadAllText(WkConfig.FilePath), "broken file preserved");
        });

        Add("C05", "关闭期间击杀不响、不排队；关闭时已记实体，重开后重复/迟到事件不补响；新实体恢复响", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            var offKill = Harness.Victim("关时怪", 0, 100);
            KillCueSettings.SetEnabled(false);
            Harness.Emit(offKill);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "disabled no voice");
            Check.Equal(0, AudioProbe.NonZero(d.Pump(512)), "silent: device not started");
            Check.Equal(1, KillCueRuntime.PolicySeenCount, "disabled-period death still recorded for this scene");
            KillCueSettings.SetEnabled(true);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "enabling never replays missed kill");
            Check.Equal(0, AudioProbe.NonZero(d.Pump(512)), "silent: no queued playback after enable");
            Harness.Emit(offKill);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "late duplicate for kill that occurred while off is silent");
            var onKill = Harness.Victim("开后怪", 0, 100);
            Harness.Emit(onKill);
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "new distinct death after enable sounds");
            Check.Equal(1, d.PlayCount, "device starts on that new cue");
            Check.Equal(0, SpeechHistory.Count, "no speech/review for any of these");
            Check.Equal(2, KillCueRuntime.PolicySeenCount, "both dead entities recorded, only enabled one sounds");
        });

        Add("C06", "播放中途关闭只掐击杀本路：已排队声部清空、不重播；重开后新敌人正常", () =>
        {
            Harness.Reset(); var d = Harness.Start();
            Harness.Emit(Harness.Victim("第一只", 0, 100));
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "first voice active");
            KillCueSettings.SetEnabled(false);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "turn off clears this feature's voices immediately");
            Check.Equal(0, AudioProbe.NonZero(d.Pump(5000)), "current kill cue stopped; no other lane involved");
            KillCueSettings.SetEnabled(true);
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "turn on does not replay cleared voice");
            Check.Equal(0, AudioProbe.NonZero(d.Pump(512)), "still silence");
            Harness.Emit(Harness.Victim("第二只", 0, -100));
            Check.Equal(1, KillCueAudio.ActiveVoiceCount, "new kill after re-enable accepted");
            var pcm = d.Pump(Harness.FramesToDrain);
            Check.True(Harness.IsDirectional(pcm, 270), "new left voice is played cleanly");
            Check.Equal(1, d.InitCount, "same dedicated device after toggle");
            Check.Equal(1, d.PlayCount, "no device restart after toggle");
        });

        Add("C07", "隔离开启状态跨 Runtime Stop/Start 与配置重载：保存关闭后重启两轮仍不响", () =>
        {
            Harness.Reset();
            SettingsRegistry.TestBeginReload();
            SettingsRegistry.SetBool(KillDef(), false);
            var d1 = Harness.Start();
            Harness.Emit(Harness.Victim("关一", 100, 0));
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "first runtime started with saved off is silent");
            Check.Equal(0, AudioProbe.NonZero(d1.Pump(512)), "silent: no output start");
            KillCueRuntime.Stop(); ResidentAudio.Stop(); DefeatSpeaker.Stop();
            SettingsRegistry.TestBeginReload();
            Check.True(!KillCueSettings.Enabled, "reload kept off");
            var d2 = Harness.Start();
            Harness.Emit(Harness.Victim("关二", 0, 100));
            Check.Equal(0, KillCueAudio.ActiveVoiceCount, "second runtime still silent");
            Check.Equal(0, AudioProbe.NonZero(d2.Pump(512)), "silent: no output start second round");
            Check.Equal(0, SpeechHistory.Count, "nothing queued while off across restarts");
        });
    }
}
