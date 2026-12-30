using System;
using System.IO;
using System.Linq;
using WkAccess.Core.Exploration;
using WkAccess.Core.Input;
using static WkAccess.Checks.GestureChecks;
using static WkAccess.Core.Input.RouteAction;

namespace WkAccess.Checks;

internal static class CollectionChecks
{
    private static CollectionCatalog Catalog => CollectionCatalog.Default;
    private static CollectionItem Item(CollectionKind kind, string id) =>
        Catalog.Items.Single(x => x.Kind == kind && x.Id == id);

    internal static string OpenItem(CollectionBook book, CollectionItem owner, bool completed = false,
        int? chapter = null, string? region = null)
    {
        string Press(RouteAction action)
        {
            var text = book.Handle(action, out var request);
            Require(request == null, "browsing started navigation");
            return text ?? "";
        }
        void Choose(string name)
        {
            string current = Press(Confirm);
            for (int i = 0; i < 64; ++i)
            {
                if (current.Split('\n')[0] == name) return;
                current = Press(Next);
            }
            throw new InvalidOperationException($"Missing branch {owner.Key} / {name}");
        }
        var labels = ReaderChecks.Labels;
        book.Open();
        if (completed) Press(Next);
        Choose(labels["collect." + owner.Kind]);
        int number = chapter ?? owner.Chapter;
        Choose(number == 0 ? labels["collect.noChapter"] : string.Format(labels["collect.chapter"], number));
        Choose(region ?? (string.IsNullOrWhiteSpace(owner.Region) ? labels["collect.noArea"] : owner.Region));
        string line = Press(Confirm);
        for (int i = 0; i < Catalog.Items.Count; i++)
        {
            if (ReferenceEquals(book.Selected, owner)) return line;
            line = Press(Next);
        }
        throw new InvalidOperationException($"Missing item {owner.Key} / {number} / {region ?? owner.Region}");
    }

    // Walk real menu edges to catch lost rows without assuming where their sources are.
    private static void SweepCatalog(CollectionBook book)
    {
        var pending = new System.Collections.Generic.HashSet<string>();
        var complete = new System.Collections.Generic.HashSet<string>();
        void Press(RouteAction action)
        {
            book.Handle(action, out var request);
            Require(request == null, "catalog traversal emitted an operation");
        }
        void Visit(int depth, System.Collections.Generic.HashSet<string> seen)
        {
            Press(Confirm);
            var names = new System.Collections.Generic.HashSet<string>();
            while (names.Add(depth == 4 ? book.Selected!.Key : book.Line()))
            {
                Require(names.Count <= Catalog.Items.Count, "menu did not cycle");
                if (depth == 4) seen.Add(book.Selected!.Key);
                else Visit(depth + 1, seen);
                Press(Next);
            }
            Press(Back);
        }
        book.Open();
        Visit(1, pending);
        Press(Next);
        Visit(1, complete);
        Require(!pending.Overlaps(complete) && pending.Count + complete.Count == Catalog.Items.Count,
            "item appears in both status groups or no longer has a chapter or region");
        book.Close();
    }

