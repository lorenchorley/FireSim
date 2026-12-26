// Reading the raw frames of the probes for the tests of the 3-D air (codec frames: {probe, before:{args,state}, after:{...}}).
using System.Runtime.InteropServices;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;
using Tree = System.Collections.Generic.OrderedDictionary<string, object?>;

namespace Fs.Solver.Tests.Atmosphere3D;

internal static class Recorded
{
    /// <summary>The raw frames of that name in the recordings (<c>FIX</c>), in path order.</summary>
    public static List<string> Frames(string pattern) => Samples.Recorded(pattern);

    public static Tree Frame(string path) => (Tree)Codec.DecodeValue(Samples.Bytes(path), new DecodeLimits { MaxArrays = 65536 })!;

    public static object? At(object? tree, params string[] path)
    {
        foreach (string key in path) tree = ((Tree)tree!)[key];
        return tree;
    }

    public static List<object?> List(object? tree, params string[] path) => (List<object?>)At(tree, path)!;

    public static double Num(object? v) => (double)v!;

    public static int Int(object? v) => checked((int)FsConv.ToInt32((double)v!));

    public static double[] Doubles(object? v) => v switch
    {
        double[] d => d,
        float[] f => Array.ConvertAll(f, x => (double)x),
        List<object?> l => [.. l.Select(Num)],
        _ => throw new InvalidOperationException("Not an array of numbers: " + v),
    };

    private static int[] Ints(object? v) => v switch
    {
        int[] i => i,
        _ => [.. Doubles(v).Select(x => FsConv.ToInt32(x))],
    };

    public static ColumnMap Map(object? tree)
    {
        var m = (Tree)tree!;
        return new ColumnMap { PlaneF = Int(m["planeF"]), C0 = Ints(m["c0"]), C1 = Ints(m["c1"]), InvJ2 = (double[])m["invJ2"]! };
    }

    private static GridSpec Spec(object? tree)
    {
        var s = (Tree)tree!;
        var origin = (Tree)s["origin"]!;
        return new GridSpec
        {
            Nx = Int(s["nx"]), Ny = Int(s["ny"]), CellSize = Num(s["cellSize"]), X0 = Num(s["x0"]), Y0 = Num(s["y0"]),
            Origin = Codec.Bind<LatLon>(origin),
        };
    }

    /// <summary>The recorded <c>AtmosGrid</c> argument.</summary>
    public static AtmosGrid Grid(object? tree)
    {
        var g = (Tree)tree!;
        var tier = (Tree)g["tier"]!;
        return new AtmosGrid
        {
            Grid = Spec(g["grid"]),
            Nx = Int(g["nx"]), Ny = Int(g["ny"]), Nz = Int(g["nz"]), Plane = Int(g["plane"]), N = Int(g["n"]), NU = Int(g["nU"]), NV = Int(g["nV"]), NW = Int(g["nW"]),
            Dx = Num(g["dx"]), Hp = Num(g["Hp"]), ZMin = Num(g["zMin"]), ZTop = Num(g["zTop"]), Stretch = Num(g["stretch"]), Dz1 = Num(g["dz1"]),
            Dzeta = Doubles(g["dzeta"]), ZetaC = Doubles(g["zetaC"]), ZetaF = Doubles(g["zetaF"]), DzetaW = Doubles(g["dzetaW"]),
            Zs = Doubles(g["zs"]), J = Doubles(g["J"]), Zsx = Doubles(g["zsx"]), Zsy = Doubles(g["zsy"]), Ju = Doubles(g["Ju"]), Jv = Doubles(g["Jv"]),
            HBar = (float[])g["hBar"]!, Z0 = (float[])g["z0"]!, Disp = (float[])g["disp"]!, Cd = (float[])g["cd"]!,
            NDavies = Int(g["nDavies"]), FireGrid = Spec(g["fireGrid"]), ColOfFire = Ints(g["colOfFire"]), FireCount = Ints(g["fireCount"]),
            ZFloor = (float[])g["zFloor"]!, ZP90 = Num(g["zP90"]), Relief = Num(g["relief"]), MaxSlopeDeg = Num(g["maxSlopeDeg"]), SmoothingPasses = Int(g["smoothingPasses"]),
            Tier = new AtmosTierSettings { NTier = Int(tier["nTier"]), Levels = Int(tier["levels"]), Dz1 = Num(tier["dz1"]), VCycles = Int(tier["vCycles"]) },
        };
    }

    /// <summary>Null when the two arrays hold the same bits, else the first element that differs.</summary>
    public static string? Diff(object? expected, object? actual) => (expected, actual) switch
    {
        (float[] e, float[] a) => Diff<float>(e, a),
        (double[] e, double[] a) => Diff<double>(e, a),
        _ => $"expected {expected?.GetType().Name ?? "null"}, got {actual?.GetType().Name ?? "null"}",
    };

    private static string? Diff<T>(T[] e, T[] a) where T : unmanaged
    {
        if (e.Length != a.Length) return $"length {a.Length}, TypeScript {e.Length}";
        var eb = MemoryMarshal.AsBytes(e.AsSpan());
        var ab = MemoryMarshal.AsBytes(a.AsSpan());
        int same = eb.CommonPrefixLength(ab);
        if (same == eb.Length) return null;
        int i = same / (eb.Length / e.Length);
        return $"element {i} of {e.Length}: {a[i]}, TypeScript {e[i]}";
    }
}
