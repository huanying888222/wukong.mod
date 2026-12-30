using WkAccess.Core.Exploration;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class CollectionProgressChecks
{
    internal static void Run()
    {
        var catalog = CollectionCatalog.Default;
        CollectionItem Item(string key) => catalog.Find("collection:" + key)!;
        var copies = catalog.Items.Where(x => x.RequiresCopies).ToArray();
        Require(copies.Length == 69 && copies.Count(x => x.Kind == CollectionKind.Trinket && x.Cap == 3) == 21 &&
            copies.Count(x => x.Kind == CollectionKind.Soak && x.Cap == 3) == 12,
            "stack capacities and collectible quotas were confused");
        var cat = Item("Trinket:16002");
        var tiger = Item("Soak:2309");
        var first = new CollectionFacts { HaveBag = true };
        first.AddInstance(16002);
        first.AddStack(2309, 1, 1);
        first.EvaluateStory();
        Require(first.Inspect(cat) is { Known: true, Done: false, Count: 1 } &&
            first.Inspect(tiger) is { Known: true, Done: false, Count: 2 },
            "one copy or a previously opened source completed a multi-cycle item");
        var next = new CollectionFacts { HaveBag = true };
        next.History.Add(16002);
        Require(next.Inspect(cat) is { Known: true, Done: false, Count: 0 },
            "a discovery record became inventory");
        for (int i = 0; i < 3; i++) next.AddInstance(16002);
        next.AddStack(2309, 1, 2);
        Require(next.Inspect(cat) is { Done: true, Count: 3 } && next.Inspect(tiger) is { Done: true, Count: 3 } &&
            first.Inspect(cat).Done == false, "a completed stack failed to advance or leaked into another snapshot");
        next.AddStack(2309, -1, 0);
        Require(next.Inspect(tiger) is { Known: true, Done: null, Count: null },
            "an unreadable inventory became a completed quota");
        var single = Item("Trinket:16004");
        first.AddInstance(16004);
        Require(first.Inspect(single).Done == true, "single-copy collectible stayed incomplete");

        var vine = Item("Material:1999");
        var places = catalog.Sources(vine);
        first.AddStack(1999, 1, 0);
        foreach (var place in places) first.Harvest[place.Item!.Id] = true;
        var outstanding = places.Last().Item!.Id;
        first.Harvest[outstanding] = false;
        Require(first.MaterialComplete(vine, places) == false, "a single vine completed uncollected sites");
        first.Harvest.Remove(outstanding);
        Require(first.MaterialComplete(vine, places) == null, "missing site data became clearance");
        first.Harvest[outstanding] = true;
        first.Inventory[1999] = 0;
        Require(first.MaterialComplete(vine, places) == true, "spending crafting materials reset completed locations");
        var worm = Item("Material:1998");
        var sources = CollectionEvidence.All.Where(e => e.Owner == worm.Key)
            .Select(e => new CollectionSource(null, worm.Anchor, "", e)).ToArray();
        foreach (var site in sources)
        {
            var evidence = site.Evidence!;
            if (evidence.Kind == EvidenceKind.Jar) first.Broken[evidence.Identity] = true;
            else first.Stock[(evidence.Number,evidence.Code)] = 0;
        }
        first.Stock[(2501,250110)] = 1;
        Require(sources.Length == 12 && first.MaterialComplete(worm, sources) == false,
            "unbought shop stock disappeared after breaking every jar");
        first.Stock[(2501,250110)] = 0;
        Require(first.MaterialComplete(worm, sources) == true, "all confirmed worm locations did not complete");

        var wine = new CollectionFacts { HaveBag = true };
        wine.AddInstance(2003);
        wine.AddInstance(18010);
        wine.RecordUpgrades(new[] { (2001,2000,1,2002), (2002,2000,2,2003), (2003,2000,3,2004),
            (2004,2000,4,2005), (2010,3000,1,2008), (18005,1000,5,18006), (18006,1000,6,18010),
            (18010,1000,7,0), (18016,2000,1,18008) });
        Require(wine.Inspect(Item("Wine:2001")) is { Done: true, Count: 0 } &&
            wine.Inspect(Item("Wine:2002")) is { Done: true, Count: 0 } &&
            wine.Inspect(Item("Wine:2003")) is { Done: true, Count: 1 } &&
            wine.Inspect(Item("Wine:2004")).Done != true && wine.Inspect(Item("Wine:2010")).Done != true,
            "wine upgrades hid earlier stages or invented ownership of later stages");
        Require(wine.Inspect(Item("Gourd:18005")) is { Done: true, Count: 0 } &&
            wine.Inspect(Item("Gourd:18006")) is { Done: true, Count: 0 } &&
            wine.Inspect(Item("Gourd:18016")).Done != true,
            "the final gourd upgrade lost earlier stages or credited a different chain");
        var boss = new CollectionFacts();
        boss.Defeated["UGuid.LYS.TuiSeng.P1"] = true;
        boss.EvaluateStory();
        Require(boss.Story["c3-side-monk"] is { Discovered: true, Completed: null },
            "one stage counted as final victory");
        boss.Defeated["UGuid.LYS.TuiSeng.P2"] = true;
        boss.EvaluateStory();
        Require(boss.Story["c3-side-monk"].Completed == true, "all confirmed boss phases stayed incomplete");
    }
}
