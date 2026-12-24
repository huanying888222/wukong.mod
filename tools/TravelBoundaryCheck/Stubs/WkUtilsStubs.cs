using WkAccess.TravelBoundaryCheck;

namespace WkAccess.A11y.UE;

public static class WkUtils
{
    public static APawn? GetControlledPawn() => NavTestState.Pawn;
    public static UWorld? GetWorld() => NavTestState.World;
    public static AController? GetPlayerController() => NavTestState.Controller;
}
