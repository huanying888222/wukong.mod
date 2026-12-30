using WkAccess.A11y;
using WkAccess.BM.Battle;
using WkAccess.BM.Navigation;

namespace WkAccess.A11yMod;

/// <summary>
/// AD659 第 41 项唯一的声音管理账：在第三批建好的「无障碍提示音」根下补导航/战斗/剧情三组。
/// 沿用旧条目的对象与配置键，只在原模块上补开关/音量/试听薄口；不新建击杀开关、不改音效素材与触发时机。
/// 本类只做注册与引导，不订阅、不轮询、不起线程，真正播放仍旧走既有 A11y 声道。
/// </summary>
internal static class SoundMenuSettings
{
    // 以下键只为本项新增；旧键一律保持原名。剧情两键由交接约定指定。
    internal const string ScanEnemyKey = "audio.nav.scanEnemy";
    internal const string ScanBuildingKey = "audio.nav.scanBuilding";
    internal const string ScanInteractKey = "audio.nav.scanInteract";
    internal const string NearKey = "audio.nav.near";
    internal const string NearVolumeKey = "audio.nav.nearVolume";
    internal const string KillVolumeKey = "audio.combat.killVolume";
    internal const string StoryStartKey = "audio.story.start";
    internal const string StoryEndKey = "audio.story.end";
    internal const string StoryStartVolumeKey = StoryStartKey + "Volume";
    internal const string StoryEndVolumeKey = StoryEndKey + "Volume";

    // ── 用途说明：原样朗读给玩家；不拼接任何未证实的触发、方向或按键承诺。 ──
    const string Beacon = "控制跟随路线时的沿途声呐信标。开启后，按声呐提示的方位判断下一个信标并自行移动；关闭只静掉这一路导航声呐，不改变路线、扫描提示音和剧情提示音。";
    const string BeaconTone = "选择导航声呐信标的音色：低沉是原闷咚音色，高亢是原叮声音色。只换发声样本，音量、响铃间隔、方向和距离衰减都不变。";
    const string BeaconVolume = "调节导航声呐信标的响度，范围百分之零到百分之一百，百分之一百保留原有距离衰减和节拍。调到百分之零时这一路不出声也不占声道，不会停掉其他提示音。";
    const string BeaconInterval = "设置路线声呐每两声之间的间隔，范围零点一秒到两秒，默认零点五秒。只改变重复节奏，不改变音色、音量、方向和距离衰减。";
    const string ScanEnemy = "主动扫描怪物时播放尖嘀声，用来听出正在扫描的这一类目标。关闭后仍会完成扫描和文字播报，只是不响扫怪提示音。";
    const string ScanEnemyVolume = "调节扫怪提示音的响度，范围百分之零到百分之一百，默认百分之五十，乘在原有距离衰减之上。与扫建筑、扫交互物、攻击预警等音量互相独立；关闭提示音后仍保留此数值。";
    const string ScanBuilding = "主动扫描建筑类目标时播放较低沉的闷咚声，用来听出正在扫描的这一类目标。关闭后仍会完成扫描和文字播报，只是不响扫建筑提示音。";
    const string ScanBuildingVolume = "调节扫建筑提示音的响度，范围百分之零到百分之一百，默认百分之五十，乘在原有距离衰减之上。与扫怪、扫交互物、攻击预警等音量互相独立；关闭提示音后仍保留此数值。";
    const string ScanInteract = "主动扫描交互物时播放短促的轻嗒声，用来听出正在扫描的这一类目标。关闭后仍会完成扫描和文字播报，只是不响扫交互物提示音。";
    const string ScanInteractVolume = "调节扫交互物提示音的响度，范围百分之零到百分之一百，默认百分之五十，乘在原有距离衰减之上。与扫怪、扫建筑、攻击预警等音量互相独立；关闭提示音后仍保留此数值。";
    const string Near = "锁定目标、按键播报锁定目标、接近目标或到达传送落点附近时，从目标方位播放近距离方位提示音，用来听声辨位。关闭只影响这一路近距方位提示音，不替代路线声呐、主动扫描或路标声呐。";
    const string NearVolume = "调节近距方位提示音的响度，范围百分之零到百分之一百，默认百分之五十，乘在原有距离衰减之上。与三类扫描、声呐导航、路标声呐和战斗提示音的音量互相独立。";
    // 用途说明在玩家按回车/A 查询时现取：路标声呐的世界键是可改的，菜单里的退格仍是固定返回。
    static string MarkerDescription() => BindingPrompts.MarkerDescription();
    const string MarkerVolume = "调节路标声呐的响度，范围百分之零到百分之一百，默认百分之一百。该数值乘在原有的距离衰减之上，调到百分之零时这一路不出声也不占声道；不影响正常移动或其他提示音。";
    const string Dodge = "攻击预警触发时播放的闪避提示音。能识别危险来向时，声音从相应方位传来；连续危险按原有节拍合并。关闭只停止这一路闪避提示音，不改变攻击判定、闪避窗口或其他文字播报。";
    const string DodgeTone = "选择闪避提示音的音色：自然是当前使用的短提示音样本，合成是内置的旧版合成躲音。只换音色，不改音量、响铃时机或方向。";
    const string DodgeVolume = "调节闪避提示音的响度，范围百分之零到百分之一百，默认百分之八十。与扫描、路标、击杀等音量互相独立；调到百分之零时这一路不出声，也不会抢走正在响的其他提示音。";
    const string Kill = "确认由你、技能或召唤物击杀敌人后响一次。位置可靠时，声音从被击杀敌人的方向传来；否则播放原始立体声。关闭只静掉这条独立的击杀提示音，不改变原有的击败文字播报。";
    const string KillVolume = "调节击杀提示音效的响度，范围百分之零到百分之一百，默认百分之一百。方向渲染与无方向的原始立体声都使用同一音量；调到百分之零时只关闭这一路声音。";
    const string StoryStart = "剧情开始提示音。游戏进入剧情动画并接管角色操作时，由剧情提示音组件播放这一声；只管理它的开关、音量和试听，不改变剧情播放、字幕或口述。";
    const string StoryStartVolume = "调节剧情开始提示音的响度，范围百分之零到百分之一百，默认百分之一百。与剧情结束提示音、导航和战斗提示音的音量互相独立；关闭提示音后仍保留此数值。";
    const string StoryEnd = "剧情结束提示音。剧情结束、游戏恢复角色操作时，由剧情提示音组件播放这一声；只管理它的开关、音量和试听，不改变剧情播放、字幕或口述。";
    const string StoryEndVolume = "调节剧情结束提示音的响度，范围百分之零到百分之一百，默认百分之一百。与剧情开始提示音、导航和战斗提示音的音量互相独立；关闭提示音后仍保留此数值。";

