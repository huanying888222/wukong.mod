namespace WkAccess.A11yMod;

/// <summary>Signal once when the current cast enters reach of the current native lock point.</summary>
public sealed class AttackRangeCue
{
    private int _skill;
    private string? _socket;

    public bool Entered(string socket, PartRange range, double distance, double height)
    {
        if (range.Check(distance, height) != PartReach.Inside)
        {
            Clear();
            return false;
        }
        if (_skill == range.Skill && _socket == socket) return false;
        (_skill, _socket) = (range.Skill, socket);
        return true;
    }

    public void Clear()
    {
        _skill = 0;
        _socket = null;
    }
}