    private static void Survey()
    {
        var rows=CollectionEvidence.All;
        var jars=rows.Where(r=>r.Kind==EvidenceKind.Jar).ToArray();
        var bosses=rows.Where(r=>r.Kind==EvidenceKind.Guardian).ToArray();
        Require(jars.Length==9 && jars.Select(e=>e.Identity).Distinct().Count()==9 &&
            rows.Count(e=>e.Kind==EvidenceKind.JarRule)==9 && CollectionEvidence.IsJarReward(1001) &&
            !CollectionEvidence.IsJarReward(1),"jar source must match its registered drops");
        Require(bosses.Length==4 && bosses.All(b=>Catalog.Find("collection:Chest:"+b.Identity)!=null),
            "reward containers lost their own identities");
        Require(rows.Where(e=>e.Owner!="").All(e=>Catalog.Find(e.Owner)!=null),"orphan source");
        var facts=new CollectionFacts { CurrentMap=10,HaveBag=true,HaveProgress=true,
            Player=new WkAccess.Core.Navigation.WorldPoint(0,0,0) };
        var local=Catalog.Items.Where(i=>i.Kind==CollectionKind.Chest && i.Anchor.MapId==10).Take(3).ToArray();
        for (int i=0;i<local.Length;i++)
        {
            facts.Live[local[i].Id]=new WkAccess.Core.Navigation.WorldPoint(3-i,0,0);
            facts.Containers[local[i].Id]=new CollectState(i==2,i==2);
        }
        var guard=bosses.Single(b=>b.Map==12);
        facts.Quests[guard.Stage]=true;
        facts.Containers[guard.Identity]=new CollectState(false,false);
        facts.Quests[103]=true;
        facts.Quests[1001201]=true;
        facts.Quests[2222003]=false;
        facts.Cards.Add(rows.First(e=>e.Kind==EvidenceKind.Card && e.Identity=="103701").Code);
        facts.Meditated.Add(2004);
        facts.AddInstance(16002);
        facts.AddStack(1998,1,0);
        var fresh=jars.Single(j=>j.Map==10);
        facts.Broken[fresh.Identity]=false;
        facts.Broken[jars.Single(j=>j.Map==20).Identity]=true;
        facts.Stock[(2501,250110)]=0;
        facts.EvaluateStory();
        Require(facts.Story.Count==StoryCatalog.Default.Stations.Count &&
            facts.Story["c1-main-bear"] is {Discovered:true,Completed:true} &&
            facts.Story["c1-main-king"] is {Discovered:true,Completed:null} &&
            facts.Story["c1-side-first-bell"] is {Discovered:true,Completed:true} &&
            facts.Story["c2-side-horse"] is {Discovered:true,Completed:false} &&
            facts.Story["c2-main-tiger"] is {Discovered:true,Completed:null},
            "victory, card discovery and incidental meditation must be distinct");
        var browser=new StoryBrowser(ReaderChecks.Labels);
        browser.UpdateSnapshot(facts);
        Require(browser.Open().StartsWith("未完成") && browser.Handle(Next,out _)!.StartsWith("已完成") &&
            browser.Handle(Next,out _)!.Contains("状态未知"), "story statuses or unknown summary");
        Require(browser.Handle(Confirm,out _)!.Contains("站") &&
            browser.Handle(Confirm,out _)!.Contains("站"),"missing chapter or route statistics");
        var book=new CollectionBook(ReaderChecks.Labels);
        book.Update(facts);
        string Read(RouteAction act)
        {
            var result=book.Handle(act,out var request);
            Require(request==null,"browsing created a request");
            return result??"";
        }
        SweepCatalog(book);
        OpenItem(book,local[1]);
        string first=Read(First);
        Require(first.Contains("直距2米") && first.Contains("附近") && Read(Next).Contains("直距3米"),
            "closed visible chests should precede unloaded chests and sort by distance");
        string boss=OpenItem(book, Item(CollectionKind.Chest,guard.Identity));
        Require(boss.Contains("赤髯龙已击败") && boss.Contains("奖励未领取"),"boss death opened a chest");
        book.Open();
        string quota=Read(Confirm);
        for (int i=0;i<14 && !quota.StartsWith("珍玩");++i) quota=Read(Next);
        Require(quota.Contains("图鉴收齐1/40") && quota.Contains("数量收齐0/40"),"two completion totals");
        var beads=Item(CollectionKind.Trinket,"16002");
        Require(OpenItem(book,beads,chapter:1,region:"黑风山").Contains("猫睛宝串，已获得1个，还差2个"),
            "one copy was classified as complete");
        Require(Read(Confirm).Contains("幽魂"),"one copy suppressed source");
        var worm=Item(CollectionKind.Material,"1998");
        OpenItem(book,worm,chapter:1,region:"黑风山");
        Require(Read(Confirm).Contains("酒坛未打破"),
            "a carried worm must not mark any other jar or shop as cleared");
        Read(Confirm);Read(Next);Read(Next);
        book.Handle(Confirm,out var action);
        Require(action is {Operation:StoryOperation.AutoWalk} &&
            action.Station.Objective is {Kind:ObjectiveKind.Destructible} goal &&
            goal.Accepts(10,fresh.Identity) && !goal.Accepts(20,fresh.Identity),"wrong source request");
        OpenItem(book,worm,chapter:2,region:"黄风岭");
        Require(Read(Confirm).Contains("已打破"),"used source missing from incomplete material");
        Require(Read(Confirm)==ReaderChecks.Labels["collect.source.ended"],"consumed site still routable");
        foreach (var byArea in jars.Where(j=>CollectionEvidence.Maps[j.Map].Code==4).GroupBy(j=>j.Map))
        {
            var material=OpenItem(book,worm,chapter:4,region:CollectionEvidence.Maps[byArea.Key].Name);
            Require(material.Contains($"{byArea.Count()}处来源") && Read(Confirm).Contains("第4回") &&
                Read(Last).Contains("第4回"),"wrong map or chapter in local sources");
        }
        facts.AddInstance(16002);
        facts.AddInstance(16002);
        book.Update(facts);
        Require(OpenItem(book,beads,completed:true,chapter:1,region:"黑风山").Contains("数量已收齐"),
            "copy quota did not migrate to completed after refresh");
    }

