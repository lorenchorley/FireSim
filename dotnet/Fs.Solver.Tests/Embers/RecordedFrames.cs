// Reads the recorded frames and tapes of the probes (ts-export/probes) for the ember tests and compares them bit for bit.
using System.Runtime.InteropServices;
using System.Text.Json;
using Fs.Solver.Core;
using Fs.Solver.Embers;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.Embers;

using Tree = OrderedDictionary<string, object?>;

internal static class RecordedFrames
{
    /// <summary>The probes folder of a scenario, or an inconclusive result when the recordings are not there.</summary>
    public static string Folder(string scenario)
    {
        string? fix = Samples.Fix;
        string folder = fix == null ? "" : Path.Combine(fix, "p-" + scenario, "probes");
        if (!Directory.Exists(folder)) Assert.Inconclusive("No recordings of " + scenario + " (set FIX).");
        return folder;
    }

    public static Tree Frame(string path) => (Tree)Codec.DecodeValue(Samples.Bytes(path))!;

    public static object? At(object? tree, params string[] keys)
    {
        foreach (string key in keys) tree = tree is List<object?> list ? list[int.Parse(key)] : ((Tree)tree!)[key];
        return tree;
    }

    /// <summary>A JSON file in the shape of a decoded frame.</summary>
    public static object? Json(string path)
    {
        using var doc = JsonDocument.Parse(Samples.Bytes(path));
        return Convert(doc.RootElement);
    }

