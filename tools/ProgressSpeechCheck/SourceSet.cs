namespace WkAccess.A11y;

public static partial class Program
{
    static string _sourceSet = "S4";

    static readonly string[] PopupSourceFileOrder =
    {
        "PopupSpeaker.cs",
        "PopupSpeaker.Progress.cs",
        "PopupSpeaker.Drops.cs",
    };

    static string NormalizeSourceSet(string value)
    {
        string normalized = value.Trim().ToUpperInvariant();
        if (normalized is not ("S0" or "S3" or "S4"))
            throw new ArgumentException($"源集合只能是 S0、S3 或 S4，实际为 {value}。");
        return normalized;
    }

    static string[] PopupSourceFilesForSet(string sourceSet)
    {
        return sourceSet switch
        {
            "S0" => new[] { "PopupSpeaker.cs" },
            "S3" => new[] { "PopupSpeaker.cs", "PopupSpeaker.Progress.cs" },
            "S4" => (string[])PopupSourceFileOrder.Clone(),
            _ => throw new InvalidOperationException($"源集合只能是 S0、S3 或 S4，实际为 {sourceSet}。"),
        };
    }

    static IEnumerable<string> PopupSourceRelativePaths()
        => PopupSourceFilesForSet(_sourceSet).Select(name => "BM\\UI\\" + name);

    static List<PopupSourceText> LoadPopupSources(string root)
    {
        string[] expected = PopupSourceFilesForSet(_sourceSet);
        string dir = Path.Combine(root, "BM", "UI");
        if (!Directory.Exists(dir))
            throw new InvalidOperationException($"找不到 PopupSpeaker 所在目录：{dir}");

        string[] actual = Directory.EnumerateFiles(dir, "PopupSpeaker*.cs", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrEmpty(name))
            .Cast<string>()
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        string[] missing = expected.Where(name => !actual.Contains(name, StringComparer.Ordinal)).ToArray();
        if (missing.Length > 0)
            throw new InvalidOperationException(
                $"源集合 {_sourceSet} 缺少 PopupSpeaker 文件：{string.Join("、", missing)}");
        string[] extra = actual.Where(name => !expected.Contains(name, StringComparer.Ordinal)).ToArray();
        if (extra.Length > 0)
            throw new InvalidOperationException(
                $"源集合 {_sourceSet} 不应包含 PopupSpeaker 文件：{string.Join("、", extra)}");

        var result = new List<PopupSourceText>();
        foreach (string name in expected)
        {
            string raw = File.ReadAllText(Path.Combine(dir, name));
            result.Add(new PopupSourceText(name, raw, MaskCSharp(raw), StripComments(raw)));
        }
        return result;
    }

    static void ValidatePopupSourceSet(string root) => _ = LoadPopupSources(root);

    static string SourceFileSha256(string root, string relativePath)
    {
        string path = Path.Combine(root, relativePath);
        if (!File.Exists(path))
            throw new InvalidOperationException(
                $"源集合 {_sourceSet} 缺少正式文件：{relativePath}");
        using var sha = System.Security.Cryptography.SHA256.Create();
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant();
    }
}

sealed class PopupSourceText
{
    public PopupSourceText(string name, string raw, string masked, string code)
    {
        Name = name;
        Raw = raw;
        Masked = masked;
        Code = code;
    }

    public string Name { get; }
    public string Raw { get; }
    public string Masked { get; }
    public string Code { get; }
}
