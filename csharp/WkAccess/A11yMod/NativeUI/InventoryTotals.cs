namespace WkAccess.Core.Review;

/// <summary>Stackable items and wallet totals from one local role snapshot.</summary>
internal sealed class InventoryTotals
{
    private readonly Dictionary<int, long> _counts = new();
    private const long Unknown = -1;

    public void Add(int id, long carried, long stored = 0)
    {
        if (id <= 0) return;
        _counts.TryGetValue(id, out long total);
        // A missing stack means zero. A present but invalid stack invalidates this ID on both sides.
        _counts[id] = Combine(total, carried, stored);
    }

    internal static long Combine(long total, long carried, long stored) =>
        total < 0 || carried < 0 || stored < 0 ||
        carried > long.MaxValue - total || stored > long.MaxValue - total - carried
            ? Unknown : total + carried + stored;

    public void Compare(InventoryTotals after, Action<int, long, long> changed)
    {
        foreach (var item in _counts)
        {
            after._counts.TryGetValue(item.Key, out long count);
            if (item.Value != Unknown && count != Unknown && count != item.Value)
                changed(item.Key, item.Value, count);
        }
        foreach (var item in after._counts)
            if (item.Value > 0 && !_counts.ContainsKey(item.Key)) changed(item.Key, 0, item.Value);
    }
}
