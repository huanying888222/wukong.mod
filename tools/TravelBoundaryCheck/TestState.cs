using System.Threading;
using WkAccess.BM.Navigation;

namespace WkAccess.TravelBoundaryCheck;

public static class TestClock
{
    static int _tick = 10000;
    public static int TickCount => Volatile.Read(ref _tick);
    public static void Set(int value) => Volatile.Write(ref _tick, value);
    public static void Advance(int ms) => Interlocked.Add(ref _tick, ms);
    public static void Reset() => Volatile.Write(ref _tick, 10000);
}

public sealed class FakePawn : APawn
{
    public string DisplayName = "player";
    public FVector Position;
    public override FVector GetActorLocation() => Position;
}

public sealed class FakeActor : AActor
{
    public string DisplayName = "";
    public FVector Position;
    public BUC_UnitBarInfoData? UnitBar;
    public BUC_InteractData? Interact;
    public override FVector GetActorLocation() => Position;
}

public static partial class NavTestState
{
    public static readonly object Sync = new();
    public static readonly List<LogEntry> Logs = new();
    public static readonly List<SpeechEntry> Speeches = new();
    public static readonly List<RouteCall> RouteCalls = new();
    public static readonly List<TeleportBoundaryCall> TeleportCalls = new();
    public static readonly List<GenericCall> GenericCalls = new();

    static readonly List<(object Ref, string Label)> _labels = new();
    static readonly List<(AActor Actor, BUS_GSEventCollection Col)> _busCollections = new();
    static readonly List<(StoryData.StoryStation Station, StoryData.StationResolve Resolve)> _resolves = new();

    public static FakePawn? Pawn;
    public static FakePawn? LastPawn;
    public static UWorld? World;
    public static AController? Controller;
    public static string PlayerYawText = "0";
    public static double PlayerYaw = 0;
    public static bool Tutorial;
    public static string CurrentMapName = "test-map";
    public static bool SettingsOpen;
    public static bool MenuGateAllowed = true;
    public static string MenuGateWhy = "ok";
    public static bool SpatialBeepReady;
    public static bool PreloadEnabled;
    public static bool TeleportMoveEnabled = true;
    public static bool TeleportMoveThrows;
    public static bool InteractLandingAvailable;
    public static FVector? InteractLandingOverride;
    public static bool FacingAvailable;
    public static float FacingYaw;
    public static float WorldHpPercent = -1f;
    public static bool MapBoundsResult = true;
    public static string MapBoundsMode = "same";
    public static GameTargetLock.NativeUnlock NativeReleaseResult = GameTargetLock.NativeUnlock.Released;
    public static AActor? NativeLockActor;
    public static ELockTargetWayType NativeLockWay = ELockTargetWayType.Manual;
    public static BPS_GSEventCollection? BpsCollection;
    public static string DefeatName = "";
    public static bool PreloadedTask;
    public static int PreloadArmCount;
    public static int PreloadReleaseCount;
    public static readonly List<string> Completion = new();
    public static int ForceReannounceCount;
    public static int ConfirmedCleanupCount;
    public static string LastTeleportOutcome = "";
    public static bool FThreadingQueueMode;
    public static int GameThreadCallCount;
    public static int QueuedGameThreadCount;
    public static NavMenu.NavPoint? SonarMarkerPoint;
    public static long SonarMarkerAttachedMs;
    public static readonly Dictionary<string, string> KeyTexts = new();

    public static StoryData.StoryChapter? Chapter;
    public static int CurrentChapter;
    public static int CurrentLevelId = -1;
    public static int CurrentChapterEvent = -1;

    public static int StoryCurrentChapterOverride = -1;
    public static FVector? StoryResolvePlayerPos;

