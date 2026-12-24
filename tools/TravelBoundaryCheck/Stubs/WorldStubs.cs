using System.Threading;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.TravelBoundaryCheck;

namespace WkAccess.A11yMod
{
    /// <summary>
    /// 每帧泵的测试边界：按引用登记/注销，首次立即到期，按间隔续期；不启动真实引擎线程。
    /// 测试用 RunDue 模拟每个游戏帧，不在工具里实现任何路线或镜头判断。
    /// </summary>
    public static class GameFrameTick
    {
        public sealed class Entry
        {
            public string Name = "";
            public int IntervalMs;
            public Action Callback = null!;
            public long NextDueMs;
            public bool Fired;
        }

        static readonly object Sync = new();
        static readonly List<Entry> Entries = new();
        public static readonly List<string> WindowCalls = new();

        public static int ActiveCount { get { lock (Sync) return Entries.Count; } }
        public static IReadOnlyList<Entry> Active { get { lock (Sync) return Entries.ToList(); } }

        public static Entry Register(string name, int intervalMs, Action callback)
        {
            var entry = new Entry
            {
                Name = name,
                IntervalMs = Math.Max(1, intervalMs),
                Callback = callback,
                NextDueMs = TestClock.TickCount,
            };
            lock (Sync) Entries.Add(entry);
            return entry;
        }

        public static void Unregister(Entry? entry)
        {
            if (entry == null) return;
            lock (Sync) Entries.Remove(entry);
        }

        public static void RegisterWindow(string name, int intervalMs, int totalMs, Action callback)
        {
            lock (Sync)
            {
                WindowCalls.Add($"{name}|{intervalMs}|{totalMs}");
                Entries.Add(new Entry
                {
                    Name = name,
                    IntervalMs = Math.Max(1, intervalMs),
                    Callback = callback,
                    NextDueMs = TestClock.TickCount,
                });
            }
        }

        public static void ResetForScenario()
        {
            lock (Sync)
            {
                Entries.Clear();
                WindowCalls.Clear();
            }
        }

        /// <summary>模拟一个游戏帧：只执行当前已到期的登记项，不补漏拍。</summary>
        public static int RunDue()
        {
            int executed = 0;
            long now = TestClock.TickCount;
            Entry[] snapshot;
            lock (Sync) snapshot = Entries.ToArray();
            foreach (var entry in snapshot)
            {
                lock (Sync)
                {
                    if (!Entries.Contains(entry)) continue;
                    if (now < entry.NextDueMs) continue;
                    entry.NextDueMs = now + entry.IntervalMs;
                }
                entry.Fired = true;
                entry.Callback();
                executed++;
            }
            return executed;
        }
    }
}

namespace b1
{
    public static class AIFuncLibForCS
    {
        public static List<FVector>? FindPathToLocation(
            APawn? player,
            FVector origin,
            FVector goal)
            => TravelTestState.MakePath(origin, goal);
    }
}

namespace WkAccess.BM.UI
{
    public static class CgSpeaker
    {
        public static volatile bool IsInCg;
    }
}

namespace WkAccess.BM.Battle
{
    public static class CombatGate
    {
        public static volatile bool IsActive;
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
            NavTestState.RecordGeneric("RouteRecorder.Record",
                new[]
                {
                    new KeyValue { Key = "reason", Value = reason },
                    new KeyValue { Key = "target", Value = targetName },
                    new KeyValue { Key = "mode", Value = mode },
                    new KeyValue { Key = "points", Value = path.Count.ToString() },
                });
        }
    }
}
