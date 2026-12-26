namespace WkAccess.TerrainHintCheck;

internal sealed class TestCase
{
    public string Id = "";
    public string Title = "";
    public Action<Checks> Run = _ => { };
}

internal static class Harness
{
    public static string WkAccessDir = "";

    public static void Initialize()
    {
        RepoPaths.FindRoot();
        WkAccessDir = Path.Combine(RepoPaths.Root, "csharp", "WkAccess");
        Common.ModDir = Path.Combine(RepoPaths.Root, "csharp");
        BuildInfo.ModName = "WkAccess";
        VirtualEnvironment.Reset();
        GameFrameTick.ResetForCase();
        ReplayRuntime.Current = null;
        TerrainHintPolicy.Reset();
    }

    public static ReplayEngine NewEngine(string id)
    {
        var definition = new CaseDefinition
        {
            Id = id,
            Title = "TerrainHintCheck",
            Group = "专项",
            Kind = CaseKind.Normal,
            InputNote = "独立子进程",
        };
        var engine = new ReplayEngine(definition, Path.Combine(RepoPaths.Root, "csharp"));
        ReplayRuntime.Current = engine;
        return engine;
    }

    public static ReplayEngine Official(string id)
    {
        var engine = NewEngine(id);
        engine.LoadBundled();
        RouteMarks.LoadBundled();
        return engine;
    }

    /// <summary>只把正式 bundled-marks.json 复制进独立夹具；路线表为空，便于精确投喂合成导航路径。</summary>
    public static ReplayEngine MarksOnly(string id)
    {
        string oldDir = Common.ModDir;
        string dir = Path.Combine(RepoPaths.ReportsDir, "fixtures", "marks-only-" + id + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        string mod = Path.Combine(dir, "WkAccess");
        Directory.CreateDirectory(mod);
        File.Copy(Path.Combine(WkAccessDir, "bundled-marks.json"), Path.Combine(mod, "bundled-marks.json"));
        File.WriteAllText(Path.Combine(mod, "bundled-paths.json"), "[]", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(mod, "bundled-narrow.json"), "[]", new UTF8Encoding(false));
        try
        {
            Common.ModDir = dir;
            var engine = NewEngine(id);
            engine.LoadBundled();
            RouteMarks.LoadBundled();
            return engine;
        }
        finally
        {
            Common.ModDir = oldDir;
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    public static void Clear(ReplayEngine engine)
    {
        engine.Result.Speech.Clear();
        engine.Result.Logs.Clear();
        engine.Result.Exceptions.Clear();
        engine.Result.RouteMarksCalls.Clear();
    }

    public static int Count(ReplayEngine engine, string text)
        => engine.Result.Speech.Count(s => string.Equals(s.Text, text, StringComparison.Ordinal));

    public static string Speech(ReplayEngine engine)
        => string.Join(" | ", engine.Result.Speech.Select(s => s.Text));
}
