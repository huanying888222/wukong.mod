namespace WkAccess.A11yMod.Assist;

// Map only the verified native branches. A new status, immunity or sync variant is left alone.
internal static class EffectProtectionRules
{
    public const string Stagger = "battle.preventStagger";
    public const string Banes = "battle.preventBanes";
    public const string Terrain = "battle.preventTerrainSlow";

    public static PlayerEffect Bane(AilmentKind kind) => kind switch
    {
        AilmentKind.Freeze => PlayerEffect.Freeze,
        AilmentKind.Burn => PlayerEffect.Burn,
        AilmentKind.Poison => PlayerEffect.Poison,
        AilmentKind.Thunder => PlayerEffect.Thunder,
        _ => PlayerEffect.Unknown
    };

    public static PlayerEffect Movement(string getter) => getter switch
    {
        "get_bImmuneHardMovingWindy" => PlayerEffect.Wind,
        "get_bImmuneHardMovingMuddy" => PlayerEffect.Mud,
        "get_bImmuneHardMovingSpiderSilky" => PlayerEffect.SpiderSilk,
        _ => PlayerEffect.Unknown
    };

    // SolveNormalStiff also has a fight-back path. Damage settlement is a different call.
    public static PlayerEffect Hit(string? attackEvent, bool skillDamage, bool frozen) =>
        attackEvent == "NormalStiff" && skillDamage && !frozen ? PlayerEffect.Stagger : PlayerEffect.Unknown;

    // Only the non-forced detection list has the native miss branch. No cancellation of a
    // successful detection, a cinematic or a target whose skill/montage no longer matches.
    public static PlayerEffect Grab(bool pending, bool hasMissBranch, bool inCombat, bool attacking,
        int skillId, bool sameTarget, bool sameMontage) =>
        pending && hasMissBranch && inCombat && attacking && skillId > 0 && sameTarget && sameMontage
            ? PlayerEffect.EnemyGrabPreCheck : PlayerEffect.Unknown;

    public static bool Prevent(ProtectionOptions selected, PlayerEffect effect, bool local,
        bool scripted, bool enemy = false)
    {
        if (!enemy && effect is PlayerEffect.Stagger or PlayerEffect.Knockdown or PlayerEffect.Launch or
            PlayerEffect.Knockback or PlayerEffect.EnemyImmobilize or PlayerEffect.EnemyGrabPreCheck) return false;
        return selected.Prevent(effect, local, scripted);
    }
}
