using System;
using System.Collections.Generic;

namespace WkAccess.Core.Exploration;

// Identities in 21393610's ordinary levels. No reference to a world, an actor or a location survives a leg.
public sealed class MapPassage
{
    public int Outside => Barrier.Level;
    public int Inside => Exit.Level;
    public int Shrine { get; }
    public int OpeningSequence { get; }
    public int VictorySequence { get; }
    public int Enemy { get; }
    public MapObjective Barrier { get; }
    public MapObjective Entrance { get; }
    public MapObjective Exit { get; }
    public MapObjective? Chest { get; }

    private MapPassage(int shrine, int opening, int victory, int enemy, MapObjective barrier,
        MapObjective entrance, MapObjective exit, string chest)
    {
        (Shrine, OpeningSequence, VictorySequence, Enemy) = (shrine, opening, victory, enemy);
        (Barrier, Entrance, Exit) = (barrier, entrance, exit);
        var box = CollectionCatalog.Default.Find("collection:Chest:" + chest)?.Anchor.Objective;
        if (box?.Level == Inside && box.Kind == ObjectiveKind.Chest) Chest = box;
    }

    private static MapObjective Gate(int level, int unit, string id) =>
        new(ObjectiveKind.Passage, level, id, "journey.gate." + unit.ToString(System.Globalization.CultureInfo.InvariantCulture), unit);

    private static readonly MapPassage Sand = new(2009, 20220011, 20220013, 302501,
        Gate(20, 2031, "1682625796119-00baab7a4d6badddbc7d289e708c12f8-BP_hys_icedoorinteract_C_2"),
        Gate(20, 2032, "1690224944841-6b25c5f04b1967cd5863e485d95e3cd9-HFM_HugeDoor_C_0"),
        Gate(24, 2033, "1689092339706-00baab7a4d6badddbc7d289e708c12f8-HFM_HugeDoor_C_1"),
        "1688597575162-6050e2c241f7a9484e3847bad0104ccd-BPO_TreasureBox_08_C_3");

    private static readonly MapPassage Water = new(1002, 10210011, 10210042, 390101,
        Gate(10, 1021, "1657054757882-8babc49d433d3a90e11ffca3c77fd39c-HFS_PuBu_C_1"),
        Gate(10, 1022, "1657054715897-8babc49d433d3a90e11ffca3c77fd39c-HFM_Stone_C_2"),
        Gate(12, 1022, "1660167918402-8babc49d433d3a90e11ffca3c77fd39c-HFS_PuBu_Water_C_1"),
        "1713912770072-DESKTOP-GSDCSVP-A683BBF446AB67E137F83786C6D81323-BPO_TreasureBox_01_C_1");

    // These interactions are directional. Only the game can change levels.
    internal static readonly MapObjective Pagoda = Gate(30, 9202, "1711213274349-Win7Base-Pc-7CA2173A48B61337DB36A48F8568736C-LYS_FTT_teleport_C_1");
    internal static readonly MapObjective ReturnTemple = Gate(92, 9204, "1711205881579-Win7Base-Pc-7CA2173A48B61337DB36A48F8568736C-LYS_FTT_teleport_C_2");
    internal static readonly MapObjective Mei = Gate(92, 9200, "1711138956229-Win7Base-Pc-82B68A2D496147AD6A076E8A3F5FED39-LYS_FTT_teleport_C_1");
    internal static readonly MapObjective PurpleCloud = Gate(40, 9203, "1713465574551-ce590800450b715f26121280f4cbce32-LYS_FTT_teleport_C_1");

    public static MapPassage? FromInside(int map) => map switch { 24 => Sand, 12 => Water, _ => null };
}

public enum JourneyLeg { Wait, Transfer, Passage, Objective, Anchor, Reward }

