using WkAccess.A11y;
using WkAccess.BM.Battle;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

public enum SettingKind
{
    Bool,
    Int,
    Action,
    /// <summary>循环取值型（2026-10-27 加，「声呐音色」第一个用）：值是一组固定名字（"低沉"/"高亢"），
    /// <b>按回车切到下一种</b>（到最后一种再按绕回第一种），既不是"开/关"两态、也不占左右键。
    /// <para><b>念法与别的条目两样</b>（用户口径）：浏览时念「名字：当前值」（「声呐音色：当前低沉」），
    /// 切换时<b>只念新值那一个词</b>（「高亢」）、不带条目名，并且当场把新音色响一声
    /// ——见 <see cref="SettingsRegistry.CycleNext"/> 与 <see cref="SettingDef.PreviewAction"/>。</para></summary>
    Cycle,
}

/// <summary>单条设置元数据：Key、中文名、类型、默认值、读/写回调。唯一真相源（模块字段仍是运行时真值）。</summary>
public sealed class SettingDef
{
    public string Key = "";
    public string Name = "";
    public SettingKind Kind;
    // 开关
    public bool DefaultBool;
    public string OnText = "开";
    public string OffText = "关";
    public Func<bool>? ReadBool;
    public Action<bool>? ApplyBool;
    /// <summary>启动时（冷启动 / 热重载）把 WkConfig.json 里的值贴回来用的入口（2026-10-01 加）。
    /// 为空则退回 <see cref="ApplyBool"/>。分开的原因：<see cref="ApplyBool"/> 是"用户此刻按了开关"，
    /// 允许附带提示/校验（如大圣模式的"套装齐没齐 / 补丁活没活"）；而启动贴配置时人还在主菜单，
    /// 那些校验的前提不成立，会误报 —— 详见 <c>BM/Battle/DaShengMode.ApplyFromConfig</c> 的注释。</summary>
    public Action<bool>? ApplyBoolFromConfig;
    // 数值
    public int DefaultInt;
    public int Min;
    public int Max;
    public int Step = 1;
    public string Unit = "";      // "秒" / "%"
    public Func<int>? ReadInt;
    public Action<int>? ApplyInt;
    // 动作
    public Action? RunAction;

    /// <summary>「光标停到本条目上」时自动执行的动作（第 1 层，<see cref="SettingsMenu.AnnounceCurrent"/> 里调）。
    /// 目前只有「查询毛猴数量」用：↑↓ 一停上去就顺口把只数念出来，省一次回车；
    /// 回车那条路（<see cref="RunAction"/>）同时保留，想再查一遍就再按一次。
    /// 与 RunAction 分开是因为发声方式不同：选中即查要**排队**念（接在条目名后面），
    /// 回车要**抢断**念（用户此刻只想听那个数）。</summary>
    public Action? FocusAction;

    /// <summary>改开关前的**否决钩子**（2026-10-24 加，「自动转视角」用）：返回非空 = 这一下不许改，
    /// 返回值就是念给玩家听的那句话。<b>不改模块状态、不落盘、也不念"名称：开/关"</b>
    /// ——"开着却什么都不发生"比"开不成并说清原因"糟得多。
    /// 目前唯一使用者是 <c>nav.autopath</c>：声呐没开时去开它 → 只念「需开启声呐导航」、依旧是关
    /// （用户 2026-10-24 第 4 条口径）。</summary>
    public Func<bool, string?>? VetoSetBool;

    /// <summary>本条目「回车往里钻一层」时提供的明细列表（第 2 层，2026-09-25）：
    /// 非空 = 这一项不是开关/动作，而是一个列表入口（剧情线路 → 站点列表、宝箱分类 → 箱子列表）。
    /// 返回 null = 现在打不开（菜单会念「这一项现在打不开」）。</summary>
    public Func<MenuList?>? DetailProvider;

    /// <summary>第 1 层念条目时附在名字后面的实时值（如「已开 46/49」）。只在
    /// <see cref="Kind"/> 为 Action（没有自己的读写值时）需要；静态文本也行，用 Func 是为了跟着游戏状态变。</summary>
    public Func<string>? ValueProvider;

    // ── 循环取值型（<see cref="SettingKind.Cycle"/>，2026-10-27 加）────────────────────────
    /// <summary>全部取值的名字，顺序就是切换顺序。空数组 = 不是循环条目。
    /// 同一个数组供两处用：浏览时拼「：当前值」、切换时只念其中的那一个词。
    /// <b>名字是给耳朵听的，别写英文缩写</b>（这是 TTS 念出来的那句）。</summary>
    public string[] CycleValues = Array.Empty<string>();
    /// <summary>读当前下标（0 起）。</summary>
    public Func<int>? ReadCycle;
    /// <summary>写下标（0 起）。<b>只负责真改，不负责播报与试听</b>——那两件事在
    /// <see cref="SettingsRegistry.CycleNext"/> 里统一做，免得"切换成功但没声"或"念了却没改"。</summary>
    public Action<int>? ApplyCycle;
    /// <summary>切换后"顺手响一下"的试听钩子：于播报<b>同时</b>触发（2026-10-27 用户口径
    /// 「直接一起响就行」）。目前只有「声呐音色」用，响的是刚切到的那个音色。
    /// 与 <see cref="ApplyCycle"/> 解耦：试听失败/无声也不影响"已经切过去了"这件事。</summary>
    public Action? PreviewAction;
}

public sealed class SettingGroup
{
    /// <summary>AD659 第 50 项：带子组的上级栏目（如「无障碍提示音」→「战斗」）。叶子组仍只用 Items。</summary>
    public List<SettingGroup> Children = new();
    public string Name = "";
    public List<SettingDef> Items = new();
    /// <summary>递归取本组及所有子组的条目；配置文件贴值必须覆盖子组，不能只遍历最外层 Items。</summary>
    public IEnumerable<SettingDef> AllSettings() => Items.Concat(Children.SelectMany(g => g.AllSettings()));
    /// <summary>动态条目提供者：非空时用它（「剧情站点」组的条目 = 当前章节的线路，随章节变）。
    /// 静态组用 Items，两边互斥。</summary>
    public Func<List<SettingDef>>? ItemsProvider;

    /// <summary>本组「回车就直接执行」的动作：非空 = 这一组不是往下钻的列表，而是一个入口/开关。
    /// 目前只有「复查记录」用（2026-09-23 用户要求单开一条主菜单）：首页选中它按回车 → 关面板、开复查门。</summary>
    public Action? EnterAction;

    /// <summary>动态组条目为空时念的话（如「不知道现在在第几章，没法列剧情站点」）。
    /// 空 = 念通用的「这一组现在是空的」。</summary>
    public string EmptyHint = "";

