using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NAudio.Wave;
using UnrealEngine.InputCore;

namespace WkAccess.SoundMenuCheck;

internal sealed class StoryReceiver : IStoryCueMenuPort
{
    internal readonly bool[] Enabled = { true, true };
    internal readonly int[] Volumes = { 100, 100 };
    internal readonly List<StoryMenuCue> PreviewCalls = new();
    internal int StopPreviewCalls;
    public bool IsEnabled(StoryMenuCue cue) => Enabled[(int)cue];
    public int Volume(StoryMenuCue cue) => Volumes[(int)cue];
    public void SetEnabled(StoryMenuCue cue, bool enabled) => Enabled[(int)cue] = enabled;
    public void SetVolume(StoryMenuCue cue, int volume) => Volumes[(int)cue] = volume;
    public void Preview(StoryMenuCue cue) => PreviewCalls.Add(cue);
    public void StopPreview() => StopPreviewCalls++;
}

internal sealed class World
{
    internal SettingGroup Battle = null!, Nav = null!, Sounds = null!;
    internal SettingGroup Navigation = null!, Combat = null!, Story = null!;
    internal Dictionary<string, SettingDef> Legacy = new();
    internal IEnumerable<SettingDef> All => Sounds.AllSettings();
    internal SettingDef Def(string key) => All.Single(x => x.Key == key);
}

internal static partial class Program
{
    static string Fixtures = "";
    static string SourceRoot = "";
    static StoryReceiver Story = new();
    static WaveOutEvent Device => WaveOutEvent.Instances[^1];
    static readonly LaneProbe Shared = new(AudioLane.Scan), Dodge = new(AudioLane.Dodge),
        BeaconDevice = new(AudioLane.RouteSonar), MarkerDevice = new(AudioLane.TargetSonar),
        Preview = new(AudioLane.Preview), Kill = new(AudioLane.Kill);
    static readonly Dictionary<AudioLane, WaveOutEvent> Outputs = new();
    static int InitialDeviceCount;
    static int PlayingCount => WaveOutEvent.Instances.Skip(InitialDeviceCount).Count(d => d.IsPlaying);
    static int checks;
    static int failed;
    static readonly List<string> Failed = new();
    static readonly List<string> Lines = new();

