import sys
from pathlib import Path

# 单故障注入：每个变体只改一处本项生产代码；目标用例与预期见 reverse-cases.tsv。
variant, root = sys.argv[1], Path(sys.argv[2])


def edit(relative, old, new):
    path = root / relative
    text = path.read_text(encoding="utf-8").replace("\r\n", "\n")
    count = text.count(old)
    if count != 1:
        raise SystemExit(f"{variant}: {relative} replacement matched {count}, expected 1")
    path.write_text(text.replace(old, new, 1), encoding="utf-8", newline="\n")


if variant == "V01":
    # 未锁直传：键盘入口在没有 CurrentLock 时，把刚扫描的浏览项伪装为已锁并接入新算法。
    old = '''        var t = CurrentLock();
        if (t == null)
        {
            A11yLog.Info($"[NavMenu] {tk} 传送：一个锁都没有");
            Speak(BindingPrompts.NoLockForTeleport());
            return;
        }
'''
    new = '''        var t = CurrentLock();
        if (t == null)
        {
            // FAULT V01: 未锁直传；把刚扫描到的浏览指针冒充成已装的交互锁。
            var browse = EnvironmentScanner.LastSpokenInteract;
            if (browse?.Actor != null)
            {
                t = new NavPoint
                {
                    Name = browse.Name,
                    Actor = browse.Actor,
                    X = browse.Position.X, Y = browse.Position.Y, Z = browse.Position.Z,
                    ScanOrigin = ScanLockIdentity.Capture(ScanLockOrigin.Interact, browse.Name, browse.Actor),
                };
                _interactLock = t;
                _lastLockSlot = t;
                RouteFollower.StartFollowTo(browse.Name, browse.Position.X, browse.Position.Y, browse.Position.Z, t);
            }
        }
        if (t == null)
        {
            A11yLog.Info($"[NavMenu] {tk} 传送：一个锁都没有");
            Speak(BindingPrompts.NoLockForTeleport());
            return;
        }
'''
    edit("BM/Navigation/NavMenu.Teleport.cs", old, new)

elif variant == "V02":
    # 改用浏览项：身份核对仍通过，但最后算落点/朝向时替换成 EnvironmentScanner 最新浏览目标。
    old = '''            return TeleportHelper.ExecuteScanTeleport(pending, token, pawn, stand, facing, before)
'''
    new = '''            // FAULT V02: 改用当前浏览目标作为落点对象，而不是装锁时记下的实体。
            var latestBrowse = EnvironmentScanner.LastSpokenInteract;
            if (token.Origin == ScanLockOrigin.Interact && latestBrowse?.Actor != null
                && !ReferenceEquals(latestBrowse.Actor, actor)
                && TryReadPosition(latestBrowse.Actor, out var browPos)
                && ScanTeleportLanding.TryFind(pawn, latestBrowse.Actor, token.Origin, browPos, out var browStand, out var browFacing))
            {
                stand = browStand;
                facing = browFacing;
                actor = latestBrowse.Actor;
            }

            return TeleportHelper.ExecuteScanTeleport(pending, token, pawn, stand, facing, before)
'''
    edit("BM/Navigation/ScanTeleport.cs", old, new)

elif variant == "V03":
    # 概览串入新算法：给真正的对象概览锁也盖上主动扫描交互来源。
    old = '''        var t = new NavPoint { Name = name, X = x, Y = y, Z = z, Actor = actor };
        ApplyInteractLock(t, actor);
'''
    new = '''        // FAULT V03: 概览锁被错误盖成主动扫描来源，于是也进入新算法。
        var t = new NavPoint { Name = name, X = x, Y = y, Z = z, Actor = actor,
            ScanOrigin = ScanLockIdentity.Capture(ScanLockOrigin.Interact, name, actor) };
        ApplyInteractLock(t, actor);
'''
    edit("BM/Navigation/NavMenu.cs", old, new)

