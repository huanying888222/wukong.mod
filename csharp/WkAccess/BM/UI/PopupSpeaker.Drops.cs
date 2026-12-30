using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.BM.Features.Reward;
using b1.EventDelDefine;

namespace WkAccess.BM.UI;

/// <summary>
/// 物品掉落的面板订退、抓取、防重、明确退场清理、80ms 合并、横幅等待和 20s 保险（从 PopupSpeaker 主文件分出的同一静态类）。
/// 仍共用主文件的运行标志、实例归属、复查入口和 OnDropAnnounce 事件；普通弹窗与进度奖励仍各走原入口。
/// </summary>
public static partial class PopupSpeaker
{
    // ── 掉落：防哑巴保险改成"入队时起一支一次性 20 秒延时"（不是周期表）──
    // 计时器释放后，已经投递到游戏线程的任务仍可能执行。保险按批、合句按次分别认领。
    static object? _dropGuardTicket;
    static object? _dropCoalesceTicket;
    static System.Threading.Timer? _dropGuardTimer;
    static long _lastDropNameDiagTick;      // 掉落条目读不出名/枚举为空的诊断节流（5s）
    static long _lastHoldGuardLogTick;      // 防哑巴保险触发日志节流（3s）
    static long _lastDropHookDiagTick;      // 部件内容钩子"响了却读不到"诊断节流（5s，2026-10-10）
    static bool _dropHookAliveLogged;       // 部件内容钩子首次生效的确认日志（只打一条，2026-10-10）
    static System.Threading.Timer? _dropCoalesceTimer;   // 一次性：同一次拾取里的几件攒成一句（2026-10-10）
    /// <summary>同一次拾取里几件先后写进槽位（小件每件一拍、约 16ms 一件）——攒这么久再开口，
    /// 与今天"面板一次读好几件 → 合成一句"的听感一致（采集一件时只晚 80ms，听不出来）。
    /// <b>只在真有东西攒着时起一次、念掉即 Dispose</b>，不是周期表（与那支已删的 200ms 常驻轮询无关）。</summary>
    const int DropCoalesceMs = 80;
    /// <summary>防哑巴保险：横幅压了这么久还压着就先念（正常路径永远走不到这里；
    /// 用户要的是"等横幅消失"，这条只是防"横幅判定卡住 → 掉落永远哑巴"）。</summary>
    const int DropHoldGuardMs = 20_000;

    // ── 掉落面板朗读（2026-08-12 建，2026-09-21 停用，2026-09-28 回退重启 + 横幅让路）──
    /// <summary>已抓到的掉落键（"槽位索引|获得X×N" / "mid|…" / "spirit|…"）：槽位退场即移除，
    /// 槽位复用后同物品可再念。注意它记的是"**抓到了**"，不是"念了"——开口时机由待念队列另管。</summary>
    static readonly HashSet<string> _announcedDropKeys = new();
    /// <summary>待念队列：面板上抓到的新东西先攒这里。有横幅在屏上就压着，等横幅消失再一起念。</summary>
    static readonly List<string> _pendingDropSpeech = new();

    // ── (3) 掉落敲门声：订掉落面板自己的数据 prop（2026-10-10）──
    // 游戏自己的绑定见 B1UI.GSUI\UIMDropMain.cs:195 BindValueToCustom(DropMainData.DropItemData, OnDropItemChange)
    // 与 :199（SpecialTips）；prop 本身声明在 DSDropMain.cs:161 / :171（类型是 DSDropMain 的嵌套 GSAction 子类）。
    // ⚠ 敲门声只决定"什么时候去读面板"——文本一个字都不由它生成（见 DropKnock）。
    static GSUIPage? _dropPage;                    // 常驻的 UIMDropMain 实例
    static long _dropPropCheckTick;                // 掉落 prop 复查节流（2s，只在页面激活事件里走到）
    static GSUIBiProp<DSDropMain.ASetDropItem>? _dropItemDataProp;
    static GSUIBiProp<EDropSpecialTipsType>? _specialTipsProp;
    static GSUIBiProp<DSDropMain.ASetDropItem>.ValueChangedHandler? _hDropItemData;
    static GSUIBiProp<EDropSpecialTipsType>.ValueChangedHandler? _hSpecialTips;