    /// <summary>第 1 层念条目时**不补**「第几/共几」位置序号（默认补）。2026-10-04 用户要求：
    /// 条目自带的值本身就是"分子/分母"形状的组，补上位置就是两个分数连读
    /// （「三冬虫，0/2 1/4」——前一个是"拿了几个/有几处"，后一个是"第几件/共几件"，
    /// 听着分不出谁是谁），所以那种组翻条目只念「名字 + 值」。
    /// 目前**六个**"概览"组都置真：「本章稀罕材料概览」（"三冬虫，0/2"）、「章节宝箱概览」
    /// （"已开 46/49，还差 3 个"）、「打坐点概览」（只有一条，位置恒为 1/1 = 纯废字）、
    /// 「本章酒类概览」、「本章精魄概览」（"共14个，已获取3个，还差11个"）、
    /// 「本章珍玩概览」（"共10个，已获取3个，还差7个"）。
    /// 第 0 层组名、第 2 层明细、第 3 层动作不受它影响（明细里的数字是条目自己的编号，
    /// 见 <see cref="SettingsMenu"/> 类注释）。</summary>
    public bool HideItemIndex;

    /// <summary>本组当前的条目列表（静态组直接给 Items，动态组现算）。</summary>
    public List<SettingDef> ResolveItems() => ItemsProvider?.Invoke() ?? Items;
}

/// <summary>
/// 设置注册表：所有设置的元数据 + 唯一"改值"入口。快捷键与设置菜单都从这里改，
/// 改完统一①写模块字段（生效）②写 WkConfig.json（持久化）③播报「名称：值」。
/// </summary>
public static partial class SettingsRegistry
{
    static readonly List<SettingGroup> _groups = new();

    public static IReadOnlyList<SettingGroup> Groups => _groups;

    // 各条目静态引用（KeyBindings / SettingsMenu 直接用，避免按字符串查找）——
    // 只留"确实有代码在读"的那些句柄。
    // 2026-10-11 清理（两轮）：另有 12 个同款字段
    // （NoSkillCd / ScanAmbient / Beacon / BeaconInterval / ScanVolEnemy / ScanVolBuilding /
    //  ScanVolInteract / Marker / MarkerVolume / KeyFocusFrameSetting / TalentTwinSetting /
    //  ArrowCameraSetting）+ 5 个战斗开关句柄（OneHitKill / LockVitals / Invisible /
    //  AttackAlert / DamageSpeech）都只赋值、全仓没有任何一处读它们（读写设置一律走 SettingGroup
    //  里的条目 + WkConfig 字符串键；这几个名字以前看着"有人用"，其实是日志前缀
    //  "[AttackAlert] "/"[LockVitals] " 和注释里的同名字样命中了），已删；
    // Build() 里对应的 Bool(...)/Int(...) 调用原地保留 —— 登记条目靠的是它的副作用，不靠返回值。
    // 2026-12-11（v1.0.0）：这两个句柄的条目在玩家版不注册，字段跟着一起只留给调试版
    // （全仓没有任何一处读它们，值恒为 null）。
#if !WKA_STABLE
    public static SettingDef SummonKeeper = null!;
    public static SettingDef QueryMonkeys = null!;
#endif
    public static SettingDef DaShengMode = null!;
    public static SettingDef CombatTracker = null!;
    public static SettingDef FollowLock = null!;

    // 2026-10-03 晚（用户定）：**传送预加载不做成开关** —— 它现在是传送机制的一部分，
    // 用户面板里不再多一条；每条传送都预载，"至少等多久"由 TeleportPreloader 按距离算
    // （近距离 2 秒起、越远越久、最多 8 秒；放源失败自动退回老路子）。
    // 见 BM/Navigation/TeleportPreloader.cs。

    /// <summary>「剧情站点」组（不是设置项，是搬进面板的剧情导航入口；条目随当前章节线路变）。</summary>


    /// <summary>「复查记录」组（2026-09-23 用户要求单开一条主菜单：不跟战斗设置混在一起）。</summary>
    public static SettingGroup ReviewGroup = null!;

    /// <summary>「章节宝箱概览」组（2026-09-25：本章/战场/特殊三类箱子的开关概览与导航）。</summary>
    public static SettingGroup UiGroup = null!;

    /// <summary>「片尾报幕」组（2026-11-08 建，2026-11-28 加开关）：**三个条目**——
    /// 第一条是总开关「播报片尾演职表」（<b>默认关</b>），后两条「好结局」「坏结局」回车进该结局
    /// 演职表的段列表（再回车进段里逐条念）。**它是第 13 组、也是最后一组**
    /// （用户要求排在「键位设置」后面）。</summary>
    public static SettingGroup EndCreditsGroup = null!;

    // 2026-10-11 清理：这里原来还有三个句柄——KeyFocusFrameSetting（键盘焦点框，见 KeyFocusFrame）、
    // TalentTwinSetting（修行页键盘焦点，见 KeyFocusReclaim.TwinEnabled）、ArrowCameraSetting
    // （方向键转镜头，见 CameraTurnKeys）——三个都只赋值、全仓没人读（各模块自己读 Enabled 真值），
    // 已删；Build() 里那三行 Bool(...) 原地保留（条目仍照常出现在「界面显示」组里）。

    public static void Init()
    {
        Build();

        // 2026-09-23（用户定稿）：**热重载不复位设置**，冷启动与 Ctrl+F5 走同一条路 ——
        // 先把 WkConfig.json 读进来，再按文件里的值贴回各模块字段。
        //
        // 为什么不需要区分"冷启动"和"热重载"：改设置的唯一入口是 SetBool / SetInt
        // （组合键与面板共用同一条路），它每次都会立刻 Save() 落盘，
        // 所以"内存里的值"和"文件里的值"永远一致 —— 热重载等于照文件再贴一遍，
        // 贴完还是用户最后设定的那个状态，既不会分叉，也没什么可复位的。
        //
        // 历史：2026-09-23 早先曾按用户要求加过"热重载复位为默认值"（用 AppDomain 标记区分两者），
        // 同日用户要求撤掉。想恢复默认值就直接改 / 删 WkConfig.json。
        WkConfig.Load();
        MigrateAssistSettings();

        foreach (var g in _groups)
            foreach (var d in g.AllSettings())
                ApplyLoaded(d);

#if WKA_STABLE && !WKA_DEV_PERF
        // 玩家版自检（2026-12-10）：「界面显示」整组没有注册（见 Build() 里那段 `#if`），四个模块字段
        // 走自己的默认值 true → 恒为开。这里只留一行日志当证据，改不了任何值（玩家版也没有能改的入口）。
        A11yLog.Info("[SettingsRegistry] 界面显示四项恒开（玩家版无该组、无配置键）："
            + $"焦点框={KeyFocusFrame.Enabled} 修行页键盘焦点={KeyFocusReclaim.TwinEnabled} "
            + $"方向键转镜头={CameraTurnKeys.Enabled} 视角回中={CameraTurnKeys.RecenterEnabled}");
#endif

        // 键位表：配置文件读进来之后贴一次改键值（2026-10-11）。必须在这一步、不在键位表装配那一刻——
        // 装配发生在 WkConfig.Load 之前，那时文件里的值还没读进来。
        KeyConfig.Apply();

        // 自动转视角（2026-10-24）：贴完配置做一次收尾校验——它在「导航辅助」里排在声呐**前面**，
        // 贴值那一刻声呐还是默认值（关），在条目自己的回调里校验会把"两个都开着"的存档误关掉。
        // 这里等全部贴完再看一眼：声呐没开 → 自动转视角本次维持关闭（用户第 3 条口径）。


        A11yLog.Info("[SettingsRegistry] 已应用 WkConfig.json（冷启动与热重载同一条路）");
    }

