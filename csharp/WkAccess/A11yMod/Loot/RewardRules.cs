using CommB1;

namespace WkAccess.A11yMod.Loot;

internal static class RewardRules
{
    // The native unit result has already merged duplicates and applied equipment bonuses.
    internal static AwardList ForKill(AwardList original, int expId, int spiritId, bool exp, bool spirit)
    {
        if ((!exp && !spirit) || expId <= 0 || spiritId <= 0 || expId == spiritId) return original;
        int experience = -1, will = -1;
        for (int i = 0; i < original.Awards.Count; i++)
        {
            var entry = original.Awards[i];
            if (exp && entry.Id == expId)
            {
                if (experience >= 0) return original;
                experience = i;
            }
            else if (spirit && entry.Id == spiritId)
            {
                if (will >= 0) return original;
                will = i;
            }
            else continue;
            if (entry.Num <= 0 || entry.Num > int.MaxValue / 2) return original;
        }
        if (experience < 0 && will < 0) return original;
        var copy = original.Clone();
        if (experience >= 0) copy.Awards[experience].Num *= 2;
        if (will >= 0) copy.Awards[will].Num *= 2;
        return copy;
    }
}
