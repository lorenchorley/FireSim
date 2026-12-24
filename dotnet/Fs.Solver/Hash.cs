// src/sim/testing/hash.ts: the app's snapshotHash (FNV-1a over the bytes of every typed array and the text of the rest,
// keys sorted). One difference, decided by card T4.1: a NaN in a typed array is hashed as the canonical NaN
// (float32 0x7FC00000, float64 0x7FF8000000000000); -0 keeps its sign.
using System.Collections;
using System.Runtime.CompilerServices;
using System.Text;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;

namespace Fs.Solver;

public static class Hash
{
    public const uint Seed = 0x811c9dc5;

    public static readonly string[] DefaultSkip = ["stats.msPerSimMinute"];

    public static uint Fnv(uint h, ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes) h = unchecked((h ^ b) * 16777619);
        return h;
    }

    /// <summary>
    /// Hash of a snapshot, skipping wall-clock fields and, always, <c>engine</c> (metadata of this device, not state).
    /// Takes a <see cref="SimSnapshot"/> or the decoded tree of one.
    /// </summary>
    public static uint SnapshotHash(object s, IEnumerable<string>? skip = null)
    {
        var skipped = new HashSet<string>(skip ?? DefaultSkip, StringComparer.Ordinal) { "engine" };
        return Value(Seed, s, false, skipped, "");
    }

    /// <summary>Per-part hashes (to see which part diverged).</summary>
    public static OrderedDictionary<string, uint> SnapshotPartHashes(SimSnapshot s)
    {
        var @out = new OrderedDictionary<string, uint>();
        var skip = new HashSet<string>(DefaultSkip, StringComparer.Ordinal);
        foreach (var (k, v, plain) in Entries(s))
            if (k != "engine") @out[k] = Value(Seed, v, plain, skip, k);
        if (s.Layers != null)
            foreach (var (k, v) in s.Layers) @out[$"layers.{k}"] = Value(Seed, v, false, skip, k);
        foreach (var (k, v, plain) in Entries(s.Fire)) @out[$"fire.{k}"] = Value(Seed, v, plain, skip, k);
        return @out;
    }

    private static uint Text(uint h, string path, string value) => Fnv(h, Encoding.UTF8.GetBytes($"{path}={value};"));

    private static uint Number(uint h, string path, double v) => Text(h, path, v == 0 && double.IsNegative(v) ? "-0" : JsText.Number(v));

    private static uint Value(uint h, object? v, bool plain, HashSet<string> skip, string path)
    {
        switch (v)
        {
            case null: return Text(h, path, "null");
            case bool b: return Text(h, path, b ? "true" : "false");
            case string s: return Text(h, path, JsText.Quote(s));
            case Enum e: return WireEnum.NameOf(e) is { } name ? Text(h, path, JsText.Quote(name)) : Text(h, path, e.ToString("d"));
            case double d: return Number(h, path, d);
            case float f: return Number(h, path, f);
            case int i: return Number(h, path, i);
            case uint u: return Number(h, path, u);
            case long l: return Number(h, path, l);
            case SimOptionValue o: return o.Flag is bool flag ? Text(h, path, flag ? "true" : "false") : Number(h, path, o.Number);
            case float[] f: return Floats(h, f);
            case double[] d when !plain: return Doubles(h, d);
            case ClampedBytes c: return Fnv(h, c.Data);
            case Array a when !plain && a.GetType().GetElementType() is { IsPrimitive: true, IsEnum: false }:
                var bytes = new byte[Buffer.ByteLength(a)];
                Buffer.BlockCopy(a, 0, bytes, 0, bytes.Length);
                return Fnv(h, bytes);
            case IDictionary: break; // an ordered dictionary is also a list: its keys are what counts
            case IList list:
                for (int i = 0; i < list.Count; i++) h = Value(h, list[i], false, skip, $"{path}[{i}]");
                return h;
            case ITuple tuple:
                for (int i = 0; i < tuple.Length; i++) h = Value(h, tuple[i], false, skip, $"{path}[{i}]");
                return h;
        }
        var entries = Entries(v);
        entries.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        foreach (var (key, value, isPlain) in entries)
        {
            string p = path.Length > 0 ? $"{path}.{key}" : key;
            if (!skip.Contains(p)) h = Value(h, value, isPlain, skip, p);
        }
        return h;
    }

    private static List<(string Key, object? Value, bool Plain)> Entries(object v)
    {
        var entries = new List<(string, object?, bool)>();
        if (v is IDictionary d)
        {
            foreach (DictionaryEntry e in d)
                entries.Add((e.Key is Enum k ? WireEnum.NameOf(k) ?? k.ToString("d") : (string)e.Key, e.Value, false));
            return entries;
        }
        if (v.GetType().Assembly != typeof(Hash).Assembly) throw new ArgumentException($"Cannot hash a {v.GetType().Name}.");
        foreach (var (name, value, plain, ignored) in WireShape.Of(v.GetType()).Fields(v))
            if (!ignored) entries.Add((name, value, plain));
        return entries;
    }

    private static uint Floats(uint h, float[] a)
    {
        Span<byte> b = stackalloc byte[4];
        foreach (float x in a)
        {
            BitConverter.TryWriteBytes(b, float.IsNaN(x) ? 0x7fc00000u : BitConverter.SingleToUInt32Bits(x));
            h = Fnv(h, b);
        }
        return h;
    }

    private static uint Doubles(uint h, double[] a)
    {
        Span<byte> b = stackalloc byte[8];
        foreach (double x in a)
        {
            BitConverter.TryWriteBytes(b, double.IsNaN(x) ? 0x7ff8000000000000UL : BitConverter.DoubleToUInt64Bits(x));
            h = Fnv(h, b);
        }
        return h;
    }
}
