using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using WkAccess.Core.Review;

namespace WkAccess.Core.Exploration;

public enum CollectionKind
{
    Chest, Meditation, Trinket, Material, Wine, Gourd, Soak, Seed, Spirit, Gear, Vessel, Transformation, Harvest
}

public sealed class CollectionItem
{
    public CollectionKind Kind { get; }
    public string Key { get; }
    public string Reference { get; }
    public string Id { get; }
    public string Name { get; }
    public string Region { get; }
    public int Chapter { get; }
    public string Source { get; }
    public string Flags { get; }
    public int Cap { get; }
    // Only these permanent, stackable collectibles use CarryMax as a collection quota.
    // Crafting supplies can be spent and their stack limit is not an achievement.
    public bool RequiresCopies => Cap > 0 && Kind is CollectionKind.Trinket or CollectionKind.Soak;
    public int[] Family { get; }
    public StoryStation Anchor { get; }

    internal CollectionItem(string[] cells)
    {
        if (cells.Length != 12 || !Enum.TryParse<CollectionKind>(cells[0], out var kind) ||
            !Enum.IsDefined(typeof(CollectionKind), kind) || kind.ToString() != cells[0] ||
            string.IsNullOrWhiteSpace(cells[1]) || string.IsNullOrWhiteSpace(cells[4]) ||
            !int.TryParse(cells[2], out int chapter) || chapter is < 0 or > 6 ||
            !int.TryParse(cells[5], out int map) || map < 0 || !int.TryParse(cells[6], out int shrine) ||
            shrine < 0 || (shrine > 0 && map == 0) || !int.TryParse(cells[8], out int cap) || cap < 0)
            throw new InvalidDataException("Invalid collection row");
        Kind = kind;
        Id = cells[1];
        Key = "collection:" + kind + ":" + Id;
        Chapter = chapter;
        Region = cells[3];
        Name = cells[4];
        Reference = cells[7];
        Cap = cap;
        Source = cells[9];
        Flags = cells[11];
        Family = kind is CollectionKind.Chest or CollectionKind.Harvest ? Array.Empty<int>() :
            Array.ConvertAll((cells[10].Length == 0 ? Id : cells[10]).Split(','), input =>
                int.TryParse(input, out int x) && x > 0 ? x : throw new InvalidDataException("Invalid family"));
        if (Family.Length > 0 && Family[0].ToString(System.Globalization.CultureInfo.InvariantCulture) != Id)
            throw new InvalidDataException("Collection ID does not match its family");
        Anchor = new StoryStation(Key, Chapter, "collect", map, shrine, Name, Source);
    }
}

public sealed class CollectionSource
{
    public CollectionItem? Item { get; }
    public StoryStation Target { get; }
    public string Region { get; }
    internal CollectionEvidence? Evidence { get; }
    internal CollectionSource(CollectionItem? item, StoryStation target, string note, CollectionEvidence? evidence = null)
    {
        (Item,Target,Evidence) = (item,target,evidence);
        Region = note.Length != 0 ? note : item?.Region ?? target.Name;
    }
}

public sealed class CollectionCatalog
{
    private readonly Dictionary<string, CollectionItem> _entries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<CollectionSource>> _sources = new(StringComparer.Ordinal);
    public IReadOnlyList<CollectionItem> Items { get; }
    private static readonly Lazy<CollectionCatalog> Resource = new(Load);
    public static CollectionCatalog Default => Resource.Value;
    public CollectionItem? Find(string key) => _entries.TryGetValue(key, out var row) ? row : null;
    public IReadOnlyList<CollectionSource> Sources(CollectionItem item) =>
        _sources.TryGetValue(item.Key,out var list) ? list : Array.Empty<CollectionSource>();
    private CollectionCatalog(List<CollectionItem> items)
    {
        var seen = new HashSet<(CollectionKind, int)>();
        foreach (var item in items)
        {
            if (_entries.ContainsKey(item.Key)) throw new InvalidDataException("Duplicate collection ID");
            _entries.Add(item.Key, item);
            foreach (int id in item.Family)
                if (!seen.Add((item.Kind, id))) throw new InvalidDataException("Overlapping collection families");
        }
        Items = items.AsReadOnly();
    }

    public static CollectionCatalog Parse(TextReader source, TextReader? origins = null)
    {
        var rows = new List<CollectionItem>();
        if (source.ReadLine() != "kind\tid\tchapter\tregion\tname\tmap\tshrine\treference\tcap\tsource\tfamily\tflags")
            throw new InvalidDataException("Invalid collection header");
        while (source.ReadLine() is string line) rows.Add(new CollectionItem(line.Split('\t')));
        var catalog = new CollectionCatalog(rows);
        if (origins != null) catalog.ReadSources(origins);
        return catalog;
    }

