namespace WkAccess.Core.Exploration;

/// <summary>One explicit request from the reader thread, bound to the current controllable scene.</summary>
public sealed class StationCommands
{
    private readonly object _gate = new();
    private long? _scene;
    private object? _visit;
    private StoryRequest? _pending;

    public void Ready(long scene)
    {
        lock (_gate)
        {
            if (_scene == scene) return;
            _scene = scene;
            _visit = new object();
            _pending = null;
        }
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _scene = null;
            _visit = null;
            _pending = null;
        }
    }

    public bool ReplacingRoute
    {
        get { lock (_gate) return _pending is { Operation: not StoryOperation.Query }; }
    }

    public object? Visit { get { lock (_gate) return _visit; } }
    public bool Post(object? visit, StoryRequest request)
    {
        lock (_gate)
        {
            if (visit == null || visit != _visit || _pending != null) return false;
            _pending = request;
            return true;
        }
    }

    public StoryRequest? Take(long scene)
    {
        lock (_gate)
        {
            var command = _pending;
            _pending = null;
            return _scene == scene ? command : null;
        }
    }
}