    public static void Places()
    {
        Survey();
        Require(Catalog.Items.Count == 996 && Catalog.Items.Select(x => x.Key).Distinct().Count() == 996 &&
            Catalog.Items.Count(x => x.Kind == CollectionKind.Harvest) == 451,
            "embedded catalog unavailable, truncated or duplicate");
        Require(Catalog.Items.Count(x => x.Kind == CollectionKind.Chest) == 176 &&
            Catalog.Items.Count(x => x.Kind == CollectionKind.Meditation) == 24, "container totals");
        var coffin = Catalog.Items.Single(x => x.Flags == "special");
        Require(CollectState.Container(coffin.Id, 1, 201002).Done == true &&
            CollectState.Container(coffin.Id, 1, 201001).Done == null &&
            CollectState.Container(coffin.Id, 2, 201002).Done == null &&
            CollectState.Container("1656338971107-49ab82354b36f2140763148d24cefa9e-HFM_Coffin_C_1", 1, 201002).Done == null &&
            CollectState.Container("ordinary", 1, 201002).Done == null &&
            CollectState.Container("ordinary", 3, 0).Done == true &&
            CollectState.Container("ordinary", 2, 0).Done == false, "container group or stage");
        var facts = new CollectionFacts();
        var spot = Item(CollectionKind.Meditation, "1006");
        Require(facts.Inspect(spot).Done == null && facts.Inspect(coffin).Done == null, "missing data inferred");
        facts.HaveProgress = true;
        Require(facts.Inspect(spot).Done == false, "complete list without meditation");
        facts.UnlockedMeditations.Add(1006);
        Require(facts.Inspect(spot) is { Known: true, Done: false }, "previous cycle unlock counted as an award");
        facts.Meditated.Add(1006);
        Require(facts.Inspect(spot).Done == true, "real meditation not counted");
        facts.Meditated.Clear();
        Require(facts.Inspect(spot) is { Known: true, Done: false }, "new cycle inherited a meditation award");
        facts.HaveProgress = false;
        Require(facts.Inspect(spot) is { Known: false, Done: null }, "stale unlock survived progress loss");
    }

