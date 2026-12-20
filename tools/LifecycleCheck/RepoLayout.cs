using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace WkAccess.LifecycleCheck;

public sealed class RepoLayout
{
    public string RepoRoot { get; set; } = "";
    public string ToolDir { get; set; } = "";
    public string ReportsDir { get; set; } = "";
    public string KnownIssuesPath { get; set; } = "";
    public string DefaultReportPath => Path.Combine(ReportsDir, "生命周期检查报告.txt");
    public string DefaultEventsDir => Path.Combine(ReportsDir, "events");

    public static RepoLayout? Resolve()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 12 && dir != null; i++, dir = dir.Parent)
        {
            string projectFile = Path.Combine(dir.FullName, "tools", "LifecycleCheck", "LifecycleCheck.csproj");
            if (!File.Exists(projectFile)) continue;
            string toolDir = Path.Combine(dir.FullName, "tools", "LifecycleCheck");
            return new RepoLayout
            {
                RepoRoot = dir.FullName,
                ToolDir = toolDir,
                ReportsDir = Path.Combine(toolDir, "reports"),
                KnownIssuesPath = Path.Combine(toolDir, "known-issues.json"),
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

    public static FileStream CreateOutput(string path)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        // 只替换本目录中的文件名，避免原地截断另有硬链接的文件。
        File.Delete(path);
        return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FileInfoByHandle
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfoByHandle info);
}

public sealed class SourceFileState
{
    public string RelativePath { get; set; } = "";
    public string FullPath { get; set; } = "";
    public string ExpectedSha256 { get; set; } = "";
    public string ActualSha256 { get; set; } = "";
    public bool Exists { get; set; }
    public bool Matches => Exists
        && !string.IsNullOrEmpty(ExpectedSha256)
        && string.Equals(ActualSha256, ExpectedSha256, StringComparison.OrdinalIgnoreCase);
}

public static class SourceGuard
{
    public static IReadOnlyList<SourceFileState> ReadStates(RepoLayout layout)
    {
        return new[]
        {
            State(layout, LifecycleSourceInfo.ModMainPath, LifecycleSourceInfo.ModMainSha256),
            State(layout, LifecycleSourceInfo.GameFrameTickPath, LifecycleSourceInfo.GameFrameTickSha256),
            State(layout, LifecycleSourceInfo.BuildInfoPath, LifecycleSourceInfo.BuildInfoSha256),
            State(layout, LifecycleSourceInfo.PatchPath, LifecycleSourceInfo.PatchSha256),
        };
    }

    static SourceFileState State(RepoLayout layout, string relative, string expected)
    {
        string full = Path.Combine(layout.RepoRoot, relative);
        string actual = "";
        bool exists = File.Exists(full);
        if (exists)
        {
            try { actual = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(full))); }
            catch { actual = ""; }
        }
        return new SourceFileState
        {
            RelativePath = relative,
            FullPath = full,
            ExpectedSha256 = expected,
            ActualSha256 = actual,
            Exists = exists,
        };
    }

    public static bool Validate(RepoLayout layout, out string error, out IReadOnlyList<SourceFileState> states)
    {
        states = ReadStates(layout);
        var problems = new List<string>();
        foreach (var state in states)
        {
            if (!state.Exists)
            {
                problems.Add($"找不到构建时参与提取/编译的正式源码：{state.FullPath}");
            }
            else if (string.IsNullOrEmpty(state.ExpectedSha256)
                     || !string.Equals(state.ActualSha256, state.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"当前 {state.RelativePath} 的 SHA256 为 {(string.IsNullOrEmpty(state.ActualSha256) ? "<读取失败>" : state.ActualSha256)}，"
                             + $"与构建时记录的 {state.ExpectedSha256} 不一致，拒绝运行可能过期的程序；请先重新构建。");
            }
        }
        error = string.Join(Environment.NewLine, problems);
        return problems.Count == 0;
    }
}
