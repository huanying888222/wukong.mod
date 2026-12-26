using System.Collections.Generic;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod;

namespace WkAccess.BM.Navigation;

/// <summary>
/// 传送确认、三种锁定来源询问、面板直传和传送成功收尾（从 NavMenu 主文件分出的同一静态类）。
/// 菜单仍只负责原来的提问、参数与结果交接；落点判定和移动仍由 TeleportHelper 负责。
/// </summary>
public static partial class NavMenu
{
    // ── 传送确认状态（2026-08-18；锁定点来源 2026-08-23）──
    /// <summary>传送确认当前选中的选项：true=确认，false=取消（十字键左右指定，2026-09-19 二改恢复十字键）。</summary>
    static bool _teleportChoice;
    /// <summary>待传送的锁定目标（2026-08-23）：非 null = 传送确认来自"锁定点短按右键"（锁定点传送；
    /// 剧情来源时此值为 null，走 _menuChapter/_sel）。所有退出确认的路径（A键/长按上/开背包/战斗开始）
    /// 都必须清空，防止下次剧情传送误判来源。</summary>
    static NavPoint? _teleportPending;
    /// <summary>本次锁定点传送是否来自"下键怪物锁"（2026-09-19）：为 true 即按怪物传送处理 ——
    /// **不预载、2 米落点**（2026-10-20 起落点不再退 5 米，见 <see cref="LockedTargetOffsetCm"/>）。
    /// 与 _teleportPending 同生命周期。</summary>
    static bool _teleportPendingFar;

    /// <summary>面板路径（设置菜单 →「剧情站点」→ 传送）：**直接传送，不再二次确认**（计划 §2.3②）。
    /// 同图才传（MapBoundsProvider.IsSameMap）；跨图/解析不到 → 已播报原因并返回 false。
    /// 传送本身不动锁定与导航（与菜单路径口径一致，确认落地后仅清理出发时的目标）。</summary>
    public static bool TryTeleportStation(StoryData.StoryStation st)
    {
        var playerPos = WkUtils.GetControlledPawn()?.GetActorLocation();
        StoryData.StationResolve? res = null;
        if (playerPos != null)
        {
            try { res = StoryData.ResolveStation(st, playerPos.Value.X, playerPos.Value.Y, playerPos.Value.Z); }
            catch { }
        }
        if (res == null || playerPos == null || !MapBoundsProvider.IsSameMap(res.Pos, st.Name, res.Actor != null, trustedCoords: st.Pos.HasValue))
        {
            A11yLog.Warning($"[NavMenu] 传送执行失败（解析不到/跨图）: {st.Name}");
            Speak("该站传送不了，走过去吧");
            return false;
        }
        A11yLog.Info($"[NavMenu] 传送执行: {st.Name}");
        // 交互点锚点落点（2026-09-24 用户要求"所有传送都改交互点锚点"）：把解析到的土地庙/活体 actor
        // 一并交给 TeleportHelper 统一算落点（带交互数据走游戏自己的锚点，拿不到才退回 2 米固定偏移），
        // 落地后还会自动转向它；跨图判定已在上面的 IsSameMap 做过，这里不再重复。
        TeleportHelper.StartTeleport(st.Name, res.Pos.X, res.Pos.Y, res.Pos.Z,
                                     interactTarget: res.Actor);
        return true;
    }

