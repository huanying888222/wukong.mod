using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

// This index contains no route nodes. Positions are only for same-map distance
// sorting. Navigation must resolve a live actor or an activated shrine again.
public enum EvidenceKind { Actor, Card, Chest, Guardian, Jar, JarRule, Map, Shrine, Site, Station, Store, TaskScene, TaskUnit, Unit, Victory }

public sealed class CollectionEvidence
{
    public EvidenceKind Kind { get; }
    public string Owner { get; }
    public int Map { get; }
    public string Identity { get; }
    public int Code { get; }
    public int Stage { get; }
    public string Name { get; }
    internal WorldPoint? Position { get; }
    internal int Number => int.Parse(Identity,System.Globalization.CultureInfo.InvariantCulture);

    private CollectionEvidence(string[] f)
    {
        if (f.Length!=10 || !Enum.TryParse<EvidenceKind>(f[0],out var kind) ||
            !Enum.IsDefined(typeof(EvidenceKind),kind) || !int.TryParse(f[2],out int map) || map<=0 ||
            f[3].Length==0 || !int.TryParse(f[4],out int code) || code<0 || !int.TryParse(f[5],out int stage) || stage<0)
            throw new InvalidDataException("Invalid collection evidence");
        (Kind,Owner,Map,Identity,Code,Stage,Name)=(kind,f[1],map,f[3],code,stage,f[6]);
        if (f[7].Length>0)
            Position=WorldPoint.FromCentimetres(double.Parse(f[7],System.Globalization.CultureInfo.InvariantCulture),
                double.Parse(f[8],System.Globalization.CultureInfo.InvariantCulture), double.Parse(f[9],System.Globalization.CultureInfo.InvariantCulture));
    }

    public static IReadOnlyList<CollectionEvidence> All { get; } = Load();
    internal static readonly ILookup<string, CollectionEvidence> Sources =
        All.Where(e=>e.Owner.Length>0).ToLookup(e=>e.Owner);
    private static readonly Dictionary<(int,string),CollectionEvidence> Locations =
        All.Where(e=>e.Kind==EvidenceKind.Site).ToDictionary(e=>(e.Map,e.Identity));
    internal static readonly Dictionary<int,CollectionEvidence> Maps =
        All.Where(e=>e.Kind==EvidenceKind.Map).ToDictionary(e=>e.Map);
    internal static readonly Dictionary<string,CollectionEvidence> Guardians =
        All.Where(e=>e.Kind==EvidenceKind.Guardian).ToDictionary(e=>e.Identity);
    internal static readonly ILookup<int,CollectionEvidence> Shrines =
        All.Where(e=>e.Kind==EvidenceKind.Shrine).OrderBy(e=>e.Code).ToLookup(e=>e.Map);
    internal static readonly ILookup<int,CollectionEvidence> Units =
        All.Where(e=>e.Kind==EvidenceKind.Unit).ToLookup(e=>e.Code);
    internal static readonly Dictionary<(int,int),int> Victory =
        All.Where(e=>e.Kind==EvidenceKind.Victory).ToDictionary(e=>(e.Map,e.Number),e=>e.Code);
    internal static readonly Dictionary<string,int> Stations =
        All.Where(e=>e.Kind==EvidenceKind.Station).ToDictionary(e=>e.Identity,e=>e.Code);
    private static readonly HashSet<int> JarRules = new(All.Where(e=>e.Kind==EvidenceKind.JarRule).Select(e=>e.Number));

    public static bool IsJarReward(int drop) => JarRules.Contains(drop);
    internal static CollectionEvidence? Place(int map,string id) => Locations.TryGetValue((map,id),out var loc) ? loc : null;

