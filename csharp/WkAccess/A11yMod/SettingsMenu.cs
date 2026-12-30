using WkAccess.A11y;
using WkAccess.BM;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

/// <summary>
/// 模组设置负责分组、条目、明细和操作。剧情与收集由 NavMenu 管理，改键走游戏设置中的 WK Access。
/// 打开时暂停普通播报，关闭时释放本菜单持有的预览和输入状态。
/// </summary>
public static class SettingsMenu
{
    const int KEY_GUARD_MS = 150;   // 按键防抖（同 ReviewMode.NavGate，防按住连响）
    const int LEVEL_ACTION = 3;     // 第 3 层：明细项的动作（站点的「导航／传送」、箱子的「导航」）
    /// <summary>第 4 层：明细项"再往里钻"的纯浏览列表（2026-11-08 加，片尾演职表第一个用）。
    /// 与动作层的区别：这里只是 ↑↓ 一行行念，不执行任何动作、不关菜单。</summary>
    const int LEVEL_ENTRY = 4;

    static bool _open;
    static int _level;      // 0=分组，1=条目，2=明细列表，3=明细项的动作
    static int _groupIdx;
    static int _itemIdx;
    // AD659 第 50 项最小接线：只在带 Children 的栏目内临时下钻，原平级组仍走旧路径。
    static readonly List<SettingGroup> _groupTrail = new();
    static readonly List<int> _trailIndex = new();

    // 条目缓存：只有动态组（「剧情站点」「章节宝箱概览」「打坐点概览」）是动态的（条目随当前章节变），
    // 进组时算一次，别每次按键都重建一遍 SettingDef。静态组直接用注册表里的 Items。
    static SettingGroup? _itemsGroup;
    static List<SettingDef>? _items;

    // 明细子树（第 2/3 层）：当前列表 + 选中项 + 选中动作
    static MenuList? _list;
    static int _listIdx;
    static int _actionIdx;

    // 第 4 层（纯浏览）：当前段的行 + 选中行（2026-11-08，片尾演职表）
    static List<string>? _entries;
    static int _entryIdx;

    // 防抖时刻：**每个键各自一个**。原来六个键共用一个 _lastKeyAt，
    // 结果"按完↑马上按回车"会被当成同一次抖动吞掉（也是 2026-09-22 一起修的）。
    static int _lastUpAt, _lastDownAt, _lastLeftAt, _lastRightAt, _lastEnterAt, _lastBackAt;
    static bool _soundHintSaid;

    public static bool IsOpen => _open;
    /// <summary>第41项：已进入「无障碍提示音」根的子组（导航/战斗/剧情）内；手柄接线只在此时接管导航键。</summary>
    public static bool IsSoundMenuActive => _open && _groupTrail.Count > 0
        && SoundMenuRuntime.IsSoundRoot(_groupTrail[_groupTrail.Count - 1]);
    /// <summary>当前正停在第1层的提示音条目上，且该条目提供了试听出口。</summary>
    public static bool CanPreviewSound => _open && _level == 1
        && SoundMenuRuntime.IsSoundGroup(CurrentGroup) && CurrentItem?.PreviewAction != null;

    /// <summary>浏览到音效条目时播放一次当前声音。</summary>
    static void PreviewCurrentSound()
    {
        if (!CanPreviewSound) return;
        try { CurrentItem!.PreviewAction!(); }
        catch (Exception ex) { A11yLog.Warning($"[SettingsMenu] 提示音试听失败: {ex.GetType().Name}"); }
    }

    public static void Toggle()
    {
        if (_open) Close();
        else Open();
    }

    internal static void OpenReview()
    {
        if (!_open || _level != 0 || !ReferenceEquals(CurrentGroup, SettingsRegistry.ReviewGroup)) return;
        var parent = CurrentGroup;
        HandOff();
        bool ReturnToReviewGroup() => OpenGroup(parent);
        if (!ReviewMode.FromSettings(ReturnToReviewGroup)) ReturnToReviewGroup();
    }

    public static void Open() => OpenGroup(null);

