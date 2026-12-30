using WkAccess.A11y;
#if !WKA_STABLE
using WkAccess.A11y.UE;
#endif
using WkAccess.A11yMod;

namespace WkAccess.BM.Navigation;

/// <summary>传送请求只携带发起时的扫描锁。实际移动前须通过 ScanTeleport 的二次核实。</summary>
public static partial class NavMenu
{
    static bool _teleportChoice;
    static NavPoint? _teleportPending;

#if !WKA_STABLE
    // Only MainLineChainRecorder uses the old developer data and preload diagnostics.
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

#endif

    static void ExitTeleportConfirm()
    {
        if (CurrentMode != Mode.TeleportConfirm) return;
        _teleportPending = null;
        _teleportChoice = true;
        CurrentMode = Mode.Idle;
    }

    public static void OnTeleportChoiceSet(bool confirm)
    {
        if (CurrentMode != Mode.TeleportConfirm) return;
        _teleportChoice = confirm;
        Speak(confirm ? "确认" : "取消");
        A11yLog.Debug($"[NavMenu] 传送确认选项: {(confirm ? "确认" : "取消")}");
    }

    public static void OnTeleportConfirm()
    {
        if (CurrentMode != Mode.TeleportConfirm) return;
        var pending = _teleportPending;
        bool confirmed = _teleportChoice;
        ExitTeleportConfirm();
        if (!confirmed) { Speak("已取消"); return; }
        if (pending == null || !IsCurrentLockReference(pending))
        {
            Speak("锁定目标已变化，传送已取消");
            return;
        }
        ScanTeleport.Request(pending, execute: true);
    }

    // 手柄双击只操作对应分类的锁定目标，仍保留确认。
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
        RequestLockTeleport(_enemyLock);
    }

    /// <summary>键盘传送到最近一个有效的扫描锁，仍需通过落点安全检查。</summary>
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
        A11yLog.Info($"[NavMenu] {tk} 传送: {t.Name}"
                     + $"（{(ReferenceEquals(t, _enemyLock) ? "怪物锁" : ReferenceEquals(t, _landmarkLock) ? "建筑锁" : "交互物锁")}）");
        RequestLockTeleport(t, instant: true);
    }

    static void RequestLockTeleport(NavPoint? target, bool instant = false)
    {
        if (target == null || SettingsMenu.IsOpen || !ScanTeleport.Request(target, instant) || instant) return;
        _teleportPending = target;
        _teleportChoice = true;
        CurrentMode = Mode.TeleportConfirm;
        A11yLog.Info($"[NavMenu] 锁定点传送确认: {target.Name} ");
        Speak($"是否传送至{target.Name}？十字键左右选确认或取消，按A键确定");
    }

    /// <summary>每次传送各保存一份出发时的锁和菜单。仅在这次传送确认到达后执行。</summary>
    internal static System.Action CaptureTeleportCleanup()
    {
        var landmark = _landmarkLock;
        var enemy = _enemyLock;
        var interact = _interactLock;
        long revision = _menuRevision;
        return () => ClearTeleportTargets(landmark, enemy, interact, revision);
    }

    static void ClearTeleportTargets(NavPoint? landmark, NavPoint? enemy, NavPoint? interact, long revision)
    {
        try
        {
            A11yLog.Info("[NavMenu] 传送完成：解除导航");
            RouteFollower.StopIfOwner(landmark);
            RouteFollower.StopIfOwner(enemy);
            RouteFollower.StopIfOwner(interact);
            UnlockSlot(landmark);
            UnlockSlot(enemy);
            UnlockSlot(interact);
            if (_menuRevision != revision) return;
            _teleportPending = null;
            _teleportChoice = true;
            CurrentMode = Mode.Idle;
            ExitMenuState();
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[NavMenu] 传送完成清理异常: {ex.Message}");
        }
    }
}
