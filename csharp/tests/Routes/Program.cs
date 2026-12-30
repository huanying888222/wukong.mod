global using WkAccess.Core.Interface;
using WkAccess.Core.Exploration;
using WkAccess.Integration;
using WkAccess.Core.Speech;
using WkAccess.A11y;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class GestureChecks
{
    public static long Checks { get; private set; }
    public static void Require(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException(detail);
        Checks++;
    }
}

internal static class ReaderChecks
{
    internal static IReadOnlyDictionary<string,string> Labels => Catalog.Labels;
}

internal static class Output
{
    public static string? Take(RouteOutput output, SpeechPriority priority)
    {
        if (!A11yTolk.Speech.TryDequeue(out var line)) return null;
        Require(output.Queue.Current?.Priority == priority, $"priority for {line}");
        Require(A11yTolk.Speech.Count == 0, "duplicate speech: " + string.Join(" / ", A11yTolk.Speech));
        return line;
    }
    public static void Expect(RouteOutput output, string? expected, SpeechPriority priority)
    {
        var line = Take(output, priority);
        Require(line == expected, $"expected [{expected}], got [{line}]");
    }
}

internal static class Program
{
    private static void LiveChanges()
    {
        var context = new WkAccess.Speech.RouteContext();
        Require(context.Post(_ => {}), "live context");
        context.Stopped = true;
        Require(!context.Post(_ => throw new Exception()), "late callback after shutdown");
        foreach (int map in new[] {9,98})
        {
            for (int mask = 0; mask < 128; mask++)
            {
                bool Bit(int bit) => (mask & (1 << bit)) != 0;
                Require(FlightPath.Eligible(map, Bit(0), Bit(1), Bit(2), Bit(3), !Bit(4), !Bit(5), Bit(6))
                    == (mask == 127), $"flight guards map={map} flags={mask}");
            }
        }
        var words = new List<string?>();
        var state = new InteractionState(ReaderChecks.Labels, words.Add, _ => { });
        var a = new NearbyId(1, "chest1", 1);
        var b = new NearbyId(1, "chest2", 1);
        void Select(NearbyId id, bool available) => state.Show(id, "宝箱", "打开", available,
            available ? "" : "需要钥匙", 0, announceSelection:false);
        Select(a,false);
        Select(a,false);
        Require(!words.Any(s=>s!=null) && state.Current == a, "selection must remain silent");
        Select(a,true);
        Select(a,true);
        Require(words.Count(s=>s!=null)==1 && words[^1]=="宝箱\n打开\n可交互", "speak a condition change exactly once");
        Select(b,true);
        Require(words.Count(s=>s!=null)==1 && state.Current == b, "next selection must remain silent");
        Select(b,false);
        Require(words.Count(s=>s!=null)==2 && words[^1]=="宝箱\n打开\n暂不可交互\n需要钥匙", "speak a newly unmet condition");
    }

    internal static void Main()
    {
        Action[] groups =
        {
            LiveChanges, RouteNoticeChecks.Run, CorridorChecks.Run, FlightChecks.Run, InteractionChecks.Run, InteractionAccessChecks.Run,
            AreaChecks.Region, AreaChecks.Revival, AreaChecks.Cloud, AtlasChecks.Region, AtlasChecks.Markers,
            AtlasChecks.Pins, TerrainChecks.Run, AheadChecks.Run,
            NearbyTargetsChecks.Run, ShrineChecks.Focus, ShrineChecks.Compare, ShrineChecks.Transit,
            ShrineJourneyChecks.Run, ShrineSearchChecks.Run, StoryChecks.Run, CollectionChecks.Places,
            CollectionChecks.Items, CollectionChecks.Sources, CollectionChecks.Spoilers, BossRewardChecks.Run,
            TeleportChecks.Run, WalkSimulationChecks.Run, SteeringChecks.Run, RoutePlannerChecks.Cues, RoutePlannerChecks.Routes
        };
        foreach (var group in groups)
        {
            long previous = GestureChecks.Checks;
            group();
            Console.WriteLine($"{group.Method.DeclaringType!.Name}.{group.Method.Name} passed {GestureChecks.Checks-previous}");
        }
        Console.WriteLine($"Routes passed {groups.Length} groups and {GestureChecks.Checks} assertions.");
    }
}
