namespace WkAccess.A11yMod.Assist;

internal static class DaShengGear
{
    private static readonly int[] Pieces = { 12001, 12002, 12003, 12004, 15002 };
    public static int Position(int slot) => slot is >= 0 and <= 3 ? slot : slot == 4 ? 5 : -1;

    // A zero in the wear list means an explicitly empty position. Failure to read a position is unknown.
    public static int? Missing(IList<int>? required, int?[]? worn, int?[]? active)
    {
        if (required == null || required.Count != Pieces.Length || worn == null || active == null ||
            worn.Length != Pieces.Length || active.Length != Pieces.Length) return null;
        int mask = 0;
        for (int i = 0; i < Pieces.Length; i++)
        {
            if (!required.Contains(Pieces[i]) || !(worn[i] >= 0) ||
                (active[i] ?? (worn[i] == 0 ? 0 : -1)) != worn[i]) return null;
            if (worn[i] != Pieces[i]) mask |= 1 << i;
        }
        return mask;
    }

}