    /// <summary>面板路径（设置菜单 →「章节宝箱概览」→ 传送）：**直接传送，不再二次确认**（与剧情站口径一致）。
    /// 同图才传（MapBoundsProvider.IsSameMap）；跨图不瞬移——本作没有跨关卡加载，坐标瞬移只会把人丢到
    /// 本图的同名坐标上。传送本身不动锁定与导航（确认落地后仅清理出发时的目标）。
    /// <paramref name="trustedCoords"/>（2026-10-01 追加，打坐点坐标兜底要用）：调用方**已经自己按关卡图号
    /// 核对过同图**时置 true——此时目标点没有活体、点名也不在 areas.json 里（如"春秋寨崖像前"），
    /// IsSameMap 认不出图号会退回老边界框逻辑乱判；标成可信即放行"图号判不出"这一步，
    /// **不放宽"确知跨图"的拦截**（判得出编号且确实不同图时照样拒绝）。</summary>
    public static bool TryTeleportInteractPoint(string name, float x, float y, float z, AActor? actor,
                                               bool trustedCoords = false)
    {
        if (!MapBoundsProvider.IsSameMap(new FVector(x, y, z), name, actor != null, trustedCoords))
        {
            A11yLog.Info($"[NavMenu] 宝箱传送：{name} 跨图（不在当前地图），不瞬移");
            Speak("它不在当前地图，传送不了，用剧情站点过去");
            return false;
        }
        A11yLog.Info($"[NavMenu] 宝箱传送执行: {name} @ ({x:F0},{y:F0},{z:F0})");
        // interactTarget：让 TeleportHelper 用游戏自己的交互锚点算落点并落地转向（和剧情站传送同源）
        TeleportHelper.StartTeleport(name, x, y, z, interactTarget: actor);
        return true;
    }

    /// <summary>退出传送确认态（按来源分流，2026-08-23）：锁定点来源 → 回空闲（Idle），锁定与导航全部保留；
    /// 剧情菜单来源 → 回剧情菜单（Selecting，保留当前选站）。</summary>
    static void ExitTeleportConfirm()
    {
        if (CurrentMode != Mode.TeleportConfirm) return;
        if (_teleportPending != null)
        {
            _teleportPending = null;
            CurrentMode = Mode.Idle;
            A11yLog.Info("[NavMenu] 锁定点传送退出确认，回空闲（导航保留）");
        }
        else
        {
            CurrentMode = Mode.Selecting;
            A11yLog.Info("[NavMenu] 退出传送确认，回剧情菜单");
        }
    }

    // ── 传送确认（2026-08-18 剧情菜单来源；2026-08-23 增锁定点来源）──

    /// <summary>
    /// 剧情菜单传送确认入口（单击右十字，2026-08-18 用户定稿——原双击上键改为单击右键）：
    /// 从剧情菜单进入"是否传送到XX"确认态；锁定点传送走三键双击入口（2026-08-23 起，08.22.5 改双击）。
    /// 守护：仅 Selecting 态可用；需同图（MapBoundsProvider.IsSameMap，2026-09-18 图编号判定）。
    /// </summary>
    public static void OnTeleportRequest()
    {
        if (CurrentMode != Mode.Selecting || _menuCount == 0 || _menuChapter == null) return;
        if (!_inStations)
        {
            // 2026-09-19：菜单里十字键右=传送询问，线路表上还没有选中站点 → 给句提示，别让玩家摸黑
            Speak("先选线路（十字键上/下），按A键进入");
            return;
        }
        var st = CurrentStation;
        if (st == null) return;
        var playerPos = WkUtils.GetControlledPawn()?.GetActorLocation();
        StoryData.StationResolve? res = null;
        if (playerPos != null)
        {
            try { res = StoryData.ResolveStation(st, playerPos.Value.X, playerPos.Value.Y, playerPos.Value.Z); }
            catch { }
        }
        if (res == null || playerPos == null)
        {
            A11yLog.Warning($"[NavMenu] 传送：剧情点未匹配: {st.Name}");
            Speak($"未找到{st.Name}，走到附近再试");
            return;
        }
        // 同图判定（2026-09-18 重做：比"图编号"，不再只看边界框——第 5 章地图资产加载不到，
        // 老边界框会拿别章地图的框硬套，把同图的春秋寨判成"不在当前地图"。详见 MapBoundsProvider.IsSameMap）
        // 2026-10-01：站点自带实测坐标（story.json 写了 x/y/z）多传一个 trustedCoords——
        // 第 6 章「识蕴（石敢当身上）」坐标取自剧情触发盒，三个信息源都不认识它，
        // 退回边界框时又撞上"第 6 章地图资产加载失败 → 拿黑风山的框硬套"，被误判跨图。
        if (!MapBoundsProvider.IsSameMap(res.Pos, st.Name, res.Actor != null, trustedCoords: st.Pos.HasValue))
        {
            A11yLog.Info($"[NavMenu] 传送：{st.Name} 跨图（不在当前地图），不瞬移");
            Speak($"{st.Name}不在当前地图，传送不了，走过去吧");
            return;
        }
        A11yLog.Info($"[NavMenu] 传送确认: {st.Name}");
        _teleportChoice = true;
        CurrentMode = Mode.TeleportConfirm;
        Speak($"是否传送至{st.Name}？十字键左右选确认或取消，按A键确定");
    }

