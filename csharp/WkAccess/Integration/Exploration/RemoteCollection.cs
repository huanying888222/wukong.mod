using System;
using System.Collections.Generic;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

public enum RemoteCollectionResult { Unavailable, OutOfRange, Blocked, AlreadyRequested, Submitted, Unconfirmed, Pending }

/// <summary>Only an explicit request can cross the native boundary. An ambiguous outcome consumes it.</summary>
public sealed class RemoteCollection
{
    private readonly HashSet<NearbyId> _attempted = new();
    private bool _busy;
    public int Range { get; set; } = 50;

    public static bool ApprovedMapping(int unit, int origin, int action) => unit == origin && unit switch
    {
        1013 => action is 101301 or 101302 or 101307,
        1015 => action == 101501,
        1033 => action == 103301,
        1034 => action == 103401,
        _ => false
    };

    public static bool CanCarry(int have, int maximumDrop, int capacity) =>
        have >= 0 && maximumDrop > 0 && capacity > 0 && have <= capacity - maximumDrop;

    public static bool LootMapping(NearbyKind kind, int unit, int origin, int action) =>
        unit == origin && kind switch
        {
            NearbyKind.Pickup => unit == 1010 && action == 101001,
            NearbyKind.Chest => unit is >= 9001 and <= 9008 or 9027 && action == unit * 100 + 1,
            _ => false
        };

    public RemoteCollectionResult RequestLoot(NearbyId expected, NearbyTarget selected, WorldPoint player,
        WorldPoint current, int unit, int origin, int action, Func<bool> eligible, Func<bool> submit) =>
        LootMapping(selected.Kind, unit, origin, action)
            ? Dispatch(expected, selected, player, eligible, submit, current)
            : RemoteCollectionResult.Unavailable;

    public RemoteCollectionResult Request(NearbyId expected, NearbyTarget? selected, WorldPoint player,
        Func<bool> eligible, Func<bool> submit, WorldPoint? livePosition = null) =>
        selected?.Kind == NearbyKind.Herb
            ? Dispatch(expected, selected, player, eligible, submit, livePosition)
            : RemoteCollectionResult.Unavailable;

    private RemoteCollectionResult Dispatch(NearbyId expected, NearbyTarget selected, WorldPoint player,
        Func<bool> eligible, Func<bool> submit, WorldPoint? livePosition)
    {
        if (expected != selected.Id || !player.Valid || !selected.Position.Valid ||
            selected.Category != NearbyCategory.Interaction)
            return RemoteCollectionResult.Unavailable;
        if (_busy || _attempted.Contains(expected)) return RemoteCollectionResult.AlreadyRequested;
        var current = livePosition ?? selected.Position;
        if (!current.Valid || Range is not (5 or 10 or 25 or 50) || !(current.DistanceTo(player) <= Range))
            return RemoteCollectionResult.OutOfRange;
        _busy = true;
        try
        {
            if (!eligible()) return RemoteCollectionResult.Blocked;
            _attempted.Add(expected);
            return submit() ? RemoteCollectionResult.Submitted : RemoteCollectionResult.Unconfirmed;
        }
        finally { _busy = false; }
    }

    public void Clear() => _attempted.Clear();
}
