namespace WkAccess.A11yMod.Assist;

// A form or equipment change can arrive between the frame sample and a cost callback.
// Focus also has a normal limit separate from the maximum used by charged attacks.
internal readonly struct GaugeBaseline
{
    private readonly int _form, _source;
    private readonly float _maximum;
    public float Limit { get; }
    public bool Valid => _form > 0 && _source > 0 && Limit > 0 &&
        Limit <= _maximum && _maximum < float.PositiveInfinity;

    public GaugeBaseline(int form, int source, float maximum, float limit) =>
        (_form, _source, _maximum, Limit) = (form, source, maximum, limit);

    public bool Matches(GaugeBaseline other) => Valid && _form == other._form && _source == other._source &&
        _maximum == other._maximum && Limit == other.Limit;
}

// ID pairs verified against 21393610. Skill affordability and completion are separate native checks.
internal readonly struct GuardedGauge
{
    public ResourceLock Lock { get; }
    public string Key { get; }
    public string Handler { get; }
    public int Current { get; }
    public int Maximum { get; }
    private GuardedGauge(ResourceLock flag, string key, string handler, int current, int maximum)
        => (Lock, Key, Handler, Current, Maximum) = (flag, key, handler, current, maximum);

    public static readonly IReadOnlyList<GuardedGauge> All = Array.AsReadOnly(new[]
    {
        new GuardedGauge(ResourceLock.Health, "battle.lockHealth", "BUACHPCost", 151, 1),
        new GuardedGauge(ResourceLock.Mana, "battle.lockMana", "BUACMPCost", 152, 2),
        new GuardedGauge(ResourceLock.Stamina, "battle.lockStamina", "BUACStaminaCost", 158, 8),
        new GuardedGauge(ResourceLock.Might, "battle.lockMight", "BUATransEnergy", 188, 11),
        new GuardedGauge(ResourceLock.Focus, "battle.lockFocus", "BUACPECost", 191, 39),
        new GuardedGauge(ResourceLock.VesselEnergy, "battle.lockVesselEnergy", "BUAFabaoEnergy", 201, 16),
        new GuardedGauge(ResourceLock.SpiritEnergy, "battle.lockSpiritEnergy", "BUAVigorEnergy", 202, 17),
        new GuardedGauge(ResourceLock.GourdUses, "battle.lockGourd", "BUACBloodBottleNumCost", 186, 36)
    });

    public float BeforeDebit(ResourceLock permitted, ResourceChange reason, float current, float requested, float maximum)
    {
        if ((permitted & Lock) == 0 || !(requested < current) || !new PlayerMeter(current, maximum).Valid ||
            (Lock == ResourceLock.Health && current <= 0)) return requested;
        // Normal focus can have a lower cap than charged focus. A debit must not grant a charge level.
        return new ResourceProtection(permitted).GaugeValue(Lock, ResourceAccess.CurrentPlayer, reason,
            requested, Lock == ResourceLock.Focus ? current : maximum);
    }

    public static float FocusLimit(PlayerMeter meter, float? normal) =>
        meter.Valid && normal is float cap && cap > 0 && cap < float.PositiveInfinity
            ? Math.Min(meter.Limit, cap) : 0;
}