    public static void Reset()
    {
        lock (Sync)
        {
            Logs.Clear();
            Speeches.Clear();
            RouteCalls.Clear();
            TeleportCalls.Clear();
            GenericCalls.Clear();
            _labels.Clear();
            _busCollections.Clear();
            _resolves.Clear();
            Pawn = null;
            LastPawn = null;
            World = new UWorld();
            Controller = new AController();
            PlayerYaw = 0;
            PlayerYawText = "0";
            Tutorial = false;
            CurrentMapName = "test-map";
            SettingsOpen = false;
            MenuGateAllowed = true;
            MenuGateWhy = "ok";
            SpatialBeepReady = false;
            PreloadEnabled = false;
            TeleportMoveEnabled = true;
            TeleportMoveThrows = false;
            InteractLandingAvailable = false;
            InteractLandingOverride = null;
            FacingAvailable = false;
            FacingYaw = 0;
            WorldHpPercent = -1f;
            MapBoundsResult = true;
            MapBoundsMode = "same";
            NativeReleaseResult = GameTargetLock.NativeUnlock.Released;
            NativeLockActor = null;
            NativeLockWay = ELockTargetWayType.Manual;
            BpsCollection = new BPS_GSEventCollection();
            DefeatName = "";
            PreloadedTask = false;
            PreloadArmCount = 0;
            PreloadReleaseCount = 0;
            Completion.Clear();
            ForceReannounceCount = 0;
            ConfirmedCleanupCount = 0;
            LastTeleportOutcome = "";
            FThreadingQueueMode = false;
            GameThreadCallCount = 0;
            QueuedGameThreadCount = 0;
            SonarMarkerPoint = null;
            SonarMarkerAttachedMs = 0;
            KeyTexts.Clear();
            KeyTexts["kb.lock.teleport"] = "Shift+回车";
            KeyTexts["kb.world.lock"] = "回车";
            Chapter = null;
            CurrentChapter = 0;
            CurrentLevelId = -1;
            CurrentChapterEvent = -1;
            StoryCurrentChapterOverride = -1;
            StoryResolvePlayerPos = null;
            TestClock.Reset();
        }
        TravelTestState.ResetAll();
    }

    public static void RecordLog(string level, string text)
    {
        lock (Sync)
        {
            Logs.Add(new LogEntry { Level = level, Text = text });
            if (text.Contains("结果=ConfirmedArrived", StringComparison.Ordinal))
            {
                Completion.Add("确认");
                LastTeleportOutcome = "ConfirmedArrived";
            }
            else if (text.Contains("结果=Failed", StringComparison.Ordinal))
            {
                LastTeleportOutcome = "Failed";
            }
            else if (text.Contains("结果=Unconfirmed", StringComparison.Ordinal))
            {
                LastTeleportOutcome = "Unconfirmed";
            }
            else if (text.Contains("结果=Superseded", StringComparison.Ordinal))
            {
                LastTeleportOutcome = "Superseded";
            }
            if (text.Contains("传送完成：解除导航", StringComparison.Ordinal))
                { ConfirmedCleanupCount++; Completion.Add("清理"); }
        }
    }

    public static void RecordSpeech(string text, bool interrupt, bool bypassSuppress, bool bypassBannerHold)
    {
        lock (Sync)
        {
            if (text.StartsWith("已到达",StringComparison.Ordinal)) Completion.Add("到达");
            Speeches.Add(new SpeechEntry
            {
                Text = text,
                Interrupt = interrupt,
                BypassSuppress = bypassSuppress,
                BypassBannerHold = bypassBannerHold,
            });
        }
    }

    public static void RecordRoute(RouteCall call)
    {
        lock (Sync) RouteCalls.Add(call);
    }

    public static void RecordTeleport(TeleportBoundaryCall call)
    {
        lock (Sync)
        {
            if (call.Kind == "ForceReannounce") Completion.Add("补报");
            TeleportCalls.Add(call);
        }
    }

    public static void RecordGeneric(string kind, IEnumerable<KeyValue>? args, string result = "")
    {
        lock (Sync)
        {
            GenericCalls.Add(new GenericCall
            {
                Kind = kind,
                Args = args?.ToList() ?? new List<KeyValue>(),
                Result = result,
            });
        }
    }

    public static void RecordPreloadArm()
    {
        lock (Sync) PreloadArmCount++;
    }

    public static void RecordPreloadRelease()
    {
        lock (Sync) PreloadReleaseCount++;
    }

    public static void RecordForceReannounce()
    {
        lock (Sync) ForceReannounceCount++;
    }

    public static void RecordGameThreadCall(bool queued)
    {
        lock (Sync)
        {
            GameThreadCallCount++;
            if (queued) QueuedGameThreadCount++;
        }
    }

    public static string Label(object? obj, string? label = null)
    {
        if (obj == null) return "null";
        lock (Sync)
        {
            for (int i = 0; i < _labels.Count; i++)
            {
                if (ReferenceEquals(_labels[i].Ref, obj))
                {
                    if (label != null && _labels[i].Label != label)
                        throw new InvalidOperationException($"对象已有标签 {_labels[i].Label}，不能再标为 {label}");
                    return _labels[i].Label;
                }
                if (label != null && _labels[i].Label == label)
                    throw new InvalidOperationException($"标签 {label} 已属于另一个对象");
            }
            var assigned = label ?? ("unlabeled#" + (_labels.Count + 1));
            _labels.Add((obj, assigned));
            return assigned;
        }
    }

    public static string LabelActor(AActor? actor, string? label = null) => Label(actor, label);

    public static object? LastStartOwner()
    {
        lock (Sync)
        {
            for (int i = RouteCalls.Count - 1; i >= 0; i--)
                if (RouteCalls[i].Kind == "StartFollowTo") return RouteCalls[i].Owner;
            return null;
        }
    }