    /// <summary>直接指定传送选项（十字键左=取消 / 右=确认；2026-09-19 二改由十字键调用，
    /// 当日早些时候曾是左摇杆左右推的入口，摇杆那套已按用户要求清理）。
    /// 每次都播报一次，听得见当前选的是哪个；A 键仍然定夺。</summary>
    public static void OnTeleportChoiceSet(bool confirm)
    {
        if (CurrentMode != Mode.TeleportConfirm) return;
        _teleportChoice = confirm;
        Speak(confirm ? "确认" : "取消");
        A11yLog.Debug($"[NavMenu] 传送确认选项: {(confirm ? "确认" : "取消")}");
    }

    /// <summary>A 键：确认当前传送选项（确认→执行传送；取消→按来源退回）。
    /// 2026-08-23：锁定点来源（_teleportPending 非空）取消回空闲且导航保留、确认传送到锁定目标
    /// （动态目标取确认时刻实时位置 + 存活二次校验 + 同图二次校验）；剧情菜单来源逻辑不变。</summary>
    public static void OnTeleportConfirm()
    {
        if (CurrentMode != Mode.TeleportConfirm) return;

        // ── 锁定点传送来源（2026-08-23 用户需求）──
        var pending = _teleportPending;
        if (pending != null)
        {
            bool farLanding = _teleportPendingFar;   // 下键怪物锁 → 怪物传送（不预载、2 米落点，2026-10-20）
            _teleportPending = null;   // 先清：确认态必定退出（无论取消/确认/失败）
            _teleportPendingFar = false;
            if (!_teleportChoice)
            {
                // 取消：回空闲，锁定与导航全部保留（只有传送完成才解除导航）
                A11yLog.Info("[NavMenu] 锁定点传送取消（回空闲，导航保留）");
                _teleportChoice = true;   // 复位默认选项
                CurrentMode = Mode.Idle;
                Speak("已取消");
                return;
            }
            // AD659-61：确认前按引用复核①仍是询问时那一把活锁；失效/被换就用本次请求作废。
            // 概览与主动扫描共用槽，因此不能只看槽类型；只拦旧确认，不改任何仍有效的原流程。
            if (!IsCurrentLockReference(pending))
            {
                A11yLog.Warning($"[NavMenu] 锁定点传送确认已失效：{pending.Name}（锁已解除或被替换）");
                _teleportChoice = true;
                CurrentMode = Mode.Idle;
                Speak("锁定目标已变化，传送已取消");
                return;
            }
            CurrentMode = Mode.Idle;   // 确认传送：先离态，防确认期间多次触发
            var playerPosNow = WkUtils.GetControlledPawn()?.GetActorLocation();
            if (playerPosNow == null)
            {
                Exit("无法获取玩家位置");
                return;
            }
            // 目标坐标：动态目标（怪物/Boss）取确认时刻的实时位置（不传锁定时旧坐标，2026-08-23）
            float tx = pending.X, ty = pending.Y, tz = pending.Z;
            if (pending.Actor != null)
            {
                if (pending.Actor.IsDestroyed)
                {
                    Speak("目标已消失，传送不了");
                    return;
                }
                var bar = BGU_DataUtil.GetReadOnlyData<BUC_UnitBarInfoData>(pending.Actor);
                if (bar != null && bar.IsDead)
                {
                    Speak("目标已被击败，传送不了");
                    return;
                }
                var p = EnvironmentScanner.ResolveLiveTargetPos(pending.Actor);
                tx = p.X; ty = p.Y; tz = p.Z;
            }
            // 二次校验（与入口一致）：同图判定（2026-09-18 图编号规则）
            if (!MapBoundsProvider.IsSameMap(new FVector(tx, ty, tz), pending.Name, pending.Actor != null))
            {
                A11yLog.Warning($"[NavMenu] 锁定点传送执行失败（跨图）: {pending.Name}");
                Exit($"{pending.Name}传送不了，走过去吧");
                return;
            }
            StartLockTeleport(pending, farLanding, tx, ty, tz);
            return;
        }

        // ── 剧情菜单来源（原逻辑不变，目标改为 CurrentStation）──
        if (_menuCount == 0 || _menuChapter == null || !_inStations) return;
        var st = CurrentStation;
        if (st == null) return;
        if (!_teleportChoice)
        {
            // 取消：回剧情菜单（保留 _menuCount/_menuChapter 和当前选中站）。
            // 2026-08-19 修复：原来先置 Mode=Idle → ExitTeleportConfirm 的守卫提前返回，
            // 导致菜单直接消失要重新呼出（用户实测反馈），这里改为直接回 Selecting。
            A11yLog.Info("[NavMenu] 传送取消（回剧情菜单）");
            _teleportChoice = true;   // 复位默认选项
            CurrentMode = Mode.Selecting;
            Speak("已取消");
            return;
        }
        CurrentMode = Mode.Idle;   // 确认传送：先离态，防确认期间多次触发
        // 执行体与设置面板「剧情站点 → 传送」共用同一个 TryTeleportStation（2026-09-22 抽出）：
        // 里面的"解析不到/跨图"二次校验与播报口径完全一致，别再抄一份。
        if (!TryTeleportStation(st)) ExitMenuState();
    }

