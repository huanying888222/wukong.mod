using System;
using System.Collections.Generic;
using System.IO;

namespace WkAccess.BM.Navigation;

internal static partial class RouteFollower
{
    /// <summary>解析路线文件（bundled-paths.json）→ CachedPath 列表。</summary>
    private static class BundledPathReader
    {
        internal static List<CachedPath> ParsePathFile(string filePath)
        {
            var result = new List<CachedPath>();
            if (!File.Exists(filePath)) return result;
            var text = File.ReadAllText(filePath, System.Text.Encoding.UTF8);
            var p = new AreasData.JsonParser(text);
            var arr = p.ParseArray();
            foreach (var obj in arr)
            {
                if (obj is not Dictionary<string, object> od) continue;
                string map = "";
                string note = "";
                FVector from = default, to = default;
                bool fromComplete = false, toComplete = false;
                List<FVector>? pts = null;
                List<FVector>? relays = null;
                bool oneWay = false;
                bool allowMidJoin = false;
                foreach (var kv in od)
                {
                    switch (kv.Key)
                    {
                        case "map": map = kv.Value as string ?? ""; break;
                        case "note": note = kv.Value as string ?? ""; break;
                        case "oneway": oneWay = kv.Value is bool ow && ow; break;
                        case "allowMidJoin": allowMidJoin = kv.Value is true; break;
                        case "from":
                        case "to":
                            if (kv.Value is Dictionary<string, object> pd)
                            {
                                double x = 0, y = 0, z = 0;
                                bool hasX = false, hasY = false, hasZ = false;
                                bool validX = false, validY = false, validZ = false;
                                foreach (var pk in pd)
                                {
                                    switch (pk.Key)
                                    {
                                        case "x": x = Num(pk.Value); hasX = true; validX = pk.Value is long || pk.Value is double || pk.Value is int; break;
                                        case "y": y = Num(pk.Value); hasY = true; validY = pk.Value is long || pk.Value is double || pk.Value is int; break;
                                        case "z": z = Num(pk.Value); hasZ = true; validZ = pk.Value is long || pk.Value is double || pk.Value is int; break;
                                    }
                                }
                                if (kv.Key == "from")
                                {
                                    from = new FVector((float)x, (float)y, (float)z);
                                    fromComplete = hasX && hasY && hasZ && validX && validY && validZ;
                                }
                                else
                                {
                                    to = new FVector((float)x, (float)y, (float)z);
                                    toComplete = hasX && hasY && hasZ && validX && validY && validZ;
                                }
                            }
                            break;
                        case "points":
                            if (kv.Value is List<object> lp)
                            {
                                pts = new List<FVector>();
                                foreach (var pv in lp)
                                {
                                    if (pv is not Dictionary<string, object> pd2) continue;
                                    double x = 0, y = 0, z = 0;
                                    foreach (var pk in pd2)
                                    {
                                        switch (pk.Key)
                                        {
                                            case "x": x = Num(pk.Value); break;
                                            case "y": y = Num(pk.Value); break;
                                            case "z": z = Num(pk.Value); break;
                                        }
                                    }
                                    pts.Add(new FVector((float)x, (float)y, (float)z));
                                }
                            }
                            break;
                        case "relays":
                            // 接力点链（2026-09-20）：与 points 同结构，只是语义是"一段一个点"
                            if (kv.Value is List<object> lr)
                            {
                                relays = new List<FVector>();
                                foreach (var pv in lr)
                                {
                                    if (pv is not Dictionary<string, object> pd3) continue;
                                    double x = 0, y = 0, z = 0;
                                    foreach (var pk in pd3)
                                    {
                                        switch (pk.Key)
                                        {
                                            case "x": x = Num(pk.Value); break;
                                            case "y": y = Num(pk.Value); break;
                                            case "z": z = Num(pk.Value); break;
                                        }
                                    }
                                    relays.Add(new FVector((float)x, (float)y, (float)z));
                                }
                            }
                            break;
                    }
                }
                // 两点折线也是真实路线（例如短距离或网格只返回首尾两个点），不能再按数量丢弃。
                // 起终点完整且完全相同的记录没有可导航的空间位移。保留在原始数据里便于查账，
                // 但不放进内置路线，避免把同坐标的两个剧情阶段变成原地绕行。
                bool sameEndpoint = fromComplete && toComplete
                    && from.X == to.X && from.Y == to.Y && from.Z == to.Z;
                bool hasPoints = pts != null && pts.Count >= 2 && !sameEndpoint;
                bool hasRelays = relays != null && relays.Count >= 2;
                if (map == "" || (!hasPoints && !hasRelays)) continue;
                // 折线平面全长（2026-10-25）：闸门随长度收缩要用，加载时算一次（口径同日志"全长"：平面累加）
                float lenCm = 0f;
                if (hasPoints)
                    for (int i = 1; i < pts!.Count; i++) lenCm += DistanceCm(pts[i - 1], pts[i]);
                result.Add(new CachedPath
                {
                    Map = map,
                    Note = note,
                    From = from,
                    To = to,
                    Points = pts ?? new List<FVector>(),
                    Relays = relays ?? new List<FVector>(),
                    OneWay = oneWay,
                    AllowMidJoin = allowMidJoin && hasPoints && !hasRelays && fromComplete && toComplete,
                    LenCm = lenCm,
                });
            }
            return result;
        }
    }
}