    public static void Items()
    {
        CollectionProgressChecks.Run();
        var facts = new CollectionFacts { HaveBag = true };
        var vine = Item(CollectionKind.Material, "1999");
        var mixed = new CollectionFacts { HaveBag = true, HaveGarden = true };
        mixed.AddStack(1999, 2, 1);
        mixed.AddStack(8011, -1, 0);
        mixed.AddStack(6001, 0, 0);
        Require(mixed.Inspect(vine) is { Done: true, Count: 3 } &&
            mixed.Inspect(Item(CollectionKind.Seed, "6001")) is { Done: true, Count: 0 },
            "one bad stack discarded unrelated stock or seed receipt");
        var family = Item(CollectionKind.Spirit, "8011");
        Require(mixed.Inspect(family) is { Done: null, Count: null }, "invalid stack reported as zero");
        mixed.AddStack(8111, 1, 0);
        mixed.AddStack(8011, 0, 0);
        Require(mixed.Inspect(family) is { Done: true, Count: null }, "partial family lost evidence or invented a total");
        mixed.AddStack(1999, long.MaxValue, 0);
        Require(mixed.Inspect(vine) is { Done: true, Count: null }, "overflow changed history");
        Require(facts.Inspect(vine).Done == null && facts.Inspect(vine).Count == 0, "no stock inferred missing history");
        facts.Inventory[1999] = 3;
        Require(facts.Inspect(vine).Done == true && facts.Inspect(vine).Count == 3, "owned material");
        facts.History.Add(1999);
        facts.Inventory[1999] = 0;
        Require(facts.Inspect(vine).Done == true && facts.Inspect(vine).Count == 0, "spent material lost history");
        facts.History.Clear();
        facts.BagRecords.Add(1999);
        Require(facts.Inspect(vine).Done == null, "seed receipt rule applied to zero-stock materials");
        facts.Learned.Add(5001);
        var transform = Item(CollectionKind.Transformation, "5001");
        Require(facts.Inspect(transform).Done == null, "unverified spell list");
        facts.HaveProgress = true;
        Require(facts.Inspect(transform).Done == true, "transformation not learned");
        foreach (CollectionKind kind in Enum.GetValues<CollectionKind>())
            Require(Catalog.Items.Any(x => x.Kind == kind) && ReaderChecks.Labels.ContainsKey("collect." + kind), kind.ToString());
    }