    /// <summary>
    /// AD659 第三批第 50 项的最小 F3 入口：只建「无障碍提示音 → 战斗 → 击杀提示音效」这一条路径。
    /// 条目由独立注册函数 KillCueSettings.Register 登记，沿用 SettingDef.Bool / SettingsRegistry 的
    /// Apply + WkConfig + 播报通道；不含第 41 项的完整声音管理页，不搬动原有「战斗辅助」条目。
    /// </summary>
    static SettingGroup BuildKillCueMenu()
    {
        KillCueSettings.ResetForConfigLoad();
        var combat = new SettingGroup { Name = "战斗", HideItemIndex = true };
        KillCueSettings.Register(combat);
        var sounds = new SettingGroup { Name = "无障碍提示音" };
        sounds.Children.Add(combat);
        return sounds;
    }

    static void Build()
    {
        // 2026-09-23 M2：不用 `_built` 早退，改成**每次都先清空再重建**——
        // 这样新加的条目（如三类扫描音量）不会因为任何"建过就不再建"的旧标记而注册不上。
        // 重建很便宜（几个对象），且 SettingsMenu 每次都是现读 Groups（不缓存），所以安全。
        _groups.Clear();

        var battle = new SettingGroup { Name = "战斗辅助" };
        var nav = new SettingGroup { Name = "导航辅助" };

        // 2026-12-11 **正式版 v1.0.0：四样不花哨的东西不再进玩家版**（用户原话：「正式版的 MOD 不需要
        // 秒怪的功能，其他的可以保留」→ 追加「群殴模式和查询毛猴数量也不要了，正式版不需要这么花哨」
        // → 再追加「隐身这个功能正式版也不需要了」）。
        // 做法仍是**编译期排除**（`#if !WKA_STABLE`）：玩家版与"仅 F4"那一档都没有这四条，
        // 完整调试版照旧保留。删掉这四条后「战斗辅助」由 14 条变 10 条，**后面各条全部前移**
        // （无敌 1 … 跟随锁定怪物 10）——老玩家靠"第几条"记路会错一格，更新日志里已写明。
#if !WKA_STABLE
        Bool(battle, "battle.oneHitKill", "秒怪", false,
            () => BattleDamageMonitor.OneHitKillEnabled, BattleDamageMonitor.SetOneHitKill);
#endif
        // 隐身（2026-08-16 用户需求）——**同日追加：正式版也不要了**（「隐身这个功能正式版也不需要了」），
        // 与上面三样同款：`#if !WKA_STABLE` 编译期排除，整个 BM\Battle\InvisibleMonitor.cs 一起不编。
#if !WKA_STABLE
        Bool(battle, "battle.invisible", "隐身", false,
            () => InvisibleMonitor.InvisibleEnabled, InvisibleMonitor.SetInvisible);
#endif
        // 群殴模式（2026-09-24 用户需求，A 方案）：开着 = 自己召唤出来的身外身法毛猴不会「时间到」消失，
        // 直到关掉开关（关掉即按游戏自己的消失流程收回）。只按寿命，不改数值、不自动补召。
        // 注意：这里的字段名与本类同名的类会冲突，所以下面的回调写全名 global::WkAccess.BM.Battle.SummonKeeper。
        // **2026-12-11 起玩家版（WKA_STABLE）不注册这两条**（连同 BM\Battle\SummonKeeper.cs 整份不编译）。
#if !WKA_STABLE
        SummonKeeper = Bool(battle, "battle.summonKeeper", "群殴模式", false,
            () => global::WkAccess.BM.Battle.SummonKeeper.Enabled,
            global::WkAccess.BM.Battle.SummonKeeper.SetEnabled);
        // 查询毛猴数量（2026-09-24 用户需求）：**紧跟「群殴模式」下一行**——查的就是它的数。
        // 由来：原来想知道"我现在几只"只能按 Ctrl+F5 热重载、靠「已接管N只毛猴」那句反推，
        // 等于拿热重载的副作用当查询用。现在菜单里选中它按回车，当场念出只数。
        // Action 条目：不读值不落盘（WkConfig 里不会多出垃圾键），回车 → SummonKeeper 去游戏线程清点。
        // 名字用动词开头（「查询…」），因为第 1 层里 Action 条目不会额外念"回车执行"这几个字，
        // 名字本身得让人听出"这条是要按回车的"。
        QueryMonkeys = Run(battle, "battle.queryMonkeys", "查询毛猴数量",
            global::WkAccess.BM.Battle.SummonKeeper.QueryCountForMenu);
        // 光标停上去就自动念一遍（省一次回车）；播报接在条目名后面，不抢断。
        QueryMonkeys.FocusAction = global::WkAccess.BM.Battle.SummonKeeper.QueryCountOnFocus;
#endif
        Bool(battle, "battle.attackAlert", "攻击预警提示音", true,
            () => AttackAlertMonitor.Enabled, AttackAlertMonitor.SetEnabled);
        // 攻击预警提示音效（2026-12-05 用户需求，原话：「在 MOD 的设置菜单里，攻击预警提示音的下面多出一个
        // 项目，叫：攻击预警提示音效，里面可以选择两个音效，一个叫合成，就是老版本的那个音效，另一个叫自然，
        // 就是现在用的这个」）：
        //   · **自然** = 现在这版 1224.wav（默认）；**合成** = 2026-10-13 换 1224 之前老版本那颗合成"躲"音
        //     （`SpatialBeep._pingDodge`，2026-08-22 起就在代码里、一直当兜底，一个字节没改过）。
        //   · **紧跟在「攻击预警提示音」后面**（读起来就是 开关 → 音色 → 音量，与「导航辅助」组里
        //     「声呐导航 → 声呐音色 → 声呐导航音量」同一形状）；代价是音量条起后面各条序号 +1：
        //     本条 = 第 9；音量 9→10；伤害播报 10→11；环境生物扫描 11→12；战斗追踪 12→13；跟随锁定 13→14。
        //     这是 2026-12-05 用户明确要求的插队，**别当失误改回末尾**（老规矩"新条目加末尾"见下面几处注释）。
        //   · 口径照 2026-10-27「声呐音色」那一版：浏览时念「攻击预警提示音效：当前自然」，回车只念新音色名
        //     （「合成」）并当场响一声；**只换样本**——音量条（battle.attackAlertVolume）、共享声道、
        //     响铃时机一个字不动，所以换音色绝不会把调好的音量弄失效。
        var attackTone = Cycle(battle, "battle.attackAlertTone", "攻击预警提示音效", 0,
            new[] { "自然", "合成" },
            () => SpatialBeep.DodgeTone, SpatialBeep.SetDodgeTone);
        attackTone.PreviewAction = () => SpatialBeep.PlayDodgePreview();
        // 注册时保持在攻击预警音色下方。声音菜单沿用此项，旧配置优先。
        Int(battle, "battle.attackAlertVolume", "攻击预警提示音音量",
            SpatialBeep.DefaultDodgeVolume, 0, 100, 1, "%",
            () => SpatialBeep.DodgeVolume, v => SpatialBeep.SetDodgeVolume(v));
        // 2026-12-13（v1.5.0）：默认值跟着用户实机那套走 —— 他 WkConfig.json 里 `battle.damageSpeech`
        // 是 false（伤害播报太吵，自己关了），这里默认值跟着改成 false。模块字段
        // （BattleSpeaker.Enabled）同步改成 false，因为读不到配置时贴的是字段默认值、不是这个默认值。
        Bool(battle, "battle.damageSpeech", "造成伤害提示", false,
            () => BattleSpeaker.Enabled, BattleSpeaker.SetEnabled);
        Bool(battle, "battle.receivedSpeech", "受到伤害提示", false,
            () => BattleSpeaker.ReceivedEnabled, BattleSpeaker.SetReceivedEnabled);
        Bool(battle, "battle.weakAuto", "自动弱点瞄准", false,
            () => CombatFeedbackSession.Automatic, CombatFeedbackSession.SetAutomatic);
        Bool(battle, "battle.range", "攻击距离提示音", false,
            () => CombatFeedbackSession.Range, CombatFeedbackSession.SetRange);
        Bool(nav, "battle.scanAmbient", "环境生物扫描", false,
            () => EnvironmentScanner.ScanAmbientCreatures, EnvironmentScanner.SetScanAmbient);
        // 战斗追踪（2026-10-08 用户需求）：**加在最后**（当时第 11 条；2026-10-13 插音量、2026-12-05
        // 再插音色之后现在是第 13 条），前面各条的位置一个不动
        // ——盲人靠"第几条"记路径，插队等于把肌肉记忆全打乱。
        // 开着 = 进战斗且战场上找得到 Boss 时，每 3 秒报一次 Boss 的方位和距离（「灵虚子，右前方，12米」）。
        // 它替代的是 NavMenu 原来那条"锁怪雷达"（2026-10-08 撤）：那条想报方位就必须先锁一只怪，
        // 而一锁怪 mod 就连带起导航；用户要的只是"打 Boss 时自己知道 Boss 在哪"。
        // 本开关只读扫战场，不装锁槽、不起导航、不动锁定状态（"\"/G 那两条按键播报也没碰）。
        // 没做快捷键：不跟"\"、G 抢键，也免得战斗中误触。实现见 BM\Battle\CombatTracker.cs。
        // 注意：这里的字段名与本类同名的类会冲突，所以下面的回调写全名 global::WkAccess.BM.Battle.CombatTracker。
        CombatTracker = Bool(battle, "battle.combatTracker", "战斗追踪", true,
            () => global::WkAccess.BM.Battle.CombatTracker.Enabled,
            global::WkAccess.BM.Battle.CombatTracker.SetEnabled);
        // 2026-12-13（v1.5.0）：默认值 true（用户实机那条是开的；字段默认值同步改了）。
        // 跟随锁定怪物（2026-10-27 用户需求；计划与口径定稿 docs\跟随锁定怪物-计划-20261027.md）：
        // **紧跟「战斗追踪」之后**（本组第 14 条；2026-12-05 上面插了「攻击预警提示音效」，从 13 挪到 14），
        // 前面各条的位置一个不动。
        // 开着 = 游戏的原生锁定锁上任何一只活着的敌人就跟住它；游戏把锁拿走了念一句「锁定丢失」，
        // 它一恢复成"能锁"就替玩家把原生锁定挂回去（念「锁定成功」）；玩家自己解的静默收工。
        // 与强行锁定（mod 锁槽 + 带路导航）**完全无关**：不武装它、也不受它影响。
        // **全程不轮询**（用户明确口径）：回锁只由"目标的状态层变化"与"玩家扫到它"两处触发。
        // 开关打开那一刻如果正锁着一只，立刻开始跟。实现见 BM\Battle\FollowLock.cs。
        // 注意：这里的字段名与本类同名的类会冲突，所以回调写全名 global::WkAccess.BM.Battle.FollowLock。
        FollowLock = Bool(battle, "battle.followLock", "跟随锁定怪物", true,
            () => global::WkAccess.BM.Battle.FollowLock.Enabled,
            global::WkAccess.BM.Battle.FollowLock.SetEnabled);
        // 右侧跳跃翻滚（2026-12-14 用户需求）：开着 = 键盘右侧那对 Shift / Ctrl 顶上
        // 左Shift（疾奔）/ 左Ctrl（跳跃）；关着 = 一个字节都不注入（等于功能整个不存在）。
        // **放在「战斗辅助」最后一条**，默认关闭——右侧那两个键不是每个玩家都想动，得自己去开。
        // 加在末尾不动任何人：老条目序号一个没变，只是玩家版这一组由 10 条变 11 条。
        // 做法见 A11yMod\RightSideKeys.cs（照 J/K 那套订游戏事件、按下注入、松开收回，零轮询）。
        Bool(battle, "battle.rightSideKeys", "右侧跳跃翻滚", false,
            () => RightSideKeys.Enabled, RightSideKeys.SetEnabled);
        // 2026-12-13（v1.5.0）：默认值 true（用户实机那条是开的；字段默认值同步改了）。
        // Keep the existing preference even if sonar is muted or combat suspends steering.
        Bool(nav, "nav.autopath", "自动转视角", true,
            () => Core.Settings.RouteOptions.Align, on => Core.Settings.RouteOptions.Align = on);

        // 2026-12-13（v1.5.0）：默认值改成 true（用户实机那条是开的，导航一进游戏就有声呐）。
        // 模块字段 NavigationBeacon._enabled 同步改成 true。
        Bool(nav, "nav.beacon", "声呐导航", true,
            () => NavigationBeacon.IsEnabled, NavigationBeacon.SetEnabled);

        // 声呐音色（2026-10-27 用户需求）：两种音色自己切——「低沉」= 现在这版「扫建筑」闷咚（默认），
        // 「高亢」= 2026-10-23 之前那版 ypdh.wav（老玩家点名要回来）。
        // 为什么要有：玩家反馈里两头都有——一些老玩家喜欢以前那个高亢的；另一些要直播黑猴，
        // 嫌以前那个太吵。所以两种都留着、自己切，而不是替谁做决定。
        // 口径（用户逐条确认）：
        //   ① **紧跟在「声呐导航」后面**（用户原话"就在声呐导航后面"），成为本组第 3 条；
        //      代价是音量/间隔/三条扫描音量/路标声呐那几条的序号各 +1，用户知情并接受。
        //   ② 浏览时念「声呐音色：当前低沉」，回车切到另一种、**只念新音色名**（「高亢」）并同时响一声。
        //   ③ **只管「声呐导航」这一路**：路标声呐（lubiao.wav）一个字不动——它是主动扫才响几声，
        //      跟"一直响、嫌吵"不是一回事，混用只会听混。
        //   ④ 「声呐导航」关着也能切、也能试听（音色是纯偏好，不依赖声呐开着）；切完立刻落盘。
        //   ⑤ **就两种，按一下切过去、再按一下切回来**。
        //   ⚠ 切换只换"喂给播放器的那份样本"，音量系数（nav.beaconVolume）与响铃间隔（nav.beaconInterval）
        //     都在这份样本之外（SpatialBeep.PlaySampleDedicated / NavigationBeacon.Update），
        //     所以换音色绝不会把这两条调好的设置弄失效——这正是用户特别点出的那个坑。
        var beaconTone = Cycle(nav, "nav.beaconTone", "声呐音色", 0,
            new[] { "低沉", "高亢" },
            () => NavigationBeacon.BeaconTone, NavigationBeacon.SetBeaconTone);
        beaconTone.PreviewAction = () => SpatialBeep.PlayBeaconPreview();

        // 声呐导航音量（2026-10-23 用户要求补）：这一路此前**没有**音量条，只有写死的距离地板 0.14
        // ——玩家嫌吵只能整个关掉。现在补上，口径与后面几条音量完全一致：0~100、乘在距离衰减之上、
        // 0 = 彻底静音（此时连声道都不占）。
        // **位置按用户 2026-10-23 拍板紧跟在「声呐导航」后面**（开关 → 音量 → 响铃间隔，读起来顺）：
        // 这是对"新条目一律追加在组尾"那条老规矩的一次**有意破例**，代价是后面五条的序号各 +1
        // （扫怪/扫建筑/扫交互物音量、路标声呐、路标声呐音量）。用户知情并接受。
        // 2026-10-27：「声呐音色」又插进了开关与它之间（成为第 3 条），这里变第 4 条，用户当次拍板。
        Int(nav, "nav.beaconVolume", "声呐导航音量",
            100, 0, 100, 1, "%",
            () => NavigationBeacon.BeaconVolume, NavigationBeacon.SetBeaconVolume);
        Int(nav, "nav.beaconInterval", "声呐响铃间隔",
            500, 100, 2000, 100, "秒",
            () => NavigationBeacon.BeaconIntervalMs, NavigationBeacon.SetBeaconIntervalMs);

        // 三类扫描音量（2026-09-23 M2，计划 §5.3）：乘在已有的距离衰减之上，三类互不影响；
        // 调到 0 = 该类彻底静音（其余两类照旧）。
        Int(nav, "nav.scanVolEnemy", "扫怪音量",
            50, 0, 100, 1, "%",
            () => SpatialBeep.ScanVolumeEnemy, v => SpatialBeep.SetScanVolume(ScanKind.Enemy, v));
        Int(nav, "nav.scanVolBuilding", "扫建筑音量",
            50, 0, 100, 1, "%",
            () => SpatialBeep.ScanVolumeBuilding, v => SpatialBeep.SetScanVolume(ScanKind.Building, v));
        Int(nav, "nav.scanVolInteract", "扫交互物音量",
            50, 0, 100, 1, "%",
            () => SpatialBeep.ScanVolumeInteract, v => SpatialBeep.SetScanVolume(ScanKind.Interact, v));

        // 路标声呐（2026-10-09 用户需求，设计与逐条口径见 docs/路标声呐-实施计划.md）：
        // 把"刚扫到的那个目标"挂上声呐——不锁定、不规划路线，只是那个目标身上持续响方位声，
        // 节拍随距离（≤3 米 0.3 秒/声，远端 1 秒/声）。**加在「导航辅助」组最后两条**，
        // 前面五条（声呐导航 / 声呐响铃间隔 / 三个扫描音量）位置一个不动 —— 盲人靠"第几条"
        // 记路径，插队等于把肌肉记忆全打乱。
        //   ① 总开关 nav.marker：**默认关**（用户口径）。关着时退格/手柄 LT 照旧走原来的路，
        //      这一路整个不工作；开着时退格/LT 才是"暂时开关"（运行时状态，不落盘）。
        //   ② 音量 nav.markerVolume：0~100 默认 100。**与三条扫描音量同款**——乘在距离衰减之上的
        //      系数：这一路响度照旧随距离衰减（每米 −6%）。这一天这条口径改了三回：先按实机
        //      "远距离听不清"改成远近一样响（`SetTargetFlat`）→ 玩家反馈「音量随距离衰减是空间感的
        //      一大因素」→ **整支撤掉、改回衰减曲线** → 用户再提议"把音效调尖点好让远处听见"
        //      （量下来是反效果：这颗音效一半能量已在 10–16 kHz）→ 最终改成**抬最轻档 0.15→0.30
        //      ＋不叠"越远越闷"那道额外压低**（两处都在 SpatialBeep 里，只影响这一路：
        //      8 米以内一字未变，150 米外响 3.3 倍，远近落差仍在）。
        //      用户明确**不要"响铃间隔"那一条**：节拍是算出来的（随距离），不是设的。
        // 2026-12-13（v1.5.0）：默认值改成 true（用户实机那条是开的；临时开关仍要玩家自己按退格/LT）。
        // 模块字段 WaypointSonar.Enabled 同步改成 true。
        Bool(nav, "nav.marker", "路标声呐", true,
            () => WaypointSonar.Enabled, WaypointSonar.SetEnabled);
        Int(nav, "nav.markerVolume", "路标声呐音量",
            100, 0, 100, 1, "%",
            () => WaypointSonar.Volume, WaypointSonar.SetVolume);

        // 简易交互（2026-12-12 建为"宝箱任意角度交互"，2026-12-13 用户要求扩到建筑/交互物并改名）：
        // 走近任何一个交互物（进它自己的可激活区）就把这只物件的交互判定角度改成 360°
        // （宝箱/棺材原本 120°、土地庙 150°、门 180°），之后走到够得着的地方任何方向都能按。
        // **距离判定一个字不动**——路线本来就能把人领到物件边，卡人的是"正对"。
        // 关掉当场把原角度写回去，不用重启游戏。
        // 配置 ID 保持 nav.chestReach（v1.5.0 已发布，改 ID 会让玩家存过的"关"失效）。
        // **加在「导航辅助」组最后一条**（新条目追加在组尾，不动前面任何一条的序号）。
        Bool(nav, "nav.chestReach", "简易交互", true,
            () => Core.Settings.RouteOptions.Easy, on => Core.Settings.RouteOptions.Easy = on);

        // 第59项：三类主动扫描距离。追加在导航辅助组尾，旧条目序号不动；
        // 只登记三个 Cycle，不在这个共用入口发起任何扫描或读取玩家输入。
        ScanRadiusSettings.Register(nav);

        // 2026-10-03 晚（用户定）：传送预加载**不做成设置项**——它已经是传送机制的一部分，
        // 「导航辅助」组里不再多一条。**每条传送都预载**（2026-10-10 用户改：不再"远距才预载、
        // 近距跳过"——"距离近"不等于"地在那儿"），"至少等多久"由 TeleportPreloader 按距离算
        // （近距离 2 秒起、越远越久、最多 8 秒）；放源失败自动退回老路子、异常自动兜底撤源。
        // 前一天那轮"传送预加载探针"的实机数据就是它的依据：放源确实能把 4 公里外那一片地拉起来
        // （一次最多 180 块），而撤源会把它卸回去，所以顺序必须是"先加载、再搬人、落地后才撤"。
        // 实现见 BM/Navigation/TeleportPreloader.cs。

        _groups.Add(battle);
        RegisterAssists();
        Bool(nav, "nav.ahead", "前方危险提示", true,
            () => Core.Settings.RouteOptions.Ahead, v => Core.Settings.RouteOptions.Ahead = v);
        _groups.Add(nav);
        // AD659 第 50 项：只加这一个带子组的新顶层栏目，排在原首页“战斗辅助/导航辅助”之后，
        // 原各组的相对顺序不动。后续第 41 项可在此栏目下继续复用 KillCueSettings.Register 的稳定键。
        var soundRoot = BuildKillCueMenu();
        _groups.Add(soundRoot);
        // AD659 第41项：在第三批同一根下补全导航/战斗/剧情。先建最小根再由本组注册；旧键对象与值原样沿用。
        SoundMenuSettings.Populate(soundRoot, battle, nav);

        ReviewGroup = new SettingGroup
        {
            Name = "复查记录",
            EnterAction = SettingsMenu.OpenReview,
        };
        _groups.Add(ReviewGroup);
        var system = new SettingGroup { Name = "读屏与性能" };
        system.Items.Add(new SettingDef { Key = "reader.inspect", Name = "读屏自检", Kind = SettingKind.Action,
            RunAction = () => A11yTolk.Speak("当前读屏，" + A11yTolk.CurrentReader(), true, true) });
        system.Items.Add(new SettingDef { Key = "reader.intro", Name = "使用说明", Kind = SettingKind.Action,
            RunAction = () => A11yTolk.Speak("剧情与收集可查看进度、导航或寻路。在游戏原生设置中更改模组按键。在模组设置中调整音效、复查记录。方向键浏览，确认键进入，退格返回。", true, true) });
        system.Items.Add(new SettingDef { Key = "performance.current", Name = "当前帧率", Kind = SettingKind.Action,
            RunAction = FpsSpeaker.SpeakCurrent });
        Bool(system, "performance.realtime", "实时帧率播报", false,
            () => FpsSpeaker.Realtime, v => FpsSpeaker.Realtime = v);
        system.Items.Add(new SettingDef { Key = "performance.results", Name = "最近性能测试", Kind = SettingKind.Action,
            RunAction = global::WkAccess.A11yMod.PerformanceResult.SpeakLast });
        _groups.Add(system);

        // 「章节宝箱概览」（2026-09-25 用户需求）：这一回还剩几个箱子没开、剩下的在哪。
        // **加在最后（第 5 条）**，不动前面四条的位置——盲人靠"第几条"记路径，插队等于把肌肉记忆全打乱。
        // 条目 = 三个分类（本章宝箱／战场宝箱／特殊宝箱），回车进箱子列表 → 回车「导航／传送」。
        // 数据与右键扫描同源同口径（EnvironmentScanner.IsInteractDone：持久状态 1/3 = 已开），
        // 所以概览说"已开"的箱子，右键扫描一定会念【已激活】，不会互相打架（详见 ChestOverview 类注释）。
#if !WKA_STABLE || WKA_DEV_PERF
        UiGroup = new SettingGroup { Name = "界面显示" };
        Bool(UiGroup, "ui.keyFocusFrame", "键盘焦点框", true,
            () => KeyFocusFrame.Enabled, KeyFocusFrame.SetEnabled);
        // 「修行页键盘焦点」（2026-10-03）：修行页 GP/KB 双树的孪生翻译 + 键盘侧方向键注册，
        // 默认开着（父开关关着时它没作用）。
        // 单独一条是为了万一这页还有怪状态，能在设置菜单里一句话关掉这一页的处理，别的页面不受影响。
        Bool(UiGroup, "ui.talentTwin", "修行页键盘焦点", true,
            () => KeyFocusReclaim.TwinEnabled, KeyFocusReclaim.SetTwinEnabled);
        // 「方向键转镜头」（2026-10-04 用户需求）：游戏内战斗主界面里 ←→ = 左右转镜头、↑↓ = 抬头低头，
        // 按住连续转、松手就停（机制、守卫、排查判据见 A11yMod/CameraTurnKeys.cs 的类注释）。
        // 单开一条是为了万一它在某个页面里乱转，能在菜单里一句话关掉（关掉即"方向键在游戏里什么也不做"，
        // 与加这个功能之前完全一致）。放在「界面显示」这一组（该组里两条也都是键盘/输入相关的）。
        Bool(UiGroup, "ui.arrowCamera", "方向键转镜头", true,
            () => CameraTurnKeys.Enabled, CameraTurnKeys.SetEnabled);
        // 「视角回中」（2026-10-23 用户需求）：游戏内按分号键，把镜头转回"角色正前方 + 游戏默认俯仰"，
        // 约 0.4 秒滑过去；游戏原生锁定着怪时不回中，只念一句「原生锁定中」
        // （机制、锁定判据、缓出曲线、实机排查判据见 A11yMod/CameraTurnKeys.cs 的 RequestRecenter）。
        // 单开一条、与「方向键转镜头」并列，理由同上一行：两件事各自都能一句话关掉；
        // 加在这一组**末尾**（新条目一律加在最后，不动上面三条的位置——盲人靠"第几条"记路径）。
        Bool(UiGroup, "ui.cameraRecenter", "视角回中", true,
            () => CameraTurnKeys.RecenterEnabled, CameraTurnKeys.SetRecenterEnabled);

        _groups.Add(UiGroup);
#endif

        // 第一条是**总开关**（2026-11-28 用户要求）：默认关 —— 片尾一出来不再自动念，
        // 想听的人自己打开（用户原话：「默认是关的，只有玩家主动打开才能播报片尾的演职表」）。
        // 放在最上面、在两条浏览入口之前：这一组一进来第一声就是它，不用先翻过两个结局。
        // 值落盘 <c>credits.announce</c>；关着时 `EndCreditsAnnouncer` 连定时器都不挂。
        // 后两条「好结局」「坏结局」回车进段列表（设置菜单第 2 层），再回车进段里逐条念（第 4 层）。
        // 数据是游戏内存里那份演职表（UIEndCredits.DataHelper，启动时两份都预载），不随包带 json。
        EndCreditsGroup = new SettingGroup
        {
            Name = "片尾报幕",
            // 段列表里每段自带"第几段/几条"，再补"1/2"的位置序号纯属噪音（同「键位设置」组的处理）
            HideItemIndex = true,
        };
        Bool(EndCreditsGroup, "credits.announce", "播报片尾演职表", false,
            () => EndCreditsAnnouncer.Enabled, EndCreditsAnnouncer.SetEnabled);
        EndCreditsGroup.Items.Add(new SettingDef
        {
            Key = "credits.good",
            Name = "好结局",
            Kind = SettingKind.Action,
            DetailProvider = () => BuildEndCreditsList(EndCreditsEnding.Good),
        });
        EndCreditsGroup.Items.Add(new SettingDef
        {
            Key = "credits.bad",
            Name = "坏结局",
            Kind = SettingKind.Action,
            DetailProvider = () => BuildEndCreditsList(EndCreditsEnding.Bad),
        });
        _groups.Add(EndCreditsGroup);

        var captions = new SettingGroup { Name = "字幕与口述", HideItemIndex = true };
        CaptionSettings.Register(captions);
        NarrationSettings.Register(captions);
        NarrationFeedbackSettings.Register(captions);
        _groups.Add(captions);
    }

