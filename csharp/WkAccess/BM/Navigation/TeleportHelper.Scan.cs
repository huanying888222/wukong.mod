using System.Threading.Tasks;
using WkAccess.A11y;
using WkAccess.A11y.UE;

namespace WkAccess.BM.Navigation;

// AD659 第61项：主动扫描直传的执行段与旧 TeleportHelper 共用同一操作编号、预载器、
/// 到达收尾/失败保留导航和转向出口。几何与有限重算由 ScanTeleport 在发出前完成；
/// 这里只允许一次主动移动（失败时唯一允许的是回到出发前原位），不再追目标补踢。
public static partial class TeleportHelper
{
    sealed class ScanRun
    {
        internal readonly Session Session;
        internal readonly Func<bool, string?> Validate;
        internal readonly AActor Pawn;
        internal readonly FVector Before;
        internal ScanRun(Session session, Func<bool, string?> validate, AActor pawn, FVector before)
        {
            Session = session;
            Validate = validate;
            Pawn = pawn;
            Before = before;
        }
    }

    sealed class ScanGate
    {
        internal bool Stale;
        internal bool Invalid;
        internal string Reason = "";
    }

    sealed class ScanMove
    {
        internal bool Stale;
        internal bool Invalid;
        internal string Reason = "";
        internal bool PawnMissing;
        internal bool Exception;
        internal string Detail = "";
        internal bool Called;
        internal bool PositionRead;
        internal bool Arrived;
        internal bool RolledBack;
        internal FVector Position;
    }

    sealed class ScanFinal
    {
        internal bool Stale;
        internal bool Invalid;
        internal bool Unconfirmed;
        internal string Reason = "";
        internal bool Arrived;
        internal FVector Position;
        internal ArrivalCheck Check = new();
    }

    /// <summary>进入已锁扫描目标的协作版执行段。返回 false=启动前已拒绝/异常，绝无旧算法兜底。</summary>
    internal static bool StartScanTeleport(string name, FVector stand, FVector facing, FVector target,
        FVector before, AActor pawn, bool preloadRequested, Func<bool, string?> validate)
    {
        long operation;
        lock (_gate)
        {
            if (!_alive) return false;
            operation = ++_operation;
        }
        var s = new Session
        {
            Operation = operation,
            Name = name,
            TargetX = stand.X, TargetY = stand.Y, TargetZ = stand.Z,
            LandX = stand.X, LandY = stand.Y, LandZ = stand.Z,
            OffsetCm = 0f,
            InteractTarget = null,
            MonsterTeleport = !preloadRequested,
            LiveTarget = pawn is ACharacter,
            AnchorLanding = false,
            HaveBefore = true,
            BeforeX = before.X, BeforeY = before.Y,
            ExpectedX = stand.X, ExpectedY = stand.Y, ExpectedZ = stand.Z,
            BaseLandX = stand.X, BaseLandY = stand.Y, BaseLandZ = stand.Z,
            ScanFacing = facing,
        };
        var run = new ScanRun(s, validate, pawn, before);
        try
        {
            A11yLog.Info($"[扫描直传] 操作#{operation} 开始：{name} 落点=({stand.X:F0},{stand.Y:F0},{stand.Z:F0}) "
                + $"朝向点=({facing.X:F0},{facing.Y:F0},{facing.Z:F0}) 预载={(preloadRequested ? "要" : "不要")}");
            Task? preload = null;
            if (preloadRequested)
            {
                try { preload = TeleportPreloader.Arm(name, target.X, target.Y, target.Z); }
                catch (Exception ex) { A11yLog.Warning($"[扫描直传] 操作#{operation} 预载放源异常：{ex.Message}"); }
                s.Preloaded = preload != null;
                if (!s.Preloaded) Speak($"正在前往{name}");
            }
            _ = Task.Run(() => RunScanAsync(run, preload, preloadRequested ? PreDelayMs : 0,
                preloadRequested ? PostDelayMs : MonsterArriveDelayMs));
            return true;
        }
        catch (Exception ex)
        {
            A11yLog.Error($"[扫描直传] 操作#{operation} 启动异常：{ex.GetType().Name}: {ex.Message}");
            CompleteFailure(s, TeleportResult.Failed, "扫描直传启动异常");
            return false;
        }
    }

