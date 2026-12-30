using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod;
using WkAccess.BM.Navigation;

namespace WkAccess.BM.Battle;

public static class BattleStatusReader
{
    public const double InteractGuardRadiusM = 5.0;
    static readonly AilmentStatus Ailments = new();

    internal static int? Focus(APawn pawn)
    {
        if (pawn.PlayerState is not { IsDestroyed: false } state ||
            BGU_DataUtil.GetReadOnlyData<BPC_TransData>(state)?.GetIsTrans() != false) return null;
        var data = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_PotentialEnergyData>(pawn);
        if (data?.LevelMap?.ContainsKey(0) != true) return null;
        int level = data.GetCurPELevel(pawn);
        return level >= 0 ? level : null;
    }

    internal static string Read(PlayerStatusGroup group)
    {
        if (WkUtils.GetControlledPawn() is not { IsDestroyed: false } pawn ||
            BGU_DataUtil.GetReadOnlyData<BUC_AttrContainer>(pawn)?.FloatAttrs is not { } attrs) return "";
        float? Value(int i) => attrs.Count > i ? attrs[i] : null;
        return group switch
        {
            PlayerStatusGroup.Main => PlayerSummary.Compose(group, Value, Focus(pawn),
                Ailments.ActiveNames(pawn), CombatFeedbackSession.ChallengeRemaining()),
            PlayerStatusGroup.Equipment => PlayerSummary.Compose(group, Value,
                vessel: BGU_DataUtil.GetReadOnlyData<BUC_EquipFaBaoData>(pawn)?.GetEquippedFaBaoID() > 0,
                spirit: GSG.GamePlayer?.RoleData?.RoleCs?.Actor?.Wear?.WearSoulSkill is { Uid: > 0, SoulSkillId: > 0 }),
            _ => PlayerSummary.Compose(group, Value)
        };
    }

    public static bool HasInteractableNearby()
    {
        try
        {
            var playerPos = WkUtils.GetControlledPawn()?.GetActorLocation();
            if (playerPos == null) return false;
            foreach (var (actor, _) in InteractTracker.GetInteractables())
            {
                try
                {
                    if (actor == null || actor.IsDestroyed) continue;
                    var pos = actor.GetActorLocation();
                    double dx = pos.X - playerPos.Value.X;
                    double dy = pos.Y - playerPos.Value.Y;
                    double dz = pos.Z - playerPos.Value.Z;
                    if (System.Math.Sqrt(dx * dx + dy * dy + dz * dz) / 100.0 <= InteractGuardRadiusM)
                        return true;
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[BattleStatusReader] 交互守卫查询异常: {ex.Message}");
        }
        return false;
    }
}
