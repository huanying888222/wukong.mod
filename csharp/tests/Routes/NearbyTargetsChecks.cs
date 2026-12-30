using System;
using System.Collections.Generic;
using System.Linq;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Settings;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class NearbyTargetsChecks
{
    public static void Run()
    {
        InteractionArrival();
        var scan = new NearbyTargets();
        scan.SetPlayer(default);
        foreach (var row in new[] { (NearbyCategory.Interaction,VolumeGroup.ScanObject),
            (NearbyCategory.Building,VolumeGroup.ScanBuilding), (NearbyCategory.Enemy,VolumeGroup.ScanEnemy) })
        {
            var target = scan.Observe(new NearbyId(scan.Scene,row.Item1.ToString(),1),"目标",new WorldPoint(1,0,0),
                row.Item1,NearbyKind.Other,1.5)!;
            var detail = row.Item1 == NearbyCategory.Enemy ? row.Item2 : VolumeGroup.NearTarget;
            Require(target.ScanSound(default,false)==row.Item2 && target.ScanSound(default,true)==detail &&
                target.ScanSound(new WorldPoint(1,0,1.5),true)==detail &&
                target.ScanSound(new WorldPoint(1,0,1.51),true)==row.Item2,"scan and near cue selection");
        }
        const NearbyCategory type = NearbyCategory.Interaction;
        var list = new NearbyTargets();
        var text = ReaderChecks.Labels;
        var direction = new DirectionText(text);
        var removals = new List<NearbyId>();
        list.Invalidated += removals.Add;
        list.SetPlayer(default);
        NearbyId Id(int number, int generation = 1) => new(list.Scene, "box" + number, generation);
        NearbyTarget Add(int i) => list.Observe(Id(i), "宝箱", new WorldPoint(i, 0, 0), type, NearbyKind.Chest)!;
        for (int i = 1; i <= 9; i++) Add(i);
        Require(list.Count == 9 && ReferenceEquals(Add(4), list.Find(Id(4))) &&
            list.TakeRoutes(10).Count == 0, "duplicate actor, eight-item cap or unsolicited route work");
        list.Observe(Id(10), "远处", new WorldPoint(1, 0, 200), type, NearbyKind.Chest);
        Require(list.Browse(type, -1)?.Id == Id(9), "reverse did not start at last within 3D range");
        Require(list.StartNavigation(Id(9)), "could not lock exact actor");
        var work = new List<NearbyRouteRequest>();
        for (int i = 0; i < 3; ++i) work.AddRange(list.TakeRoutes(3));
        Require(work.Count == 9 && work.Select(w => w.Id).Distinct().Count() == 9 && list.TakeRoutes(1).Count == 0,
            "incomplete or duplicate budgeted scan");
        work.Reverse();
        var selected = list.Browse(type, -1)!;
        foreach (var request in work)
        {
            double length = request.Id == Id(9) ? 12 : 205;
            Require(list.ApplyRoute(request.Id, RouteDistance.Verified(request.Revision, length)),
                "route out of arrival order was lost");
        }
        Require(list.Selected == selected && list.Navigation?.Id == Id(9), "resort moved selection or navigation");
        Require(list.Browse(type, 1)?.Id == Id(9) && list.Browse(type, 1)?.Id == Id(1) &&
            list.Browse(type, -1)?.Id == Id(9), "ninth target or stable ties failed across wrap");
        Require(list.Browse(type, 1)?.Route.WalkingMetres == 205, "discarded a long detour in range");
        var before = list.Selected!;
        Require(NearbyTargets.Label(text, direction, default, before, false) == "宝箱；北；205米",
            "walking distance was confused with the direct range");
        list.SetPlayer(new WorldPoint(1, 0, 0));
        var query = list.TakeRoutes(20).Single(r => r.Id == before.Id);
        list.Observe(before.Id, before.Name, new WorldPoint(5, 0, 0), type, NearbyKind.Chest);
        Require(!list.ApplyRoute(before.Id, RouteDistance.Verified(query.Revision, 0)), "old endpoint accepted");
        var changed = list.TakeRoutes(5).Single();
        Require(list.ApplyRoute(changed.Id, RouteDistance.Blocked(changed.Revision)) &&
            NearbyTargets.Label(text, direction, default, before, false).Contains("路线受阻"), "blocked route inferred a length");
        Require(list.Remove(before.Id) && list.Selected == null && list.Navigation?.Id == Id(9) &&
            !list.Remove(before.Id), "removing selection retargeted navigation or repeated invalidation");
        var revived = list.Observe(Id(1, 2), "宝箱", before.Position, type, NearbyKind.Chest)!;
        Require(!list.ApplyRoute(before.Id, RouteDistance.Verified(changed.Revision, 1)) &&
            Add(1) == null && list.Find(revived.Id) == revived, "late result or notification revived the previous object");
        var stale = list.TakeRoutes(3).Single();
        list.Clear();
        Require(list.Count == 0 && list.Navigation == null && list.Selected == null &&
            !list.ApplyRoute(stale.Id, RouteDistance.Verified(stale.Revision, 1)) &&
            removals.Count(id => id == stale.Id) == 1 && list.TakeRoutes(2).Count == 0,
            "old scene survived travel");

        list.SetPlayer(default);
        var animal = list.Observe(Id(1), "兔", new WorldPoint(.5, 0, 0), NearbyCategory.Enemy, NearbyKind.Animal)!;
        var a = list.Observe(Id(2), "怪", new WorldPoint(2, 0, 0), NearbyCategory.Enemy, NearbyKind.Enemy)!;
        var b = list.Observe(Id(3), "怪", new WorldPoint(1, 0, 2), NearbyCategory.Enemy, NearbyKind.Enemy)!;
        Require(list.Browse(NearbyCategory.Enemy, 1, true) == a && list.TakeRoutes(3).Count == 0 &&
            NearbyTargets.Label(text, direction, default, a, true) == "怪；北；2米", "combat did not use live 3D distance");
        list.Observe(b.Id, b.Name, new WorldPoint(1, 0, 0), b.Category, b.Kind);
        Require(list.Browse(NearbyCategory.Enemy, -1, true) == b, "moving enemy not reordered");
        list.IncludeAnimals = true;
        Require(list.Browse(NearbyCategory.Enemy, -1, true) == animal, "ambient switch had no effect");
        list.IncludeAnimals = false;
        var hazard = list.Observe(Id(4), "机关", new WorldPoint(2, 0, 0), type, NearbyKind.Hazard)!;
        Require(list.Browse(type, 1, filter: NearbyKind.Hazard) == hazard &&
            NearbyTargets.Label(text, direction, default, hazard, false).Contains("路线未知"),
            "hazard hidden with animals or unknown route rendered as straight-line");
        list.Range = 1;
        Require(list.Selected == null && list.Browse(type, 1) == null, "scan radius change ignored");
        list.Range = 5;
        Require(list.Browse(type, 1) == hazard && list.StartNavigation(hazard.Id), "failed to resume exploration");
        list.PauseOrdering();
        list.SetPlayer(new WorldPoint(0, 1, 0));
        Require(list.TakeRoutes(3).Count == 0 && list.Selected == hazard && list.Navigation == hazard &&
            list.TakeRoute(hazard.Id) is { } active && list.IsPending(active), "idle browsing starved navigation or kept sorting");
        list.RefreshRoutes();
        Require(list.Browse(type, 1) == hazard && list.TakeRoutes(1).Count == 1, "route ordering did not resume");

        ScanReadouts(text, direction);
        MixedCategories();
        ResetCategory();
        MovingDuringGuidanceSearch();
        NavigationProgress();
        ScanBoundary();
    }

    private static void ScanReadouts(IReadOnlyDictionary<string, string> text, DirectionText direction)
    {
        var map = new NearbyTargets();
        map.SetPlayer(default);
        double offset = Math.Sqrt(30);
        var enemy = map.Observe(new(map.Scene, "enemy", 1), "广智", new(offset, offset, 2),
            NearbyCategory.Enemy, NearbyKind.Enemy)!;
        Require(NearbyTargets.Label(text, direction, default, enemy, true) == "广智；东北；8米；上；2米" &&
            direction.Relative(default, enemy.Position, 45) == "前", "scan direction, 3D range or elevation");
        var plant = map.Observe(new(map.Scene, "herb", 1), "药材", new(-4, -4, -1),
            NearbyCategory.Interaction, NearbyKind.Herb)!;
        Require(NearbyTargets.Label(text, direction, default, plant, false) == "药材；西南；路线未知；下；1米",
            "unverified walking distance replaced by straight line");
        var route = map.TakeRoute(plant.Id)!.Value;
        Require(map.ApplyRoute(plant.Id, RouteDistance.Verified(route.Revision, 15)) &&
            NearbyTargets.Label(text, direction, default, plant, false) == "药材；西南；15米；下；1米",
            "walking distance must precede the signed height");
        var shrine = map.Observe(new(map.Scene, "shrine", 1), "土地庙", new(0, 8, 0),
            NearbyCategory.Building, NearbyKind.Shrine)!;
        var path = map.TakeRoute(shrine.Id)!.Value;
        Require(map.ApplyRoute(shrine.Id, RouteDistance.Verified(path.Revision, 36)) &&
            NearbyTargets.Label(text, direction, default, shrine, true) == "土地庙；东；36米",
            "combat must not substitute the direct distance for a building's route");
        Require(direction.Target(default, new(0, 0, 2), "2米") == "2米；上；2米",
            "vertical target acquired a false compass heading or lost its height");
    }

    private static void MixedCategories()
    {
        var targets = new NearbyTargets();
        targets.SetPlayer(default);
        NearbyTarget Add(string key, double x, NearbyCategory category, NearbyKind kind) =>
            targets.Observe(new(targets.Scene, key, 1), key, new(x, 0, 0), category, kind)!;
        var unknown = Add("unknown", .1, NearbyCategory.Interaction, NearbyKind.Herb);
        var box = Add("box", 1, NearbyCategory.Interaction, NearbyKind.Chest);
        var far = Add("far", 12, NearbyCategory.Enemy, NearbyKind.Enemy);
        var blocked = Add("blocked", .2, NearbyCategory.Building, NearbyKind.Shrine);
        var shrine = Add("shrine", 4, NearbyCategory.Building, NearbyKind.Shrine);
        var near = Add("near", 2, NearbyCategory.Enemy, NearbyKind.Enemy);
        var hidden = Add("animal", 1, NearbyCategory.Enemy, NearbyKind.Animal);
        const NearbyCategory all = NearbyCategory.All;
        NearbyTarget? Cycle(int step = 1) => targets.Browse(all, step, true);
        Require(Cycle() == near && targets.Count == 7, "unknown route was ranked as a direct distance");
        var queries = targets.TakeRoutes(10);
        Require(queries.Count == 4 && !queries.Any(q => targets.Find(q.Id)?.Category == NearbyCategory.Enemy),
            "combat or hidden targets queued for walking routes");
        foreach (var q in queries)
        {
            var result = q.Id == unknown.Id ? RouteDistance.Unknown(q.Revision) :
                q.Id == blocked.Id ? RouteDistance.Blocked(q.Revision) :
                RouteDistance.Verified(q.Revision, q.Id == box.Id ? 16 : 6);
            Require(targets.ApplyRoute(q.Id, result), "combined scan lost a walking route");
        }
        var ordered = new[] { near, shrine, far, box, blocked, unknown };
        foreach (var target in ordered.Skip(1).Append(near))
            Require(Cycle() == target, "forward combined distance ordering or wrap");
        foreach (var target in Enumerable.Reverse(ordered))
            Require(Cycle(-1) == target, "backward combined distance ordering or wrap");
        targets.Observe(far.Id, far.Name, new(2, 0, 0), far.Category, far.Kind);
        Require(Cycle(0) == near && Cycle(-1) == far && Cycle() == near, "stable ties or retained selection");
        targets.IncludeAnimals = true;
        Require(Cycle(-1) == far && Cycle(-1) == hidden, "animal visibility in all categories");
        targets.IncludeAnimals = false;
        Require(targets.Selected == null && Cycle(-1) == unknown && targets.Remove(unknown.Id) &&
            targets.Selected == null && Cycle() == far, "retired actor remained selected or was retargeted");
        Require(targets.Browse(NearbyCategory.Enemy, 1, true) == far &&
            targets.Browse(NearbyCategory.Enemy, -1, true) == near &&
            targets.Browse(NearbyCategory.Building, 1) == shrine &&
            targets.Browse(NearbyCategory.Interaction, -1) == box &&
            targets.Browse(all, 1, filter: NearbyKind.Chest) == box &&
            targets.Browse(all, 1, filter: NearbyKind.Herb) == null, "single categories or explicit filter regressed");
        Require(targets.Browse(all, 1) == far, "noncombat enemies must use the spoken direct distance");
        targets.Observe(far.Id, far.Name, new(2,0,0), far.Category, far.Kind, 50);
        Require(targets.Select(far) && targets.Preview == null, "enemy scheduled a background route");
        for (int i=0; i<8; ++i)
        {
            targets.SetPlayer(new(i*.5,0,0));
            Require(targets.Preview == null && targets.TakeRoutes(4).Count == 0, "movement queued an enemy route");
        }
        Require(targets.StartNavigation(far.Id) && targets.TakeRoute(far.Id,true) is { } request &&
            targets.IsPending(request), "explicit navigation to an enemy was lost");
        targets.StopNavigation();
        targets.Observe(box.Id, box.Name, box.Position, box.Category, box.Kind, 2);
        Require(targets.Select(box) && targets.Preview == box, "selected chest needs a walking distance");
        Require(targets.StartNavigation(far.Id) && targets.Preview == null, "background work during navigation");
    }

    private static void ResetCategory()
    {
        var targets = new NearbyTargets();
        targets.SetPlayer(default);
        var box = targets.Observe(new(targets.Scene, "box", 1), "宝箱", new(9,0,0),
            NearbyCategory.Interaction, NearbyKind.Chest)!;
        var shrine = targets.Observe(new(targets.Scene, "shrine", 1), "土地庙", new(12,0,0),
            NearbyCategory.Building, NearbyKind.Shrine)!;
        Require(targets.Browse(NearbyCategory.All, 1) == box && targets.StartNavigation(shrine.Id),
            "cannot set up independent scan and navigation");
        var route = targets.TakeRoute(shrine.Id, true)!.Value;
        var scan = targets.TakeRoutes(4, skipPinned: true).Single();
        targets.ResetBrowse();
        Require(targets.Selected == null && targets.Navigation == shrine && targets.IsPending(route) &&
            !targets.IsPending(scan) && !targets.ApplyRoute(scan.Id, RouteDistance.Verified(scan.Revision, 1)) &&
            targets.TakeRoutes(4).Count == 0, "category change kept pending work or cancelled a navigation task");
        var seen = new List<NearbyId>();
        targets.RefreshTracked(t => seen.Add(t.Id));
        Require(seen.SequenceEqual(new[] { shrine.Id }) &&
            targets.ApplyRoute(shrine.Id, RouteDistance.Verified(route.Revision, 15)) &&
            targets.Browse(NearbyCategory.Enemy, 1) == null && targets.Navigation == shrine &&
            targets.Browse(NearbyCategory.All, 1) == shrine, "scope reset lost navigation or retained a stale actor");
        Require(targets.Browse(NearbyCategory.Interaction, 1) == box && targets.Browse(NearbyCategory.All, 1) == shrine,
            "mixed category did not reset a still eligible row");
        targets.ResetBrowse();
        Require(targets.ReportProgress(route, 11) && targets.Navigation == shrine && targets.Selected == null,
            "changing category interrupted verified navigation progress");
    }

    private static void ScanBoundary()
    {
        var list = new NearbyTargets { Range = 25 };
        list.SetPlayer(default);
        var target = list.Observe(new NearbyId(list.Scene, "edge", 1), "宝箱", new WorldPoint(25,0,0),
            NearbyCategory.Interaction, NearbyKind.Chest)!;
        Require(list.Browse(target.Category, 1) == target && list.StartNavigation(target.Id), "boundary target missing");
        list.SetPlayer(new WorldPoint(-.1,0,0));
        Require(list.Selected == null && list.Navigation == target, "sub-threshold motion left an out-of-range selection");
        list.SetPlayer(default);
        list.StopNavigation();
        list.Browse(target.Category, 1);
        var pending = list.TakeRoutes(1).Single();
        list.PauseOrdering();
        Require(!list.IsPending(pending) && !list.ApplyRoute(target.Id, RouteDistance.Verified(pending.Revision, 25)),
            "idle sorting kept an in-flight background search alive");
        Require(list.Browse(target.Category, 1) == target && list.TakeRoutes(1).Count == 1,
            "resuming a cancelled background scan did not schedule fresh work");
    }

    private static void MovingDuringGuidanceSearch()
    {
        var list = new NearbyTargets();
        list.SetPlayer(default);
        var door = new NearbyId(list.Scene, "door", 1);
        NearbyTarget ObserveDoor(double x) => list.Observe(door, "小骊龙内大门", new(x, 0, 0),
            NearbyCategory.Interaction, NearbyKind.Mechanism, 2)!;
        var gate = ObserveDoor(60);
        var other = list.Observe(new(list.Scene, "chest", 1), "宝箱", new(6, 0, 0),
            NearbyCategory.Interaction, NearbyKind.Chest)!;
        list.Browse(gate.Category, 1);
        var scan = list.TakeRoutes(2).Single(q => q.Id == door);
        Require(list.StartNavigation(door), "could not pin a scanned door");
        list.SetPlayer(new(.5, 0, 0));
        Require(!list.IsPending(scan), "pinning an actor promoted an old scan query");

        var route = list.TakeRoute(door, true)!.Value;
        var background = list.TakeRoutes(2, skipPinned: true).Single();
        list.SetPlayer(new(1, 0, 0));
        list.SetPlayer(new(1.6, 0, .1));
        Require(list.IsPending(route) && !list.IsPending(background) && !list.Following(route) &&
            gate.Route.WalkingMetres == null && list.ApplyRoute(door, RouteDistance.Verified(route.Revision, 61.5)) &&
            list.Following(route), "walking interrupted a guidance search or published an unverified distance");

        var moved = list.TakeRoute(door, true)!.Value;
        ObserveDoor(60.15);
        list.SetPlayer(new(2.2, 0, .1));
        ObserveDoor(60.3);
        Require(!list.IsPending(moved), "player movement hid cumulative endpoint changes");
        var refresh = list.TakeRoute(door, true)!.Value;
        list.RefreshRoutes();
        Require(!list.IsPending(refresh), "manual refresh retained an old search");
        var previous = list.TakeRoute(door, true)!.Value;
        Require(list.StartNavigation(other.Id) && !list.ApplyRoute(door, RouteDistance.Verified(previous.Revision, 50)),
            "a previous destination accepted late guidance");
        var next = list.TakeRoute(other.Id, true)!.Value;
        list.Clear();
        Require(!list.IsPending(next) && !list.ApplyRoute(other.Id, RouteDistance.Verified(next.Revision, 4)),
            "a guidance search survived scene change");
    }

    private static void InteractionArrival()
    {
        var list = new NearbyTargets();
        list.SetPlayer(default);
        var door = new NearbyId(list.Scene, "gate", 1);
        NearbyTarget ObserveDoor(NearbyId id, bool ready, bool missing = false) =>
            list.Observe(id, "小骊龙内大门", new WorldPoint(1, 0, 0), NearbyCategory.Interaction,
                NearbyKind.Mechanism, 2, ready, missingItem: missing)!;
        var target = ObserveDoor(door, false);
        Require(list.StartNavigation(door), "could not navigate to the gate");
        var path = list.TakeRoute(door, true)!.Value;
        Require(list.ApplyRoute(door, RouteDistance.Verified(path.Revision, 1)), "could not bind gate route");
        ObserveDoor(new NearbyId(list.Scene, "other", 1), true);
        Require(list.InteractionArrivalCandidate == null && list.Following(path),
            "distance or a different gate was treated as an interaction");
        ObserveDoor(door, true);
        Require(list.InteractionArrivalCandidate == target && !list.Following(path),
            "the newly usable gate was lost when its old path was invalidated");
        var verified = list.TakeRoute(door, true)!.Value;
        Require(list.ApplyRoute(door, RouteDistance.Verified(verified.Revision, 0)) &&
            list.InteractionArrivalCandidate == null, "a current path requested a second stand check");
        ObserveDoor(door, true, true);
        Require(list.InteractionArrivalCandidate == null, "missing key permitted interaction arrival");
        ObserveDoor(door, true);
        list.StopNavigation();
        Require(list.InteractionArrivalCandidate == null, "cancelled navigation retained an arrival candidate");
    }

    private static void NavigationProgress()
    {
        var list = new NearbyTargets();
        list.SetPlayer(default);
        var id = new NearbyId(list.Scene, "chest", 1);
        var target = list.Observe(id, "宝箱", new WorldPoint(10, 0, 0), NearbyCategory.Interaction, NearbyKind.Chest)!;
        Require(list.Browse(target.Category, 1) == target && list.StartNavigation(id),
            "shared target was not accepted");
        int refreshes = 0;
        list.RefreshTracked(_ => ++refreshes);
        Require(refreshes == 1 && list.TakeRoutes(4, skipPinned: true).Count == 0, "shared actor refreshed or queued twice");
        var path = list.TakeRoute(id, true)!.Value;
        Require(!list.ReportProgress(path, 2) && list.IsPending(path) &&
            list.ApplyRoute(id, RouteDistance.Verified(path.Revision, 20)), "missing or premature navigation progress");
        list.SetPlayer(new WorldPoint(2, 0, 0));
        Require(list.ReportProgress(path, 18) && list.Navigation?.Route.WalkingMetres == 18 &&
            list.TakeRoutes(5, skipPinned: true).Count == 0,
            "walking did not update the shared remaining distance, or created a competing request");
        list.WithdrawProgress(path);
        Require(target.Route.WalkingMetres == null && list.Navigation == target, "failed next step retained verified distance");
        var blocked = list.TakeRoute(id, true)!.Value;
        Require(list.ApplyRoute(id, RouteDistance.Blocked(blocked.Revision)) && !list.ReportProgress(path, 1),
            "old progress reopened a blocked route");
        var newPath = list.TakeRoute(id, true)!.Value;
        Require(list.ApplyRoute(id, RouteDistance.Verified(newPath.Revision, 16)), "replan failed");
        list.WithdrawProgress(path);
        Require(!list.ReportProgress(path, 1) && list.ReportProgress(newPath, 15) &&
            list.Navigation?.Route.WalkingMetres == 15, "old follower retired or replaced a new route to the same actor");
        list.PauseTracking();
        Require(!list.ReportProgress(newPath, 4) && target.Route.WalkingMetres == null,
            "menu allowed stale progress to restore the last distance");
        list.StopNavigation();
        var independent = list.TakeRoute(id, true)!.Value;
        list.CancelRoute(independent);
        Require(!list.IsPending(independent) && list.Selected == target, "preemption dropped the selected actor");
        list.RefreshTracked(t => { ++refreshes; list.Remove(t.Id); });
        Require(refreshes == 2 && list.Navigation == null && list.Selected == null &&
            !list.ApplyRoute(id, RouteDistance.Verified(independent.Revision, 1)),
            "removal during refresh revisited a dead actor or accepted late work");
    }
}
