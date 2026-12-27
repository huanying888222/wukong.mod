using WkAccess.A11y;

namespace WkAccess.BM;

/// <summary>只读取模组自身的构建信息。</summary>
internal static class DebugCommands
{
    public static void PrintModBuildInfo()
    {
        var asm = typeof(BuildInfo).Assembly;
        var meta = asm.GetCustomAttributes(false)
                      .OfType<System.Reflection.AssemblyMetadataAttribute>()
                      .ToDictionary(a => a.Key, a => a.Value);

        A11yLog.Debug($"[[Mod Build Info]]");
        A11yLog.Debug($"    Version : {ModVersion}");
        var hash = meta.TryGetValue("GitHash", out var h) ? h : "unknown";
        var dirty = meta.TryGetValue("IsDirty", out var d) && d == "true";
        A11yLog.Debug($"    GitHash : {hash}{(dirty ? "+dev" : "")}");
        A11yLog.Debug($"    Built   : {(meta.TryGetValue("BuildTime", out var t) ? t : "unknown")}");
        A11yLog.Debug($"    DLL     : {typeof(BuildInfo).Assembly.GetName().Name}.dll");
    }
}
