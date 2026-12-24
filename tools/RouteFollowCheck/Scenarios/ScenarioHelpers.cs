namespace WkAccess.RouteFollowCheck
{
    public static class ScenarioHelpers
    {
        public static FVector V(float x, float y, float z) => new(x, y, z);
        public static FVector V(Vec3 p) => new(p.X, p.Y, p.Z);

        public static FixtureSet Empty(string description) => new()
        {
            PathsJson = FixtureJson.Routes(),
            NarrowJson = FixtureJson.Narrow(),
            Description = description,
        };

        public static FixtureSet Official(string description)
        {
            return new FixtureSet
            {
                PathsJson = File.ReadAllBytes(Path.Combine(RepoPaths.Root, "csharp", "WkAccess", "bundled-paths.json")),
                NarrowJson = File.ReadAllBytes(Path.Combine(RepoPaths.Root, "csharp", "WkAccess", "bundled-narrow.json")),
                Description = description,
            };
        }

        public static void ExpectSpeechSequence(ReplayEngine engine, string name, params string[] expected)
        {
            var actual = engine.Result.Speech.Select(s => s.Text).ToArray();
            engine.CheckEqual(name, string.Join(" ｜ ", expected), string.Join(" ｜ ", actual));
        }

        public static void ExpectSpeechCount(ReplayEngine engine, string name, string text, int count)
        {
            engine.CheckEqual(name, count,
                engine.Result.Speech.Count(s => string.Equals(s.Text, text, StringComparison.Ordinal)));
        }

        public static void ExpectNoSpeech(ReplayEngine engine, string name, string fragment)
        {
            var hits = engine.Result.Speech.Where(s => s.Text.Contains(fragment, StringComparison.Ordinal)).ToList();
            engine.CheckEqual(name, 0, hits.Count, hits.Count > 0 ? hits[0].ContextId : "");
        }

        public static TimelineRecord? TickAt(CaseResult result, long ms)
            => result.Timeline.FirstOrDefault(t => t.Kind == "tick" && t.AtMs == ms);

        public static TimelineRecord? LatestTick(CaseResult result)
            => result.Timeline.LastOrDefault(t => t.Kind == "tick");

        public static TimelineRecord? Api(CaseResult result, string label)
            => result.Timeline.FirstOrDefault(t => t.Kind == "api" && t.Label == label);

        public static RouteRecord? RouteAt(CaseResult result, int index = 0)
            => result.Routes.Skip(index).FirstOrDefault();

        public static string SpeechIn(CaseResult result, string contextId)
            => string.Join(" ｜ ", result.Speech.Where(s => s.ContextId == contextId).Select(s => s.Text));

        public static List<FVector> Fvs(params Vec3[] points)
            => points.Select(V).ToList();
    }
}
