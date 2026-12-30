using System;
using System.Collections.Generic;
using System.Linq;
using WkAccess.A11y;

namespace WkAccess.A11yMod;

/// <summary>
/// 第六批第 3 组：持续动作的核心运行账。按键/手柄的按下沿在这里认领一个已开始的持续动作，
/// 松开沿按<strong>按下当时的归属</strong>释放；同设备重复按下不重发，两设备同按按动作引用计数。
/// 本类不轮询、不订阅、不读设备。真实事件由第 2、4 组的入口送入；镜头只沿用
/// <see cref="CameraTurnKeys"/> 已有的游戏帧泵，鼠标和左修饰键的输出仍归原业务类。
///
/// <para>生命周期：<see cref="Register"/> 由各业务类在 Start 时登记、Stop 时撤销。
/// <see cref="Start"/> 只开放运行账；<see cref="Stop"/> 撤两设备并逐动作补一次释放。
/// 后台不持公共配置锁、不读屏、不等待异步任务。</para>
/// </summary>
internal static class BindingHold
{
    internal const string CameraLeft = "kb.camera.left";
    internal const string CameraRight = "kb.camera.right";
    internal const string CameraUp = "kb.camera.up";
    internal const string CameraDown = "kb.camera.down";
    internal const string MouseLeft = "kb.hold.mouseLeft";
    internal const string MouseRight = "kb.hold.mouseRight";
    internal const string LeftShift = "kb.hold.leftShift";
    internal const string LeftCtrl = "kb.hold.leftCtrl";

    internal static readonly string[] AllIds =
    {
        CameraLeft, CameraRight, CameraUp, CameraDown, MouseLeft, MouseRight, LeftShift, LeftCtrl,
    };

    static readonly HashSet<string> Continuous = new(AllIds, StringComparer.Ordinal);
    static readonly object Gate = new();

    sealed class Owner
    {
        internal Func<bool> Start = () => false;   // 只在实际开始的那一下调用；false = 没有开始，不记账
        internal Func<bool> CanStay = () => false; // 已开始后沿/换页/改绑时复核；false = 立即释放
        internal Action Stop = () => { };
    }

    sealed class Claim
    {
        internal string Id = "";
        internal bool Pad;
        internal string Primary = "";
        internal string[] Participants = Array.Empty<string>();
        internal long Seq;
    }

    static readonly Dictionary<string, Owner> Owners = new(StringComparer.Ordinal);
    static readonly Dictionary<string, Claim> Claims = new(StringComparer.Ordinal);
    static readonly Dictionary<string, List<Claim>> ByAction = new(StringComparer.Ordinal);
    static bool _started;
    static long _seq;

    /// <summary>是否属于本组八个持续动作。只读目录事实，不取决于此刻是否已绑定或已开始。</summary>
    internal static bool IsContinuous(string id) => !string.IsNullOrEmpty(id) && Continuous.Contains(id);
    internal static bool IsStarted { get { lock (Gate) return _started; } }
    internal static int ActiveClaimCount { get { lock (Gate) return Claims.Count; } }
    internal static bool AnyActive { get { lock (Gate) return Claims.Count != 0; } }

    /// <summary>业务类 Start 时登记；Stop 时撤销。同一 ID 的旧代回调不能从旧类里再改写新归属。</summary>
    internal static void Register(string id, Func<bool> start, Func<bool> canStay, Action stop)
    {
        if (!IsContinuous(id)) throw new ArgumentException("不是持续动作: " + id, nameof(id));
        lock (Gate) Owners[id] = new Owner
        {
            Start = start ?? throw new ArgumentNullException(nameof(start)),
            CanStay = canStay ?? throw new ArgumentNullException(nameof(canStay)),
            Stop = stop ?? throw new ArgumentNullException(nameof(stop)),
        };
    }

    internal static void Unregister(string id)
    {
        lock (Gate) Owners.Remove(id);
    }

    internal static void Start()
    {
        lock (Gate)
        {
            if (_started) return;
            Claims.Clear(); ByAction.Clear();
            _started = true;
        }
        A11yLog.Info("[持续键] 运行账启动；八个动作见改键目录，手柄默认仍为空");
    }

