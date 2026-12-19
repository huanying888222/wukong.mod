using WkAccess.A11y;
using WkAccess.A11y.UE;

namespace WkAccess.BM.Navigation;

/// <summary>一条种子记录（seed-overview.tsv 的一行）+ 运行时状态。</summary>
public sealed class SeedEntry
{
    /// <summary>种子物品 ID（`ItemDesc` 的 60xx 根 id，也是背包里的那个 id）。</summary>
    public int SeedId;
    /// <summary>第几回（3/4/5）。</summary>
    public int Chapter;
    /// <summary>种子名（离线从 `ItemDesc.Name` 抄进来）。</summary>
    public string Name = "";
    /// <summary>属于哪张关卡图（30/40/50/80，与 <see cref="MapBoundsProvider.CurrentMapId"/> 同一套编号）。</summary>
    public int MapId;
    /// <summary>导航/传送用的目标世界坐标。</summary>
    public float X, Y, Z;
    /// <summary>菜单里念的锚点名（同图最近的土地庙，如"极乐谷-无忧涧"）。
    /// 条目念成「××附近」，让玩家自己走到那一带，再按导航/传送。</summary>
    public string Anchor = "";
    /// <summary>锚点到目标点的直线距离（米）；-1 = 不念。</summary>
    public int AnchorDist = -1;
    /// <summary>允不允许「传送」。0 = 只给「导航」。</summary>
    public bool TeleportAllowed = true;

    // ── 运行时（每次 BuildResolved / Summary 覆盖）──
    /// <summary>背包有或花园已种（判据见 <see cref="SeedOverview"/> 类注释）。</summary>
    public bool Done;
    /// <summary>状态读到了吗。false = 背包/花园没就绪（菜单念「状态未知」，**不许**当成"没拿"）。</summary>
    public bool Known;
    /// <summary>这一颗在不在当前这张关卡图里（判据只有一条：图号相同）。</summary>
    public bool Here;
    /// <summary>水平距离（米）；-1 = 不同图 / 算不出。</summary>
    public double Distance = -1;
    /// <summary>方位角（0 = 正前，顺时针）。</summary>
    public double Azimuth;
}

/// <summary>
/// 种子概览：全局 12 种种子，各自在哪、拿到没有。
///
/// 数据 = 随 mod 打包的 seed-overview.tsv（10 列、12 行，一种子一行；离线对账出来的清单）。
/// 清单口径见 docs\种子概览-调研与计划-20261219.md：
///   · 非头目 9 个：同种采集点按 200 米聚团，取点数最多的一团；导航点 = 该团里离锚点最近的那个点。
///   · 头目 3 个：直接复用 soul-overview.tsv 的目标点和锚点。
///
/// 状态判据照抄游戏自己的 `CommB1.PlayerBag.IsSeedDropAlready`：
///   `FindBagItem(SeedId) != null || GetGarden().FindCropBySeedId(SeedId) != null`
/// 即 **背包里有 或 六六村花园里已经种下**，两处任一成立就算已获取。
/// 这里读同一份数据 `GSG.GamePlayer.Bag.ItemList`（只看条目存在，不额外卡数量）
/// 与 `GSG.GamePlayer.Garden.CropList`（看 SeedId）；每次统计/进列表各快照一次，12 行共用。
/// 两处任一读不到 → 状态未知，**不许**猜成"未获取"。
///
/// 导航/传送走「静态坐标」：种子是采集点或头目，场上没有稳定可枚举的目标 actor。
/// 「传送」的准入 = <see cref="SeedEntry.TeleportAllowed"/> 且图号 == 当前图（跨图瞬移没有关卡加载，
/// 会把人丢到本图的同名坐标上）。
/// </summary>
public static class SeedOverview
{
    const string FileName = "seed-overview.tsv";

    // 固定列数（改列号 = 全部错位）
    const int ColumnCount = 10;
    static List<SeedEntry>? _all;
    static bool _loadFailed;
    static bool _warnedState;
    static string _lastStateSig = "";