    private static IReadOnlyList<CollectionEvidence> Load()
    {
        using var stream = typeof(CollectionEvidence).Assembly.GetManifestResourceStream("WkAccess.collection-facts-21393610.tsv");
        if (stream==null) throw new InvalidDataException("Missing collection facts");
        using var input = new StreamReader(stream,new UTF8Encoding(false,true));
        if (input.ReadLine()!="kind\towner\tmap\tidentity\tcode\tstage\tlabel\tcx\tcy\tcz")
            throw new InvalidDataException("Invalid collection facts header");
        var rows=new List<CollectionEvidence>();
        while (input.ReadLine() is string line) rows.Add(new CollectionEvidence(line.Split('\t')));
        return rows.AsReadOnly();
    }
}

public sealed partial class CollectionFacts
{
    public int CurrentMap { get; set; }
    public WorldPoint? Player { get; set; }
    public readonly Dictionary<string,WorldPoint> Live = new();
    public readonly Dictionary<string,bool> Defeated = new(), Harvest = new(), SceneCompleted = new(), Broken = new();
    public readonly Dictionary<(int Shop,int Goods),int> Stock = new();
    public readonly Dictionary<int,bool> Quests = new();
    public readonly HashSet<int> Shrines = new(), Cards = new();
    private readonly HashSet<int> SeenBattles = new();
    public readonly Dictionary<string,StoryProgress> Story = new();
    public bool Surveyed { get; private set; }

    internal double Distance(int map,string id)
    {
        if (CurrentMap!=map || Player is not { } player) return double.PositiveInfinity;
        var at=Live.TryGetValue(id,out var point) ? point : CollectionEvidence.Place(map,id)?.Position;
        return at is { } pos ? player.DistanceTo(pos) : double.PositiveInfinity;
    }

    internal bool? Killed(int map,int battle,string? guid=null)
    {
        // A positive victory task is stronger than a newly spawned actor. An
        // absent record, even for a unique enemy, never means it is still alive.
        if (CollectionEvidence.Victory.TryGetValue((map,battle),out var task) &&
            Quests.TryGetValue(task,out var finished) && finished) return true;
        if (guid!=null) return Defeated.TryGetValue(guid,out var dead) ? dead : null;
        string? actor=null;
        foreach (var e in CollectionEvidence.Units[battle])
            if (e.Map==map)
            {
                if (actor!=null) return null;
                actor=e.Identity;
            }
        return actor!=null && Defeated.TryGetValue(actor,out var done) ? done : null;
    }

    internal bool? SourceStatus(CollectionSource source)
    {
        if (source.Item!=null) return Inspect(source.Item).Done;
        if (source.Evidence is { } e)
        {
            switch (e.Kind)
            {
                case EvidenceKind.Store: return Stock.TryGetValue((e.Number,e.Code),out int n) ? n==0 : null;
                case EvidenceKind.Jar: return Broken.TryGetValue(e.Identity,out bool broken) ? broken : null;
                case EvidenceKind.TaskScene:
                case EvidenceKind.TaskUnit:
                    // Stage 4404005 issues its items on activation. Others award on completion.
                    return Quests.TryGetValue(e.Stage,out bool finished) ? finished || e.Stage==4404005 : null;
                case EvidenceKind.Actor: return Killed(e.Map,e.Code,e.Identity);
            }
        }
        return source.Target.Objective is { SourceBattleId: >0 } enemy
            ? Killed(enemy.Level,enemy.SourceBattleId,enemy.Identity) : null;
    }

    // Stock of consumable crafting materials can drop after forging. Count finite
    // sources independently, without turning a repeatable random drop into a quota.
    internal bool? MaterialComplete(CollectionItem item, IReadOnlyList<CollectionSource> sources)
    {
        var acquired = Inspect(item).Done;
        if (item.Kind != CollectionKind.Material || item.Cap == 1 && acquired == true) return acquired;
        bool any = false, unknown = false;
        foreach (var source in sources)
        {
            // Unverified farming alternatives and guide notes stay available for
            // navigation. Killing every possible dropper is not a collection goal.
            if (source.Item == null && (source.Evidence == null ||
                source.Evidence is { Kind: EvidenceKind.Actor, Stage: 1 })) continue;
            any = true;
            switch (SourceStatus(source))
            {
                case false: return false;
                case null: unknown = true; break;
            }
        }
        if (!any) return acquired;
        return unknown ? null : true;
    }

