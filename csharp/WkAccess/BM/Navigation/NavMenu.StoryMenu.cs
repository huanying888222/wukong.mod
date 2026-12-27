using System.Collections.Generic;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod;

namespace WkAccess.BM.Navigation;

/// <summary>
/// 剧情线路表、站点表、选站导航与退格层级（从 NavMenu 主文件分出的同一静态类）。
/// 仍共用主文件的 Mode、CurrentMode、四个锁、锁定入口与播报入口，没有第二份菜单状态或选站算法。
/// </summary>
public static partial class NavMenu
{
    // ── 剧情路线菜单状态（两级菜单 2026-08-31：线路表 + 站点表）──
    static int _menuCount;                        // 当前列表项数（线路表=线路数；站点表=当前线路站数）
    static int _sel;                              // 当前列表选中下标
    // 会话内浏览位置（只记焦点，不记导航目标，不落盘）。线路按打开菜单时的章节号分开；
    // 站点再按该章的线路序号分开，值都只是经校验的列表下标，不保存站点对象或整份数据。
    static readonly Dictionary<int, int> _lastLineByChapter = new();
    static readonly Dictionary<(int Chapter, int Line), int> _lastStationByChapterLine = new();
    static StoryData.StoryChapter? _menuChapter; // 当前菜单的章节表
    static List<StoryData.StoryLine>? _lines;    // 当前章节线路列表（两级菜单）
    static int _lineSel;                         // 当前线路下标（站点表态用）
    static bool _inStations;                     // false=在线路表选线路；true=在站点表选站点

    /// <summary>退格防抖（毫秒）：与设置菜单 <c>SettingsMenu.KEY_GUARD_MS</c> 同值同口径
    /// （2026-12-05 退格"返回上一级"照设置菜单写，见 <see cref="OnBackspace"/>）。</summary>
    const int BackGuardMs = 150;
    /// <summary>上一次退格的时刻（TickCount；0 = 还没按过。TickCount 可为负，所以判断要配 != 0）。</summary>
    static int _lastBackAt;

    /// <summary>读取本章记住的线路下标；没有记录或旧下标已越界时回落到首条有效线路。</summary>
    static int RestoreLineIndex(int chapter, int lineCount)
    {
        if (_lastLineByChapter.TryGetValue(chapter, out int index) &&
            index >= 0 && index < lineCount)
            return index;
        return 0;
    }

    /// <summary>读取本章本线路记住的站点下标；没有记录或旧下标已越界时回落到首个有效站点。</summary>
    static int RestoreStationIndex(int chapter, int line, int stationCount)
    {
        if (_lastStationByChapterLine.TryGetValue((chapter, line), out int index) &&
            index >= 0 && index < stationCount)
            return index;
        return 0;
    }

    /// <summary>
    /// 只把当前有效焦点写入会话内记忆；不确认、不锁定、不导航、不传送、不播报。
    /// 必须按 <see cref="_inStations"/> 分表：_sel 在两层分别是站点下标和线路下标，不能混写。
    /// 章节号只取本次打开菜单时保存的 <see cref="_menuChapter"/>，不会重读当前地图/章节。
    /// </summary>
    static void RememberCurrentBrowsePosition()
    {
        var chapter = _menuChapter;
        var lines = _lines;
        if (chapter == null || lines == null || chapter.ChapterId <= 0) return;

        if (_inStations)
        {
            if (_lineSel < 0 || _lineSel >= lines.Count) return;
            if (_sel < 0 || _sel >= lines[_lineSel].Route.Count) return;
            _lastStationByChapterLine[(chapter.ChapterId, _lineSel)] = _sel;
            return;
        }

        if (_sel < 0 || _sel >= lines.Count) return;
        _lastLineByChapter[chapter.ChapterId] = _sel;
    }

