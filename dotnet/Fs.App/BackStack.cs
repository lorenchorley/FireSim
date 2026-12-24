// The Back button (Android Back, browser Back, Escape) closes the top-most thing first. From src/ui/backStack.ts.
// One guard entry is kept on the browser history while anything can be closed.
namespace Fs.App;

public interface IBackHistory
{
    void PushState();
    void Back();
}

/// <summary>Back: one step inside the layer (true when it did something). Close: close the whole layer.</summary>
public sealed record BackLayer(string Id, Action Close, Func<bool>? Back = null);

/// <summary>What is under the layers: the current screen.</summary>
public sealed record BackBase(Func<bool> Back, Func<bool> Closable);

public sealed class BackStack(IBackHistory history)
{
    private readonly List<BackLayer> _layers = [];
    private bool _guarded;
    private int _ignore;
    private BackBase _base = new(() => false, () => false);

    public void SetBase(BackBase value)
    {
        _base = value;
        Sync();
    }

    public IReadOnlyList<string> Ids() => _layers.Select(l => l.Id).ToList();

    public int Depth => _layers.Count;

    /// <summary>Register a layer on top. Call the result when the layer closes by itself. Idempotent.</summary>
    public Action Push(BackLayer layer)
    {
        _layers.Add(layer);
        Sync();
        return () =>
        {
            var i = IndexOf(layer);
            if (i < 0) return;
            _layers.RemoveAt(i);
            Sync();
        };
    }

    private int IndexOf(BackLayer layer) => _layers.FindLastIndex(l => ReferenceEquals(l, layer));

    public void OnPopState()
    {
        if (_ignore > 0)
        {
            _ignore--;
            return;
        }

        _guarded = false;
        Back();
        Sync();
    }

    /// <summary>One step back. True when something was closed or handled.</summary>
    public bool Back()
    {
        if (_layers.Count > 0)
        {
            var top = _layers[^1];
            var inner = false;
            try
            {
                inner = top.Back?.Invoke() ?? false;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
            }

            if (!inner)
            {
                var i = IndexOf(top);
                if (i >= 0) _layers.RemoveAt(i);
                top.Close();
            }

            Sync();
            return true;
        }

        var handled = _base.Back();
        Sync();
        return handled;
    }

    /// <summary>Keep exactly one guard entry while something can be closed, none otherwise.</summary>
    public void Sync()
    {
        var want = _layers.Count > 0 || _base.Closable();
        if (want && !_guarded)
        {
            _guarded = true;
            history.PushState();
        }
        else if (!want && _guarded)
        {
            _guarded = false;
            _ignore++;
            history.Back();
        }
    }
}