    static bool OpenGroup(SettingGroup? restore)
    {
        if (_open || (restore != null && !FThreading.IsInGameThread())) return false;
        // 复查记录开着就不开菜单（2026-09-23 用户明确要求**不要动复查**：原来这里调
        // ReviewMode.Close() 替用户关复查，属于越权改别人的状态。现在改成"你先把复查关了"。
        if (ReviewMode.IsOpen)
        {
            Speak(BindingPrompts.SettingsWhileReviewOpen());
            return false;
        }
        // 2026-10-04 深夜用户要求：**F3 只在战斗页面能呼出**（与 F2 剧情菜单同口径），判据见 MenuGate。
        // 静默不开口（只留日志）——与 F2 那条、以及 KeyboardHotkeys.WorldKeyOk 那一路完全一致：
        // 键位被闸挡下时不出声，免得"按一下 F3 念一句解释"变成新的噪声源。
        if (!MenuGate.CanOpenInBattle(out string why))
        {
            A11yLog.Info($"[SettingsMenu] 忽略 F3：{why}（设置菜单只在战斗主界面能开）");
            return false;
        }
        int index = 0;
        if (restore != null)
        {
            if (NavMenu.CurrentMode != NavMenu.Mode.Idle) return false;
            var groups = SettingsRegistry.Groups;
            while (index < groups.Count && !ReferenceEquals(groups[index], restore)) ++index;
            if (index == groups.Count) return false;
        }
        NavMenu.HandOffToSettings();
        MenuGate.CancelPendingExit();
        _open = true;
        _level = 0;
        _groupIdx = index;
        _itemIdx = 0;
        _items = null;
        _itemsGroup = null;
        _groupTrail.Clear();
        _trailIndex.Clear();
        _list = null;
        _listIdx = 0;
        _actionIdx = 0;
        _entries = null;
        _entryIdx = 0;
        _soundHintSaid = false;
        A11yTolk.Suppressed = true;                  // 静音其他播报
        // 2026-09-23 留痕：以前开/关菜单不写日志，事后没法判断"某句没声"是不是被静音闸挡的
        A11yLog.Info("[SettingsMenu] 打开（静音闸 ON：除菜单自身外的播报全部静音；A11yTolk 会逐条留痕）");
        Speak((restore == null ? "设置菜单，" : "") + CurrentText());
        return true;
    }

    public static void Close()
    {
        if (!_open) return;
        StopSoundPreview();
        _open = false;
        _entries = null;
        _entryIdx = 0;
        _groupTrail.Clear();
        _trailIndex.Clear();
        Speak("设置菜单关闭");
        A11yTolk.Suppressed = false;
        AudioDescriptionHandler.ResumeDescription();
        A11yLog.Info("[SettingsMenu] 关闭（静音闸 OFF）");
    }

    /// <summary>卸载/热重载：静默复位（不播报、解除静音闸）。</summary>
    public static void Stop()
    {
        StopSoundPreview();
        _open = false;
        _groupTrail.Clear();
        _trailIndex.Clear();
        A11yTolk.Suppressed = false;
        A11yLog.Info("[SettingsMenu] Stop（热重载/卸载）：静音闸复位 OFF");
    }

    /// <summary>静默关门，把话筒让给接下来的动作（剧情导航/传送、复查播报记录）。
    /// 不念"设置菜单关闭"——那句话会掐掉接手功能的播报。**必须解除静音闸**，
    /// 否则接手的功能一开口就被自己人闸掉（菜单开门期间其他播报全静音）。</summary>
    public static void HandOff()
    {
        StopSoundPreview();
        _open = false;
        _groupTrail.Clear();
        _trailIndex.Clear();
        A11yTolk.Suppressed = false;
        AudioDescriptionHandler.ResumeDescription();
        A11yLog.Info("[SettingsMenu] 静默让位（静音闸 OFF）");
    }

    // 呼出闸（"F3 只在战斗主界面能开"）2026-10-05 搬到 MenuGate：F2 与手柄长按上键的剧情站点菜单
    // 也要同一道闸，两扇门共用一份判据。见 A11yMod/MenuGate.cs。

    // ── 第 2 层入口 ─────────────────────────────────────────────

