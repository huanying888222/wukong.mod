using WkAccess.RouteFollowCheck;

namespace WkAccess.BM.Navigation
{
    public static class NavigationBeacon
    {
        public static void ResetRoute() => ReplayRuntime.Current?.RecordBeacon("ResetRoute", null);
        public static void SuspendRoute() => ReplayRuntime.Current?.RecordBeacon("SuspendRoute", null);
        public static void RefreshUiGate() => ReplayRuntime.Current?.RecordBeacon("RefreshUiGate", null);

        public static bool TryGetAnchor(out FVector pos, out long ageMs, out bool narrow)
        {
            pos = default;
            ageMs = 0;
            narrow = false;
            var engine = ReplayRuntime.Current;
            if (engine == null) return false;
            bool ok = engine.TryGetAnchor(out pos, out ageMs, out narrow);
            engine.RecordBeacon("TryGetAnchor", new Dictionary<string, object?>
            {
                ["success"] = ok,
                ["ageMs"] = ageMs,
                ["narrow"] = narrow,
                ["anchor"] = new Vec3(pos.X, pos.Y, pos.Z),
            });
            return ok;
        }

        public static void Update(
            IReadOnlyList<FVector> path,
            IReadOnlyList<float> cumulative,
            float walkedCm,
            FVector player,
            double yaw,
            FVector fallbackGoal)
        {
            var engine = ReplayRuntime.Current;
            if (engine == null) return;
            engine.RecordBeacon("Update", new Dictionary<string, object?>
            {
                ["pathCount"] = path.Count,
                ["cumulativeCount"] = cumulative.Count,
                ["walkedCm"] = walkedCm,
                ["player"] = new Vec3(player.X, player.Y, player.Z),
                ["yaw"] = yaw,
                ["goal"] = new Vec3(fallbackGoal.X, fallbackGoal.Y, fallbackGoal.Z),
                ["path"] = path.Select(p => new Vec3(p.X, p.Y, p.Z)).ToList(),
            });
        }
    }

    public static class RouteMarks
    {
        public static void CheckNearby(FVector playerPos)
        {
            ReplayRuntime.Current?.RecordRouteMarks(new Vec3(playerPos.X, playerPos.Y, playerPos.Z));
        }
    }

    // 第 71 项新增提示不在旧 254 例的观察范围；这里只提供最小的链接面，保持旧场景输入与断言不变。
    public static class TerrainHint
    {
        public static void Reset() { }
        public static void AfterNavigationUpdate(FVector player,
            IReadOnlyList<FVector>? path, IReadOnlyList<float>? cumulative, float progressCm) { }
    }

    public static class PathGuidance
    {
        public static double GetPlayerYaw() => ReplayRuntime.Current?.PlayerYaw ?? 0;
    }

    public static class EnvironmentScanner
    {
        public static double RecalcAzimuth(FVector targetPos)
        {
            var engine = ReplayRuntime.Current;
            if (engine == null || engine.PawnNull || engine.PawnDestroyed) return 0;
            if (engine.FailNextAzimuth)
            {
                engine.FailNextAzimuth = false;
                throw new InvalidOperationException("模拟读方向失败");
            }
            var p = engine.PlayerPosition;
            double ang = Math.Atan2(targetPos.Y - p.Y, targetPos.X - p.X) * 180.0 / Math.PI;
            double rel = ang - engine.PlayerYaw;
            return ((rel % 360.0) + 360.0) % 360.0;
        }

        public static string AzimuthToWord(double az)
        {
            return az switch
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
        }
    }
}

namespace WkAccess.A11yMod
{
    public static class AutoPath
    {
        public static void OnNavigationStarting() => ReplayRuntime.Current?.RecordAutoPath("OnNavigationStarting", null);
        public static void OnPlayerRequestedRepath() => ReplayRuntime.Current?.RecordAutoPath("OnPlayerRequestedRepath", null);
        public static void NoteRouteTruncated() => ReplayRuntime.Current?.RecordAutoPath("NoteRouteTruncated", null);
        public static void NoteTruncationContinued(bool progressed, double endGapM)
            => ReplayRuntime.Current?.RecordAutoPath("NoteTruncationContinued", new Dictionary<string, object?>
            {
                ["progressed"] = progressed,
                ["endGapM"] = endGapM,
            });
        public static void OnRouteRecomputed(string mode) => ReplayRuntime.Current?.RecordAutoPath("OnRouteRecomputed", new Dictionary<string, object?> { ["mode"] = mode });
        public static void OnRouteStopped() => ReplayRuntime.Current?.RecordAutoPath("OnRouteStopped", null);
    }
}

namespace WkAccess.BM.Diag
{
    public static class RouteRecorder
    {
        public static void Record(
            string reason,
            string targetName,
            string mode,
            FVector origin,
            FVector goal,
            List<FVector> path)
        {
            ReplayRuntime.Current?.RecordRoute(reason, targetName, mode, origin, goal, path);
        }
    }
}

namespace WkAccess.BM.Battle
{
    // RouteFollower.cs 保留了 using WkAccess.BM.Battle；当前离线批次不使用战斗类型，
    // 这里只让命名空间存在，不提供或模拟任何战斗规则。
    internal static class BattleNamespaceAnchor
    {
    }
}
