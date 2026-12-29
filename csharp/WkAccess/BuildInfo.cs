namespace WkAccess;

internal static class BuildInfo
{
    internal const string ModName = "WkAccess";
    internal const string ModDevName = "Game-A11y";

    /// <summary>发布版本号（唯一真值）。AssemblyFileVersion / AssemblyVersion（Properties\AssemblyInfo.cs）、
    /// ModMain.Version 与 Init 启动日志都取它；发版前必须与 tools\package-stable.ps1 / package-dev.ps1 的 -Version 一致。
    /// v1.0.0 起正式版使用语义号，不再用日期号。完整变更历史、实机依据、撤回原因和待验事项见
    /// csharp\docs\版本变更记录.md；现行算法阈值与兼容原因留在各自类的注释中，不要搬回这里。</summary>
    internal const string ModVersion = "1.9.23";
    internal const string ModCopyright = "Copyright (c) 2025-2026 inkydragon @ Github";
    internal const string ModDescription = "A CSharp accessbility mod for BlackMyth: Wukong.";
}
