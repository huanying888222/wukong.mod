using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using WkAccess.Core.Interface;

namespace WkAccess.Core.Exploration;

/// <summary>The shrine is a guide's starting point. It is not the objective or evidence of completion.</summary>
public sealed class StoryStation
{
    public string Id { get; }
    public int Chapter { get; }
    public string Track { get; }
    public int MapId { get; }
    public int ShrineId { get; }
    public string Name { get; }
    public string Details { get; }
    public bool HasAnchor => MapId > 0 && ShrineId > 0;
    public MapObjective? Objective { get; }
    public bool CanRoute => Objective != null || HasAnchor;
    public bool AnchorOnly { get; }

    internal StoryStation(string id, int chapter, string track, int map, int shrine, string name, string details,
        bool anchorOnly = false)
    {
        (Id, Chapter, Track) = (id, chapter, track);
        (MapId, ShrineId, Name, Details) = (map, shrine, name, details);
        AnchorOnly = anchorOnly;
        Objective = MapObjective.For(this);
    }

    // Only a visible anonymous shrine needs a synthetic identity. The catalog excludes colons.
    internal StoryStation(StoryStation source, string shrineName)
        : this(FormattableString.Invariant($"anchor:{source.MapId}:{source.ShrineId}"), source.Chapter,
            source.Track, source.MapId, source.ShrineId, shrineName, "", anchorOnly: true) { }

    internal StoryStation(string id, int chapter, string region, MapObjective source)
        : this(id,chapter,"collect",source.Level,0,region,"") => Objective = source;

    internal StoryStation(int chapter, string region, MapObjective source)
        : this(FormattableString.Invariant($"drop:{source.Level}:{source.SourceBattleId}:{source.Identity}"),
            chapter, "collect", source.Level, 0, region, "")
        => Objective = source;
}

/// <summary>Preserve author order. An ambiguous identity or a malformed route invalidates the catalog.</summary>
public sealed class StoryCatalog
{
    private const string Header = "id\tchapter\ttrack\tmap\tshrine\tname\tdetails";
    private static readonly StoryCatalog Empty = new(Array.Empty<StoryStation>());
    private static readonly Lazy<StoryCatalog> Resource = new(Load);
    public static StoryCatalog Default => Resource.Value;
    public IReadOnlyList<StoryStation> Stations { get; }

    private readonly Dictionary<int, int> _maps = new();

    private StoryCatalog(IReadOnlyList<StoryStation> stations)
    {
        Stations = stations;
        // A discovery snapshot only names the shrine ID. Reject ambiguous map assignments.
        foreach (var station in stations)
        {
            if (!station.HasAnchor) continue;
            _maps[station.ShrineId] = _maps.TryGetValue(station.ShrineId, out int map) && map != station.MapId
                ? 0 : station.MapId;
        }
    }

    internal bool UniqueAnchor(StoryStation station) =>
        station.HasAnchor && _maps[station.ShrineId] == station.MapId;

    private static StoryCatalog Load()
    {
        try
        {
            using var stream = typeof(StoryCatalog).Assembly.GetManifestResourceStream("WkAccess.story-21393610.tsv");
            if (stream == null) return Empty;
            using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
            return Read(reader);
        }
        catch (IOException) { return Empty; }
        catch (DecoderFallbackException) { return Empty; }
    }

    public static StoryCatalog Read(TextReader reader)
    {
        if (reader.ReadLine() != Header) return Empty;
        var rows = new List<StoryStation>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is string row)
        {
            if (row.Length == 0) continue;
            var fields = row.Split('\t');
            if (fields.Length != 7 || !ValidId(fields[0]) || !ids.Add(fields[0]) ||
                !Number(fields[1], out int chapter) || chapter is < 1 or > 6 ||
                fields[2] is not ("main" or "side" or "collect") ||
                !Number(fields[3], out int map) || !Number(fields[4], out int shrine)) return Empty;
            string name = FocusReader.Plain(fields[5]);
            if (name.Length == 0) return Empty;
            rows.Add(new StoryStation(fields[0], chapter, fields[2], map, shrine, name, FocusReader.Plain(fields[6])));
        }
        return new StoryCatalog(rows.AsReadOnly());
    }

    private static bool ValidId(string id)
    {
        if (id.Length == 0) return false;
        foreach (char c in id)
            if (c is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '-')) return false;
        return true;
    }

    private static bool Number(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out value);
}
