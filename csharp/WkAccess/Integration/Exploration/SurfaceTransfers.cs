using System;
using System.Collections.Generic;
using System.IO;

namespace WkAccess.Core.Exploration;

// Only map/instance identities and ordered shrine IDs survive the build. The native game
// list still decides whether any of them can be used; replan after the actual landing.
internal static class SurfaceTransfers
{
    private static readonly Lazy<Dictionary<(int,string),int[]>> Links = new(Load);

    private static Dictionary<(int,string),int[]> Load()
    {
        using var stream = typeof(SurfaceTransfers).Assembly.GetManifestResourceStream("WkAccess.transfers-21393610.tsv");
        using var reader = new StreamReader(stream ?? throw new InvalidDataException());
        if (reader.ReadLine()!="map\tidentity\tshrines") throw new InvalidDataException();
        var result = new Dictionary<(int,string),int[]>();
        while (reader.ReadLine() is string line)
        {
            var cells = line.Split('\t');
            if (cells.Length!=3 || !int.TryParse(cells[0],out int map) || map<=0 || cells[1].Length==0)
                throw new InvalidDataException();
            var used = new HashSet<int>();
            var stations = Array.ConvertAll(cells[2].Split(','), s =>
                int.TryParse(s,out int id) && id>0 && used.Add(id) ? id : throw new InvalidDataException());
            result.Add((map,cells[1]),stations);
        }
        return result;
    }

    internal static IEnumerable<int> Ranked(MapObjective? target) =>
        target is { Kind:ObjectiveKind.Chest or ObjectiveKind.Harvest or ObjectiveKind.Scene } &&
        Links.Value.TryGetValue((target.Level,target.Identity),out var points) ? points : Array.Empty<int>();
}