    /// <summary>锁定点传送执行体（2026-10-03 从 <see cref="OnTeleportConfirm"/> 抽出，供两处调用：
    /// ① 手柄询问后确认（原来的唯一调用点）；② 键盘免询问直传（<see cref="OnCurrentLockTeleportRequest"/>，
    /// 2026-10-03 是 Alt+Shift+I/U/O，2026-10-04 统一成 Shift+回车，见 <see cref="RequestLockTeleport"/>）。
    /// 校验已在调用方做完（存活/同图），这里只管落点与发动：
    /// <para>落点偏移（2026-10-20 改）：**一律 2 米**，怪物传送也一样（见 <see cref="LockedTargetOffsetCm"/>）；
    /// 这个值只在拿不到交互锚点时生效，有锚点的目标照旧按游戏配置算。</para>
    /// <para>怪物传送额外走"快通道"（2026-10-20）：不预载、不等 0.8 秒——它就在同一片已加载的战斗区里，
    /// 预载那 2 秒是给跨区传送防摔虚空用的（见 <see cref="TeleportHelper.StartTeleport"/> 的 monsterTeleport）。</para>
    /// <para>历史：2026-09-19 曾因为凤翅将军（第六章巨型蟋蟀）贴 2 米卡在它身上，把所有活体一律推到 5 米；
    /// 2026-10-20 用户拍板改回 2 米——落点自 2026-09-24 起已统一走"交互锚点 + 游戏配置"那套算法，
    /// 不再是"从模型原点硬退固定米数"，而 5 米让普攻够不着（"传到了却打不着"）。</para>
    /// <para>交互落点（2026-09-19 二改，2026-09-24 统一）：目标带交互数据时用游戏自己的"交互锚点 + 范围 R×0.8"
    /// 算落点，比从模型原点退固定米数准（R 小的时候原方案反而站范围外），且落空会自动改保底落点。
    /// 该计算已收进 TeleportHelper.StartTeleport（所有传送入口共用），这里只要把 actor 传下去。</para>
    /// <para>交互点不走怪物快通道（2026-11-08 用户实机判定：蟋蟀击杀点不弹提示是**加载**问题）：
    /// 它身上带交互数据（游戏单独摆了交互锚点、能互动距离 2 米），属于"交互点"，
    /// 要跟宝箱一样先把目的地加载出来再搬人；按怪物"不预载、按下就搬"过去，
    /// 人落在还没加载好的背甲/地面上就会滑走（21:09~21:15 五次：0.41 秒后到锚点外 4.5~7.6 米，
    /// 补踢后钉在锚点下方 8.3 米，一次提示都没有）。只改"要不要预载/等多久"，
    /// 落空兜底仍按活体算（它的目标原点就是它自己身体，踢过去会卡住）。</para></summary>
    static void StartLockTeleport(NavPoint pending, bool farLanding, float tx, float ty, float tz)
    {
        A11yLog.Info($"[NavMenu] 锁定点传送执行: {pending.Name} ({(pending.Actor != null ? "实时目标" : "静态坐标")})");
        float offsetCm = LockedTargetOffsetCm(pending, farLanding, out bool monster);
        // 怪物传送（2026-10-20 用户拍板）：不预载、不停顿、落在它 2 米内（见 TeleportHelper 的 monsterTeleport）。
        // 别的锁（建筑/交互物/NPC/静态坐标）照旧走预载那条老路。
        // 2026-11-08：带交互数据的（=交互点，蟋蟀击杀点就是）一律按"交互点"走加载路，见上面那段。
        bool mustLoad = HasInteractData(pending.Actor);
        // AD659-61：只有本次主动扫描装锁留下的身份才进入新分支。身份先核对，两个已核实
        // 背部例外在这里返回 OriginalFlow，原样落到下面的旧预载/锚点/到达流程；其余新落点。
        if (pending.ScanOrigin != null)
        {
            var scan = ScanTeleport.TryStart(pending, farLanding, tx, ty, tz, !monster || mustLoad);
            if (scan != ScanTeleportDisposition.OriginalFlow) return;
        }
        if (monster && mustLoad)
            A11yLog.Info($"[NavMenu] {pending.Name} 带交互数据（是交互点）→ 先加载再搬人，不走怪物秒传");
        TeleportHelper.StartTeleport(pending.Name, tx, ty, tz, offsetCm, pending.Actor,
                                     monsterTeleport: monster && !mustLoad, liveTarget: monster);
    }