    static async Task RunScanAsync(ScanRun run, Task? preload, int preDelayMs, int arrivalDelayMs)
    {
        var s = run.Session;
        try
        {
            if (preload != null) await preload.ConfigureAwait(false);
            if (!CheckCurrent(s.Operation, "等待扫描预载后")) return;
            if (preDelayMs > 0)
            {
                await Task.Delay(preDelayMs).ConfigureAwait(false);
                if (!CheckCurrent(s.Operation, "扫描直传等待后")) return;
            }

            var beforeMove = CheckScanGate(run);
            if (beforeMove.Stale) return;
            if (beforeMove.Invalid)
            {
                RejectScan(s, "移动前身份失效：" + beforeMove.Reason, beforeMove.Reason);
                return;
            }

            var move = DoScanMove(run);
            if (move.Stale) return;
            if (move.Invalid)
            {
                RejectScan(s, "移动前身份失效：" + move.Reason, move.Reason);
                return;
            }
            if (move.PawnMissing)
            {
                CompleteFailure(s, TeleportResult.Failed, "移动前角色不存在或已销毁");
                return;
            }
            if (move.Exception)
            {
                CompleteFailure(s, TeleportResult.Failed, "移动接口异常：" + move.Detail);
                return;
            }
            if (!move.Called)
            {
                CompleteFailure(s, TeleportResult.Failed, "移动接口未调用");
                return;
            }
            if (!move.PositionRead)
            {
                CompleteFailure(s, TeleportResult.Unconfirmed, "移动后读取位置失败");
                return;
            }
            if (!move.Arrived)
            {
                CompleteFailure(s, TeleportResult.Failed,
                    $"移动后未站稳（已回原位={move.RolledBack}）");
                return;
            }

            if (arrivalDelayMs > 0)
            {
                await Task.Delay(arrivalDelayMs).ConfigureAwait(false);
                if (!CheckCurrent(s.Operation, "扫描直传最终核验前")) return;
            }
            var final = VerifyScanFinal(run);
            if (final.Stale) return;
            if (final.Invalid)
            {
                RejectScan(s, "最终核验身份失效：" + final.Reason, final.Reason);
                return;
            }
            if (final.Unconfirmed)
            {
                CompleteFailure(s, TeleportResult.Unconfirmed, final.Reason);
                return;
            }
            if (!final.Arrived)
            {
                CompleteFailure(s, TeleportResult.Failed,
                    $"最终位置未通过扫描落点站立核验（水平 {final.Check.HorizontalM:F2} 米，高差 {final.Check.VerticalM:F2} 米）");
                return;
            }
            CompleteConfirmed(s, final.Position, final.Check);
        }
        catch (Exception ex)
        {
            if (!s.Decided)
            {
                A11yLog.Error($"[扫描直传] 操作#{s.Operation} 任务异常：{ex.GetType().Name}: {ex.Message}");
                CompleteFailure(s, TeleportResult.Unconfirmed, "扫描直传任务异常");
            }
        }
    }

    static ScanGate CheckScanGate(ScanRun run)
    {
        var gate = new ScanGate();
        try
        {
            FThreading.RunOnGameThread(() =>
            {
                lock (_gate)
                {
                    if (!IsCurrent(run.Session.Operation)) { gate.Stale = true; return; }
                    string? reason = null;
                    try { reason = run.Validate(true); }
                    catch (Exception ex) { reason = "身份复核异常：" + ex.GetType().Name; }
                    if (!string.IsNullOrEmpty(reason))
                    {
                        gate.Invalid = true;
                        gate.Reason = reason!;
                    }
                }
            });
        }
        catch (Exception ex)
        {
            gate.Invalid = true;
            gate.Reason = "身份复核无法执行：" + ex.GetType().Name;
        }
        return gate;
    }

    static bool ScanStandingArrived(FVector actual, FVector stand)
    {
        if (!ScanLandingGeometry.Finite(actual)) return false;
        double dx = actual.X - stand.X, dy = actual.Y - stand.Y;
        return Math.Sqrt(dx * dx + dy * dy) <= 30 && Math.Abs(actual.Z - stand.Z) <= 35;
    }

