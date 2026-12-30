using System;
using System.Collections.Generic;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class TeleportChecks
{
    private static readonly WorldPoint Origin = new(1, 2, 3), Target = new(21, 18, 3), Seat = new(20, 18, 3);
    private static readonly NearbyId Locked = new(8, "chest", 12);
    private static TeleportOffer Offer(TeleportSource entry = TeleportSource.Locked, bool permission = true) =>
        new(entry, Locked, 7, "宝箱", "甲图，西区", Target, Seat, permission);

    private sealed class Trial : ITeleportAccess
    {
        public long Scene { get; set; } = 8;
        public int Map { get; set; } = 7;
        public bool Free { get; set; } = true;
        public bool MovementIdle { get; set; } = true;
        public WorldPoint? Player { get; set; } = Origin;
        public NearbyId Live = Locked;
        public WorldPoint Location = Target, Landing = Seat;
        public bool Permitted = true, Floor = true, Stable = true, Return = true, Turn = true, Aligned = true;
        public WorldPoint? Unexpected, Back;
        public TeleportLoad BeginResult = TeleportLoad.Pending, Next = TeleportLoad.Ready;
        public int Began, Released, Refreshed, Turns;
        public readonly List<WorldPoint> Moves = new();
        public readonly List<string> Words = new();
        public readonly TeleportSession Request;
        public object? LiveLock = new();
        public bool IdentityVerified = true;
        public Trial()
        {
            var originalLock = LiveLock;
            Request = new TeleportSession(this, (key, name) =>
            {
                Require(name == "宝箱", "teleport lost the confirmed name");
                Words.Add(key);
            }, beforeMove =>
            {
                Require(Moves.Count == 0, "lost lock could interrupt landing or recovery");
                return ReferenceEquals(originalLock, LiveLock) && (!beforeMove || IdentityVerified);
            });
        }
        public bool SameTarget(TeleportOffer r) => r.Target == Live && r.Position.DistanceTo(Location) <= .02 && Permitted;
        public bool SafeLanding(TeleportOffer r) => Floor && r.Landing.DistanceTo(Landing) <= .02;
        public bool Standing(WorldPoint point) => Stable && Player?.DistanceTo(point) <= .15;
        public bool SafeReturn(WorldPoint point) => Return && point.DistanceTo(Origin) == 0;
        public TeleportLoad Begin(TeleportOffer r) { ++Began; return BeginResult; }
        public TeleportLoad Check() => Next;
        public void Release() => ++Released;
        public WorldPoint? Move(WorldPoint destination)
        {
            Moves.Add(destination);
            return Player = (Moves.Count == 1 ? Unexpected : Back) ?? destination;
        }
        public void Refresh() => ++Refreshed;
        public bool Face(TeleportOffer r) { if (Turn) ++Turns; return Turn; }
        public bool Facing(TeleportOffer r) => Aligned;

        public TeleportOffer Start(TeleportSource source = TeleportSource.Locked)
        {
            var offer = Offer(source);
            Require(Request.Ask(offer, 0) && ReferenceEquals(Request.Pending, offer) && Began == 0 && Moves.Count == 0,
                "request moved before confirmation");
            Require(!Request.Confirm(Offer(source), 1) && Request.Confirm(offer, 2) &&
                !Request.Confirm(offer, 2) && Request.Pending == null && Moves.Count == 0 && Began == 1,
                "stale or repeated confirmation accepted");
            return offer;
        }

        public void Done(int moves, string result, int releases = 1)
        {
            Next = TeleportLoad.Ready;
            Free = true;
            Request.Tick(50000, true);
            Request.Clear();
            Require(Request.Phase == TeleportPhase.Idle && Moves.Count == moves && Refreshed == moves &&
                Released == releases && Words.Count > 0 && Words[^1] == result,
                $"expected {moves} movements and {result}, got {Moves.Count} and {string.Join(",", Words)}");
        }
    }

    public static void Run()
    {
        foreach (var source in new[] { TeleportSource.Story, TeleportSource.Collection, TeleportSource.Locked })
        {
            var t = new Trial();
            var old = Offer(source);
            Require(!t.Request.Ask(Offer(source, false), 0) && t.Request.Ask(old, 0) && !t.Request.Ask(Offer(), 1) &&
                t.Request.Cancel() && !t.Request.Confirm(old, 2) && t.Began == 0, "unpermitted or cancelled offer ran");
            t.Done(0, "cancelled", 0);
            t = new Trial();
            t.Start(source);
            t.Request.Tick(3, true);
            Require(t.Moves.Count == 1 && t.Moves[0].DistanceTo(Seat) == 0 && t.Words.Count == 1 &&
                t.Words[0] == "loading" && t.Turns == 0 && !t.Request.Cancel(), "arrival before live check");
            t.Request.Tick(4, true);
            Require(t.Turns == 1 && t.Request.Phase == TeleportPhase.Facing, "turned twice or assumed actual yaw");
            t.Request.Tick(5, true);
            t.Done(1, "arrived");
        }

        Direct();
        ScanLockDuringPreload();
        RejectInvalid();
        ConfirmationWindow();
        Preload();
        Arrival();
        RecheckWhileFacing();
        FallingAfterTransfer();
    }

    private static void FallingAfterTransfer()
    {
        foreach (bool facing in new[] { false, true })
        foreach (int mode in new[] { 0, 1, 2, 3, 4, 5 })
        {
            var t = new Trial();
            Require(t.Request.TeleportSelected(Offer(TeleportSource.Selected),0), "direct landing probe");
            t.Request.Tick(1,true);
            if (facing) t.Request.Tick(2,true);
            t.Player = new WorldPoint(Seat.X + (mode == 1 ? .3 : 0), Seat.Y, Seat.Z - .25);
            if (mode == 2) t.MovementIdle = false;
            if (mode == 3) t.Return = false;
            if (mode == 4) t.Free = false;
            if (mode == 5) ++t.Scene;
            t.Request.Tick(3,true);
            if (mode == 0)
            {
                Require(t.Moves.Count == 2 && t.Request.Phase == TeleportPhase.Returning &&
                    t.Moves[1].DistanceTo(Origin) == 0, "falling after transfer must not wait for camera or timeout");
                t.Request.Tick(4,true);
                t.Done(2,"returned");
            }
            else
            {
                t.MovementIdle = true;
                t.Request.Tick(800,true);
                t.Done(1,"uncertain");
            }
        }
    }

    private static void Direct()
    {
        foreach (var source in new[] { TeleportSource.Story, TeleportSource.Collection })
        {
            var f2 = new Trial { BeginResult = TeleportLoad.Ready, LiveLock = null };
            Require(!f2.Request.TeleportStation(Offer(TeleportSource.Selected), 1) &&
                !f2.Request.TeleportStation(Offer(), 1) && !f2.Request.TeleportStation(Offer(source, false), 1) &&
                f2.Request.TeleportStation(Offer(source), 2) && f2.Began == 1 && f2.Moves.Count == 0 &&
                !f2.Request.TeleportStation(Offer(source), 3), "F2 did not isolate explicit request");
            f2.Request.Tick(4, true);
            f2.Request.Tick(5, true);
            f2.Request.Tick(6, true);
            f2.Done(1, "arrived");
        }
        var choice = Offer(TeleportSource.Selected);
        var t = new Trial { BeginResult = TeleportLoad.Ready };
        Require(!t.Request.Ask(choice, 0) && !t.Request.TeleportSelected(Offer(), 0) &&
            !t.Request.TeleportSelected(Offer(TeleportSource.Story), 0) &&
            !t.Request.TeleportSelected(Offer(TeleportSource.Collection), 0) &&
            !t.Request.TeleportSelected(Offer(TeleportSource.Selected, false), 0) &&
            !t.Request.TeleportSelected(choice, -1) && t.Began == 0, "mixed direct and confirmation sources");
        Require(t.Request.TeleportSelected(choice, 10) && t.Request.Pending == null &&
            t.Request.Phase == TeleportPhase.Loading && t.Began == 1 && t.Moves.Count == 0 &&
            !t.Request.TeleportSelected(choice, 11) && !t.Request.Confirm(choice, 11) &&
            !t.Request.Ask(Offer(), 11), "direct selection was re-entered or moved before verification");
        t.Request.Tick(12, true);
        Require(t.Moves.Count == 1 && t.Moves[0].DistanceTo(Seat) == 0 &&
            !t.Request.TeleportSelected(choice, 13) && !t.Request.Cancel(), "direct landing was interrupted");
        t.Request.Tick(14, true);
        t.Request.Tick(15, true);
        t.Done(1, "arrived");

        t = new Trial();
        var pending = Offer();
        Require(t.Request.Ask(pending, 0) && !t.Request.TeleportSelected(choice, 1) &&
            ReferenceEquals(t.Request.Pending, pending) && t.Began == 0 && t.Request.Cancel(),
            "direct selection bypassed an existing gamepad offer");
        t.Done(0, "cancelled", 0);

        t = new Trial { Next = TeleportLoad.Pending };
        Require(t.Request.TeleportSelected(choice, 0) && t.Request.Cancel(), "cannot cancel direct preload");
        t.Done(0, "cancelled");
        t = new Trial { Next = TeleportLoad.Pending };
        Require(t.Request.TeleportSelected(choice, 0), "direct preload unavailable");
        t.Request.Tick(7999, true);
        Require(t.Request.Phase == TeleportPhase.Loading, "premature direct preload timeout");
        t.Request.Tick(8000, true);
        t.Done(0, "failed");
        t = new Trial { BeginResult = TeleportLoad.Failed };
        Require(!t.Request.TeleportSelected(choice, 0), "accepted failed direct preload");
        t.Done(0, "failed");

        foreach (Action<Trial> change in new Action<Trial>[] {
            t => t.MovementIdle = false, t => t.Stable = false, t => ++t.Map, t => ++t.Scene,
            t => t.Free = false, t => t.Player = null, t => t.Permitted = false, t => t.Floor = false,
            t => t.Live = new NearbyId(Locked.Scene, Locked.Key, Locked.Generation + 1),
            t => t.Live = new NearbyId(Locked.Scene, "second", Locked.Generation),
            t => t.Location = new WorldPoint(21, 18, 7), t => t.Landing = new WorldPoint(20, 18, 7) })
        {
            t = new Trial();
            Require(t.Request.TeleportSelected(choice, 0), "direct request unavailable");
            change(t);
            t.Request.Tick(3, true);
            t.Done(0, "changed");
        }

        t = new Trial { Unexpected = new WorldPoint(20, 18, 7) };
        Require(t.Request.TeleportSelected(choice, 0), "direct return test unavailable");
        t.Request.Tick(1, true);
        t.Request.Tick(751, true);
        Require(t.Request.Phase == TeleportPhase.Returning && t.Moves[1].DistanceTo(Origin) == 0 &&
            !t.Request.TeleportSelected(choice, 752), "direct return allowed a second transfer");
        t.Request.Tick(753, true);
        t.Done(2, "returned");
    }

    private static void ScanLockDuringPreload()
    {
        var choice = Offer(TeleportSource.Selected);
        var trial = new Trial();
        var withoutLock = new TeleportSession(trial, (_, _) => { });
        Require(!withoutLock.TeleportSelected(choice, 0) && trial.Began == 0, "scan transfer without a lock check");
        foreach (var replacement in new object?[] { null, new object() })
        {
            trial = new Trial { Next = TeleportLoad.Pending };
            Require(trial.Request.TeleportSelected(choice, 0), "could not start scan preload");
            trial.Request.Tick(1, true);
            trial.LiveLock = replacement; // Same world, target, actor and position.
            trial.Request.Tick(2, true);
            Require(trial.Request.Phase == TeleportPhase.Idle && trial.Released == 1,
                "unlock or relock left the old preload alive");
            trial.Done(0, "changed");
        }
        trial = new Trial { BeginResult = TeleportLoad.Ready };
        Require(trial.Request.TeleportSelected(choice, 0), "resident scan transfer rejected");
        trial.IdentityVerified = false;
        trial.Request.Tick(1, true);
        trial.Done(0, "changed");
        trial = new Trial { Unexpected = new WorldPoint(20, 18, 7) };
        Require(trial.Request.TeleportSelected(choice, 0), "scan recovery probe rejected");
        trial.Request.Tick(1, true);
        trial.LiveLock = null;
        trial.Request.Tick(751, true);
        trial.Request.Tick(752, true);
        trial.Done(2, "returned");
    }

    private static void ConfirmationWindow()
    {
        foreach (int elapsed in new[] { 29999, 30000, 30001 })
        {
            var trial = new Trial();
            var first = Offer();
            var second = Offer();
            Require(trial.Request.Ask(first, 0) && trial.Request.Cancel() && trial.Request.Ask(second, 100),
                "could not request a second teleport to the same target");
            // A delayed confirmation must not apply to the same target in a new offer.
            Require(!trial.Request.Confirm(first, 101) && ReferenceEquals(trial.Request.Pending, second) &&
                trial.Began == 0, "cancelled confirmation matched a later offer on the same map");
            trial.Request.Tick(100 + 29998, true);
            bool accepted = trial.Request.Confirm(second, 100 + elapsed);
            Require(accepted == (elapsed < 30000) && trial.Began == (accepted ? 1 : 0),
                $"the previous frame determined the confirmation deadline at {elapsed} ms");
            if (accepted) Require(trial.Request.Cancel(), "the valid preload could not be cancelled");
            trial.Done(0, accepted ? "cancelled" : "changed", accepted ? 1 : 0);
        }
    }

    private static void RejectInvalid()
    {
        var t = new Trial();
        t.Request.Tick(1000, true);
        Require(t.Moves.Count == 0 && !t.Request.Confirm(Offer(), 1) && !t.Request.Ask(Offer((TeleportSource)40), 0),
            "automatic teleport without an explicit request");
        var expired = Offer();
        Require(t.Request.Ask(expired, 0) && !t.Request.Confirm(expired, 30000), "expired offer moved");
        t.Done(0, "changed", 0);

        foreach (Action<Trial> change in new Action<Trial>[] {
            t => ++t.Map, t => ++t.Scene, t => t.Free = false, t => t.Permitted = false,
            t => t.Live = new NearbyId(Locked.Scene, Locked.Key, Locked.Generation + 1),
            t => t.Location = new WorldPoint(21, 18, 7), t => t.Landing = new WorldPoint(20, 18, 7),
            t => t.Floor = false, t => t.Player = null, t => t.Player = new WorldPoint(double.NaN, 2, 3) })
        {
            t = new Trial();
            change(t);
            Require(!t.Request.Ask(Offer(), 0) && !t.Request.TeleportSelected(Offer(TeleportSource.Selected), 0) &&
                t.Began == 0 && t.Moves.Count == 0, "unsafe offer accepted");
            t = new Trial();
            var request = Offer();
            Require(t.Request.Ask(request, 0), "failed to prepare request");
            change(t);
            Require(!t.Request.Confirm(request, 1) && t.Began == 0, "stale confirmation began preload");
            t.Done(0, "changed", 0);
            t = new Trial();
            t.Start();
            change(t);
            t.Request.Tick(3, true);
            t.Done(0, "changed");
        }
    }

    private static void Preload()
    {
        var t = new Trial { BeginResult = TeleportLoad.Failed };
        var request = Offer();
        Require(t.Request.Ask(request, 0) && !t.Request.Confirm(request, 1), "failed preload accepted");
        t.Done(0, "failed");
        t = new Trial { Next = TeleportLoad.Failed };
        t.Start();
        t.Request.Tick(3, true);
        t.Done(0, "failed");
        t = new Trial { Next = TeleportLoad.Pending };
        t.Start();
        t.Live = new NearbyId(8, "chest", 13);
        t.Request.Tick(3, true);
        t.Live = Locked;
        t.Request.Tick(4, true);
        t.Done(0, "changed");
        t = new Trial { Next = TeleportLoad.Pending };
        t.Start();
        t.Request.Tick(8001, true);
        Require(t.Moves.Count == 0 && t.Request.Phase == TeleportPhase.Loading, "elapsed time treated as ready");
        t.Request.Tick(8002, true);
        t.Done(0, "failed");
        t = new Trial();
        t.Start();
        Require(t.Request.Cancel() && !t.Request.Cancel(), "preload cancellation not one shot");
        t.Done(0, "cancelled");
        t = new Trial { BeginResult = TeleportLoad.Ready };
        t.Start();
        t.Request.Tick(3, false);
        t.Done(0, "changed");
        t = new Trial { Stable = false };
        t.Start();
        t.Request.Tick(3, true);
        t.Done(0, "changed");
        t = new Trial();
        t.Start();
        t.Request.Clear();
        t.Request.Clear();
        t.Request.Tick(3, true);
        Require(t.Released == 1 && t.Moves.Count == 0, "unload retained a late completion");
    }

    private static void RecheckWhileFacing()
    {
        foreach (Action<Trial> change in new Action<Trial>[] {
            t => t.Stable = false, t => t.Player = new WorldPoint(Seat.X, Seat.Y, Seat.Z + 3) })
        {
            var trial = new Trial();
            trial.Start();
            trial.Request.Tick(3, true);
            trial.Request.Tick(4, true);
            Require(trial.Request.Phase == TeleportPhase.Facing, "missing camera check");
            change(trial);
            trial.Request.Tick(5, true);
            Require(trial.Turns == 1 && trial.Request.Phase == TeleportPhase.Idle,
                "the camera check continued after losing the landing");
            trial.Done(1, "uncertain");
        }
    }

    private static void Arrival()
    {
        foreach (Action<Trial> change in new Action<Trial>[] {
            t => t.Turn = false, t => t.Free = false, t => t.Permitted = false })
        {
            var sample = new Trial();
            sample.Start();
            sample.Request.Tick(3, true);
            change(sample);
            sample.Request.Tick(4, true);
            Require(sample.Turns == 0, "manual camera or combat lost control");
            sample.Done(1, "position");
        }
        var t = new Trial { Aligned = false };
        t.Start();
        t.Request.Tick(3, true);
        t.Request.Tick(4, true);
        t.Request.Tick(304, true);
        Require(t.Turns == 1, "camera correction loop");
        t.Done(1, "position");
        t = new Trial { Unexpected = Origin };
        t.Start();
        t.Request.Tick(3, true);
        t.Request.Tick(4, true);
        t.Done(1, "unmoved");
        // A bad airborne arrival cannot prove the origin unsafe. Test that location independently.
        t = new Trial();
        t.Start();
        t.Request.Tick(3, true);
        t.Stable = false;
        t.Request.Tick(4, true);
        t.Request.Tick(753, true);
        Require(t.Moves.Count == 2 && t.Moves[1].DistanceTo(Origin) == 0, "failed landing prevented checking the origin");
        t.Stable = true;
        t.Request.Tick(754, true);
        t.Done(2, "returned");
        var otherFloor = new WorldPoint(20, 18, 7);
        foreach (bool input in new[] { true, false })
        {
            t = new Trial { Unexpected = otherFloor };
            t.Start();
            t.Request.Tick(3, true);
            if (input) t.MovementIdle = false;
            else t.Player = new WorldPoint(20.3, 18, 7);
            t.Request.Tick(4, true);
            t.MovementIdle = true;
            t.Player = otherFloor;
            t.Request.Tick(753, true);
            t.Done(1, "uncertain");
        }
        t = new Trial { Unexpected = otherFloor };
        t.Start();
        t.Request.Tick(3, true);
        t.Player = new WorldPoint(20, 18, 6);
        t.Request.Tick(4, true);
        t.Request.Tick(753, true);
        t.Request.Tick(754, true);
        t.Done(2, "returned");
        t = new Trial();
        t.Start();
        t.Request.Tick(3, true);
        t.MovementIdle = false;
        t.Request.Tick(4, true);
        Require(t.Turns == 0, "movement takeover caused a camera turn");
        t.Done(1, "position");
        foreach (int mode in new[] { 0, 1, 2, 3 })
        {
            t = new Trial { Unexpected = otherFloor, Return = mode != 1, Back = mode == 2 ? otherFloor : null };
            t.Start();
            t.Request.Tick(3, true);
            t.Request.Tick(4, true);
            Require(t.Moves.Count == 1 && t.Turns == 0, "wrong floor caused early return or turn");
            if (mode == 3) ++t.Scene;
            t.Request.Tick(753, true);
            if (mode is 1 or 3) { t.Done(1, "uncertain"); continue; }
            Require(t.Moves.Count == 2 && t.Moves[1].DistanceTo(Origin) == 0 && t.Words[^1] != "returned",
                "wrong return location or premature success");
            t.Request.Tick(1503, true);
            t.Done(2, mode == 0 ? "returned" : "uncertain");
        }
    }
}
