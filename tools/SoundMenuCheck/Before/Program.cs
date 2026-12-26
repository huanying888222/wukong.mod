using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NAudio.Wave;

namespace WkAccess.SoundMenuCheck.Before;

/// <summary>
/// Independent before-probe: links only the pre-edit snapshots in Before/Snapshot, plus shared external stubs.
/// It runs the same initial F3/Down/Down/Enter/Enter input and actual default audio reads as the after tool,
/// and records why old menu cannot preview. It never gets assertions or implementation from the after code.
/// </summary>
internal static class Program
{
    static readonly List<string> Lines = new();
    static readonly List<string> Obs = new();
    static int fails;
    static string Fixtures = "", reportPath = "";

    static void Require(string id, bool ok, string detail)
    {
        string l = (ok ? "PASS " : "FAIL ") + id + " | " + detail;
        Lines.Add(l); Console.WriteLine(l);
        if (!ok) fails++;
    }
    static string Last() => A11yTolk.Calls.Count == 0 ? "" : A11yTolk.Calls[^1];
    static void Record(string name, string value) { string l = name + "=" + value; Obs.Add(l); Console.WriteLine("OBS BEFORE " + l); }
    static SettingDef Bool(SettingGroup g, string key, string name, bool def, Func<bool> read, Action<bool> write)
    { var d = new SettingDef { Key = key, Name = name, Kind = SettingKind.Bool, DefaultBool = def, OnText = "开启", OffText = "关闭", ReadBool = read, ApplyBool = write }; g.Items.Add(d); return d; }
    static SettingDef Int(SettingGroup g, string key, string name, int def, int min, int max, int step, string unit, Func<int> read, Action<int> write)
    { var d = new SettingDef { Key = key, Name = name, Kind = SettingKind.Int, DefaultInt = def, Min = min, Max = max, Step = step, Unit = unit, ReadInt = read, ApplyInt = write }; g.Items.Add(d); return d; }
    static SettingDef Cycle(SettingGroup g, string key, string name, int def, string[] values, Func<int> read, Action<int> write)
    { var d = new SettingDef { Key = key, Name = name, Kind = SettingKind.Cycle, DefaultInt = def, CycleValues = values, ReadCycle = read, ApplyCycle = write }; g.Items.Add(d); return d; }

    static void Press(string key)
    {
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        string field = key switch { "down" => "_lastDownAt", "enter" => "_lastEnterAt", _ => throw new ArgumentOutOfRangeException(nameof(key)) };
        typeof(SettingsMenu).GetField(field, flags)!.SetValue(null, 0);
        if (key == "down") SettingsMenu.OnDown(); else SettingsMenu.OnEnter();
    }