    /// <summary>长按上光标（只管剧情锁+菜单）：菜单中→退出；剧情已锁定→解锁（仅当导航由剧情锁发起才停）；
    /// Idle→呼出剧情路线菜单。不碰建筑/怪物/交互锁。2026-08-18/08-23：传送确认态长按上键→按来源退回
    /// （剧情来源回剧情菜单，锁定点来源回空闲并保留导航），再长按上键退出。</summary>
    public static void OnUpLongPress()
    {
        if (TutorialBlocked()) return;
        // 设置菜单开着 → 不开这一套剧情菜单（2026-09-22）：两套菜单同时在门里会各认一半按键、
        // 玩家不知道自己在跟谁说话。设置菜单里的「剧情站点」是同一个 _storyLock 槽，
        // 关掉设置菜单再长按上键，看到的还是它锁的那个站（状态不分叉）。
        if (SettingsMenu.IsOpen) return;
        if (CurrentMode == Mode.TeleportConfirm)
        {
            A11yLog.Info("[NavMenu] 传送确认长按上键：回剧情菜单");
            ExitTeleportConfirm();
            Speak("已取消传送");
            return;
        }
        if (CurrentMode == Mode.Selecting)
        {
            // 站点表态：长按上键返回线路表；线路表态：退出菜单
            if (_inStations)
            {
                _inStations = false;
                System.Threading.Interlocked.Increment(ref _menuRevision);
                _sel = _lineSel;
                _menuCount = _lines?.Count ?? 0;
                Speak("返回线路列表，" + SpeakCurrentText());
                return;
            }
            Exit("退出导航");
            return;
        }
        if (_storyLock != null)
        {
            RouteFollower.StopIfOwner(_storyLock);
            _storyLock = null;
            Speak("已解锁");
            return;
        }
        // 呼出闸（2026-10-05 用户要求）：主/支线站点菜单**只在战斗主界面能呼出，其他页面一律不允许**
        // （与 F3 设置菜单同一道闸，判据在 MenuGate 里）。放在最后这一行之前 = 只拦"要开门"那一下；
        // 上面那些分支（回线路表/退出菜单/取消传送/解剧情锁）一个字都不受影响——
        // 门开着时人可能已经走进背包/土地庙，那时候长按上键必须还能退出（2026-08-11 那条口径不变）。
        // 手柄那条路以前只被 XInputPoller 的 inputBlocked 挡着，mod 清单没收录的页面（大地图/拍照/炼丹）
        // 照样开得出来；键盘走 KeyBindings.OnStoryMenuKey 也是同一个洞。这一天两处一起堵上。
        if (!MenuGate.CanOpenInBattle(out string menuWhy))
        {
            A11yLog.Info($"[NavMenu] 长按上键：不开剧情站点菜单（只在战斗主界面能呼出，{menuWhy}）");
            return;
        }
        OpenStoryMenu();
    }

