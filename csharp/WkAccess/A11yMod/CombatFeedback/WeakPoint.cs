namespace WkAccess.A11yMod;

// Socket is reserved for the game's own selectable camera sockets. A marker is never a new lock.
internal sealed class WeakPoint
{
    public readonly string Key, Name;
    public FVector Location;
    public readonly int? Percent;
    public readonly int Priority;
    public readonly BGUCharacterCS Owner;
    public readonly string? Socket;
    public readonly bool RequiresRepositioning;

    public WeakPoint(string key, string name, FVector location, int? percent, int priority,
        BGUCharacterCS owner, string? socket = null, bool requiresRepositioning = false) =>
        (Key, Name, Location, Percent, Priority, Owner, Socket, RequiresRepositioning) =
        (key, name, location, percent, priority, owner, socket, requiresRepositioning);
}
