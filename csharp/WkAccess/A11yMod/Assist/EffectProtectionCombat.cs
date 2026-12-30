using System.Reflection;
using static WkAccess.A11yMod.Assist.EffectProtectionRules;

namespace WkAccess.A11yMod.Assist;

internal sealed partial class EffectProtection
{
    private bool EnemyAction(AActor? owner, AActor? attacker, PlayerEffect effect)
    {
        if (effect == PlayerEffect.Unknown || !Live(_stagger, owner) ||
            attacker is not BGUCharacterCS enemy || enemy.IsDestroyed || enemy.IsActorBeingDestroyed() ||
            ReferenceEquals(enemy, owner) || !ReferenceEquals(enemy.World, owner!.World) ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(enemy) is not { } simple ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_UnitStateData>(enemy) is not { } unit) return false;
        return Prevent(_selected, effect, true, Scripted(simple, unit), BGUFunctionLibraryCS.BGUIsEnemyTeam(owner, enemy));
    }

    private FieldInfo? _victim;

    private static bool BeforeStiff(object __instance, AActor __0, object __1, ref FSkillDamageConfig __4)
    {
        var self = _current;
        if (self?._player == null || !FThreading.IsInGameThread()) return true;
        try
        {
            if (self._victim?.GetValue(__instance) is not BGUCharacterCS target || !ReferenceEquals(target, self._player) ||
                BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(target) is not { } simple) return true;
            var hit = Hit((__1 as Enum)?.ToString(), __4.DmgReason == EDamageReason.Skill,
                simple.HasSimpleState(EBGUSimpleState.Frozen));
            return !self.EnemyAction(target, __0, hit);
        }
        catch (Exception error) { self.Fault(self._stagger, error); return true; }
    }

    private static bool BeforeImmobilize(BUS_BeImmobilizedComp __instance, ImmobilizeConfigInstance __0)
    {
        var self = _current;
        if (self?._player == null || !FThreading.IsInGameThread()) return true;
        try { return !self.EnemyAction(__instance.GetOwner(), __0?.CasterActor, PlayerEffect.EnemyImmobilize); }
        catch (Exception error) { self.Fault(self._stagger, error); return true; }
    }

    private void CheckImmobilize(APawn pawn)
    {
        var state = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(pawn);
        var data = BGU_DataUtil.GetReadOnlyData<BUC_BeImmobilizedData>(pawn);
        if (state == null || data == null) return;
        if (!state.HasSimpleState(EBGUSimpleState.Immobilizing)) return;
        if (!(data.ImmobilizedRemainTime > 0) ||
            !EnemyAction(pawn, data.ConfigInstance?.CasterActor, PlayerEffect.EnemyImmobilize)) return;
        var events = BUS_EventCollectionCS.Get(pawn);
        if (events == null || events.IsDestroyed) return;
        // This removes the state, then lets the game restore animation, FX and movement once.
        events.Evt_RelieveImmobilized.Invoke();
    }

    // DoSphereOverlap runs after the non-forced CheckTargetState. Preserve an existing success,
    // and leave OnEndAnimationSyncPreCheck to branch to the native miss and remove its entry.
    private static bool BeforeDetection(DetectionData __0)
    {
        var self = _current;
        if (self?._player == null || !FThreading.IsInGameThread()) return true;
        try
        {
            // OnPreCheckSuccess classifies all other guest resources as Monster2Monster.
            if (__0 == null || __0.bSuccess || self._form != 10 || !ReferenceEquals(__0.GuestCandidate, self._player) ||
                __0.Host is not BGUCharacterCS host || host.IsDestroyed || host.IsActorBeingDestroyed() ||
                !self.Live(self._stagger, __0.GuestCandidate) || BGUFunctionLibraryCS.BGUIsUnitDead(host) ||
                __0.DetectionConfig == null || __0.DetectionConfig.Count == 0 ||
                BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_UnitStateData>(host) is not { } state ||
                BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SkillInstsData>(host) is not { } skills) return true;
            var action = Grab(!__0.bSuccess, __0.JumpToSectionName != FName.None,
                BGUFunctionLibraryCS.BGUIsUnitInBattle(self._player) && BGUFunctionLibraryCS.BGUIsUnitInBattle(host),
                state.HasState(EBGUUnitState.Attacking) || state.HasState(EBGUUnitState.AttackMoving) ||
                state.HasState(EBGUUnitState.AttackRotation), skills.CurrentCastingSkillID,
                ReferenceEquals(BGUFunctionLibraryCS.BGUGetSkillBaseTargetInfo(host)?.LockTargetActor, self._player),
                __0.AnimationSyncMontage != null && !__0.AnimationSyncMontage.IsDestroyed &&
                ReferenceEquals(__0.AnimationSyncMontage, host.GetCurrentMontage()));
            return !self.EnemyAction(self._player, host, action);
        }
        catch (Exception error) { self.Fault(self._stagger, error); return true; }
    }

    private static bool BeforeBane(BUS_AbnormalStateCompImpl __instance, EAbnormalStateType __0, float __3)
    {
        var self = _current;
        if (self?._player == null || !(__3 > 0) || !FThreading.IsInGameThread()) return true;
        try
        {
            return !Prevent(self._selected, Bane((AilmentKind)__0), self.Live(self._banes, __instance.GetOwner()), false);
        }
        catch (Exception error) { self.Fault(self._banes, error); return true; }
    }

    private static bool BeforeIncrease(BGU_AbnormalStateHandlerBase __instance, float __2) =>
        !(__2 > 0) || BeforeImmediate(__instance);

    private static bool BeforeImmediate(BGU_AbnormalStateHandlerBase __instance)
    {
        var self = _current;
        if (self?._player == null || !FThreading.IsInGameThread()) return true;
        try
        {
            var pawn = self._player;
            if (!self.Live(self._banes, pawn) ||
                BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_AbnormalStateHandlers>(pawn) is not { } handlers) return true;
            for (int id = (int)AilmentKind.Freeze; id <= (int)AilmentKind.Thunder; id++)
                if (ReferenceEquals(handlers.GetAbnormalHanddler((EAbnormalStateType)id), __instance))
                    return !Prevent(self._selected, Bane((AilmentKind)id), true, false);
            return true;
        }
        catch (Exception error) { self.Fault(self._banes, error); return true; }
    }

    private void ClearBanes(APawn pawn)
    {
        var handlers = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_AbnormalStateHandlers>(pawn);
        var state = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_AbnormalStateData>(pawn);
        var attributes = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_AttrContainer>(pawn);
        if (handlers == null || state == null || attributes?.FloatAttrs is not { } values) return;
        for (int id = (int)AilmentKind.Freeze; id <= (int)AilmentKind.Thunder; id++)
        {
            var kind = (AilmentKind)id;
            var type = (EAbnormalStateType)id;
            var handler = handlers.GetAbnormalHanddler(type);
            int index = AilmentReading.Attributes(kind).Current;
            if (handler == null || index >= values.Count) continue;
            if (handler.IsActive())
            {
                if (!Prevent(_selected, Bane(kind), Live(_banes, pawn), false) ||
                    !ReferenceEquals(handlers, BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_AbnormalStateHandlers>(pawn)))
                    return;
                handler.OnClearAbnormal();
            }
        }
    }
}
