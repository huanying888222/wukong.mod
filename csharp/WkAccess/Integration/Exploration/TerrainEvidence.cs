using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using WkAccess.Core.Navigation;
using WkAccess.Integration;

namespace WkAccess.Core.Exploration;

public enum TerrainSite
{
    None, Wood, Ravine, Bridge, StoneBridge, Log, SuspensionBridge, BridgeSteps, Stairs,
    PavilionBase, Pavilion, CaveFloor, Cave, Level, Slope, Steep,
    Grass, Water, Cloud, Stone, Mud, Soil, Timber, Sand, SlidingSand, Snow, Ice, Lava,
    Yin, Yang, Blood, SlidingSnow, SlidingIce, Marsh, Cricket, UnderBridge
}

/// <summary>Local support samples only. Gaps carry no evidence of either terrain or connectivity.</summary>
public static class TerrainEvidence
{
    private readonly struct Sample
    {
        public readonly int Level, Region;
        public readonly TerrainSite Site;
        public readonly WorldPoint Ground;
        public Sample(int level, int region, TerrainSite site, WorldPoint ground) =>
            (Level, Region, Site, Ground) = (level, region, site, ground);
    }

    private static readonly Sample[] Samples = Load();
    private const double Horizontal = .8, Vertical = .35;
    private static readonly Dictionary<string, TerrainSite> Meshes = LoadMeshes();

    private static Dictionary<string, TerrainSite> LoadMeshes()
    {
        using var stream = typeof(TerrainEvidence).Assembly.GetManifestResourceStream("WkAccess.terrain-meshes-21393610.tsv");
        using var reader = new StreamReader(stream ?? throw new InvalidDataException());
        if (reader.ReadLine() != "object\tsite") throw new InvalidDataException();
        var assets = new Dictionary<string, TerrainSite>(StringComparer.Ordinal);
        while (reader.ReadLine() is string line)
        {
            var fields = line.Split('\t');
            if (fields.Length != 2 || !fields[0].StartsWith("/Game/", StringComparison.Ordinal) ||
                !Enum.TryParse(fields[1], out TerrainSite site) || site.ToString() != fields[1] ||
                site is not (TerrainSite.Bridge or TerrainSite.StoneBridge or TerrainSite.Log or
                    TerrainSite.SuspensionBridge or TerrainSite.BridgeSteps or TerrainSite.Stairs or
                    TerrainSite.PavilionBase or TerrainSite.CaveFloor))
                throw new InvalidDataException();
            assets.Add(fields[0], site);
        }
        return assets;
    }

    public static TerrainSite Mesh(string? path) =>
        path != null && Meshes.TryGetValue(path, out var site) ? site : TerrainSite.None;

    // ESceneItemSurfaceType belongs to the game's embedded schema. Unknown versions stay unknown.
    public static TerrainSite Material(string? type) => type switch
    {
        "GrassSurface" => TerrainSite.Grass,
        "WaterSurface" => TerrainSite.Water,
        "CloudSurface" => TerrainSite.Cloud,
        "StoneSurface" => TerrainSite.Stone,
        "MudSurface" => TerrainSite.Mud,
        "SoilSurface" => TerrainSite.Soil,
        "WoodSurface" => TerrainSite.Timber,
        "HfmsoftSandSurface" => TerrainSite.Sand,
        "GlideSandSurface" => TerrainSite.SlidingSand,
        "SnowSurface" => TerrainSite.Snow,
        "IceSurface" => TerrainSite.Ice,
        "LavaSurface" => TerrainSite.Lava,
        "YinSurface" => TerrainSite.Yin,
        "YangSurface" => TerrainSite.Yang,
        "BloodSurface" => TerrainSite.Blood,
        "GlideSnow" => TerrainSite.SlidingSnow,
        "GlideIce" => TerrainSite.SlidingIce,
        "BajieMud" => TerrainSite.Marsh,
        "CricketBody" => TerrainSite.Cricket,
        _ => TerrainSite.None
    };

