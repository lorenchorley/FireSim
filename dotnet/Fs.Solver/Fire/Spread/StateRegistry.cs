// src/fire/spread/stateRegistry.ts: the registry of the per-cell arrays, for checkpoints.
namespace Fs.Solver.Fire.Spread;

public sealed class PackedState
{
    public required int[] Touched { get; set; }
    /// <summary>Name to typed array (float[], double[], int[], byte[] or ushort[]), in registration order.</summary>
    public required OrderedDictionary<string, Array> Arrays { get; set; }
}

public sealed class StateRegistry
{
    abstract class Entry(string name)
    {
        public readonly string Name = name;
        public abstract Array Pack(int[] idx);
        public abstract void Unpack(Array src, int[] idx);
    }

    sealed class Entry<T>(string name, T[] arr, T def, bool full) : Entry(name) where T : unmanaged
    {
        public override Array Pack(int[] idx)
        {
            if (full) return (T[])arr.Clone();
            var @out = new T[idx.Length];
            for (int a = 0; a < idx.Length; a++) @out[a] = arr[idx[a]];
            return @out;
        }

        public override void Unpack(Array src, int[] idx)
        {
            var s = (T[])src;
            if (full)
            {
                s.CopyTo(arr, 0);
                return;
            }
            Array.Fill(arr, def);
            for (int a = 0; a < idx.Length; a++) arr[idx[a]] = s[a];
        }
    }

    readonly List<Entry> _entries = [];

    /// <summary>A per-cell array stored at touched cells only, reset to <paramref name="def"/> elsewhere.</summary>
    public T[] Touched<T>(string name, T[] arr, T def) where T : unmanaged
    {
        _entries.Add(new Entry<T>(name, arr, def, false));
        return arr;
    }

    /// <summary>A per-cell array copied in full.</summary>
    public T[] Full<T>(string name, T[] arr) where T : unmanaged
    {
        _entries.Add(new Entry<T>(name, arr, default, true));
        return arr;
    }

    public PackedState Pack(byte[] touchedFlags)
    {
        int count = 0;
        for (int k = 0; k < touchedFlags.Length; k++) if (touchedFlags[k] != 0) count++;
        var idx = new int[count];
        count = 0;
        for (int k = 0; k < touchedFlags.Length; k++) if (touchedFlags[k] != 0) idx[count++] = k;
        var arrays = new OrderedDictionary<string, Array>(StringComparer.Ordinal);
        foreach (Entry e in _entries) arrays[e.Name] = e.Pack(idx);
        return new PackedState { Touched = idx, Arrays = arrays };
    }

    public void Unpack(PackedState s, byte[] touchedFlags)
    {
        Array.Clear(touchedFlags);
        int[] idx = s.Touched;
        for (int a = 0; a < idx.Length; a++) touchedFlags[idx[a]] = 1;
        foreach (Entry e in _entries)
        {
            if (!s.Arrays.TryGetValue(e.Name, out Array? src)) throw new InvalidOperationException($"fire checkpoint: missing array {e.Name}");
            e.Unpack(src, idx);
        }
    }
}
