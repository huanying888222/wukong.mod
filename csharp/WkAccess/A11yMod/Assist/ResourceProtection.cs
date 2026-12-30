namespace WkAccess.A11yMod.Assist;

[Flags]
internal enum ResourceLock
{
    None = 0,
    Health = 1,
    Mana = 2,
    Stamina = 4,
    Might = 8,
    Focus = 16,
    VesselEnergy = 32,
    SpiritEnergy = 64,
    GourdUses = 128,
    BattleMedicine = 256
}

// Only select CurrentPlayer after checking the live actor, form and required equipment.
internal enum ResourceAccess { Unknown, OtherActor, Unavailable, CurrentPlayer }

internal enum ResourceChange
{
    Unknown, Enabled, LimitChanged, SkillCost, Drain, Hit, DamageOverTime,
    OrdinaryLanding, FallTimeout, DeathZone, Scripted, EndTransformation, DrinkGourd,
    BattleMedicineUse, OtherInventory
}

/// <summary>Evaluate before a value is committed. Never grants permission to use a skill or item.</summary>
internal readonly struct ResourceProtection
{
    private readonly ResourceLock _enabled;

    public ResourceProtection(ResourceLock enabled) => _enabled = enabled;

    // Supply the current limit after each form or equipment change. No previous limit is cached.
    public float GaugeValue(ResourceLock resource, ResourceAccess access, ResourceChange change,
        float proposedValue, float? limit)
    {
        if (access != ResourceAccess.CurrentPlayer || (_enabled & resource) == 0 ||
            !(limit is float maximum && maximum > 0 && maximum < float.PositiveInfinity) ||
            float.IsNaN(proposedValue) || float.IsInfinity(proposedValue))
            return proposedValue;

        // FallDmg is shared by ordinary landing and the fall timer. Only a verified landing qualifies.
        bool fill = change is ResourceChange.Enabled or ResourceChange.LimitChanged;
        bool protect = resource switch
        {
            ResourceLock.Health => fill || change is ResourceChange.Hit or ResourceChange.DamageOverTime
                or ResourceChange.OrdinaryLanding or ResourceChange.SkillCost,
            ResourceLock.Mana or ResourceLock.Stamina => fill ||
                change is ResourceChange.SkillCost or ResourceChange.Drain or ResourceChange.Hit or ResourceChange.DamageOverTime,
            ResourceLock.Might or ResourceLock.Focus => fill ||
                change is ResourceChange.SkillCost or ResourceChange.Drain,
            ResourceLock.VesselEnergy or ResourceLock.SpiritEnergy => fill || change == ResourceChange.SkillCost,
            ResourceLock.GourdUses => fill || change == ResourceChange.DrinkGourd,
            _ => false
        };
        return protect ? maximum : proposedValue;
    }

    // BattleMedicineUse requires a matched action, held item and single cost detail.
    // Only change the debit. The original effect, cooldown and challenge callbacks still run.
    public int ItemDebit(ResourceAccess access, ResourceChange change, bool useAllowed,
        int stock, int requested) =>
        (_enabled & ResourceLock.BattleMedicine) != 0 && access == ResourceAccess.CurrentPlayer &&
        change == ResourceChange.BattleMedicineUse && useAllowed && stock > 0 && requested == 1
            ? 0 : requested;
}
