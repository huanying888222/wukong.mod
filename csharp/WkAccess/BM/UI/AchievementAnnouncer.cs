using System.Threading.Tasks;
using WkAccess.A11y;
using WkAccess.BM.Features.Reward;

namespace WkAccess.BM.UI;

/// <summary>
/// 成就播报（2026-11-03 新增，2026-11-04 两次修正；
/// 计划见 <c>docs\屏幕文字播报-章节与成就-实施计划-20261103.md</c> §三）。
///
/// <para><b>口径（用户 2026-11-03 定稿）</b>：念「成就达成：xxx」，**只念成就名**，
/// 不念数据库里的说明（<c>AchievementDesc.AchiDesc</c> 存在，但游戏那条提示不显示它）。</para>
///
/// <para><b>为什么挂"成就完成"那一拍</b>：页 69 只在"没接平台/纯离线"时才弹
/// （<c>GSG.OnAchievementCompleted</c> 里 <c>if (OnlineSubsystemType == Null) ShowAchievementUI(id)</c>），
/// Steam 在线永远不开，那条路是死路（2026-11-03 夜里整场页 69 没激活过，实机实锤）。
/// 现在的主路是 <c>AchievementListener.OnAchievementCompletedStatusChange</c> 后置
/// （见 <c>AchievementListenerPatch</c>）：成就是 <c>PlayerAchievement</c> 本地算的，跟平台/UI 无关。</para>
///
/// <para><b>为什么攒稿（2026-11-04 18:57 用户反馈后加）</b>：实机打毒敌大王时**同一毫秒完成三条成就**
/// （id 81045 / 3001 / 30，日志实锤），三条各自 <c>interrupt: true</c> 抢麦 → 前一句被后一句掐掉、
/// 听着像"重播/播了两遍"，还会跟击败横幅、升级这些排队播报抢。现在改成：
/// <b>500ms 窗口内的几条合成一句</b>（「成就达成：A、B、C」），并且 <c>interrupt: false</c> 走排队，
/// 不再掐任何人的话。攒稿手法照 <c>SoundHintSpeaker.Queue</c>（<c>Task.Delay</c> + 代号作废，不是轮询）。</para>
///
/// <para><b>零轮询</b>：只有"一条成就完成 → 起一支一次性延时"，没有周期表、没有 Tick。</para>
/// </summary>
public static class AchievementAnnouncer
{
    /// <summary>已经入过账的成就 id（同一条只念一次：完成钩子与离线页钩子可能都会到）。</summary>
    static readonly HashSet<int> _announced = new();

    /// <summary>还没开口的这一批 id。</summary>
    static readonly List<int> _pending = new();

    static readonly object _lock = new();

    // 一轮启用可包含多个已领取的批次。新成就只续期未领取的那一批。
    static volatile object? _session = new object();
    static object? _pendingTicket;

    /// <summary>成就完成那一拍（主路，<c>AchievementListener</c> 后置）。</summary>
    public static void NotifyCompleted(int achievementId) => Queue(achievementId);

    /// <summary>这一条成就开始展示（离线/无平台时才有的页 69，<c>VIAchieveTips.UpdateContent(int)</c> 后置）。</summary>
    public static void NotifyShown(int achievementId) => Queue(achievementId);

    /// <summary>页 69 的 id 变化（更早一拍，主钩子挂不上时才挂）。</summary>
    public static void NotifyUnlocked(int achievementId) => Queue(achievementId);

    /// <summary>Mod 启动 / 热重载复位：清"念过的 id"记账与在途攒稿。</summary>
    public static void Start()
    {
        lock (_lock)
        {
            _session = new object();
            _pendingTicket = null;
            _announced.Clear();
            _pending.Clear();
        }
    }

    public static void Stop()
    {
        lock (_lock)
        {
            _session = null;
            _pendingTicket = null;
            _pending.Clear();
        }
    }