    // ── (3) 掉落敲门声 ───────────────────────────────────────────────────────

    /// <summary>订掉落面板自己的两个数据 prop（常驻页 UIMDropMain 的 <c>DropMainData</c>）。
    /// 常驻页不是保活页，DS 随页面实例走 → 换了实例就退旧订新（每 2s 最多复查一次）。</summary>
    static void EnsureDropPanelSubscription(GSUIPage? visiblePage = null)
    {
        try
        {
            // 已经订上 → 每 2 秒最多复查一次页面实例（换图/关页后 DS 会换，别订在死对象上）
            if (visiblePage == null && _dropItemDataProp != null && Environment.TickCount - _dropPropCheckTick < 2000) return;
            _dropPropCheckTick = Environment.TickCount;
            var page = visiblePage ?? FindDropPage();
            if (!ReferenceEquals(page, _dropPage)) UnsubscribeDropPanel();
            if (page == null) return;
            var ds = ReflectCache.FieldValue(page, "DropMainData");
            if (ds == null) return;
            var itemProp = ReflectCache.FieldValue(ds, "DropItemData") as GSUIBiProp<DSDropMain.ASetDropItem>;
            if (itemProp == null)
            {
                A11yLog.Warning("[Popup] 找不到 DSDropMain.DropItemData，掉落敲门声没订上（本项无兜底）");
                return;
            }
            _hDropItemData ??= OnDropItemDataChanged;
            if (ReferenceEquals(itemProp, _dropItemDataProp)) { _dropPage = page; return; }   // 还是同一张 DS
            UnsubscribeDropPanel();
            itemProp.OnValueChanged += _hDropItemData;
            _dropItemDataProp = itemProp;
            _dropPage = page;

            var tipsProp = ReflectCache.FieldValue(ds, "SpecialTips") as GSUIBiProp<EDropSpecialTipsType>;
            if (tipsProp != null)
            {
                _hSpecialTips ??= OnSpecialTipsChanged;
                tipsProp.OnValueChanged += _hSpecialTips;
                _specialTipsProp = tipsProp;
            }
            A11yLog.Info($"[Popup] ✅ 已订掉落敲门声（DSDropMain.DropItemData{(tipsProp != null ? " + SpecialTips" : "")}）");
        }
        catch (Exception ex) { A11yLog.Warning($"[Popup] 订掉落敲门声失败（下个页面激活事件重试）: {ex.Message}"); }
    }

    static void UnsubscribeDropPanel()
    {
        try { if (_dropItemDataProp != null && _hDropItemData != null) _dropItemDataProp.OnValueChanged -= _hDropItemData; } catch { }
        try { if (_specialTipsProp != null && _hSpecialTips != null) _specialTipsProp.OnValueChanged -= _hSpecialTips; } catch { }
        _dropItemDataProp = null;
        _specialTipsProp = null;
        _dropPage = null;
    }

    static void OnDropItemDataChanged(ChangeReason reason, DSDropMain.ASetDropItem oldValue, DSDropMain.ASetDropItem newValue)
    {
        try { if (_running && IsSlotOwner()) DropKnock(); }
        catch (Exception ex) { A11yLog.Warning($"[Popup] 掉落敲门声处理异常: {ex.Message}"); }
    }

    static void OnSpecialTipsChanged(ChangeReason reason, EDropSpecialTipsType oldValue, EDropSpecialTipsType newValue)
    {
        try { if (_running && IsSlotOwner()) DropKnock(); }
        catch (Exception ex) { A11yLog.Warning($"[Popup] 特殊提示敲门声处理异常: {ex.Message}"); }
    }

    // 控件失效后仍可能读到旧字段，既不能据此播报，也不能当成已退场。
    // 每个部件单独检查，某一个检查失败时仍继续处理其他部件。
    static UnrealEngine.UMG.UWidget? GetValidDropWidget(GSUIPage page, string fieldName)
    {
        try
        {
            return ReflectCache.FieldValue(page, fieldName) is UnrealEngine.UMG.UWidget widget
                && PopupWidgetGuard.IsLive(widget) ? widget : null;
        }
        catch { return null; }
    }