    /// <summary>目标身上有没有交互数据（<c>BUC_InteractData</c>）= 它是不是一个"交互点"（2026-11-08 加）。
    /// 判据跟落点计算同源（<see cref="InteractLanding.TryReadInfo"/>），不新建数据源。</summary>
    static bool HasInteractData(AActor? a)
    {
        try { return a != null && !a.IsDestroyed && BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(a) != null; }
        catch { return false; }
    }

    /// <summary>锁定点传送的落点偏移（厘米）：**一律 200 = 2 米**（2026-10-20 改），
    /// 同时把"这是不是一次怪物传送"交出去（它决定要不要预载、要不要停 0.8 秒）。
    /// <para>历史（为什么以前是 5 米）：2026-09-19 凤翅将军（第六章巨型蟋蟀）锁它传送到 2 米，
    /// 人直接落在它背上卡死、交互键无反应——活体目标的坐标是它的身体中心 + 它所在的高度，
    /// 大个子身体半径远超 2 米。当时的办法是把所有活体一律推到 5 米外。
    /// 2026-10-20 用户拍板改回 2 米，理由是那之后落点已经统一走
    /// <see cref="InteractLanding"/> 那套"交互锚点 + 游戏配置"的算法（2026-09-24 统一），
    /// 不再是"从模型原点硬退固定米数"；而且 5 米让普攻够不着——"传到了却打不着"的直接原因。</para>
    /// <para>判定"是不是怪物"沿用老口径（任一满足）：① 下键怪物锁来的（farLanding）；
    /// ② 目标身上挂着血条数据（怪物/Boss 的指纹，防别的入口锁到怪时当成静态点）。</para></summary>
    static float LockedTargetOffsetCm(NavPoint p, bool farLanding, out bool monster)
    {
        monster = farLanding;
        try
        {
            if (!monster && p.Actor != null && !p.Actor.IsDestroyed &&
                BGU_DataUtil.GetReadOnlyData<BUC_UnitBarInfoData>(p.Actor) != null)
                monster = true;
        }
        catch { }
        return 200f;
    }

    // ── 锁定点传送询问（2026-08-23 用户需求；08.22.5 改入口：三键双击各管各的锁）──

