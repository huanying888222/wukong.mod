using UnrealEngine.Engine;
using WkAccess.TeleportCheck;

namespace WkAccess.A11y.UE;

public static class WkUtils
{
    public static APawn? GetControlledPawn() => TestState.Pawn;

    public static AController? GetPlayerController() => new AController();
}
