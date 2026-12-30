using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.BM.Features.Reward;

namespace WkAccess.BM.UI;

/// <summary>
/// 打坐与升级奖励的进度订阅、合并、凭证和整句发布（从 PopupSpeaker 主文件分出的同一静态类）。
/// 仍共用主文件的运行标志、实例归属、复查入口和 OnProgressAnnounce 事件，没有第二套计时器或通道。
/// </summary>
public static partial class PopupSpeaker
{
    // ── (1) 打坐 + 升级：订游戏自己的三个进度 prop（2026-10-10）──
    // 一次订阅同时替掉原来的 MeditationCheck()（武装快照 + 轮询检测灵光点上升）与
    // LevelUpCheck()（轮询检测等级/灵光点上升）——那两套的状态（_medArmed/_medXp/_medLevel/
    // _medTalent/_levelBaseReady/_lastLevel/_lastTalent）全是为"轮询抓不到一帧瞬态"而生的，随轮询一起删。
    // 经验（XpBind）也订，但<b>只在 Reason.Value == 114（打坐）时动作</b>：非 114 的增量归
    // SoundHintSpeaker（它排掉了 114），两边分工、谁也不念两遍。
    static GSUIBiProp<int>? _levelProp, _talentProp, _xpProp;
    static GSUIBiProp<int>.ValueChangedHandler? _hLevel, _hTalent, _hXp;
    static System.Threading.Timer? _progressFlushTimer;   // 一次性：同一次奖励的几个部位攒成一句
    static object? _progressTicket;       // 每次安排进度计时任务的唯一凭证；旧回调不得领取新批
    static string? _progXpPart, _progLevelPart, _progTalentPart;   // 本次待念的部位（经验/等级/灵光点）
    static ProgressSource? _progressLogTag;      // 来源（日志口径沿用 [Meditation]/[LevelUp]）
    const int ProgressCoalesceMs = 60;   // 同一次奖励里几根 prop 先后到达 → 攒 60ms 合成一句

    // ── (1) 打坐 + 升级 ──────────────────────────────────────────────────────

    /// <summary>订等级 / 灵光点 / 经验三个 prop（打坐与升级共用一套）。
    /// <b>经验只订来认"打坐那一笔"</b>：非 114 的经验增量归 <c>SoundHintSpeaker.HookXpBind</c>
    /// （它自己在 <c>:455</c> 排掉了 114）→ 两边分工，谁也不念两遍。</summary>
    static void SubscribeProgress()
    {
        try
        {
            var level = GSG.GamePlayer?.Base?.LevelBind;                  // CommB1\DSRoleBase.cs:55
            if (level != null && !ReferenceEquals(level, _levelProp))
            {
                if (_levelProp != null && _hLevel != null) _levelProp.OnValueChanged -= _hLevel;
                _hLevel ??= OnLevelChanged;
                level.OnValueChanged += _hLevel;
                _levelProp = level;
                A11yLog.Info($"[Popup] ✅ 已订等级变化（当前 {level.Value}）");
            }

            var talent = GSG.GamePlayer?.Actor?.Progress?.TalenPointBind;   // CommB1\DSActorProgress.cs:33
            if (talent != null && !ReferenceEquals(talent, _talentProp))
            {
                if (_talentProp != null && _hTalent != null) _talentProp.OnValueChanged -= _hTalent;
                _hTalent ??= OnTalentPointChanged;
                talent.OnValueChanged += _hTalent;
                _talentProp = talent;
                A11yLog.Info($"[Popup] ✅ 已订灵光点变化（当前 {talent.Value}）");
            }

            var xp = GSG.GamePlayer?.Actor?.Progress?.XpBind;               // CommB1\DSActorProgress.cs:33
            if (xp != null && !ReferenceEquals(xp, _xpProp))
            {
                if (_xpProp != null && _hXp != null) _xpProp.OnValueChanged -= _hXp;
                _hXp ??= OnXpChanged;
                xp.OnValueChanged += _hXp;
                _xpProp = xp;
                A11yLog.Info($"[Popup] ✅ 已订经验变化（只认打坐那一笔；当前 {xp.Value}）");
            }
        }
        catch (Exception ex) { A11yLog.Warning($"[Popup] 订进度 prop 失败（下个页面激活事件会重试）: {ex.Message}"); }
    }