    /// <summary>
    /// 建筑锁传送询问入口（双击左十字，08.22.5 用户定稿"每键只管自己的传送"）：
    /// 只认建筑锁（_landmarkLock）；锁空/非空闲态忽略（锁空时双击=两次扫描，静默不打扰）。
    /// 进入传送确认态后左右切确认/取消、A键定、长按上键退出（与剧情菜单传送同款）。
    /// 守护：仅 Idle 态可进入；动态目标已死/已消失不给传；
    /// 坐标必须同图（MapBoundsProvider.IsSameMap，跨图不瞬移）。
    /// <para>键盘那条免询问直传 2026-10-04 起不再走这里（改成 <see cref="OnCurrentLockTeleportRequest"/>）：
    /// 这条回到"只有手柄双击"一个入口，`instant` 形参随之删掉（原来只为键盘那三键存在），
    /// 锁空时也就回到"静默不打扰"——手柄双击锁空 = 两次扫描。</para>
    /// </summary>
    public static void OnLandmarkTeleportRequest()
    {
        if (TutorialBlocked()) return;
        if (CurrentMode != Mode.Idle)   // 菜单/传送确认中装聋
        {
            A11yLog.Info($"[NavMenu] 建筑锁传送忽略：当前非空闲态（{CurrentMode}）");
            return;
        }
        if (_landmarkLock == null)
        {
            A11yLog.Debug("[NavMenu] 双击左键：建筑锁已空，忽略（当两次扫描）");
            return;
        }
        A11yLog.Debug("[NavMenu] 建筑锁传送询问");
        RequestLockTeleport(_landmarkLock);
    }

    /// <summary>
    /// 交互物锁传送询问入口（双击右十字，08.22.5 用户定稿"每键只管自己的传送"）：
    /// 只认交互物锁（_interactLock）；锁空/非空闲态忽略（锁空时双击=两次扫描，静默不打扰）。
    /// 进入传送确认态后左右切确认/取消、A键定、长按上键退出（与剧情菜单传送同款）。
    /// 守护：仅 Idle 态可进入；动态目标已死/已消失不给传；
    /// 坐标必须同图（MapBoundsProvider.IsSameMap，跨图不瞬移）。
    /// （键盘那条免询问直传 2026-10-04 起走 <see cref="OnCurrentLockTeleportRequest"/>，同建筑锁那条。）
    /// </summary>
    public static void OnInteractTeleportRequest()
    {
        if (TutorialBlocked()) return;
        if (CurrentMode != Mode.Idle)   // 菜单/传送确认中装聋
        {
            A11yLog.Info($"[NavMenu] 交互物锁传送忽略：当前非空闲态（{CurrentMode}）");
            return;
        }
        if (_interactLock == null)
        {
            A11yLog.Debug("[NavMenu] 双击右键：交互物锁已空，忽略（当两次扫描）");
            return;
        }
        A11yLog.Debug("[NavMenu] 交互物锁传送询问");
        RequestLockTeleport(_interactLock);
    }

    /// <summary>
    /// 怪物锁传送询问入口（双击下十字，08.22.5 用户定稿"每键只管自己的传送"；
    /// 原 08.22.4"战斗窄例外"右十字入口已删除——战斗中下键本就活着，统一用双击下键）。
    /// 只认怪物锁（_enemyLock）；锁空/非空闲态忽略（锁空时双击=两次扫描，静默不打扰）。
    /// 传送目标取怪物实时位置；确认后直接闪现到怪身边继续战斗。
    /// （键盘那条免询问直传 2026-10-04 起走 <see cref="OnCurrentLockTeleportRequest"/>，同建筑锁那条。）
    /// </summary>
    public static void OnEnemyTeleportRequest()
    {
        if (TutorialBlocked()) return;
        if (CurrentMode != Mode.Idle)
        {
            A11yLog.Info($"[NavMenu] 怪物锁传送忽略：当前非空闲态（{CurrentMode}）");
            return;
        }
        if (_enemyLock == null)
        {
            A11yLog.Debug("[NavMenu] 双击下键：怪物锁已空，忽略（当两次扫描）");
            return;
        }
        A11yLog.Debug("[NavMenu] 怪物传送询问");
        // 怪物传送（2026-10-20 用户拍板）：落点 2 米、不预载、按下就搬人（见 TeleportHelper 的 monsterTeleport）。
        RequestLockTeleport(_enemyLock, farLanding: true);
    }

