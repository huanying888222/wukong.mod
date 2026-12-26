using WkAccess.RouteFollowCheck;

namespace WkAccess.A11yMod
{
    /// <summary>
    /// 只保留正式调度器的对外语义：登记对象、间隔、首次立即到期、按实际执行时间加间隔、
    /// 不补发漏帧、按引用注销。真实线程与游戏帧泵不启动。
    /// </summary>
    public static class GameFrameTick
    {
        public sealed class Entry
        {
            public string Name = "";
            public int IntervalMs;
            public Action Callback = null!;
            public long NextDueMs;
            public bool FiredLogged;
            public bool Quiet;
            internal int Executing;
            internal int Serial;
        }

        static readonly object Lock = new();
        static readonly List<Entry> Entries = new();
        static int _nextSerial;

        internal static IReadOnlyList<Entry> ActiveEntries
        {
            get { lock (Lock) return Entries.ToList(); }
        }

        internal static int ActiveCount
        {
            get { lock (Lock) return Entries.Count; }
        }

        public static Entry Register(string name, int intervalMs, Action callback)
        {
            var e = new Entry
            {
                Name = name,
                IntervalMs = Math.Max(1, intervalMs),
                Callback = callback,
                NextDueMs = VirtualEnvironment.TickCount,
                Serial = ++_nextSerial,
            };
            lock (Lock) Entries.Add(e);
            ReplayRuntime.Current?.RecordScheduler("register", e, 200);
            return e;
        }

        public static void Unregister(Entry? e)
        {
            if (e != null)
            {
                lock (Lock) Entries.Remove(e);
            }
            ReplayRuntime.Current?.RecordScheduler("unregister", e, null);
        }

        internal static void ResetForCase()
        {
            lock (Lock)
            {
                Entries.Clear();
                _nextSerial = 0;
            }
        }

        /// <summary>模拟游戏帧泵的一次驱动；执行前不补齐漏掉的拍子。</summary>
        internal static void RunDue()
        {
            int n;
            lock (Lock) n = Entries.Count;
            if (n == 0) return;
            long now = VirtualEnvironment.TickCount;
            for (int i = 0; i < n; i++)
            {
                if (!ReferenceEquals(ReplayRuntime.Current, null))
                {
                    // 每项都重新查表，模拟登记/注销交错。
                }
                Entry? e;
                lock (Lock)
                {
                    if (i >= Entries.Count) break;
                    e = Entries[i];
                }
                if (e == null) continue;
                if (now - Volatile.Read(ref e.NextDueMs) < 0) continue;
                if (Interlocked.CompareExchange(ref e.Executing, 1, 0) != 0) continue;
                try
                {
                    Volatile.Write(ref e.NextDueMs, now + e.IntervalMs);
                    ReplayRuntime.Current?.RecordScheduler("fire", e, null);
                    e.Callback();
                    if (!e.FiredLogged && !e.Quiet)
                    {
                        e.FiredLogged = true;
                        ReplayRuntime.Current?.RecordLog("INFO",
                            $"[每帧钩子] ✅ 已接管「{e.Name}」（节拍 {e.IntervalMs}ms，跑在游戏线程上，不再有跨线程投递）");
                    }
                }
                catch (Exception ex)
                {
                    ReplayRuntime.Current?.RecordException("GameFrameTick.TickDue", ex, false);
                }
                finally
                {
                    Volatile.Write(ref e.Executing, 0);
                }
            }
        }
    }
}