    static SettingGroup InstallOld()
    {
        var battle = new SettingGroup { Name = "战斗辅助" };
        var nav = new SettingGroup { Name = "导航辅助" };
        bool dummy = true;
        Bool(battle, "battle.rightSideKeys", "右侧跳跃翻滚", false, () => dummy, _ => { });
        Bool(battle, "battle.attackAlert", "攻击预警提示音", true, () => AttackAlertMonitor.Enabled, AttackAlertMonitor.SetEnabled);
        var dt = Cycle(battle, "battle.attackAlertTone", "攻击预警提示音效", 0, new[] { "自然", "合成" }, () => SpatialBeep.DodgeTone, SpatialBeep.SetDodgeTone);
        dt.PreviewAction = () => SpatialBeep.PlayDodgePreview();
        Int(battle, "battle.attackAlertVolume", "攻击预警提示音音量", 50, 0, 100, 1, "%", () => SpatialBeep.DodgeVolume, SpatialBeep.SetDodgeVolume);
        Bool(nav, "nav.autopath", "自动转视角", true, () => dummy, _ => { });
        Bool(nav, "nav.beacon", "声呐导航", true, () => NavigationBeacon.IsEnabled, NavigationBeacon.SetEnabled);
        Cycle(nav, "nav.beaconTone", "声呐音色", 0, new[] { "低沉", "高亢" }, () => NavigationBeacon.BeaconTone, NavigationBeacon.SetBeaconTone);
        Int(nav, "nav.beaconVolume", "声呐导航音量", 100, 0, 100, 1, "%", () => NavigationBeacon.BeaconVolume, NavigationBeacon.SetBeaconVolume);
        Int(nav, "nav.beaconInterval", "声呐响铃间隔", 500, 100, 2000, 100, "秒", () => NavigationBeacon.BeaconIntervalMs, NavigationBeacon.SetBeaconIntervalMs);
        Int(nav, "nav.scanVolEnemy", "扫怪音量", 100, 0, 100, 1, "%", () => SpatialBeep.ScanVolumeEnemy, v => SpatialBeep.SetScanVolume(ScanKind.Enemy, v));
        Int(nav, "nav.scanVolBuilding", "扫建筑音量", 100, 0, 100, 1, "%", () => SpatialBeep.ScanVolumeBuilding, v => SpatialBeep.SetScanVolume(ScanKind.Building, v));
        Int(nav, "nav.scanVolInteract", "扫交互物音量", 100, 0, 100, 1, "%", () => SpatialBeep.ScanVolumeInteract, v => SpatialBeep.SetScanVolume(ScanKind.Interact, v));
        Bool(nav, "nav.marker", "路标声呐", true, () => WaypointSonar.Enabled, WaypointSonar.SetEnabled);
        Int(nav, "nav.markerVolume", "路标声呐音量", 100, 0, 100, 1, "%", () => WaypointSonar.Volume, WaypointSonar.SetVolume);
        KillCueSettings.ResetForConfigLoad();
        var combat = new SettingGroup { Name = "战斗", HideItemIndex = true };
        KillCueSettings.Register(combat); // 第三批原件：唯一一条击杀布尔
        var sounds = new SettingGroup { Name = "无障碍提示音" };
        sounds.Children.Add(combat);
        SettingsRegistry.TestInstall(battle, nav, sounds);
        WkConfig.Load(); SettingsRegistry.TestApplyAll();
        return sounds;
    }

