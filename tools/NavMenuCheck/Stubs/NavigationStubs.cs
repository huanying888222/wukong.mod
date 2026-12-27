using WkAccess.NavMenuCheck;

namespace WkAccess.BM.Navigation;

internal static class RouteFollower
{
    public static bool FailNextStart;
    static object? _owner;
    static bool _running;
    static bool _beaconPointResult;
    static Action<string>? _arrived;
    static Action<string>? _autoStopped;

    public static int ArrivedSubscriberCount { get; private set; }
    public static int AutoStoppedSubscriberCount { get; private set; }

    public static event Action<string>? Arrived
    {
        add { _arrived += value; ArrivedSubscriberCount++; }
        remove { _arrived -= value; ArrivedSubscriberCount--; }
    }

    public static event Action<string>? AutoStopped
    {
        add { _autoStopped += value; AutoStoppedSubscriberCount++; }
        remove { _autoStopped -= value; AutoStoppedSubscriberCount--; }
    }

    public static void ResetStateForScenario()
    {
        _owner = null;
        _running = false;
        _beaconPointResult = false;
    }

    public static object? CurrentOwner
    {
        get
        {
            NavTestState.RecordRoute(new RouteCall { Kind = "ReadCurrentOwner", Owner = _owner });
            return _owner;
        }
    }

    public static bool IsFollowing
    {
        get
        {
            NavTestState.RecordRoute(new RouteCall { Kind = "ReadIsFollowing", WasFollowing = _running });
            return _running;
        }
    }

    public static object? OwnerForTest => _owner;
    public static bool IsFollowingForTest => _running;
    public static bool BeaconPointResult { get => _beaconPointResult; set => _beaconPointResult = value; }

    public static void StartFollowTo(string name, float goalX, float goalY, float goalZ,
        object? owner = null, FVector? backup = null, float arriveRadiusM = 0f)
    {
        bool wasFollowing = _running;
        NavTestState.RecordRoute(new RouteCall
        {
            Kind = "StartFollowTo",
            Name = name,
            X = goalX,
            Y = goalY,
            Z = goalZ,
            Owner = owner,
            Backup = backup,
            ArriveRadius = arriveRadiusM,
            WasFollowing = wasFollowing,
        });
        // 模拟正式 FailStartup 返回后的外部可见状态，不模拟寻路过程。
        _owner = FailNextStart ? null : owner;
        _running = !FailNextStart;
        FailNextStart = false;
    }

    public static void StopIfOwner(object? owner)
    {
        bool wasFollowing = _running;
        bool matched = owner != null && _running && ReferenceEquals(_owner, owner);
        NavTestState.RecordRoute(new RouteCall
        {
            Kind = "StopIfOwner",
            Owner = owner,
            WasFollowing = wasFollowing,
            Matched = matched,
            Result = matched,
        });
        if (matched)
        {
            _running = false;
            _owner = null;
        }
    }

    public static void Stop()
    {
        NavTestState.RecordRoute(new RouteCall { Kind = "Stop", WasFollowing = _running });
        _running = false;
        _owner = null;
    }

    public static bool TrySpeakBeaconPoint()
    {
        NavTestState.RecordRoute(new RouteCall
        {
            Kind = "TrySpeakBeaconPoint",
            Result = _beaconPointResult,
        });
        return _beaconPointResult;
    }

    public static void SpeakHeadingGuide()
        => NavTestState.RecordRoute(new RouteCall { Kind = "SpeakHeadingGuide" });

    public static void RaiseArrived(string name)
    {
        NavTestState.RecordRoute(new RouteCall { Kind = "RaiseArrived", Name = name, Owner = _owner });
        try { _arrived?.Invoke(name); } catch { }
        _running = false;
        _owner = null;
    }

    public static void RaiseAutoStopped(string reason)
    {
        NavTestState.RecordRoute(new RouteCall { Kind = "RaiseAutoStopped", Name = reason, Owner = _owner });
        try { _autoStopped?.Invoke(reason); } catch { }
        _running = false;
        _owner = null;
    }
}

public static class StoryData
{
    public class StoryStation
    {
        public string Name = "";
        public string Kind = "shrine";
        public bool Optional;
        public bool Hidden;
        public bool Final;
        public string Note = "";
        public int UnitId;
        public string NavBackup = "";
        public float ArriveRadius;
        public List<string> AlsoAt = new();
        public float LiveRadius;
        public FVector? Pos;
    }

    public class StoryLine
    {
        public string Name = "";
        public List<StoryStation> Route = new();
    }

    public class StoryChapter
    {
        public int ChapterId;
        public string Name = "";
        public List<StoryStation> Route = new();
        public List<StoryLine> Lines = new();
    }

