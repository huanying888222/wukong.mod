using System.Globalization;

namespace WkAccess.A11yMod;

public enum StrikeKind { Unknown, Light, Heavy }

public static class WeakPointRules
{
    public const int CrystalPriority = 50000;

    // ESkillType.HurtSkill (1) and ChargeSkillBegin (8) are not attacking releases.
    public static StrikeKind Strike(int? type, bool combo, bool meleeRotate = false) => type switch
    {
        9 => StrikeKind.Heavy,
        0 when combo || meleeRotate => StrikeKind.Light,
        _ => StrikeKind.Unknown
    };

    // BUS_BeAttackedComp.DoDamageLogic and BUC_PartMgrData.ReducePartHP each
    // independently protect the last point. This tests eligibility, not hit damage.
    public static bool? CanFinish(int threshold, int? stiffness, bool excludedEffect) =>
        excludedEffect ? false : stiffness.HasValue ? stiffness.Value >= threshold : null;

    // A manual selection or idle camera can lead an attack. Once a cast exists,
    // require a known melee range and a contact within it, including height.
    public static bool InReach(PartRange? cast, double distance, double height) =>
        !cast.HasValue || cast.Value.Check(distance, height) == PartReach.Inside;

    // Called only for active, hittable parts. A special contact takes precedence
    // over its generic native anchor. Compare live HP multipliers inside each tier.
    public static int Rank(int rule, int part, bool marker, bool breakable, float remaining,
        bool hpDamage, float bonus, bool reboundRisk, StrikeKind strike, bool? canFinish)
    {
        if (reboundRisk || !(remaining > 0 && remaining < float.PositiveInfinity) ||
            !(bonus > float.NegativeInfinity && bonus < float.PositiveInfinity)) return 0;
        if (breakable && canFinish != true && remaining <= 1) return 0;
        if (rule == 470701 && part == 1 && (strike != StrikeKind.Heavy || canFinish != true)) return 0;
        if (!hpDamage && !breakable) return 0;
        int extra = hpDamage ? (int)Math.Round(Math.Max(-4500, Math.Min(4500, bonus))) : 0;
        int tier;
        if (marker && part == 0 && rule == 500101) tier = 7; // first Venom Daoist fight only
        else if (marker && part == 0 && ActivePot(rule) != 0) tier = 6;
        else if (marker || part == 0 && rule is 600101 or 600102 or 600103) tier = 5;
        else if (breakable && canFinish == true) tier = 4;
        else if (breakable) tier = 3;
        else if (bonus > 0) tier = 2;
        else return 0;
        if (breakable && canFinish == false) tier = 1;
        return tier * 10000 + extra;
    }

    public static int ActivePot(int rule) => rule switch
    {
        390110 or 390120 => 1,
        390111 or 390121 => 2,
        390112 or 390122 => 3,
        _ => 0
    };

    // Zero is never an automatic target. Keep the current point on ties.
    public static int Best(int count, int current, Func<int, int> score)
    {
        if (current < 0 || current >= count) return -1;
        int best = current, high = Math.Max(0, score(current));
        for (int i = 0; i < count; i++)
        {
            if (i == current) continue;
            int priority = score(i);
            if (priority > high) (best, high) = (i, priority);
        }
        return best == current ? -1 : best;
    }

    public static string Describe(IReadOnlyDictionary<string, string> labels, string key, int? percent)
    {
        int pipe = key.IndexOf('|');
        string name = labels[pipe < 0 ? key : key.Substring(0, pipe)];
        if (pipe > 0 && int.TryParse(key.Substring(pipe + 1), NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
                out int n) && n > 0)
            name = string.Format(System.Globalization.CultureInfo.InvariantCulture, labels["part.numbered"], name, n);
        return percent is >= 0 and <= 100
            ? string.Format(System.Globalization.CultureInfo.InvariantCulture, labels["part.remaining"], name, percent) : name;
    }
}