    /// <summary>
    /// 在 SettingsRegistry.Build 建完原最小根后调用；只在初始化时执行。先恢复缺项默认，
    /// 随后 SettingsRegistry.Init 会把 WkConfig 中已保存的值逐项贴回来，所以旧设置不会丢。
    /// </summary>
    internal static void Populate(SettingGroup sounds, SettingGroup battle, SettingGroup nav)
    {
        if (sounds == null) throw new ArgumentNullException(nameof(sounds));
        if (battle == null) throw new ArgumentNullException(nameof(battle));
        if (nav == null) throw new ArgumentNullException(nameof(nav));
        if (sounds.Children.Count != 1 || sounds.Children[0].Name != "战斗")
            throw new InvalidOperationException("无障碍提示音的最小根不在预期形状");
        var combat = sounds.Children[0];
        SettingDef kill = combat.Items.FirstOrDefault(d => d.Key == KillCueSettings.Key)
            ?? throw new InvalidOperationException("第三批击杀条目未注册");
        if (kill.Kind != SettingKind.Bool) throw new InvalidOperationException("击杀条目类型异常");
        combat.Items.Clear();   // 留住第三批注册的同一对象，随后按新顺序放回；不重置、不重注册。

        ResetAudioSettingsForConfigLoad();
        SoundMenuRuntime.BeginRegistration(sounds, SoundMenuPreview.Stop);

        var navigation = new SettingGroup { Name = "导航", HideItemIndex = true };
        var story = new SettingGroup { Name = "剧情", HideItemIndex = true };
        sounds.Name = "无障碍提示音";
        sounds.Children.Clear();
        sounds.Children.Add(navigation);
        sounds.Children.Add(combat);
        sounds.Children.Add(story);
        SoundMenuRuntime.RegisterGroup(navigation);
        SoundMenuRuntime.RegisterGroup(combat);
        SoundMenuRuntime.RegisterGroup(story);

        // 导航：前四项是原声呐导航的既有键；五至十二是三类扫描与近距提示的管理；
        // 十三、十四是原路标声呐的既有键。移入同一声音树后原导航辅助不再另留一份。
        var beacon = Move(nav, navigation, "nav.beacon");
        Style(beacon, "声呐导航", Beacon, SpatialBeep.PlayBeaconPreview);
        var beaconTone = Move(nav, navigation, "nav.beaconTone");
        Style(beaconTone, "声呐音色", BeaconTone, SpatialBeep.PlayBeaconPreview);
        var beaconVolume = Move(nav, navigation, "nav.beaconVolume");
        Style(beaconVolume, "声呐导航音量", BeaconVolume, SpatialBeep.PlayBeaconPreview);
        var beaconInterval = Move(nav, navigation, "nav.beaconInterval");
        Style(beaconInterval, "声呐响铃间隔", BeaconInterval, SpatialBeep.PlayBeaconPreview);

        void NavigationVolume(Core.Settings.VolumeGroup group, string name, string hint)
        {
            Audio.RouteAudio.Set(group, 50);
            var level = AddInt(navigation, "audio.navigation." + group, name + "提示音量", 50,
                () => Audio.RouteAudio.Get(group), value => Audio.RouteAudio.Set(group, value));
            Style(level, name + "提示音量", hint + "，调到零时静音。", () => Integration.Journey.Preview(group));
        }
        NavigationVolume(Core.Settings.VolumeGroup.RouteStart, "开始导航", "开始核对路线时响一次");
        NavigationVolume(Core.Settings.VolumeGroup.Turn, "转弯", "临近转弯时提示方向");
        NavigationVolume(Core.Settings.VolumeGroup.Arrival, "抵达", "确认到达路线目标时响一次");
        NavigationVolume(Core.Settings.VolumeGroup.RouteFail, "查路失败", "当前无法找到路线时响一次");

        var scanEnemy = AddBool(navigation, ScanEnemyKey, "扫怪提示音", true,
            () => SoundCueState.IsScanEnabled(ScanKind.Enemy),
            on => SoundCueState.SetScanEnabled(ScanKind.Enemy, on));
        Style(scanEnemy, "扫怪提示音", ScanEnemy, () => SpatialBeep.PlayScanPreview(ScanKind.Enemy));
        var scanEnemyVolume = Move(nav, navigation, "nav.scanVolEnemy");
        Style(scanEnemyVolume, "扫怪音量", ScanEnemyVolume, () => SpatialBeep.PlayScanPreview(ScanKind.Enemy));

        var scanBuilding = AddBool(navigation, ScanBuildingKey, "扫建筑提示音", true,
            () => SoundCueState.IsScanEnabled(ScanKind.Building),
            on => SoundCueState.SetScanEnabled(ScanKind.Building, on));
        Style(scanBuilding, "扫建筑提示音", ScanBuilding, () => SpatialBeep.PlayScanPreview(ScanKind.Building));
        var scanBuildingVolume = Move(nav, navigation, "nav.scanVolBuilding");
        Style(scanBuildingVolume, "扫建筑音量", ScanBuildingVolume, () => SpatialBeep.PlayScanPreview(ScanKind.Building));

        var scanInteract = AddBool(navigation, ScanInteractKey, "扫交互物提示音", true,
            () => SoundCueState.IsScanEnabled(ScanKind.Interact),
            on => SoundCueState.SetScanEnabled(ScanKind.Interact, on));
        Style(scanInteract, "扫交互物提示音", ScanInteract, () => SpatialBeep.PlayScanPreview(ScanKind.Interact));
        var scanInteractVolume = Move(nav, navigation, "nav.scanVolInteract");
        Style(scanInteractVolume, "扫交互物音量", ScanInteractVolume, () => SpatialBeep.PlayScanPreview(ScanKind.Interact));

        var near = AddBool(navigation, NearKey, "近距方位提示音", true,
            () => SoundCueState.NearEnabled, on => SoundCueState.SetNearEnabled(on));
        Style(near, "近距方位提示音", Near, SpatialBeep.PlayNearPreview);
        var nearVolume = AddInt(navigation, NearVolumeKey, "近距方位提示音音量", SoundCueState.DefaultNearVolume,
            () => SoundCueState.NearVolume, SoundCueState.SetNearVolume);
        Style(nearVolume, "近距方位提示音音量", NearVolume, SpatialBeep.PlayNearPreview);

        var marker = Move(nav, navigation, "nav.marker");
        Style(marker, "路标声呐", MarkerDescription, SpatialBeep.PlayMarkerPreview);
        var markerVolume = Move(nav, navigation, "nav.markerVolume");
        Style(markerVolume, "路标声呐音量", MarkerVolume, SpatialBeep.PlayMarkerPreview);

        // 战斗：沿用原攻击预警提示音的三个对象与键；击杀复用第三批注册的同一个对象，绝不再造一个开关。
        var dodge = Move(battle, combat, "battle.attackAlert");
        Style(dodge, "攻击预警提示音", Dodge, SpatialBeep.PlayDodgePreview);
        var dodgeTone = Move(battle, combat, "battle.attackAlertTone");
        Style(dodgeTone, "攻击预警提示音效", DodgeTone, SpatialBeep.PlayDodgePreview);
        var dodgeVolume = Move(battle, combat, "battle.attackAlertVolume");
        Style(dodgeVolume, "攻击预警提示音音量", DodgeVolume, SpatialBeep.PlayDodgePreview);
        Style(kill, "击杀提示音效", Kill, () => KillCueAudio.PlayPreview());
        combat.Items.Add(kill);
        var killVolume = AddInt(combat, KillVolumeKey, "击杀提示音效音量", 100,
            () => KillCueAudio.Volume, KillCueAudio.SetVolume);
        Style(killVolume, "击杀提示音效音量", KillVolume, () => KillCueAudio.PlayPreview());

        var rangeVolume = AddInt(combat, "audio.combat.rangeVolume", "攻击距离提示音量", 100,
            () => CombatFeedbackSession.RangeVolume, CombatFeedbackSession.SetRangeVolume);
        Style(rangeVolume, "攻击距离提示音量", "进入可攻击范围时的提示音。", CombatFeedbackSession.PreviewRange);

        var radar = AddBool(combat, "audio.combat.radar", "敌人雷达", true,
            () => EnemyRadarAudio.Enabled, EnemyRadarAudio.SetEnabled);
        Style(radar, "敌人雷达", "战斗中只提示扫描选中的敌人。被遮挡、超出五十米或目标失效时停止。", EnemyRadarAudio.Preview);
        var radarVolume = AddInt(combat, "audio.combat.radarVolume", "敌人雷达音量", EnemyRadarAudio.DefaultVolume,
            () => EnemyRadarAudio.Volume, EnemyRadarAudio.SetVolume);
        Style(radarVolume, "敌人雷达音量", "调节敌人雷达的响度，默认百分之八十。调到零时静音。", EnemyRadarAudio.Preview);

        // 追加到战斗辅助末尾，保留原来的菜单顺序。播报和声音可以单独开关。
        AddBool(battle, "battle.enemyHealthSpeech", "敌人血量播报", false,
            () => EnemyHealthAlerts.SpeechEnabled, on => EnemyHealthAlerts.SpeechEnabled = on);
        var health = AddBool(combat, "audio.combat.enemyHealth", "敌人血量提示音", false,
            () => EnemyHealthAlerts.Enabled, EnemyHealthAlerts.SetEnabled);
        Style(health, "敌人血量提示音", "锁定敌人剩余百分之五十和百分之二十血量时分别响一声。此处试听半血音。",
            () => EnemyHealthAlerts.Play(false, preview: true));
        var healthVolume = AddInt(combat, "audio.combat.enemyHealthVolume", "敌人血量提示音音量", EnemyHealthAlerts.DefaultVolume,
            () => EnemyHealthAlerts.Volume, EnemyHealthAlerts.SetVolume);
        Style(healthVolume, "敌人血量提示音音量", "同时调节半血和危急提示音，默认百分之五十。此处试听危急音。",
            () => EnemyHealthAlerts.Play(true, preview: true));

        // 剧情：只委托给学生 1 的约定端口/联合接线提供的端口，不在此处创建播放器或音效文件。
        var storyStart = AddBool(story, StoryStartKey, "剧情开始提示音", true,
            () => StoryCueMenu.IsEnabled(StoryMenuCue.Start),
            on => StoryCueMenu.SetEnabled(StoryMenuCue.Start, on));
        Style(storyStart, "剧情开始提示音", StoryStart, () => StoryCueMenu.Preview(StoryMenuCue.Start));
        var storyStartVolume = AddInt(story, StoryStartVolumeKey, "剧情开始提示音音量", 100,
            () => StoryCueMenu.Volume(StoryMenuCue.Start), v => StoryCueMenu.SetVolume(StoryMenuCue.Start, v));
        Style(storyStartVolume, "剧情开始提示音音量", StoryStartVolume, () => StoryCueMenu.Preview(StoryMenuCue.Start));
        var storyEnd = AddBool(story, StoryEndKey, "剧情结束提示音", true,
            () => StoryCueMenu.IsEnabled(StoryMenuCue.End),
            on => StoryCueMenu.SetEnabled(StoryMenuCue.End, on));
        Style(storyEnd, "剧情结束提示音", StoryEnd, () => StoryCueMenu.Preview(StoryMenuCue.End));
        var storyEndVolume = AddInt(story, StoryEndVolumeKey, "剧情结束提示音音量", 100,
            () => StoryCueMenu.Volume(StoryMenuCue.End), v => StoryCueMenu.SetVolume(StoryMenuCue.End, v));
        Style(storyEndVolume, "剧情结束提示音音量", StoryEndVolume, () => StoryCueMenu.Preview(StoryMenuCue.End));
    }