    /// <summary>常驻掉落页（UIMDropMain/UIAward）是否有在用掉落内容（轻量检查，无副作用）。
    /// 2026-08-27 降频修复引入：常驻页恒在显示列表，无内容时视为无弹窗 → FindPopupPage 返回 null。
    /// 2026-10-10 起没有轮询了，这一条仍然要留：它同时是"掉落面板此刻有没有东西可抓"的判据。</summary>
    static bool HasActiveDropContent(GSUIPage page)
    {
        try
        {
            var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                        | System.Reflection.BindingFlags.Instance;
            // 掉落组：任一槽位在用（ShowState=="Show" 或 IsShow）
            var list = EnumerateFieldList(page, flags, "DropItemList");
            foreach (var e in list)
            {
                if (e is not UnrealEngine.UMG.UWidget ew || !PopupWidgetGuard.IsLive(ew)) continue;
                if (ReadFieldText(ew, flags, "ShowState") == "Show") return true;
                if (ReadBoolField(ew, flags, "IsShow")) return true;
            }
            // 中件掉落（灵蕴大额/特殊物品）
            var mid = GetValidDropWidget(page, "DropMiddleItem");
            if (mid is not null && ReadFieldTextHierarchy(mid, flags, "ShowState") == "Show") return true;
            // 精魄
            var sp = GetValidDropWidget(page, "SpiritItem");
            if (sp is not null && ReadIntField(sp, flags, "CurItemID") > 0) return true;
        }
        catch { }
        return false;
    }

    // ─────────────── 掉落面板朗读（2026-08-12 建 → 2026-09-21 停用 → 2026-09-28 回退重启）───────────────
    // 这一串就是 2026-09-21 随"改到数据侧"删掉的那套（git show 76503a0^:csharp/WkAccess/BM/UI/PopupSpeaker.cs），
    // 2026-09-28 用户拍板"换回第一个最原始的那个"原样捞回，只改了开口时机：
    // 原来抓到就念（横幅在屏上时会因 FindPopupPage 排在横幅后面而**整段不执行** ＝ 饿死），
    // 现在改成"抓"与"念"两步分开——抓不看 FindPopupPage（每 tick 都抓），念要等横幅消失。

    /// <summary>掉落"敲一下"（2026-10-10：由面板数据 prop 变化 / 窗口内每拍 / <b>部件内容写点</b>调用）：
    /// ① 抓（面板上有新东西就记进待念队列，一个字不念）；② 念（没有横幅挡着才开口）。
    /// **不依赖 FindPopupPage**——老版饿死就死在这一步。
    /// <b>敲门声只决定"什么时候去读面板"，文本一个字都不由它生成</b>（见 BuildDropItemKeys）。
    /// 返回值 = 面板上确实有在用内容（供 <see cref="NotifyDropItemContentWritten"/> 留诊断痕）。</summary>
    static bool DropKnock()
    {
        if (SceneMonitor.LoadingLocked) return false;
        try
        {
            // 页面可能在两次激活之间被重建。只遍历当前显示列表中的面板。
            var page = FindDropPage();
            if (!ReferenceEquals(page, _dropPage))
            {
                if (page == null) UnsubscribeDropPanel();
                else EnsureDropPanelSubscription(page);
            }
            // 只在"面板上确实有在用内容"时抓（常驻页恒在显示列表，空转抓一遍会刷诊断日志）
            if (page != null && HasActiveDropContent(page))
            {
                CollectDropGains(page);
                ArmDropCoalesce();   // 攒 80ms 再开口（同一次拾取里的几件合成一句，见 DropCoalesceMs）
                return true;
            }
            // 全空时仍要清理已经确认退场的旧键，否则复用原槽、同物品同数量会被误判为重复。
            // 只按明确读到的退场状态清对应前缀：状态读空、对象缺失或无效都保留，避免同一份物品重播。
            if (page != null && _announcedDropKeys.Count > 0)
                ClearConfirmedExitedDropKeys(page);
            FlushPendingDropSpeech();   // 面板没了也要走这一步（攒着的还得念）
        }
        catch { }
        return false;
    }