    /// <summary>「片尾报幕」的段列表（设置菜单第 2 层）：每段一行，回车进段里逐条念。
    /// 读不到数据返回 null（菜单会念「这一项现在打不开」）。</summary>
    static MenuList? BuildEndCreditsList(EndCreditsEnding ending)
    {
        var sections = EndCreditsCatalog.ForEnding(ending);
        if (sections == null || sections.Count == 0) return null;

        var list = new MenuList
        {
            Title = "片尾报幕，" + EndCreditsCatalog.NameOf(ending),
            Header = $"共 {sections.Count} 段",
        };
        for (int i = 0; i < sections.Count; i++)
        {
            var s = sections[i];
            int no = i + 1;
            string title = string.IsNullOrWhiteSpace(s.Title) ? "（无标题）" : s.Title;
            list.Items.Add(new MenuListItem
            {
                // 第 2 层照明细列表的老格式：编号在前（"6、浮屠界-下层"同款）
                Text = () => s.Lines.Count > 0
                    ? $"{no}、{title}，{s.Lines.Count} 条"
                    : $"{no}、{title}",
                // 有名单的段才让往里钻；「演 出」这种屏上标注行回车不动（但要说明一句，
                // 否则玩家按回车只听到一声不响，会以为菜单卡了）
                Drill = s.Lines.Count > 0 ? () => s.Lines : null,
                Explain = s.Lines.Count > 0 ? null : () => "这一段没有名单",
            });
        }
        return list;
    }