    static void UnsubscribeProgress()
    {
        try { if (_levelProp != null && _hLevel != null) _levelProp.OnValueChanged -= _hLevel; } catch { }
        try { if (_talentProp != null && _hTalent != null) _talentProp.OnValueChanged -= _hTalent; } catch { }
        try { if (_xpProp != null && _hXp != null) _xpProp.OnValueChanged -= _hXp; } catch { }
        _levelProp = null;
        _talentProp = null;
        _xpProp = null;
    }

    /// <summary>只作废当前进度计时任务并释放旧计时器；不碰正在合并的文字，供每次重排使用。</summary>
    static void CancelProgressTimer()
    {
        System.Threading.Interlocked.Exchange(ref _progressTicket, null);
        try { _progressFlushTimer?.Dispose(); } catch { }
        _progressFlushTimer = null;
    }

    /// <summary>启停清理：作废旧凭证、释放旧计时器，并清空本模块暂存的几个进度字段。</summary>
    static void ResetProgressState()
    {
        CancelProgressTimer();
        _progXpPart = _progLevelPart = _progTalentPart = null;
        _progressLogTag = null;
    }

    /// <summary>经验变化——<b>只认打坐那一笔（Reason.Value == 114）</b>。
    /// 非 114 的经验增量由 <c>SoundHintSpeaker.OnXpChanged</c> 念（它自己排掉了 114），
    /// 所以这里排掉非 114 不会漏、也不会重复。守卫照抄游戏 <c>UIMDropMain.OnExpChange</c>
    /// （<c>:219-234</c>）：<c>Reason.Value != 206</c>（绑定初始化/读档回填）、<c>114</c> 走打坐。
    /// ⚠ <c>105</c> 那条排除项属于灵光点支（<c>:238</c>），与 XpBind 无关，不要套到这里。</summary>
    static void OnXpChanged(ChangeReason reason, int oldValue, int newValue)
    {
        try
        {
            if (!_running || !IsSlotOwner()) return;
            if (!GameState.IsInGame) return;
            QueueProgressPart(ProgressPart.Xp, reason?.Value ?? 0, oldValue, newValue);
        }
        catch (Exception ex) { A11yLog.Warning($"[Popup] 经验变化处理异常: {ex.Message}"); }
    }

    /// <summary>等级变化。守卫照抄游戏自己的 <c>UIMDropMain.OnLevelChange</c>
    /// （<c>B1UI.GSUI\UIMDropMain.cs:253-262</c>）：<c>Reason.Value != 206</c>（206 = 绑定初始化 /
    /// 读档回填，不是真变化）、旧值≠新值、只认上升。<c>Reason.Value == 114</c> = 打坐奖励
    /// （同一个数字游戏自己用在 <c>:223/:240/:257</c> 三处）。</summary>
    static void OnLevelChanged(ChangeReason reason, int oldValue, int newValue)
    {
        try
        {
            if (!_running || !IsSlotOwner()) return;
            if (!GameState.IsInGame) return;
            QueueProgressPart(ProgressPart.Level, reason?.Value ?? 0, oldValue, newValue);
        }
        catch (Exception ex) { A11yLog.Warning($"[Popup] 等级变化处理异常: {ex.Message}"); }
    }

    /// <summary>灵光点变化。守卫照抄游戏自己的 <c>UIMDropMain.OnTalenPointChange</c>
    /// （<c>:236-251</c>）：<c>!= 206</c>、旧值≠新值、<c>OldValue &lt;= NewValue</c>（只认上升），
    /// 灵光点这一支游戏还额外排掉 <c>105</c>（另一个会给灵光点的来源，游戏不让它进掉落面板）。</summary>
    static void OnTalentPointChanged(ChangeReason reason, int oldValue, int newValue)
    {
        try
        {
            if (!_running || !IsSlotOwner()) return;
            if (!GameState.IsInGame) return;
            QueueProgressPart(ProgressPart.Talent, reason?.Value ?? 0, oldValue, newValue);
        }
        catch (Exception ex) { A11yLog.Warning($"[Popup] 灵光点变化处理异常: {ex.Message}"); }
    }

