// Exact comparison of a C# value with a recorded one (a decoded tree or a descriptor): the first difference, with its path.
using System.Collections;
using System.Runtime.CompilerServices;
using System.Text;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;

namespace Fs.Solver.Tests.Probes;

public sealed class ExactOptions
{
    /// <summary>Field names ("msPerSimMinute") or full paths ("args[0].particles.x") not to compare.</summary>
    public HashSet<string> Ignore { get; init; } = new(StringComparer.Ordinal);

    /// <summary>Allow C# fields that the recorded object does not have.</summary>
    public bool AllowExtra { get; init; }

    /// <summary>The recording, to say which element differs when a descriptor has a blob.</summary>
    public ProbeSet? Blobs { get; init; }
}

public static class Exact
{
    /// <summary>Fails the test with the first difference.</summary>
    public static void Same(object? expected, object? actual, string what, ExactOptions? options = null)
    {
        if (Diff(expected, actual, options) is { } d) Assert.Fail($"{what}: {d}");
    }

    /// <summary>
    /// Null when equal, else "path: expected …, actual …" for the first difference. Numbers and array elements are
    /// compared bit for bit, except that any NaN equals any NaN (JavaScript cannot tell them apart). -0 is not 0.
    /// </summary>
    public static string? Diff(object? expected, object? actual, ExactOptions? options = null) =>
        Compare(View(expected), View(actual), "", options ?? new ExactOptions());

    /// <summary>FNV-1a 32 of bytes, as 8 hex digits (the <c>h</c> of a descriptor).</summary>
    public static string Hash(ReadOnlySpan<byte> bytes) =>
        Fs.Solver.Hash.Fnv(Fs.Solver.Hash.Seed, bytes).ToString("x8", System.Globalization.CultureInfo.InvariantCulture);

    public static string Hash(Array typed)
    {
        var bytes = new byte[Buffer.ByteLength(typed)];
        Buffer.BlockCopy(typed, 0, bytes, 0, bytes.Length);
        return Hash(bytes);
    }

    /// <summary>A value as null, bool, double, string, a typed array, a list or a dictionary.</summary>
    private static object? View(object? v)
    {
        switch (v)
        {
            case null or bool or double or string or ClampedBytes or OrderedDictionary<string, object?> or List<object?>: return v;
            case float f: return (double)f;
            case Enum e: return WireEnum.NameOf(e) is { } name ? name : double.Parse(e.ToString("d"), System.Globalization.CultureInfo.InvariantCulture);
            case sbyte or byte or short or ushort or int or uint or long or ulong: return ((IConvertible)v).ToDouble(null);
            case SimOptionValue o: return o.Flag is bool flag ? flag : o.Number;
            case Array a when a.GetType().GetElementType() is { IsPrimitive: true, IsEnum: false }: return a;
            case IDictionary d:
                var map = new OrderedDictionary<string, object?>();
                foreach (DictionaryEntry entry in d) map[entry.Key is Enum k ? WireEnum.NameOf(k) ?? k.ToString() : (string)entry.Key] = entry.Value;
                return map;
            case IList list: return list.Cast<object?>().ToList();
            case ITuple t: return Enumerable.Range(0, t.Length).Select(i => t[i]).ToList();
        }
        if (v.GetType().Assembly != typeof(Codec).Assembly) return v;
        WireShape shape = WireShape.Of(v.GetType());
        // In the order the object is written (a decoded one keeps the TypeScript's), then the members that are not set.
        var fields = new OrderedDictionary<string, object?>();
        foreach (var (name, value, _, ignored) in shape.Fields(v))
            if (!ignored) fields[name] = value;
        foreach (WireMember m in shape.Members)
            if (!m.Ignored && !fields.ContainsKey(m.Name)) fields[m.Name] = null;
        return fields;
    }

    private static string? Compare(object? e, object? a, string path, ExactOptions o)
    {
        string At() => path.Length > 0 ? path : "(value)";
        string Differ() => $"{At()}: expected {Show(e)}, actual {Show(a)}";

        switch (e)
        {
            case null: return a == null ? null : Differ();
            case bool b: return a is bool ab && ab == b ? null : Differ();
            case string s: return a is string sa && string.Equals(s, sa, StringComparison.Ordinal) ? null : Differ();
            case double d:
                return a is double da && (BitConverter.DoubleToInt64Bits(d) == BitConverter.DoubleToInt64Bits(da) || (double.IsNaN(d) && double.IsNaN(da))) ? null : Differ();
            case ClampedBytes c: return a is ClampedBytes ac ? Elements(c.Data, ac.Data, At()) : Differ();
            case Array array: return a is Array aa && aa.GetType() == array.GetType() ? Elements(array, aa, At()) : Differ();
            case List<object?> list:
                if (a is Array typed) a = typed.Cast<object?>().ToList();
                if (a is not List<object?> al) return Differ();
                if (al.Count != list.Count) return $"{At()}: expected {list.Count} elements, actual {al.Count}";
                for (int i = 0; i < list.Count; i++)
                    if (Compare(View(list[i]), View(al[i]), $"{path}[{i}]", o) is { } diff) return diff;
                return null;
            case OrderedDictionary<string, object?> map: return Objects(map, a, path, o);
            default: return Equals(e, a) ? null : Differ();
        }
    }