    private void ReadSources(TextReader origins)
    {
        if (origins.ReadLine() != "item\tsource\tmap\tchapter\tregion\tbattle\tname")
            throw new InvalidDataException("Invalid source header");
        var lists = new Dictionary<string,List<CollectionSource>>(StringComparer.Ordinal);
        var seen = new HashSet<(string,string)>();
        var actors = new Dictionary<(int,string),StoryStation>();
        while (origins.ReadLine() is string line)
        {
            string[] parts = line.Split('\t');
            if (parts.Length != 7 || Find(parts[0]) is not { Anchor.CanRoute: false })
                throw new InvalidDataException("Invalid source owner");
            var physical = Find(parts[1]);
            StoryStation? target;
            string note = "";
            if (parts[2].Length > 0)
            {
                if (physical != null || !int.TryParse(parts[2],out int map) || map<=0 ||
                    !int.TryParse(parts[3],out int chapter) || chapter is < 1 or > 6 ||
                    !int.TryParse(parts[5],out int battle) || battle<=0 ||
                    string.IsNullOrWhiteSpace(parts[4]) || string.IsNullOrWhiteSpace(parts[6]))
                    throw new InvalidDataException("Invalid actor source");
                if (!actors.TryGetValue((map,parts[1]),out target))
                {
                    target = new StoryStation(chapter,parts[4],
                        new MapObjective(ObjectiveKind.Scene,map,parts[1],parts[6],sourceBattleId:battle));
                    actors.Add((map,parts[1]),target);
                }
                else if (target.Chapter!=chapter || target.Name!=parts[4] ||
                    target.Objective?.SourceBattleId!=battle || target.Objective.Name!=parts[6])
                    throw new InvalidDataException("Ambiguous actor source");
            }
            else
            {
                note = parts[6];
                target = physical?.Anchor ?? StoryCatalog.Default.Stations.FirstOrDefault(s => s.Id == parts[1]);
                if (target?.Objective == null || target.MapId != target.Objective.Level ||
                    (physical == null ? target.Track != "collect" || target.Objective.Kind is not (ObjectiveKind.Unit or ObjectiveKind.Scene) :
                        physical.Kind is not (CollectionKind.Chest or CollectionKind.Harvest)))
                    throw new InvalidDataException("Unverified collection source");
            }
            if (!seen.Add((parts[0],target.Id))) throw new InvalidDataException("Duplicate source link");
            if (!lists.TryGetValue(parts[0], out var list)) lists.Add(parts[0],list = new());
            list.Add(new CollectionSource(physical,target,note));
        }
        foreach (var pair in lists)
            _sources.Add(pair.Key, Array.AsReadOnly(pair.Value.OrderBy(x=>x.Target.Chapter)
                .ThenBy(x=>x.Target.MapId).ThenBy(x=>x.Item?.Reference,StringComparer.Ordinal)
                .ThenBy(x=>x.Target.Id,StringComparer.Ordinal).ToArray()));
    }

    private static CollectionCatalog Load()
    {
        try
        {
            using var resource = typeof(CollectionCatalog).Assembly.GetManifestResourceStream("WkAccess.collections-21393610.tsv");
            if (resource != null)
            {
                using var input = new StreamReader(resource, new UTF8Encoding(false, true));
                using var links = typeof(CollectionCatalog).Assembly.GetManifestResourceStream("WkAccess.collection-sources-21393610.tsv");
                using var origins = links == null ? null : new StreamReader(links, new UTF8Encoding(false,true));
                return Parse(input,origins);
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException) { }
        return new CollectionCatalog(new List<CollectionItem>());
    }
}

public readonly struct CollectState
{
    public bool Known { get; }
    public bool? Done { get; }
    public long? Count { get; }
    public CollectState(bool discovered, bool? completed, long? count = null)
    {
        Done = completed;
        Known = discovered || completed == true || count > 0;
        Count = count < 0 ? null : count;
    }

    public static CollectState Container(string id, int state, int group)
    {
        if (state == 3)
            return new CollectState(true, true);
        // The asset suffix also appears in other maps. Only the proven complete identity is special.
        if (id == "1652981317179-6b25c5f04b1967cd5863e485d95e3cd9-HFM_Coffin_C_1" && group == 201002)
            return state == 1 ? new CollectState(true, true) : default;
        // A persistent record can precede actual discovery. It cannot reveal a hidden name.
        return new CollectState(false, state == 2 ? false : null);
    }
}

public sealed partial class CollectionFacts
{
    // Match the LevelDesc convention used when building the catalog. Prologue and
    // missing chapter codes do not participate in a numbered chapter summary.
    public int LevelChapter { get; set; }
    public int Chapter => LevelChapter is >= 10 and <= 60 && LevelChapter % 10 == 0 ? LevelChapter / 10 : 0;
    public readonly Dictionary<int, long> Inventory = new();
    public readonly HashSet<int> History = new(), Planted = new(), Meditated = new(), Learned = new();
    public readonly HashSet<int> UnlockedMeditations = new(), BagRecords = new();
    public readonly Dictionary<string, CollectState> Containers = new();
    public readonly HashSet<int> PendingSpirits = new();
    public bool HaveBag, HaveGarden, HaveProgress, HaveSpiritList;
    public bool? HasSpiritBottle, CanRetrieveSpirits;
    public bool FirstArmsFightEnded, ArmsRewardActivated;