    /// <summary>
    /// 键盘 <c>Shift+回车</c>：传送到"我现在锁着的那个目标"（2026-10-04 用户要求：
    /// "原本的传送统一改到 shift+回车，传送本身就是再锁定的状态下才生效的"）。
    ///
    /// <para><b>取哪个锁</b>：<see cref="CurrentLock"/> = **最近锁定的那个槽**（同时锁着好几个时，
    /// 就是刚锁的那个——用户刚按完回车锁上什么，Shift+回车就去那儿）。
    /// 一个锁都没有 → 明确出声"没有锁定的目标，先按回车锁定"（用户要的"只在锁定状态下生效"）。</para>
    ///
    /// <para><b>免询问直传</b>：与原 Alt+Shift+I/U/O 同款（<c>instant: true</c>），
    /// 校验一条不少（已消失/已击败/跨图 → 出声拦下）。怪物槽落点 2 米、且不预载（2026-10-20）。</para>
    ///
    /// <para><b>剧情站不一样</b>：锁的是剧情站（<c>_storyLock</c>）时走 <see cref="TryTeleportStation"/>
    /// ——那条路会**重新解析站点**（Boss 出生后能拿到真身坐标）并按 <c>st.Pos</c> 的可信度做同图判定，
    /// 比锁定时刻那份快照准。剧情站点菜单里那条 <c>→</c> 传送路径**一字未动**，也不要求任何锁定状态
    /// （用户原话："剧情站点的传送不受锁定状态影响"）；这里只是把"已经锁着的剧情站"也接上同一个键。</para>
    /// </summary>
    public static void OnCurrentLockTeleportRequest()
    {
        // 键名现取：已迁入核心的绑定以 GetLabel 为准，清空后不回到旧 KeyTable。
        var tk = BindingKeyText.Label("kb.lock.teleport", false) ?? "该键";
        if (TutorialBlocked()) return;
        if (CurrentMode != Mode.Idle)   // 菜单/传送确认中装聋（同三个旧入口）
        {
            A11yLog.Info($"[NavMenu] {tk} 传送忽略：当前非空闲态（{CurrentMode}）");
            return;
        }
        var t = CurrentLock();
        if (t == null)
        {
            A11yLog.Info($"[NavMenu] {tk} 传送：一个锁都没有");
            Speak(BindingPrompts.NoLockForTeleport());
            return;
        }
        if (ReferenceEquals(t, _storyLock) && t.Station != null)
        {
            A11yLog.Info($"[NavMenu] {tk} 传送（剧情站）: {t.Name}");
            TryTeleportStation(t.Station);
            return;
        }
        A11yLog.Info($"[NavMenu] {tk} 传送: {t.Name}"
                     + $"（{(ReferenceEquals(t, _enemyLock) ? "怪物锁" : ReferenceEquals(t, _landmarkLock) ? "建筑锁" : "交互物锁")}）");
        RequestLockTeleport(t, farLanding: ReferenceEquals(t, _enemyLock), instant: true);
    }

