using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WkAccess.Core.Exploration;

public enum ObjectiveKind { Chest, Harvest, Meditation, Unit, Bell, Passage, Scene, Spirit, Pickup, Wine, InteractionReward, Destructible }

public sealed class MapObjective
{
    private static readonly Lazy<Dictionary<string,MapObjective>> Index = new(Load);
    public int Level { get; }
    public ObjectiveKind Kind { get; }
    public string Name { get; }
    public string Identity { get; }
    public int InteractionId { get; }
    public int VigourDropId { get; }
    public int SourceBattleId { get; }
    private readonly int _rewardDropId;
    private readonly int[] _ids;

    internal MapObjective(ObjectiveKind kind, int level, string identity, string name, int interactionId = 0,
        int sourceBattleId = 0)
    {
        if (level<=0 || string.IsNullOrWhiteSpace(identity) || name.Length==0) throw new InvalidDataException();
        (Kind,Level,Identity,Name)=(kind,level,identity,name);
        InteractionId = interactionId;
        SourceBattleId = sourceBattleId;
        if (kind == ObjectiveKind.InteractionReward)
        {
            string[] pair = identity.Split(':');
            if (pair.Length != 2 || !int.TryParse(pair[0],out int unit) || unit<=0 ||
                !int.TryParse(pair[1],out _rewardDropId) || _rewardDropId<=0)
                throw new InvalidDataException(identity);
            InteractionId = unit;
        }
        if (kind == ObjectiveKind.Spirit)
        {
            string[] parts = identity.Split(':');
            if (parts.Length != 2 || !int.TryParse(parts[1], out int rule) || rule <= 0)
                throw new InvalidDataException(identity);
            VigourDropId = rule;
            identity = parts[0];
        }
        _ids = kind is ObjectiveKind.Unit or ObjectiveKind.Meditation or ObjectiveKind.Spirit or ObjectiveKind.Pickup or ObjectiveKind.Wine ?
            Array.ConvertAll(identity.Split(','), s => int.TryParse(s,out int i) && i>0 ? i : throw new InvalidDataException()) :
            Array.Empty<int>();
    }

    public bool Accepts(int map,int id) => map==Level && Array.IndexOf(_ids,id)>=0;
    public bool AcceptsReward(int map,int unit,int drop) => map==Level &&
        Kind==ObjectiveKind.InteractionReward && unit==InteractionId && drop==_rewardDropId;
    public bool Accepts(int map,string guid) => map==Level && _ids.Length==0 && Kind!=ObjectiveKind.InteractionReward &&
        string.Equals(Identity,guid,StringComparison.Ordinal);

    internal static IEnumerable<StoryStation> Additional(StoryStation station)
    {
        if (station.AnchorOnly || station.Objective == null) yield break;
        for (int i = 2; ; i++)
        {
            string id = FormattableString.Invariant($"{station.Id}#{i}");
            if (!Index.Value.TryGetValue(id, out var goal)) yield break;
            if (goal.Level != station.Objective.Level) throw new InvalidDataException(id);
            yield return new StoryStation(id, station.Chapter, station.Track, station.MapId, station.ShrineId, goal.Name, "");
        }
    }

    internal bool IsPrinceEncounter => Kind == ObjectiveKind.Spirit && Level == 20 && Identity == "202501:202501";

    public bool MatchesSpirit(int battle, int rule, bool? manual, bool? enabled)
    {
        if (Kind != ObjectiveKind.Spirit || !Accepts(Level,battle) || rule != VigourDropId) return false;
        // Both opponents share the encounter. The reward gate never changes the requested destination.
        if (IsPrinceEncounter) return manual == true && enabled.HasValue;
        return manual != true || enabled == true;
    }

    internal static MapObjective? For(StoryStation station)
    {
        if (station.AnchorOnly) return null;
        if (Index.Value.TryGetValue(station.Id,out var objective)) return objective;
        if (station.MapId > 0 && station.Id.StartsWith("collection:", StringComparison.Ordinal))
        {
            const string box = "collection:Chest:", plant = "collection:Harvest:";
            if (station.Id.StartsWith(box, StringComparison.Ordinal))
                return new MapObjective(ObjectiveKind.Chest, station.MapId, station.Id.Substring(box.Length), station.Name);
            if (station.Id.StartsWith(plant, StringComparison.Ordinal))
                return new MapObjective(ObjectiveKind.Harvest, station.MapId, station.Id.Substring(plant.Length), station.Name);
        }
        return null;
    }

    private static Dictionary<string,MapObjective> Load()
    {
        using var stream=typeof(MapObjective).Assembly.GetManifestResourceStream("WkAccess.objectives-21393610.tsv");
        using var reader=new StreamReader(stream ?? throw new InvalidDataException(), new UTF8Encoding(false,true));
        if (reader.ReadLine()!="id\ttype\tmap\tidentity\tname") throw new InvalidDataException();
        var result=new Dictionary<string,MapObjective>(StringComparer.Ordinal);
        while (reader.ReadLine() is string line)
        {
            var f=line.Split('\t');
            if (f.Length!=5 || !Enum.TryParse<ObjectiveKind>(f[1],out var type) ||
                !Enum.IsDefined(typeof(ObjectiveKind),type) || type == ObjectiveKind.Passage || !int.TryParse(f[2],out int level))
                throw new InvalidDataException();
            result.Add(f[0],new MapObjective(type,level,f[3],f[4]));
        }
        return result;
    }
}
