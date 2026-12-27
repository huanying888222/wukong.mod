using System.Globalization;

internal static class Program
{
    internal static string Pack = "";
    internal static string ModRoot = "";
    internal static string? Only = null;

    private static int Main(string[] args)
    {
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--pack" && i + 1 < args.Length) Pack = Path.GetFullPath(args[++i]);
                else if (args[i] == "--mod-root" && i + 1 < args.Length) ModRoot = Path.GetFullPath(args[++i]);
                else if (args[i] == "--report" && i + 1 < args.Length) Options.Report = args[++i];
                else if (args[i] == "--json" && i + 1 < args.Length) Options.Json = args[++i];
                else if (args[i] == "--only" && i + 1 < args.Length) Only = args[++i];
                else if (args[i] == "--list") { Options.List = true; }
                else throw new ArgumentException("unknown argument " + args[i]);
            }
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
            if (string.IsNullOrEmpty(Pack)) throw new ArgumentException("--pack is required");
            if (string.IsNullOrEmpty(ModRoot)) throw new ArgumentException("--mod-root is required");
            Harness.ModRoot = ModRoot;

            CatalogCases.RunAll();
            PlaybackCases.RunAll();
            SharedAudioCases.Run();
            JointCases.Run();
            WiringCases.Run();

            int selected = Check.Results.Count;
            int passed = Check.Results.Count(r => r.Ok);
            int failed = selected - passed;
            Check.WriteReport(Options.Report, Options.Json, selected, passed, failed);
            Console.WriteLine($"NARRATIONCHECK selected={selected} passed={passed} failed={failed} exit={(failed == 0 ? 0 : 3)}");
            return failed == 0 ? 0 : 3;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("TOOLERROR " + ex.GetType().Name + ": " + ex.Message);
            return 4;
        }
    }

    internal static void Case(string id, string name, Action body)
    {
        if (Only != null && !string.Equals(id, Only, StringComparison.OrdinalIgnoreCase)) return;
        Check.Run(id, name, () =>
        {
            Harness.Reset(ModRoot);
            try { body(); }
            finally
            {
                // 每个场景都走生产的完整卸载，包括异常路径。
                AudioDescriptionHandler.Stop();
                ResidentAudio.Stop();
                Harness.Patcher?.UnpatchAll("WkAccess.NarrationCheck");
                Harness.Patcher = null;
                Check.Equal(0, GameFrameTick.Entries.Count, "场景收尾后登记任务为0");
            }
        });
    }
}

internal static class Options
{
    internal static string? Report, Json;
    internal static bool List;
}