    public static void Sources()
    {
        SourceSelection();
        var seeds = Catalog.Items.Where(i => i.Kind == CollectionKind.Seed).ToArray();
        var spirits = Catalog.Items.Where(i => i.Kind == CollectionKind.Spirit).ToArray();
        Require(seeds.Length == 12 && spirits.Length == 54, "seed or spirit coverage");
        Require(Catalog.Items.Count(x => x.Anchor.Objective != null) == 790 &&
            Catalog.Items.All(x => !x.Anchor.HasAnchor && (x.Anchor.Objective is { } goal
                ? goal.Level == x.Anchor.MapId && x.Chapter > 0
                : x.Anchor.MapId == 0 ? x.Chapter == 0 && (x.Source.Length>0) == (Catalog.Sources(x).Count==0)
                : x.Chapter > 0 && x.Source.Length > 0 && Catalog.Sources(x).Count == 1 &&
                  Catalog.Sources(x)[0].Target.Chapter == x.Chapter && Catalog.Sources(x)[0].Target.MapId == x.Anchor.MapId)),
            "unverified collection position or source");
        FirstDaoistEncounter();
        var tear = Item(CollectionKind.Soak,"2303").Anchor.Objective!;
        Require(tear.AcceptsReward(30,3034,3012) && !tear.AcceptsReward(30,3034,3013) &&
            !tear.AcceptsReward(30,3033,3012) && !tear.AcceptsReward(31,3034,3012) &&
            !tear.Accepts(30,"3034:3012"), "turtle tear trigger confused with a controller or unrelated interaction");
        Require(spirits.Count(x => x.Anchor.Objective?.Kind == ObjectiveKind.Spirit) == 50 &&
            spirits.Count(x => x.Anchor.Objective?.Kind == ObjectiveKind.Pickup) == 2 &&
            Item(CollectionKind.Spirit, "8042").Anchor.Objective?.Kind == ObjectiveKind.Harvest &&
            Item(CollectionKind.Spirit, "8022").Anchor.Objective?.Name == "黄眉",
            "direct dropper confused with a pickup, harvest encounter or chapter award");
        var assassin = Item(CollectionKind.Spirit, "8061").Anchor.Objective!;
        Require(assassin.VigourDropId == 100101 && assassin.Accepts(10,100102) &&
            !assassin.Accepts(10,100101) && !assassin.Accepts(20,100102), "ordinary wolf mistaken for spirit source");
        Require(Item(CollectionKind.Wine, "2010").Anchor.Objective?.Accepts(20,224) == true &&
            Item(CollectionKind.Wine, "2009").Anchor.Objective?.Accepts(30,225) == true,
            "wine spawner confused with a spawned collection");
        for (int i = 1; i <= 4; i++)
        {
            var owned = new CollectionFacts { HaveBag = true };
            owned.Inventory[10500+i] = 1;
            var common = Item(CollectionKind.Gear,(10500+i).ToString());
            var legendary = Item(CollectionKind.Gear,(12000+i).ToString());
            Require(common.Anchor.Objective?.Kind == ObjectiveKind.Chest &&
                legendary.Anchor.Objective?.Kind is ObjectiveKind.Scene or ObjectiveKind.Unit &&
                owned.Inspect(common).Done == true && owned.Inspect(legendary).Done == null,
                "ownership of the starting-area armor unlocked a chapter task reward");
        }
        foreach (var row in seeds.Concat(spirits))
            Require(Catalog.Find(row.Key)?.Anchor is { HasAnchor:false, ShrineId:0 }, "unverified map anchor " + row.Key);
        var facts = new CollectionFacts { HaveBag = true };
        facts.Inventory[3216] = 99;
        var seed = Item(CollectionKind.Seed, "6001");
        var damaged = new CollectionFacts { HaveBag = true, HaveGarden = true };
        damaged.AddStack(6001, 2, -1);
        Require(damaged.Inspect(seed) is { Done: true, Count: null } &&
            damaged.Inspect(seeds.First(x => x.Id != "6001")) is { Done: false, Count: 0 },
            "seed record with unreadable quantity was lost or blocked a different seed");
        Require(facts.Inspect(seed).Done == null, "harvest became a seed");
        facts.HaveGarden = true;
        Require(facts.Inspect(seed).Done == false, "known missing seed");
        facts.BagRecords.Add(6001);
        Require(facts.Inspect(seed) is { Done: true, Count: 0 }, "seed record ignored by drop check");
        facts.BagRecords.Clear();
        facts.Planted.Add(6001);
        Require(facts.Inspect(seed).Done == true && facts.Inspect(seed).Count == 0, "planted seed lost");
        facts.Inventory[8111] = 1;
        Require(facts.Inspect(Item(CollectionKind.Spirit, "8011")).Done == true, "upgraded spirit lost");
        const string header = "kind\tid\tchapter\tregion\tname\tmap\tshrine\treference\tcap\tsource\tfamily\tflags\n";
        foreach (var invalid in new[] {
            "Spirit\t8011\t1\t西\t甲\t10\t1010\t\t1\t\t8012\t",
            "Spirit\t8011\t1\t西\t甲\t10\t1010\t\t1\t\t8011,8011\t",
            "Spirit\t8011\t1\t西\t甲\t10\t1010\t\t1\t\t8011,8111\t\nSpirit\t8111\t2\t东\t乙\t20\t2010\t\t1\t\t8111\t" })
        {
            bool rejected = false;
            try { CollectionCatalog.Parse(new StringReader(header + invalid)); }
            catch (InvalidDataException) { rejected = true; }
            Require(rejected, "one acquired spirit counted toward an unrelated family");
        }
    }

