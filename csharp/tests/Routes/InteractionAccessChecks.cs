using System;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class InteractionAccessChecks
{
    private sealed class Definition
    {
        public float Angle = 75;
        public float Distance = 120;
    }

    public static void Run()
    {
        var shared = new Definition();
        var current = shared;
        InteractionAngleLease<Definition> Enable(bool copy = true) => new(
            () => current, value => current = value,
            source => copy ? new Definition { Angle = source.Angle, Distance = source.Distance } : source,
            (value, angle) => value.Angle = angle);
        var first = Enable();
        Require(current != shared && current.Angle == 360 && current.Distance == 120 && shared.Angle == 75,
            "easy interaction changed the shared table or interaction range");
        first.Dispose();
        first.Dispose();
        Require(current == shared, "easy interaction failed to restore the original instance");
        var external = new Definition { Angle = 95 };
        using (Enable()) current = external;
        Require(current == external && current.Angle == 95, "disabling easy interaction overwrote a new owner");
        bool rejected = false;
        try { using var lease = Enable(false); }
        catch (InvalidOperationException) { rejected = true; }
        Require(rejected && external.Angle == 95, "identity clone damaged a shared definition");

        Require(RemoteCollection.ApprovedMapping(1013, 1013, 101301) &&
            RemoteCollection.ApprovedMapping(1034, 1034, 103401) &&
            !RemoteCollection.ApprovedMapping(1013, 1013, 101303) &&
            !RemoteCollection.ApprovedMapping(1013, 1033, 101301) &&
            !RemoteCollection.ApprovedMapping(1029, 1029, 102901) &&
            !RemoteCollection.ApprovedMapping(9061, 9061, 906101), "unknown or conditional action admitted");
        Require(RemoteCollection.CanCarry(997, 2, 999) && !RemoteCollection.CanCarry(998, 2, 999) &&
            !RemoteCollection.CanCarry(-1, 1, 999) && !RemoteCollection.CanCarry(0, 0, 999) &&
            !RemoteCollection.CanCarry(int.MaxValue, 1, int.MaxValue), "bag check ignored the maximum possible drop");
        var targets = new NearbyTargets();
        targets.SetPlayer(default);
        int sequence = 0, submissions = 0;
        NearbyTarget Add(double height, NearbyKind kind = NearbyKind.Herb, NearbyCategory category = NearbyCategory.Interaction)
            => targets.Observe(new NearbyId(targets.Scene, "plant" + ++sequence, 1), "甘草",
                new WorldPoint(0, 0, height), category, kind)!;
        bool Submit() { submissions++; return true; }
        var access = new RemoteCollection();
        Require(access.Range == 50, "default remote range changed");
        foreach (int range in new[] { 5, 10, 25, 50 })
        {
            access.Range = range;
            var herb = Add(range);
            var far = Add(range + 0.01);
            Require(access.Request(far.Id, far, default, () => true, Submit) == RemoteCollectionResult.OutOfRange &&
                access.Request(herb.Id, herb, default, () => true, Submit) == RemoteCollectionResult.Submitted &&
                access.Request(herb.Id, herb, default, () => true, Submit) == RemoteCollectionResult.AlreadyRequested,
                "3D range or exactly-once collection failed");
        }
        var selected = Add(3);
        Require(access.Request(selected.Id, selected, default, () => true, Submit, new WorldPoint(0, 0, 50.01))
                == RemoteCollectionResult.OutOfRange && submissions == 4,
            "remote interaction used stale position instead of current herb location");
        access.Range = 51;
        Require(access.Request(selected.Id, selected, default, () => true, Submit) == RemoteCollectionResult.OutOfRange,
            "invalid range accepted");
        access.Range = 50;
        foreach (var kind in new[] { NearbyKind.Npc, NearbyKind.Other, NearbyKind.Chest, NearbyKind.Pickup, NearbyKind.Mechanism })
        {
            var other = Add(3, kind);
            Require(access.Request(other.Id, other, default, () => true, Submit) == RemoteCollectionResult.Unavailable,
                "non-plant accepted as ordinary herbs");
        }
        var wrong = Add(3, category: NearbyCategory.Building);
        Require(access.Request(wrong.Id, wrong, default, () => true, Submit) == RemoteCollectionResult.Unavailable &&
            access.Request(selected.Id, null, default, () => true, Submit) == RemoteCollectionResult.Unavailable &&
            access.Request(selected.Id, Add(3), default, () => true, Submit) == RemoteCollectionResult.Unavailable &&
            access.Request(selected.Id, selected, default, () => false, Submit) == RemoteCollectionResult.Blocked &&
            submissions == 4, "ambiguous target or failed precondition still submitted");
        var second = Add(3);
        bool Ambiguous()
        {
            submissions++;
            Require(access.Request(second.Id, second, default, () => true, Submit) == RemoteCollectionResult.AlreadyRequested,
                "nested collection was dispatched");
            return false;
        }
        Require(access.Request(selected.Id, selected, default, () => true, Ambiguous) == RemoteCollectionResult.Unconfirmed &&
            access.Request(selected.Id, selected, default, () => true, Submit) == RemoteCollectionResult.AlreadyRequested &&
            submissions == 5, "uncertain native result retried");
        try { access.Request(second.Id, second, default, () => true, () => throw new InvalidOperationException()); }
        catch (InvalidOperationException) { }
        var next = Add(3);
        Require(access.Request(second.Id, second, default, () => true, Submit) == RemoteCollectionResult.AlreadyRequested &&
            access.Request(next.Id, next, default, () => true, Submit) == RemoteCollectionResult.Submitted &&
            submissions == 6, "native failure unlocked a duplicate request or blocked further targets");
        foreach (var (kind, unit) in new[] { (NearbyKind.Chest, 9001), (NearbyKind.Pickup, 1010) })
        {
            var target = Add(2, kind);
            RemoteCollectionResult Try(int row, double distance, bool ok = true) =>
                access.RequestLoot(target.Id, target, default, new WorldPoint(distance, 0, 0),
                    row, row, row * 100 + 1, () => ok, Submit);
            Require(Try(7030, 2) == RemoteCollectionResult.Unavailable &&
                Try(1011, 2) == RemoteCollectionResult.Unavailable &&
                Try(unit, 50.01) == RemoteCollectionResult.OutOfRange &&
                Try(unit, 2, false) == RemoteCollectionResult.Blocked &&
                Try(unit, 50) == RemoteCollectionResult.Submitted &&
                Try(unit, 2) == RemoteCollectionResult.AlreadyRequested, "loot gate " + kind);
        }
        Require(submissions == 8 && !RemoteCollection.LootMapping(NearbyKind.Chest, 9001, 9002, 900101) &&
            !RemoteCollection.LootMapping(NearbyKind.Chest, 9001, 9001, 900102), "unsupported chest mapping");
    }
}