    // Describe a walkable contact, not the character's pitch or a map-layer height.
    public static TerrainSite Incline(double normalZ) =>
        !(normalZ > 0 && normalZ <= 1.0001) ? TerrainSite.None :
        normalZ <= Math.Cos(Math.PI / 6) ? TerrainSite.Steep :
        normalZ <= Math.Cos(Math.PI / 18) ? TerrainSite.Slope : TerrainSite.Level;

    internal static bool OnBridge(TerrainSite site) => site is TerrainSite.Wood or TerrainSite.Bridge or
        TerrainSite.StoneBridge or TerrainSite.SuspensionBridge or TerrainSite.Log or TerrainSite.BridgeSteps;

    internal static TerrainSite WithOverhead(TerrainSite ground, TerrainSite roof) =>
        !OnBridge(ground) && OnBridge(roof) ? TerrainSite.UnderBridge : ground;

    // Keep one concrete name. Slope alone cannot distinguish sliding surfaces
    // from ordinary rock. The detailed position query still includes the grade.
    internal static TerrainSite AutomaticSite(TerrainSite structure, TerrainSite material, TerrainSite grade) =>
        structure != TerrainSite.None ? structure :
        material != TerrainSite.None ? material : grade;

    public static TerrainSite Structure(TerrainSite floor, bool covered) => (floor, covered) switch
    {
        (TerrainSite.PavilionBase, true) => TerrainSite.Pavilion,
        (TerrainSite.CaveFloor, true) => TerrainSite.Cave,
        _ => floor
    };

    // Both the cached movement hit and the character's current capsule origin are in metres.
    public static bool IsContact(WorldPoint floor, WorldPoint centre, double radius, double half, double step) =>
        floor.Valid && centre.Valid && radius > 0 && half >= radius && step > 0 &&
        WorldPoint.Finite(radius + half + step) && floor.HorizontalTo(centre) <= radius + .02 &&
        Math.Abs(centre.Z - half - floor.Z) <= step;

    // 21393610 LevelDesc repeats the same caption on two different maps.
    // Rebirth points 1013 and 2018 identify the locations. Rebirth area 2005
    // supplies the spelling used by the shrine UI. Never replace part of a name.
    internal static string MapTitle(int level, string original) => level switch
    {
        12 or 14 => Catalog.Labels["place.woodDragonMap"],
        24 or 26 => Catalog.Labels["place.dustDragonMap"],
        25 => Catalog.Labels["place.sahaliMap"],
        _ => PlaceTitle(level, original)
    };

    internal static string PlaceTitle(int level, string original)
    {
        if (string.IsNullOrWhiteSpace(original)) return "";
        string name = original.Trim();
        if (level is 14 or 26 or 27 or 33 or 63 && name.EndsWith("BR", StringComparison.Ordinal))
            name = name.Substring(0, name.Length - 2).TrimEnd();
        // Area and level tables differ in their spacing around the middle dot.
        if (name.IndexOf('·') >= 0) name = name.Replace(" ·", "·").Replace("· ", "·");
        return (level, name) switch
        {
            (12 or 14, "尺木林") => Catalog.Labels["place.woodDragon"],
            (24 or 26, "尺木林") => Catalog.Labels["place.dustDragon"],
            (12 or 14, "黑风山 尺木林" or "黑风山·尺木林") => Catalog.Labels["place.woodDragonMap"],
            (24 or 26, "黄风岭 尺木林" or "黄风岭·尺木林" or "黄风岭 藏龙洞") => Catalog.Labels["place.dustDragonMap"],
            (25, "斯哈哩国") => Catalog.Labels["place.sahali"],
            (25, "隐·斯哈哩国") => Catalog.Labels["place.sahaliMap"],
            _ => name
        };
    }

    // A named subarea is optional. A unique live area record and a verified map
    // are required, including when several layers have the same spoken region.
    public static string TargetArea(int rowId, string map, string local, string region)
    {
        if (rowId <= 0 || string.IsNullOrWhiteSpace(map)) return "";
        string place = string.IsNullOrWhiteSpace(local) ? region : local;
        if (string.IsNullOrWhiteSpace(place)) return "";
        return place == map ? map : map + "，" + place;
    }

    public static bool SameTargetArea(int offeredId, string offeredName, int currentId, string currentName) =>
        offeredId > 0 && currentId == offeredId && !string.IsNullOrWhiteSpace(offeredName) &&
        string.Equals(currentName, offeredName, StringComparison.Ordinal);