    public void EvaluateStory()
    {
        Surveyed=true;
        Story.Clear();
        SeenBattles.Clear();
        // PlayerCollectionHelper.IsFirstSight joins CardIndexId to MonsterCollection.Id.
        // Owning the card proves a sighting only, including on later cycles.
        foreach (var evidence in CollectionEvidence.All)
            if (evidence.Kind==EvidenceKind.Card && Cards.Contains(evidence.Code))
                SeenBattles.Add(evidence.Number);
        foreach (var station in StoryCatalog.Default.Stations)
        {
            var progress=ReadObjective(station.Objective);
            if (CollectionEvidence.Stations.TryGetValue(station.Id,out int stage) &&
                Quests.TryGetValue(stage,out bool finished))
                progress=new StoryProgress(true,finished || progress.Completed==true);
            // A subgoal can document a visit. It cannot complete the primary objective.
            bool seen=progress.Discovered || StoryMeditation.Point(station.Id) is >0 and var id &&
                (UnlockedMeditations.Contains(id) || Meditated.Contains(id));
            if (!seen)
                foreach (var sub in MapObjective.Additional(station))
                    if (ReadObjective(sub.Objective).Discovered) { seen=true; break; }
            Story[station.Id]=new StoryProgress(seen,progress.Completed);
        }
    }

    private StoryProgress ReadObjective(MapObjective? objective)
    {
        if (objective==null) return default;
        var key=objective.Identity;
        switch (objective.Kind)
        {
            case ObjectiveKind.Unit:
            {
                bool allDefeated = true, seen = false, unknown = false;
                foreach (string token in key.Split(','))
                {
                    if (!int.TryParse(token,out int id) || Killed(objective.Level,id) is not bool dead)
                    {
                        allDefeated = false;
                        unknown = true;
                        continue;
                    }
                    if (dead && CollectionEvidence.Victory.TryGetValue((objective.Level,id),out int task) &&
                        Quests.TryGetValue(task,out bool finished) && finished) return new StoryProgress(true,true);
                    seen |= dead;
                    allDefeated &= dead;
                }
                // Without an explicit victory task every phase must have its own
                // unambiguous defeated record. One defeated actor only proves discovery.
                return new StoryProgress(seen || SeenBattles.Any(id=>objective.Accepts(objective.Level,id)),
                    unknown ? null : allDefeated);
            }
            case ObjectiveKind.Spirit:
            case ObjectiveKind.Wine:
            case ObjectiveKind.Pickup:
            {
                foreach (var item in CollectionCatalog.Default.Items)
                    if (item.Anchor.Objective is { } same && objective.Level==same.Level &&
                        objective.Kind==same.Kind && objective.Identity==same.Identity)
                    {
                        var status=Inspect(item);
                        return new StoryProgress(status.Known,status.Done);
                    }
                if (objective.Kind==ObjectiveKind.Pickup && int.TryParse(key,out int id) &&
                    (History.Contains(id) || Inventory.TryGetValue(id,out long count) && count>0)) return new StoryProgress(true,true);
                break;
            }
            case ObjectiveKind.Chest:
                if (Containers.TryGetValue(key,out var chest)) return new StoryProgress(chest.Known,chest.Done);
                break;
            case ObjectiveKind.Harvest:
                if (Harvest.TryGetValue(key,out var taken)) return new StoryProgress(taken,taken);
                break;
            case ObjectiveKind.Scene:
            case ObjectiveKind.Bell:
                if (SceneCompleted.TryGetValue(key,out var complete)) return new StoryProgress(complete,complete);
                if (Defeated.TryGetValue(key,out bool defeated) && defeated) return new StoryProgress(true,true);
                break;
            case ObjectiveKind.Meditation:
                if (HaveProgress && int.TryParse(key,out int point))
                    return new StoryProgress(UnlockedMeditations.Contains(point) || Meditated.Contains(point),Meditated.Contains(point));
                break;
        }
        return default;
    }
}