    /// <summary>进入某条线路的站点列表（面板里的「主线／支线X」回车）：包成通用明细列表，
    /// 每站两个动作「导航／传送」（与长按上键那套共用 NavMenu 里的同一段代码）。</summary>
    public static void EnterList(MenuList list)
    {
        if (!_open) return;
        if (list.Items.Count == 0)
        {
            A11yLog.Info($"[SettingsMenu] 列表为空: {list.Title} {list.Header}");
            Speak(string.IsNullOrEmpty(list.Header) ? $"{list.Title}是空的" : list.Header);
            return;
        }
        _list = list;
        _listIdx = 0;
        _entries = null;
        _entryIdx = 0;
        _level = 2;
        A11yLog.Info($"[SettingsMenu] 进入列表: {list.Title} 共{list.Items.Count}项"
                     + (string.IsNullOrEmpty(list.Header) ? "" : $" ({list.Header})"));
        // 合成一句念：列表名 + 摘要 + 第一项。分两次打断式播报会掐掉前一句（读屏软件里的老坑）。
        var first = CurrentText();
        var msg = string.IsNullOrEmpty(list.Header) ? list.Title : $"{list.Title}，{list.Header}";
        if (!string.IsNullOrEmpty(first)) msg += "，" + first;
        Speak(msg);
    }

    public static void OnUp()
    {
        if (!_open || !KeyGate(ref _lastUpAt)) return;
        StopSoundPreview();
        switch (_level)
        {
            case 0:
                _groupIdx = (_groupIdx - 1 + VisibleGroups.Count) % VisibleGroups.Count;
                break;
            case 1:
                var n = CurrentItems.Count;
                if (n > 0) _itemIdx = (_itemIdx - 1 + n) % n;
                break;
            case 2:
                if (_list != null && _list.Items.Count > 0)
                    _listIdx = (_listIdx - 1 + _list.Items.Count) % _list.Items.Count;
                break;
            case LEVEL_ENTRY:
                if (_entries != null && _entries.Count > 0)
                    _entryIdx = (_entryIdx - 1 + _entries.Count) % _entries.Count;
                break;
            default:
                _actionIdx = 0;   // 多选一：↑/← 选第一个动作（如「导航」）
                break;
        }
        AnnounceCurrent();
    }

    public static void OnDown()
    {
        if (!_open || !KeyGate(ref _lastDownAt)) return;
        StopSoundPreview();
        switch (_level)
        {
            case 0:
                _groupIdx = (_groupIdx + 1) % VisibleGroups.Count;
                break;
            case 1:
                var n = CurrentItems.Count;
                if (n > 0) _itemIdx = (_itemIdx + 1) % n;
                break;
            case 2:
                if (_list != null && _list.Items.Count > 0)
                    _listIdx = (_listIdx + 1) % _list.Items.Count;
                break;
            case LEVEL_ENTRY:
                if (_entries != null && _entries.Count > 0)
                    _entryIdx = (_entryIdx + 1) % _entries.Count;
                break;
            default:
                _actionIdx = LastActionIndex;   // 多选一：↓/→ 选最后一个动作（如「传送」）
                break;
        }
        AnnounceCurrent();
    }

    public static void OnLeft()
    {
        if (!_open || !KeyGate(ref _lastLeftAt)) return;
        StopSoundPreview();
        if (_level == LEVEL_ACTION) { _actionIdx = 0; AnnounceCurrent(); return; }
        var d = CurrentItem;
        if (d == null || d.Kind != SettingKind.Int) { AnnounceCurrent(); return; }
        try { SettingsRegistry.SetInt(d, SettingsRegistry.ReadInt(d) - d.Step); }
        catch (Exception ex) { A11yLog.Error($"[SettingsMenu] 调值异常: {ex.Message}"); }
    }

    public static void OnRight()
    {
        if (!_open || !KeyGate(ref _lastRightAt)) return;
        StopSoundPreview();
        if (_level == LEVEL_ACTION) { _actionIdx = LastActionIndex; AnnounceCurrent(); return; }
        var d = CurrentItem;
        if (d == null || d.Kind != SettingKind.Int) { AnnounceCurrent(); return; }
        try { SettingsRegistry.SetInt(d, SettingsRegistry.ReadInt(d) + d.Step); }
        catch (Exception ex) { A11yLog.Error($"[SettingsMenu] 调值异常: {ex.Message}"); }
    }