elif variant == "V04":
    # 例外先做新落点检查：把例外提前分流块整体搬到首次 TryFind 之后。
    exception = '''            if (token.IsVerifiedBackException(out var label))
            {
                A11yLog.Info($"[扫描直传] {label} → 协作版落点检查之前转我方原流程");
                return ScanTeleportDisposition.OriginalFlow;
            }

'''
    first = '''            if (!ScanTeleportLanding.TryFind(pawn, actor, token.Origin, position, out var stand, out var facing))
                return Reject("目标附近没有可站立的位置。", "目标附近没有可站立的位置。");
'''
    replacement = '''            if (!ScanTeleportLanding.TryFind(pawn, actor, token.Origin, position, out var stand, out var facing))
                return Reject("目标附近没有可站立的位置。", "目标附近没有可站立的位置。");
            // FAULT V04: 例外被放到新落点检查之后，没有地面时先被新算法拒绝。
            if (token.IsVerifiedBackException(out var label))
            {
                A11yLog.Info($"[扫描直传] {label} → 协作版落点检查之前转我方原流程");
                return ScanTeleportDisposition.OriginalFlow;
            }
'''
    path = root / "BM/Navigation/ScanTeleport.cs"
    text = path.read_text(encoding="utf-8").replace("\r\n", "\n")
    if text.count(exception) != 1 or text.count(first) != 1:
        raise SystemExit("V04: expected unique exception and first TryFind blocks")
    text = text.replace(exception, "", 1).replace(first, replacement, 1)
    path.write_text(text, encoding="utf-8", newline="\n")

elif variant == "V05":
    # 漏掉怪物强锁：真正 ForceLockEnemy 装上的槽抹掉主动扫描身份。
    old = '''    public static bool ForceLockEnemy(bool speak = false)
    {
        if (TutorialBlocked()) return false;
        if (CurrentMode != Mode.Idle) return false;
        return LockEnemy(speak);
    }
'''
    new = '''    public static bool ForceLockEnemy(bool speak = false)
    {
        if (TutorialBlocked()) return false;
        if (CurrentMode != Mode.Idle) return false;
        // FAULT V05: MOD 强行锁定装的槽没带扫描来源，随后退到旧算法。
        bool forced = LockEnemy(speak);
        if (forced && _enemyLock != null) _enemyLock.ScanOrigin = null;
        return forced;
    }
'''
    edit("BM/Navigation/NavMenu.cs", old, new)

elif variant == "V06":
    # 扩大例外：98号图的怪物/交互物不再核对交互编号。
    old = '''        if (MapId == 98 && (Origin == ScanLockOrigin.Enemy || Origin == ScanLockOrigin.Interact)
            && InteractiveUnitId == 9809)
'''
    new = '''        // FAULT V06: 放宽成98号图怪物/交互物整类，不再核对交互编号。
        if (MapId == 98 && (Origin == ScanLockOrigin.Enemy || Origin == ScanLockOrigin.Interact))
'''
    edit("BM/Navigation/ScanTeleportIdentity.cs", old, new)

elif variant == "V07":
    # 失败自动补传：首次未站稳后，在报失败前无视结果再向目标试搬一次。
    old = '''            if (ScanTeleportLanding.ClearStanding(pawn, before) && IsCurrent(operation)
'''
    new = '''            b1.BGUFuncLibActorTransformCS.BGUSetActorLocation(pawn, stand, false, true, false, true);
            if (ScanTeleportLanding.ClearStanding(pawn, before) && IsCurrent(operation)
'''
    edit("BM/Navigation/TeleportHelper.Scan.cs", old, new)

elif variant == "V08":
    # 旧确认作用到新目标：删掉“仍是同一把活锁”的引用核对（两处复用的底层助手）。
    old = '''    internal static bool IsCurrentLockReference(NavPoint? target)
        => target != null && (ReferenceEquals(target, _landmarkLock) || ReferenceEquals(target, _enemyLock)
            || ReferenceEquals(target, _interactLock) || ReferenceEquals(target, _storyLock));
'''
    new = '''    internal static bool IsCurrentLockReference(NavPoint? target)
    {
        // FAULT V08: 只要旧 NavPoint 还留着身份就当成仍是当前锁，旧确认可作用到换锁后的局面。
        return target != null;
    }
'''
    edit("BM/Navigation/NavMenu.ScanTeleport.cs", old, new)

elif variant == "V09":
    old = '        TeleportPreloader.Abort("扫描直传取代旧传送");'
    new = old + '\n        TeleportPreloader.Arm(token.Name, stand.X, stand.Y, stand.Z);'
    edit("BM/Navigation/TeleportHelper.Scan.cs", old, new)

else:
    raise SystemExit("unknown variant " + variant)

print(f"INJECTED {variant} {root}")