    /// <summary>
    /// 声音菜单专用复位：旧开关/音量仍写回各自模块的唯一真值。清掉配置键或坏配置不走 Apply 时得到出厂值；
    /// 随后正常加载的已保存值会逐项覆盖，因此“缺项默认”和“旧值保留”同时成立。
    /// </summary>
    static void ResetAudioSettingsForConfigLoad()
    {
        SoundCueState.ResetForConfigLoad();
        KillCueSettings.ResetForConfigLoad();
        KillCueAudio.ResetVolumeForConfigLoad();
        EnemyHealthAlerts.SpeechEnabled = false;
        EnemyHealthAlerts.SetEnabled(false);
        EnemyHealthAlerts.SetVolume(EnemyHealthAlerts.DefaultVolume);
        EnemyRadarAudio.SetEnabled(true);
        EnemyRadarAudio.SetVolume(EnemyRadarAudio.DefaultVolume);
        NavigationBeacon.SetEnabled(true);
        SpatialBeep.SetBeaconTone(0);
        SpatialBeep.SetBeaconVolume(100);
        NavigationBeacon.SetBeaconIntervalMs(500);
        SpatialBeep.SetScanVolume(ScanKind.Enemy, 50);
        SpatialBeep.SetScanVolume(ScanKind.Building, 50);
        SpatialBeep.SetScanVolume(ScanKind.Interact, 50);
        WaypointSonar.SetEnabled(true);
        WaypointSonar.SetVolume(100);
        AttackAlertMonitor.SetEnabled(true);
        SpatialBeep.SetDodgeTone(0);
        SpatialBeep.SetDodgeVolume(SpatialBeep.DefaultDodgeVolume);
        StoryCueMenu.ResetFallbackForConfigLoad();
    }

