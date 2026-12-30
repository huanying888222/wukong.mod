namespace WkAccess.A11yMod;

public enum EnvironmentalEffect { Pagoda, GoldenField, Lava }
public enum AilmentKind { Freeze = 1, Burn, Poison, Thunder, Yin, Yang }
[Flags]
public enum AilmentDisplay { None = 0, Meter = 1, Health = 2, Icon = 4 }

public static class AilmentReading
{
    // BI_AbnormalStateAccBarCS.OnUIConstruct pairs each enum with two FloatAttrs indices.
    public static (int Current, int Limit) Attributes(AilmentKind kind) => kind switch
    {
        AilmentKind.Freeze => (173, 23),
        AilmentKind.Burn => (174, 24),
        AilmentKind.Poison => (175, 25),
        AilmentKind.Thunder => (176, 26),
        AilmentKind.Yin => (192, 40),
        AilmentKind.Yang => (193, 41),
        _ => (-1, -1)
    };

    // Accumulation, a stale icon, or a final effect on a different HUD cannot confirm an active state.
    public static bool Active(bool allowed, bool inState, bool final, bool? uiFinal, AilmentDisplay visible) =>
        allowed && inState && final && uiFinal == true && visible != AilmentDisplay.None;

    // Timer units here are game seconds. Negative and zero values are often unbounded effects.
    public static string WithTime(IReadOnlyDictionary<string, string> labels, string name, float seconds)
    {
        if (!(seconds > 0 && seconds < int.MaxValue)) return name;
        return seconds < 1 ? string.Format(labels["ailment.brief"], name)
            : string.Format(labels["ailment.timed"], name, (int)Math.Ceiling(seconds));
    }

    public static EnvironmentalEffect? Environment(int id, bool surface) => id switch
    {
        502 or 504 or 301929 or 301932 => EnvironmentalEffect.Pagoda,
        500588 or 500598 or 500599 => EnvironmentalEffect.GoldenField,
        463 or 465 or 411049 or 411061 or 411152 when surface => EnvironmentalEffect.Lava,
        _ => null
    };

    public static string Describe(IReadOnlyDictionary<string, string> labels, IReadOnlyList<bool> active,
        IReadOnlyList<float>? timers = null)
    {
        var names = new List<string>();
        for (int i = 0; i < active.Count && i < (int)AilmentKind.Yang; i++)
            if (active[i]) names.Add(WithTime(labels, labels["ailment." + (AilmentKind)(i + 1)],
                timers != null && i < timers.Count ? timers[i] : 0));
        return string.Join(labels["speech.fieldSeparator"], names);
    }
}