    /// <summary>卸载/整体停止：撤两设备全部归属；每个已开始动作恰好补一次 Stop。不删除业务类登记。</summary>
    internal static void Stop()
    {
        lock (Gate)
        {
            _started = false;
            var affected = Claims.Values.Select(c => c.Id).Distinct(StringComparer.Ordinal).ToArray();
            Claims.Clear(); ByAction.Clear();
            foreach (var id in affected) StopOwnerLocked(id);
        }
    }

    static string KeyOf(bool pad, string control) => (pad ? "p:" : "k:") + control;

    static bool Fail(string what, Exception ex)
    {
        A11yLog.Warning($"[持续键] {what}异常: {ex.GetType().Name}; 按未开始/立即释放处理");
        return false;
    }

    static bool StartOwnerLocked(string id)
    {
        if (!Owners.TryGetValue(id, out var owner)) return false;
        try { return owner.Start(); }
        catch (Exception ex) { return Fail("开始 " + id, ex); }
    }

    static void StopOwnerLocked(string id)
    {
        if (!Owners.TryGetValue(id, out var owner)) return;
        try { owner.Stop(); }
        catch (Exception ex) { Fail("停止 " + id, ex); }
    }

    static bool CanStayOwnerLocked(string id)
    {
        if (!Owners.TryGetValue(id, out var owner)) return false;
        try { return owner.CanStay(); }
        catch (Exception ex) { Fail("复核 " + id, ex); return false; }
    }

    /// <summary>契约入口：control 是本次按下的主键。默认没有参与修饰键；完整输入适配器用重载带上。</summary>
    internal static bool Press(string id, bool pad, string control)
        => Press(id, pad, control, null);

    /// <summary>
    /// 带参与键的入口。participants 只列按下当时要求的修饰键（以及主键本身），不把随手按着的其它键算进去。
    /// 开始成功才记账；false = 未开始或已由别的物理键占用，不伪造一次按下。
    /// </summary>
    internal static bool Press(string id, bool pad, string control, IEnumerable<string>? participants)
    {
        if (BindingInput.Loading) return false;
        if (string.IsNullOrEmpty(control) || !IsContinuous(id)) return false;
        var parts = new List<string>(4) { control };
        if (participants != null)
            foreach (var p in participants)
                if (!string.IsNullOrEmpty(p) && !parts.Contains(p, StringComparer.Ordinal)) parts.Add(p);

        lock (Gate)
        {
            if (!_started) return false;
            string key = KeyOf(pad, control);
            if (Claims.TryGetValue(key, out var existing))
                return string.Equals(existing.Id, id, StringComparison.Ordinal);   // 重复按下，不重发任何开始副作用
            if (!Owners.ContainsKey(id)) return false;
            ByAction.TryGetValue(id, out var list);
            bool active = list != null && list.Count > 0;
            if (!active)
            {
                if (!StartOwnerLocked(id))
                {
                    A11yLog.Info($"[持续键] {id} 未开始（闸门/开关不允许或输出失败），不记按下");
                    return false;
                }
                list = new List<Claim>(2); ByAction[id] = list;
            }
            var claim = new Claim
            {
                Id = id, Pad = pad, Primary = control, Participants = parts.ToArray(), Seq = ++_seq,
            };
            Claims[key] = claim;
            list!.Add(claim);
            A11yLog.Info($"[持续键] 按下 {(pad ? "手柄" : "键盘")} {control} → {id}"
                         + (active ? "（并入已开始动作，不重发）" : parts.Count > 1 ? "（组合 " + string.Join("+", parts) + "）" : ""));
            return true;
        }
    }

    static bool RemoveClaimLocked(Claim claim)
    {
        string key = KeyOf(claim.Pad, claim.Primary);
        if (!Claims.TryGetValue(key, out var found) || !ReferenceEquals(found, claim)) return false;
        Claims.Remove(key);
        if (ByAction.TryGetValue(claim.Id, out var list))
        {
            list.Remove(claim);
            if (list.Count != 0) return true;
            ByAction.Remove(claim.Id);
        }
        StopOwnerLocked(claim.Id);
        return true;
    }