    /// <summary>退格（Backspace）：剧情站点菜单里"返回上一级"（2026-12-05 用户要求，
    /// 照设置菜单 <see cref="SettingsMenu.OnBack"/> 那套逐层退）。
    ///
    /// <para><b>层级与长按上键那套完全一致</b>（两处改的是同一组状态，不会分叉）：
    /// 站点表 → 线路表 → 退出菜单；传送确认框 → 取消（剧情菜单来源回菜单、锁定点来源回空闲）。
    /// 也就是说"按一下退格" = "长按一下上键"，只是少记一个键位。</para>
    ///
    /// <para><b>用户原话</b>：「我有几次在操作剧情站点表的时候，我习惯性想按退格键返回，结果没能返回上级」，
    /// 而且这一下当时落到了路标声呐上（<c>WaypointSonar.HandleBackspace</c>）——菜单没退、声呐反而被打开了。
    /// 所以调用点必须排在声呐之前（<see cref="A11yMod.UIActionBack.OnBackspace"/> 里那条顺序有注释）。</para>
    ///
    /// <para>返回 true = 这一下归剧情菜单（调用方就此打住）；菜单没开着返回 false = 退格照旧往下走，
    /// 原来的路（声呐 / 返回上一层）一个字不改。</para></summary>
    public static bool OnBackspace()
    {
        if (CurrentMode == Mode.Idle) return false;
        // 按住连发只退一层（150ms 逐键防抖，与设置菜单同值）：退格是"退一层"，一秒退好几层会直接退出菜单
        int now = Environment.TickCount;
        if (_lastBackAt != 0 && now - _lastBackAt < BackGuardMs) return true;
        _lastBackAt = now;

        if (CurrentMode == Mode.TeleportConfirm)
        {
            bool fromLock = _teleportPending != null;
            A11yLog.Info($"[NavMenu] 退格：取消传送确认（{(fromLock ? "锁定点来源 → 回空闲" : "剧情菜单来源 → 回菜单")}）");
            ExitTeleportConfirm();
            Speak("已取消传送");
            return true;
        }

        // Selecting：站点表 → 线路表 ／ 线路表 → 退出菜单（与 OnUpLongPress 的那两个分支逐字对应）
        if (_inStations)
        {
            // 先按站点层记下当前位置，再切回线路层；_sel 的身份在这里换了，不能再写站点表。
            RememberCurrentBrowsePosition();
            _inStations = false;
            System.Threading.Interlocked.Increment(ref _menuRevision);
            _sel = _lineSel;
            _menuCount = _lines?.Count ?? 0;
            RememberCurrentBrowsePosition();
            A11yLog.Info("[NavMenu] 退格：站点表 → 线路表");
            Speak("返回线路列表，" + SpeakCurrentText());
            return true;
        }
        RememberCurrentBrowsePosition();
        A11yLog.Info("[NavMenu] 退格：线路表 → 退出剧情菜单");
        Exit("退出导航");
        return true;
    }

    /// <summary>
    /// 剧情路线菜单（2026-08-10 定稿）：列出当前章节全部站点（主线顺序），十字键上下翻站、A 键锁定导航。
    /// 不做任何游戏进度记录或持久化——玩家自己掌握进度；会话内只记菜单浏览焦点，乱跳站自行承担路线断裂。
    /// </summary>
    static void OpenStoryMenu()
    {
        try
        {
            int chapter = StoryData.GetCurrentChapter();
            if (chapter <= 0)
            {
                Speak("不知道现在在第几章，无法推荐剧情站点");
                return;
            }
            _menuChapter = StoryData.GetChapter(chapter);
            if (_menuChapter == null)
            {
                A11yLog.Warning($"[NavMenu] 剧情表未加载（chapter={chapter}）");
                Speak("剧情数据加载失败");
                return;
            }
            _lines = StoryData.GetLines(_menuChapter);
            if (_lines.Count == 0)
            {
                A11yLog.Warning($"[NavMenu] 剧情表无线路（chapter={chapter}）");
                Speak("剧情数据加载失败");
                return;
            }
            _inStations = false;
            _lineSel = RestoreLineIndex(chapter, _lines.Count);
            _sel = _lineSel;
            _menuCount = _lines.Count;
            CurrentMode = Mode.Selecting;
            // 默认首次也归一化写入首项；旧下标越界时写回安全回落值。只写本章。
            RememberCurrentBrowsePosition();
            A11yLog.Info($"[NavMenu] 剧情菜单: 第{chapter}章 {_menuChapter.Name} 共{_lines.Count}条线路，恢复到{_lines[_sel].Name}");
            // 合并成一句播报：两次打断式连发第二句会掐掉第一句（2026-08-10 修复）
            var first = SpeakCurrentText();
            var msg = $"剧情菜单，{_menuChapter.Name}，共{_lines.Count}条线路";
            if (!string.IsNullOrEmpty(first)) msg += "，" + first;
            Speak(msg);
        }
        catch (System.Exception ex)
        {
            A11yLog.Error($"[NavMenu] 打开剧情菜单异常: {ex.Message}");
            Exit("菜单打开失败");
        }
    }

