using System.Collections.Generic;

namespace WkAccess.Core.Exploration;

// Point IDs identify the meditation reward, never the completion of a multi-objective station.
// Do not derive progress from a temple, a translated name, or a nearby coordinate.
public static class StoryMeditation
{
    public static int Point(string station) => station switch
    {
        "c1-collect-cliff" => 1004,
        "c1-main-guard" or "c1-collect-guard" => 1006,
        "c1-side-horse" or "c1-collect-horse" => 1007,
        "c2-collect-slope" => 2001,
        "c2-side-dog" or "c2-collect-dog" => 2002,
        "c2-side-furnace" or "c2-collect-furnace" => 2003,
        "c2-main-tiger" or "c2-collect-tiger" => 2004,
        "c2-side-sober" or "c2-collect-sober" => 2005,
        "c2-side-beetle" or "c2-collect-beetle" => 2006,
        "c3-main-lake" or "c3-collect-lake" => 3001,
        "c3-collect-cave" => 3002,
        "c3-main-statues" or "c3-collect-statues" => 3003,
        "c3-main-white" or "c3-collect-white" => 3004,
        "c3-side-impure" or "c3-collect-impure" => 3005,
        "c4-side-arms" or "c4-collect-arms" => 4001,
        "c4-main-centipede" or "c4-collect-centipede" => 4002,
        "c4-side-frog" or "c4-collect-frog" => 4003,
        "c4-side-commander" or "c4-collect-commander" => 4004,
        "c4-main-temple" or "c4-collect-temple" => 4005,
        "c4-side-scorpion" or "c4-collect-scorpion" => 4006,
        "c5-main-keeper" or "c5-collect-keeper" => 5001,
        "c5-collect-bridge" => 5002,
        "c5-side-mushroom" or "c5-collect-mushroom" => 5003,
        "c5-side-pit" or "c5-collect-pit" => 5004,
        _ => 0
    };

    internal static string? Detail(StoryStation station, HashSet<int>? awarded,
        IReadOnlyDictionary<string, string> labels)
    {
        if (station.AnchorOnly || awarded == null) return null;
        int point = Point(station.Id);
        if (point != 0 && point / 1000 == station.Chapter)
            return labels[awarded.Contains(point) ? "story.meditation.done" : "story.meditation.remaining"];
        if (station.Id != "c" + station.Chapter + "-collect-check") return null;
        int total = 0, count = 0;
        foreach (var row in CollectionCatalog.Default.Items)
        {
            if (row.Kind != CollectionKind.Meditation || station.Chapter != 6 && row.Chapter != station.Chapter) continue;
            total++;
            if (awarded.Contains(row.Family[0])) count++;
        }
        return total == 0 ? null : string.Format(labels[station.Chapter == 6 ?
            "story.meditation.all" : "story.meditation.chapter"], count, total);
    }
}