    /// <summary>「游戏刚把字写到掉落槽位上」这一钩的入口（<c>Patches\DropWidgets.cs</c> 挂
    /// <c>BI_DropItemCS</c> / <c>BI_DropMiddleItemCS</c> / <c>BI_DropSpiritCS.UpdateContent</c> 后置调用）。
    /// 它比面板数据 prop 那声敲门晚 0.1 秒（小件槽位）/ 1.4 秒（精魄）——<b>正是屏幕上真有字的那一刻</b>：
    /// 文本要等游戏自己把 <c>TxtName/TxtNum</c> 写完（<c>TickSmallItemList</c> / <c>TickSpiritList</c>），
    /// 数据 prop 那一下就早在这之前，所以光靠它读面板读个空（2026-10-09 采集无播报的根因）。
    /// <b>这里同样只决定"什么时候去读面板"，文本一个字都不由它生成。</b></summary>
    public static void NotifyDropItemContentWritten()
    {
        if (SceneMonitor.LoadingLocked || !_running || !IsSlotOwner()) return;
        if (!_dropHookAliveLogged)
        {
            _dropHookAliveLogged = true;
            A11yLog.Info("[Drop] ✅ 部件内容钩子生效（游戏往掉落槽位写字的那一刻来叫我们，掉落不再靠时机撞）");
        }
        if (DropKnock()) return;
        // 钩子响了却读不到在用内容：判据（槽位 ShowState=="Show" / 中件 ShowState / 精魄 CurItemID>0）
        // 与游戏写内容的时刻不一致 → 这件会漏报。节流 5 秒留一行痕（正常路径永远不打）。
        if (Environment.TickCount - _lastDropHookDiagTick < 5000) return;
        _lastDropHookDiagTick = Environment.TickCount;
        A11yLog.Warning("[Drop] 部件刚写完内容，但面板上读不到在用内容（ShowState/CurItemID 判据不成立）——这件可能漏报");
    }

    /// <summary>找常驻的掉落页 UIMDropMain(16) 实例（它恒在显示列表里，不靠激活事件）。</summary>
    static GSUIPage? FindDropPage()
    {
        try
        {
            var pages = GSG.UIMgr?.GetAllShowingPage();
            if (pages == null) return null;
            foreach (var p in pages)
            {
                if (p == null) continue;
                if ((EnPageID)p.PageID == EnPageID.MDropMain) return p;
            }
        }
        catch { }
        return null;
    }

    /// <summary>屏幕上有没有"真横幅/真弹窗"在显示（教学横幅 GuideNormal、阻塞提示、习得卡片、
    /// 再入轮回引导……）。常驻页（掉落/奖励页）与无文本动画容器不算——它们恒在列表里。
    /// 掉落要念的话就等它消失（2026-09-28 用户定的规矩）。</summary>
    static bool IsBannerShowing()
    {
        try
        {
            var pages = GSG.UIMgr?.GetAllShowingPage();
            if (pages == null) return false;
            foreach (var p in pages)
            {
                if (p == null) continue;
                var id = (EnPageID)p.PageID;
                if (!_popupPages.Contains(id)) continue;
                if (_residentPages.Contains(id)) continue;   // 掉落/奖励常驻页不算横幅
                if (_noTextPages.Contains(id)) continue;     // 无文本动画容器不算
                return true;
            }
        }
        catch { }
        return false;
    }

    /// <summary>把待念队列念出去（横幅消失后）。攒着不念的这段时间里，复查记录（Ctrl+L）也一起压后——
    /// 念和记同时发生，翻回来看到的顺序才和听到的一致。
    /// <paramref name="force"/> = true 时无视横幅先念（只给那支一次性 20 秒保险用）。</summary>
    static void FlushPendingDropSpeech(bool force = false)
    {
        if (SceneMonitor.LoadingLocked || _pendingDropSpeech.Count == 0) return;
        if (!RewardRules.Drops.CanSubmit(force, !force && IsBannerShowing())) return;   // 横幅还在屏上 → 压着，等它走（不是等多少秒）
        var text = RewardRules.Drops.ComposeBatch(_pendingDropSpeech);
        DiscardPendingDrops();
        A11yLog.Info($"[Popup] 朗读: {text}");
        // 2026-10-07 改走被动播报通道：掉落整段攒在这儿一起念，最怕的就是刚开口被别的播报抢断
        // （2026-09-23 实机：开口 23 毫秒后被「已击败」掐掉）。走哨子后它念完才轮到下一条被动播报。
        // 第三阶段第 3 项起不再在这里选通道：整批文本只发布一次，由统一入口决定时机和备用通道。
        if (!SceneMonitor.LoadingLocked) OnDropAnnounce?.Invoke(text);
    }

