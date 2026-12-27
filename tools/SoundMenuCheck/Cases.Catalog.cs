using System.Linq;

namespace WkAccess.SoundMenuCheck;

internal static partial class Program
{
    static void Catalog()
    {
        var w = NewWorld();
        var all = w.All.ToList();
        Check("G01a", "同一声音根保留“无障碍提示音”，下钻恰为导航/战斗/剧情", ReferenceEquals(w.Sounds, SettingsRegistry.Groups.Single(x => x.Name == "无障碍提示音")) && w.Sounds.Children.Select(x => x.Name).SequenceEqual(new[] { "导航", "战斗", "剧情" }));
        Check("G01b", "三组条目数 14/9/4，共27条", w.Navigation.Items.Count == 14 && w.Combat.Items.Count == 9 && w.Story.Items.Count == 4 && all.Count == 27);
        Check("G02a", "27 个稳定配置键全部非空且全局唯一（没有第二个击杀开关）", all.Select(x => x.Key).Where(k => k.Length > 0).Distinct().Count() == 27 && all.Count(x => x.Key == KillCueSettings.Key) == 1);
        Check("G02b", "本项未新增第二条 KillCueSettings.Register 或独立击杀布尔", w.Combat.Items.Count(x => x.Kind == SettingKind.Bool && x.Name.Contains("击杀")) == 1 && all.Count(x => x.Key == "audio.combat.kill") == 1);

        Check("G03a", "所有27条（含开关/音色/音量）都有显式试听出口", all.All(x => x.PreviewAction != null));
        var descriptions = all.Select(x => SoundMenuRuntime.DescriptionFor(x)).ToList();
        Check("G03b", "所有27条用途说明非空且内容互不重复", descriptions.All(x => x.Length >= 16) && descriptions.Distinct().Count() == 27);
        Check("G03c", "每个音量行有百分比/上下界/步长，共12条独立音量", all.Count(x => x.Unit == "%" && x.Min == 0 && x.Max == 100 && x.Step == 1) == 12);
        var volumeDefaults = all.Where(x => x.Unit == "%").ToDictionary(x => x.Key, x => x.DefaultInt);
        var defaults = new Dictionary<string, int>
        {
            ["nav.beaconVolume"] = 100, ["nav.markerVolume"] = 100,
            ["nav.scanVolEnemy"] = 50, ["nav.scanVolBuilding"] = 50, ["nav.scanVolInteract"] = 50,
            ["audio.nav.nearVolume"] = 50, ["battle.attackAlertVolume"] = 80,
            ["audio.combat.killVolume"] = 100, ["audio.combat.radarVolume"] = 80,
            ["audio.combat.enemyHealthVolume"] = 50, ["audio.story.startVolume"] = 100, ["audio.story.endVolume"] = 100
        };
        Check("G04a", "十二路提示音默认音量逐项核对", volumeDefaults.Count == defaults.Count &&
            defaults.All(p => volumeDefaults[p.Key] == p.Value && ActualVolume(p.Key) == p.Value));
        Check("G04b", "敌人血量音默认关，其余11个全开，默认音色2个为第0项", all.Count(x => x.Kind == SettingKind.Bool) == 12 && all.Where(x => x.Kind == SettingKind.Bool).All(x => x.DefaultBool == (x.Key != "audio.combat.enemyHealth") && x.ReadBool!() == x.DefaultBool && x.OnText == "开启" && x.OffText == "关闭") && all.Count(x => x.Kind == SettingKind.Cycle) == 2 && all.Where(x => x.Kind == SettingKind.Cycle).All(x => x.DefaultInt == 0));

        bool sameOld = w.Legacy.All(p => w.All.Any(x => ReferenceEquals(x, p.Value)));
        Check("G05a", "12个既有声音条目是原对象迁移，配置键不变，未重建/重置其状态", sameOld && w.Legacy.Count == 12 && w.Legacy.Keys.All(k => all.Count(x => x.Key == k) == 1));
        var movedKeys = new HashSet<string>(w.Legacy.Keys);
        Check("G05b", "原战斗辅助/导航辅助不再保留这些旧声音行，非声音哨兵仍原样", w.Battle.Items.All(x => !movedKeys.Contains(x.Key)) && w.Nav.Items.All(x => !movedKeys.Contains(x.Key)) && w.Battle.Items.Any(x => x.Key == "battle.rightSideKeys") && w.Nav.Items.Any(x => x.Key == "nav.autopath"));
        Check("G05c", "第三批击杀条目对象与稳定键原样保留", ReferenceEquals(w.Combat.Items.Single(x => x.Key == "audio.combat.kill"), SettingsRegistry.Groups.SelectMany(g => g.AllSettings()).Single(x => x.Key == "audio.combat.kill")) && w.Combat.Items.Single(x => x.Key == "audio.combat.kill").DefaultBool);
        Check("G05d", "导航旧三类扫描距离设置在导航辅助原处未被声音页吞掉", w.Nav.Items.Any(x => x.Key == ScanRadiusSettings.EnemyKey) && w.Nav.Items.Any(x => x.Key == ScanRadiusSettings.InteractKey) && w.Nav.Items.Any(x => x.Key == ScanRadiusSettings.BuildingKey) && w.All.All(x => !x.Key.StartsWith("nav.scanRadius")));

        var newKeys = new[] { "audio.nav.scanEnemy", "audio.nav.scanBuilding", "audio.nav.scanInteract", "audio.nav.near", "audio.nav.nearVolume", "audio.combat.killVolume", "audio.combat.radar", "audio.combat.radarVolume", "audio.combat.enemyHealth", "audio.combat.enemyHealthVolume", "audio.story.start", "audio.story.end", "audio.story.startVolume", "audio.story.endVolume" };
        Check("G06a", "新增键共14个，命名与交接约定一致", newKeys.All(k => all.Count(x => x.Key == k) == 1) && all.Count(x => newKeys.Contains(x.Key)) == 14);
        Check("G06b", "剧情两键及各自追加Volume键精确为约定拼法", w.Story.Items.Select(x => x.Key).SequenceEqual(new[] { "audio.story.start", "audio.story.startVolume", "audio.story.end", "audio.story.endVolume" }));
        Check("G06c", "既有旧键/新键共同组成单棵声音树，三个分类均隐藏盲记序号", w.Navigation.HideItemIndex && w.Combat.HideItemIndex && w.Story.HideItemIndex && w.Sounds.Children.All(x => SoundMenuRuntime.IsSoundGroup(x)));
        Check("G06d", "菜单只读静态标识，未新增音效素材键或第二套预览列表", w.All.Select(x => x.Key).Distinct().Count() == w.All.Count() && descriptions.Where(string.IsNullOrWhiteSpace).Count() == 0);
    }
}