    /// <summary>播报当前菜单项。</summary>
    static void SpeakCurrent() => Speak(SpeakCurrentText());

    /// <summary>当前选中的线路（站点表态用）；null=无效。</summary>
    static StoryData.StoryLine? CurrentLine =>
        _lines != null && _lineSel >= 0 && _lineSel < _lines.Count ? _lines[_lineSel] : null;

    /// <summary>当前选中的站点（站点表态用）；null=无效。</summary>
    static StoryData.StoryStation? CurrentStation
    {
        get
        {
            var line = CurrentLine;
            if (line == null || _sel < 0 || _sel >= line.Route.Count) return null;
            return line.Route[_sel];
        }
    }

    /// <summary>拼装当前菜单项播报文本：**只念「序号、名字」**——线路表「1、主线」，站点表「6、浮屠界-下层」。
    /// 2026-10-03 用户要求精简（原话「第6站，共49站，浮屠界-下层，土地庙，右后方，175米，不要播报这么冗长，
    /// 直接6、浮屠界下层就好」；这条精简在 docs/设置菜单-实施计划.md §11 遗留问题第 1 条挂了很久）。
    /// 砍掉的信息都有别处接着说：类型/可选/隐藏/最后一站/坐标可能不准在**锁定那一刻**由
    /// <see cref="LockStationCore"/> 一并念（「已锁定，名字，方位，N米，…」）；线路条数与每线站数在
    /// 开菜单（"共N条线路"）和进线路（"进入主线，共49站"）时各报一次，浏览时不必重复。
    /// 2026-10-03 当天追加（用户原话「那个6、浮屠戒，后面也带上距离吧」）：**站点行末尾把距离加回来**
    /// （「6、浮屠界-下层，175米」），方位仍不念（锁定那一刻会念）。距离要解析站点坐标，
    /// 所以翻站又走一次 <see cref="StoryData.ResolveStation"/>（含全场景交互物枚举 + 坐标校准记录），
    /// 这是用户点名要的代价；解析不到（没走到附近/actor 没出生）就只念序号与站名。</summary>
    static string SpeakCurrentText()
    {
        if (CurrentMode != Mode.Selecting || _menuCount == 0 || _menuChapter == null) return "";

        // 线路表态：报"1、主线"（原来的"第1条，共4条，主线，共49站"与开菜单那句"共4条线路"重复；
        // 线路行不带距离——线路没有自己的坐标，用户要的是站点行）
        if (!_inStations)
        {
            if (_lines == null || _sel < 0 || _sel >= _lines.Count) return "";
            var line = _lines[_sel];
            return $"{_sel + 1}、{line.Name}";
        }

        var st = CurrentStation;
        if (st == null) return "";
        return StationText(st, _sel, _menuCount);
    }