    private static void FirstDaoistEncounter()
    {
        var gear = Item(CollectionKind.Gear,"17009");
        var station = Catalog.Sources(gear).Single().Target;
        Require(gear.Chapter == 4 && gear.Region == "盘丝岭" && gear.Anchor.MapId == 40 &&
            gear.Source.Contains("碎玉池") && gear.Source.Contains("四只背臂") &&
            station is { Id: "c4-collect-arms", ShrineId: 4007, Objective.Kind: ObjectiveKind.Unit } &&
            station.Objective.Accepts(40,500101) && !station.Objective.Accepts(40,500102) &&
            !station.Objective.Accepts(50,500101), "armguard source changed to a namesake or rematch");

        var book = new CollectionBook(ReaderChecks.Labels);
        book.Update(new CollectionFacts { LevelChapter = 40, HaveBag = true });
        string Read(RouteAction action)
        {
            var line = book.Handle(action,out var pending);
            Require(pending == null,"browsing chapter gear started a route");
            return line ?? "";
        }
        OpenItem(book,gear);
        Require(Read(Details).Contains("下毒手") && Read(Confirm).Contains("碎玉池"),
            "armguard missing from the full chapter-four catalog");
        Read(Confirm);
        Read(Next);
        book.Handle(Confirm,out var request);
        Require(request?.Operation == StoryOperation.Walk && request.Station == station,
            "armguard navigation lost the first encounter");
    }