    /// 由设置菜单负责播报"不知道现在在第几章"。</summary>
    static SettingDef Bool(SettingGroup g, string key, string name, bool def, Func<bool> read, Action<bool> apply,
        Action<bool>? applyFromConfig = null)
    {
        var d = new SettingDef
        {
            Key = key, Name = name, Kind = SettingKind.Bool, DefaultBool = def,
            ReadBool = read, ApplyBool = apply, ApplyBoolFromConfig = applyFromConfig,
        };
        g.Items.Add(d);
        return d;
    }

    /// <summary>动作条目：第 1 层里选中按回车就执行（不读值、不写 WkConfig）。
    /// 名字叫 Run 不叫 Action —— 后者在本文件里是类型名（<see cref="SettingDef.RunAction"/> 等），
    /// 重名会让下面的 <c>Action&lt;bool&gt;</c> 形参看着像在调方法，纯属自找麻烦。</summary>
    static SettingDef Run(SettingGroup g, string key, string name, Action run)
    {
        var d = new SettingDef { Key = key, Name = name, Kind = SettingKind.Action, RunAction = run };
        g.Items.Add(d);
        return d;
    }

    static SettingDef Int(SettingGroup g, string key, string name, int def, int min, int max, int step, string unit,
        Func<int> read, Action<int> apply)
    {
        var d = new SettingDef
        {
            Key = key, Name = name, Kind = SettingKind.Int,
            DefaultInt = def, Min = min, Max = max, Step = step, Unit = unit,
            ReadInt = read, ApplyInt = apply,
        };
        g.Items.Add(d);
        return d;
    }