    /// <summary>站点播报文本（菜单与设置面板共用，2026-09-22 从 SpeakCurrentText 抽出）：
    /// 「6、浮屠界-下层，175米」＝序号 + 站名 +（解析得到时）距离。两套入口念法必须一致，否则同一个站两个说法。
    /// 2026-10-03 定稿：类型/可选/隐藏/最后一站/方位/坐标可能不准都不再念（精简），
    /// 只有距离按用户要求留在行尾；方位与类型在锁定那一刻由 <see cref="LockStationCore"/> 念。
    /// total：只为了不改两处调用方的签名而留着，播报里不再念（原来念的是"共N站"）。</summary>
    public static string StationText(StoryData.StoryStation st, int index, int total)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(index + 1).Append('、').Append(st.Name);
        var playerPos = WkUtils.GetControlledPawn()?.GetActorLocation();
        if (playerPos != null)
        {
            try
            {
                var res = StoryData.ResolveStation(st, playerPos.Value.X, playerPos.Value.Y, playerPos.Value.Z);
                if (res != null)
                {
                    double dx = res.Pos.X - playerPos.Value.X, dy = res.Pos.Y - playerPos.Value.Y;
                    double dist = System.Math.Sqrt(dx * dx + dy * dy) / 100.0;
                    sb.Append('，').Append((int)System.Math.Round(dist)).Append('米');
                }
                else
                {
                    A11yLog.Info($"[NavMenu] 剧情点未匹配（菜单播报）: {st.Name}");
                }
            }
            catch (Exception ex) { A11yLog.Warning($"[NavMenu] 菜单播报解析站点异常: {ex.Message}"); }
        }
        return sb.ToString();
    }

    /// <summary>菜单上键：上一站（仅 Selecting）。</summary>
    public static void OnUp()
    {
        if (CurrentMode != Mode.Selecting || _menuCount == 0) return;
        _sel = (_sel - 1 + _menuCount) % _menuCount;
        RememberCurrentBrowsePosition();
        SpeakCurrent();
    }

    /// <summary>菜单下键：下一站（仅 Selecting）。</summary>
    public static void OnDown()
    {
        if (CurrentMode != Mode.Selecting || _menuCount == 0) return;
        _sel = (_sel + 1) % _menuCount;
        RememberCurrentBrowsePosition();
        SpeakCurrent();
    }

    /// <summary>菜单确认键（仅 Selecting）：锁定当前站并启动导航。</summary>
    public static void OnConfirm()
    {
        if (CurrentMode != Mode.Selecting || _menuCount == 0 || _menuChapter == null) return;

        // 线路表态：A 键进入站点表
        if (!_inStations)
        {
            if (_lines == null || _sel < 0 || _sel >= _lines.Count) return;
            int lineIndex = _sel;
            var line = _lines[lineIndex];
            // 线路层焦点立即记入线路表，不依赖随后是否进入成功。
            RememberCurrentBrowsePosition();
            _lineSel = lineIndex;
            if (line.Route.Count == 0)
            {
                // 不进入站点层，不把临时归零的站点下标写进线路或站点记忆：
                // _sel 仍是这次尝试的线路焦点，回到线路表后不得跳到第一条。
                A11yLog.Warning($"[NavMenu] 线路无站点: {line.Name}");
                _menuCount = _lines.Count;
                _sel = lineIndex;
                Speak("该线路没有站点");
                return;
            }

            // 线路与站点共用 Selecting。切层时旧手柄按住也必须失效。
            _inStations = true;
            System.Threading.Interlocked.Increment(ref _menuRevision);
            _menuCount = line.Route.Count;
            _sel = RestoreStationIndex(_menuChapter.ChapterId, lineIndex, _menuCount);
            RememberCurrentBrowsePosition();
            A11yLog.Info($"[NavMenu] 进入线路: {line.Name} 共{_menuCount}站");
            Speak($"进入{line.Name}，共{_menuCount}站，" + SpeakCurrentText());
            return;
        }

        var st = CurrentStation;
        if (st == null) return;
        RememberCurrentBrowsePosition();
        var menuChapter = _menuChapter;
        ExitMenuState();         // 先收菜单再锁站（原逻辑：锁定播报时菜单已经不在门里）
        LockStationCore(st, menuChapter);
    }

    /// <summary>收菜单态（不播报、不动锁与导航）。</summary>
    static void ExitMenuState()
    {
        CurrentMode = Mode.Idle;
        _menuCount = 0;
        _menuChapter = null;
        _lines = null;
        _inStations = false;
    }

    /// <summary>锁定剧情站并开始导航：菜单 A 键与设置面板「剧情站点 → 导航」共用（2026-09-22 抽出）。
    /// 两套入口必须是同一段代码——不然同一个站会念出两种说法、锁定行为也会各写一份。
    /// 站点解析不到 → 已播报原因并返回 false。</summary>
    static bool LockStationCore(StoryData.StoryStation st, StoryData.StoryChapter? chapter)
    {
        var playerPos = WkUtils.GetControlledPawn()?.GetActorLocation();
        StoryData.StationResolve? res = null;
        if (playerPos != null)
        {
            try { res = StoryData.ResolveStation(st, playerPos.Value.X, playerPos.Value.Y, playerPos.Value.Z); }
            catch { }
        }
        if (res == null || playerPos == null)
        {
            A11yLog.Warning($"[NavMenu] 剧情点未匹配: {st.Name} (chapter={chapter?.ChapterId ?? 0})");
            Speak($"未找到{st.Name}，走到附近再试");
            return false;
        }

        // 剧情锁独立槽（2026-08-10：不再复用建筑槽——剧情导航只能由长按上键解锁）
        _storyLock = new NavPoint
        {
            Name = st.Name,
            X = res.Pos.X, Y = res.Pos.Y, Z = res.Pos.Z,
            Actor = res.Actor,
            Station = st,   // 短按上键实时播报时重新解析用（Boss 出生后能拿到真身坐标，2026-09-19）
        };
        _lastLockSlot = _storyLock;
        NoteLockAttached();   // 锁定挂上时刻（路标声呐"后挂优先"比较用，2026-10-09）

        A11yLog.Info($"[NavMenu] 锁定剧情第{chapter?.ChapterId ?? 0}章站点: {st.Name} ({(res.Actor != null ? "实时目标" : "静态坐标兜底")})"
                     + $" 人=({playerPos.Value.X:F0},{playerPos.Value.Y:F0},{playerPos.Value.Z:F0}) 目标=({res.Pos.X:F0},{res.Pos.Y:F0},{res.Pos.Z:F0})");

        double dx = res.Pos.X - playerPos.Value.X;
        double dy = res.Pos.Y - playerPos.Value.Y;
        double dist = System.Math.Sqrt(dx * dx + dy * dy) / 100.0;
        double az = CalcAzimuth(playerPos.Value, res.Pos.X, res.Pos.Y);
        var dir = EnvironmentScanner.AzimuthToWord(az);

        var sb = new System.Text.StringBuilder();
        sb.Append("已锁定，").Append(st.Name).Append('，').Append(dir)
          .Append('，').Append((int)System.Math.Round(dist)).Append('米');
        if (st.Optional) sb.Append("，可打可不打");
        if (st.Hidden) sb.Append("，隐藏站");
        if (st.Final) sb.Append("，最后一站");
        if (res.CoordsFallback) sb.Append("，坐标可能不准");
        // 备注播报（2026-08-19 移除：与菜单播报一致，剧情站备注不再念，统一简洁格式）
        Speak(sb.ToString());

        // 近距（<100m）HRTF 方位"叮"
        if (SpatialBeep.IsReady && dist < 100)
            PlayNearBeep(new FVector(res.Pos.X, res.Pos.Y, res.Pos.Z), az, dist);

        StealNavigation(_storyLock);   // 导航归别人 → 撕旧票（锁与导航一一对应）
        // backup = 备用坐标（areas.json 岸边点）：主坐标（Boss 实测水面位置）寻路失败时重试用（2026-08-14）
        // arriveRadius = 本站到达半径覆盖（story.json，米）：坐标压在过场触发盒正中的站收紧到达判定，
        // 免得"已到达"落在盒子外面、人停下却触发不了剧情（2026-09-29 铁球路，见站点的 arriveRadius 字段）
        RouteFollower.StartFollowTo(st.Name, res.Pos.X, res.Pos.Y, res.Pos.Z, _storyLock, res.BackupPos, st.ArriveRadius);
        return true;
    }

    /// <summary>面板路径（设置菜单 →「剧情站点」→ 导航）：等价于在剧情菜单里对当前站按 A 键。
    /// 与长按上键那套**共用同一个 _storyLock 槽和同一段锁定代码**，两套看到的是同一个状态（计划 §2.3①）。</summary>
    public static bool TryLockStation(StoryData.StoryStation st)
        => LockStationCore(st, StoryData.GetChapter(StoryData.GetCurrentChapter()));
}