    private static string? Objects(OrderedDictionary<string, object?> e, object? a, string path, ExactOptions o)
    {
        string at = path.Length > 0 ? path : "(value)";
        if (e.ContainsKey("$undef")) return a == null ? null : $"{at}: expected undefined, actual {Show(a)}";
        if (e.ContainsKey("$fn") || e.ContainsKey("$skipped") || e.ContainsKey("$deep") || e.ContainsKey("$cycle")) return null;
        if (e.TryGetValue("$map", out object? size))
            return a is ICollection c && c.Count == (double)size! ? null : $"{at}: expected {size} entries, actual {Show(a)}";
        if (e.ContainsKey("h") && e.TryGetValue("$ta", out object? kind)) return TypedDescriptor(e, (string)kind!, a, at, o);
        if (e.ContainsKey("h") && e.TryGetValue("$arr", out object? arr)) return ArrayDescriptor(e, (string)arr!, a, at);

        if (a is not OrderedDictionary<string, object?> am) return $"{at}: expected an object, actual {Show(a)}";
        foreach (var (key, value) in e)
        {
            if (key == "$class") continue;
            string child = path.Length > 0 ? path + "." + key : key;
            if (o.Ignore.Contains(key) || o.Ignore.Contains(child)) continue;
            if (!am.TryGetValue(key, out object? actual))
            {
                if (value is null || (value is OrderedDictionary<string, object?> m && (m.ContainsKey("$fn") || m.ContainsKey("$undef")))) continue;
                return $"{child}: missing in C#, expected {Show(value)}";
            }
            if (Compare(View(value), View(actual), child, o) is { } diff) return diff;
        }
        // A class instance is recorded with some of its fields only.
        if (o.AllowExtra || e.ContainsKey("$class")) return null;
        foreach (var (key, value) in am)
        {
            string child = path.Length > 0 ? path + "." + key : key;
            if (value != null && !e.ContainsKey(key) && !o.Ignore.Contains(key) && !o.Ignore.Contains(child)) return $"{child}: not recorded, actual {Show(View(value))}";
        }
        return null;
    }

    private static string? TypedDescriptor(OrderedDictionary<string, object?> e, string kind, object? a, string at, ExactOptions o)
    {
        Array? data = a is ClampedBytes c ? c.Data : a as Array;
        string actualKind = a is ClampedBytes ? "u8c" : data?.GetType().GetElementType() is { } t ? KindName(t) : "";
        if (data == null || actualKind != kind) return $"{at}: expected a {kind} array, actual {Show(a)}";
        if (data.Length != (double)e["n"]!) return $"{at}: expected {e["n"]} elements, actual {data.Length}";
        if (HashMatches(data, (string)e["h"]!)) return null;
        if (o.Blobs is { Full: true } && e.TryGetValue("blob", out object? blob)) return Elements(o.Blobs.Blob(blob), data, at);
        return $"{at}: hash of the {data.Length} {kind} elements is {Hash(data)}, expected {e["h"]}";
    }

    private static string? ArrayDescriptor(OrderedDictionary<string, object?> e, string kind, object? a, string at)
    {
        IList? list = a as IList;
        if (list == null) return $"{at}: expected an array, actual {Show(a)}";
        if (list.Count != (double)e["n"]!) return $"{at}: expected {e["n"]} elements, actual {list.Count}";
        if (kind == "f64")
        {
            var values = new double[list.Count];
            for (int i = 0; i < values.Length; i++)
            {
                if (View(list[i]) is not double d) return $"{at}[{i}]: expected a number, actual {Show(list[i])}";
                values[i] = d;
            }
            return HashMatches(values, (string)e["h"]!) ? null : $"{at}: hash of the {list.Count} elements is {Hash(values)}, expected {e["h"]}";
        }
        var json = new StringBuilder();
        Write(json, list.Cast<object?>().Select(Leaf).ToList());
        string hash = Hash(Encoding.UTF8.GetBytes(json.ToString()));
        return hash == (string)e["h"]! ? null : $"{at}: hash of the {list.Count} elements is {hash}, expected {e["h"]}";
    }

    /// <summary>
    /// The recorder hashed the TypeScript's own NaN bits, and a hash does not tell their sign: an array with NaNs
    /// also matches with all of them positive or all of them negative.
    /// </summary>
    private static bool HashMatches(Array data, string expected) =>
        Hash(data) == expected || (data is float[] or double[] && (Hash(WithNaN(data, false)) == expected || Hash(WithNaN(data, true)) == expected));