    /// <summary>循环取值型条目（<see cref="SettingKind.Cycle"/>，2026-10-27 加）：回车切下一种、绕圈。
    /// 不占左右键——那两个键在 <see cref="SettingKind.Int"/> 条目上是"加减"，这里不抢。
    /// <b>念法与试听不在这里配</b>：统一由 <see cref="CycleNext"/> 做（只念新值名字 + 同时响一声）。</summary>
    static SettingDef Cycle(SettingGroup g, string key, string name, int def, string[] values,
        Func<int> read, Action<int> apply)
    {
        var d = new SettingDef
        {
            Key = key, Name = name, Kind = SettingKind.Cycle,
            DefaultInt = def, CycleValues = values,
            ReadCycle = read, ApplyCycle = apply,
        };
        g.Items.Add(d);
        return d;
    }

    /// <summary>启动时把持久化值应用到模块（静默，不播报）。</summary>
    static void ApplyLoaded(SettingDef d)
    {
        try
        {
            switch (d.Kind)
            {
                case SettingKind.Bool:
                    if (WkConfig.TryGetBool(d.Key, out var b)) (d.ApplyBoolFromConfig ?? d.ApplyBool)?.Invoke(b);
                    break;
                case SettingKind.Int:
                    if (WkConfig.Has(d.Key)) d.ApplyInt?.Invoke(WkConfig.TryGetInt(d.Key, d.DefaultInt, d.Min, d.Max));
                    break;
                case SettingKind.Cycle:
                    if (d.CycleValues.Length > 0 && WkConfig.Has(d.Key))
                    {
                        int idx = WkConfig.TryGetInt(d.Key, d.DefaultInt, 0, d.CycleValues.Length - 1);
                        if (idx >= 0 && idx < d.CycleValues.Length) d.ApplyCycle?.Invoke(idx);
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[SettingsRegistry] 应用配置失败 {d.Key}: {ex.Message}");
        }
    }

    public static bool ReadBool(SettingDef d) => d.ReadBool?.Invoke() ?? d.DefaultBool;
    public static int ReadInt(SettingDef d) => d.ReadInt?.Invoke() ?? d.DefaultInt;

    /// <summary>循环型条目的当前下标（0 起；越界一律夹回合法范围——配置文件被人手改坏也不炸）。</summary>
    public static int ReadCycle(SettingDef d)
    {
        int n = d.CycleValues.Length;
        if (n <= 0) return 0;
        int v = d.ReadCycle?.Invoke() ?? d.DefaultInt;
        v %= n;
        if (v < 0) v += n;
        return v;
    }

    /// <summary>条目"当前值"显示文本（开/关 或 数值+单位 或 循环型的名字）。</summary>
    public static string ValueText(SettingDef d)
    {
        switch (d.Kind)
        {
            case SettingKind.Bool: return ReadBool(d) ? d.OnText : d.OffText;
            case SettingKind.Int:
                var v = ReadInt(d);
                if (d.Unit == "秒") return (v / 1000.0).ToString("0.#") + " 秒";
                if (d.Unit == "%") return v + "%";
                return v.ToString();
            // 第59项的 Cycle 可以带实时 ValueProvider（建筑自动值随图变化，不能缓存）；
            // 旧 Cycle 没设 ValueProvider，仍走 CycleText，输出不变。
            case SettingKind.Cycle: return d.ValueProvider?.Invoke() ?? CycleText(d);
            default: return "";
        }
    }

    /// <summary>循环型条目的当前值名字（越界夹回合法范围）。</summary>
    static string CycleText(SettingDef d)
    {
        var values = d.CycleValues;
        if (values.Length == 0) return "";
        return values[ReadCycle(d)];
    }

    /// <summary>统一播报：名称 + 值。</summary>
    public static void SpeakValue(SettingDef d)
    {
        A11yTolk.Speak($"{d.Name}：{ValueText(d)}", interrupt: true, bypassSuppress: true);
    }

    /// <summary>开关切换（快捷键/菜单共用）。</summary>
    public static void ToggleBool(SettingDef d) => SetBool(d, !ReadBool(d));

    public static void SetBool(SettingDef d, bool v)
    {
        // 否决钩子（2026-10-24）：「自动转视角」在声呐没开时不许打开，只念那句话、值不变、不落盘。
        var veto = d.VetoSetBool?.Invoke(v);
        if (veto != null)
        {
            A11yLog.Info($"[Settings] {d.Key} 拒绝改为 {v}：{veto}");
            A11yTolk.Speak(veto, interrupt: true, bypassSuppress: true);
            return;
        }
        d.ApplyBool?.Invoke(v);
        WkConfig.SetBool(d.Key, v);
        A11yLog.Info($"[Settings] {d.Key} = {v}");
        SpeakValue(d);
    }

    public static void SetInt(SettingDef d, int v)
    {
        v = Math.Max(d.Min, Math.Min(d.Max, v));
        bool changed = ReadInt(d) != v;
        d.ApplyInt?.Invoke(v);
        WkConfig.SetInt(d.Key, v);
        if (changed && d.PreviewAction != null) d.PreviewAction();
        A11yLog.Info($"[Settings] {d.Key} = {v}");
        SpeakValue(d);
    }

    /// <summary>循环型条目"按一下回车"（2026-10-27，「声呐音色」第一个用）：改值 → 落盘 → 响一声 + 念新值。
    /// <para><b>为什么只念新值、不念条目名</b>（用户口径）：连按时条目名会把耳朵占满，而这一下唯一要判断的
    /// 就是"现在切到哪个音色了"；念一个词（「高亢」）已经够，念全称反而慢。</para>
    /// <para><b>为什么试听放在念之前</b>：两者本来就要重叠（用户原话「直接一起响就行」），先起音色
    /// 能让那声"叮"从头响出来，TTS 的名字紧跟其后；反过来念名字会先把 0.3~0.5 秒的起音盖掉一半。</para>
    /// <para><b>⚠ 别把这条改成 <see cref="SpeakValue"/></b>：那会念成「声呐音色：高亢」——与浏览时同一句，
    /// 用户就分不清"刚才是切了还是没切"。</para></summary>
    public static void CycleNext(SettingDef d)
    {
        var values = d.CycleValues;
        if (values.Length == 0) return;
        int next = (ReadCycle(d) + 1) % values.Length;
        d.ApplyCycle?.Invoke(next);
        WkConfig.SetInt(d.Key, next);   // 循环型的下标也走 Int 那套持久化（同一个键）
        A11yLog.Info($"[Settings] {d.Key} = {next}（{values[next]}）");
        try { d.PreviewAction?.Invoke(); }
        catch (Exception ex) { A11yLog.Warning($"[Settings] {d.Key} 试听失败: {ex.Message}"); }
        // 第59项在切到自动后要立刻报出新图实际生效值；走 ValueText 只读这一次，
        // 旧 Cycle 没有 ValueProvider 时 ValueText 仍等于新档位名字，原读句不变。
        A11yTolk.Speak(ValueText(d), interrupt: true, bypassSuppress: true);
    }
}
