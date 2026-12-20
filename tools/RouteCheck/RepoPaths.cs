using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace RouteCheck;

internal static class RepoPaths
{
    public static string FindRepoRoot()
    {
        var candidates = new[]
        {
            AppContext.BaseDirectory,
            Directory.GetCurrentDirectory(),
            AppDomain.CurrentDomain.BaseDirectory,
        };
        foreach (var start in candidates)
        {
            if (string.IsNullOrEmpty(start)) continue;
            var dir = new DirectoryInfo(start);
            for (int depth = 0; dir != null && depth < 12; depth++, dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "csharp", "WkAccess", "bundled-paths.json"))
                    && File.Exists(Path.Combine(dir.FullName, "csharp", "WkAccess", "BM", "Navigation", "RouteFollower.cs")))
                    return dir.FullName;
            }
        }
        throw new ToolException("找不到仓库根目录（需要存在 csharp\\WkAccess\\bundled-paths.json 与 RouteFollower.cs）。请在仓库内运行，或用 --data 指定数据文件。");
    }

    public static string DefaultDataFile(string repoRoot)
        => Path.Combine(repoRoot, "csharp", "WkAccess", "bundled-paths.json");

    public static string DefaultKnownIssuesFile(string repoRoot)
        => Path.Combine(repoRoot, "tools", "RouteCheck", "known-issues.json");

    public static string DefaultReportFile(string repoRoot)
        => Path.Combine(repoRoot, "tools", "RouteCheck", "reports", "路线检查报告.txt");

    public static string RelativeToRepo(string repoRoot, string path)
    {
        try
        {
            var rel = Path.GetRelativePath(repoRoot, path);
            return rel.StartsWith("..", StringComparison.Ordinal) ? path : rel;
        }
        catch
        {
            return path;
        }
    }

    public static string Sha256(string path)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        using var fs = File.OpenRead(path);
        var hash = sha.ComputeHash(fs);
        var sb = new StringBuilder(hash.Length * 2);
        foreach (var b in hash) sb.Append(b.ToString("x2"));
        return sb.ToString();
    }

    public static string Git(string repoRoot, string arguments)
    {
        try
        {
            var psi = new ProcessStartInfo("git", arguments)
            {
                WorkingDirectory = repoRoot,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            using var p = Process.Start(psi);
            if (p == null) return "";
            string output = p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit(5000);
            return output.Trim();
        }
        catch
        {
            return "";
        }
    }

    // ── 输出路径保护 ─────────────────────────────────────────────────────

    static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>解析已存在路径上的符号链接/目录联接，并把父目录的别名也展开；不存在的尾部原样追加。</summary>
    public static string ResolveExistingLinks(string path)
    {
        string full = Path.GetFullPath(path);
        return ResolveExistingLinksCore(full, 0);
    }

    static string ResolveExistingLinksCore(string full, int depth)
    {
        if (depth > 16) return full;
        try
        {
            // 先解析父目录链，再解析叶子本身：不能因为叶子文件已存在就跳过父目录的符号链接/目录联接。
            string? parent = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(parent) && !string.Equals(parent, full, PathComparison))
            {
                string resolvedParent = ResolveExistingLinksCore(parent, depth + 1);
                string leafName = Path.GetFileName(full);
                full = leafName.Length > 0 ? Path.Combine(resolvedParent, leafName) : resolvedParent;
            }

            if (File.Exists(full))
            {
                var fi = new FileInfo(full);
                var target = fi.ResolveLinkTarget(true);
                if (target != null)
                    return ResolveExistingLinksCore(Path.GetFullPath(target.FullName), depth + 1);
                return full;
            }
            if (Directory.Exists(full))
            {
                var di = new DirectoryInfo(full);
                var target = di.ResolveLinkTarget(true);
                if (target != null)
                    return ResolveExistingLinksCore(Path.GetFullPath(target.FullName), depth + 1);
                return full;
            }
        }
        catch
        {
            // 链接无法解析时退回字面全路径；后续比较仍会覆盖大小写、相对路径与目录跳转。
        }
        return full;
    }

    public static string CanonicalPath(string path) => ResolveExistingLinks(path);

    public static bool PathEquals(string a, string b)
    {
        return string.Equals(CanonicalPath(a), CanonicalPath(b), PathComparison);
    }

    /// <summary>判断路径是否等于某个目录或在某个目录之下（包含目录本身）。</summary>
    public static bool IsInsideOrEqual(string path, string directory)
    {
        string p = CanonicalPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string d = CanonicalPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.Equals(p, d, PathComparison)) return true;
        string prefix = d + Path.DirectorySeparatorChar;
        return p.StartsWith(prefix, PathComparison);
    }

    /// <summary>只看字面全路径（不展开链接），用于拦住“位于受保护目录内的符号链接路径”。</summary>
    public static bool IsInsideOrEqualLiteral(string path, string directory)
    {
        string p = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string d = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.Equals(p, d, PathComparison)) return true;
        string prefix = d + Path.DirectorySeparatorChar;
        return p.StartsWith(prefix, PathComparison);
    }

    /// <summary>两个路径是否指向同一个文件，或其中一个是指向另一个的别名。
    /// 同时检查：全路径（含大小写/相对路径/..）、符号链接/目录联接、已存在文件的 hard link 身份。</summary>
    public static bool SameFileOrAlias(string a, string b)
    {
        string ca = CanonicalPath(a);
        string cb = CanonicalPath(b);
        if (string.Equals(ca, cb, PathComparison)) return true;
        if (!OperatingSystem.IsWindows()) return false;
        if (!File.Exists(ca) || !File.Exists(cb)) return false;
        if (!TryGetFileIdentity(ca, out uint volA, out ulong idxA)) return false;
        if (!TryGetFileIdentity(cb, out uint volB, out ulong idxB)) return false;
        return volA == volB && idxA == idxB;
    }

    /// <summary>返回输出路径与输入/受保护目录冲突的原因；没有冲突返回 null。</summary>
    public static string? FindOutputConflict(string repoRoot, string dataPath, string knownIssuesPath, string outputPath)
    {
        if (SameFileOrAlias(outputPath, dataPath))
            return $"输出文件与路线输入文件相同（或互为别名）：{outputPath}。为避免覆盖路线数据，拒绝写入。";
        if (SameFileOrAlias(outputPath, knownIssuesPath))
            return $"输出文件与已知问题清单相同（或互为别名）：{outputPath}。为避免覆盖已知问题清单，拒绝写入。";

        string protectedDir = Path.Combine(repoRoot, "csharp", "WkAccess");
        if (IsInsideOrEqual(outputPath, protectedDir)
            || IsInsideOrEqualLiteral(outputPath, protectedDir))
        {
            return $"输出路径位于正式模组源码/数据目录 csharp\\WkAccess 内（或通过链接指向该目录）：{outputPath}。禁止向该目录写入检查报告。";
        }

        // 输出文件已存在时，还要防止它是受保护目录内某个已有文件的硬链接等别名：
        // 这种硬链接可以放在仓库外，单看输出路径前缀/链接解析都发现不了。
        if (OperatingSystem.IsWindows() && File.Exists(CanonicalPath(outputPath)) && Directory.Exists(protectedDir))
        {
            if (TryGetFileIdentity(CanonicalPath(outputPath), out uint outVol, out ulong outIdx))
            {
                try
                {
                    foreach (var protectedFile in Directory.EnumerateFiles(protectedDir, "*", SearchOption.AllDirectories))
                    {
                        if (!TryGetFileIdentity(protectedFile, out uint protVol, out ulong protIdx)) continue;
                        if (outVol == protVol && outIdx == protIdx)
                        {
                            return $"输出文件与正式模组源码/数据目录内已有文件是同一文件（硬链接等别名）：{outputPath}（受保护文件 {protectedFile}）。禁止覆盖。";
                        }
                    }
                }
                catch
                {
                    // 枚举失败时不影响前面已完成的目录/链接保护；真实 csharp\WkAccess 可读，失败会记录为工具异常。
                }
            }
        }
        return null;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BY_HANDLE_FILE_INFORMATION
    {
        public uint dwFileAttributes;
        public FILETIME ftCreationTime;
        public FILETIME ftLastAccessTime;
        public FILETIME ftLastWriteTime;
        public uint dwVolumeSerialNumber;
        public uint nFileSizeHigh;
        public uint nFileSizeLow;
        public uint nNumberOfLinks;
        public uint nFileIndexHigh;
        public uint nFileIndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes,
        uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle hFile, out BY_HANDLE_FILE_INFORMATION info);

    static bool TryGetFileIdentity(string path, out uint volumeSerial, out ulong fileIndex)
    {
        volumeSerial = 0;
        fileIndex = 0;
        try
        {
            // 0 = 只查询元数据；FILE_SHARE_READ|WRITE|DELETE 不阻塞其他进程；OPEN_EXISTING。
            using var handle = CreateFileW(path, 0, 0x7, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
            if (handle.IsInvalid) return false;
            if (!GetFileInformationByHandle(handle, out var info)) return false;
            volumeSerial = info.dwVolumeSerialNumber;
            fileIndex = ((ulong)info.nFileIndexHigh << 32) | info.nFileIndexLow;
            return true;
        }
        catch
        {
            return false;
        }
    }
}
