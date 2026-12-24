using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using WkAccess.BM.Navigation;

namespace RouteCheck;

/// <summary>
/// 第四阶段第 1 项：拆分前后共用的内置路线文件读取行为检查。
/// 直接解析、正式加载入口和重复加载都调用从正式源码提取并编译的真实方法；
/// 游戏状态、窄桥解析、窄桥载入和日志由离线替身观察。合成样例只写入系统临时目录。
/// </summary>
internal static class BundledPathReadTests
{
    const string ReaderMap = "/Game/RouteCheckTests/Reader/Reader_PersistentLevel";
    const string ReplayMap = "/Game/RouteCheckTests/Replay/Replay_PersistentLevel";

    sealed class ReadCase
    {
        public string Name = "";
        public string? Json;
        public bool DirectThrows;
        public int Count;
        public Func<List<RouteFollower.CachedPath>, string?>? Validate;
    }

    sealed class ReplayStep
    {
        public string Name = "";
        public FVector Origin;
        public FVector Goal;
        public string? ExpectedId;
        public bool ExpectedReversed;
        public bool ExpectNoMatch;
        public string Note = "";
    }

    public static void Run(Analysis a)
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "RouteCheck-reader-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            int index = 0;
            foreach (var c in BuildCases())
            {
                index++;
                RunCase(a, tempDir, index, c);
            }
            TestLockedFile(a, tempDir);
            TestNarrowFailure(a, tempDir);
            TestRepeatLoads(a, tempDir);
            TestReplay(a, tempDir);
        }
        finally
        {
            ModSourceBridge.SetRoutes(a.Loaded);
            ModSourceBridge.BundledLoaded = true;
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    static void AddCheck(Analysis a, string name, bool ok, string detail)
    {
        a.BoundaryTotal++;
        if (ok)
        {
            a.BoundaryPass++;
            a.Log.Pass("边界测试 " + name, detail);
        }
        else
        {
            a.Log.Fail("边界测试 " + name, detail);
        }
    }

    static IEnumerable<ReadCase> BuildCases()
    {
        yield return new ReadCase
        {
            Name = "文件不存在",
            Json = null,
            DirectThrows = false,
            Count = 0
        };
        yield return new ReadCase
        {
            Name = "空文件",
            Json = "",
            DirectThrows = true,
            Count = 0
        };
        yield return new ReadCase
        {
            Name = "空数组",
            Json = "[]",
            DirectThrows = false,
            Count = 0
        };
        yield return new ReadCase
        {
            Name = "损坏的 JSON",
            Json = "[{\"map\":\"broken\"",
            DirectThrows = true,
            Count = 0
        };
        yield return new ReadCase
        {
            Name = "截断的 JSON",
            Json = "[{\"map\":\"m\",\"note\":\"截断\",\"from\":{\"x\":0,\"y\":0,\"z\":0},\"to\":{\"x\":1000,\"y\":0,\"z\":0},\"points\":[{\"x\":0,\"y\":0,\"z\":0}",
            DirectThrows = true,
            Count = 0
        };
        yield return new ReadCase
        {
            Name = "数组内含非法节点",
            Json = JsonArray("123", MakeRoute(ReaderMap, "非法节点之间的有效路线", (0, 0, 0), (5000, 0, 0),
                new[] { (0.0, 0.0, 0.0), (5000.0, 0.0, 0.0) }), "false"),
            DirectThrows = false,
            Count = 1,
            Validate = routes => CheckCore(routes[0], ReaderMap, "非法节点之间的有效路线", false,
                (0f, 0f, 0f), (5000f, 0f, 0f),
                new[] { (0f, 0f, 0f), (5000f, 0f, 0f) }, Array.Empty<(float, float, float)>(), 5000f)
        };
        yield return new ReadCase
        {
            Name = "缺少地图名",
            Json = "[{\"note\":\"缺图名\",\"from\":{\"x\":0,\"y\":0,\"z\":0},\"to\":{\"x\":5000,\"y\":0,\"z\":0},\"points\":[{\"x\":0,\"y\":0,\"z\":0},{\"x\":5000,\"y\":0,\"z\":0}]}]",
            DirectThrows = false,
            Count = 0
        };
        yield return new ReadCase
        {
            Name = "没有路径点",
            Json = JsonArray(MakeRoute(ReaderMap, "没有路径点", (0, 0, 0), (5000, 0, 0), Array.Empty<(double, double, double)>())),
            DirectThrows = false,
            Count = 0
        };
        yield return new ReadCase
        {
            Name = "只有一个路径点",
            Json = JsonArray(MakeRoute(ReaderMap, "只有一个路径点", (0, 0, 0), (5000, 0, 0),
                new[] { (0.0, 0.0, 0.0) })),
            DirectThrows = false,
            Count = 0
        };
        yield return new ReadCase
        {
            Name = "两个路径点",
            Json = JsonArray(MakeRoute(ReaderMap, "两点路线", (0, 0, 0), (5000, 0, 0),
                new[] { (0.0, 0.0, 0.0), (5000.0, 0.0, 0.0) })),
            DirectThrows = false,
            Count = 1,
            Validate = routes => CheckCore(routes[0], ReaderMap, "两点路线", false,
                (0f, 0f, 0f), (5000f, 0f, 0f),
                new[] { (0f, 0f, 0f), (5000f, 0f, 0f) }, Array.Empty<(float, float, float)>(), 5000f)
        };
        yield return new ReadCase
        {
            Name = "多个路径点",
            Json = JsonArray(MakeRoute(ReaderMap, "多点路线", (0, 0, 0), (6000, 0, 600),
                new[] { (0.0, 0.0, 0.0), (3000.0, 0.0, 200.0), (6000.0, 0.0, 600.0) })),
            DirectThrows = false,
            Count = 1,
            Validate = routes => CheckCore(routes[0], ReaderMap, "多点路线", null,
                (0f, 0f, 0f), (6000f, 0f, 600f),
                new[] { (0f, 0f, 0f), (3000f, 0f, 200f), (6000f, 0f, 600f) },
                Array.Empty<(float, float, float)>(), 6000f)
        };
        yield return new ReadCase
        {
            Name = "重复名称",
            Json = JsonArray(
                MakeRoute(ReaderMap, "同名路线", (0, 0, 0), (1000, 0, 0),
                    new[] { (0.0, 0.0, 0.0), (1000.0, 0.0, 0.0) }),
                MakeRoute(ReaderMap, "同名路线", (1000, 0, 0), (2000, 0, 0),
                    new[] { (1000.0, 0.0, 0.0), (2000.0, 0.0, 0.0) })),
            DirectThrows = false,
            Count = 2,
            Validate = routes =>
            {
                if (routes[0].Note != "同名路线" || routes[1].Note != "同名路线") return "重复名称未保留";
                if (!VecEquals(routes[0].From, 0, 0, 0) || !VecEquals(routes[1].From, 1000, 0, 0))
                    return "重复名称按出现顺序或端点消歧错误";
                return null;
            }
        };
        yield return new ReadCase
        {
            Name = "输入顺序变化",
            Json = JsonArray(
                MakeRoute(ReaderMap, "顺序乙", (1000, 0, 0), (2000, 0, 0),
                    new[] { (1000.0, 0.0, 0.0), (2000.0, 0.0, 0.0) }),
                MakeRoute(ReaderMap, "顺序甲", (0, 0, 0), (1000, 0, 0),
                    new[] { (0.0, 0.0, 0.0), (1000.0, 0.0, 0.0) })),
            DirectThrows = false,
            Count = 2,
            Validate = routes =>
            {
                if (routes[0].Note != "顺序乙" || routes[1].Note != "顺序甲") return "加载顺序未保持输入顺序";
                return null;
            }
        };
        yield return new ReadCase
        {
            Name = "缺少坐标",
            Json = "[{\"map\":\"" + ReaderMap + "\",\"note\":\"缺少坐标\",\"from\":{\"x\":0,\"y\":0},\"to\":{\"x\":5000,\"y\":0,\"z\":0},\"points\":[{\"x\":0,\"y\":0},{\"x\":5000,\"y\":0,\"z\":0}]}]",
            DirectThrows = false,
            Count = 1,
            Validate = routes => CheckCore(routes[0], ReaderMap, "缺少坐标", null,
                (0f, 0f, 0f), (5000f, 0f, 0f),
                new[] { (0f, 0f, 0f), (5000f, 0f, 0f) }, Array.Empty<(float, float, float)>(), 5000f)
        };
        yield return new ReadCase
        {
            Name = "坐标类型错误",
            Json = "[{\"map\":\"" + ReaderMap + "\",\"note\":\"坐标类型错误\",\"from\":{\"x\":\"0\",\"y\":true,\"z\":false},\"to\":{\"x\":5000,\"y\":0,\"z\":0},\"points\":[{\"x\":\"0\",\"y\":true,\"z\":false},{\"x\":5000,\"y\":0,\"z\":0}]}]",
            DirectThrows = false,
            Count = 1,
            Validate = routes => CheckCore(routes[0], ReaderMap, "坐标类型错误", null,
                (0f, 0f, 0f), (5000f, 0f, 0f),
                new[] { (0f, 0f, 0f), (5000f, 0f, 0f) }, Array.Empty<(float, float, float)>(), 5000f)
        };
        yield return new ReadCase
        {
            Name = "负数和小数",
            Json = JsonArray(MakeRoute(ReaderMap, "负数和小数", (-3.9, 2.6, 1.2), (1000.9, -2000.2, 10.9),
                new[]
                {
                    (-1.9, 1.9, 2.9), (500.9, 500.9, 500.9), (1000.9, -2000.2, 10.9)
                })),
            DirectThrows = false,
            Count = 1,
            Validate = routes => CheckCore(routes[0], ReaderMap, "负数和小数", null,
                (-3f, 2f, 1f), (1000f, -2000f, 10f),
                new[] { (-1f, 1f, 2f), (500f, 500f, 500f), (1000f, -2000f, 10f) },
                Array.Empty<(float, float, float)>(), null)
        };
        yield return new ReadCase
        {
            Name = "水平与高度同时变化",
            Json = JsonArray(MakeRoute(ReaderMap, "水平与高度同时变化", (0, 0, 0), (1000, 0, 1000),
                new[] { (0.0, 0.0, 0.0), (1000.0, 0.0, 1000.0) })),
            DirectThrows = false,
            Count = 1,
            Validate = routes => CheckCore(routes[0], ReaderMap, "水平与高度同时变化", false,
                (0f, 0f, 0f), (1000f, 0f, 1000f),
                new[] { (0f, 0f, 0f), (1000f, 0f, 1000f) },
                Array.Empty<(float, float, float)>(), 1000f)
        };
        yield return new ReadCase
        {
            Name = "仅高度不同",
            Json = JsonArray(MakeRoute(ReaderMap, "仅高度不同", (50, 80, 0), (50, 80, 1000),
                new[] { (50.0, 80.0, 0.0), (50.0, 80.0, 1000.0) })),
            Count = 1,
            Validate = routes => CheckCore(routes[0], ReaderMap, "仅高度不同", false,
                (50f, 80f, 0f), (50f, 80f, 1000f),
                new[] { (50f, 80f, 0f), (50f, 80f, 1000f) },
                Array.Empty<(float, float, float)>(), 0f)
        };
        yield return new ReadCase
        {
            Name = "单向真假值与非布尔值",
            Json = JsonArray(
                MakeRoute(ReaderMap, "单向真", (0, 0, 0), (5000, 0, 0),
                    new[] { (0.0, 0.0, 0.0), (5000.0, 0.0, 0.0) }, true),
                MakeRoute(ReaderMap, "单向假", (10000, 0, 0), (15000, 0, 0),
                    new[] { (10000.0, 0.0, 0.0), (15000.0, 0.0, 0.0) }, false),
                MakeRouteWithRawOneWay(ReaderMap, "单向字符串", (20000, 0, 0), (25000, 0, 0),
                    new[] { (20000.0, 0.0, 0.0), (25000.0, 0.0, 0.0) }, "\"true\""),
                MakeRouteWithRawOneWay(ReaderMap, "单向数字", (30000, 0, 0), (35000, 0, 0),
                    new[] { (30000.0, 0.0, 0.0), (35000.0, 0.0, 0.0) }, "1")),
            DirectThrows = false,
            Count = 4,
            Validate = routes =>
            {
                if (!routes[0].OneWay) return "oneway=true 未设为单向";
                if (routes[1].OneWay) return "oneway=false 被误设为单向";
                if (routes[2].OneWay) return "oneway 字符串被误设为单向";
                if (routes[3].OneWay) return "oneway 数字被误设为单向";
                return null;
            }
        };
        yield return new ReadCase
        {
            Name = "只有接力点",
            Json = JsonArray(MakeRoute(ReaderMap, "只有接力点", (0, 0, 0), (5000, 0, 0),
                Array.Empty<(double, double, double)>(),
                relays: new[] { (100.0, 0.0, 0.0), (4900.0, 0.0, 0.0) })),
            DirectThrows = false,
            Count = 1,
            Validate = routes => CheckCore(routes[0], ReaderMap, "只有接力点", null,
                (0f, 0f, 0f), (5000f, 0f, 0f),
                Array.Empty<(float, float, float)>(), new[] { (100f, 0f, 0f), (4900f, 0f, 0f) }, 0f)
        };
        yield return new ReadCase
        {
            Name = "仅有接力点且省略 points 字段",
            Json = JsonArray(MakeRoute(ReaderMap, "省略路径点", (0, 0, 0), (5000, 0, 0),
                null, relays: new[] { (100.0, 0.0, 50.0), (4900.0, 0.0, 70.0) })),
            Count = 1,
            Validate = routes => CheckCore(routes[0], ReaderMap, "省略路径点", false,
                (0f, 0f, 0f), (5000f, 0f, 0f),
                Array.Empty<(float, float, float)>(), new[] { (100f, 0f, 50f), (4900f, 0f, 70f) }, 0f)
        };
        yield return new ReadCase
        {
            Name = "路径点与接力点并存",
            Json = JsonArray(MakeRoute(ReaderMap, "路径点与接力点并存", (0, 0, 0), (5000, 0, 0),
                new[] { (0.0, 0.0, 0.0), (5000.0, 0.0, 0.0) },
                relays: new[] { (100.0, 0.0, 0.0), (4900.0, 0.0, 0.0) })),
            DirectThrows = false,
            Count = 1,
            Validate = routes => CheckCore(routes[0], ReaderMap, "路径点与接力点并存", null,
                (0f, 0f, 0f), (5000f, 0f, 0f),
                new[] { (0f, 0f, 0f), (5000f, 0f, 0f) },
                new[] { (100f, 0f, 0f), (4900f, 0f, 0f) }, 5000f)
        };
        yield return new ReadCase
        {
            Name = "只有一个接力点",
            Json = JsonArray(MakeRoute(ReaderMap, "只有一个接力点", (0, 0, 0), (5000, 0, 0),
                Array.Empty<(double, double, double)>(),
                relays: new[] { (100.0, 0.0, 0.0) })),
            DirectThrows = false,
            Count = 0
        };
        yield return new ReadCase
        {
            Name = "同坐标两点折线",
            Json = JsonArray(MakeRoute(ReaderMap, "同坐标两点折线", (1000, 2000, 3000), (1000, 2000, 3000),
                new[] { (1100.0, 2000.0, 3000.0), (1000.0, 2000.0, 3000.0) })),
            DirectThrows = false,
            Count = 0
        };
        yield return new ReadCase
        {
            Name = "同坐标附合法接力点",
            Json = JsonArray(MakeRoute(ReaderMap, "同坐标附合法接力点", (1000, 2000, 3000), (1000, 2000, 3000),
                new[] { (1100.0, 2000.0, 3000.0), (1000.0, 2000.0, 3000.0) },
                relays: new[] { (1000.0, 2000.0, 3000.0), (1100.0, 2000.0, 3000.0) })),
            DirectThrows = false,
            Count = 1,
            Validate = routes => CheckCore(routes[0], ReaderMap, "同坐标附合法接力点", null,
                (1000f, 2000f, 3000f), (1000f, 2000f, 3000f),
                new[] { (1100f, 2000f, 3000f), (1000f, 2000f, 3000f) },
                new[] { (1000f, 2000f, 3000f), (1100f, 2000f, 3000f) }, 0f)
        };
    }

    static void RunCase(Analysis a, string tempDir, int index, ReadCase c)
    {
        string file = Path.Combine(tempDir, $"case-{index:00}.json");
        string narrow = Path.Combine(tempDir, $"narrow-{index:00}.json");
        if (c.Json != null) WriteUtf8(file, c.Json);

        ModSourceBridge.ResetReaderObservations();
        bool directThrew = false;
        string directError = "";
        var direct = new List<RouteFollower.CachedPath>();
        try
        {
            direct = ModSourceBridge.ParseRouteFile(file);
        }
        catch (ToolException ex)
        {
            directThrew = true;
            directError = ex.Message;
        }
        string[] directLogs = ModSourceBridge.ReaderLogs.ToArray();

        ModSourceBridge.PrepareReaderLoad(file, narrow);
        bool loadThrew = false;
        string loadError = "";
        var loaded = new List<RouteFollower.CachedPath>();
        try
        {
            loaded = ModSourceBridge.InvokeLoadBundledPathsDirect();
        }
        catch (Exception ex)
        {
            loadThrew = true;
            loadError = ex.Message;
        }
        bool loadedFlag = ModSourceBridge.BundledLoaded;
        var cached = new List<RouteFollower.CachedPath>(ModSourceBridge.GetRoutes());
        string[] loadLogs = ModSourceBridge.ReaderLogs.ToArray();
        int narrowParse = ModSourceBridge.NarrowParseCount;
        int narrowSet = ModSourceBridge.NarrowSetLinesCount;
        int narrowSaw = ModSourceBridge.NarrowSawRouteCount;

        bool directOk = directThrew == c.DirectThrows;
        bool directCountOk = directThrew || direct.Count == c.Count;
        bool loadOk = !loadThrew && loaded.Count == (directThrew ? 0 : c.Count);
        string? compare = directThrew ? null : CompareRoutes(direct, loaded);
        bool cacheOk = loadedFlag && CompareRoutes(cached, loaded) == null;
        bool directLogOk = directLogs.Length == 0;
        bool narrowOk = directThrew
            ? (narrowParse == 0 && narrowSet == 0)
            : (narrowParse == 1 && narrowSet == 1 && narrowSaw == loaded.Count
                && ModSourceBridge.ReaderSequence.SequenceEqual(new[] { "narrow-parse", "narrow-set-lines" }));
        bool logOk;
        if (directThrew)
            logOk = loadLogs.Any(x => x.Contains("内置路径加载失败", StringComparison.Ordinal))
                && !loadLogs.Any(x => x.Contains("内置路径加载:", StringComparison.Ordinal));
        else if (loaded.Count > 0)
            logOk = loadLogs.Any(x => x.Contains($"内置路径加载: {loaded.Count} 条", StringComparison.Ordinal))
                && !loadLogs.Any(x => x.Contains("内置路径加载失败", StringComparison.Ordinal));
        else
            logOk = loadLogs.Length == 0;

        string? validation = null;
        if (!directThrew && c.Validate != null)
        {
            try { validation = c.Validate(direct); }
            catch (Exception ex) { validation = ex.Message; }
        }

        bool ok = directOk && directCountOk && loadOk && compare == null && cacheOk && directLogOk && narrowOk && logOk && validation == null;
        string detail =
            $"文件={Path.GetFileName(file)}；直接解析：抛异常={directThrew}，返回 {direct.Count} 条" +
            (directThrew ? $"（{directError}）" : "") +
            $"；加载入口：抛异常={loadThrew}，返回 {loaded.Count} 条，已加载标记={loadedFlag}，缓存 {cached.Count} 条" +
            (loadThrew ? $"（{loadError}）" : "") +
            $"；直接与加载逐字段一致={(compare == null ? "是" : compare)}；加载日志={FormatLogs(loadLogs)}" +
            $"；窄桥解析/设置/解析时路线数={narrowParse}/{narrowSet}/{narrowSaw}" +
            (loadThrew ? $"；加载异常={loadError}" : "") +
            (compare != null ? $"；差异={compare}" : "") +
            (validation != null ? $"；字段核对失败={validation}" : "");

        AddCheck(a, "文件读取 " + c.Name, ok, detail);
    }

    static void TestLockedFile(Analysis a, string tempDir)
    {
        string file = Path.Combine(tempDir, "locked.json");
        WriteUtf8(file, JsonArray(MakeRoute(ReaderMap, "文件读取异常", (0, 0, 0), (5000, 0, 0),
            new[] { (0.0, 0.0, 0.0), (5000.0, 0.0, 0.0) })));
        string narrow = Path.Combine(tempDir, "locked-narrow.json");

        bool directThrew = false;
        bool loadThrew = false;
        var loaded = new List<RouteFollower.CachedPath>();
        ModSourceBridge.ResetReaderObservations();
        using (var stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            try { _ = ModSourceBridge.ParseRouteFile(file); }
            catch (ToolException) { directThrew = true; }

            ModSourceBridge.PrepareReaderLoad(file, narrow);
            try { loaded = ModSourceBridge.InvokeLoadBundledPathsDirect(); }
            catch (Exception) { loadThrew = true; }
        }

        bool flag = ModSourceBridge.BundledLoaded;
        string[] logs = ModSourceBridge.ReaderLogs.ToArray();
        bool logOk = logs.Any(x => x.Contains("内置路径加载失败", StringComparison.Ordinal));
        string logText = FormatLogs(logs).Replace(tempDir, "<temp>");
        bool ok = directThrew && !loadThrew && loaded.Count == 0 && flag
            && logOk && ModSourceBridge.NarrowParseCount == 0 && ModSourceBridge.NarrowSetLinesCount == 0;
        AddCheck(a, "文件读取 读取入口文件异常",
            ok,
            $"文件被独占打开；直接解析抛异常={directThrew}；加载入口抛异常={loadThrew}，返回 {loaded.Count} 条，已加载标记={flag}；加载日志={logText}；窄桥解析/设置={ModSourceBridge.NarrowParseCount}/{ModSourceBridge.NarrowSetLinesCount}");
    }

    static void TestNarrowFailure(Analysis a, string tempDir)
    {
        string file = Path.Combine(tempDir, "narrow-failure.json");
        string narrow = Path.Combine(tempDir, "narrow-failure-narrow.json");
        WriteUtf8(file, JsonArray(MakeRoute(ReaderMap, "窄桥异常时主路线", (0, 0, 0), (5000, 0, 0),
            new[] { (0.0, 0.0, 0.0), (5000.0, 0.0, 0.0) })));
        ModSourceBridge.PrepareReaderLoad(file, narrow);
        ModSourceBridge.NarrowThrow = true;
        bool loadThrew = false;
        var loaded = new List<RouteFollower.CachedPath>();
        try { loaded = ModSourceBridge.InvokeLoadBundledPathsDirect(); }
        catch (Exception) { loadThrew = true; }
        bool flag = ModSourceBridge.BundledLoaded;
        string[] logs = ModSourceBridge.ReaderLogs.ToArray();
        bool routeLog = logs.Any(x => x.Contains("内置路径加载: 1 条", StringComparison.Ordinal));
        bool narrowLog = logs.Any(x => x.Contains("[窄桥] 中线加载失败", StringComparison.Ordinal));
        bool orderOk = false;
        if (routeLog && narrowLog)
        {
            int routeIndex = Array.FindIndex(logs, x => x.Contains("内置路径加载: 1 条", StringComparison.Ordinal));
            int narrowIndex = Array.FindIndex(logs, x => x.Contains("[窄桥] 中线加载失败", StringComparison.Ordinal));
            orderOk = routeIndex >= 0 && narrowIndex > routeIndex;
        }
        bool ok = !loadThrew && loaded.Count == 1 && flag && routeLog && narrowLog && orderOk
            && ModSourceBridge.NarrowParseCount == 1 && ModSourceBridge.NarrowSetLinesCount == 0
            && ModSourceBridge.NarrowSawRouteCount == 1;
        AddCheck(a, "读取入口 窄桥单独抛异常",
            ok,
            $"主路线返回 {loaded.Count} 条，已加载标记={flag}；加载入口抛异常={loadThrew}；窄桥解析/设置/解析时路线数={ModSourceBridge.NarrowParseCount}/{ModSourceBridge.NarrowSetLinesCount}/{ModSourceBridge.NarrowSawRouteCount}；日志顺序正确={orderOk}；日志={FormatLogs(logs)}");
    }

    static void TestRepeatLoads(Analysis a, string tempDir)
    {
        RunRepeatScenario(a, tempDir, "文件缺失后补文件", "repeat-missing.json", null,
            JsonArray(MakeRoute(ReaderMap, "补文件后路线", (0, 0, 0), (5000, 0, 0),
                new[] { (0.0, 0.0, 0.0), (5000.0, 0.0, 0.0) })),
            0, false, null);
        RunRepeatScenario(a, tempDir, "解析异常后换合法文件", "repeat-invalid.json", "[{\"map\":\"broken\"",
            JsonArray(MakeRoute(ReaderMap, "异常后合法路线", (0, 0, 0), (5000, 0, 0),
                new[] { (0.0, 0.0, 0.0), (5000.0, 0.0, 0.0) })),
            0, true, null);
        RunRepeatScenario(a, tempDir, "成功后换内容", "repeat-success.json",
            JsonArray(MakeRoute(ReaderMap, "第一次内容", (0, 0, 0), (5000, 0, 0),
                new[] { (0.0, 0.0, 0.0), (5000.0, 0.0, 0.0) })),
            JsonArray(MakeRoute(ReaderMap, "第二次内容", (1000, 0, 0), (6000, 0, 0),
                new[] { (1000.0, 0.0, 0.0), (6000.0, 0.0, 0.0) })),
            1, false, "第一次内容");
    }

    static void RunRepeatScenario(Analysis a, string tempDir, string name, string fileName,
                                   string? firstContent, string? secondContent,
                                   int expectedFirstCount, bool firstParseThrows, string? expectedNote)
    {
        string file = Path.Combine(tempDir, fileName);
        string narrow = Path.Combine(tempDir, fileName + ".narrow");
        if (firstContent != null) WriteUtf8(file, firstContent);
        else if (File.Exists(file)) File.Delete(file);

        ModSourceBridge.PrepareReaderLoad(file, narrow);
        bool flagBefore = ModSourceBridge.BundledLoaded;
        var first = ModSourceBridge.InvokeLoadBundledPathsDirect();
        bool flagAfterFirst = ModSourceBridge.BundledLoaded;
        int parseAfterFirst = ModSourceBridge.NarrowParseCount;
        int setAfterFirst = ModSourceBridge.NarrowSetLinesCount;
        int logsAfterFirst = ModSourceBridge.ReaderLogs.Count;

        if (secondContent != null) WriteUtf8(file, secondContent);
        else if (File.Exists(file)) File.Delete(file);

        var second = ModSourceBridge.InvokeLoadBundledPathsDirect();
        bool flagAfterSecond = ModSourceBridge.BundledLoaded;
        int parseAfterSecond = ModSourceBridge.NarrowParseCount;
        int setAfterSecond = ModSourceBridge.NarrowSetLinesCount;
        int logsAfterSecond = ModSourceBridge.ReaderLogs.Count;
        string? compare = CompareRoutes(first, second);
        string? actualNote = second.Count > 0 ? second[0].Note : null;

        bool ok = !flagBefore && flagAfterFirst && flagAfterSecond
            && first.Count == expectedFirstCount && second.Count == expectedFirstCount
            && parseAfterFirst == (firstParseThrows ? 0 : 1)
            && setAfterFirst == (firstParseThrows ? 0 : 1)
            && parseAfterSecond == parseAfterFirst && setAfterSecond == setAfterFirst
            && logsAfterSecond == logsAfterFirst
            && compare == null && actualNote == expectedNote;

        AddCheck(a, "重复加载 " + name, ok,
            $"开始前标记={flagBefore}；第1次：返回 {first.Count} 条，标记={flagAfterFirst}，窄桥解析/设置={parseAfterFirst}/{setAfterFirst}，日志 {logsAfterFirst} 条；" +
            $"第2次直接调用 LoadBundledPaths：返回 {second.Count} 条，标记={flagAfterSecond}，窄桥解析/设置={parseAfterSecond}/{setAfterSecond}，日志 {logsAfterSecond} 条；" +
            $"两次路线逐字段一致={(compare == null ? "是" : compare)}；保留内容={actualNote ?? "无路线"}，预期={expectedNote ?? "无路线"}");
    }

    static void TestReplay(Analysis a, string tempDir)
    {
        string file = Path.Combine(tempDir, "replay.json");
        string json = JsonArray(
            MakeRoute(ReplayMap, "回放样例 A 正向基线", (0, 0, 0), (10000, 0, 0),
                new[] { (0.0, 0.0, 0.0), (5000.0, 0.0, 0.0), (10000.0, 0.0, 0.0) }),
            MakeRoute(ReplayMap, "回放样例 B 相邻路线", (1000, 0, 0), (10000, 0, 0),
                new[] { (1000.0, 0.0, 0.0), (5500.0, 0.0, 0.0), (10000.0, 0.0, 0.0) }),
            MakeRoute(ReplayMap, "回放样例 C 单向", (20000, 0, 0), (30000, 0, 0),
                new[] { (20000.0, 0.0, 0.0), (25000.0, 0.0, 0.0), (30000.0, 0.0, 0.0) }, true),
            MakeRoute(ReplayMap, "回放样例 D 上层同平面", (40000, 0, 1000), (50000, 0, 1000),
                new[] { (40000.0, 0.0, 1000.0), (45000.0, 0.0, 1000.0), (50000.0, 0.0, 1000.0) }),
            MakeRoute(ReplayMap, "回放样例 E 下层同平面", (40000, 0, 0), (50000, 0, 0),
                new[] { (40000.0, 0.0, 0.0), (45000.0, 0.0, 0.0), (50000.0, 0.0, 0.0) }));
        WriteUtf8(file, json);

        ModSourceBridge.PrepareReaderLoad(file, Path.Combine(tempDir, "replay-narrow.json"));
        var routes = ModSourceBridge.InvokeLoadBundledPathsDirect();
        if (routes.Count != 5)
        {
            AddCheck(a, "回放样例加载", false, $"实际加载 {routes.Count} 条，预期 5 条");
            return;
        }
        var ids = new List<string> { "A", "B", "C", "D", "E" };
        var mapById = new Dictionary<RouteFollower.CachedPath, string>();
        for (int i = 0; i < routes.Count; i++) mapById[routes[i]] = ids[i];

        AddCheck(a, "回放样例路线表", true,
            "地图=" + ReplayMap + "；" + string.Join("；", routes.Select((cp, i) =>
                $"{ids[i]}: 起={FormatVec(cp.From)}，终={FormatVec(cp.To)}，点={cp.Points.Count}，接力={cp.Relays.Count}，单向={cp.OneWay}，LenCm={cp.LenCm.ToString("0.###", CultureInfo.InvariantCulture)}")));

        ModSourceBridge.SetRoutes(routes);
        ModSourceBridge.SetCurrentMap(ReplayMap);
        var steps = new List<ReplayStep>
        {
            new()
            {
                Name = "正向（A/B 相邻路线竞争）", Origin = new FVector(0, 0, 0), Goal = new FVector(10000, 0, 0),
                ExpectedId = "A", ExpectedReversed = false,
                Note = "A、B 均命中，A 的端点贴合度更小"
            },
            new()
            {
                Name = "反向（A/B 相邻路线竞争）", Origin = new FVector(10000, 0, 0), Goal = new FVector(0, 0, 0),
                ExpectedId = "A", ExpectedReversed = true,
                Note = "A、B 均可反向，A 的端点贴合度更小"
            },
            new()
            {
                Name = "连续换目标（换到 B 的起点）", Origin = new FVector(10000, 0, 0), Goal = new FVector(1000, 0, 0),
                ExpectedId = "B", ExpectedReversed = true,
                Note = "连续调用，不改缓存；B 的端点贴合度更小"
            },
            new()
            {
                Name = "单向正向", Origin = new FVector(20000, 0, 0), Goal = new FVector(30000, 0, 0),
                ExpectedId = "C", ExpectedReversed = false,
                Note = "C 只能正向"
            },
            new()
            {
                Name = "单向反向拒绝", Origin = new FVector(30000, 0, 0), Goal = new FVector(20000, 0, 0),
                ExpectNoMatch = true,
                Note = "C 为单向，反向应返回空结果"
            },
            new()
            {
                Name = "同平面多层（下层）", Origin = new FVector(40000, 0, 0), Goal = new FVector(50000, 0, 0),
                ExpectedId = "E", ExpectedReversed = false,
                Note = "D 与 E 平面相同，D 高差 1000cm 被高度闸门排除"
            },
            new()
            {
                Name = "同平面多层（上层）", Origin = new FVector(40000, 0, 1000), Goal = new FVector(50000, 0, 1000),
                ExpectedId = "D", ExpectedReversed = false,
                Note = "D 与 E 平面相同，E 高差 1000cm 被高度闸门排除"
            }
        };

        for (int i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            string candidateText = DescribeCandidates(routes, ids, ReplayMap, step.Origin, step.Goal);
            bool actual = ModSourceBridge.TryCacheRoute(step.Origin, step.Goal, out var path);
            var selected = ModSourceBridge.LastMatchedRoute;
            string selectedId = selected != null && mapById.TryGetValue(selected, out var id) ? id : "";
            string selectedText = selected == null
                ? "未命中"
                : $"{selectedId}（{(ModSourceBridge.LastMatchedReversed ? "反向" : "正向")}）";
            bool ok;
            if (step.ExpectNoMatch)
                ok = !actual && path.Count == 0 && selected == null;
            else
            {
                var expectedRoute = routes[ids.IndexOf(step.ExpectedId!)];
                ok = actual && ReferenceEquals(selected, expectedRoute)
                    && ModSourceBridge.LastMatchedReversed == step.ExpectedReversed
                    && PathEquals(path, expectedRoute.Points, step.ExpectedReversed);
            }

            AddCheck(a, "回放 " + step.Name, ok,
                $"地图={ReplayMap}；起={FormatVec(step.Origin)}；终={FormatVec(step.Goal)}；库内同图候选={string.Join("、", ids)}；" +
                $"实际通过端点闸门的候选={candidateText}；最终命中={selectedText}；返回点={FormatPath(path)}；说明={step.Note}" +
                (i == 2 ? "；与上一步为连续调用" : ""));
        }
    }

    static string DescribeCandidates(List<RouteFollower.CachedPath> routes, List<string> ids, string map,
                                     FVector origin, FVector goal)
    {
        var result = new List<string>();
        for (int i = 0; i < routes.Count; i++)
        {
            var cp = routes[i];
            if (cp.Map != map || cp.Points.Count < 2) continue;
            float gate = ModSourceBridge.EndpointGateCm(cp.LenCm);
            bool direct = ModSourceBridge.EndpointHit(origin, cp.From, gate)
                && ModSourceBridge.EndpointHit(goal, cp.To, gate);
            bool reverse = !cp.OneWay
                && ModSourceBridge.EndpointHit(origin, cp.To, gate)
                && ModSourceBridge.EndpointHit(goal, cp.From, gate);
            if (direct) result.Add(ids[i] + "正向");
            if (reverse) result.Add(ids[i] + "反向");
        }
        return result.Count == 0 ? "无" : string.Join("、", result);
    }

    static string? CheckCore(RouteFollower.CachedPath r, string? map, string? note, bool? oneWay,
                             (float x, float y, float z)? from, (float x, float y, float z)? to,
                             (float x, float y, float z)[]? points, (float x, float y, float z)[]? relays,
                             float? lenCm)
    {
        if (map != null && r.Map != map) return $"Map={r.Map}，预期 {map}";
        if (note != null && r.Note != note) return $"Note={r.Note}，预期 {note}";
        if (oneWay.HasValue && r.OneWay != oneWay.Value) return $"OneWay={r.OneWay}，预期 {oneWay.Value}";
        if (from.HasValue && !VecEquals(r.From, from.Value.x, from.Value.y, from.Value.z))
            return $"From={FormatVec(r.From)}，预期 {FormatVec(from.Value)}";
        if (to.HasValue && !VecEquals(r.To, to.Value.x, to.Value.y, to.Value.z))
            return $"To={FormatVec(r.To)}，预期 {FormatVec(to.Value)}";
        if (points != null && !PointsEqual(r.Points, points))
            return $"Points={FormatPath(r.Points)}，预期 {FormatExpected(points)}";
        if (relays != null && !PointsEqual(r.Relays, relays))
            return $"Relays={FormatPath(r.Relays)}，预期 {FormatExpected(relays)}";
        if (lenCm.HasValue && BitConverter.SingleToInt32Bits(r.LenCm) != BitConverter.SingleToInt32Bits(lenCm.Value))
            return $"LenCm={r.LenCm.ToString("0.###", CultureInfo.InvariantCulture)}，预期 {lenCm.Value.ToString("0.###", CultureInfo.InvariantCulture)}";
        return null;
    }

    static string? CompareRoutes(List<RouteFollower.CachedPath> expected, List<RouteFollower.CachedPath> actual)
    {
        if (expected.Count != actual.Count) return $"数量 {actual.Count}，预期 {expected.Count}";
        for (int i = 0; i < expected.Count; i++)
        {
            var e = expected[i];
            var x = actual[i];
            if (e.Map != x.Map) return $"第{i + 1}条 Map={x.Map}，预期 {e.Map}";
            if (e.Note != x.Note) return $"第{i + 1}条 Note={x.Note}，预期 {e.Note}";
            if (e.OneWay != x.OneWay) return $"第{i + 1}条 OneWay={x.OneWay}，预期 {e.OneWay}";
            if (!VecEquals(x.From, e.From.X, e.From.Y, e.From.Z)) return $"第{i + 1}条 From 不一致";
            if (!VecEquals(x.To, e.To.X, e.To.Y, e.To.Z)) return $"第{i + 1}条 To 不一致";
            if (!PathEquals(x.Points, e.Points, false)) return $"第{i + 1}条 Points 不一致";
            if (!PathEquals(x.Relays, e.Relays, false)) return $"第{i + 1}条 Relays 不一致";
            if (BitConverter.SingleToInt32Bits(x.LenCm) != BitConverter.SingleToInt32Bits(e.LenCm))
                return $"第{i + 1}条 LenCm={x.LenCm}，预期 {e.LenCm}";
        }
        return null;
    }

    static bool PointsEqual(List<FVector> actual, (float x, float y, float z)[] expected)
    {
        if (actual.Count != expected.Length) return false;
        for (int i = 0; i < actual.Count; i++)
        {
            if (!VecEquals(actual[i], expected[i].x, expected[i].y, expected[i].z)) return false;
        }
        return true;
    }

    static bool PathEquals(List<FVector> actual, List<FVector> expected, bool reversed)
    {
        if (actual.Count != expected.Count) return false;
        for (int i = 0; i < actual.Count; i++)
        {
            var e = reversed ? expected[expected.Count - 1 - i] : expected[i];
            if (!VecEquals(actual[i], e.X, e.Y, e.Z)) return false;
        }
        return true;
    }

    static bool VecEquals(FVector v, float x, float y, float z)
        => BitConverter.SingleToInt32Bits(v.X) == BitConverter.SingleToInt32Bits(x)
        && BitConverter.SingleToInt32Bits(v.Y) == BitConverter.SingleToInt32Bits(y)
        && BitConverter.SingleToInt32Bits(v.Z) == BitConverter.SingleToInt32Bits(z);

    static string MakeRoute(string map, string note, (double x, double y, double z) from, (double x, double y, double z) to,
                            (double x, double y, double z)[]? points, bool? oneway = null,
                            (double x, double y, double z)[]? relays = null)
        => MakeRouteWithRawOneWay(map, note, from, to, points, oneway.HasValue ? (oneway.Value ? "true" : "false") : null, relays);

    static string MakeRouteWithRawOneWay(string map, string note, (double x, double y, double z) from,
                                          (double x, double y, double z) to,
                                          (double x, double y, double z)[]? points, string? onewayRaw,
                                          (double x, double y, double z)[]? relays = null)
    {
        var sb = new StringBuilder();
        sb.Append("{\"map\":").Append(JsonSerializer.Serialize(map));
        sb.Append(",\"note\":").Append(JsonSerializer.Serialize(note));
        if (onewayRaw != null) sb.Append(",\"oneway\":").Append(onewayRaw);
        sb.Append(",\"from\":").Append(PointJson(from));
        sb.Append(",\"to\":").Append(PointJson(to));
        if (points != null) sb.Append(",\"points\":[").Append(string.Join(",", points.Select(PointJson))).Append(']');
        if (relays != null) sb.Append(",\"relays\":[").Append(string.Join(",", relays.Select(PointJson))).Append(']');
        sb.Append('}');
        return sb.ToString();
    }

    static string PointJson((double x, double y, double z) p)
        => $"{{\"x\":{p.x.ToString("0.###", CultureInfo.InvariantCulture)},\"y\":{p.y.ToString("0.###", CultureInfo.InvariantCulture)},\"z\":{p.z.ToString("0.###", CultureInfo.InvariantCulture)}}}";

    static string JsonArray(params string[] items) => "[" + string.Join(",", items) + "]";

    static void WriteUtf8(string path, string text)
        => File.WriteAllText(path, text, new UTF8Encoding(false));

    static string FormatVec(FVector v)
        => $"({v.X.ToString("0.###", CultureInfo.InvariantCulture)},{v.Y.ToString("0.###", CultureInfo.InvariantCulture)},{v.Z.ToString("0.###", CultureInfo.InvariantCulture)})";

    static string FormatVec((float x, float y, float z) v)
        => $"({v.x.ToString("0.###", CultureInfo.InvariantCulture)},{v.y.ToString("0.###", CultureInfo.InvariantCulture)},{v.z.ToString("0.###", CultureInfo.InvariantCulture)})";

    static string FormatPath(List<FVector> path)
        => "[" + string.Join(",", path.Select(FormatVec)) + "]";

    static string FormatExpected((float x, float y, float z)[] points)
        => "[" + string.Join(",", points.Select(FormatVec)) + "]";

    static string FormatLogs(string[] logs)
        => logs.Length == 0 ? "无" : string.Join(" | ", logs);
}