    private static object? Convert(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                var o = new Tree();
                foreach (var p in e.EnumerateObject()) o[p.Name] = Convert(p.Value);
                if (o.Count == 1 && o.TryGetValue("$num", out object? n))
                    return (string)n! switch { "NaN" => double.NaN, "Infinity" => double.PositiveInfinity, "-Infinity" => double.NegativeInfinity, _ => -0.0 };
                return o;
            case JsonValueKind.Array:
                return e.EnumerateArray().Select(Convert).ToList();
            case JsonValueKind.String:
                return e.GetString();
            case JsonValueKind.Number:
                return e.GetDouble();
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            default:
                return null;
        }
    }

    /// <summary>Records of six float64 (ember-wind-*.f64, ember-turb-*.f64).</summary>
    public static double[] Doubles(string path) => MemoryMarshal.Cast<byte, double>(Samples.Bytes(path)).ToArray();

    /// <summary>The state of a model in the shape of the recorded ember state (install.ts, digests.ember).</summary>
    public static Tree State(EmberModel m)
    {
        int n = m.Count;
        int na = m.NAct;
        var scalars = new Tree
        {
            ["count"] = (double)n,
            ["nAct"] = (double)na,
            ["stepId"] = (double)m.StepId,
            ["time"] = m.Time,
            ["burntOut"] = (double)m.BurntOut,
            ["dropped"] = (double)m.Dropped,
            ["leftDomain"] = (double)m.LeftDomain,
            ["subSteps"] = m.SubSteps,
            ["firePowerW"] = m.FirePowerW,
            ["powerM"] = m.PowerM,
            ["powerNorm"] = m.PowerNorm,
            ["plumeTop"] = m.PlumeTop,
            ["windToDeg"] = m.WindToDeg,
            ["rateNorm"] = m.RateNorm,
            ["lastHoldoverCheck"] = m.LastHoldoverCheck,
        };
        var particles = new Tree
        {
            ["px"] = m.Px[..n], ["py"] = m.Py[..n], ["pz"] = m.Pz[..n], ["up"] = m.Up[..n], ["vp"] = m.Vp[..n], ["wp"] = m.Wp[..n],
            ["age"] = m.Age[..n], ["vt0"] = m.Vt0[..n], ["tauB"] = m.TauB[..n], ["flameEnd"] = m.FlameEnd[..n], ["W"] = m.W[..n],
            ["zLaunch"] = m.ZLaunch[..n], ["maxH"] = m.MaxH[..n], ["sumU"] = m.SumU[..n], ["sumV"] = m.SumV[..n], ["cn"] = m.Cn[..n],
            ["srcX"] = m.SrcX[..n], ["srcY"] = m.SrcY[..n], ["rx"] = m.Rx[..n], ["ry"] = m.Ry[..n], ["rz"] = m.Rz[..n],
            ["riseT"] = m.RiseT[..n], ["fl13"] = m.Fl13[..n], ["tBirth"] = m.TBirth[..n], ["cls"] = m.Cls[..n], ["state"] = m.State[..n],
            ["srcClass"] = m.SrcClass[..n], ["srcCell"] = m.SrcCell[..n],
        };
        var active = new Tree
        {
            ["aCell"] = m.ACell[..na], ["aUntil"] = m.AUntil[..na], ["aTArr"] = m.ATArr[..na], ["aTau"] = m.ATau[..na], ["aAmp"] = m.AAmp[..na],
            ["aMask"] = m.AMask[..na], ["aFL13"] = m.AFL13[..na], ["aHeat"] = m.AHeat[..na], ["aFH"] = m.AFH[..na], ["aHO"] = m.AHO[..na],
            ["aI"] = m.AI[..na],
        };
        var small = new Tree
        {
            ["wC"] = m.WC, ["wCarry"] = m.WCarry, ["rateNow"] = m.RateNow, ["lifeS"] = m.LifeS, ["lifeN"] = m.LifeN, ["classPop"] = m.ClassPop,
            ["emitted"] = m.Emitted, ["cellState"] = m.CellState, ["pileT0"] = m.PileT0, ["pileN"] = m.PileN,
        };
        return new Tree
        {
            ["scalars"] = scalars,
            ["particles"] = particles,
            ["active"] = active,
            ["small"] = small,
            ["pending"] = Codec.DecodeValue(Codec.EncodeValue(m.Pending)),
            ["holdovers"] = Codec.DecodeValue(Codec.EncodeValue(m.Holdovers)),
        };
    }

    /// <summary>Null when the two trees are the same bit for bit, else the first difference.</summary>
    public static string? Diff(object? expected, object? actual, string path = "")
    {
        switch (expected)
        {
            case null:
                return actual == null ? null : $"{path}: expected null, got {actual}";
            case Tree e:
                if (actual is not Tree a) return $"{path}: expected an object, got {actual}";
                foreach (var (key, value) in e)
                {
                    if (!a.TryGetValue(key, out object? other)) return $"{path}.{key}: missing";
                    if (Diff(value, other, $"{path}.{key}") is { } d) return d;
                }
                string? extra = a.Keys.FirstOrDefault(k => !e.ContainsKey(k) && a[k] != null);
                return extra == null ? null : $"{path}.{extra}: not in the recording";
            case List<object?> el:
                if (actual is not List<object?> al || al.Count != el.Count) return $"{path}: expected {el.Count} items, got {(actual as List<object?>)?.Count}";
                for (int i = 0; i < el.Count; i++)
                    if (Diff(el[i], al[i], $"{path}[{i}]") is { } d) return d;
                return null;
            case double x:
                return actual is double y && (BitConverter.DoubleToInt64Bits(x) == BitConverter.DoubleToInt64Bits(y) || (double.IsNaN(x) && double.IsNaN(y)))
                    ? null
                    : $"{path}: expected {x:R}, got {actual}";
            case float[] f:
                return Arrays<float>(f, actual, path);
            case double[] f:
                return Arrays<double>(f, actual, path);
            case int[] f:
                return Arrays<int>(f, actual, path);
            case byte[] f:
                return Arrays<byte>(f, actual, path);
            case ushort[] f:
                return Arrays<ushort>(f, actual, path);
            default:
                return expected.Equals(actual) ? null : $"{path}: expected {expected}, got {actual}";
        }
    }

    private static string? Arrays<T>(T[] e, object? actual, string path) where T : unmanaged
    {
        if (actual is not T[] a) return $"{path}: expected {typeof(T).Name}[], got {actual?.GetType().Name}";
        if (a.Length != e.Length) return $"{path}: length {a.Length}, recorded {e.Length}";
        var eb = MemoryMarshal.AsBytes(e.AsSpan());
        var ab = MemoryMarshal.AsBytes(a.AsSpan());
        if (eb.SequenceEqual(ab)) return null;
        int first = eb.CommonPrefixLength(ab) / Marshal.SizeOf<T>();
        return $"{path}[{first}]: recorded {e[first]}, got {a[first]}";
    }
}
