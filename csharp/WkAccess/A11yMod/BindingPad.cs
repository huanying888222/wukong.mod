using System;
using System.Collections.Generic;
using System.Linq;
using WkAccess.A11y;

namespace WkAccess.A11yMod;

/// <summary>
/// 学生 4 的运行时接线面。其它五组的真实类型在老师合并时才一起编译；本组主副本不能
/// 依赖尚不存在的类型，所以这里用约定签名的委托接收真实端点。安装时必须交真实方法组，
/// 测试可以交同签名记录器；生产端不提供固定成功或替身动作。
/// </summary>
internal sealed class BindingPadEndpoints
{
    // 学生 2：普通动作。
    internal Func<string, bool, BindingContext, bool>? ActionCanRun { get; set; }
    internal Func<string, bool, bool>? ActionTryRun { get; set; }

    // 学生 3：持续按住、释放、取消和是否持续。
    internal Func<string, bool, string, bool>? HoldPress { get; set; }
    internal Func<bool, string, bool>? HoldRelease { get; set; }
    internal Action<bool?>? HoldCancel { get; set; }
    internal Func<string, bool>? HoldIsContinuous { get; set; }

    // 学生 5：默认或改绑后的原生动作。UsesOriginalGesture=true 时仍由旧路径计数/捕获。
    internal Func<string, bool, BindingContext, bool>? NativeCanRun { get; set; }
    internal Func<string, bool, bool>? NativeTryRun { get; set; }
    internal Func<long>? MenuRevision { get; set; }
    internal Action? NativeReset { get; set; }
    internal Func<string, bool>? NativeUsesOriginalGesture { get; set; }
}

/// <summary>一次 Button 回放的附带结果，只给真实入口同步转交旧原生闸门和离线检查使用。</summary>
internal sealed class BindingPadOutcome
{
    internal bool Consumed;
    internal bool HadCycle;
    internal bool WasChord;
    internal bool HoldFired;
    internal string Control = "";
    internal long HeldMs = -1;
    /// <summary>本次松开是否仍是一下干净的短按：裸键、未到 500 毫秒、未被长按接管。</summary>
    internal bool ShortPress;
    /// <summary>本次有效双击已经通过 CanRun 且交给询问传送接收端。</summary>
    internal bool TeleportRequested;
    internal readonly List<string> Invoked = new();
}

/// <summary>
/// 学生 4：手柄实际手势的唯一运行时判定器。输入只有既有游戏按键事件与既有 33ms 扳机采样；
/// 这里不注册轮询、线程、计时器、订阅或音频。所有到点判断都由已有节拍把 now 传进来。
///
/// <para>它按“动作的有效绑定”匹配主键、修饰键和手势，不按物理键整支照搬旧逻辑。一次按压在
/// 按下时记住参与键；组合在任一成员先松开时只结算一次，余下成员尾沿吞掉。普通动作先问
/// CanRun，再 TryRun 一次；持续动作按下走 Press、松开走 Release，重置走 Cancel。默认原生
/// 手势不在这里重放，交由第五组和旧 StanceGestureGate / CloudMoveGate 保留原路径。</para>
/// </summary>
internal static class BindingPad
{
    static readonly object Gate = new();
    /// <summary>沿用现有 MonotonicClock；离线回放可替换同一时间源，不新建时钟或节拍。</summary>
    internal static Func<long> Clock = () => MonotonicClock.Now;
    static BindingPadEndpoints? _endpoints;
    static bool _installed;
    static int _generation;

    static readonly HashSet<string> NativeIds = new(StringComparer.Ordinal)
    {
        "kb.stance.heavy", "kb.stance.prop", "kb.stance.poke", "kb.cloud.toggle",
    };
    static readonly string[] NativeIdsInOrder = { "kb.stance.heavy", "kb.stance.prop", "kb.stance.poke", "kb.cloud.toggle" };

    sealed class Cycle
    {
        internal string Control = "";
        internal string Signature = "";
        internal string[] Modifiers = Array.Empty<string>();
        internal long DownAt;
        internal bool HoldFired;
        internal bool ContinuousReserved;
        internal bool ContinuousStarted;
        internal string? ContinuousId;
        internal string? ContinuousMain;
    }

