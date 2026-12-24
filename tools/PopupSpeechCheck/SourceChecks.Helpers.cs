using System.Text;

namespace WkAccess.A11y;

public static partial class Program
{
    static string? BodyMaskedOrNull(string original, string signature)
    {
        var masked = MaskCSharp(original);
        var bounds = BodyBounds(masked, signature);
        return bounds == null ? null : masked.Substring(bounds.Value.Index, bounds.Value.Length);
    }

    static string? BodyCodeOrNull(string original, string signature)
    {
        var masked = MaskCSharp(original);
        var bounds = BodyBounds(masked, signature);
        if (bounds == null) return null;
        return StripComments(original.Substring(bounds.Value.Index, bounds.Value.Length));
    }

    static string? BodyMaskedOrNull(List<PopupSourceText> files, string signature)
    {
        var found = FindUniqueBody(files, signature);
        if (found == null) return null;
        var (file, bounds) = found.Value;
        return file.Masked.Substring(bounds.Index, bounds.Length);
    }

    static string? BodyCodeOrNull(List<PopupSourceText> files, string signature)
    {
        var found = FindUniqueBody(files, signature);
        if (found == null) return null;
        var (file, bounds) = found.Value;
        return file.Code.Substring(bounds.Index, bounds.Length);
    }

    static (PopupSourceText File, (int Index, int Length) Bounds)? FindUniqueBody(
        List<PopupSourceText> files, string signature)
    {
        var found = new List<(PopupSourceText File, (int Index, int Length) Bounds)>();
        foreach (var file in files)
        {
            var bounds = BodyBounds(file.Masked, signature);
            if (bounds != null) found.Add((file, bounds.Value));
        }
        if (found.Count > 1)
            throw new InvalidOperationException(
                $"源集合 {_sourceSet} 中方法签名重复命中 {found.Count} 次：{signature}");
        return found.Count == 0 ? null : found[0];
    }

    static (int Index, int Length)? BodyBounds(string masked, string signature)
    {
        int sig = masked.IndexOf(signature, StringComparison.Ordinal);
        if (sig < 0) return null;
        int open = masked.IndexOf('{', sig);
        if (open < 0) return null;
        int depth = 0;
        for (int i = open; i < masked.Length; i++)
        {
            if (masked[i] == '{') depth++;
            else if (masked[i] == '}')
            {
                depth--;
                if (depth == 0) return (open + 1, i - open - 1);
            }
        }
        return null;
    }

    static string MaskCSharp(string source) => ProcessCSharp(source, maskStrings: true);
    static string StripComments(string source) => ProcessCSharp(source, maskStrings: false);

    static string ProcessCSharp(string source, bool maskStrings)
    {
        var chars = source.ToCharArray();
        int n = source.Length;
        int i = 0;
        while (i < n)
        {
            if (source[i] == '/' && i + 1 < n && source[i + 1] == '/')
            {
                while (i < n && source[i] != '\n') { chars[i] = ' '; i++; }
                continue;
            }
            if (source[i] == '/' && i + 1 < n && source[i + 1] == '*')
            {
                chars[i] = ' '; chars[i + 1] = ' '; i += 2;
                while (i < n)
                {
                    if (source[i] == '*' && i + 1 < n && source[i + 1] == '/')
                    {
                        chars[i] = ' '; chars[i + 1] = ' '; i += 2;
                        break;
                    }
                    if (source[i] != '\n') chars[i] = ' ';
                    i++;
                }
                continue;
            }
            if (source[i] == '"')
            {
                bool verbatim = i > 0 && source[i - 1] == '@';
                if (maskStrings) chars[i] = ' ';
                i++;
                while (i < n)
                {
                    if (verbatim)
                    {
                        if (source[i] == '"')
                        {
                            if (i + 1 < n && source[i + 1] == '"')
                            {
                                if (maskStrings) { chars[i] = ' '; chars[i + 1] = ' '; }
                                i += 2; continue;
                            }
                            if (maskStrings) chars[i] = ' ';
                            i++; break;
                        }
                    }
                    else
                    {
                        if (source[i] == '\\')
                        {
                            if (maskStrings) { chars[i] = ' '; if (i + 1 < n) chars[i + 1] = ' '; }
                            i += 2; continue;
                        }
                        if (source[i] == '"')
                        {
                            if (maskStrings) chars[i] = ' ';
                            i++; break;
                        }
                    }
                    if (maskStrings && source[i] != '\n') chars[i] = ' ';
                    i++;
                }
                continue;
            }
            if (source[i] == '\'')
            {
                if (maskStrings) chars[i] = ' ';
                i++;
                while (i < n)
                {
                    if (source[i] == '\\')
                    {
                        if (maskStrings) { chars[i] = ' '; if (i + 1 < n) chars[i + 1] = ' '; }
                        i += 2; continue;
                    }
                    if (source[i] == '\'')
                    {
                        if (maskStrings) chars[i] = ' ';
                        i++; break;
                    }
                    if (maskStrings && source[i] != '\n') chars[i] = ' ';
                    i++;
                }
                continue;
            }
            i++;
        }
        return new string(chars);
    }
}
