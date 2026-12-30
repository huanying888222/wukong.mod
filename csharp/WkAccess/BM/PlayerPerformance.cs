namespace WkAccess.BM;

// BPS_PlayerPerformSystem owns this component on PlayerState. Reading the
// controller's own ECS chunk returns null even when normal input is allowed.
internal static class PlayerPerformance
{
    internal static bool? Read(APlayerController controller)
    {
        if (controller.IsDestroyed || controller.PlayerState is not { IsDestroyed: false }) return null;
        return BGU_DataUtil.GetPlayerStateReadonlyData<IBPC_PlayerPerformData, BPC_PlayerPerformData>(controller)
            ?.IsInPerformState();
    }
}