    static ScanMove DoScanMove(ScanRun run)
    {
        var s = run.Session;
        var r = new ScanMove();
        try
        {
            FThreading.RunOnGameThread(() =>
            {
                lock (_gate)
                {
                    if (!IsCurrent(s.Operation)) { r.Stale = true; return; }
                    string? reason = null;
                    try { reason = run.Validate(true); }
                    catch (Exception ex) { reason = "身份复核异常：" + ex.GetType().Name; }
                    if (!string.IsNullOrEmpty(reason)) { r.Invalid = true; r.Reason = reason!; return; }
                    var p = WkUtils.GetControlledPawn();
                    if (p == null || p.IsDestroyed) { r.PawnMissing = true; return; }
                    try
                    {
                        b1.BGUFuncLibActorTransformCS.BGUSetActorLocation(p, new FVector((float)s.ExpectedX, (float)s.ExpectedY, (float)s.ExpectedZ), false, true, false, true);
                        r.Called = true;
                    }
                    catch (Exception ex)
                    {
                        r.Exception = true;
                        r.Detail = ex.Message;
                        return;
                    }
                    try
                    {
                        r.Position = p.GetActorLocation();
                        r.PositionRead = true;
                    }
                    catch (Exception ex) { r.Detail = "移动后读取失败：" + ex.Message; }
                    bool arrived = r.PositionRead && ScanStandingArrived(r.Position, new FVector((float)s.ExpectedX, (float)s.ExpectedY, (float)s.ExpectedZ));
                    bool clear = arrived && ScanTeleportLanding.ClearStanding(p, r.Position);
                    r.Arrived = arrived && clear;
                    A11yLog.Info($"[扫描直传] 操作#{s.Operation} 瞬移#1 目标=({s.ExpectedX:F0},{s.ExpectedY:F0},{s.ExpectedZ:F0})"
                        + (r.PositionRead ? $" 实际=({r.Position.X:F1},{r.Position.Y:F1},{r.Position.Z:F1})" : " 实际=未读到")
                        + $" 到达={arrived} 站立核验={clear}");
                    if (!r.Arrived)
                    {
                        // 协作版只在第一次移动未站稳时尝试回到原位；不是向目标旧落点再传一次。
                        try
                        {
                            if (ScanTeleportLanding.ClearStanding(p, run.Before))
                            {
                                try
                                {
                                    b1.BGUFuncLibActorTransformCS.BGUSetActorLocation(p, run.Before, false, true, false, true);
                                    r.RolledBack = true;
                                    A11yLog.Warning($"[扫描直传] 操作#{s.Operation} 落点未站稳，已回到原位");
                                }
                                catch (Exception ex)
                                {
                                    A11yLog.Warning($"[扫描直传] 操作#{s.Operation} 回原位失败：{ex.Message}");
                                }
                            }
                        }
                        catch (Exception ex) { A11yLog.Warning($"[扫描直传] 操作#{s.Operation} 原位站立核验异常：{ex.Message}"); }
                    }
                }
            });
        }
        catch (Exception ex)
        {
            r.Exception = true;
            r.Detail = ex.Message;
        }
        return r;
    }

    static ScanFinal VerifyScanFinal(ScanRun run)
    {
        var s = run.Session;
        var r = new ScanFinal();
        try
        {
            FThreading.RunOnGameThread(() =>
            {
                lock (_gate)
                {
                    if (!IsCurrent(s.Operation)) { r.Stale = true; return; }
                    string? reason = null;
                    try { reason = run.Validate(false); }
                    catch (Exception ex) { reason = "身份复核异常：" + ex.GetType().Name; }
                    if (!string.IsNullOrEmpty(reason)) { r.Invalid = true; r.Reason = reason!; return; }
                    var p = WkUtils.GetControlledPawn();
                    if (p == null || p.IsDestroyed) { r.Unconfirmed = true; r.Reason = "最终核验时角色不存在或已销毁"; return; }
                    try { r.Position = p.GetActorLocation(); }
                    catch (Exception ex)
                    {
                        r.Unconfirmed = true;
                        r.Reason = "最终读取角色位置异常：" + ex.Message;
                        return;
                    }
                    double dx = r.Position.X - s.ExpectedX, dy = r.Position.Y - s.ExpectedY;
                    double movedX = r.Position.X - s.BeforeX, movedY = r.Position.Y - s.BeforeY;
                    r.Check.HorizontalM = Math.Sqrt(dx * dx + dy * dy) / 100.0;
                    r.Check.VerticalM = (r.Position.Z - s.ExpectedZ) / 100.0;
                    r.Check.MovedM = Math.Sqrt(movedX * movedX + movedY * movedY) / 100.0;
                    r.Check.Falling = false;
                    bool arrived = ScanStandingArrived(r.Position, new FVector((float)s.ExpectedX, (float)s.ExpectedY, (float)s.ExpectedZ));
                    bool clear = arrived && ScanTeleportLanding.ClearStanding(p, r.Position);
                    r.Arrived = arrived && clear;
                }
            });
        }
        catch (Exception ex)
        {
            r.Unconfirmed = true;
            r.Reason = "最终核验无法在游戏线程执行：" + ex.GetType().Name;
        }
        return r;
    }

    /// <summary>身份/来源/目标在等待中失效：本操作不再移动、不清理导航；若仍是最新操作则报明原因并释放预载。</summary>
    static void RejectScan(Session s, string logReason, string speech)
    {
        bool release = false;
        lock (_gate)
        {
            if (s.Decided || !IsCurrent(s.Operation)) return;
            s.Decided = true;
            release = s.Preloaded;
        }
        A11yLog.Warning($"[扫描直传] 操作#{s.Operation} 已取消：{logReason}");
        if (!string.IsNullOrEmpty(speech))
        {
            try { Speak(speech); } catch (Exception ex) { A11yLog.Warning($"[扫描直传] 取消播报异常：{ex.Message}"); }
        }
        if (release)
        {
            try { TeleportPreloader.ReleaseAfterArrival(); }
            catch (Exception ex) { A11yLog.Warning($"[扫描直传] 释放预载异常：{ex.Message}"); }
        }
    }
}