    /// <summary>清单（懒加载，失败返回空表；只读，调用方不要改）。</summary>
    public static List<SeedEntry> All
    {
        get
        {
            if (_all != null) return _all;
            if (_loadFailed) return _all ?? new List<SeedEntry>();
            try
            {
                _all = Load();
                A11yLog.Info($"[SeedOverview] {FileName} 加载完成: {_all.Count} 个种子");
            }
            catch (Exception ex)
            {
                _loadFailed = true;   // 打包自带的静态清单，缺了就是装错了，不再重试
                A11yLog.Error($"[SeedOverview] {FileName} 加载失败: {ex.Message}");
                _all = new List<SeedEntry>();
            }
            return _all;
        }
    }

    static List<SeedEntry> Load()
    {
        var list = new List<SeedEntry>();
        var modDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? ".", Common.ModDir, BuildInfo.ModName);
        var path = Path.Combine(modDir, FileName);
        if (!File.Exists(path))
        {
            A11yLog.Error($"[SeedOverview] {FileName} 不存在: {path}");
            return list;
        }

        var lines = File.ReadAllLines(path, System.Text.Encoding.UTF8);
        bool header = true;
        int bad = 0;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var raw in lines)
        {
            // 第一行是表头；顺带吃掉可能的 BOM
            var line = header ? raw.TrimStart('\uFEFF') : raw;
            if (header) { header = false; continue; }
            if (string.IsNullOrWhiteSpace(line)) continue;
            var f = line.Split('\t');
            if (f.Length < ColumnCount) { bad++; continue; }
            try
            {
                list.Add(new SeedEntry
                {
                    SeedId = int.Parse(f[0], culture),
                    Chapter = int.Parse(f[1], culture),
                    Name = f[2],
                    MapId = int.Parse(f[3], culture),
                    X = float.Parse(f[4], culture),
                    Y = float.Parse(f[5], culture),
                    Z = float.Parse(f[6], culture),
                    Anchor = f[7],
                    AnchorDist = string.IsNullOrWhiteSpace(f[8]) ? -1 : int.Parse(f[8], culture),
                    TeleportAllowed = string.IsNullOrWhiteSpace(f[9]) || f[9].Trim() != "0",
                });
            }
            catch { bad++; }
        }
        if (bad > 0) A11yLog.Warning($"[SeedOverview] {FileName} 有 {bad} 行解析失败（已跳过）");
        return list;
    }

    // ── 状态 ────────────────────────────────────────────────────

    /// <summary>已获取的种子 id 集合。
    /// <para>返回 null = 背包或花园还没就绪（菜单念「状态未知」，**不猜**）；返回空集合 = 两处都读到了、
    /// 一颗都没有（确定未获取）——这两种情况必须分开。</para></summary>
    static HashSet<int>? OwnedSeeds()
    {
        try
        {
            var bag = GSG.GamePlayer?.Bag;
            if (bag == null) return null;
            var garden = GSG.GamePlayer?.Garden;
            if (garden == null) return null;
            var items = bag.ItemList.Protobuf;   // RepeatedField<RoleItem>：只读遍历
            var crops = garden.CropList.Protobuf; // RepeatedField<Crop>：只读遍历
            if (items == null || crops == null) return null;

            var bagIds = new HashSet<int>();
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it != null && it.ItemId > 0) bagIds.Add(it.ItemId);   // 同 FindBagItem：不额外卡 Num
            }
            var cropIds = new HashSet<int>();
            for (int i = 0; i < crops.Count; i++)
            {
                var c = crops[i];
                if (c != null && c.SeedId > 0) cropIds.Add(c.SeedId);
            }

            var owned = new List<int>();
            foreach (var e in All)
            {
                if (bagIds.Contains(e.SeedId) || cropIds.Contains(e.SeedId)) owned.Add(e.SeedId);
            }
            owned.Sort();
            // 日志只在这个 12 种的已获取名单**变了**的时候打一行：菜单里翻一条就会问一次背包，
            // 每次都快照一遍会把日志刷满（本仓的日志口径是"变化才记"）。
            string sig = string.Join(",", owned);
            if (sig != _lastStateSig)
            {
                _lastStateSig = sig;
                A11yLog.Info($"[SeedOverview] 已获取种子 {owned.Count}/{All.Count}"
                             + (owned.Count > 0 ? $"（种子id: {sig}）" : ""));
            }
            return new HashSet<int>(owned);
        }
        catch (Exception ex)
        {
            if (!_warnedState)
            {
                _warnedState = true;   // 只记一次，别刷屏
                A11yLog.Error($"[SeedOverview] 种子状态读取异常（后续同类只记一次）: {ex.Message}");
            }
            return null;
        }
    }

    static void ResolveStatus(SeedEntry e, HashSet<int>? owned)
    {
        if (owned == null) { e.Known = false; e.Done = false; return; }
        e.Known = true;
        e.Done = owned.Contains(e.SeedId);
    }

    static FVector? PlayerPos()
    {
        try
        {
            var pawn = WkUtils.GetControlledPawn();
            if (pawn != null && !pawn.IsDestroyed) return pawn.GetActorLocation();
        }
        catch { }
        return null;
    }

    /// <summary>解析一颗：状态、在不在本图、方位距离。</summary>
    static void Resolve(SeedEntry e, FVector? playerPos, HashSet<int>? owned)
    {
        ResolveStatus(e, owned);

        e.Here = false;
        e.Distance = -1;
        e.Azimuth = 0;
        int cur = 0;
        try { cur = MapBoundsProvider.CurrentMapId(); } catch { cur = 0; }
        e.Here = cur > 0 && cur == e.MapId;

        if (e.Here && playerPos != null)
        {
            try
            {
                double dx = e.X - playerPos.Value.X, dy = e.Y - playerPos.Value.Y;
                e.Distance = Math.Sqrt(dx * dx + dy * dy) / 100.0;
                e.Azimuth = EnvironmentScanner.RecalcAzimuth(new FVector(e.X, e.Y, e.Z));
            }
            catch { }
        }
    }

    // ── 菜单第 1 层：全局进度 ──────────────────────────────────

    /// <summary>全局种子进度：共几个 / 已获取几个 / 状态未知几个。</summary>
    public static (int Done, int Total, int Unknown) Summary()
    {
        int total = 0, done = 0, unknown = 0;
        try
        {
            var owned = OwnedSeeds();     // 一趟读一次背包 + 花园，别在 12 颗身上各读一遍
            foreach (var e in All)
            {
                ResolveStatus(e, owned);
                total++;
                if (e.Done) done++;
                if (!e.Known) unknown++;
            }
        }
        catch (Exception ex) { A11yLog.Warning($"[SeedOverview] 统计异常: {ex.Message}"); }
        return (done, total, unknown);
    }

    /// <summary>第 2 层：全局种子列表，解析好状态/距离并排好序
    /// （未获取在前 → 本图在前 → 近的在前 → 种子 id 兜底）。
    /// 每次调用都重新解析（菜单每次进列表调一次，距离是进列表那一刻的实况）。</summary>
    public static List<SeedEntry> BuildResolved()
    {
        var list = new List<SeedEntry>(All);
        if (list.Count == 0) return list;

        FVector? playerPos = PlayerPos();
        var owned = OwnedSeeds();
        foreach (var e in list) Resolve(e, playerPos, owned);
        list.Sort(Compare);

        int done = 0, here = 0, unknown = 0;
        foreach (var e in list) { if (e.Done) done++; if (e.Here) here++; if (!e.Known) unknown++; }
        A11yLog.Info($"[SeedOverview] 全局: 共{list.Count}个 已获取{done} 本区域{here} 状态未知{unknown}");
        if (unknown == list.Count)
            A11yLog.Warning($"[SeedOverview] 全局: {list.Count} 个**种子状态一个都没读到** → 本次概览会全部报状态未知，请把日志发回来");
        return list;
    }

    /// <summary>未获取在前 → 本图在前（近→远）→ 种子 id 升序（保证顺序稳定可预期）。</summary>
    static int Compare(SeedEntry a, SeedEntry b)
    {
        if (a.Done != b.Done) return a.Done ? 1 : -1;
        if (a.Here != b.Here) return a.Here ? -1 : 1;
        if (a.Here && b.Here)
        {
            int c = a.Distance.CompareTo(b.Distance);
            if (c != 0) return c;
        }
        return a.SeedId.CompareTo(b.SeedId);
    }

    // ── 播报文本 ────────────────────────────────────────────────

    /// <summary>列表里一颗种子的播报：
    ///   未获取、在本图：「第1个，共12个，龙胆种子，第3回，极乐谷-无忧涧附近，前方，320米，未获取」
    ///   未获取、不在这片：「第1个，共12个，龙胆种子，第3回，极乐谷-无忧涧附近，不在这片区域，未获取」
    ///   已获取：「第1个，共12个，龙胆种子，已获取」（**不念地点/距离/回目**——没东西可去了）
    ///   读不到状态：「…，状态未知」
    /// **不念头目名、获取方式、概率、作物名或原始坐标**。</summary>
    public static string ItemText(SeedEntry e, int index, int total)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("第").Append(index + 1).Append("个，共").Append(total).Append("个，").Append(e.Name);
        if (e.Known && e.Done)
        {
            sb.Append("，已获取");
            return sb.ToString();
        }
        if (e.Chapter > 0) sb.Append("，第").Append(e.Chapter).Append("回");
        if (!string.IsNullOrEmpty(e.Anchor)) sb.Append('，').Append(e.Anchor).Append("附近");
        if (e.Here && e.Distance >= 0)
        {
            sb.Append('，').Append(EnvironmentScanner.AzimuthToWord(e.Azimuth));
            int m = (int)Math.Round(e.Distance);
            sb.Append('，').Append(m > 0 ? m + "米" : "就在脚下");
        }
        else
        {
            sb.Append("，不在这片区域");
        }
        sb.Append('，').Append(e.Known ? "未获取" : "状态未知");
        return sb.ToString();
    }

    /// <summary>进列表时的摘要：「共12个，已获取3个，还差9个」（状态未知单独报，不并进"还差"）。</summary>
    public static string Header(List<SeedEntry> list)
    {
        if (list.Count == 0) return "没有种子";
        int done = 0, unknown = 0, here = 0;
        foreach (var e in list) { if (e.Done) done++; if (!e.Known) unknown++; if (e.Here) here++; }
        var text = $"共{list.Count}个，已获取{done}个";
        int rest = list.Count - done - unknown;
        if (rest > 0) text += $"，还差{rest}个";
        if (unknown > 0) text += $"，{unknown}个状态未知";
        if (here > 0) text += $"，其中{here}个在这片区域";
        return text;
    }

    // ── 导航 / 传送（走 NavMenu 的交互锁那一套）────────────────────

    /// <summary>导航到这一颗：按**静态坐标**锁定并开始跟随（actor 传 null）。</summary>
    public static bool TryNavigate(SeedEntry e)
    {
        if (!Usable(e, "导航")) return false;
        return NavMenu.TryLockInteractPoint(NavName(e), e.X, e.Y, e.Z, null);
    }

    /// <summary>传送到这一颗：同图才传（跨图没有关卡加载，坐标瞬移会把人丢到本图的同名坐标上）。</summary>
    public static bool TryTeleport(SeedEntry e)
    {
        if (!e.TeleportAllowed)
        {
            A11yLog.Info($"[SeedOverview] 传送跳过（这一颗的坐标不在土地庙坐标系里，只给导航）: {e.Name}");
            A11yTolk.Speak($"{e.Name}别直接传送，用导航过去", interrupt: true, bypassSuppress: true);
            return false;
        }
        if (!Usable(e, "传送")) return false;
        // trustedCoords: 同图这一条我们自己已经按图号核过了（见 Resolve），别让 NavMenu 再按点名猜
        return NavMenu.TryTeleportInteractPoint(NavName(e), e.X, e.Y, e.Z, null, trustedCoords: true);
    }

    static string NavName(SeedEntry e) => e.Done ? e.Name + "（已获取）" : e.Name;

    /// <summary>能不能去：已获取的直接拦下；不同图的给一句能接下去的话「不在这一片，先去××附近」。
    /// **绝不猜**——图号相同才算同图。</summary>
    static bool Usable(SeedEntry e, string action)
    {
        if (e.Known && e.Done)
        {
            A11yLog.Info($"[SeedOverview] {action}跳过（已获取）: {e.Name} seed={e.SeedId}");
            A11yTolk.Speak($"{e.Name}已经拿到了", interrupt: true, bypassSuppress: true);
            return false;
        }
        if (e.Here) return true;
        A11yLog.Info($"[SeedOverview] {action}跳过（不在这片区域）: {e.Name} 图{e.MapId}");
        A11yTolk.Speak($"不在这一片，先去{e.Anchor}附近", interrupt: true, bypassSuppress: true);
        return false;
    }
}