    /// <summary>面板抓取（原 HandleDropAnnounce，2026-09-28 回退时拆成"抓"与"念"两步）：
    /// 只记新增物品；槽位播完退场（物品减少）不重记；槽位未在用（Min/HideComplete）时移除其键，
    /// 槽位复用后同物品可再记（连续采同种药材场景）。全空时由 DropKnock 按明确退场状态清键。</summary>
    static void CollectDropGains(GSUIPage page)
    {
        try
        {
            var keys = BuildDropItemKeys(page);
            if (keys.Count == 0) return;   // 无在用槽位（_announcedDropKeys 已在 BuildDropItemKeys 内清理）
            foreach (var k in keys)
            {
                if (!RewardRules.Drops.AcceptKey(_announcedDropKeys, k)) continue;   // 已抓过 → 跳过（Add 返回 false）
                if (_pendingDropSpeech.Count == 0) ArmDropGuard();   // 入队时起一次性 20 秒保险
                _pendingDropSpeech.Add(RewardRules.Drops.PendingText(k));   // 剥掉"槽位索引|"前缀
            }
        }
        catch { }
    }

    static void DiscardPendingDrops()
    {
        CancelDropTimers();
        foreach (var gain in _pendingDropSpeech) SpeechHistory.AddObtained(gain);
        _pendingDropSpeech.Clear();
    }

    static void CancelDropTimers()
    {
        System.Threading.Interlocked.Exchange(ref _dropGuardTicket, null);
        System.Threading.Interlocked.Exchange(ref _dropCoalesceTicket, null);
        try { _dropGuardTimer?.Dispose(); } catch { }
        _dropGuardTimer = null;
        try { _dropCoalesceTimer?.Dispose(); } catch { }
        _dropCoalesceTimer = null;
    }

    /// <summary>防哑巴保险（2026-10-10 起是"入队时起一支一次性 20 秒延时"）：到点还压着就先念。
    /// 原来这一步靠每 200ms 的轮询里"比时间戳"，现在没有轮询了，改成一次性延时——
    /// 队列念掉时那支表会被 Dispose（见 FlushPendingDropSpeech）。</summary>
    static void ArmDropGuard()
    {
        var ticket = new object();
        System.Threading.Interlocked.Exchange(ref _dropGuardTicket, ticket);
        try { _dropGuardTimer?.Dispose(); } catch { }
        _dropGuardTimer = new System.Threading.Timer(_ =>
        {
            try
            {
                if (SceneMonitor.LoadingLocked || !_running ||
                    !ReferenceEquals(System.Threading.Volatile.Read(ref _dropGuardTicket), ticket)) return;
                FThreading.RunOnGameThread(() =>
                {
                    try
                    {
                        if (SceneMonitor.LoadingLocked || !_running || !IsSlotOwner()) return;
                        if (!ReferenceEquals(System.Threading.Interlocked.CompareExchange(ref _dropGuardTicket, null, ticket), ticket)) return;
                        ForceFlushPendingDropSpeech();
                    }
                    catch { }
                });
            }
            catch { }
        }, null, DropHoldGuardMs, System.Threading.Timeout.Infinite);
    }

    /// <summary>保险到点：无视横幅先念（正常路径永远走不到这里——用户要的是"等横幅消失"）。</summary>
    static void ForceFlushPendingDropSpeech()
    {
        if (_pendingDropSpeech.Count == 0) return;
        if (Environment.TickCount - _lastHoldGuardLogTick >= 3000)
        {
            _lastHoldGuardLogTick = Environment.TickCount;
            A11yLog.Warning($"[Popup] 掉落攒稿压了 {DropHoldGuardMs / 1000} 秒仍有横幅在屏上，先念（防哑巴保险）");
        }
        FlushPendingDropSpeech(true);
    }

