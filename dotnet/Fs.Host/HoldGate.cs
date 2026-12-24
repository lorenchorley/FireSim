// Keeps the engine's next chunk back while the link to the client is behind. Port of desktop/holdGate.ts.
namespace Fs.Host;

/// <summary>Used from one thread only (the session's).</summary>
public sealed class HoldGate(Action wake)
{
    private readonly Queue<Action> _pending = new();

    public bool IsHeld { get; private set; }

    public int Waiting => _pending.Count;

    public void Schedule(Action fn)
    {
        _pending.Enqueue(fn);
        if (!IsHeld) wake();
    }

    public void OnWake()
    {
        if (IsHeld) return;
        if (_pending.TryDequeue(out var fn)) fn();
    }

    public void Hold(bool on)
    {
        IsHeld = on;
        if (!on)
            for (var i = 0; i < _pending.Count; i++) wake();
    }
}
