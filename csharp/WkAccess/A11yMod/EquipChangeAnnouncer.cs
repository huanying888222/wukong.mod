using System.Threading;
using WkAccess.A11y;
using WkAccess.A11yMod.Features.Page;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

/// <summary>
/// AD659 05 策略层：只受理 ActorWearEquip / ActorUnWearEquip 的成功结算，在游戏线程读取真实穿戴，
/// 与上一个可信基线的实际生效档位做差，只发布一次整句。启动、停止、换角色/换图/读档建立或
/// 重建基线时不播报；读取失败保留原基线；重复/过期/失败/超时应答不改基线。
/// 不轮询、不建定时器、不写游戏数据；发声仍由 ModMain 接到既有 A11yTolk（interrupt:false）。
/// </summary>
internal static class EquipChangeAnnouncer
{
    /// <summary>AD659 05：只发布已拼好的整句；接线（interrupt:false）在 ModMain。</summary>
    internal static event Action<string>? OnAnnounce;

    static volatile bool _active;
    static int _session;
    static EquipChangeSnapshot? _baseline;

    internal static int Session => Volatile.Read(ref _session);

    /// <summary>由 ModMain 每轮 Init 调用；只复位本轮状态，不自己订阅任何事件。</summary>
    internal static void Start()
    {
        Interlocked.Increment(ref _session);
        _baseline = null;
        _active = true;
        TryEstablishBaseline("启动");
    }

    /// <summary>由 ModMain 每轮 DeInit 调用；先关活门并换轮次，使已排队的旧回调全部失效。</summary>
    internal static void Stop()
    {
        _active = false;
        Interlocked.Increment(ref _session);
        _baseline = null;
    }

    static void TryEstablishBaseline(string reason)
    {
        if (!_active) return;
        try
        {
            if (!EquipChangeReader.TryCaptureSnapshot(out var snapshot))
            {
                A11yLog.Info("[EquipChange] " + reason + "：穿戴事实暂不可读，等待下一次有效观察，不补报");
                return;
            }
            _baseline = snapshot;
            A11yLog.Info("[EquipChange] " + reason + "：建立基线，不补报");
        }
        catch (Exception ex)
        {
            A11yLog.Warning("[EquipChange] 建立基线异常: " + ex.GetType().Name);
        }
    }

    /// <summary>
    /// AD659 05/06 在披挂装备提取后、任何换装请求之前调用：基线缺失或角色/穿戴/地图身份变了时，
    /// 就以此刻真实穿戴建立新基线（不播报）；身份相同则绝不覆盖（避免吞掉尚未处理的成功应答）。
    /// 只由已有焦点事件触发，不新增轮询。
    /// </summary>
    internal static void ObserveFocusBaseline()
    {
        if (!_active) return;
        try
        {
            if (_baseline != null && EquipChangeReader.StillCurrent(_baseline)) return;
            if (!EquipChangeReader.TryCaptureSnapshot(out var now)) return;
            _baseline = now;
            A11yLog.Info("[EquipChange] 焦点前观察：建立/重建基线，不补报");
        }
        catch (Exception ex)
        {
            A11yLog.Warning("[EquipChange] 焦点前基线观察异常: " + ex.GetType().Name);
        }
    }

    /// <summary>
    /// 原生回调结束后只交出标量结果，游戏线程就地执行，其他线程只投递一次。超时、失败、UID 无效、已停止时安静丢弃。
    /// </summary>
    internal static void SubmitNativeResult(bool timedOut, bool success, EquipChangeOperation operation, ulong uid, int? receiptSession = null)
    {
        // 先取本轮编号，再读活门：若在两者之间发生 Stop/Start，拿到的是旧编号，旧回调不会借新轮复活。
        int session = receiptSession ?? Session;
        if (timedOut || !success || uid == 0 || !_active) return;
        try
        {
            FThreading.RunOnGameThreadAsync(() => ApplyOnGameThread(session, operation, uid));
        }
        catch (Exception ex)
        {
            A11yLog.Warning("[EquipChange] 投递游戏线程失败: " + ex.GetType().Name);
        }
    }

    static void ApplyOnGameThread(int session, EquipChangeOperation operation, ulong uid)
    {
        if (!_active || session != Volatile.Read(ref _session)) return;
        try
        {
            if (!EquipChangeReader.TryCaptureSnapshot(out var now))
            {
                // 读失败不是“空”：保留旧基线，不比较也不更新。
                A11yLog.Warning("[EquipChange] 穿戴事实读取失败，保留基线且不播报");
                return;
            }
            if (!EquipChangeReader.MatchesReceipt(operation, uid, now))
            {
                // 延迟旧应答：它请求的实例不在当前真实结果中。忽略，不动基线。
                A11yLog.Info("[EquipChange] 忽略与当前实际穿戴不符的旧/重复结算");
                return;
            }
            if (_baseline == null || !_baseline.SameContext(now))
            {
                // 换角色/换图/读档后的第一次可信观察只建立基线，不拿上一份数据做差。
                _baseline = now;
                A11yLog.Info("[EquipChange] 新角色/场景/读档：建立基线，不补报");
                return;
            }

            // 当前仍穿着旧件、或旧件早就卸了，都不能用旧成功通知解释其它实例的变化。
            if (EquipChangeReader.MatchesReceipt(operation, uid, _baseline)) return;
            var before = _baseline;
            _baseline = now;
            var notice = EquipChangePolicy.DiffSuitTiers(before.ActiveTiers, now.ActiveTiers);
            if (notice.IsEmpty) return;
            var text = EquipChangePolicy.ComposeSuitNotice(notice);
            if (string.IsNullOrEmpty(text)) return;
            // 计算期间若外部已 DeInit/重启，编号已变，不在旧轮最后一步出声。
            if (!_active || session != Volatile.Read(ref _session)) return;
            A11yLog.Info("[EquipChange] 套装变化 " + operation);
            OnAnnounce?.Invoke(text);
        }
        catch (Exception ex)
        {
            A11yLog.Warning("[EquipChange] 处理应答异常: " + ex.GetType().Name);
        }
    }
}