    public static object? LastStopOwner()
    {
        lock (Sync)
        {
            for (int i = RouteCalls.Count - 1; i >= 0; i--)
                if (RouteCalls[i].Kind == "StopIfOwner") return RouteCalls[i].Owner;
            return null;
        }
    }

    public static int CountRouteCalls(string kind)
    {
        lock (Sync) return RouteCalls.Count(c => c.Kind == kind);
    }

    public static BusCollectionBus GetBus(AActor actor)
    {
        lock (Sync)
        {
            foreach (var pair in _busCollections)
                if (ReferenceEquals(pair.Actor, actor)) return new BusCollectionBus(pair.Col);
            var col = new BUS_GSEventCollection();
            _busCollections.Add((actor, col));
            return new BusCollectionBus(col);
        }
    }

    public static BUS_GSEventCollection GetBusRaw(AActor actor)
    {
        lock (Sync)
        {
            foreach (var pair in _busCollections)
                if (ReferenceEquals(pair.Actor, actor)) return pair.Col;
            var col = new BUS_GSEventCollection();
            _busCollections.Add((actor, col));
            return col;
        }
    }

    public static BUS_GSEventCollection? PeekBus(AActor actor)
    {
        lock (Sync)
        {
            foreach (var pair in _busCollections)
                if (ReferenceEquals(pair.Actor, actor)) return pair.Col;
            return null;
        }
    }

    public static void AddResolve(StoryData.StoryStation station, StoryData.StationResolve? resolve)
    {
        lock (Sync)
        {
            for (int i = 0; i < _resolves.Count; i++)
            {
                if (ReferenceEquals(_resolves[i].Station, station))
                {
                    if (resolve == null) _resolves.RemoveAt(i);
                    else _resolves[i] = (station, resolve);
                    return;
                }
            }
            if (resolve != null) _resolves.Add((station, resolve));
        }
    }

    public static StoryData.StationResolve? FindResolve(StoryData.StoryStation station)
    {
        lock (Sync)
        {
            foreach (var pair in _resolves)
                if (ReferenceEquals(pair.Station, station)) return pair.Resolve;
            return null;
        }
    }

    public static FakeActor AddActor(string name, FVector pos, BUC_UnitBarInfoData? bar = null, BUC_InteractData? interact = null, string? label = null)
    {
        var a = new FakeActor { DisplayName = name, Position = pos, UnitBar = bar, Interact = interact };
        lock (Sync)
        {
            Label(a, label ?? name);
            if (World != null) World.Actors.Add(a);
        }
        return a;
    }

    public static void AddActor(AActor actor)
    {
        lock (Sync)
        {
            if (World != null) World.Actors.Add(actor);
        }
    }

    public static void SetPawn(FVector pos, string name = "player", string? label = null)
    {
        lock (Sync)
        {
            Pawn = new FakePawn { DisplayName = name, Position = pos };
            LastPawn = Pawn;
            Label(Pawn, label ?? name);
            if (World != null) World.Actors.Add(Pawn);
        }
    }

    public static void EnsurePlayer(FVector pos)
    {
        lock (Sync)
        {
            if (Pawn == null)
            {
                if (LastPawn != null)
                {
                    Pawn = LastPawn;
                }
                else
                {
                    Pawn = new FakePawn { DisplayName = "player" };
                    LastPawn = Pawn;
                    Label(Pawn, "player");
                    if (World != null) World.Actors.Add(Pawn);
                }
                if (World != null && !World.Actors.Contains(Pawn)) World.Actors.Add(Pawn);
            }
            Pawn.Position = pos;
        }
    }

    public static List<SpeechEntry> SpeechesSnapshot()
    {
        lock (Sync) return Speeches.Select(s => new SpeechEntry { Text = s.Text, Interrupt = s.Interrupt, BypassSuppress = s.BypassSuppress, BypassBannerHold = s.BypassBannerHold }).ToList();
    }

    public static List<LogEntry> LogsSnapshot()
    {
        lock (Sync) return Logs.Select(l => new LogEntry { Level = l.Level, Text = l.Text }).ToList();
    }

    public static List<GenericCall> GenericCallsSnapshot()
    {
        lock (Sync) return GenericCalls.Select(g => new GenericCall
        {
            Kind = g.Kind,
            Args = g.Args.Select(a => new KeyValue { Key = a.Key, Value = a.Value }).ToList(),
            Result = g.Result,
        }).ToList();
    }
}

/// <summary>仅用于让调用方拿到事件集实例；实际事件通过 BUS_GSEventCollection 的 Raise* 触发。</summary>
public sealed class BusCollectionBus
{
    public BUS_GSEventCollection Collection { get; }
    public BusCollectionBus(BUS_GSEventCollection collection) => Collection = collection;
}
