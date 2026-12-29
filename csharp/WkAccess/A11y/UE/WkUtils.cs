namespace WkAccess.A11y.UE;

public static class WkUtils
{
    public static UWorld? GetWorld()
    {
        var uobjectRef = GCHelper.FindRef(FGlobals.GWorld);
        return uobjectRef?.Managed as UWorld;
    }

    public static APawn? GetControlledPawn()
    {
        if (!BM.GameState.IsInGame) return null;
        var world = GetWorld();
        if (world == null) return null;
        var controller = UGSE_EngineFuncLib.GetFirstLocalPlayerController(world);
        return controller?.GetControlledPawn();
    }

    /// <summary>本地玩家控制器（2026-09-19 加）：用于 SetControlRotation 把镜头/角色转向目标。
    /// 与 GetControlledPawn 同源同判空口径。</summary>
    public static AController? GetPlayerController()
    {
        if (!BM.GameState.IsInGame) return null;
        var world = GetWorld();
        if (world == null) return null;
        return UGSE_EngineFuncLib.GetFirstLocalPlayerController(world);
    }

    /// <summary>安全获取 UObject 的 UE4 运行时类名，获取不到时回退到 C# 类型名。</summary>
    public static string GetClassName(UObject obj)
    {
        try
        {
            var unrealName = obj.GetClass()?.GetName();
            if (!string.IsNullOrEmpty(unrealName)) return unrealName!;
        }
        catch { }
        return obj.GetType().Name;
    }
}