    public class StationResolve
    {
        public FVector Pos;
        public AActor? Actor;
        public bool CoordsFallback;
        public FVector? BackupPos;
    }

    public static int GetCurrentChapter()
    {
        int result = NavTestState.CurrentChapter;
        NavTestState.RecordGeneric("StoryData.GetCurrentChapter", null, result.ToString());
        return result;
    }

    public static StoryChapter? GetChapter(int chapterId)
    {
        var ch = NavTestState.Chapter != null && NavTestState.Chapter.ChapterId == chapterId
            ? NavTestState.Chapter : null;
        NavTestState.RecordGeneric("StoryData.GetChapter",
            new[] { new KeyValue { Key = "chapterId", Value = chapterId.ToString() } },
            ch == null ? "null" : "chapter#" + ch.ChapterId);
        return ch;
    }

    public static List<StoryLine> GetLines(StoryChapter ch)
    {
        List<StoryLine> result;
        if (ch.Lines != null && ch.Lines.Count > 0)
        {
            result = ch.Lines;
        }
        else
        {
            result = new List<StoryLine>();
            if (ch.Route != null && ch.Route.Count > 0)
                result.Add(new StoryLine { Name = "主线", Route = ch.Route });
        }
        NavTestState.RecordGeneric("StoryData.GetLines",
            new[] { new KeyValue { Key = "chapterId", Value = ch.ChapterId.ToString() } },
            result.Count.ToString());
        return result;
    }

    public static StationResolve? ResolveStation(StoryStation st, float px, float py, float pz)
    {
        var res = NavTestState.FindResolve(st);
        NavTestState.RecordGeneric("StoryData.ResolveStation",
            new[]
            {
                new KeyValue { Key = "station", Value = NavTestState.Label(st) },
                new KeyValue { Key = "player", Value = $"({px:F0},{py:F0},{pz:F0})" },
            },
            res == null ? "null" : $"({res.Pos.X:F0},{res.Pos.Y:F0},{res.Pos.Z:F0}) actor={NavTestState.Label(res.Actor)}");
        return res;
    }
}

public class ScanTarget
{
    public string Name = "";
    public double Azimuth;
    public double Distance;
    public FVector Position;
    public float HealthPercent = -1;
    public AActor? Actor;
}

public static class EnvironmentScanner
{
    public static ScanTarget? LastSpokenBuilding { get; set; }
    public static ScanTarget? LastSpokenInteract { get; set; }
    public static ScanTarget? LastSpokenEnemy { get; set; }

    public static void NoteEnemySpoken(AActor? actor, string name)
    {
        LastSpokenEnemy = new ScanTarget
        {
            Name = name ?? "",
            Position = actor?.GetActorLocation() ?? default,
            Actor = actor,
        };
        NavTestState.RecordGeneric("EnvironmentScanner.NoteEnemySpoken",
            new[]
            {
                new KeyValue { Key = "actor", Value = NavTestState.Label(actor) },
                new KeyValue { Key = "name", Value = name ?? "" },
            });
    }

    public static string ResolveUnitName(AActor unit, out bool isBossLike)
    {
        isBossLike = false;
        string name = unit switch
        {
            FakeActor a => a.DisplayName,
            FakePawn p => p.DisplayName,
            _ => "目标",
        };
        NavTestState.RecordGeneric("EnvironmentScanner.ResolveUnitName",
            new[] { new KeyValue { Key = "actor", Value = NavTestState.Label(unit) } }, name);
        return name;
    }

    public static FVector ResolveLiveTargetPos(AActor actor) => actor.GetActorLocation();

    public static string AzimuthToWord(double az) => az switch
    {
        >= 337.5 or < 22.5 => "前方",
        >= 22.5 and < 67.5 => "右前方",
        >= 67.5 and < 112.5 => "右方",
        >= 112.5 and < 157.5 => "右后方",
        >= 157.5 and < 202.5 => "后方",
        >= 202.5 and < 247.5 => "左后方",
        >= 247.5 and < 292.5 => "左方",
        _ => "左前方",
    };

    public static string FormatAliveTarget(string name, float healthPercent, string? dirWord, double distMeters)
    {
        var sb = new System.Text.StringBuilder(name);
        if (healthPercent >= 0)
            sb.Append('，').Append((int)System.Math.Round(healthPercent)).Append('%');
        if (!string.IsNullOrEmpty(dirWord))
            sb.Append('，').Append(dirWord);
        if (distMeters >= 0)
            sb.Append('，').Append((int)System.Math.Round(distMeters)).Append('米');
        return sb.ToString();
    }