    private static void SourceSelection()
    {
        var rows = Catalog.Items.Where(x => Catalog.Sources(x).Count > 0).ToArray();
        Require(rows.Length == 75 && rows.Sum(x => Catalog.Sources(x).Count) == 3892 &&
            rows.Count(x => x.Kind == CollectionKind.Trinket) == 16 &&
            rows.SelectMany(Catalog.Sources).Where(x => x.Target.Objective!.SourceBattleId > 0)
                .Select(x => x.Target).Distinct().Count() == 1579 &&
            rows.Count(x => x.Kind == CollectionKind.Seed) == 11 &&
            Catalog.Sources(Item(CollectionKind.Seed,"6001")).Count == 54 &&
            Catalog.Sources(Item(CollectionKind.Material,"1999")).Count == 12 &&
            Catalog.Sources(Item(CollectionKind.Seed,"6003")).Single().Target.Objective?.Name == "蘑女",
            "missing or unverified sources");
        var book = new CollectionBook(ReaderChecks.Labels);
        var facts = new CollectionFacts { HaveBag=true, HaveGarden=true };
        book.Update(facts);
        string Read(RouteAction action)
        {
            string? text = book.Handle(action,out var pending);
            Require(pending == null,"browsing sources caused navigation");
            return text ?? "";
        }
        void Select(CollectionItem owner) => OpenItem(book,owner,facts.Inspect(owner).Done == true);
        var hints = Catalog.Items.Where(x=>!x.Anchor.CanRoute && Catalog.Sources(x).Count==0).ToArray();
        Require(hints.Length==131 && Item(CollectionKind.Trinket,"16038").Source.Contains("三虎") &&
            Item(CollectionKind.Trinket,"16008").Source.Contains("豪华版") &&
            Item(CollectionKind.Trinket,"16006").Source.Contains("商店") &&
            Item(CollectionKind.Gourd,"18008").Source.Contains("宝莲玉葫芦") &&
            Item(CollectionKind.Gear,"15003").Source.Contains("柳木棍") &&
            Item(CollectionKind.Transformation,"5002").Source.Contains("未核实"), "missing factual source information");
        foreach (var hint in hints)
        {
            Select(hint);
            Require(Read(Details).Contains(hint.Source) && Read(Confirm).Contains(hint.Source) &&
                Read(Details).Contains(ReaderChecks.Labels["collect.closed"]),"non-spatial hint created a route");
        }
        facts.AddInstance(16038);
        Select(Item(CollectionKind.Trinket,"16038"));
        Require(Read(Details).Contains("石虎节") && Read(Details).Contains("三虎"),
            "completed trinket lost its challenge details");
        var tear = Item(CollectionKind.Soak,"2303");
        Select(tear);
        Read(Confirm); Read(Next);
        book.Handle(Confirm,out var tearRequest);
        Require(tearRequest is { Operation:StoryOperation.Walk } && tearRequest.Station == tear.Anchor,
            "spawned interaction was treated as a shrine or descriptive hint");
        foreach (var owner in rows)
        {
            Select(owner);
            Require(Read(Details).Contains("不保证"),"source choice missing random award warning");
            var list = Catalog.Sources(owner);
            Read(Confirm);
            if (list.Any(x=>x.Target.MapId!=list[0].Target.MapId))
            {
                var nextArea = list.First(x=>x.Target.MapId!=list[0].Target.MapId);
                var previous = list.TakeWhile(x=>x.Target.MapId==list[0].Target.MapId).Last();
                Require(Read(Right).Contains(nextArea.Region) && Read(Left).Contains(previous.Region),
                    "region jump lost source identity");
            }
            Read(First);
            foreach (var source in list)
            {
                Require(Read(Details).Contains(source.Target.Objective!.Name),"wrong source description");
                foreach (var op in new[] { StoryOperation.Query, StoryOperation.Walk, StoryOperation.AutoWalk, StoryOperation.Teleport })
                {
                    Read(Confirm);
                    for (var option=0;option<(int)op;option++) Read(Next);
                    book.Handle(Confirm,out var request);
                    Require(request?.Operation == op && request.Station == source.Target &&
                        request.Station.Objective?.Level == source.Target.MapId,
                        "source navigation guessed or changed an entity");
                    Read(Back);
                }
                Read(Next);
            }
        }
        var material = Item(CollectionKind.Material,"3310");
        Select(material);
        Read(Confirm);
        foreach (var other in Catalog.Sources(material).TakeWhile(x => x.Item?.Kind!=CollectionKind.Chest))
            Read(Next);
        Read(Confirm);
        foreach (var source in Catalog.Sources(material))
            if (source.Item is { Kind:CollectionKind.Chest } chest)
                facts.Containers[chest.Id] = new CollectState(true,true);
        Require(Read(Confirm)==ReaderChecks.Labels["collect.sources.used"], "consumed source accepted");
        Read(Back); Read(Back);
        Require(Read(Confirm)!=ReaderChecks.Labels["collect.sources.cleared"] && facts.Inspect(material).Done!=true,
            "opening a chest claimed the item or hid remaining enemies");
        var seed = Item(CollectionKind.Seed,"6001");
        Select(seed);
        Read(Confirm); Read(Confirm);
        facts.Planted.Add(6001);
        Require(Read(Confirm)==ReaderChecks.Labels["collect.closed"],"seed acquired during confirmation");
        book.Update(null);
        Require(!book.Active && Read(Confirm)=="","stale source after save change");
    }

    public static void Spoilers()
    {
        Namesakes();
        var facts = new CollectionFacts { HaveProgress = true };
        facts.Meditated.Add(1006);
        var book = new CollectionBook(ReaderChecks.Labels);
        book.Update(facts);
        string Read(RouteAction action)
        {
            var line = book.Handle(action, out var request);
            Require(request == null, "browsing emitted a route");
            return line ?? "";
        }
        Require(book.Open().StartsWith("未完成") && Read(Next).StartsWith("已完成") &&
            Read(Next).StartsWith("未完成") && Read(Details).Contains("状态未知"),
            "status picker retained extra choices or hid unknown records");
        Require(OpenItem(book, Item(CollectionKind.Meditation,"1006"),completed:true).Contains("苍狼林山亭内") &&
            Read(Confirm).Contains("已经完成"), "completed target routed");
        OpenItem(book, Catalog.Items.First(i => i.Kind == CollectionKind.Spirit));
        Require(!Read(Details).Contains("引导庙"), "unverified spirit position");
        OpenItem(book, Catalog.Items.First(i => i.Kind == CollectionKind.Chest));
        Read(Confirm); Read(Next);
        book.Handle(Confirm, out var request);
        Require(request?.Operation == StoryOperation.Walk && request.Station.ShrineId == 0 &&
            request.Station.Objective?.Kind == ObjectiveKind.Chest, "explicit walk must resolve the actual chest");
        book.Update(null);
        Require(!book.Active && book.Open().Contains("状态未知") && Read(Last).Contains("共0项") &&
            Read(Confirm) == ReaderChecks.Labels["collect.empty"], "save change retained completed items");
    }