    public static void OnEnter()
    {
        if (!_open || !KeyGate(ref _lastEnterAt)) return;
        StopSoundPreview();
        switch (_level)
        {
            case 0:
            {
                // 「复查记录」这种"入口型"组：回车直接执行，不往下钻
                if (CurrentGroup.EnterAction != null)
                {
                    A11yLog.Info($"[SettingsMenu] 组动作: {CurrentGroup.Name}");
                    try { CurrentGroup.EnterAction(); }
                    catch (Exception ex) { A11yLog.Error($"[SettingsMenu] 组动作异常 {CurrentGroup.Name}: {ex.Message}"); }
                    return;
                }
                // AD659 第 50 项：上级栏目只用于下钻到子组，不把 Children 当 SettingDef；叶子组保持原流程。
                if (CurrentGroup.Children.Count > 0)
                {
                    var parent = CurrentGroup;
                    _groupTrail.Add(parent);
                    _trailIndex.Add(_groupIdx);
                    _groupIdx = 0;
                    _itemIdx = 0;
                    _items = null;
                    _itemsGroup = null;
                    A11yLog.Info($"[SettingsMenu] 进入子组: {CurrentGroup.Name}");
                    if (!_soundHintSaid && SoundMenuRuntime.IsSoundRoot(parent))
                    {
                        _soundHintSaid = true;
                        Speak(CurrentText() + SoundMenuRuntime.EnterHint);
                    }
                    else AnnounceCurrent();
                    return;
                }
                var items = CurrentItems;
                if (items.Count == 0)
                {
                    // 动态组在游戏外/剧情表没加载时判不出章节（条目为空）
                    Speak(CurrentGroup.ItemsProvider != null
                          ? (string.IsNullOrEmpty(CurrentGroup.EmptyHint) ? "这一组现在是空的" : CurrentGroup.EmptyHint)
                          : "这一组是空的");
                    return;
                }
                _level = 1;
                _itemIdx = 0;
                AnnounceCurrent();
                return;
            }
            case 1:
            {
                var d = CurrentItem;
                if (d == null) return;
                // 「明细列表型」条目（剧情线路 / 宝箱分类）：回车往下钻一层，不执行动作
                if (d.DetailProvider != null)
                {
                    MenuList? detail = null;
                    try { detail = d.DetailProvider(); }
                    catch (Exception ex)
                    {
                        FailureLog.Report("设置菜单", "打开明细", "构建列表", ex,
                            "提示这一项现在打不开，菜单保持可操作");
                    }
                    if (detail == null)
                    {
                        Speak("这一项现在打不开");
                        return;
                    }
                    FailureLog.Recover("设置菜单", "打开明细", "构建列表", "列表已打开");
                    EnterList(detail);
                    return;
                }
                // 模块 setter 出错不许把菜单/静音闸卡死：兜住记日志（设置类模块都是纯字段赋值，正常不会抛）
                try
                {
                    switch (d.Kind)
                    {
                        case SettingKind.Bool: SettingsRegistry.ToggleBool(d); break;   // 自带播报"名称：开/关"
                        case SettingKind.Int:
                            // 第41项：音量项按回车/A听本路用途，不借机改数值；左/右仍照旧调一级并播报。
                            string description = SoundMenuRuntime.DescriptionFor(d);
                            if (d.Unit == "%" && description.Length > 0) Speak(description);
                            else SettingsRegistry.SpeakValue(d);
                            break;
                        // 循环型（2026-10-27，「声呐音色」）：切下一种，**只念新值 + 同时响一声**（见 CycleNext）
                        case SettingKind.Cycle: SettingsRegistry.CycleNext(d); break;
                        case SettingKind.Action: d.RunAction?.Invoke(); break;
                    }
                }
                catch (Exception ex) { A11yLog.Error($"[SettingsMenu] 条目动作异常 {d.Key}: {ex.Message}"); }
                return;
            }
            case 2:
                if (_list == null || _list.Items.Count == 0) return;
                {
                    // 第 4 层入口（2026-11-08，片尾演职表）：这一条自己带"往里钻"的行 → 纯浏览层
                    var it0 = CurrentListItem;
                    if (it0 != null && it0.Drill != null)
                    {
                        List<string>? rows = null;
                        try { rows = it0.Drill(); }
                        catch (Exception ex) { A11yLog.Warning($"[SettingsMenu] 浏览列表构建异常: {ex.Message}"); }
                        if (rows == null || rows.Count == 0)
                        {
                            Speak("这一段没有名单");
                            return;
                        }
                        _entries = rows;
                        _entryIdx = 0;
                        _level = LEVEL_ENTRY;
                        A11yLog.Info($"[SettingsMenu] 进入浏览: {_list?.Title} 共{rows.Count}行");
                        AnnounceCurrent();
                        return;
                    }

                    // ★ 2026-11-06 用户口径：「那个用完了按完听提示会退出菜单的机制如果其他几个概览
                    //   还在用的话，也改为听完提示依旧还在菜单里，只有选了导航或者传送后菜单才退出。」
                    // 所以"只能念一句"的条目（Explain != null 且没有动作）**当场念完就留在列表里**，
                    // 不进动作层、也不 HandOff()——动作层只留给「导航」「传送」。
                    // 没有动作也没有 Explain 的条目（理论上不该有）同样不进动作层：
                    // 进去只会得到一层"什么都没得选"的菜单，按什么键都没声。
                    var it = CurrentListItem;
                    if (it != null && it.Actions.Count == 0)
                    {
                        if (it.Explain != null)
                        {
                            string text = "";
                            try { text = it.Explain(); }
                            catch (Exception ex) { A11yLog.Warning($"[SettingsMenu] 提示文本异常: {ex.Message}"); }
                            if (!string.IsNullOrEmpty(text))
                            {
                                A11yLog.Info($"[SettingsMenu] 提示（不关菜单）: {text}");
                                Speak(text);
                            }
                        }
                        return;
                    }
                }
                _level = LEVEL_ACTION;
                _actionIdx = 0;   // 默认停在第一个动作（「导航」）：误按回车也不会把人传走
                AnnounceCurrent();
                return;
            case LEVEL_ENTRY:
                // 第 4 层（纯浏览）：回车 = 重念当前行，不执行动作、不换层
                AnnounceCurrent();
                return;
            default:
                RunCurrentAction();
                return;
        }
    }