    /// <summary>A copy of a float or double array with every NaN set to the quiet NaN of one sign.</summary>
    private static Array WithNaN(Array data, bool negative)
    {
        var copy = (Array)data.Clone();
        if (copy is float[] f)
        {
            float nan = BitConverter.UInt32BitsToSingle(negative ? 0xffc00000u : 0x7fc00000u);
            for (int i = 0; i < f.Length; i++)
                if (float.IsNaN(f[i])) f[i] = nan;
        }
        else
        {
            var d = (double[])copy;
            double nan = BitConverter.UInt64BitsToDouble(negative ? 0xfff8000000000000UL : 0x7ff8000000000000UL);
            for (int i = 0; i < d.Length; i++)
                if (double.IsNaN(d[i])) d[i] = nan;
        }
        return copy;
    }

    /// <summary>The descriptor of a value, as the recorder made it (for the hash of a mixed array).</summary>
    private static object? Leaf(object? v)
    {
        if (v != null && v is not (string or IList or IDictionary) && v.GetType().IsClass && v.GetType().Assembly == typeof(Codec).Assembly && v is not ClampedBytes)
        {
            // A data object: the fields the TypeScript object has, a null it writes included.
            var fields = new OrderedDictionary<string, object?>();
            foreach (var (name, value, _, ignored) in WireShape.Of(v.GetType()).Fields(v))
                if (!ignored) fields[name] = Leaf(value);
            return fields;
        }
        object? view = View(v);
        if (view is Array a)
            return new OrderedDictionary<string, object?> { ["$ta"] = KindName(a.GetType().GetElementType()!), ["n"] = (double)a.Length, ["h"] = Hash(a) };
        if (view is List<object?> list) return list.Select(Leaf).ToList();
        if (view is OrderedDictionary<string, object?> map)
        {
            var o = new OrderedDictionary<string, object?>();
            foreach (var (k, value) in map)
                if (value != null) o[k] = Leaf(value);
            return o;
        }
        return view;
    }

    private static void Write(StringBuilder sb, object? v)
    {
        switch (v)
        {
            case null: sb.Append("null"); break;
            case bool b: sb.Append(b ? "true" : "false"); break;
            case string s: JsText.Quote(sb, s); break;
            case double d:
                if (!double.IsFinite(d) || (d == 0 && double.IsNegative(d)))
                    sb.Append("{\"$num\":\"").Append(d == 0 ? "-0" : JsText.Number(d)).Append("\"}");
                else sb.Append(JsText.Number(d));
                break;
            case List<object?> list:
                sb.Append('[');
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    Write(sb, list[i]);
                }
                sb.Append(']');
                break;
            case OrderedDictionary<string, object?> map:
                sb.Append('{');
                bool first = true;
                foreach (var (k, value) in map)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    JsText.Quote(sb, k);
                    sb.Append(':');
                    Write(sb, value);
                }
                sb.Append('}');
                break;
        }
    }

    private static string KindName(Type element) => Type.GetTypeCode(element) switch
    {
        TypeCode.Single => "f32",
        TypeCode.Double => "f64",
        TypeCode.SByte => "i8",
        TypeCode.Byte => "u8",
        TypeCode.Int16 => "i16",
        TypeCode.UInt16 => "u16",
        TypeCode.Int32 => "i32",
        TypeCode.UInt32 => "u32",
        TypeCode.Int64 => "i64",
        TypeCode.UInt64 => "u64",
        _ => element.Name,
    };

    /// <summary>Two arrays of one type: the first element whose bits differ, two NaNs aside.</summary>
    private static string? Elements(Array e, Array a, string at)
    {
        if (e.Length != a.Length) return $"{at}: expected {e.Length} elements, actual {a.Length}";
        int size = Buffer.ByteLength(e) / Math.Max(e.Length, 1);
        for (int i = 0; i < e.Length; i++)
        {
            for (int k = i * size; k < (i + 1) * size; k++)
            {
                if (Buffer.GetByte(e, k) == Buffer.GetByte(a, k)) continue;
                if (BothNaN(e, a, i)) break;
                return $"{at}[{i}]: expected {Show(e.GetValue(i))}, actual {Show(a.GetValue(i))}";
            }
        }
        return null;
    }

    private static bool BothNaN(Array e, Array a, int i) =>
        (e is float[] f && a is float[] g && float.IsNaN(f[i]) && float.IsNaN(g[i])) ||
        (e is double[] d && a is double[] h && double.IsNaN(d[i]) && double.IsNaN(h[i]));

    private static string Show(object? v) => v switch
    {
        null => "null",
        double d => d == 0 && double.IsNegative(d) ? "-0" : d.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        float f => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        string s => "\"" + s + "\"",
        bool b => b ? "true" : "false",
        Array a => $"{a.GetType().GetElementType()!.Name}[{a.Length}]",
        ICollection c => $"a collection of {c.Count}",
        _ => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? v.GetType().Name,
    };
}
