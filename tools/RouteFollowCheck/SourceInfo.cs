namespace WkAccess.RouteFollowCheck
{
    public static class SourceInfo
    {
        static readonly string[] LinkedFiles =
        {
            "csharp/WkAccess/BM/Navigation/RouteFollower.cs",
            "csharp/WkAccess/BM/Navigation/RouteFollower.Matching.cs",
            "csharp/WkAccess/BM/Navigation/RouteFollower.Deviation.cs",
            "csharp/WkAccess/BM/Navigation/RouteFollower.Arrival.cs",
            "csharp/WkAccess/BM/Navigation/RouteFollower.State.cs",
            "csharp/WkAccess/BM/Navigation/BundledPathReader.cs",
            "csharp/WkAccess/BM/Navigation/RoutePlanner.cs",
            "csharp/WkAccess/BM/Navigation/NarrowCenterline.cs",
            "csharp/WkAccess/BM/Navigation/AreasData.cs",
            "csharp/WkAccess/bundled-paths.json",
            "csharp/WkAccess/bundled-narrow.json",
            "tools/RouteFollowCheck/Scenarios/expected-cases.txt",
        };

        public static Dictionary<string, string> FileHashes()
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var rel in LinkedFiles)
            {
                string path = Path.Combine(RepoPaths.Root, rel.Replace('/', Path.DirectorySeparatorChar));
                result[rel] = RepoPaths.Sha256File(path);
            }
            string toolDir = RepoPaths.ToolDir;
            var toolFiles = Directory.EnumerateFiles(toolDir, "*.cs", SearchOption.AllDirectories)
                .Concat(Directory.EnumerateFiles(toolDir, "*.csproj", SearchOption.AllDirectories))
                .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                            && !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                            && !p.Contains($"{Path.DirectorySeparatorChar}reports{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                            && !p.Contains($"{Path.DirectorySeparatorChar}generated{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => Path.GetRelativePath(RepoPaths.Root, p), StringComparer.Ordinal);
            foreach (var path in toolFiles)
            {
                string rel = Path.GetRelativePath(RepoPaths.Root, path).Replace('\\', '/');
                result[rel] = RepoPaths.Sha256File(path);
            }
            return result;
        }

        public static string Fingerprint(Dictionary<string, string>? inputs = null)
        {
            var sb = new StringBuilder();
            foreach (var kv in inputs ?? FileHashes())
                sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\n');
            return RepoPaths.Sha256Text(sb.ToString());
        }
    }
}