    public static void OnBack()
    {
        if (!_open || !KeyGate(ref _lastBackAt)) return;
        StopSoundPreview();
        switch (_level)
        {
            case 0:
                if (_groupTrail.Count > 0)
                {
                    int last = _groupTrail.Count - 1;
                    _groupTrail.RemoveAt(last);
                    _groupIdx = _trailIndex[last];
                    _trailIndex.RemoveAt(last);
                    _itemIdx = 0;
                    _items = null;
                    _itemsGroup = null;
                    AnnounceCurrent();
                    return;
                }
                Close();
                return;
            case 1:
                _level = 0;
                _items = null;        // 退出动态组就别留着旧条目
                _itemsGroup = null;
                AnnounceCurrent();
                return;
            case 2:
                _level = 1;
                _list = null;
                AnnounceCurrent();
                return;
            case LEVEL_ENTRY:
                _level = 2;
                _entries = null;
                AnnounceCurrent();
                return;
            default:
                _level = 2;
                AnnounceCurrent();
                return;
        }
    }

    /// <summary>执行当前明细项的选中动作（第 3 层）。先**静默**关门（不念"设置菜单关闭"，
    /// 否则会掐掉执行结果），再交给动作自己（动作负责发声与执行）。
    /// <para><b>2026-11-06 规矩</b>：动作层只许有「导航」「传送」——它们要回游戏里播报，所以必须让位关门。
    /// 凡"只念一句话"的条目一律挂 <see cref="MenuListItem.Explain"/>（见 <see cref="OnEnter"/> 的 case 2），
    /// 念完留在菜单里。加新动作前先问一句：这个动作真的要离开菜单吗？</para></summary>
    static void RunCurrentAction()
    {
        var item = CurrentListItem;
        if (item == null || item.Actions.Count == 0) return;
        var act = item.Actions[Math.Min(_actionIdx, item.Actions.Count - 1)];
        A11yLog.Info($"[SettingsMenu] 执行动作: {act.Name}");
        HandOff();
        try { act.Run(); }
        catch (Exception ex)
        {
            A11yLog.Error($"[SettingsMenu] 动作执行异常 {act.Name}: {ex.Message}");
            Speak("执行失败");
        }
    }

