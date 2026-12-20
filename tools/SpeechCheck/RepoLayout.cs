using System.Security.Cryptography;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WkAccess.A11y;

public sealed class RepoLayout
{
    public string RepoRoot { get; set; } = "";
    public string ToolDir { get; set; } = "";
    public string ReportsDir { get; set; } = "";
    public string KnownIssuesPath { get; set; } = "";
    public string SourcePath => Path.Combine(RepoRoot, SourceInfo.PassiveSpeechPath);

    /// <summary>从可执行文件位置向上查找 tools\SpeechCheck\SpeechCheck.csproj，确定当前仓库根。</summary>
    public static RepoLayout? Resolve()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 12 && dir != null; i++, dir = dir.Parent)
        {
            string projectFile = Path.Combine(dir.FullName, "tools", "SpeechCheck", "SpeechCheck.csproj");
            if (!File.Exists(projectFile)) continue;

            string toolDir = Path.Combine(dir.FullName, "tools", "SpeechCheck");
            string toolKnown = Path.Combine(toolDir, "known-issues.json");
            return new RepoLayout
            {
                RepoRoot = dir.FullName,
                ToolDir = toolDir,
                ReportsDir = Path.Combine(toolDir, "reports"),
                KnownIssuesPath = toolKnown,
            };
        }
        return null;
    }

    public static bool IsUnderReports(string fullPath, RepoLayout layout)
    {
        string reports = Path.GetFullPath(layout.ReportsDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(fullPath);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!full.StartsWith(reports, comparison)) return false;

        // 逐级拒绝目录联接、符号链接和流路径。只检查字符串前缀挡不住目录联接。
        var current = layout.ToolDir;
        foreach (string part in Path.GetRelativePath(current, full).Split(Path.DirectorySeparatorChar))
        {
            if (part is "" or ".." || part.Contains(':') || part.EndsWith(' ') || part.EndsWith('.'))
                return false;
            current = Path.Combine(current, part);
            FileAttributes attributes;
            try { attributes = File.GetAttributes(current); }
            catch (FileNotFoundException) { continue; }
            catch (DirectoryNotFoundException) { continue; }
            if ((attributes & FileAttributes.ReparsePoint) != 0) return false;
            if (OperatingSystem.IsWindows() && (attributes & FileAttributes.Directory) == 0)
            {
                using var handle = File.OpenHandle(current, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (!GetFileInformationByHandle(handle, out var info) || info.Links != 1) return false;
            }
        }
        return true;
    }

    // Windows BY_HANDLE_FILE_INFORMATION。硬链接不是 ReparsePoint，需要核对链接数。
    [StructLayout(LayoutKind.Sequential)]
    struct FileInfoByHandle
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfoByHandle info);

    public static FileStream CreateOutput(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // 只替换本目录中的文件名，避免原地截断另有硬链接的文件。
        File.Delete(path);
        return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
    }
}

public static class SourceGuard
{
    public static bool Validate(RepoLayout layout, out string error, out string actualHash, out string fullPath)
    {
        fullPath = layout.SourcePath;
        actualHash = "";
        error = "";
        if (!File.Exists(fullPath))
        {
            error = $"找不到链接编译的正式源码：{fullPath}";
            return false;
        }
        actualHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fullPath)));
        if (string.IsNullOrEmpty(SourceInfo.PassiveSpeechSha256)
            || !string.Equals(actualHash, SourceInfo.PassiveSpeechSha256, StringComparison.OrdinalIgnoreCase))
        {
            error = $"当前 PassiveSpeech.cs 的 SHA256 为 {actualHash}，与编译时记录的 {SourceInfo.PassiveSpeechSha256} 不一致；"
                    + "拒绝运行可能过期的程序，请先重新构建。";
            return false;
        }
        return true;
    }
}