    private static Sample[] Load()
    {
        using var stream = typeof(TerrainEvidence).Assembly.GetManifestResourceStream("WkAccess.terrain-21393610.csv");
        if (stream == null) return Array.Empty<Sample>();
        using var reader = new StreamReader(stream);
        if (reader.ReadLine() != "level,region,site,x_cm,y_cm,floor_cm") return Array.Empty<Sample>();
        var rows = new List<Sample>();
        static bool Number(string value, out double number) =>
            double.TryParse(value, NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out number) && WorldPoint.Finite(number);
        while (reader.ReadLine() is string line)
        {
            var fields = line.Split(',');
            if (fields.Length != 6 || !int.TryParse(fields[0], out int level) || !int.TryParse(fields[1], out int region) ||
                !Enum.TryParse<TerrainSite>(fields[2], out var site) || site is not (TerrainSite.Wood or TerrainSite.Ravine) ||
                site.ToString() != fields[2] || !Number(fields[3], out var x) ||
                !Number(fields[4], out var y) || !Number(fields[5], out var z)) return Array.Empty<Sample>();
            rows.Add(new Sample(level, region, site, WorldPoint.FromCentimetres(x, y, z)));
        }
        return rows.ToArray();
    }

    // The actor's origin is only a cheap horizontal prefilter. Identification requires a live floor.
    public static bool NearSample(int level, WorldPoint actor)
    {
        if (!actor.Valid) return false;
        foreach (var row in Samples)
            if (row.Level == level && row.Ground.HorizontalTo(actor) <= Horizontal + 1) return true;
        return false;
    }

    public static TerrainSite Identify(int level, int region, WorldPoint? support)
    {
        if (support is not WorldPoint ground || !ground.Valid) return TerrainSite.None;
        var match = TerrainSite.None;
        foreach (var row in Samples)
        {
            if (row.Level != level || row.Region != region || Math.Abs(ground.Z - row.Ground.Z) > Vertical ||
                ground.HorizontalTo(row.Ground) > Horizontal) continue;
            if (match != TerrainSite.None && match != row.Site) return TerrainSite.None;
            match = row.Site;
        }
        return match;
    }

    // A sample only directs the query. Check the live geometry and the sightline before
    // returning a nearby landmark, even when a player's feet are on the same layer.
    public static void CheckLandmarks(int level, int region, TerrainSurvey survey,
        IReadOnlyDictionary<string, string> text, Func<WorldPoint, bool> visible)
    {
        var current = Identify(level, region, survey.Origin);
        foreach (var row in Samples)
            if (row.Level == level && row.Region == region && row.Site != current &&
                Math.Abs(row.Ground.Z - survey.Origin.Z) <= 2 && row.Ground.DistanceTo(survey.Origin) <= 15 &&
                visible(row.Ground))
                survey.Landmark(text["terrain.landmark." + row.Site], row.Ground);
    }

    public static string Location(IReadOnlyDictionary<string, string> text, TerrainSite site, string area, string map,
        WorldPoint? coordinates = null, string local = "", int? layer = null,
        TerrainSite material = TerrainSite.None, TerrainSite grade = TerrainSite.None, double? yaw = null)
    {
        string Label(TerrainSite kind) => kind == TerrainSite.None ? "" : text["terrain." + kind];
        string position = coordinates is WorldPoint p && p.Valid
            ? string.Format(System.Globalization.CultureInfo.InvariantCulture, text["terrain.coordinates"], p.X * 100, p.Y * 100, p.Z * 100)
            : "";
        string stratum = layer.HasValue && position.Length != 0 ? string.Format(text["terrain.layer"], layer) : "";
        string facing = yaw is double angle && WorldPoint.Finite(angle)
            ? string.Format(text["route.facing"], new DirectionText(text).Facing(angle)) : "";
        string report = AreaState.Place(text, facing, Label(site), Label(material), grade == TerrainSite.Level ? "" : Label(grade),
            local, area, map, stratum, position);
        return report.Length == 0 ? text["terrain.noPosition"] : report;
    }
}
