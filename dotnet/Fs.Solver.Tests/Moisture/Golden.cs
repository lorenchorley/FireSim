// Reads the goldens made by make-goldens.mjs and compares a C# result with a TypeScript one, bit for bit.
using System.Collections;
using System.Globalization;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.Moisture;

using Tree = System.Collections.Generic.OrderedDictionary<string, object?>;

internal static class Golden
{
    public static Tree Load(string name) =>
        (Tree)Codec.DecodeValue(Samples.Bytes(Path.Combine(Samples.DotnetRoot, "Fs.Solver.Tests", "Moisture", "goldens", name)))!;

    /// <summary>The tree the codec would send for a solver object.</summary>
    public static object? AsTree(object? value) => Codec.DecodeValue(Codec.EncodeValue(value));

    public static Tree Map(object? node) => (Tree)node!;

    public static List<object?> List(object? node) => (List<object?>)node!;

    public static double Number(object? node) => Convert.ToDouble(node, CultureInfo.InvariantCulture);

    public static T Bind<T>(object? node) => Codec.Bind<T>(node);

    public static bool Same(double a, double b) => (double.IsNaN(a) && double.IsNaN(b)) || BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);

    /// <summary>Null when equal, else the path and the two values of the first difference. An absent key equals null.</summary>
    public static string? Diff(object? ts, object? cs, string path = "$")
    {
        if (ts is null || cs is null) return ts is null && cs is null ? null : $"{path}: TypeScript {Show(ts)}, C# {Show(cs)}";
        if (ts is Tree a)
        {
            if (cs is not Tree b) return $"{path}: not an object in C#";
            foreach (string key in a.Keys.Union(b.Keys))
            {
                string? d = Diff(a.GetValueOrDefault(key), b.GetValueOrDefault(key), path + "." + key);
                if (d != null) return d;
            }
            return null;
        }
        if (ts is double x) return cs is double y && Same(x, y) ? null : $"{path}: TypeScript {Show(ts)}, C# {Show(cs)}";
        if (ts is string || ts is bool) return ts.Equals(cs) ? null : $"{path}: TypeScript {Show(ts)}, C# {Show(cs)}";
        if (ts is float[] f) return cs is float[] g ? Arrays(f, g, path, (p, q) => BitConverter.SingleToInt32Bits(p) == BitConverter.SingleToInt32Bits(q) || (float.IsNaN(p) && float.IsNaN(q))) : $"{path}: not a float32 array in C#";
        if (ts is double[] h) return cs is double[] i ? Arrays(h, i, path, Same) : $"{path}: not a float64 array in C#";
        if (ts is IList l)
        {
            if (cs is not IList m || m.Count != l.Count) return $"{path}: {l.Count} elements in TypeScript, C# {Show(cs)}";
            for (int k = 0; k < l.Count; k++)
            {
                string? d = Diff(l[k], m[k], $"{path}[{k}]");
                if (d != null) return d;
            }
            return null;
        }
        return $"{path}: unknown kind {ts.GetType().Name}";
    }

    private static string? Arrays<T>(T[] ts, T[] cs, string path, Func<T, T, bool> same)
    {
        if (ts.Length != cs.Length) return $"{path}: length {ts.Length} in TypeScript, {cs.Length} in C#";
        int first = -1, count = 0;
        for (int k = 0; k < ts.Length; k++)
        {
            if (same(ts[k], cs[k])) continue;
            if (first < 0) first = k;
            count++;
        }
        return first < 0 ? null : $"{path}: {count} of {ts.Length} differ, first at [{first}]: TypeScript {Show(ts[first])}, C# {Show(cs[first])}";
    }

    private static string Show(object? v) => v switch
    {
        null => "null",
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        float f => f.ToString("R", CultureInfo.InvariantCulture),
        ICollection c => $"{c.Count} elements",
        _ => Convert.ToString(v, CultureInfo.InvariantCulture)!,
    };
}