    /// <summary>剧情站点的「导航／传送」（明细列表的动作体，与长按上键那套共用 NavMenu 里的代码）。
    /// 菜单已在 RunCurrentAction 里静默关掉，这里只管执行。</summary>
    static IReadOnlyList<SettingGroup> VisibleGroups => _groupTrail.Count == 0
        ? SettingsRegistry.Groups
        : _groupTrail[_groupTrail.Count - 1].Children;

    static SettingGroup CurrentGroup => VisibleGroups[_groupIdx];

    /// <summary>当前组的条目列表（动态组现算并缓存）。</summary>
    static List<SettingDef> CurrentItems
    {
        get
        {
            var g = CurrentGroup;
            if (g.ItemsProvider == null) return g.Items;
            if (_items == null || !ReferenceEquals(_itemsGroup, g))
            {
                _itemsGroup = g;
                _items = g.ResolveItems();
            }
            return _items;
        }
    }

    static SettingDef? CurrentItem
    {
        get
        {
            if (_level != 1) return null;
            var items = CurrentItems;
            if (_itemIdx < 0 || _itemIdx >= items.Count) return null;
            return items[_itemIdx];
        }
    }

    /// <summary>当前明细列表里选中的那一项（第 2/3 层）。</summary>
    static MenuListItem? CurrentListItem =>
        _list != null && _listIdx >= 0 && _listIdx < _list.Items.Count ? _list.Items[_listIdx] : null;

    /// <summary>当前明细项最后一个动作的下标（只有 1 个动作时 = 0，↑↓ 都落它，不会出现"选了不存在的传送"）。</summary>
    static int LastActionIndex
    {
        get
        {
            var item = CurrentListItem;
            return item == null || item.Actions.Count == 0 ? 0 : item.Actions.Count - 1;
        }
    }

    /// <summary>导航后播报当前选中项。**改选中一律调这个**（不是 CurrentText）。</summary>
    static void AnnounceCurrent()
    {
        var text = CurrentText();
        var what = _level == 0 ? "组" : _level == 1 ? "项" : _level == 2 ? "明细"
                 : _level == LEVEL_ENTRY ? "条" : "动作";
        A11yLog.Info($"[SettingsMenu] {what} → {text}");
        Speak(text);
        PreviewCurrentSound();

        // 条目自带的"选中即执行"（2026-09-24：查询毛猴数量）。
        // **必须排在 Speak(text) 之后** —— 它负责的是"接在这句后面补一句"，
        // 顺序反了会变成先念数字再念条目名（听起来像两条不相干的消息）。
        // 注意这里只管"什么时候调"，发声方式由条目自己的 FocusAction 决定（那条路是排队念，不抢断）。
        if (_level == 1)
        {
            var d = CurrentItem;
            if (d?.FocusAction != null)
            {
                try { d.FocusAction(); }
                catch (Exception ex) { A11yLog.Error($"[SettingsMenu] 条目聚焦动作异常 {d.Key}: {ex.Message}"); }
            }
        }
    }