    /// <summary>传送询问共用逻辑（2026-08-23 初版，08.22.4 抽取复用）：存活校验 → 实时坐标 → 同图判定 → 进入传送确认态。
    /// farLanding（2026-09-19 加，2026-10-20 改口径）= 怪物传送（2 米落点 + 不预载），否则按目标类型自动判（见 LockedTargetOffsetCm）。
    /// instant（2026-10-03）= 免询问直传（键盘专用，原 Alt+Shift+I/U/O，2026-10-04 起统一为 Shift+回车
    /// 走 <see cref="OnCurrentLockTeleportRequest"/>）：同样的校验照做，过了就直接
    /// <see cref="StartLockTeleport"/>，不进入 <see cref="Mode.TeleportConfirm"/>——组合键本身就是"想清楚了"的动作，
    /// 不必再学手柄那样选一轮确认。手柄路径（instant=false）行为完全不变。</summary>
    static void RequestLockTeleport(NavPoint? target, bool farLanding = false, bool instant = false)
    {
        if (target == null) return;
        // 手柄双击的请求可能晚于 F3 到达。只阻止新询问，不动导航或已发出的移动。
        if (!instant && SettingsMenu.IsOpen) return;
        // 动态目标存活校验（已死/已消失不给传；槽位清理由 PollLockedTarget 巡检负责）
        if (target.Actor != null)
        {
            if (target.Actor.IsDestroyed)
            {
                Speak("目标已消失，传送不了");
                return;
            }
            var bar = BGU_DataUtil.GetReadOnlyData<BUC_UnitBarInfoData>(target.Actor);
            if (bar != null && bar.IsDead)
            {
                Speak("目标已被击败，传送不了");
                return;
            }
        }
        var playerPos = WkUtils.GetControlledPawn()?.GetActorLocation();
        if (playerPos == null)
        {
            Speak("无法获取玩家位置");
            return;
        }
        // 目标坐标：动态目标取当前实时位置（同 SpeakTarget 惯例，怪跑了不传旧坐标）；
        // 土地庙取重生/交互点而非模型原点（2026-09-17，与剧情菜单同源）
        float tx = target.X, ty = target.Y, tz = target.Z;
        if (target.Actor != null && !target.Actor.IsDestroyed)
        {
            var p = EnvironmentScanner.ResolveLiveTargetPos(target.Actor);
            tx = p.X; ty = p.Y; tz = p.Z;
        }
        // 同图判定（与剧情传送入口一致，2026-09-18 图编号规则）：跨图不瞬移
        if (!MapBoundsProvider.IsSameMap(new FVector(tx, ty, tz), target.Name, target.Actor != null && !target.Actor.IsDestroyed))
        {
            A11yLog.Info($"[NavMenu] 锁定点传送：{target.Name} 跨图（不在当前地图），不瞬移");
            Speak($"{target.Name}不在当前地图，传送不了");
            return;
        }
        // 键盘免询问直传（2026-10-03 用户要求）：上面的存活/同图校验一条不少，照样会拦下来并出声。
        if (instant)
        {
            A11yLog.Info($"[NavMenu] 锁定点传送（键盘直传，免询问）: {target.Name} ({(target.Actor != null ? "实时目标" : "静态坐标")})");
            Speak($"传送至{target.Name}");
            StartLockTeleport(target, farLanding, tx, ty, tz);
            return;
        }
        _teleportPending = target;
        _teleportPendingFar = farLanding;
        _teleportChoice = true;
        CurrentMode = Mode.TeleportConfirm;
        A11yLog.Info($"[NavMenu] 锁定点传送确认: {target.Name} ({(target.Actor != null ? "实时目标" : "静态坐标")})");
        Speak($"是否传送至{target.Name}？十字键左右选确认或取消，按A键确定");
    }

    /// <summary>每次传送各保存一份出发时的锁和菜单。仅在这次传送确认到达后执行。</summary>
    internal static System.Action CaptureTeleportCleanup()
    {
        var landmark = _landmarkLock;
        var enemy = _enemyLock;
        var interact = _interactLock;
        var story = _storyLock;
        long revision = _menuRevision;
        return () => ClearTeleportTargets(landmark, enemy, interact, story, revision);
    }

    /// <summary>保留原有同步入口。异步传送须使用发起时保存的清理动作。</summary>
    public static void OnTeleportArrived() =>
        ClearTeleportTargets(_landmarkLock, _enemyLock, _interactLock, _storyLock, _menuRevision);

    static void ClearTeleportTargets(NavPoint? landmark, NavPoint? enemy, NavPoint? interact,
                                     NavPoint? story, long revision)
    {
        try
        {
            A11yLog.Info("[NavMenu] 传送完成：解除导航");
            RouteFollower.StopIfOwner(landmark);
            RouteFollower.StopIfOwner(enemy);
            RouteFollower.StopIfOwner(interact);
            RouteFollower.StopIfOwner(story);
            UnlockSlot(landmark);
            UnlockSlot(enemy);
            UnlockSlot(interact);
            UnlockSlot(story);
            if (_menuRevision != revision) return;
            _teleportPending = null;
            _teleportPendingFar = false;
            _teleportChoice = true;
            CurrentMode = Mode.Idle;
            _menuCount = 0;
            _menuChapter = null;
            _lines = null;
            _inStations = false;
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[NavMenu] 传送完成清理异常: {ex.Message}");
        }
    }
}