    /// <summary>
    /// 松开沿：只按原归属释放，绝不重新查此刻绑定到了哪个键。任何参与键（含先松的修饰键）
    /// 都释放它按下时参与的那一笔；迟到的第二次松开是空操作。
    /// </summary>
    internal static bool Release(bool pad, string control)
    {
        if (string.IsNullOrEmpty(control)) return false;
        lock (Gate)
        {
            if (!_started) return false;
            var hits = Claims.Values
                .Where(c => c.Pad == pad && c.Participants.Contains(control, StringComparer.Ordinal))
                .OrderBy(c => c.Seq).ToArray();
            if (hits.Length == 0) return false;
            foreach (var claim in hits) RemoveClaimLocked(claim);
            A11yLog.Info($"[持续键] 松开 {(pad ? "手柄" : "键盘")} {control} → 已释放 {hits.Length} 笔原归属");
            return true;
        }
    }

    /// <summary>null 撤两设备；true 只撤手柄，false 只撤键盘。总是每个已开始动作一次 Stop。</summary>
    internal static void Cancel(bool? pad = null)
    {
        lock (Gate)
        {
            if (Claims.Count == 0) return;
            var hits = Claims.Values.Where(c => !pad.HasValue || c.Pad == pad.Value).OrderBy(c => c.Seq).ToArray();
            foreach (var claim in hits) RemoveClaimLocked(claim);
            if (hits.Length != 0)
                A11yLog.Info($"[持续键] 取消 {(pad.HasValue ? (pad.Value ? "手柄" : "键盘") : "两设备")} {hits.Length} 笔");
        }
    }

    internal static void CancelAction(string id)
    {
        lock (Gate)
        {
            if (!ByAction.TryGetValue(id, out var list)) return;
            foreach (var claim in list.ToArray()) RemoveClaimLocked(claim);
        }
    }

    internal static void CancelActions(params string[] ids)
    {
        foreach (var id in ids) CancelAction(id);
    }

    /// <summary>改绑/清空/恢复当前设备：不动另一设备；仍被另一设备占着的动作不重复 Stop。</summary>
    internal static void OnBindingChanged(string id, bool pad)
    {
        lock (Gate)
        {
            if (!ByAction.TryGetValue(id, out var list)) return;
            var hits = list.Where(c => c.Pad == pad).ToArray();
            foreach (var claim in hits) RemoveClaimLocked(claim);
            if (hits.Length != 0) A11yLog.Info($"[持续键] {id} 的{(pad ? "手柄" : "键盘")}绑定改变，释放 {hits.Length} 笔旧归属");
        }
    }

    /// <summary>
    /// 已有闸翻转后的复核：只查已开始的动作还许不允许，例如开关关、失焦、输入页/菜单、
    /// 角色或场景不再有效。没有归属时是空操作，不新起任何轮询。
    /// </summary>
    internal static void Revalidate()
    {
        lock (Gate)
        {
            if (!_started || Claims.Count == 0) return;
            foreach (var claim in Claims.Values.OrderBy(c => c.Seq).ToArray())
            {
                if (!Claims.ContainsKey(KeyOf(claim.Pad, claim.Primary))) continue;
                if (!CanStayOwnerLocked(claim.Id)) RemoveClaimLocked(claim);
            }
        }
    }

    internal static bool IsHeld(string id)
    {
        lock (Gate) return ByAction.TryGetValue(id, out var list) && list.Count > 0;
    }

    internal static bool AnyHeld(params string[] ids)
    {
        lock (Gate)
            foreach (var id in ids)
                if (ByAction.TryGetValue(id, out var list) && list.Count > 0) return true;
        return false;
    }

    internal static bool Owns(bool pad, string control)
    {
        lock (Gate) return _started && Claims.ContainsKey(KeyOf(pad, control));
    }

    internal static int ClaimCount(string id)
    {
        lock (Gate) return ByAction.TryGetValue(id, out var list) ? list.Count : 0;
    }

    internal static string[] Participants(string id)
    {
        lock (Gate)
            return ByAction.TryGetValue(id, out var list)
                ? list.SelectMany(c => c.Participants.Select(p => (c.Pad ? "pad:" : "key:") + p)).ToArray()
                : Array.Empty<string>();
    }
}