    /// <summary>攒稿表：抓到新东西后起一支<b>一次性</b> 80ms 延时再开口（见 <see cref="DropCoalesceMs"/>），
    /// 好让同一次拾取里先后写进槽位的几件合成一句（今天面板一次读多件就是这个效果）。
    /// 队列本来就空（这一拍没抓到新的）→ 连表都不起。开口前仍要看横幅（<see cref="FlushPendingDropSpeech"/>）。</summary>
    static void ArmDropCoalesce()
    {
        if (_pendingDropSpeech.Count == 0) return;
        var ticket = new object();
        System.Threading.Interlocked.Exchange(ref _dropCoalesceTicket, ticket);
        try { _dropCoalesceTimer?.Dispose(); } catch { }
        _dropCoalesceTimer = new System.Threading.Timer(_ =>
        {
            try
            {
                if (SceneMonitor.LoadingLocked || !_running ||
                    !ReferenceEquals(System.Threading.Volatile.Read(ref _dropCoalesceTicket), ticket)) return;
                FThreading.RunOnGameThread(() =>
                {
                    try
                    {
                        if (SceneMonitor.LoadingLocked || !_running || !IsSlotOwner()) return;
                        if (!ReferenceEquals(System.Threading.Interlocked.CompareExchange(ref _dropCoalesceTicket, null, ticket), ticket)) return;
                        FlushPendingDropSpeech();
                    }
                    catch { }
                });
            }
            catch { }
        }, null, DropCoalesceMs, System.Threading.Timeout.Infinite);
    }

    /// <summary>面板已确认无活动内容时，按槽位/部件清理明确退场的旧防重键。
    /// 这里不能用“重新跑一遍 BuildDropItemKeys”代替：Show 之外的未知状态在下一次扫描里
    /// 可能被当成退场，导致同份物品在状态暂时读空后重播。只有明确读到小件 Min/HideComplete、
    /// 中件 Min/HideComplete、精魄 CurItemID==0 才清对应前缀；读不到、空对象、无效控件一律保留。</summary>
    static void ClearConfirmedExitedDropKeys(GSUIPage page)
    {
        try
        {
            var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                        | System.Reflection.BindingFlags.Instance;
            var list = EnumerateFieldList(page, flags, "DropItemList", preserveNulls: true);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is not UnrealEngine.UMG.UWidget ew || !PopupWidgetGuard.IsLive(ew))
                    continue;   // 空元素/无效控件不能证明退场，也不能让后面的槽位编号错位
                var state = ReadFieldText(ew, flags, "ShowState");
                if (RewardRules.Drops.IsConfirmedExitState(state))
                {
                    if (!ReadBoolField(ew, flags, "IsShow"))
                        RemoveKeyByPrefix(RewardRules.Drops.SlotPrefix(i));
                }
            }

            // 中件的 ShowState 在基类，沿继承链读；只有明确结束状态才清 mid|。
            var mid = GetValidDropWidget(page, "DropMiddleItem");
            if (mid is not null)
            {
                var state = ReadFieldTextHierarchy(mid, flags, "ShowState");
                if (RewardRules.Drops.IsConfirmedExitState(state))
                    RemoveKeyByPrefix(RewardRules.Drops.MiddlePrefix);
            }