    public static double RecalcAzimuth(FVector targetPos)
    {
        var p = NavTestState.Pawn;
        if (p == null) return 0;
        double ang = System.Math.Atan2(targetPos.Y - p.Position.Y, targetPos.X - p.Position.X) * 180.0 / System.Math.PI;
        double rel = ang - NavTestState.PlayerYaw;
        return ((rel % 360.0) + 360.0) % 360.0;
    }
}

public static class MapBoundsProvider
{
    public static bool IsSameMap(FVector pos, string? stationName, bool hasLiveActor, bool trustedCoords = false)
    {
        NavTestState.RecordGeneric("MapBoundsProvider.IsSameMap",
            new[]
            {
                new KeyValue { Key = "pos", Value = $"({pos.X:F0},{pos.Y:F0},{pos.Z:F0})" },
                new KeyValue { Key = "station", Value = stationName ?? "" },
                new KeyValue { Key = "hasLiveActor", Value = hasLiveActor.ToString() },
                new KeyValue { Key = "trustedCoords", Value = trustedCoords.ToString() },
                new KeyValue { Key = "mode", Value = NavTestState.MapBoundsMode },
            },
            NavTestState.MapBoundsResult.ToString());
        return NavTestState.MapBoundsResult;
    }
}

public static class PathGuidance
{
    public static double GetPlayerYaw() => NavTestState.PlayerYaw;
}

internal static class WaypointSonar
{
    public static long MarkerAttachedAtMs { get; set; }

    public static NavMenu.NavPoint? CurrentMarkerPoint()
    {
        NavTestState.RecordGeneric("WaypointSonar.CurrentMarkerPoint",
            new[] { new KeyValue { Key = "attachedAtMs", Value = MarkerAttachedAtMs.ToString() } },
            NavTestState.Label(NavTestState.SonarMarkerPoint));
        return NavTestState.SonarMarkerPoint;
    }
}

public static class WorldEntityScanner
{
    public static float ReadHpPercent(AActor unit)
    {
        NavTestState.RecordGeneric("WorldEntityScanner.ReadHpPercent",
            new[] { new KeyValue { Key = "actor", Value = NavTestState.Label(unit) } },
            NavTestState.WorldHpPercent.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
        return NavTestState.WorldHpPercent;
    }
}

public static class InteractLanding
{
    public static bool TryComputeLanding(AActor actor, FVector playerPos, bool liveEnemy,
        out FVector landingPt, out string diag)
    {
        bool ok = NavTestState.InteractLandingAvailable && NavTestState.InteractLandingOverride.HasValue;
        landingPt = NavTestState.InteractLandingOverride ?? default;
        diag = ok ? "测试替身：配置交互落点" : "测试替身：无交互落点";
        NavTestState.RecordTeleport(new TeleportBoundaryCall
        {
            Kind = "InteractLanding",
            Actor = NavTestState.Label(actor),
            X = playerPos.X,
            Y = playerPos.Y,
            Z = playerPos.Z,
            Success = ok,
            LiveEnemy = liveEnemy,
            Detail = diag,
        });
        return ok;
    }

    // AD659-61 新落点只编译到此数据入口。旧回归没有对象扫描三要素数据；返回“无完整交互数据”，
    // 让扫描直传只走到明确失败，不得借此冒充实机几何成功；不改变旧入口的 TryComputeLanding 替身。
    public struct InteractInfo
    {
        public FVector Anchor, ActorPos;
        public double ActivableCm, InteractCm, AngleDeg, Fx, Fy;
        public bool HasForward;
    }
    public static bool TryReadInfo(AActor actor, out InteractInfo info)
    {
        info = default;
        return false;
    }

    public static bool TryGetFacingYaw(AActor actor, out float yaw)
    {
        yaw = NavTestState.FacingYaw;
        NavTestState.RecordTeleport(new TeleportBoundaryCall
        {
            Kind = "InteractFacing",
            Actor = NavTestState.Label(actor),
            Success = NavTestState.FacingAvailable,
            Detail = yaw.ToString("F1", System.Globalization.CultureInfo.InvariantCulture),
        });
        return NavTestState.FacingAvailable;
    }
}

public static class TeleportPreloader
{
    public static void Abort(string why) { }
    public static Task? Pending;
    public static Task? Arm(string name, float x, float y, float z)
    {
        NavTestState.RecordPreloadArm();
        NavTestState.RecordTeleport(new TeleportBoundaryCall
        {
            Kind = "PreloadArm",
            Name = name,
            X = x,
            Y = y,
            Z = z,
        });
        return Pending ?? (NavTestState.PreloadEnabled ? Task.CompletedTask : null);
    }

    public static void ReleaseAfterArrival()
    {
        NavTestState.RecordPreloadRelease();
        NavTestState.RecordTeleport(new TeleportBoundaryCall { Kind = "PreloadRelease" });
    }
}