// The selected station remains the goal until a positive completion, cancellation or change of save.
public sealed class MapJourney
{
    public StoryStation Station { get; }
    public TravelGoal Goal { get; }
    public int FinalMap => Station.Objective?.Level ?? Station.MapId;
    public MapPassage? Passage => MapPassage.FromInside(FinalMap);
    public int ApproachMap => Passage?.Outside ?? FinalMap;
    public bool Dragon => Passage is { } p && Station.Objective is { Kind: ObjectiveKind.Unit } unit &&
        unit.Accepts(p.Inside, p.Enemy);
    public bool Victory { get; private set; }
    public bool Open { get; private set; }
    public bool VerifyChest => Dragon && Victory || Passage?.Chest is { } chest &&
        Station.Objective is { Kind: ObjectiveKind.Chest } box && box.Accepts(chest.Level, chest.Identity);
    public MapJourney(StoryStation station, string save, int cycle)
    {
        Station = station;
        Goal = new TravelGoal(save, cycle, station.Id);
        if (!Goal.Valid || FinalMap <= 0) throw new ArgumentException();
    }

    public bool Matches(string save, int cycle) => Goal.Save == save && Goal.Cycle == cycle;
    public StoryRequest TransferRequest() => new(StoryOperation.ViaShrine, Station);

    // A registered shrine can guide the player into a streamed encounter area.
    // Its identity never replaces the selected objective or grants a transfer.
    internal bool UsedGuide { get; private set; }
    internal bool CanGuide(int map, MapObjective goal) =>
        !UsedGuide && map == FinalMap && map == Station.MapId && !Station.AnchorOnly &&
        goal.Kind == ObjectiveKind.Unit && ReferenceEquals(goal, Station.Objective) &&
        StoryCatalog.Default.UniqueAnchor(Station) &&
        System.Linq.Enumerable.Contains(StoryCatalog.Default.Stations, Station);

    internal bool TakeGuide(int map, MapObjective goal, TravelPoint? registered, int? standingAt)
    {
        if (!CanGuide(map,goal) || registered == null || registered.MapId != map ||
            registered.Id != Station.ShrineId || registered.Id == standingAt) return false;
        UsedGuide = true;
        return true;
    }

    // A player may request a shrine transfer within the chapter before going through a gate.
    public bool NeedsLocalTransfer(int map, int? standingAt) =>
        Station.HasAnchor && Station.MapId == map && ApproachMap == map && standingAt != Station.ShrineId;

    public void Observe(int map, bool challenge, int sequence = 0, int killed = 0, bool barrierUsed = false)
    {
        if (challenge || Passage is not { } p) return;
        if (map == p.Outside && (sequence == p.OpeningSequence || barrierUsed)) Open = true;
        if (map == p.Inside && Dragon && (sequence == p.VictorySequence || killed == p.Enemy)) Victory = true;
    }

    public JourneyLeg Next(int map, bool combat, bool controllable, out MapObjective? step)
    {
        step = null;
        if (map <= 0 || combat || !controllable) return JourneyLeg.Wait;
        if (map == FinalMap)
        {
            if (Dragon && Victory)
            {
                step = Passage?.Chest;
                return step == null ? JourneyLeg.Wait : JourneyLeg.Reward;
            }
            step = Station.Objective;
            return step == null ? JourneyLeg.Anchor : JourneyLeg.Objective;
        }
        if (MapPassage.FromInside(map) is { } leave)
        {
            step = leave.Exit;
            return JourneyLeg.Passage;
        }
        if (Passage is { } p && p.Outside == map)
        {
            step = Open ? p.Entrance : p.Barrier;
            return JourneyLeg.Passage;
        }
        return JourneyLeg.Transfer;
    }

    private static TravelPoint? Find(IReadOnlyList<TravelPoint> available, int map, int shrine)
    {
        TravelPoint? match = null;
        foreach (var point in available)
        {
            if (point.Id != shrine || point.MapId != map) continue;
            if (match != null || point.GroupMapId <= 0 || point.Name.Length == 0) return null;
            match = point;
        }
        return match;
    }