    static string Fingerprint(float[] samples)
        => Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(samples.AsSpan()))).ToLowerInvariant();

    static int Main(string[] args)
    {
        for (int i = 0; i < args.Length; i++) if (args[i] == "--out" && i + 1 < args.Length) reportPath = args[++i];
        Fixtures = Environment.GetEnvironmentVariable("SOUNDMENU_FIXTURES") ?? "";
        try
        {
            if (!Directory.Exists(Fixtures)) throw new DirectoryNotFoundException("fixtures: " + Fixtures);
            string dir = Path.GetDirectoryName(WkConfig.FilePath)!;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            A11yTolk.Clear(); A11yLog.Clear();

            WaveOutEvent.Instances.Clear();
            if (!SpatialBeep.TryInit(Fixtures)) throw new Exception("before SpatialBeep.TryInit failed");
            SpatialBeep.TryLoadBeaconHighSample(Path.Combine(Fixtures, "ypdh.wav"));
            SpatialBeep.TryLoadMarkerSample(Path.Combine(Fixtures, "lubiao.wav"));
            SpatialBeep.TryLoadDodgeSample(Path.Combine(Fixtures, "1224.wav"));
            WaveOutEvent? killDev = null;
            KillCueAudio.Start(Fixtures, () => killDev = new WaveOutEvent(false));

            var sounds = InstallOld();
            var all = sounds.AllSettings().ToList();
            Record("sound.root.children", string.Join(",", sounds.Children.Select(x => x.Name)));
            Record("sound.counts.nav.combat.story", "0/" + sounds.Children[0].Items.Count + "/0");
            Record("sound.total.items", all.Count.ToString());
            Record("sound.preview.actions", all.Count(x => x.PreviewAction != null).ToString());
            Require("B01", sounds.Children.Count == 1 && sounds.Children[0].Name == "战斗" && sounds.Children[0].Items.Count == 1 && all.Count == 1, "修前声音根下只有战斗1条（第三批最小入口）");
            Require("B02", all[0].Key == "audio.combat.kill" && all[0].Kind == SettingKind.Bool && all[0].Name == "击杀提示音效", "修前唯一声音项是击杀布尔");
            Require("B03", typeof(SettingsMenu).GetMethod("PreviewCurrentSound") == null, "修前 SettingsMenu 没有 PreviewCurrentSound/V-LT 统一试听入口");

            string kb = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Snapshot", "A11yMod", "KeyBindings.cs"));
            string pad = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Snapshot", "BM", "Navigation", "XInputPoller.cs"));
            Record("input.v.binding.present", kb.Contains("kb.sound.preview") ? "true" : "false");
            Record("input.lt.preview.route.present", pad.Contains("ObserveLeftTrigger") ? "true" : "false");
            Require("B04", !kb.Contains("kb.sound.preview") && !pad.Contains("ObserveLeftTrigger"), "修前没有 V 试听绑定、没有 LT 声音预览路由，LT 只走旧路标/组合逻辑");

            A11yTolk.Clear();
            SettingsMenu.Toggle(); Record("menu.open", Last());
            Press("down"); Record("menu.down1", Last());
            Press("down"); Record("menu.down2", Last());
            Press("enter"); Record("menu.enter1", Last());
            Press("enter"); Record("menu.enter2", Last());
            Record("menu.preview.device.count", WaveOutEvent.Instances.Count.ToString());
            Require("B05", Last() == "击杀提示音效，开启" && A11yTolk.Calls.Count == 5, "同一输入 F3/Down/Down/Enter/Enter 在修前落到第三批唯一入口，只读击杀");
            Require("B06", WaveOutEvent.Instances.Count == 3 && A11yTolk.Calls.All(x => !x.Contains("V") && !x.Contains("LT")), "修前阅读路径不宣传V/LT且不创建任何试听设备");
            SettingsMenu.Stop();

            // 同一默认输入的既有实战音频指纹；修后也必须逐字节保持。
            Require("B07", SpatialBeep.PlayScan(ScanKind.Enemy, 0, 0), "修前扫怪实战可播");
            string scan = Fingerprint(WaveOutEvent.Instances[0].ReadInterleaved(3000));
            Record("audio.scan.enemy.pcm.sha256", scan);
            SpatialBeep.PlayDodge(0, 0);
            string dodge = Fingerprint(WaveOutEvent.Instances[0].ReadInterleaved(2500));
            Record("audio.dodge.pcm.sha256", dodge);
            Require("B08", KillCueAudio.Submit(null) && killDev != null, "修前击杀原始提交可播");
            string kill = Fingerprint(killDev!.ReadInterleaved(4096));
            Record("audio.kill.pcm.sha256", kill);
            Require("B09", scan.Length == 64 && dodge.Length == 64 && kill.Length == 64, "三条默认 PCM 指纹已实跑记录");
            Record("result", fails == 0 ? "baseline-probe-ok" : "baseline-probe-failed");
        }
        catch (Exception ex)
        {
            fails++; Lines.Add("FAIL HARNESS | " + ex); Console.WriteLine("FAIL HARNESS | " + ex);
        }
        int exit = fails == 0 ? 0 : 1;
        string summary = $"BEFORE_RESULT checks={Lines.Count(x => x.StartsWith("PASS ") || x.StartsWith("FAIL "))} failed={fails} exit={exit}";
        Lines.Add(summary); Console.WriteLine(summary);
        try
        {
            if (reportPath.Length > 0)
                File.WriteAllText(reportPath, JsonSerializer.Serialize(new { exit, failed = fails, observations = Obs, lines = Lines }, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        }
        catch (Exception ex) { Console.WriteLine("report write failed: " + ex.Message); return 4; }
        return exit;
    }
}
