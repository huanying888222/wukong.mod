namespace WkAccess.A11yMod.Assist;

// At most one outstanding local use. Another confirmed use replaces it instead of guessing by item or time.
internal sealed class MedicineReceipt
{
    private object? _player, _endpoint;
    private ulong _number;
    private long _created;
    private int _item, _stock;
    public bool Pending => _number != 0;

    public bool Capture(object? player, object? endpoint, ulong number, int item, int stock, long now)
    {
        Clear();
        if (player == null || endpoint == null || number == 0 || item <= 0 || stock <= 0 || now < 0) return false;
        (_player, _endpoint, _number, _item, _stock, _created) = (player, endpoint, number, item, stock, now);
        return true;
    }

    public bool Expire(long now)
    {
        if (_number == 0 || (now >= _created && now - _created < 10000)) return false;
        Clear();
        return true;
    }

    public bool Take(object player, object endpoint, ulong number, int item, int stock, long now)
    {
        if (Expire(now) || _number == 0 || number != _number ||
            !ReferenceEquals(player, _player) || !ReferenceEquals(endpoint, _endpoint)) return false;
        bool match = item == _item && stock == _stock;
        Clear(); // The same transaction can never retry, even on a malformed or changed request.
        return match;
    }

    public void Clear()
    {
        _player = _endpoint = null;
        _number = 0;
    }

    // A transaction operates on a deep copy. Authorize the matching copy only, never the original bag.
    public static bool MatchesDebit(ulong number, ulong? received, object? original, object? copy,
        int expectedStock, int actualStock, int count, bool storeFirst) =>
        number != 0 && number == received && original != null && copy != null && !ReferenceEquals(original, copy) &&
        expectedStock > 0 && expectedStock == actualStock && count == 1 && !storeFirst;
}