    sealed class History
    {
        internal bool HasLast;
        internal bool HasPrev;
        internal long LastRelease;
        internal long PrevRelease;
        internal long LastDown;
    }

    sealed class Plan
    {
        internal readonly List<PadRuntimeEntry> Triple = new();
        internal readonly List<PadRuntimeEntry> Double = new();
        internal readonly List<PadRuntimeEntry> Tap = new();
        internal bool NativeTripleQualified;
        internal bool HasOrdinaryShortBound;
    }

    sealed class Pending
    {
        internal bool Native;
        internal string Id = "";
    }

    static readonly List<string> _heldOrder = new();
    static readonly Dictionary<string, long> _downAt = new(StringComparer.Ordinal);
    static readonly List<Cycle> _cycles = new();
    static readonly HashSet<string> _swallow = new(StringComparer.Ordinal);
    static readonly Dictionary<string, History> _hist = new(StringComparer.Ordinal);
    static string _lastCompletedSignature = "";

    static string _fingerprint = "";
    static BindingContext _context;
    static long _menuRevision;
    static bool _hasContext;

    internal static bool IsInstalled { get { lock (Gate) return _installed; } }

    /// <summary>组合根在 ModBindingCore.Start 及全部端点就绪后安装；重复安装先清运行账。</summary>
    internal static void Install(BindingPadEndpoints endpoints)
    {
        if (endpoints == null) throw new ArgumentNullException(nameof(endpoints));
        BindingPadEndpoints? old;
        lock (Gate)
        {
            old = _installed ? _endpoints : null;
            _endpoints = endpoints;
            _installed = true;
            _generation++;
            ClearRuntimeUnsafe();
        }
        if (old != null) CancelHooks(old);
    }

    /// <summary>卸载：先取消已启动的持续动作，再丢弃旧端点与全部半截账。迟到松开不再分发。</summary>
    internal static void Stop()
    {
        BindingPadEndpoints? old;
        bool cancel;
        lock (Gate)
        {
            old = _endpoints;
            cancel = _installed && HasRuntimeUnsafe();
            _installed = false;
            _endpoints = null;
            _generation++;
            ClearRuntimeUnsafe();
        }
        if (cancel && old != null) CancelHooks(old);
    }

    /// <summary>失焦、断连、切图、开菜单、改键和卸载统一清账；幂等，不重新查新绑定。</summary>
    internal static void Reset()
    {
        BindingPadEndpoints? ep; bool cancel;
        lock (Gate)
        {
            ep = _endpoints;
            cancel = _installed && HasRuntimeUnsafe();
            _generation++;
            ClearRuntimeUnsafe();
        }
        if (cancel && ep != null) CancelHooks(ep);
    }

    internal static bool HasLiveState
    {
        get { lock (Gate) return _installed && HasRuntimeUnsafe(); }
    }

    internal static bool IsControlHeld(string control)
    {
        lock (Gate) return _installed && _downAt.ContainsKey(control);
    }

    internal static bool UsesOriginalGesture(string actionId)
    {
        BindingPadEndpoints? ep;
        lock (Gate) { if (!_installed) return false; ep = _endpoints; }
        return ep != null && IsOriginal(ep, actionId);
    }

    internal static bool HasAnyOriginalGesture()
    {
        for (int i = 0; i < NativeIdsInOrder.Length; i++)
            if (UsesOriginalGesture(NativeIdsInOrder[i])) return true;
        return false;
    }

    static bool HasRuntimeUnsafe()
        => _downAt.Count > 0 || _cycles.Count > 0 || _swallow.Count > 0 || _hist.Count > 0
           || _lastCompletedSignature.Length > 0;

    static void ClearRuntimeUnsafe()
    {
        _heldOrder.Clear();
        _downAt.Clear();
        _cycles.Clear();
        _swallow.Clear();
        _hist.Clear();
        _lastCompletedSignature = "";
        _fingerprint = "";
        _context = BindingContext.None;
        _hasContext = false;
    }

