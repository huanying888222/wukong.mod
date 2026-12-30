using System.Linq;
using WkAccess.Core.Exploration;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class MapJourneyChecks
{
    private static StoryStation Station(string id) => StoryCatalog.Default.Stations.Single(s => s.Id == id);

    private static void GuideAfterExit(string save)
    {
        var station = Station("c2-main-princes");
        var goal = station.Objective!;
        var trip = new MapJourney(station, save, 0);
        var shrine = new TravelPoint(2002,20,20,"村口","黄风岭","沙门村");
        Require(trip.Next(24,false,true,out var step)==JourneyLeg.Passage && step?.InteractionId==2033 &&
            !trip.CanGuide(24,goal) && !trip.CanGuide(20,step!), "a map exit became a shrine shortcut");
        Require(trip.Next(20,false,true,out step)==JourneyLeg.Objective && step==goal &&
            trip.CanGuide(20,goal), "missing native actor after leaving the dragon map");
        Require(!trip.TakeGuide(20,goal,null,null) &&
            !trip.TakeGuide(20,goal,new TravelPoint(2002,10,10,"村口","其他地图","同名"),null) &&
            !trip.TakeGuide(20,goal,new TravelPoint(2009,20,20,"村口","黄风岭","同名"),null) &&
            !trip.TakeGuide(20,goal,shrine,2002) && !trip.UsedGuide, "unconfirmed or current shrine");
        Require(trip.TakeGuide(20,goal,shrine,null) && trip.UsedGuide &&
            trip.Next(20,false,true,out step)==JourneyLeg.Objective && step==goal &&
            !trip.TakeGuide(20,goal,shrine,null) && trip.Goal.Id==station.Id,
            "guide loop or shrine substituted for the final objective");
        var dragon = new MapJourney(Station("c2-side-black-loong"),save,0);
        Require(!dragon.CanGuide(24,dragon.Station.Objective!) &&
            !new MapJourney(new StoryStation("c2-main-princes",2,"main",20,2002,"同名",""),save,0)
                .CanGuide(20,goal), "guide used an unverified station or a different map");
    }

    private static void SpiritJourneys(string save)
    {
        static StoryStation Spirit(int item) => CollectionCatalog.Default.Find("collection:Spirit:"+item)!.Anchor;
        var prince = Spirit(8063).Objective!;
        Require(!prince.MatchesSpirit(202501,202501,null,null) &&
            !prince.MatchesSpirit(202501,202501,false,false) &&
            !prince.MatchesSpirit(202501,202501,false,true) &&
            !prince.MatchesSpirit(202501,202501,true,null) &&
            !prince.MatchesSpirit(202401,202501,true,false) &&
            !prince.MatchesSpirit(202501,202401,true,true) &&
            prince.MatchesSpirit(202501,202501,true,false) &&
            prince.MatchesSpirit(202501,202501,true,true),
            "prince navigation changed targets with the drop phase or accepted stale data");
        var captain = Spirit(8036).Objective!;
        Require(captain.MatchesSpirit(401501,401501,false,true) &&
            !captain.MatchesSpirit(400301,401501,false,true) &&
            !captain.MatchesSpirit(401501,401501,true,false), "unrelated drop gate changed");

        foreach (var (item,map,shrine) in new[] { (8063,20,2002), (8036,50,5005) })
        {
            var goal = Spirit(item);
            var trip = new MapJourney(goal,save,0);
            var point = new TravelPoint(shrine,map,map,"庙","地图","区域");
            var other = new TravelPoint(shrine+1,map,map,"邻庙","地图","区域");
            var wrongMap = new TravelPoint(shrine,10,map,"庙","地图","区域");
            var wrongGroup = new TravelPoint(shrine,map,10,"庙","地图","区域");
            Require(!goal.HasAnchor && trip.Landing(null,ShrinePreference.Time) == null &&
                trip.Landing(new[]{other,wrongMap},ShrinePreference.Time) == null &&
                trip.Landing(new[]{wrongGroup},ShrinePreference.Time) == null &&
                trip.Landing(new[]{point,point},ShrinePreference.Time) == null &&
                trip.Landing(new[]{point},ShrinePreference.WalkOnly) == null &&
                trip.Crossing(10,new[]{other,point},ShrinePreference.Time,out var destination) == null &&
                destination == point && trip.TransferRequest().Station == goal &&
                trip.Next(map,false,true,out var step) == JourneyLeg.Objective && step == goal.Objective,
                "spirit transfer used an unavailable shrine or replaced the requested encounter");
        }
        var shrines = new[] {new TravelPoint(5005,50,50,"谷口","火焰山","丹灶谷"),
            new TravelPoint(2002,20,20,"村口","黄风岭","沙门村")};
        Require(new MapJourney(Spirit(8037),save,0).Landing(shrines,ShrinePreference.Time) == null,
            "vanguard borrowed the captain's shrine");
    }

    public static void Run(string save, string recycled)
    {
        SpiritJourneys(save);
        GuideAfterExit(save);
        using var transfers = new System.IO.StreamReader(typeof(MapJourney).Assembly.GetManifestResourceStream(
            "WkAccess.transfers-21393610.tsv")!);
        Require(transfers.ReadLine()=="map\tidentity\tshrines","transfer schema");
        var catalog = CollectionCatalog.Default;
        var places = catalog.Items.Where(x=>x.Kind is CollectionKind.Chest or CollectionKind.Harvest)
            .Select(x=>x.Anchor).Concat(catalog.Items.SelectMany(catalog.Sources)
                .Select(s=>s.Target).Where(s=>s.Objective?.SourceBattleId>0).Distinct())
            .ToDictionary(s=>(s.MapId,s.Objective!.Identity));
        int linked = 0, pairs = 0, opponents = 0, opponentPairs = 0;
        while (transfers.ReadLine() is string row)
        {
            var values = row.Split('\t');
            int map = int.Parse(values[0]);
            var goal = places[(map,values[1])];
            var trip = new MapJourney(goal,save,0);
            var allowed = values[2].Split(',').Select(id=>new TravelPoint(int.Parse(id),map,map,"test","map","area")).ToArray();
            if (goal.Objective!.SourceBattleId>0) { ++opponents; opponentPairs+=allowed.Length; }
            else { ++linked; pairs+=allowed.Length; }
            Require(!goal.HasAnchor && map==trip.FinalMap && trip.Landing(allowed,ShrinePreference.WalkOnly)==null,
                "surface links replaced an objective or ignored walk-only");
            for (int i=0;i<allowed.Length;++i)
            {
                Require(trip.Landing(allowed.Skip(i).Reverse().ToArray(),ShrinePreference.Time)?.Id==allowed[i].Id,
                    "surface transfer depended on list order or ignored revocation");
            }
        }
        Require(opponents==461 && opponentPairs==647,"missing enemy source transfers from verified capsule projections");
        Require(linked==286 && pairs==391,"missing collection transfers from verified game surfaces");
        var mei = new MapJourney(Station("c6-side-mei"),save,0);
        var mural = new MapJourney(Station("c4-side-valley"),save,0);
        var pagoda = new MapJourney(Station("c6-side-return"),save,0);
        var temple = new MapJourney(Station("c3-side-pagoda"),save,0);
        var availablePoints = new[] {new TravelPoint(3011,30,30,"a","b","c"),
            new TravelPoint(9202,92,30,"d","e","f")};
        Require(mei.Crossing(20,availablePoints,ShrinePreference.Time,out var via)==null &&
            via?.Id==9202 && mei.AcceptsLandingMap(92) && !mei.AcceptsLandingMap(40) &&
            mei.Crossing(30,null,ShrinePreference.Time,out _)?.InteractionId==9202 &&
            mei.Crossing(92,availablePoints,ShrinePreference.Time,out _)?.InteractionId==9200 &&
            mei.Next(62,false,true,out _)!=JourneyLeg.Transfer &&
            mural.Crossing(40,null,ShrinePreference.WalkOnly,out _)?.InteractionId==9203 &&
            pagoda.Crossing(30,null,ShrinePreference.WalkOnly,out _)?.InteractionId==9202 &&
            temple.Crossing(92,null,ShrinePreference.WalkOnly,out _)?.InteractionId==9204,
            "verified one-way interaction stages");
        var black = new MapJourney(Station("c2-collect-black-loong"), save, 0);
        var gates = black.Passage!;
        var steps = new[] { gates.Barrier, gates.Entrance, gates.Exit };
        Require(black.Goal.Id == "c2-collect-black-loong" && black.Dragon && black.ApproachMap == 20 &&
            black.FinalMap == 24 && black.Matches(save,0) && !black.Matches(save,1) && !black.Matches(recycled,0) &&
            steps.Select(s => s.InteractionId).SequenceEqual(new[] {2031,2032,2033}) &&
            steps.All(s => s.Kind == ObjectiveKind.Passage && ReaderChecks.Labels.ContainsKey(s.Name)),
            "black loong save or passage identity");
        Require(black.Next(0,false,true,out _) == JourneyLeg.Wait &&
            black.Next(10,false,true,out var outside) == JourneyLeg.Transfer && outside == null &&
            black.Next(20,false,false,out _) == JourneyLeg.Wait &&
            black.Next(20,false,true,out var step) == JourneyLeg.Passage && step == gates.Barrier &&
            black.Next(20,false,true,out step) == JourneyLeg.Passage && step == gates.Barrier,
            "travel, arrival or control loss skipped the barrier");
        var unrelated = new TravelPoint(2009, 10, 10, "甲", "甲", "甲");
        var fallback = new TravelPoint(2011, 20, 20, "乙", "乙", "乙");
        var preferred = new TravelPoint(2009, 20, 20, "丙", "丙", "丙");
        Require(black.NeedsLocalTransfer(20,2011) && black.NeedsLocalTransfer(20,null) &&
            !black.NeedsLocalTransfer(20,2009) && !black.NeedsLocalTransfer(24,null) &&
            !black.NeedsLocalTransfer(10,null), "same chapter shrine transfer skipped or repeated");
        var list = new[] { unrelated, fallback, preferred };
        Require(black.Landing(null,ShrinePreference.Time) == null &&
            black.Landing(list,ShrinePreference.WalkOnly) == null &&
            black.Landing(new[] {unrelated},ShrinePreference.LessWalking) == null &&
            black.Landing(new[] {unrelated, fallback},ShrinePreference.Time) == null &&
            black.Landing(new[] {preferred, preferred},ShrinePreference.Time) == null &&
            black.Landing(list,ShrinePreference.Time) == preferred &&
            black.TransferRequest().Station == black.Station && black.TransferRequest().Operation == StoryOperation.ViaShrine,
            "landing was guessed, lost the final goal or ignored preference");
        black.Observe(20,true,20220011);
        black.Observe(10,false,20220011);
        black.Observe(20,false,20220012);
        Require(!black.Open && !black.Victory, "wrong event opened the barrier");
        black.Observe(20,false,20220011);
        Require(black.Next(20,false,true,out step) == JourneyLeg.Passage && step == gates.Entrance &&
            black.Next(24,false,false,out step) == JourneyLeg.Wait && step == null &&
            black.Next(24,false,true,out step) == JourneyLeg.Objective && step!.Accepts(24,302501),
            "native barrier, landing and boss did not remain separate");
        black.Observe(24,false,killed:390101);
        black.Observe(24,true,killed:302501);
        black.Observe(20,false,killed:302501);
        Require(black.Next(24,true,true,out step) == JourneyLeg.Wait && step == null &&
            black.Next(24,false,true,out _) == JourneyLeg.Objective && black.NextCollection() == null &&
            !black.VerifyChest, "combat end or unrelated kill became a victory");
        black.Observe(24,false,killed:302501);
        Require(black.Next(24,true,true,out _) == JourneyLeg.Wait &&
            black.Next(24,false,true,out step) == JourneyLeg.Reward && step == gates.Chest &&
            step!.Accepts(24,"1688597575162-6050e2c241f7a9484e3847bad0104ccd-BPO_TreasureBox_08_C_3") &&
            black.Next(20,false,true,out step) == JourneyLeg.Passage && step == gates.Entrance &&
            black.Next(24,false,true,out step) == JourneyLeg.Reward && step == gates.Chest,
            "reward without safe control or wrong chest");
        string guid = gates.Chest!.Identity;
        Require(!black.ConfirmChest(24,guid,false,false) && !black.ConfirmChest(20,guid,true,false) &&
            !black.ConfirmChest(24,"other",true,false) && !black.ConfirmChest(24,guid,true,true) &&
            black.NextCollection() == null && black.ConfirmChest(24,guid,true,false),
            "unconfirmed or unrelated chest advanced the guide");
        var forge = new MapJourney(black.NextCollection()!,save,0);
        Require(forge.Station.Id == "c2-collect-loong-forge" &&
            forge.Next(24,false,true,out step) == JourneyLeg.Passage && step == gates.Exit &&
            forge.Next(20,false,true,out step) == JourneyLeg.Anchor && step == null && forge.Station.ShrineId == 2009,
            "forge needs the inside exit and a shrine, never an invented actor");

        var red = new MapJourney(Station("c2-collect-red-loong"),save,0);
        Require(red.Next(10,false,true,out step) == JourneyLeg.Passage && step?.InteractionId == 1021,
            "red loong barrier");
        red.Observe(10,false,barrierUsed:true);
        Require(red.Next(10,false,true,out step) == JourneyLeg.Passage && step?.InteractionId == 1022 &&
            red.Next(12,false,true,out step) == JourneyLeg.Objective && step!.Accepts(12,390101),
            "red loong passage or landing");
        red.Observe(12,false,10210042);
        Require(red.Next(12,false,true,out step) == JourneyLeg.Reward && step?.Kind == ObjectiveKind.Chest &&
            red.ConfirmChest(12,step!.Identity,true,false) && red.NextCollection() == black.Station &&
            black.Next(12,false,true,out step) == JourneyLeg.Passage && step == red.Passage!.Exit &&
            step!.Identity != red.Passage.Entrance.Identity, "two directions of the waterfall were conflated");
        var side = new MapJourney(Station("c2-side-black-loong"),save,0);
        side.Observe(24,false,20220013);
        Require(side.VerifyChest && side.ConfirmChest(24,guid,true,false) && side.NextCollection() == null,
            "side quest switched tracks");
        var box = new MapJourney(CollectionCatalog.Default.Find("collection:Chest:"+gates.Chest!.Identity)!.Anchor,save,0);
        Require(box.Next(20,false,true,out step) == JourneyLeg.Passage && step == gates.Barrier &&
            box.Next(24,false,true,out step) == JourneyLeg.Objective && step == gates.Chest &&
            !box.Dragon && box.NextCollection() == null, "direct chest became a boss quest");

        foreach (var row in StoryCatalog.Default.Stations.Concat(CollectionCatalog.Default.Items.Select(x => x.Anchor)))
        {
            if (row.Objective is not { } actual) continue;
            var trip = new MapJourney(row, save, 1);
            Require(trip.Next(999,false,true,out step) == JourneyLeg.Transfer && step == null &&
                trip.Next(actual.Level,false,true,out step) == JourneyLeg.Objective && step == actual &&
                trip.Next(actual.Level,true,true,out step) == JourneyLeg.Wait && step == null,
                "lost or replaced final identity " + row.Id);
        }
    }
}
