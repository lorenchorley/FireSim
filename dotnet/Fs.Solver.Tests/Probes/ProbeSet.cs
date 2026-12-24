// The recorded calls, raw frames and tapes of one scenario (dotnet/reports/3-probes.md; reference reader
// dotnet/ts-export/probes/reader.mjs). With FIX set, everything; without it, the committed goldens only. See README.md.
using System.Text.Json;
using Fs.Solver.Sim.Remote;

namespace Fs.Solver.Tests.Probes;

/// <summary>One recorded call. Values are descriptors (see README.md), compared with <see cref="Exact"/>.</summary>
public sealed record CallRecord(
    string Probe,
    string Window,
    int I,
    double T,
    IReadOnlyList<object?> Args,
    OrderedDictionary<string, object?>? Changed,
    object? Result,
    object? StateBefore,
    object? StateAfter,
    string? RawPath)
{
    /// <summary>The argument as the call left it: the changed descriptor, else the one before.</summary>
    public object? ArgAfter(int k) => Changed != null && Changed.TryGetValue(k.ToString(System.Globalization.CultureInfo.InvariantCulture), out object? z) ? z : Args[k];

    public override string ToString() => $"{Probe} {Window} #{I} (t={T})";
}

/// <summary>A whole call in full values: the trees of <see cref="Codec.DecodeValue"/> (type them with <see cref="Codec.Bind{T}"/>).</summary>
public sealed record RawFrame(
    string Probe,
    string Window,
    int I,
    double T,
    List<object?> Args,
    OrderedDictionary<string, object?>? State,
    List<object?> ArgsAfter,
    object? Result,
    OrderedDictionary<string, object?>? StateAfter)
{
    public override string ToString() => $"{Probe} {Window} #{I} (t={T})";
}

public sealed class ProbeSet
{
    private readonly string? _dir;
    private readonly Dictionary<string, OrderedDictionary<string, object?>?> _areas = new(StringComparer.Ordinal);
    private byte[]? _blobs;

    private ProbeSet(string scenario, string? dir) => (Scenario, _dir) = (scenario, dir);

    public string Scenario { get; }

    /// <summary>True when the full recording is there (raw frames, tapes, every record).</summary>
    public bool Full => _dir != null;

    /// <summary>The folder of the full recording.</summary>
    public string Folder => _dir ?? throw new InvalidOperationException($"No full recording of {Scenario}: set FIX.");

    /// <summary>The recording of <c>$FIX/p-&lt;scenario&gt;/probes</c>, else the committed goldens of the scenario.</summary>
    public static ProbeSet Open(string scenario)
    {
        string? dir = Samples.Fix is { } fix ? Path.Combine(fix, "p-" + scenario, "probes") : null;
        if (dir != null && !Directory.Exists(dir)) dir = null;
        if (dir == null && !Directory.Exists(Path.Combine(Samples.Goldens, scenario)))
            throw new DirectoryNotFoundException($"No recording and no golden of the scenario \"{scenario}\".");
        return new ProbeSet(scenario, dir);
    }

    /// <summary>The same scenario from the goldens only, even when FIX is set.</summary>
    public static ProbeSet OpenGoldens(string scenario) => new(scenario, null);

    /// <summary>The probes of an area ("A5") that have records here.</summary>
    public IReadOnlyList<string> Probes(string area) => Area(area) is { } probes ? [.. probes.Keys] : [];

    /// <summary>The records of a probe ("A5/headRosKernel"), window after window. From the goldens: the first two of each window.</summary>
    public IReadOnlyList<CallRecord> Calls(string probe, string? window = null)
    {
        var records = new List<CallRecord>();
        if (Area(probe.Split('/')[0])?.GetValueOrDefault(probe) is not OrderedDictionary<string, object?> entry) return records;
        var windows = Full ? entry : (OrderedDictionary<string, object?>)entry["windows"]!;
        foreach (var (w, value) in windows)
        {
            if (window != null && w != window) continue;
            var list = Full ? (List<object?>)value! : ((OrderedDictionary<string, object?>)value!).GetValueOrDefault("first") as List<object?> ?? [];
            foreach (OrderedDictionary<string, object?> r in list.Cast<OrderedDictionary<string, object?>>())
            {
                var state = r.GetValueOrDefault("s") as OrderedDictionary<string, object?>;
                records.Add(new CallRecord(
                    probe, w, (int)(double)r["i"]!, (double)r["t"]!,
                    r.GetValueOrDefault("a") as List<object?> ?? [],
                    r.GetValueOrDefault("z") as OrderedDictionary<string, object?>,
                    r.GetValueOrDefault("r"),
                    state?.GetValueOrDefault("b"),
                    state?.GetValueOrDefault("a"),
                    r.GetValueOrDefault("raw") as string));
            }
        }
        return records;
    }