    static void CancelHooks(BindingPadEndpoints ep)
    {
        try { ep.HoldCancel?.Invoke(true); }
        catch (Exception ex) { A11yLog.Warning($"[手柄手势] 取消持续动作异常，按已释放处理: {ex.GetType().Name}"); }
        try { ep.NativeReset?.Invoke(); }
        catch (Exception ex) { A11yLog.Warning($"[手柄手势] 原生桥重置异常: {ex.GetType().Name}"); }
    }

    static bool IsOriginal(BindingPadEndpoints ep, string actionId)
    {
        if (!NativeIds.Contains(actionId)) return false;
        try { return ep.NativeUsesOriginalGesture?.Invoke(actionId) == true; }
        catch (Exception ex)
        {
            A11yLog.Warning($"[手柄手势] UsesOriginalGesture({actionId}) 异常，按改绑路径: {ex.GetType().Name}");
            return false;
        }
    }

    static string Signature(string control, string[] modifiers)
        => modifiers.Length == 0 ? control : control + "|" + string.Join("+", modifiers);

    static string Fingerprint(IReadOnlyList<PadRuntimeEntry> entries)
    {
        var parts = new List<string>(entries.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            parts.Add(e.Action.Id + "=" + e.Binding.Encode());
        }
        return string.Join(";", parts);
    }