    private static void Namesakes()
    {
        const string header = "kind\tid\tchapter\tregion\tname\tmap\tshrine\treference\tcap\tsource\tfamily\tflags\n";
        var empty = new CollectionBook(ReaderChecks.Labels, CollectionCatalog.Parse(new StringReader(header)));
        empty.Open();
        Require(empty.Handle(Confirm, out var none) == ReaderChecks.Labels["collect.none"] && none == null,
            "missing catalog incorrectly reported zero progress");
        const string data = header +
            "Chest\ta\t1\t隐\t同名箱\t11\t1101\t\t0\t山脚\t\t\n" +
            "Chest\tb\t2\t隐\t同名箱\t25\t2501\t\t0\t树下\t\t\n" +
            "Chest\tc\t2\t隐\t同名箱\t25\t2502\t\t0\t桥东\t\t\n";
        var catalog = CollectionCatalog.Parse(new StringReader(data));
        var facts = new CollectionFacts();
        facts.Containers["a"] = CollectState.Container("a", 3, 0);
        facts.Containers["b"] = CollectState.Container("b", 2, 0);
        var book = new CollectionBook(ReaderChecks.Labels, catalog);
        string Read(RouteAction action)
        {
            var line = book.Handle(action, out var request);
            Require(request == null, "namesake browsing initiated navigation");
            return line ?? "";
        }

        book.Update(facts);
        var only = OpenItem(book,catalog.Items[0],completed:true);
        Require(only.Contains("同名箱") && !only.Contains("1/3") && !only.Contains("1/1") && !only.Contains("导航操作") &&
            Read(Confirm).Contains("已经完成"), "a completed namesake inherited another item's operation");
        Require(book.Open().Contains("其中1项状态未知") && Read(Confirm).Contains("共2项") &&
            Read(Confirm).StartsWith("第2章") && Read(Next).StartsWith("第2章") &&
            Read(Confirm).StartsWith("隐") && Read(Next).StartsWith("隐"), "empty branch or extra area picker");
        Require(Read(Confirm).Contains("1/2") && Read(Next).Contains("2/2") &&
            Read(Right).Contains("完成状态未知") && Read(Left).Contains("2/2"),
            "namesakes or unknown status lost in merged group");
        Require(Read(Back).StartsWith("隐") && Read(Confirm).Contains("2/2"), "item bookmark lost");
        Read(Confirm); Read(Next);
        facts.Containers["c"] = CollectState.Container("c", 3, 0);
        book.Update(facts);
        Require(Read(Details).Contains("树下") && Read(Confirm) == ReaderChecks.Labels["story.action.Query"],
            "replacement item inherited a stale route action");
        Read(Next);
        book.Handle(Confirm, out var walk);
        Require(walk?.Operation == StoryOperation.Walk && walk.Station.Id == "collection:Chest:b" &&
            walk.Station.MapId == 25 && walk.Station.ShrineId == 2501, "same name routed to the wrong chapter or shrine");
        facts.Containers["b"] = CollectState.Container("b", 3, 0);
        book.Update(facts);
        Require(book.Line().StartsWith("未完成") && Read(Confirm) == ReaderChecks.Labels["collect.empty"] &&
            Read(Next).Contains("共3项") && Read(Back) == "" && !book.Active,
            "empty group retained a pending route or failed to back out");
    }
}