            // 精魄 Reset 会把 CurItemID 明确清 0；ReadIntField 读不到也返回 0，
            // 所以必须区分“确实读到 0”和“读取失败/没有这个字段”。
            var sp = GetValidDropWidget(page, "SpiritItem");
            if (sp is not null && TryReadIntField(sp, flags, "CurItemID", out int id) && RewardRules.Drops.IsSpiritExit(id))
                RemoveKeyByPrefix(RewardRules.Drops.SpiritPrefix);
        }
        catch { }
    }

    /// <summary>读取 UIMDropMain 当前在用槽位的掉落键列表（"槽位索引|获得名×N"）。
    /// 2026-08-12 从 BuildText 的 UIMDropMain 分支抽出，供掉落组独立防重使用；
    /// 明确退场槽位（Min/HideComplete）同时从 _announcedDropKeys 移除对应键；
    /// 状态读空/未知时保留旧键，避免状态暂时读不到造成重播。</summary>
    static List<string> BuildDropItemKeys(GSUIPage page)
    {
        var keys = new List<string>();
        try
        {
            var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                        | System.Reflection.BindingFlags.Instance;
            // 保留空元素，槽位编号必须与游戏列表的真实下标一致。
            var list = EnumerateFieldList(page, flags, "DropItemList", preserveNulls: true);
            // 2026-08-14 诊断：DropItemList 枚举为空（字段名变化/结构不同）时留痕——
            // 仙藤采摘无播报排查：枚举为空 = 掉落数据在别的字段/路径（UIDropSpecial 等），
            // 与"槽位未 Show"是两种原因，日志区分便于定位。
            if (list.Count == 0)
            {
                if (Environment.TickCount - _lastDropNameDiagTick > 5000)
                {
                    _lastDropNameDiagTick = Environment.TickCount;
                    A11yLog.Warning($"[Popup] UIMDropMain DropItemList 枚举为空（掉落数据可能走其他展示路径）");
                }
            }
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                if (e is not UnrealEngine.UMG.UWidget ew || !PopupWidgetGuard.IsLive(ew))
                {
                    // 无效控件不能证明槽位已经退场，保留旧键。
                    continue;
                }
                // 池中槽位复用，只读在用条目（探针实锤 2026-08-12：在用槽位 ShowState="Show"，
                // 未用槽位 "Min"、播完 "HideComplete"；IsShow 字段未实测可靠）
                var state = ReadFieldText(ew, flags, "ShowState");
                if (!RewardRules.Drops.IsSlotActive(state, ReadBoolField(ew, flags, "IsShow")))
                {
                    // 槽位未在用/播完：移除该槽位的已抓键（复用后重新播报——
                    // 连续采同种药材：上一件播完清键，新掉落同物品可再播）
                    // 2026-09-28 修：键的实际格式是 "s{槽位}|{获得名×N}"（见本方法 keys.Add），
                    // 原来按 "s{槽位}" 精确删永远匹配不上 → 键只进不出（集合无限膨胀）+ 槽位复用后
                    // 同物品不再播报。改按前缀删（"s1|" 不会误伤 "spirit|" 等其它前缀）。
                    if (RewardRules.Drops.IsConfirmedExitState(state))
                        RemoveKeyByPrefix(RewardRules.Drops.SlotPrefix(i));
                    continue;
                }
                // 2026-08-14 诊断：槽位状态异常（非 Show/Min/HideComplete 的未知值）也要留痕——
                // 仙藤采摘无播报排查：若状态是未知字符串（"None"/空等），这里静默跳过会让人
                // 以为掉落没发生；打一条 5 秒节流日志便于定位。
                if (!RewardRules.Drops.IsSlotActive(state, false) && !RewardRules.Drops.IsConfirmedExitState(state))
                {
                    if (Environment.TickCount - _lastDropNameDiagTick > 5000)
                    {
                        _lastDropNameDiagTick = Environment.TickCount;
                        A11yLog.Warning($"[Popup] 掉落槽位状态异常: State='{state}' IsShow={ReadBoolField(ew, flags, "IsShow")} CurItemID={ReadIntField(ew, flags, "CurItemID")}（未知状态，按在用处理）");
                    }
                }
                var nm = ReadFieldText(ew, flags, "TxtName");
                if (string.IsNullOrEmpty(nm))
                {
                    int id = ReadIntField(ew, flags, "CurItemID");
                    if (id > 0) nm = BagItemTracker.ResolveItemName(id);
                }
                if (string.IsNullOrEmpty(nm))
                {
                    // 2026-08-12 诊断：在用条目读不出物品名（采集"土地婆炼丹材料"未播报排查）
                    if (Environment.TickCount - _lastDropNameDiagTick > 5000)
                    {
                        _lastDropNameDiagTick = Environment.TickCount;
                        A11yLog.Warning($"[Popup] 掉落条目读不出物品名: State={state} IsShow={ReadBoolField(ew, flags, "IsShow")} CurItemID={ReadIntField(ew, flags, "CurItemID")}");
                    }
                    continue;
                }
                // 数量：TxtNum 文本（"×2"/"2"）优先，读不到用 AllIncreaseNum 兜底；
                // 数量为 1 也播报（×1）——2026-08-12 用户反馈：掉 1 颗时只念"获得龙胆"，
                // 听不出是否漏报数量
                string? num = null;
                var numTxt = ReadFieldText(ew, flags, "TxtNum");
                if (!string.IsNullOrEmpty(numTxt)) num = numTxt;
                else
                {
                    float inc = ReadFloatField(ew, flags, "AllIncreaseNum");
                    if (inc > 0) num = inc.ToString("0.##");
                }
                // 清理"×"/"x"前缀后统一拼"×N"（TxtNum 可能自带乘号，原拼接出"××2"）
                var text = RewardRules.Drops.BuildListGainText(nm!, num);
                keys.Add(RewardRules.Drops.BuildSlotKey(i, text));
            }

            // ── 中件/精魄掉落（2026-08-14 补）：开宝箱等获得灵蕴大额/特殊物品走
            // DropMiddleItem（GainPerformance=Small）、精魄走 SpiritItem（ItemType==1），
            // 原只读 DropItemList（GainPerformance=Min）→ 宝箱/精魄掉落漏报。──
            AddMiddleDropKey(page, flags, keys);
            AddSpiritDropKey(page, flags, keys);
        }
        catch { }
        return keys;
    }

    /// <summary>中件掉落键（DropMiddleItem：GainPerformance=Small 的单件展示——灵蕴大额/特殊物品，
    /// 2026-08-14 补：开宝箱获得灵蕴等走此通道，原只读 DropItemList 漏报）。
    /// 展示中（ShowState==Show）读 CurItemData（ItemOne 的 id_/num_），明确退场时移除其键。</summary>
    static void AddMiddleDropKey(GSUIPage page, System.Reflection.BindingFlags flags, List<string> keys)
    {
        try
        {
            var mid = GetValidDropWidget(page, "DropMiddleItem");
            if (mid is null) return;

            // ShowState 在基类 BI_DropAdvanceCS（protected），沿继承链读
            var state = ReadFieldTextHierarchy(mid, flags, "ShowState");
            if (state != "Show")
            {
                if (RewardRules.Drops.IsConfirmedExitState(state))
                    RemoveKeyByPrefix(RewardRules.Drops.MiddlePrefix);
                return;
            }

            var cur = ReadField(mid, flags, "CurItemData");   // ItemOne 结构体（装箱）
            int id = ReadIntField(cur, flags, "id_");
            if (id <= 0) return;   // 读取失败/空对象不能当成退场
            int num = ReadIntField(cur, flags, "num_");

            var nm = BagItemTracker.ResolveItemName(id);
            if (string.IsNullOrEmpty(nm)) return;   // 名字暂时读不到也不能清键

            keys.Add(RewardRules.Drops.BuildMiddleKey(RewardRules.Drops.BuildStackGainText(nm!, num)));
        }
        catch { }
    }

    /// <summary>精魄掉落键（SpiritItem：ItemType==1 精魄，2026-08-14 补）。
    /// 读 CurItemID（Reset 时清 0，非 0 即展示中）→ 精魄名 + AllIncreaseNum 累计数量。</summary>
    static void AddSpiritDropKey(GSUIPage page, System.Reflection.BindingFlags flags, List<string> keys)
    {
        try
        {
            var sp = GetValidDropWidget(page, "SpiritItem");
            if (sp is null) return;

            if (!TryReadIntField(sp, flags, "CurItemID", out int id)) return;   // 读取失败，保留防重
            if (RewardRules.Drops.IsSpiritExit(id)) { RemoveKeyByPrefix(RewardRules.Drops.SpiritPrefix); return; }               // 明确复位 0 = 已退场
            if (id < 0) return;

            var nm = BagItemTracker.ResolveSoulSkillName(id) ?? BagItemTracker.ResolveItemName(id);
            if (string.IsNullOrEmpty(nm)) return;   // 名字暂时读不到也不能清键

            int num = (int)ReadFloatField(sp, flags, "AllIncreaseNum");
            keys.Add(RewardRules.Drops.BuildSpiritKey(RewardRules.Drops.BuildStackGainText(nm!, num)));
        }
        catch { }
    }

    /// <summary>按前缀移除已抓键（中件/精魄展示结束时清键，下次同物品可再记）。</summary>
    static void RemoveKeyByPrefix(string prefix)
    {
        try
        {
            var toRemove = new List<string>();
            foreach (var k in _announcedDropKeys)
                if (k.StartsWith(prefix, StringComparison.Ordinal)) toRemove.Add(k);
            foreach (var k in toRemove) _announcedDropKeys.Remove(k);
        }
        catch { }
    }
}