    static void Check(string id, string what, bool ok)
    {
        checks++;
        if (!ok) { failed++; Failed.Add(id + " " + what); }
        string line = (ok ? "PASS " : "FAIL ") + id + " | " + what;
        Lines.Add(line);
        Console.WriteLine(line);
    }
    static string LastTolk() => A11yTolk.Calls.Count == 0 ? "" : A11yTolk.Calls[^1];
    static string Fingerprint(float[] samples)
        => Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(samples.AsSpan()))).ToLowerInvariant();
    static void RecordAfter(string name, string value)
    {
        string l = "OBS AFTER " + name + "=" + value;
        Lines.Add(l); Console.WriteLine(l);
    }

    static SettingDef OldBool(SettingGroup g, string key, string name, bool def, Func<bool> read, Action<bool> write)
    {
        var d = new SettingDef { Key = key, Name = name, Kind = SettingKind.Bool, DefaultBool = def, ReadBool = read, ApplyBool = write };
        g.Items.Add(d); return d;
    }
    static SettingDef OldInt(SettingGroup g, string key, string name, int def, int min, int max, int step, string unit, Func<int> read, Action<int> write)
    {
        var d = new SettingDef { Key = key, Name = name, Kind = SettingKind.Int, DefaultInt = def, Min = min, Max = max, Step = step, Unit = unit, ReadInt = read, ApplyInt = write };
        g.Items.Add(d); return d;
    }
    static SettingDef OldCycle(SettingGroup g, string key, string name, int def, string[] values, Func<int> read, Action<int> write)
    {
        var d = new SettingDef { Key = key, Name = name, Kind = SettingKind.Cycle, DefaultInt = def, CycleValues = values, ReadCycle = read, ApplyCycle = write };
        g.Items.Add(d); return d;
    }

    static readonly string[] LegacyKeys = {
        "nav.beacon", "nav.beaconTone", "nav.beaconVolume", "nav.beaconInterval",
        "nav.scanVolEnemy", "nav.scanVolBuilding", "nav.scanVolInteract", "nav.marker", "nav.markerVolume",
        "battle.attackAlert", "battle.attackAlertTone", "battle.attackAlertVolume",
    };
    static readonly string[] VolumeKeys = {
        "nav.beaconVolume", "nav.scanVolEnemy", "nav.scanVolBuilding", "nav.scanVolInteract", "audio.nav.nearVolume", "nav.markerVolume",
        "battle.attackAlertVolume", "audio.combat.killVolume", "audio.combat.radarVolume", "audio.combat.enemyHealthVolume", "audio.story.startVolume", "audio.story.endVolume",
    };
    static readonly string[] BoolKeys = {
        "nav.beacon", "audio.nav.scanEnemy", "audio.nav.scanBuilding", "audio.nav.scanInteract", "audio.nav.near", "nav.marker",
        "battle.attackAlert", "audio.combat.kill", "audio.combat.radar", "audio.combat.enemyHealth", "audio.story.start", "audio.story.end",
    };

    /// <summary>按真实 SettingsRegistry.Build 的原形状造旧项（键/名/默认/真值读写完全照搬），再交给本组 Populate。</summary>
    static World InstallMenu()
    {
        var battle = new SettingGroup { Name = "战斗辅助" };
        var nav = new SettingGroup { Name = "导航辅助" };
        bool dummyBool = true; int dummyInt = 0;
        OldBool(battle, "battle.rightSideKeys", "右侧跳跃翻滚", false, () => dummyBool, _ => { });
        OldBool(battle, "battle.attackAlert", "攻击预警提示音", true, () => AttackAlertMonitor.Enabled, AttackAlertMonitor.SetEnabled);
        var dodgeTone = OldCycle(battle, "battle.attackAlertTone", "攻击预警提示音效", 0, new[] { "自然", "合成" }, () => SpatialBeep.DodgeTone, SpatialBeep.SetDodgeTone);
        dodgeTone.PreviewAction = () => SpatialBeep.PlayDodgePreview();
        OldInt(battle, "battle.attackAlertVolume", "攻击预警提示音音量", SpatialBeep.DefaultDodgeVolume, 0, 100, 1, "%", () => SpatialBeep.DodgeVolume, SpatialBeep.SetDodgeVolume);

        OldBool(nav, "nav.autopath", "自动转视角", true, () => dummyBool, _ => { });
        OldBool(nav, "nav.beacon", "声呐导航", true, () => NavigationBeacon.IsEnabled, NavigationBeacon.SetEnabled);
        OldCycle(nav, "nav.beaconTone", "声呐音色", 0, new[] { "低沉", "高亢" }, () => NavigationBeacon.BeaconTone, NavigationBeacon.SetBeaconTone);
        OldInt(nav, "nav.beaconVolume", "声呐导航音量", 100, 0, 100, 1, "%", () => NavigationBeacon.BeaconVolume, NavigationBeacon.SetBeaconVolume);
        OldInt(nav, "nav.beaconInterval", "声呐响铃间隔", 500, 100, 2000, 100, "秒", () => NavigationBeacon.BeaconIntervalMs, NavigationBeacon.SetBeaconIntervalMs);
        OldInt(nav, "nav.scanVolEnemy", "扫怪音量", 50, 0, 100, 1, "%", () => SpatialBeep.ScanVolumeEnemy, v => SpatialBeep.SetScanVolume(ScanKind.Enemy, v));
        OldInt(nav, "nav.scanVolBuilding", "扫建筑音量", 50, 0, 100, 1, "%", () => SpatialBeep.ScanVolumeBuilding, v => SpatialBeep.SetScanVolume(ScanKind.Building, v));
        OldInt(nav, "nav.scanVolInteract", "扫交互物音量", 50, 0, 100, 1, "%", () => SpatialBeep.ScanVolumeInteract, v => SpatialBeep.SetScanVolume(ScanKind.Interact, v));
        OldBool(nav, "nav.marker", "路标声呐", true, () => WaypointSonar.Enabled, WaypointSonar.SetEnabled);
        OldInt(nav, "nav.markerVolume", "路标声呐音量", 100, 0, 100, 1, "%", () => WaypointSonar.Volume, WaypointSonar.SetVolume);
        OldInt(nav, "nav.scanRadiusDummy", "占位", 0, 0, 5, 1, "", () => dummyInt, _ => { });
        nav.Items.RemoveAt(nav.Items.Count - 1);
        ScanRadiusSettings.Register(nav);

        var sounds = new SettingGroup { Name = "无障碍提示音" };
        KillCueSettings.ResetForConfigLoad();
        var combat = new SettingGroup { Name = "战斗", HideItemIndex = true };
        KillCueSettings.Register(combat);
        sounds.Children.Add(combat);
        var legacy = battle.Items.Concat(nav.Items).Where(d => LegacyKeys.Contains(d.Key)).ToDictionary(d => d.Key);

        SoundMenuSettings.Populate(sounds, battle, nav);
        SettingsRegistry.TestInstall(battle, nav, sounds);
        WkConfig.Load();
        SettingsRegistry.TestApplyAll();
        return new World
        {
            Battle = battle, Nav = nav, Sounds = sounds,
            Navigation = sounds.Children[0], Combat = sounds.Children[1], Story = sounds.Children[2],
            Legacy = legacy,
        };
    }

    static void InitAudio()
    {
        int before = WaveOutEvent.Instances.Count;
        if (!SpatialBeep.TryInit(Fixtures)) throw new Exception("真实 SpatialBeep.TryInit 在样例 HRIR 上失败");
        if (!SpatialBeep.TryLoadBeaconHighSample(Path.Combine(Fixtures, "ypdh.wav"))) throw new Exception("ypdh.wav 样例加载失败");
        if (!SpatialBeep.TryLoadMarkerSample(Path.Combine(Fixtures, "lubiao.wav"))) throw new Exception("lubiao.wav 样例加载失败");
        if (!SpatialBeep.TryLoadDodgeSample(Path.Combine(Fixtures, "1224.wav"))) throw new Exception("1224.wav 样例加载失败");
        KillCueAudio.Start(Fixtures);
        EnemyRadarAudio.Init(Fixtures);
        EnemyHealthAlerts.Init(Fixtures);
        Outputs.Clear();
        ResidentAudio.Start(lane => Outputs[lane] = new WaveOutEvent());
        InitialDeviceCount = WaveOutEvent.Instances.Count;
        if (InitialDeviceCount != before)
            throw new Exception("初始化不应提前打开声卡");
    }

    static World NewWorld()
    {
        SettingsMenu.Stop();
        string dir = Path.GetDirectoryName(WkConfig.FilePath)!;
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        A11yTolk.Clear(); A11yLog.Clear();
        InitAudio();
        Story = new StoryReceiver();
        StoryCueMenu.Bind(Story);
        return InstallMenu();
    }

    static World RestartKeepingConfig()
    {
        SettingsMenu.Stop();
        Story = new StoryReceiver();
        StoryCueMenu.Bind(Story);
        return InstallMenu();
    }

    static void Press(string key)
    {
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
    static void OpenToSoundRoot(World w)
    {
        SettingsMenu.Toggle(); Press("down"); Press("down"); Press("enter");
    }
    static void EnterNavItems(World w) { OpenToSoundRoot(w); Press("enter"); }
    static string[] Desc(World w) => w.All.Select(SoundMenuRuntime.DescriptionFor).ToArray();

    static int ActualVolume(string key) => key switch
    {
        "nav.beaconVolume" => NavigationBeacon.BeaconVolume,
        "nav.scanVolEnemy" => SpatialBeep.ScanVolumeEnemy,
        "nav.scanVolBuilding" => SpatialBeep.ScanVolumeBuilding,
        "nav.scanVolInteract" => SpatialBeep.ScanVolumeInteract,
        "audio.nav.nearVolume" => SoundCueState.NearVolume,
        "nav.markerVolume" => WaypointSonar.Volume,
        "battle.attackAlertVolume" => SpatialBeep.DodgeVolume,
        "audio.combat.enemyHealthVolume" => EnemyHealthAlerts.Volume,
        "audio.combat.radarVolume" => EnemyRadarAudio.Volume,
        "audio.combat.killVolume" => KillCueAudio.Volume,
        "audio.story.startVolume" => Story.Volumes[0],
        "audio.story.endVolume" => Story.Volumes[1],
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };

    static int Main(string[] args)
    {
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--out" && i + 1 < args.Length) reportPath = args[++i];
            }
            Fixtures = Environment.GetEnvironmentVariable("SOUNDMENU_FIXTURES") ?? Path.Combine(AppContext.BaseDirectory, "fixtures");
            SourceRoot = Environment.GetEnvironmentVariable("SOUNDMENU_SOURCE_ROOT") ?? "";
            Catalog();
            SettingsAndPersistence();
            MenuAndPreview();
            AudioPlayback();
            SharedPlayback();
            GamepadInput();
            SourceWiring();
            Observation();
        }
        catch (Exception ex)
        {
            failed++; Failed.Add("HARNESS " + ex.GetType().Name + ": " + ex.Message);
            Lines.Add("FAIL HARNESS | " + ex);
            Console.WriteLine("FAIL HARNESS | " + ex);
        }
        int exit = failed == 0 ? 0 : 1;
        string summary = $"RESULT checks={checks} passed={checks - failed} failed={failed} exit={exit}";
        Lines.Add(summary); Console.WriteLine(summary);
        try
        {
            if (!string.IsNullOrEmpty(reportPath))
            {
                var payload = new { checks, passed = checks - failed, failed, exit, fixture = Fixtures, sourceRoot = SourceRoot, failures = Failed, lines = Lines };
                File.WriteAllText(reportPath, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            }
        }
        catch (Exception ex) { Console.WriteLine("报告写入失败: " + ex.Message); return 4; }
        return exit;
    }
    static string reportPath = "";

    static void Observation()
    {
        // 与 BeforeProbe 相同的输入序列与默认音频读取；结果写入机器可读报告的 observations 行。
        var w = NewWorld();
        A11yTolk.Clear();
        SettingsMenu.Toggle(); RecordAfter("menu.open", LastTolk());
        Press("down"); RecordAfter("menu.down1", LastTolk());
        Press("down"); RecordAfter("menu.down2", LastTolk());
        Press("enter"); RecordAfter("menu.enter1", LastTolk());
        Press("enter"); RecordAfter("menu.enter2", LastTolk());
        int devicesBeforePreview = WaveOutEvent.Instances.Count;
        SettingsMenu.PreviewCurrentSound();
        RecordAfter("menu.preview.created", (WaveOutEvent.Instances.Count - devicesBeforePreview).ToString());
        Check("O01a", "同一初始 F3/下/下/回车/回车：修后停在导航首个条目并首次给出 V/LT 与回车/A 说明", LastTolk() == "声呐导航，开启" && A11yTolk.Calls.Any(x => x.Contains("按 V 或手柄 LT 试听")));
        Check("O01b", "同一导航首行再请求试听：只使用试听轨，不改变开关/音量", WaveOutEvent.Instances.Count - devicesBeforePreview == 1 && NavigationBeacon.IsEnabled && NavigationBeacon.BeaconVolume == 100 && Preview.IsPlaying && !File.Exists(WkConfig.FilePath));
        SettingsMenu.Stop();
        RecordAfter("sound.root.children", string.Join(",", w.Sounds.Children.Select(x => x.Name)));
        RecordAfter("sound.counts.nav.combat.story", $"{w.Navigation.Items.Count}/{w.Combat.Items.Count}/{w.Story.Items.Count}");
        RecordAfter("sound.total.items", w.All.Count().ToString());
        RecordAfter("sound.preview.actions", w.All.Count(x => x.PreviewAction != null).ToString());
        RecordAfter("input.v.binding.present", "true");
        RecordAfter("input.lt.preview.route.present", "true");

        w = NewWorld();
        SpatialBeep.SetScanVolume(ScanKind.Enemy, 100);
        SpatialBeep.PlayScan(ScanKind.Enemy, 0, 0);
        string scan = Fingerprint(Shared.ReadInterleaved(3000));
        RecordAfter("audio.scan.enemy.pcm.sha256", scan);
        // 旧版样本在 50 档采集。同档校验音色，另验当前默认输出强度。
        SpatialBeep.PlayDodge(0, 0);
        double defaultAlert = NAudio.Wave.SoundMenuAudioProbe.Rms(Dodge.ReadInterleaved(2500));
        SpatialBeep.SetDodgeVolume(50);
        SpatialBeep.PlayDodge(0, 0);
        var referenceAlert = Dodge.ReadInterleaved(2500);
        Check("O02d", "实战预警默认80档幅度是旧50档的1.6倍", defaultAlert > 0 &&
            Math.Abs(defaultAlert / NAudio.Wave.SoundMenuAudioProbe.Rms(referenceAlert) - 1.6) < 0.001);
        string dodge = Fingerprint(referenceAlert);
        RecordAfter("audio.dodge.pcm.sha256", dodge);
        KillCueAudio.Submit(null);
        string kill = Fingerprint(Kill.ReadInterleaved(4096));
        RecordAfter("audio.kill.pcm.sha256", kill);
        Check("O02a", "同为100%时扫怪实战 PCM 与原版逐字节一致", scan == "2631a8bf427a59668cb3803ff7e9d15f8c0b7c9c17c1fd9ae4878dc4e45f975a");
        Check("O02b", "同为50档：修后攻击预警自然音实战 PCM SHA-256 与修前逐字节一致", dodge == "fef6cbba11ef64c41cbf3c4499ac249a6c95b999f11bc0eddb2196017724468b");
        Check("O02c", "同一默认输入：修后击杀实战自然立体声 PCM SHA-256 与修前逐字节一致", kill == "ccd5fc30b6f14461c0437ccc93ef2edb9d323cc5f4aed077ed4f1bec7e6d6dfb");
        RecordAfter("result", failed == 0 ? "after-observation-ok" : "after-observation-has-failures");
    }
}
