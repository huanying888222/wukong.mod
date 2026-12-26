namespace WkAccess.TerrainHintCheck;

internal static class LoaderCases
{
    public static IEnumerable<TestCase> All()
    {
        yield return new() { Id = "L01", Title = "实际加载器：旧十二条保持、新八条逐字段等于参考、旧通道不读新点", Run = L01 };
        yield return new() { Id = "L02", Title = "重复 LoadBundled：不重复计数、不重复播", Run = L02 };
        yield return new() { Id = "L03", Title = "标志文件缺失：新通道静默且导航调用不抛", Run = L03 };
        yield return new() { Id = "L04", Title = "标志文件损坏：加载失败不影响既有导航调用", Run = L04 };
    }

    static void L01(Checks c)
    {
        var e = Harness.Official("L01");
        c.Equal("实际加载器加载 manual 条数", 8, RouteMarks.ManualPoints.Count);
        c.Equal("实际加载器总数日志", 1, e.Result.Logs.Count(l => l.Message == "[路线标记] 内置标记加载: 20 个"));

        using var refDoc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(RepoPaths.ToolDir, "manual-points.json")));
        var expected = refDoc.RootElement.EnumerateArray().Where(x => x.TryGetProperty("manual", out var m) && m.GetDouble() == 1).ToList();
        c.Equal("参考 manual=1 条数", 8, expected.Count);
        for (int i = 0; i < Math.Min(expected.Count, RouteMarks.ManualPoints.Count); i++)
        {
            var x = expected[i];
            var a = RouteMarks.ManualPoints[i];
            c.Equal($"manual[{i + 1}] 地图原文", x.GetProperty("map").GetString(), a.Map);
            c.Equal($"manual[{i + 1}] X", (float)x.GetProperty("x").GetDouble(), a.X);
            c.Equal($"manual[{i + 1}] Y", (float)x.GetProperty("y").GetDouble(), a.Y);
            c.Equal($"manual[{i + 1}] Z", (float)x.GetProperty("z").GetDouble(), a.Z);
            c.Equal($"manual[{i + 1}] 文案原文", x.GetProperty("note").GetString(), a.Note);
            c.Equal($"manual[{i + 1}] 来源原文", x.GetProperty("source").GetString(), a.Source);
        }

        using var ownDoc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Harness.WkAccessDir, "bundled-marks.json")));
        var old = ownDoc.RootElement.EnumerateArray().Where(x => !x.TryGetProperty("manual", out _) || x.GetProperty("manual").GetDouble() != 1).ToList();
        c.Equal("本方原标记保留条数", 12, old.Count);
        foreach (var x in old)
        {
            string map = x.GetProperty("map").GetString()!;
            string note = x.GetProperty("note").GetString()!;
            float px = (float)x.GetProperty("x").GetDouble(), py = (float)x.GetProperty("y").GetDouble(), pz = (float)x.GetProperty("z").GetDouble();
            e.SetMap(map);
            RouteMarks.CheckNearby(new FVector(px, py, pz));
            c.Equal("旧宽范围原文不变｜" + note, "前方标记：" + note, Harness.Speech(e));
            e.Result.Speech.Clear();
        }
        c.Equal("旧六跳仍逐条可读", 6, old.Count(x => x.GetProperty("note").GetString()!.StartsWith("第", StringComparison.Ordinal) && x.GetProperty("note").GetString()!.Contains("跳", StringComparison.Ordinal)));
        var oldNotes = old.Select(x => x.GetProperty("note").GetString() ?? "").ToList();
        c.Equal("水帘洞跳仍是原文", "跳！", oldNotes.FirstOrDefault(n => n == "跳！") ?? "<missing>");

        // 每个新点在旧宽范围坐标里都落在旧 10m 平圈/10m 高差内；生产 CheckNearby 必须跳过 manual。
        Harness.Clear(e);
        foreach (var m in RouteMarks.ManualPoints)
        {
            e.SetMap(m.Map);
            RouteMarks.CheckNearby(new FVector(m.X, m.Y, m.Z));
        }
        c.Equal("旧 CheckNearby 不读八个新点", 0, e.Result.Speech.Count);
        c.Equal("旧通道无新点读屏副作用", 0, Harness.Count(e, RouteMarks.ManualPoints[0].Note));
    }

    static void L02(Checks c)
    {
        var e = Harness.Official("L02");
        int beforeLogs = e.Result.Logs.Count(l => l.Message.StartsWith("[路线标记] 内置标记加载", StringComparison.Ordinal));
        RouteMarks.LoadBundled();
        RouteMarks.LoadBundled();
        c.Equal("重复调用后仍八条", 8, RouteMarks.ManualPoints.Count);
        c.Equal("重复调用只加载一次", beforeLogs, e.Result.Logs.Count(l => l.Message.StartsWith("[路线标记] 内置标记加载", StringComparison.Ordinal)));
        e.SetMap(RouteMarks.ManualPoints[0].Map);
        RouteMarks.CheckNearby(new FVector(RouteMarks.ManualPoints[0].X, RouteMarks.ManualPoints[0].Y, RouteMarks.ManualPoints[0].Z));
        c.Equal("重复初始化旧通道也不重报新点", 0, e.Result.Speech.Count);
    }

    static string FixtureDir(string tag, string? content)
    {
        string dir = Path.Combine(RepoPaths.ReportsDir, "fixtures", "L-" + tag + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        string mod = Path.Combine(dir, "WkAccess");
        Directory.CreateDirectory(mod);
        if (content != null) File.WriteAllText(Path.Combine(mod, "bundled-marks.json"), content, new UTF8Encoding(false));
        return dir;
    }

    static void L03(Checks c)
    {
        string oldDir = Common.ModDir;
        string dir = FixtureDir("missing", null);
        try
        {
            Common.ModDir = dir;
            var e = Harness.NewEngine("L03");
            RouteMarks.LoadBundled();
            c.Equal("缺少标记文件：零条且不抛", 0, RouteMarks.ManualPoints.Count);
            TerrainHint.AfterNavigationUpdate(new FVector(10, 0, 0), new[] { new FVector(10, 0, 0), new FVector(100, 0, 0) }, new[] { 0f, 100f }, 0f);
            c.Equal("缺少标记文件：新通道静默", 0, e.Result.Speech.Count);
            c.True("缺少标记文件：不留下伪成功日志", !e.Result.Logs.Any(l => l.Message.StartsWith("[路线标记] 内置标记加载", StringComparison.Ordinal)));
        }
        finally { Common.ModDir = oldDir; }
    }

    static void L04(Checks c)
    {
        string oldDir = Common.ModDir;
        string dir = FixtureDir("corrupt", "[{\"map\":\"/Game/00Main/Maps/HFS01/HFS01_PersistentLevel\",\"x\":-81379,\"y\":60976,\"z\":-739,\"note\":\"请手动钻过石缝\",\"manual\":1,");
        try
        {
            Common.ModDir = dir;
            var e = Harness.NewEngine("L04");
            RouteMarks.LoadBundled();
            c.Equal("损坏文件：不留下半条 manual", 0, RouteMarks.ManualPoints.Count);
            TerrainHint.AfterNavigationUpdate(new FVector(-81000, 60976, -739), new[] { new FVector(-81000, 60976, -739), new FVector(-81379, 60976, -739) }, new[] { 0f, 379f }, 0f);
            c.Equal("损坏文件：不播不猜", 0, e.Result.Speech.Count);
            c.True("损坏文件：有解析警告", e.Result.Logs.Any(l => l.Message.Contains("[路线标记] 解析失败", StringComparison.Ordinal)));
        }
        finally { Common.ModDir = oldDir; }
    }
}
