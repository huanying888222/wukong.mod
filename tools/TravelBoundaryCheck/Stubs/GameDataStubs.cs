using WkAccess.TravelBoundaryCheck;

namespace BtlShare
{
    public enum EBGUBloodBarType
    {
        None,
        BossBar,
        EnemyBar,
        EliteBar,
        PlayerBar,
    }

    public enum EInteractType
    {
        None,
        RebirthPoint,
        Collection,
        StandardObj,
        StrangeBox,
        Other,
    }

    public enum EBGUInteractUnitState
    {
        None,
        Active,
        Inactive,
        AfterInactive,
    }

    public enum EDeadReason
    {
        Dead,
        OnlyDestroyUnit,
    }
}

namespace b1
{
    public enum ELockTargetWayType
    {
        None,
        Manual,
        Auto,
        Skill,
    }

    public sealed class BUC_UnitBarInfoData
    {
        public bool IsDead;
        public float BloodBarPercent;
        public BtlShare.EBGUBloodBarType BarType = BtlShare.EBGUBloodBarType.None;
    }

    public sealed class BUC_InteractCommDesc
    {
        public BtlShare.EInteractType InteractType;
    }

    public sealed class BUC_InteractData
    {
        public int InteractiveUnitID;
        public int InteractCounter;
        public BtlShare.EBGUInteractUnitState InteractUnitStatePersistent;
        public BUC_InteractCommDesc? InteractiveUnitCommDesc;
        public event Action<BtlShare.EBGUInteractUnitState, BtlShare.EBGUInteractUnitState>? OnInteractUnitStatePersistentChg;

        public void RaisePersistentStateChanged(BtlShare.EBGUInteractUnitState oldValue, BtlShare.EBGUInteractUnitState newValue)
        {
            InteractUnitStatePersistent = newValue;
            OnInteractUnitStatePersistentChg?.Invoke(oldValue, newValue);
        }
    }

    public static class BGU_DataUtil
    {
        public static T? GetReadOnlyData<T>(AActor? actor) where T : class
        {
            if (actor is FakeActor fa)
            {
                if (typeof(T) == typeof(BUC_UnitBarInfoData)) return fa.UnitBar as T;
                if (typeof(T) == typeof(BUC_InteractData)) return fa.Interact as T;
            }
            return null;
        }
    }

    public sealed class BGU_TargetInfo
    {
        public AActor? LockTargetActor;
        public ELockTargetWayType LockTargetWayType;
    }

    public enum EBGUUnitState { JumpMoving }
    public static class BGUFunctionLibraryCS
    {
        public static bool BGUHasUnitState(APawn pawn, EBGUUnitState state) => false;
        public static AActor? GetUnitLockTargetActor(APawn pawn) => NavTestState.NativeLockActor;

        public static BGU_TargetInfo? BGUGetTargetInfo(AActor pawn)
        {
            if (NavTestState.NativeLockActor == null) return null;
            return new BGU_TargetInfo
            {
                LockTargetActor = NavTestState.NativeLockActor,
                LockTargetWayType = NavTestState.NativeLockWay,
            };
        }
    }

    public sealed class BUS_GSEventCollection
    {
        public event b1.EventDelDefine.Del_UnitDead? Evt_UnitDead;
        public event b1.EventDelDefine.Del_Void_Actor? Evt_TriggerFinishInteract;
        public event b1.EventDelDefine.Del_EnterInteractActiveArea? Evt_LeaveActiveArea;

        public void RaiseUnitDead(AActor? attacker, BtlShare.EDeadReason reason, int dmgId = 0, bool stiff = false,
            float am = 0, int req = 0, bool isDot = false, bool abnormal = false)
            => Evt_UnitDead?.Invoke(attacker, reason, dmgId, stiff, am, req, isDot, abnormal);

        public void RaiseTriggerFinishInteract(AActor player) => Evt_TriggerFinishInteract?.Invoke(player);

        public void RaiseLeaveActiveArea(AActor unit, BtlShare.EInteractType type)
            => Evt_LeaveActiveArea?.Invoke(unit, type);
    }

    public static class BUS_EventCollectionCS
    {
        public static BUS_GSEventCollection Get(AActor actor) => NavTestState.GetBusRaw(actor);
    }

    public sealed class BPS_GSEventCollection
    {
        public event b1.EventDelDefine.Del_Param_APawn? Evt_BPS_OnControlledPawnChange;
        public void RaiseControlledPawnChanged(APawn pawn)
            => Evt_BPS_OnControlledPawnChange?.Invoke(pawn);
    }

    public static class BPS_EventCollectionCS
    {
        public static BPS_GSEventCollection? GetLocal(UWorld? world)
            => world == null ? null : NavTestState.BpsCollection;
    }
}

namespace b1.EventDelDefine
{
    public delegate void Del_UnitDead(AActor? attacker, BtlShare.EDeadReason reason, int dmgId, bool stiff,
        float am, int req, bool isDot, bool abnormal);

    public delegate void Del_Void_Actor(AActor actor);

    public delegate void Del_EnterInteractActiveArea(AActor unit, BtlShare.EInteractType type);

    public delegate void Del_Param_APawn(APawn pawn);
}

namespace WkAccess.BM
{
    public static class InteractMonitor
    {
        public static void ForceReannounce()
        {
            NavTestState.ForceReannounceCount++;
            NavTestState.RecordTeleport(new TeleportBoundaryCall { Kind = "ForceReannounce" });
        }
    }
}