    /// <summary>只拼"当前选中项"的文本，不发声（开门时的"设置菜单，组名 序号"用）。
    /// <para><b>2026-10-04 晚间用户要求：序号一律挪到最后一声念（"战斗辅助 1/8"，不是"1/8，战斗辅助"）。</b>
    /// 理由 = 浏览效率：翻条目时先听见的必须是名字，位置信息压尾（听着像"还有几个"的附注，
    /// 不占头一声）。名字与序号之间**用空格**，不加逗号——用户指定"连读"。
    /// 第 2 层（明细列表）不动：那里的数字是条目自己的编号/计数（"6、浮屠界-下层"），
    /// 不是"第几/共几"的位置提示，由各列表的 Text() 自己定稿。
    /// <b>组可以整个关掉序号</b>：<see cref="SettingGroup.HideItemIndex"/> 为真时第 1 层只念「名字 + 值」
    /// （三个"概览"组 = 值本身就是"0/2"这种分数，见类注释 2026-10-04 深夜那条）。</para></summary>
    static string CurrentText()
    {
        switch (_level)
        {
            case 0:
                var g = CurrentGroup;
                // 入口型组（复查记录）明确告诉用户"回车打开"，否则盲人不知道这一条要不要进去。
                // 提示句压在序号后面：序号仍是"最后一声"之前的那个数字，提示句只是补一句怎么用。
                var hint = g.EnterAction != null ? "，回车打开" : "";
                // 只有带子组的菜单项声明 HideItemIndex 时才在子层省序号；原顶层概览组的历史念法不变。
                var pos0 = _groupTrail.Count > 0 && g.HideItemIndex ? "" : $" {_groupIdx + 1}/{VisibleGroups.Count}";
                return $"{g.Name}{pos0}{hint}";
            case 1:
            {
                var d = CurrentItem;
                if (d == null) return "";
                // 明细列表型条目（剧情线路 / 宝箱分类）念它的实时值（如"已开 46/49"），
                // 没有值来源的动作条目照旧不念值（念了会出现"回车"这种多余的半句）。
                string v = "";
                if (d.ValueProvider != null) v = "，" + d.ValueProvider();
                // 循环型条目（2026-10-27）：用户指定念成「声呐音色：当前低沉」——**冒号 + "当前"**，
                // 不用别的条目的"逗号 + 值"。理由：它是个状态而不是一个可加减的数字，
                // "当前"两个字把人从"我能左右调吗"误导里拉出来（这条只认回车）。
                else if (d.Kind == SettingKind.Cycle) v = "：当前" + SettingsRegistry.ValueText(d);
                else if (d.Kind != SettingKind.Action) v = "，" + SettingsRegistry.ValueText(d);
                // 位置序号（"1/4"）默认补在最后一声。但**条目自带的值本身就是"分子/分母"形状**时
                // （「本章稀罕材料概览」的「三冬虫，0/2」），再补一个"1/4"就是两个分数连读——
                // 2026-10-04 用户投诉「三冬虫，0/2 1/4 这个听着太奇怪了，这组就不要序号了」。
                // 关掉的组由 SettingGroup.HideItemIndex 声明，翻条目只念「名字 + 值」。
                var pos = CurrentGroup.HideItemIndex ? "" : $" {_itemIdx + 1}/{CurrentItems.Count}";
                return $"{d.Name}{v}{pos}";
            }
            case 2:
            {
                var item = CurrentListItem;
                if (item == null || _list == null) return "";
                // 列表名/摘要只在进列表那一下念（EnterList 里），翻项时只念条目本身，别每项都把摘要重复一遍
                string t = "";
                try
                {
                    t = item.Text();
                    FailureLog.Recover("设置菜单", "读取条目", "条目文本", "读取成功");
                }
                catch (Exception ex)
                {
                    FailureLog.Report("设置菜单", "读取条目", "条目文本", ex,
                        "本项读成空文本，菜单继续响应");
                }
                return t;
            }
            case LEVEL_ENTRY:
            {
                if (_entries == null || _entryIdx < 0 || _entryIdx >= _entries.Count) return "";
                return _entries[_entryIdx];
            }
            default:
            {
                var item = CurrentListItem;
                if (item == null || item.Actions.Count == 0) return "";
                int k = Math.Min(_actionIdx, item.Actions.Count - 1);
                // 只有一个动作时不念"1/1"（没得选就别让人以为要左右翻）
                return item.Actions.Count == 1
                    ? item.Actions[0].Name
                    : $"{item.Actions[k].Name} {k + 1}/{item.Actions.Count}";
            }
        }
    }

    /// <summary>按键防抖（每个键各自计时）。用 0 当"还没按过"的哨兵时必须配 `!= 0`——
    /// Environment.TickCount 可为负（机器连续开机超 24.85 天），否则第一个键会被永久判成"太快"。</summary>
    static bool KeyGate(ref int lastAt)
    {
        int now = Environment.TickCount;
        if (lastAt != 0 && now - lastAt < KEY_GUARD_MS) return false;
        lastAt = now;
        return true;
    }

    static void StopSoundPreview()
    {
        SoundMenuRuntime.StopPreview();
    }

    static void Speak(string text) => A11yTolk.Speak(text, interrupt: true, bypassSuppress: true);
}