    /// <summary>The raw frame of a record that has one (full recording only).</summary>
    public RawFrame Raw(CallRecord record)
    {
        string path = record.RawPath ?? throw new InvalidOperationException($"{record} has no raw frame.");
        var root = (OrderedDictionary<string, object?>)Codec.DecodeValue(
            File.ReadAllBytes(Path.Combine(Folder, path)), new DecodeLimits { MaxHeaderBytes = int.MaxValue, MaxArrays = int.MaxValue })!;
        var before = (OrderedDictionary<string, object?>)root["before"]!;
        var after = (OrderedDictionary<string, object?>)root["after"]!;
        return new RawFrame(
            record.Probe, record.Window, record.I, record.T,
            (List<object?>)before["args"]!,
            before.GetValueOrDefault("state") as OrderedDictionary<string, object?>,
            after.GetValueOrDefault("args") as List<object?> ?? [],
            after.GetValueOrDefault("ret"),
            after.GetValueOrDefault("state") as OrderedDictionary<string, object?>);
    }

    /// <summary>Every raw frame of a probe; none without the full recording.</summary>
    public IEnumerable<RawFrame> RawFrames(string probe) => Full ? Calls(probe).Where(r => r.RawPath != null).Select(Raw) : [];

    /// <summary>
    /// A JSON file of the recording: "steps.json", "env-tape.json", "air-tape.json", "draws.json", "index.json" (full only).
    /// </summary>
    public OrderedDictionary<string, object?> Json(string file) =>
        (OrderedDictionary<string, object?>)Tree.Parse(File.ReadAllBytes(Path.Combine(Folder, file)))!;

    /// <summary>The golden of the tapes or of the draws: "tapes" or "draws".</summary>
    public OrderedDictionary<string, object?> Golden(string name) =>
        (OrderedDictionary<string, object?>)Tree.Parse(Samples.Bytes(Path.Combine(Samples.Goldens, Scenario, name + ".json.gz")))!;

    /// <summary>goldens/generators.json.gz: the standalone random generator sequences and the table hashes.</summary>
    public static OrderedDictionary<string, object?> Generators() =>
        (OrderedDictionary<string, object?>)Tree.Parse(Samples.Bytes(Path.Combine(Samples.Goldens, "generators.json.gz")))!;

    /// <summary>The array a descriptor's <c>blob</c> ({o, n, k}) points to in blobs.bin.</summary>
    public Array Blob(object? reference)
    {
        var r = (OrderedDictionary<string, object?>)reference!;
        _blobs ??= File.ReadAllBytes(Path.Combine(Folder, "blobs.bin"));
        int offset = (int)(double)r["o"]!, n = (int)(double)r["n"]!;
        Array data = (string)r["k"]! switch
        {
            "f32" => new float[n],
            "f64" => new double[n],
            "i8" => new sbyte[n],
            "u8" or "u8c" => new byte[n],
            "i16" => new short[n],
            "u16" => new ushort[n],
            "i32" => new int[n],
            "u32" => new uint[n],
            var k => throw new NotSupportedException("Blob kind " + k),
        };
        Buffer.BlockCopy(_blobs, offset, data, 0, Buffer.ByteLength(data));
        return data;
    }

    /// <summary>ember-wind-&lt;window&gt;.f64 or ember-turb-&lt;window&gt;.f64: records of six numbers in call order.</summary>
    public double[][] EmberLog(string kind, string window)
    {
        string path = Path.Combine(Folder, $"ember-{kind}-{window}.f64");
        if (!File.Exists(path)) return [];
        byte[] bytes = File.ReadAllBytes(path);
        var records = new double[bytes.Length / 48][];
        for (int i = 0; i < records.Length; i++)
        {
            records[i] = new double[6];
            Buffer.BlockCopy(bytes, 48 * i, records[i], 0, 48);
        }
        return records;
    }

    private OrderedDictionary<string, object?>? Area(string area)
    {
        if (_areas.TryGetValue(area, out var probes)) return probes;
        string path = Full ? Path.Combine(_dir!, "calls", area + ".json") : Path.Combine(Samples.Goldens, Scenario, area + ".json.gz");
        probes = File.Exists(path) ? (OrderedDictionary<string, object?>)((OrderedDictionary<string, object?>)Tree.Parse(Samples.Bytes(path))!)["probes"]! : null;
        return _areas[area] = probes;
    }
}

/// <summary>A JSON file as the same tree as the codec's: <c>{"$num":…}</c> is a number; descriptors stay objects.</summary>
public static class Tree
{
    public static object? Parse(byte[] json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 256 });
        return Of(doc.RootElement);
    }

    private static object? Of(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Null: return null;
            case JsonValueKind.True: return true;
            case JsonValueKind.False: return false;
            case JsonValueKind.String: return e.GetString();
            case JsonValueKind.Number: return e.GetDouble();
            case JsonValueKind.Array: return e.EnumerateArray().Select(Of).ToList();
            default:
                var o = new OrderedDictionary<string, object?>();
                foreach (JsonProperty p in e.EnumerateObject()) o[p.Name] = Of(p.Value);
                if (o.Count == 1 && o.TryGetValue("$num", out object? n))
                    return n switch { "NaN" => double.NaN, "Infinity" => double.PositiveInfinity, "-Infinity" => double.NegativeInfinity, _ => -0.0 };
                return o;
        }
    }
}
