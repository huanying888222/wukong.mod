namespace WkAccess.ReviewSessionCheck;

internal static partial class Program
{
    static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--child-probe")
        {
            WkAccess.A11y.MonotonicClock.Set(40_000);
            WkAccess.A11y.SpeechHistory.Init(args[1]);
            Console.WriteLine("child_count=" + WkAccess.A11y.SpeechHistory.Count);
            return 0;
        }

        TestEnv.Init();
        string report = Environment.GetEnvironmentVariable("REVIEW_SESSION_REPORT")
                        ?? Path.Combine(TestEnv.Root, "ReviewSessionCheck-report.txt");

        RunHistoryCases();
        RunReloadCases();
        RunReviewCases();
        RunInputCases();
        RunLoadingTipCases();
        RunAchievementCases();
        RunDefeatCases();
        RunTeacherCases();

        return SummarizeAndWrite(report);
    }
}
