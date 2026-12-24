// Tiny observable store and nothing else. From src/ui/store.ts.
namespace Fs.App;

/// <summary>State is a record: change it with "with". A subscriber with keys is called only when one of them changed.</summary>
public sealed class Store<T>(T initial)
    where T : class
{
    private readonly List<(Action<T, T> Fn, Func<T, object?>[] Keys)> _subs = [];
    private T _state = initial;

    public T Get() => _state;

    public void Set(Func<T, T> patch)
    {
        var prev = _state;
        var next = patch(prev);
        if (Equals(prev, next)) return;
        _state = next;
        foreach (var (fn, keys) in _subs.ToArray())
        {
            if (keys.Length == 0 || keys.Any(k => !Equals(k(prev), k(next)))) fn(next, prev);
        }
    }

    /// <summary>Returns the unsubscribe action.</summary>
    public Action Subscribe(Action<T, T> fn, params Func<T, object?>[] keys)
    {
        var entry = (fn, keys);
        _subs.Add(entry);
        return () => _subs.Remove(entry);
    }
}
