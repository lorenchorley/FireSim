// Replays a recording of the TypeScript explain engine (dotnet/ts-export/explain) on the C# engine and compares every
// answer exactly: texts character by character, numbers and rasters bit by bit.
using System.Collections;
using System.IO.Compression;
using System.Reflection;
using Fs.Solver.Fuel;
using Fs.Solver.Sim.Remote;
using Tree = System.Collections.Generic.OrderedDictionary<string, object?>;

namespace Fs.Explain.Tests.Replaying;

internal sealed class ReplayResult
{
    public readonly SortedDictionary<string, int> Compared = new(StringComparer.Ordinal);
    public readonly SortedDictionary<string, int> Kinds = new(StringComparer.Ordinal);
    public readonly List<string> Differences = [];
    public int Different;
    public int Skipped;

    public void Differ(string where)
    {
        Different++;
        if (Differences.Count < 40) Differences.Add(where);
    }

    public override string ToString() =>
        $"compared {string.Join(", ", Compared.Select(p => $"{p.Key} {p.Value}"))}; cards {string.Join(", ", Kinds.Select(p => $"{p.Key} {p.Value}"))}; " +
        $"different {Different}; skipped {Skipped}{string.Concat(Differences.Select(d => "\n  " + d))}";
}

internal sealed class Replay
{
    sealed class Engine
    {
        public required InsightEngine Value;
        public required Terrain Terrain;
        public required TerrainDerived Derived;
        public required FuelMapExt Fuel;
        public required TerrainFeatures Features;
    }

    readonly Dictionary<int, object?> blobs = [];
    readonly Dictionary<int, Engine> engines = [];
    readonly Dictionary<int, object> checkpoints = [];
    readonly Dictionary<(string, double, double), object?> answers = [];
    readonly ReplayResult result;
    string at = "";

    Replay(ReplayResult result) => this.result = result;

    public static ReplayResult Run(IEnumerable<string> files)
    {
        var result = new ReplayResult();
        foreach (string file in files) new Replay(result).File(file);
        return result;
    }

    void File(string path)
    {
        using var zip = new GZipStream(System.IO.File.OpenRead(path), CompressionMode.Decompress);
        var head = new byte[4];
        for (int n = 0; zip.ReadAtLeast(head, 4, false) == 4; n++)
        {
            var body = new byte[BitConverter.ToInt32(head)];
            zip.ReadExactly(body);
            var op = (Tree)Codec.DecodeValue(body, new DecodeLimits { MaxHeaderBytes = int.MaxValue })!;
            if (op.TryGetValue("blob", out object? id))
            {
                blobs[FsConv.ToInt32((double)id!)] = op["data"];
                continue;
            }
            at = $"{Path.GetFileName(path)} frame {n}";
            Resolve(op);
            string name = (string)op["op"]!;
            try
            {
                Play(name, op);
            }
            catch (Exception e)
            {
                result.Differ($"{at} {name}: {e.GetType().Name}: {e.Message} {e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}");
            }
        }
    }

    object? Resolve(object? v)
    {
        if (v is Tree o)
        {
            if (o.Count == 1 && o.TryGetValue("$ref", out object? id)) return blobs[FsConv.ToInt32((double)id!)];
            foreach (string key in o.Keys.ToArray()) o[key] = Resolve(o[key]);
        }
        else if (v is List<object?> list)
        {
            for (int i = 0; i < list.Count; i++) list[i] = Resolve(list[i]);
        }
        return v;
    }