    // Borrow only the matching encounter's shrine. The spirit remains the objective
    // after arrival. The player decides how to handle the encounter.
    private int SpiritShrine()
    {
        if (Station.Objective is not { Kind: ObjectiveKind.Spirit } spirit || spirit.Level != Station.MapId) return 0;
        string encounter;
        int shrine, battle;
        if (Station.Id == "collection:Spirit:8063" && spirit.IsPrinceEncounter)
            (encounter,shrine,battle) = ("c2-collect-princes",2002,202401);
        else if (Station.Id == "collection:Spirit:8036" && spirit.Level == 50 && spirit.Identity == "401501:401501")
            (encounter,shrine,battle) = ("c5-collect-captain",5005,401501);
        else return 0;
        var story = StoryCatalog.Default;
        foreach (var row in story.Stations)
            if (row.Id == encounter && row.Track == "collect" && row.Chapter == Station.Chapter &&
                row.MapId == spirit.Level && row.ShrineId == shrine && story.UniqueAnchor(row) &&
                row.Objective is { Kind: ObjectiveKind.Unit } unit && unit.Accepts(spirit.Level,battle))
                return shrine;
        return 0;
    }

    // A list of unlocked points proves neither connectivity nor a suitable alternative.
    // A locked, ambiguous or unanchored destination cannot authorize another transfer.
    public TravelPoint? Landing(IReadOnlyList<TravelPoint>? available, ShrinePreference preference)
    {
        if (available == null || preference == ShrinePreference.WalkOnly) return null;
        int preferred = Passage?.Shrine ?? Station.ShrineId;
        TravelPoint? Unique(int id) => Find(available, ApproachMap, id);
        if (preferred > 0) return Unique(preferred);
        if (SpiritShrine() is > 0 and var shrine)
        {
            var destination = Unique(shrine);
            return destination?.GroupMapId == ApproachMap ? destination : null;
        }
        foreach (int id in SurfaceTransfers.Ranked(Station.Objective))
            if (Unique(id) is { } station) return station;
        return null;
    }

    // Fall back to the next verifiable interaction if the exact destination is locked.
    // The stage is recomputed on each real map change and never advances on a button press.
    public MapObjective? Crossing(int map, IReadOnlyList<TravelPoint>? available, ShrinePreference preference,
        out TravelPoint? landing)
    {
        landing = null;
        if (map<=0 || map==FinalMap) return null;
        landing = Landing(available,preference);
        if (landing!=null) return null;
        if (map==92 && FinalMap==62) return MapPassage.Mei;
        if (map==92 && FinalMap==30) return MapPassage.ReturnTemple;
        if (map==40 && FinalMap==80) return MapPassage.PurpleCloud;

        TravelPoint? Entry(int level,int shrine) =>
            available==null || preference==ShrinePreference.WalkOnly || level==map ? null : Find(available,level,shrine);
        if (FinalMap==62) landing = Entry(92,9202);
        if (landing==null && FinalMap is 92 or 62)
        {
            if (map==30) return MapPassage.Pagoda;
            landing = Entry(30,3011);
        }
        if (FinalMap==80) landing = Entry(40,4028);
        return null;
    }

    public bool AcceptsLandingMap(int map) => map==ApproachMap ||
        FinalMap==62 && map==92 || FinalMap is 62 or 92 && map==30 || FinalMap==80 && map==40;

    public bool ConfirmChest(int map, string guid, bool afterInactive, bool challenge)
    {
        if (!VerifyChest || challenge || !afterInactive || Passage?.Chest?.Accepts(map, guid) != true) return false;
        _openedChest = true;
        return true;
    }

    private bool _openedChest;
    public StoryStation? NextCollection()
    {
        if (!_openedChest || !Dragon || !Victory || Station.Track != "collect") return null;
        bool found = false;
        foreach (var row in StoryCatalog.Default.Stations)
        {
            if (found && row.Chapter == Station.Chapter && row.Track == Station.Track) return row;
            if (row.Id == Station.Id) found = true;
        }
        return null;
    }
}