    static SettingDef Move(SettingGroup from, SettingGroup to, string key)
    {
        var d = from.Items.FirstOrDefault(x => x.Key == key)
            ?? throw new InvalidOperationException("找不到既有提示音设置 " + key);
        from.Items.Remove(d);
        to.Items.Add(d);
        return d;
    }

    static void Style(SettingDef d, string name, string description, Action preview)
    {
        d.Name = name;
        if (d.Kind == SettingKind.Bool)
        {
            d.OnText = "开启";
            d.OffText = "关闭";
        }
        d.PreviewAction = preview;
        SoundMenuRuntime.Describe(d, description);
    }

    static void Style(SettingDef d, string name, Func<string> description, Action preview)
    {
        d.Name = name;
        if (d.Kind == SettingKind.Bool)
        {
            d.OnText = "开启";
            d.OffText = "关闭";
        }
        d.PreviewAction = preview;
        SoundMenuRuntime.Describe(d, description);
    }

    static SettingDef AddBool(SettingGroup group, string key, string name, bool defaultValue,
        Func<bool> read, Action<bool> write)
    {
        var d = new SettingDef
        {
            Key = key, Name = name, Kind = SettingKind.Bool, DefaultBool = defaultValue,
            OnText = "开启", OffText = "关闭", ReadBool = read, ApplyBool = write,
        };
        group.Items.Add(d);
        return d;
    }

    static SettingDef AddInt(SettingGroup group, string key, string name, int defaultValue,
        Func<int> read, Action<int> write)
    {
        var d = new SettingDef
        {
            Key = key, Name = name, Kind = SettingKind.Int,
            DefaultInt = defaultValue, Min = 0, Max = 100, Step = 1, Unit = "%",
            ReadInt = read, ApplyInt = write,
        };
        group.Items.Add(d);
        return d;
    }
}