    // ── building the objects ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Writes the fields of a tree into an object. With <paramref name="own"/>, the object keeps arrays of its own (the
    /// engine holds them across calls), so a later tree is copied into them.
    /// </summary>
    static void Fill(object target, Tree tree, bool own, params string[] except)
    {
        foreach (var (key, value) in tree)
        {
            if (except.Contains(key)) continue;
            PropertyInfo p = target.GetType().GetProperty(key, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
                ?? throw new InvalidOperationException($"{target.GetType().Name} has no {key}");
            object? bound = value == null ? null : Codec.Bind(value, p.PropertyType);
            if (own && bound is Array a)
            {
                if (p.GetValue(target) is Array held && held.Length == a.Length) Array.Copy(a, held, a.Length);
                else p.SetValue(target, a.Clone());
            }
            else p.SetValue(target, bound);
        }
    }

    object? Ask(string fn, double a, double b = 0)
    {
        if (answers.TryGetValue((fn, a, b), out object? v)) return v;
        throw new InvalidOperationException($"asked {fn}({a}, {b}), which the TypeScript did not ask");
    }

    void Answers(Tree op)
    {
        answers.Clear();
        if (!op.TryGetValue("answers", out object? list)) return;
        foreach (Tree q in ((List<object?>)list!).Cast<Tree>())
            answers[((string)q["fn"]!, (double)q["a"]!, q.TryGetValue("b", out object? b) && b != null ? (double)b : 0)] = q["out"];
    }

    /// <summary>What the terrain feature producer adds to its features; the engine does not read it.</summary>
    static readonly string[] ProducerOnly = ["receiver", "ascent", "grid", "z", "hav", "sector", "cD", "cZ", "cRel", "cK", "complete"];

    Func<int, double, CrestInfo?> Crest() => (k, az) => Ask("crest", k, az) is { } t ? Codec.Bind<CrestInfo>(t) : null;

    void Held(Engine e, Tree held)
    {
        Fill(e.Terrain, (Tree)held["terrain"]!, true);
        Fill(e.Derived, (Tree)held["derived"]!, true);
        Fill(e.Fuel, (Tree)held["fuel"]!, true);
        Fill(e.Features, (Tree)held["features"]!, true, ProducerOnly);
    }

    SimStateView View(Engine e, Tree tree)
    {
        var s = (SimStateView)Activator.CreateInstance(typeof(SimStateView))!;
        Fill(s, tree, false, "terrain", "derived", "features", "fuel");
        s.Terrain = e.Terrain;
        s.Derived = e.Derived;
        s.Features = e.Features;
        s.Fuel = e.Fuel;
        s.FactorsAt = k => Codec.Bind<SpreadFactors>(Ask("factorsAt", k));
        s.EvaluateCell = k => Codec.Bind<CellEvaluation>(Ask("evaluateCell", k));
        return s;
    }

    static FuelMapExt FuelMapOf(Tree tree)
    {
        var fuel = new FuelMapExt { Grid = null!, Type = null!, SurfaceHazard = null!, NearSurfaceHazard = null!, NearSurfaceHeight = null!, ElevatedHazard = null!, ElevatedHeight = null!, BarkHazard = null!, SurfaceLoad = null!, NearSurfaceLoad = null!, ElevatedLoad = null!, BarkLoad = null!, CanopyHeight = null!, CanopyCover = null!, Curing = null!, TimeSinceFire = null!, LastFireKind = null!, Sources = null! };
        Fill(fuel, tree, true);
        return fuel;
    }

    Engine Build(Tree op)
    {
        var terrain = (Terrain)Activator.CreateInstance(typeof(Terrain))!;
        Fill(terrain, (Tree)op["terrain"]!, true);
        var derived = (TerrainDerived)Activator.CreateInstance(typeof(TerrainDerived))!;
        Fill(derived, (Tree)op["derived"]!, true);
        FuelMapExt fuel = FuelMapOf((Tree)op["fuel"]!);
        var features = (TerrainFeatures)Activator.CreateInstance(typeof(TerrainFeatures))!;
        Fill(features, (Tree)op["features"]!, true, ProducerOnly);
        features.Crest = Crest();

        var options = new InsightEngineOptions();
        if (op.TryGetValue("startTime", out object? start)) options.StartTime = (double)start!;
        if (op.TryGetValue("fbiFuelType", out object? type)) options.FbiFuelType = Codec.Bind<FuelType>(type);
        if ((bool)op["fbiOff"]!) options.AfdrsFbi = null;
        if ((bool)op["hasFuelSummary"]!) options.FuelSummary = (_, k) => (string)Ask("fuelSummary", k)!;
        if ((bool)op["hasBreakdown"]!) options.MoistureBreakdown = k => Ask("moistureBreakdown", k) is { } t ? Codec.Bind<MoistureReasonParts>(t) : null;
        return new Engine { Value = new InsightEngine(terrain, derived, fuel, features, options), Terrain = terrain, Derived = derived, Fuel = fuel, Features = features };
    }

    // ── the calls ────────────────────────────────────────────────────────────────────────────────────────────────

    void Play(string name, Tree op)
    {
        Answers(op);
        if (name == "render")
        {
            Render(op);
            return;
        }
        if (name == "pure")
        {
            Pure(op);
            return;
        }
        int id = FsConv.ToInt32((double)op["eng"]!);
        if (name == "new")
        {
            if ((bool)op["customFbi"]!) result.Skipped++;
            else engines[id] = Build(op);
            return;
        }
        if (!engines.TryGetValue(id, out Engine? e))
        {
            result.Skipped++;
            return;
        }
        if (op.TryGetValue("held", out object? held)) Held(e, (Tree)held!);
        switch (name)
        {
            case "update":
                Insight[] cards = e.Value.Update(View(e, (Tree)op["view"]!));
                foreach (Insight i in cards) Count(result.Kinds, i.Kind.ToString());
                Check("update", op["out"], cards);
                Check("layers", op["layers"], e.Value.Layers());
                break;
            case "explainAt":
                Check(name, op["out"], e.Value.ExplainAt((double)op["x"]!, (double)op["y"]!, View(e, (Tree)op["view"]!)));
                break;
            case "forecast":
                var series = Codec.Bind<WeatherSeries>(op["series"]);
                Check(name, op["out"], e.Value.ForecastInsights(series, (double)op["start"]!, (double)op["duration"]!, (double)op["lon"]!));
                break;
            case "refreshFuel":
                e.Value.RefreshFuel();
                break;
            case "checkpoint":
                checkpoints[FsConv.ToInt32((double)op["n"]!)] = e.Value.Checkpoint();
                break;
            case "restore":
                // -1: the checkpoint of an engine that is not replayed; the engine is left out from here on.
                if ((double)op["n"]! < 0) engines.Remove(id);
                else e.Value.Restore(checkpoints[FsConv.ToInt32((double)op["n"]!)]);
                break;
            default:
                throw new InvalidOperationException("unknown call");
        }
    }

    void Render(Tree op)
    {
        var kind = Codec.Bind<InsightKind>(op["kind"]);
        var c = (Tree)op["candidate"]!;
        var values = new Values();
        foreach (var (key, v) in (Tree)c["values"]!)
        {
            if (v is string s) values[key] = s;
            else values[key] = (double)v!;
        }
        var candidate = new Candidate
        {
            Key = (string)c["key"]!,
            X = (double)c["x"]!,
            Y = (double)c["y"]!,
            Score = (double)c["score"]!,
            Severity = Codec.Bind<InsightSeverity>(c["severity"]),
            Values = values,
        };
        Check("render " + kind, op["out"], Registry.InsightRules[kind].Render(candidate));
    }

    void Pure(Tree op)
    {
        string fn = (string)op["fn"]!;
        var args = (List<object?>)op["args"]!;
        var expected = (List<object?>)op["out"]!;
        FuelMapExt? fuel = fn == "fuelLine" ? FuelMapOf((Tree)op["fuel"]!) : null;
        Func<object?, object?> f = fn switch
        {
            "fuelLine" => a => ExplainCell.LocalFuelSummary(fuel!, FsConv.ToInt32((double)a!)),
            "int" => a => Text.Int((double)a!),
            "short" => a => Text.Short((double)a!),
            "times" => a => Text.Times((double)a!),
            "kmh" => a => Text.Kmh((double)a!),
            "km" => a => Text.Km((double)a!),
            "rate" => a => Text.Rate((double)a!),
            "duration" => a => Text.Duration((double)a!),
            "windName" => a => Text.WindName((double)a!),
            "facing" => a => Text.Facing((double)a!),
            "steep" => a => Text.Steep((double)a!),
            "subgrid" => a => Text.Subgrid((double)a!),
            "slopeFactorText" => a => Text.SlopeFactorText((double)a!),
            "kataburn" => a => Text.Kataburn((double)a!),
            "compassWord" => a => Text.CompassWord((double)a!),
            "clock" => a => Text.Clock((double)a!, (string)op["zone"]!),
            "safety" => a =>
            {
                var q = (List<object?>)a!;
                double clear = (double)q[0]!, flame = (double)q[1]!, slope = (double)q[2]!, wind = (double)q[3]!;
                return new List<object?> { Safety.ToblerKmh(slope), Safety.WalkingSpeedKmh(slope), Safety.WalkingSpeedKmh(slope, false, false), Tree_(Safety.RefugeCheck(clear, flame, slope, wind)) };
            },
            _ => throw new InvalidOperationException("unknown function " + fn),
        };
        for (int i = 0; i < args.Count; i++)
        {
            Count(result.Compared, "pure " + fn);
            object? actual = f(args[i]);
            if (Difference(expected[i], actual, "") is { } d) result.Differ($"{at} {fn}({Show(args[i])}){d}");
        }
    }

    // ── comparing ────────────────────────────────────────────────────────────────────────────────────────────────

    static void Count(SortedDictionary<string, int> map, string key) => map[key] = map.GetValueOrDefault(key) + 1;

    static object? Decoded(object value) => Codec.DecodeValue(Codec.EncodeValue(value), new DecodeLimits { MaxHeaderBytes = int.MaxValue });

    /// <summary>The tree the TypeScript's object would give. The codec carries the solver's classes; those of Fs.Explain are walked here.</summary>
    static object? Tree_(object? value)
    {
        if (value == null) return null;
        if (value is string or bool or float[]) return value;
        if (value.GetType().Assembly == typeof(Registry).Assembly && value is not Enum)
        {
            var o = new Tree();
            foreach (PropertyInfo p in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
                if (Tree_(p.GetValue(value)) is { } v) o[char.ToLowerInvariant(p.Name[0]) + p.Name[1..]] = v;
            return o;
        }
        // An OrderedDictionary is also an IList: the dictionary first.
        if (value is IDictionary) return Decoded(value);
        if (value is IList list) return list.Cast<object?>().Select(Tree_).ToList();
        return Decoded(value);
    }

    void Check(string what, object? expected, object actual)
    {
        Count(result.Compared, what);
        if (Difference(expected, Tree_(actual), "") is { } d) result.Differ($"{at} {what}{d}");
    }

    static string Show(object? v) => v switch
    {
        null => "null",
        string s => "\"" + s + "\"",
        double d => d.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        List<object?> l => "[" + string.Join(", ", l.Take(6).Select(Show)) + "]",
        _ => v.ToString()!,
    };

    static bool Same(double a, double b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b) || (double.IsNaN(a) && double.IsNaN(b));

    /// <summary>The first difference, or null. A field that is null and a field that is absent are the same.</summary>
    static string? Difference(object? e, object? a, string path)
    {
        switch (e)
        {
            case double x:
                return a is double y && Same(x, y) ? null : $"{path}: {Show(e)} but {Show(a)}";
            case string x:
                return a is string s && string.Equals(x, s, StringComparison.Ordinal) ? null : $"{path}: {Show(e)} but {Show(a)}";
            case Tree x:
                if (a is not Tree t) return $"{path}: an object but {Show(a)}";
                foreach (string key in x.Keys.Union(t.Keys))
                    if (Difference(x.GetValueOrDefault(key), t.GetValueOrDefault(key), $"{path}.{key}") is { } d) return d;
                return null;
            case List<object?> x:
                if (a is not List<object?> l) return $"{path}: a list but {Show(a)}";
                for (int i = 0; i < Math.Min(x.Count, l.Count); i++)
                    if (Difference(x[i], l[i], $"{path}.{i}") is { } d) return d;
                return x.Count == l.Count ? null : $"{path}: {x.Count} items but {l.Count}: {Show((x.Count > l.Count ? x : l)[Math.Min(x.Count, l.Count)])}";
            case float[] x:
                if (a is not float[] f || f.Length != x.Length) return $"{path}: another array";
                for (int i = 0; i < x.Length; i++)
                    if (!Same(x[i], f[i])) return $"{path}[{i}]: {x[i]} but {f[i]}";
                return null;
            case Array x:
                return a is Array other && StructuralComparisons.StructuralEqualityComparer.Equals(x, other) ? null : $"{path}: another array";
            default:
                return Equals(e, a) ? null : $"{path}: {Show(e)} but {Show(a)}";
        }
    }
}