    /// <summary>把本次奖励的部位攒起来：同一次奖励里经验/等级/灵光点几根 prop 会先后到达，
    /// 原来轮询是"同一拍一起读、拼成一句念"，这里用一支<b>一次性</b> 60ms 延时合成一句
    /// （文本与今天逐字一致：打坐=经验/灵光点/等级，升级=等级/灵光点，见 FlushProgress）。</summary>
    static void QueueProgressPart(ProgressPart kind, int r, int oldValue, int newValue)
    {
        var rules = RewardRules.Progress;
        var source = rules.SourceFor(kind, r, oldValue, newValue);
        if (source == null) return;
        var path = source.Value;
        if (rules.ShouldFlush(_progressLogTag, path)) FlushProgress();
        _progressLogTag = path;
        switch (kind)
        {
            case ProgressPart.Xp: _progXpPart = rules.XpGain(newValue - oldValue); break;
            case ProgressPart.Level: _progLevelPart = rules.LevelGain(); break;
            case ProgressPart.Talent: _progTalentPart = rules.TalentGain(newValue - oldValue); break;
        }

        // 每次有效变化都作废上一份计时任务，再从最后一次变化重新等 60ms。
        // 这里只撤旧计时器与凭证，不能清掉上面正在合并的文字。
        CancelProgressTimer();
        var ticket = new object();
        System.Threading.Interlocked.Exchange(ref _progressTicket, ticket);
        _progressFlushTimer = new System.Threading.Timer(_ =>
        {
            try
            {
                if (SceneMonitor.LoadingLocked || !_running ||
                    !ReferenceEquals(System.Threading.Volatile.Read(ref _progressTicket), ticket)) return;
                FThreading.RunOnGameThread(() =>
                {
                    try
                    {
                        // 定时器只负责投递；真正在游戏线程执行时再确认实例与这次任务仍然有效。
                        if (SceneMonitor.LoadingLocked || !_running || !IsSlotOwner()) return;
                        if (!ReferenceEquals(
                                System.Threading.Interlocked.CompareExchange(ref _progressTicket, null, ticket),
                                ticket))
                            return;
                        FlushProgress();
                    }
                    catch { }
                });
            }
            catch { }
        }, null, ProgressCoalesceMs, System.Threading.Timeout.Infinite);
    }

    /// <summary>念攒好的奖励文本。顺序按来源还原今天的两套口径：
    /// 打坐是"获得经验X／灵光点 +N／等级提升"（<c>MeditationCheck</c> 的 parts 顺序），
    /// 升级是"等级提升／灵光点 +N"（<c>LevelUpCheck</c> 的顺序）；日志前缀与播报通道也各自沿用
    /// （<c>[Meditation] 打坐奖励</c> / <c>[LevelUp] 播报</c>，都进复查记录 + 被动播报通道）。</summary>
    static void FlushProgress(bool announce = true)
    {
        var xp = _progXpPart;
        var lv = _progLevelPart;
        var tp = _progTalentPart;
        _progXpPart = _progLevelPart = _progTalentPart = null;
        bool med = _progressLogTag == ProgressSource.Meditation;
        _progressLogTag = null;
        if (xp == null && lv == null && tp == null) return;

        var text = RewardRules.Progress.Compose(med, xp, lv, tp);
        if (text == null) return;
        SpeechHistory.AddGrowth(text);
        if (!announce || SceneMonitor.LoadingLocked) return;
        if (med) A11yLog.Info($"[Meditation] 打坐奖励: {text}");
        else A11yLog.Info($"[LevelUp] 播报: {text}");
        OnProgressAnnounce?.Invoke(text);
    }
}
