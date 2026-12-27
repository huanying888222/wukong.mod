using System.Linq;

namespace WkAccess.SoundMenuCheck;

internal static partial class Program
{
    static bool ActualBool(string key) => key switch
    {
        "nav.beacon" => NavigationBeacon.IsEnabled,
        "audio.nav.scanEnemy" => SoundCueState.IsScanEnabled(ScanKind.Enemy),
        "audio.nav.scanBuilding" => SoundCueState.IsScanEnabled(ScanKind.Building),
        "audio.nav.scanInteract" => SoundCueState.IsScanEnabled(ScanKind.Interact),
        "audio.nav.near" => SoundCueState.NearEnabled,
        "nav.marker" => WaypointSonar.Enabled,
        "battle.attackAlert" => AttackAlertMonitor.Enabled,
        "audio.combat.enemyHealth" => EnemyHealthAlerts.Enabled,
        "audio.combat.radar" => EnemyRadarAudio.Enabled,
        "audio.combat.kill" => KillCueSettings.Enabled,
        "audio.story.start" => Story.Enabled[0],
        "audio.story.end" => Story.Enabled[1],
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };

    static void SettingsAndPersistence()
    {
        var w = NewWorld();
        Check("S01a", "缺键初始：声呐导航开、音色低沉、音量100、间隔500、三扫描50", NavigationBeacon.IsEnabled && NavigationBeacon.BeaconTone == 0 && NavigationBeacon.BeaconVolume == 100 && NavigationBeacon.BeaconIntervalMs == 500 && SpatialBeep.ScanVolumeEnemy == 50 && SpatialBeep.ScanVolumeBuilding == 50 && SpatialBeep.ScanVolumeInteract == 50);
        Check("S01b", "缺键初始：三类新开关开、近距开且50、路标开且100", SoundCueState.IsScanEnabled(ScanKind.Enemy) && SoundCueState.IsScanEnabled(ScanKind.Building) && SoundCueState.IsScanEnabled(ScanKind.Interact) && SoundCueState.NearEnabled && SoundCueState.NearVolume == 50 && WaypointSonar.Enabled && WaypointSonar.Volume == 100);
        Check("S01c", "缺键初始：攻击预警开/自然/80，击杀开/100", AttackAlertMonitor.Enabled && SpatialBeep.DodgeTone == 0 && SpatialBeep.DodgeVolume == 80 && KillCueSettings.Enabled && KillCueAudio.Volume == 100);
        Check("S01d", "缺键初始：两项剧情由端口默认开、100，尚未调用任何剧情播放", Story.Enabled[0] && Story.Enabled[1] && Story.Volumes[0] == 100 && Story.Volumes[1] == 100 && Story.PreviewCalls.Count == 0);
        Check("S01e", "真实 WkConfig 初始未写配置；全部 Default 与读值相符", !File.Exists(WkConfig.FilePath) && w.All.All(d => d.Kind == SettingKind.Bool ? SettingsRegistry.ReadBool(d) == d.DefaultBool : d.Kind == SettingKind.Int ? SettingsRegistry.ReadInt(d) == d.DefaultInt : SettingsRegistry.ReadCycle(d) == d.DefaultInt));

        var speech = w.Battle.Items.Single(x => x.Key == "battle.enemyHealthSpeech");
        Check("HP-Default", "新配置双关，音量50", !speech.DefaultBool && !EnemyHealthAlerts.SpeechEnabled &&
            !EnemyHealthAlerts.Enabled && EnemyHealthAlerts.Volume == 50);
        SettingsRegistry.SetBool(speech, true);
        w = RestartKeepingConfig();
        Check("HP-Speech", "单开播报重启后音效仍关", EnemyHealthAlerts.SpeechEnabled && !EnemyHealthAlerts.Enabled);
        SettingsRegistry.SetBool(w.Battle.Items.Single(x => x.Key == speech.Key), false);
        SettingsRegistry.SetBool(w.Def("audio.combat.enemyHealth"), true);
        w = RestartKeepingConfig();
        Check("HP-Sound", "单开音效重启后播报仍关", !EnemyHealthAlerts.SpeechEnabled && EnemyHealthAlerts.Enabled);
        bool togglesIndependent = true;
        foreach (var key in BoolKeys)
        {
            var d = w.Def(key);
            SettingsRegistry.SetBool(d, false);
            bool target = !ActualBool(key);
            bool others = BoolKeys.Where(k => k != key).All(ActualBool);
            if (!target || !others || SettingsRegistry.ReadBool(d) || A11yTolk.Calls.Count == 0) togglesIndependent = false;
            SettingsRegistry.SetBool(d, true);
            if (!ActualBool(key) || !SettingsRegistry.ReadBool(d)) togglesIndependent = false;
        }
        Check("S02", "逐项关闭再打开：12个独立开关都只改本路真值且立即恢复，不串其他十一项或音量", togglesIndependent);

        var expected = VolumeKeys.ToDictionary(k => k, k => w.Def(k).DefaultInt);
        bool volumeIndependent = true;
        for (int i = 0; i < VolumeKeys.Length; i++)
        {
            string key = VolumeKeys[i], value = (31 + i * 3).ToString();
            var d = w.Def(key);
            int target = 31 + i * 3;
            SettingsRegistry.SetInt(d, target);
            if (SettingsRegistry.ReadInt(d) != target || ActualVolume(key) != target) volumeIndependent = false;
            foreach (var other in VolumeKeys)
                if (other != key && ActualVolume(other) != expected[other]) volumeIndependent = false;
            expected[key] = target;
            if (!File.Exists(WkConfig.FilePath) || !File.ReadAllText(WkConfig.FilePath).Contains($"\"{key}\": {target}")) volumeIndependent = false;
        }
        Check("S03", "12个音量写入真实WkConfig且模块读回一致；每次只改本路，其他十一路保持原值", volumeIndependent);

        var w2 = RestartKeepingConfig();
        Check("S04a", "同进程重建注册表并重读真实文件：12个音量非默认值全部保留", VolumeKeys.All(k => SettingsRegistry.ReadInt(w2.Def(k)) == expected[k] && ActualVolume(k) == expected[k]));
        Check("S04b", "磁盘确为实际文件，非工具内置字典", File.Exists(WkConfig.FilePath) && File.ReadAllText(WkConfig.FilePath).Contains("\"audio.nav.nearVolume\": ") && File.ReadAllText(WkConfig.FilePath).Contains("\"audio.story.endVolume\": "));

        // 旧键、旧默认和旧音色同样不能因为新增管理页丢掉。
        SettingsRegistry.SetBool(w2.Def("nav.beacon"), false);
        SettingsRegistry.SetBool(w2.Def("nav.marker"), false);
        SettingsRegistry.SetBool(w2.Def("battle.attackAlert"), false);
        SettingsRegistry.SetBool(w2.Def(KillCueSettings.Key), false);
        SettingsRegistry.CycleNext(w2.Def("nav.beaconTone"));
        SettingsRegistry.CycleNext(w2.Def("battle.attackAlertTone"));
        SettingsRegistry.SetInt(w2.Def("nav.beaconInterval"), 800);
        SettingsRegistry.SetInt(w2.Def("battle.attackAlertVolume"), 25);
        var w3 = RestartKeepingConfig();
        Check("S05a", "旧开关关值跨重建仍关：导航声呐/路标/攻击预警/击杀", !NavigationBeacon.IsEnabled && !WaypointSonar.Enabled && !AttackAlertMonitor.Enabled && !KillCueSettings.Enabled);
        Check("S05b", "旧音色下标跨重建仍保留：高亢/合成，不改其他路", SpatialBeep.BeaconTone == 1 && SpatialBeep.DodgeTone == 1 && !WaypointSonar.Enabled);
        Check("S05c", "旧数值跨重建仍保留：间隔800、攻击预警音量25", NavigationBeacon.BeaconIntervalMs == 800 && SpatialBeep.DodgeVolume == 25 && SpatialBeep.BeaconVolume == expected["nav.beaconVolume"]);

        // 清掉所有本组键后重建，应回到出厂默认（不是残留上轮运行时字段）。
        foreach (var d in w3.All.ToList()) WkConfig.Remove(d.Key);
        var w4 = RestartKeepingConfig();
        Check("S06a", "删掉全部声音键后重建：旧音量/间隔及新音量全部回默认（含攻击预警80）", VolumeKeys.All(k => SettingsRegistry.ReadInt(w4.Def(k)) == w4.Def(k).DefaultInt && ActualVolume(k) == w4.Def(k).DefaultInt) && NavigationBeacon.BeaconIntervalMs == 500);
        Check("S06b", "删键后重建：敌人血量音关，其余11个开关全开，音色均回第0项，故事端口新实例为默认", BoolKeys.All(k => SettingsRegistry.ReadBool(w4.Def(k)) == w4.Def(k).DefaultBool && ActualBool(k) == w4.Def(k).DefaultBool) && SpatialBeep.BeaconTone == 0 && SpatialBeep.DodgeTone == 0);

        // 坏类型/坏 JSON/未知键都不许抛到菜单；已识别的坏值回默认，保持原文件不被自动覆盖。
        WkConfig.SetString("audio.combat.kill", "not-a-bool");
        WkConfig.SetString("nav.scanVolEnemy", "not-an-int");
        WkConfig.SetString("audio.unrelated.old", "keep");
        string before = File.ReadAllText(WkConfig.FilePath);
        bool noThrow = true; World w5 = w4;
        try { w5 = RestartKeepingConfig(); } catch { noThrow = false; }
        Check("S07a", "错误旧值不抛到菜单：开关坏值回默认开启，音量坏值回默认50", noThrow && KillCueSettings.Enabled && SettingsRegistry.ReadBool(w5.Def("audio.combat.kill")) && SpatialBeep.ScanVolumeEnemy == 50 && SettingsRegistry.ReadInt(w5.Def("nav.scanVolEnemy")) == 50);
        Check("S07b", "识别之外的旧键仍保留、坏配置文件不被重写", WkConfig.Has("audio.unrelated.old") && File.ReadAllText(WkConfig.FilePath) == before);

        var w6 = NewWorld();
        bool clamps = true;
        foreach (var key in VolumeKeys)
        {
            var d = w6.Def(key);
            SettingsRegistry.SetInt(d, -17);
            if (SettingsRegistry.ReadInt(d) != 0 || ActualVolume(key) != 0) clamps = false;
            SettingsRegistry.SetInt(d, 1234);
            if (SettingsRegistry.ReadInt(d) != 100 || ActualVolume(key) != 100) clamps = false;
            SettingsRegistry.SetInt(d, 33);
            if (SettingsRegistry.ReadInt(d) != 33 || ActualVolume(key) != 33) clamps = false;
        }
        Check("S08", "12个音量上下界均夹在0/100，不绕圈；边界值写入模块/WkConfig后读回正确", clamps);

        var w7 = NewWorld();
        WkConfig.SetInt("nav.scanRadiusBuilding", 6); // 0自动,1=100 ... 6=500
        var w8 = RestartKeepingConfig();
        SettingsRegistry.SetBool(w8.Def(KillCueSettings.Key), false);
        SettingsRegistry.SetInt(w8.Def("nav.scanVolBuilding"), 40);
        var w9 = RestartKeepingConfig();
        Check("S09a", "关掉击杀且调过音量后，既有建筑扫描固定500米仍保留", !KillCueSettings.Enabled && ScanRadiusPolicy.BuildingIndex == 6 && ScanRadiusPolicy.BuildingRadiusMeters == 500 && ScanRadiusPolicy.IsBuildingAuto == false);
        Check("S09b", "声音页没有占用或重复注册三类扫描距离条目", w9.Nav.Items.Count(x => x.Key.StartsWith("nav.scanRadius")) == 3 && w9.All.Count(x => x.Key.StartsWith("nav.scanRadius")) == 0);
        WkConfig.Remove("nav.scanRadiusBuilding");
    }
}