    static string[] ChooseModifiers(IReadOnlyList<PadRuntimeEntry> entries, string control, BindingContext context)
    {
        string[] best = Array.Empty<string>();
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            var b = e.Binding;
            if (!string.Equals(b.Control, control, StringComparison.Ordinal) || b.Modifiers.Count == 0) continue;
            if (!BindingScene.Allows(e.Action.Id, true, context)) continue;
            if (b.Modifiers.Count <= best.Length) continue;
            bool allHeld = true;
            for (int m = 0; m < b.Modifiers.Count; m++)
                if (!_downAt.ContainsKey(b.Modifiers[m])) { allHeld = false; break; }
            if (!allHeld) continue;
            best = b.Modifiers.ToArray();
        }
        return best;
    }

    static bool HasModifier(string[] modifiers, string control)
    {
        for (int i = 0; i < modifiers.Length; i++)
            if (string.Equals(modifiers[i], control, StringComparison.Ordinal)) return true;
        return false;
    }

    static void ClearHistoriesUnsafe()
    {
        _hist.Clear();
        _lastCompletedSignature = "";
    }

    static History HistoryForUnsafe(string signature)
    {
        if (!_hist.TryGetValue(signature, out var h)) { h = new History(); _hist[signature] = h; }
        return h;
    }

    static void RecordShortUnsafe(string signature, long now, long downAt)
    {
        var h = HistoryForUnsafe(signature);
        if (h.HasLast)
        {
            h.HasPrev = true;
            h.PrevRelease = h.LastRelease;
        }
        h.HasLast = true;
        h.LastRelease = now;
        h.LastDown = downAt;
    }

    static bool SameModifiers(IReadOnlyList<string> a, string[] b)
    {
        if (a.Count != b.Length) return false;
        for (int i = 0; i < b.Length; i++)
            if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
        return true;
    }

    static bool TimingTriple(ModAction action, History h, long now)
    {
        if (!h.HasLast || !h.HasPrev || now < h.LastRelease || h.LastRelease < h.PrevRelease) return false;
        return now - h.LastRelease <= action.PadTripleWindowMs
               && h.LastRelease - h.PrevRelease <= action.PadTripleWindowMs;
    }

    static bool TimingDouble(ModAction action, History h, Cycle cycle, long now)
    {
        if (!h.HasLast || now < h.LastRelease) return false;
        if (string.Equals(action.Id, "kb.route.repath", StringComparison.Ordinal))
            return cycle.DownAt >= h.LastDown && cycle.DownAt - h.LastDown <= action.PadDoubleWindowMs;
        return now - h.LastRelease <= action.PadDoubleWindowMs;
    }

    static bool QueryCanRun(BindingPadEndpoints ep, bool native, string id, BindingContext context)
    {
        try
        {
            var fn = native ? ep.NativeCanRun : ep.ActionCanRun;
            return fn != null && fn(id, true, context);
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[手柄手势] CanRun({id}) 异常，按已消费不能执行处理: {ex.GetType().Name}");
            return false;
        }
    }

    static void TryRun(BindingPadEndpoints ep, bool native, string id, BindingPadOutcome outcome)
    {
        try
        {
            var fn = native ? ep.NativeTryRun : ep.ActionTryRun;
            outcome.Invoked.Add(id);
            fn?.Invoke(id, true);
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[手柄手势] TryRun({id}) 异常，按已消费不落到另一动作: {ex.GetType().Name}");
        }
    }

    static bool QueryAndRun(BindingPadEndpoints ep, bool native, string id, BindingContext context,
        int generation, BindingPadOutcome outcome)
    {
        if (!QueryCanRun(ep, native, id, context)) return false;
        bool stillInstalled;
        lock (Gate) stillInstalled = _installed && generation == _generation;
        if (!stillInstalled) return false;
        TryRun(ep, native, id, outcome);
        return true;
    }

    /// <summary>核对绑定/布局/场景指纹；变化时清半截并返回 true，由调用方在锁外取消旧持续动作。</summary>
    static bool Prepare(BindingPadEndpoints ep, IReadOnlyList<PadRuntimeEntry> snapshot, BindingContext context)
    {
        lock (Gate)
        {
            if (!_installed || !ReferenceEquals(_endpoints, ep)) return false;
            long revision = ep.MenuRevision?.Invoke() ?? 0;
            bool crossedPage = _hasContext && revision != _menuRevision;
            _menuRevision = revision;
            string fp = Fingerprint(snapshot);
            if (_fingerprint.Length == 0) _fingerprint = fp;
            else if (!string.Equals(_fingerprint, fp, StringComparison.Ordinal))
            {
                ClearRuntimeUnsafe(); _fingerprint = fp; _context = context; _hasContext = true;
                return true;
            }
            if (!_hasContext) { _context = context; _hasContext = true; }
            else if (crossedPage || _context != context)
            {
                ClearRuntimeUnsafe(); _fingerprint = fp; _context = context; _hasContext = true;
                return true;
            }
            return false;
        }
    }

    internal static bool Button(string control, bool down, long now, BindingContext context)
        => ButtonDetailed(control, down, now, context, null).Consumed;

    /// <summary>
    /// 实际手柄按键/扳机沿。真实入口与离线回放走同一方法。skipActionId 只给 XInputPoller 在
    /// 默认招云原牌已消费时抑制伴随的下键扫怪；空的普通调用不受影响。
    /// </summary>
    internal static BindingPadOutcome ButtonDetailed(string control, bool down, long now, BindingContext context,
        string? skipActionId)
    {
        string key = control ?? "";
        var outcome = new BindingPadOutcome { Control = key };
        if (key.Length == 0 || Array.IndexOf(ModPadBinding.ControlOrder, key) < 0) return outcome;

        BindingPadEndpoints? ep;
        lock (Gate) { if (!_installed || _endpoints == null) return outcome; ep = _endpoints; }
        var snapshot = ModBindingCore.SnapshotGamepadRuntime();
        bool reset = Prepare(ep, snapshot, context);
        if (reset) CancelHooks(ep);

        bool preview = false;
        bool continuous = false;
        Cycle? cycleRef = null;
        string? continuousId = null;
        int generation = 0;
        bool releaseMain = false;
        string? releaseMainControl = null;
        var oldReleasedMains = new List<string>();
        var direct = new List<Pending>();
        var doubles = new List<Pending>();
        var fallback = new List<Pending>();
        bool clearOnDoubleFail = false;
        bool keepHistoryForTriple = false;

        lock (Gate)
        {
            if (!_installed || !ReferenceEquals(_endpoints, ep)) return outcome;
            generation = _generation;

            if (down)
            {
                if (_downAt.ContainsKey(key)) return outcome;
                string[] mods = ChooseModifiers(snapshot, key, context);

                // 新主键把先按住的键收为修饰；被替换的半截组合不再有机会结算。
                for (int i = _cycles.Count - 1; i >= 0; i--)
                {
                    var old = _cycles[i];
                    bool sharesControl = old.Modifiers.Any(m => string.Equals(m, key, StringComparison.Ordinal));
                    bool takesOldMain = HasModifier(mods, old.Control);
                    bool sharesChosen = mods.Length > 0
                        && (HasModifier(mods, old.Control) || old.Modifiers.Any(m => HasModifier(mods, m)));
                    if (!sharesControl && !takesOldMain && !sharesChosen) continue;
                    _cycles.RemoveAt(i);
                    if (old.ContinuousStarted && old.ContinuousMain != null) oldReleasedMains.Add(old.ContinuousMain);
                    _swallow.Add(old.Control);
                    for (int k = 0; k < old.Modifiers.Length; k++)
                        if (!string.Equals(old.Modifiers[k], key, StringComparison.Ordinal)) _swallow.Add(old.Modifiers[k]);
                }
                _heldOrder.Add(key);
                _downAt[key] = now;
                var cycle = new Cycle
                {
                    Control = key, Modifiers = mods, Signature = Signature(key, mods), DownAt = now,
                };
                _swallow.Remove(key);
                _cycles.Add(cycle);
                cycleRef = cycle;

                for (int i = 0; i < snapshot.Count; i++)
                {
                    var e = snapshot[i];
                    if (!string.Equals(e.Binding.Control, key, StringComparison.Ordinal)
                        || !SameModifiers(e.Binding.Modifiers, mods)) continue;
                    if (!BindingScene.Allows(e.Action.Id, true, context)) continue;
                    if (e.Action.Id == "kb.sound.preview" && e.Binding.Gesture == BindingGesture.Tap)
                    {
                        cycle.HoldFired = true;
                        preview = outcome.Consumed = true;
                        break;
                    }
                    if (e.Binding.Gesture is not (BindingGesture.Continuous or BindingGesture.Tap or BindingGesture.Hold)) continue;
                    bool isCont;
                    try { isCont = ep.HoldIsContinuous?.Invoke(e.Action.Id) == true; }
                    catch { isCont = false; }
                    if (!isCont) continue;
                    cycle.ContinuousReserved = true;
                    cycle.ContinuousId = e.Action.Id;
                    cycle.ContinuousMain = key;
                    ClearHistoriesUnsafe();
                    outcome.Consumed = true;
                    outcome.HadCycle = true;
                    outcome.WasChord = mods.Length > 0;
                    continuous = true;
                    continuousId = e.Action.Id;
                    break;
                }
            }
            else
            {
                if (!_downAt.TryGetValue(key, out var downAt)) return outcome;
                _downAt.Remove(key);
                _heldOrder.Remove(key);
                bool swallowed = _swallow.Remove(key);
                int idx = -1;
                for (int i = _cycles.Count - 1; i >= 0; i--)
                    if (HasModifier(_cycles[i].Modifiers, key)) { idx = i; break; }
                if (idx < 0)
                    for (int i = _cycles.Count - 1; i >= 0; i--)
                        if (string.Equals(_cycles[i].Control, key, StringComparison.Ordinal)) { idx = i; break; }
                if (idx < 0) { outcome.Consumed = swallowed; return outcome; }
                var cycle = _cycles[idx];
                _cycles.RemoveAt(idx);
                outcome.HadCycle = true;
                outcome.WasChord = cycle.Modifiers.Length > 0;
                outcome.HeldMs = now - cycle.DownAt;
                outcome.Control = key;
                outcome.HoldFired = cycle.HoldFired;

                // 组合任意成员先松：结算者之外仍按着的成员/主键都只吞尾沿。
                if (!string.Equals(cycle.Control, key, StringComparison.Ordinal)) _swallow.Add(cycle.Control);
                for (int m = 0; m < cycle.Modifiers.Length; m++)
                    if (!string.Equals(cycle.Modifiers[m], key, StringComparison.Ordinal)) _swallow.Add(cycle.Modifiers[m]);

                if (cycle.ContinuousReserved)
                {
                    outcome.Consumed = true;
                    if (cycle.ContinuousStarted && cycle.ContinuousMain != null)
                    {
                        releaseMain = true; releaseMainControl = cycle.ContinuousMain;
                    }
                    ClearHistoriesUnsafe();
                    outcome.ShortPress = false;
                }
                else if (outcome.HeldMs < 0 || cycle.HoldFired)
                {
                    outcome.Consumed = true;
                    ClearHistoriesUnsafe();
                    outcome.ShortPress = false;
                }
                else
                {
                    string sig = cycle.Signature;
                    if (!string.Equals(_lastCompletedSignature, sig, StringComparison.Ordinal)) ClearHistoriesUnsafe();
                    _lastCompletedSignature = sig;
                    outcome.ShortPress = cycle.Modifiers.Length == 0 && outcome.HeldMs < 500;
                    if (outcome.HeldMs >= 500)
                    {
                        outcome.HoldFired = QueueHold(ep, snapshot, cycle, outcome.HeldMs, context, direct);
                        outcome.Consumed = true;
                        ClearHistoriesUnsafe();
                        outcome.ShortPress = false;
                    }
                    else
                    {
                        _hist.TryGetValue(sig, out var h);
                        var plan = new Plan();
                        bool hasOrdinaryTriple = false;
                        for (int i = 0; i < snapshot.Count; i++)
                        {
                            var e = snapshot[i]; var a = e.Action; var b = e.Binding;
                            if (!string.Equals(b.Control, cycle.Control, StringComparison.Ordinal)
                                || !SameModifiers(b.Modifiers, cycle.Modifiers)
                                || !BindingScene.Allows(a.Id, true, context)) continue;
                            if (skipActionId != null && string.Equals(a.Id, skipActionId, StringComparison.Ordinal)) continue;
                            if (outcome.HeldMs > a.PadTapMaxMs) continue;
                            bool original = IsOriginal(ep, a.Id);
                            if (b.Gesture == BindingGesture.Triple)
                            {
                                if (!original) { hasOrdinaryTriple = true; plan.HasOrdinaryShortBound = true; }
                                if (h != null && TimingTriple(a, h, now))
                                {
                                    if (original) plan.NativeTripleQualified = true;
                                    else plan.Triple.Add(e);
                                }
                            }
                            else if (b.Gesture == BindingGesture.Double)
                            {
                                if (!original)
                                {
                                    plan.HasOrdinaryShortBound = true;
                                    if (h != null && TimingDouble(a, h, cycle, now)) plan.Double.Add(e);
                                }
                            }
                            else if (b.Gesture == BindingGesture.Tap)
                            {
                                if (!original) { plan.Tap.Add(e); plan.HasOrdinaryShortBound = true; }
                            }
                        }

                        outcome.Consumed = plan.Triple.Count > 0 || plan.Double.Count > 0 || plan.Tap.Count > 0
                                           || plan.HasOrdinaryShortBound || plan.NativeTripleQualified;
                        if (!outcome.Consumed) { _hist.Remove(sig); }
                        else if (plan.Triple.Count > 0)
                        {
                            ClearHistoriesUnsafe();
                            // 一次有效手势只交给一个接收端；正常冲突校验使候选唯一，损坏/旧盘
                            // 残留造成重叠时也绝不把同一下依次派给第二项。
                            direct.Add(new Pending { Native = NativeIds.Contains(plan.Triple[0].Action.Id), Id = plan.Triple[0].Action.Id });
                        }
                        else
                        {
                            if (plan.HasOrdinaryShortBound || plan.NativeTripleQualified)
                                RecordShortUnsafe(sig, now, cycle.DownAt);
                            if (plan.Double.Count > 0)
                            {
                                // 状态键这类“同键还绑着三连”的双击不能清前两次；
                                // 询问传送/回中/L3 等没有同键三连的双击仍按新规则立即清账。
                                keepHistoryForTriple = hasOrdinaryTriple;
                                for (int i = 0; i < plan.Double.Count; i++)
                                    doubles.Add(new Pending { Native = NativeIds.Contains(plan.Double[i].Action.Id), Id = plan.Double[i].Action.Id });
                                for (int i = 0; i < plan.Tap.Count; i++)
                                    fallback.Add(new Pending { Native = NativeIds.Contains(plan.Tap[i].Action.Id), Id = plan.Tap[i].Action.Id });
                                clearOnDoubleFail = plan.NativeTripleQualified;
                            }
                            else
                            {
                                if (plan.NativeTripleQualified) ClearHistoriesUnsafe();
                                if (plan.Tap.Count > 0)
                                    direct.Add(new Pending { Native = NativeIds.Contains(plan.Tap[0].Action.Id), Id = plan.Tap[0].Action.Id });
                            }
                        }
                    }
                }
            }
        }

        // ── 锁外：真实端点查询和业务调用 ──
        for (int i = 0; i < oldReleasedMains.Count; i++)
        {
            try { ep.HoldRelease?.Invoke(true, oldReleasedMains[i]); }
            catch (Exception ex) { A11yLog.Warning($"[手柄手势] 旧组合释放({oldReleasedMains[i]}) 异常: {ex.GetType().Name}"); }
        }
        if (down)
        {
            if (preview) QueryAndRun(ep, false, "kb.sound.preview", context, generation, outcome);
            if (!continuous || cycleRef == null) return outcome;
            string id = continuousId ?? "";
            bool can = QueryCanRun(ep, NativeIds.Contains(id), id, context);
            if (!can) return outcome;
            bool still;
            lock (Gate)
            {
                still = _installed && generation == _generation && _cycles.Contains(cycleRef);
                if (still) cycleRef.ContinuousStarted = true;
            }
            if (!still) return outcome;
            try
            {
                bool pressed = ep.HoldPress?.Invoke(id, true, key) == true;
                outcome.Invoked.Add(id);
                if (!pressed) { lock (Gate) cycleRef.ContinuousStarted = false; }
            }
            catch (Exception ex)
            {
                lock (Gate) cycleRef.ContinuousStarted = false;
                A11yLog.Warning($"[手柄手势] HoldPress({id}) 异常，按已消费不落下一次: {ex.GetType().Name}");
            }
            return outcome;
        }

        if (releaseMain)
        {
            try { ep.HoldRelease?.Invoke(true, releaseMainControl!); }
            catch (Exception ex) { A11yLog.Warning($"[手柄手势] HoldRelease({releaseMainControl}) 异常: {ex.GetType().Name}"); }
        }
        if (doubles.Count > 0)
        {
            Pending? chosen = null;
            if (QueryCanRun(ep, doubles[0].Native, doubles[0].Id, context)) chosen = doubles[0];
            if (chosen != null)
            {
                bool still;
                lock (Gate)
                {
                    still = _installed && generation == _generation;
                    if (still && !keepHistoryForTriple) ClearHistoriesUnsafe();
                }
                if (still)
                {
                    if (chosen.Id.StartsWith("kb.teleport.", StringComparison.Ordinal)) outcome.TeleportRequested = true;
                    TryRun(ep, chosen.Native, chosen.Id, outcome);
                }
                return outcome;
            }
            if (clearOnDoubleFail)
            {
                lock (Gate) { if (_installed && generation == _generation) ClearHistoriesUnsafe(); }
            }
            bool ran = false;
            if (fallback.Count > 0)
                ran = QueryAndRun(ep, fallback[0].Native, fallback[0].Id, context, generation, outcome);
            if (fallback.Count > 0 && !ran)
            {
                lock (Gate) { if (_installed && generation == _generation) ClearHistoriesUnsafe(); }
            }
            return outcome;
        }
        bool any = false;
        for (int i = 0; i < direct.Count; i++)
            any |= QueryAndRun(ep, direct[i].Native, direct[i].Id, context, generation, outcome);
        if (direct.Count > 0 && !any)
        {
            // 资格不允许的“短按”不算一次有效连按，避免守卫解除后把下一按误认双击。
            lock (Gate) { if (_installed && generation == _generation) ClearHistoriesUnsafe(); }
        }
        return outcome;
    }

    // 采样和松开共用判定，避免达到阈值后在下一次采样前松开丢失长按。
    static bool QueueHold(BindingPadEndpoints ep, IReadOnlyList<PadRuntimeEntry> snapshot,
        Cycle cycle, long elapsed, BindingContext context, List<Pending> ready)
    {
        for (int i = 0; i < snapshot.Count; i++)
        {
            var e = snapshot[i];
            if (e.Binding.Gesture != BindingGesture.Hold
                || !string.Equals(e.Binding.Control, cycle.Control, StringComparison.Ordinal)
                || !SameModifiers(e.Binding.Modifiers, cycle.Modifiers)
                || !BindingScene.Allows(e.Action.Id, true, context)
                || elapsed < e.Action.PadHoldMs) continue;
            bool cont;
            try { cont = ep.HoldIsContinuous?.Invoke(e.Action.Id) == true; }
            catch { cont = false; }
            if (cont || IsOriginal(ep, e.Action.Id)) continue;
            cycle.HoldFired = true;
            ready.Add(new Pending { Native = NativeIds.Contains(e.Action.Id), Id = e.Action.Id });
            return true;
        }
        return false;
    }

    internal static bool Heartbeat(long now, BindingContext context)
    {
        BindingPadEndpoints? ep;
        lock (Gate)
        {
            if (!_installed || _endpoints == null) return false;
            ep = _endpoints;
            // 最长连按窗口为 500ms。没有按住的键且超出窗口后，停止构造快照和查页面。
            if (_downAt.Count == 0 && _cycles.Count == 0)
            {
                if (!_hist.TryGetValue(_lastCompletedSignature, out var recent)
                    || now < recent.LastRelease || now - recent.LastRelease > 500)
                {
                    ClearHistoriesUnsafe();
                    _swallow.Clear();
                    return false;
                }
            }
        }
        var snapshot = ModBindingCore.SnapshotGamepadRuntime();
        if (Prepare(ep, snapshot, context)) CancelHooks(ep);

        var ready = new List<Pending>();
        int generation;
        lock (Gate)
        {
            if (!_installed || !ReferenceEquals(_endpoints, ep)) return false;
            generation = _generation;
            for (int c = 0; c < _cycles.Count; c++)
            {
                var cycle = _cycles[c];
                if (cycle.ContinuousReserved || cycle.HoldFired) continue;
                if (!_downAt.ContainsKey(cycle.Control)) continue;
                long elapsed = now - cycle.DownAt;
                if (elapsed < 0) continue;
                if (QueueHold(ep, snapshot, cycle, elapsed, context, ready))
                    ClearHistoriesUnsafe();
            }
        }
        for (int i = 0; i < ready.Count; i++)
        {
            bool can = QueryCanRun(ep, ready[i].Native, ready[i].Id, context);
            bool still; lock (Gate) still = _installed && generation == _generation;
            if (can && still)
            {
                var o = new BindingPadOutcome();
                TryRun(ep, ready[i].Native, ready[i].Id, o);
            }
        }
        return ready.Count > 0;
    }
}

/// <summary>真实绑定核心给本组运行时用的只读快照。只返回已 Claim 的手柄动作及有效绑定。</summary>
internal static partial class ModBindingCore
{
    internal static IReadOnlyList<PadRuntimeEntry> SnapshotGamepadRuntime()
    {
        lock (Gate)
        {
            EnsureLoadedUnsafe();
            var list = new List<PadRuntimeEntry>();
            foreach (var action in _actions)
            {
                if (!IsOwnedUnsafe(action.Id, BindingDevice.Gamepad)) continue;
                var binding = EffectiveGamepadUnsafe(action);
                if (binding == null) continue;
                list.Add(new PadRuntimeEntry(action, binding));
            }
            return list;
        }
    }
}

internal sealed class PadRuntimeEntry
{
    internal ModAction Action { get; }
    internal ModPadBinding Binding { get; }
    internal PadRuntimeEntry(ModAction action, ModPadBinding binding) { Action = action; Binding = binding; }
}