    internal static void DiscardPending()
    {
        lock (_lock)
        {
            // Invalidate callbacks already posted to the game thread, retaining seen IDs.
            if (_session != null) _session = new object();
            _pendingTicket = null;
            _pending.Clear();
        }
    }

    static void Queue(int achievementId)
    {
        try
        {
            var session = _session;
            if (session == null || !RewardRules.Achievements.IsUsableId(achievementId)) return;
            var ticket = new object();
            lock (_lock)
            {
                if (SceneMonitor.LoadingLocked || !ReferenceEquals(session, _session) || _announced.Contains(achievementId)) return;
                _pendingTicket = ticket;
                if (_announced.Count >= RewardRules.Achievements.MaxRemembered) _announced.Clear();
                _announced.Add(achievementId);
                _pending.Add(achievementId);
            }

            Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(RewardRules.Achievements.MergeWindowMs);
                    Flush(session, ticket);
                }
                catch { }
            });
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[成就] 入队异常: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>把这一批念成一句（多条用顿号连），排队式，不抢断。
    ///
    /// <para><b>为什么整段挪回游戏线程</b>（2026-11-04 21:30 修）：攒稿的延时跑在线程池上，
    /// 第一版就在那儿查成就表、`ToFText()` 解本地化——<b>离线线程拿不到本地化文本</b>，
    /// 名字全解析成空，于是 20:46 / 21:25 两次「id=81044 / 70 / 81046 / 20 查不到成就名，不播」
    /// （实机日志实锤）。现在这里只做取件，查表与开口都在 <c>RunOnGameThread</c> 里做。</para></summary>
    static void Flush(object session, object ticket)
    {
        List<int> ids;
        lock (_lock)
        {
            if (!ReferenceEquals(session, _session) || !ReferenceEquals(ticket, _pendingTicket)
                || _pending.Count == 0) return;
            _pendingTicket = null;
            ids = new List<int>(_pending);
            _pending.Clear();
        }

        FThreading.RunOnGameThread(() => SpeakBatch(session, ids));
    }

    static void SpeakBatch(object session, List<int> ids)
    {
        try
        {
            if (!ReferenceEquals(session, _session)) return;
            var names = new List<string>(ids.Count);
            foreach (int id in ids)
            {
                var desc = GameDBRuntime.GetAchievementDesc(id);
                if (desc == null)
                {
                    A11yLog.Info($"[成就] id={id} 成就表里没有这个 id，不播");
                    continue;
                }
                string? name = DescText.Read(desc, "Name");
                if (string.IsNullOrEmpty(name))
                {
                    // 运行时名字是"语言表里没有的 key"时（实机 id=38 就是这样），用游戏包里导出的中文名兜底
                    string? fallback = AchievementNameFallback.Get(id);
                    name = RewardRules.Achievements.ChooseName(name, fallback);
                    if (name == null)
                    {
                        A11yLog.Info($"[成就] id={id} 名字取不到（表里空 / 语言表没这条 / 兜底表没这条），不播");
                        continue;
                    }
                    A11yLog.Info($"[成就] id={id} 运行时名字解析不出来，用内置中文名兜底");
                }
                string clean = RewardRules.Achievements.StripDevNote(name);
                if (clean != name)
                    A11yLog.Info($"[成就] id={id} 名字里的开发备注已剥掉：「{name}」→「{clean}」");
                if (!RewardRules.Achievements.HasSpeakableName(clean))
                {
                    A11yLog.Info($"[成就] id={id} 剥掉开发备注后没剩下名字，不播");
                    continue;
                }
                names.Add(clean);
            }
            if (names.Count == 0) return;

            string text = RewardRules.Achievements.Compose(names);
            A11yLog.Info($"[成就] 念「{text}」");
            if (!ReferenceEquals(session, _session)) return;
            // AD659 第 22 项：攒稿合并后的整句只记一条，内容与紧接着的唯一一次播报完全相同。
            SpeechHistory.AddResults(text);
            A11yTolk.Speak(text, interrupt: false);
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[成就] 播报异常: {ex.GetType().Name}: {ex.Message}");
        }
    }

}
