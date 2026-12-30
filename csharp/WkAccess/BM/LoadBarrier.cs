namespace WkAccess.BM;

// The FSM, the loading widget and the pause event do not finish together.
// Only the game thread writes the barrier. Input and speech may read Locked.
internal sealed class LoadBarrier
{
    private volatile bool _locked;
    private object? _world, _player;
    private bool _screen, _paused;
    internal bool Locked => _locked;
    internal bool WaitingForScreen => _screen || _paused;
    internal int Generation { get; private set; }

    internal bool Begin()
    {
        bool first = !_locked;
        _locked = true;
        ++Generation;
        ForgetPlayer();
        return first;
    }

    internal void Screen(bool open) => _screen = open;
    internal void Pause(bool paused) => _paused = paused;
    internal void ForgetPlayer() => _world = _player = null;
    internal void Reset()
    {
        ++Generation;
        ForgetPlayer();
        _screen = _paused = _locked = false;
    }

    internal bool Accept(int generation, bool initialized, bool title, object? world, object? player)
    {
        if (!_locked || Generation != generation) return false;
        if (!initialized || WaitingForScreen || !title && (world == null || player == null))
        {
            ForgetPlayer();
            return false;
        }
        // Require the same local player and world on two engine frames. Never
        // retain a character reference once the handover has finished.
        if (!title && (!ReferenceEquals(world,_world) || !ReferenceEquals(player,_player)))
        {
            _world = world;
            _player = player;
            return false;
        }
        ForgetPlayer();
        _locked = false;
        return true;
    }
}