    public bool MissedArmguard(CollectionItem item) => item.Key == "collection:Gear:17009" &&
        HaveBag && FirstArmsFightEnded && !ArmsRewardActivated && Inspect(item).Done != true;

    public bool HasPendingDrop(CollectionItem item) => item.Kind == CollectionKind.Spirit &&
        item.Family.Length > 0 && PendingSpirits.Contains(item.Family[0]);

    public void AddStack(int id, long carried, long stored)
    {
        if (id <= 0) return;
        // PlayerBag.IsSeedDropAlready checks that the bag row exists, even at zero stock.
        BagRecords.Add(id);
        AddQuantity(id, carried, stored);
    }

    public void AddInstance(int id)
    {
        if (id > 0) AddQuantity(id, 1, 0);
    }

    // PlayerBag replaces the wine or gourd ID in place when upgrading. Reconstruct
    // earlier stages only from an unambiguous chain in the current game's tables.
    // The prior stages are history, never additional items in inventory.
    internal void RecordUpgrades(IEnumerable<(int Id, int Series, int Level, int Next)> stages)
    {
        var rows = stages.Where(s => s.Id > 0 && s.Series > 0 && s.Level > 0).ToArray();
        var previous = rows.Where(s => s.Next > 0).ToLookup(s => s.Next);
        foreach (var owned in rows)
        {
            if (!Inventory.TryGetValue(owned.Id, out var count) || count <= 0) continue;
            var current = owned;
            while (current.Level > 1)
            {
                var entries = previous[current.Id];
                if (entries.Count() != 1) break;
                var prior = entries.First();
                if (prior.Series != current.Series || prior.Level != current.Level - 1) break;
                History.Add(prior.Id);
                current = prior;
            }
        }
    }

    private void AddQuantity(int id, long carried, long stored)
    {
        Inventory.TryGetValue(id, out long prior);
        Inventory[id] = InventoryTotals.Combine(prior, carried, stored);
        if (carried >= 0 && stored >= 0 && (carried > 0 || stored > 0)) History.Add(id);
    }

    public CollectState Inspect(CollectionItem row)
    {
        if (row.Kind == CollectionKind.Harvest)
            return Harvest.TryGetValue(row.Id,out var harvest) ? new CollectState(harvest,harvest) : default;
        if (row.Kind == CollectionKind.Chest)
            return Containers.TryGetValue(row.Id, out var value) ? value : default;
        if (row.Kind == CollectionKind.Meditation)
            return new CollectState(HaveProgress && UnlockedMeditations.Contains(row.Family[0]),
                HaveProgress ? Meditated.Contains(row.Family[0]) : null);
        if (row.Kind == CollectionKind.Transformation)
            return new CollectState(false, HaveProgress ? Learned.Contains(row.Family[0]) : null);
        long? count = HaveBag ? 0L : null;
        bool obtained = false;
        foreach (int id in row.Family)
        {
            if (HaveBag && Inventory.TryGetValue(id, out long n))
            {
                obtained |= n > 0;
                if (count.HasValue)
                    count = n < 0 || n > long.MaxValue - count.Value ? null : count.Value + n;
            }
            obtained |= History.Contains(id);
        }
        // A history entry proves discovery, not ownership of all copies. Stock already
        // includes carried and stored items, or each actual equipment instance once.
        if (row.RequiresCopies)
            return new CollectState(obtained, count.HasValue ? count.Value >= row.Cap : null, count);
        if (row.Kind == CollectionKind.Seed)
            obtained |= Planted.Contains(row.Family[0]) || HaveBag && BagRecords.Contains(row.Family[0]);
        bool? complete = obtained || count > 0 ? true : null;
        if (row.Kind == CollectionKind.Seed && HaveGarden && HaveBag && !complete.HasValue) complete = false;
        if (row.Kind == CollectionKind.Spirit && !complete.HasValue)
        {
            if (HasPendingDrop(row))
                return new CollectState(true, false, count);
            if (HaveBag && HaveSpiritList) complete = false;
        }
        return new CollectState(false, complete, count);
    }
}
