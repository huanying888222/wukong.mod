using System.Collections;
using WkAccess.BM.Navigation;

namespace WkAccess.RouteFollowCheck
{
    /// <summary>只读观察当前进程里正式 LoadBundledPaths 实际装入的内存库。</summary>
    public sealed class RouteInfo
    {
        public int Index { get; set; }
        public string Map { get; set; } = "";
        public string Note { get; set; } = "";
        public Vec3 From { get; set; } = new();
        public Vec3 To { get; set; } = new();
        public List<Vec3> Points { get; set; } = new();
        public List<Vec3> Relays { get; set; } = new();
        public bool OneWay { get; set; }
        public float LenCm { get; set; }
    }

    public static class RouteLibrary
    {
        public static List<RouteInfo> Snapshot()
        {
            var result = new List<RouteInfo>();
            var prop = typeof(RouteFollower).GetProperty("BundledPaths",
                BindingFlags.Static | BindingFlags.NonPublic);
            if (prop?.GetValue(null) is not IEnumerable items)
                throw new InvalidOperationException("无法读取 RouteFollower.BundledPaths");
            int index = 0;
            foreach (var item in items)
            {
                if (item == null) continue;
                index++;
                var type = item.GetType();
                object? Get(string name) => type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(item);
                List<FVector> pts = Get("Points") as List<FVector> ?? new List<FVector>();
                List<FVector> relays = Get("Relays") as List<FVector> ?? new List<FVector>();
                result.Add(new RouteInfo
                {
                    Index = index,
                    Map = Get("Map") as string ?? "",
                    Note = Get("Note") as string ?? "",
                    From = ToVec((FVector)(Get("From") ?? default(FVector))),
                    To = ToVec((FVector)(Get("To") ?? default(FVector))),
                    Points = pts.Select(ToVec).ToList(),
                    Relays = relays.Select(ToVec).ToList(),
                    OneWay = Get("OneWay") is bool b && b,
                    LenCm = Get("LenCm") is float f ? f : 0f,
                });
            }
            return result;
        }

        public static RouteInfo FindByNote(List<RouteInfo> routes, string fragment, bool oneWayOnly = false)
        {
            var hits = routes.Where(r => r.Note.Contains(fragment, StringComparison.Ordinal)
                                         && (!oneWayOnly || r.OneWay)).ToList();
            if (hits.Count != 1)
                throw new InvalidOperationException($"路线名称片段「{fragment}」命中 {hits.Count} 条，要求唯一");
            return hits[0];
        }

        static Vec3 ToVec(FVector p) => new(p.X, p.Y, p.Z);
    }
}
