using System.Security.Cryptography;

namespace WkAccess.NavMenuCheck;

public static class SourceChecks
{
    public static List<SourceFingerprint> Capture(string? phase = null)
    {
        var list = new List<SourceFingerprint>();
        for (int i = 0; i < GeneratedSourceInfo.Files.Length; i++)
        {
            string path = GeneratedSourceInfo.Files[i];
            string expected = GeneratedSourceInfo.BuildSha256[i];
            string actual = "";
            bool exists = File.Exists(path);
            if (exists)
            {
                using var stream = File.OpenRead(path);
                actual = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            }
            list.Add(new SourceFingerprint
            {
                Label = GeneratedSourceInfo.Labels[i],
                Path = path,
                BuildSha256 = expected,
                RunSha256 = actual,
                Exists = exists,
                MatchesBuild = exists && string.Equals(actual, expected, StringComparison.Ordinal),
            });
        }
        return list;
    }

    public static string? Validate(List<SourceFingerprint> fingerprints, bool againstBuild)
    {
        foreach (var fp in fingerprints)
        {
            if (!fp.Exists) return $"正式源码缺失：{fp.Label} -> {fp.Path}";
            if (againstBuild && !fp.MatchesBuild)
                return $"正式源码在构建后发生变化：{fp.Label}；构建哈希 {fp.BuildSha256}，当前 {fp.RunSha256}";
        }
        return null;
    }

    public static string? ValidateUnchanged(List<SourceFingerprint> start, List<SourceFingerprint> end)
    {
        for (int i = 0; i < Math.Min(start.Count, end.Count); i++)
        {
            if (!end[i].Exists) return $"运行中正式源码缺失：{end[i].Label}";
            if (!string.Equals(start[i].RunSha256, end[i].RunSha256, StringComparison.Ordinal))
                return $"运行中正式源码发生变化：{end[i].Label}；运行前 {start[i].RunSha256}，运行后 {end[i].RunSha256}";
        }
        return null;
    }
}
