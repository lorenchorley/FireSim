// Reads the goldens made by make-goldens.mjs: JSON trees, typed inputs from them, and TypeScript's NaN.
using System.Collections.Concurrent;
using Fs.Solver.Core;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.TerrainFuel;

using Node = System.Collections.Generic.OrderedDictionary<string, object?>;
using Terrain = Fs.Solver.Core.Terrain;

internal static class Golden
{
    static readonly ConcurrentDictionary<string, Node> Files = new(StringComparer.Ordinal);

    /// <summary>JavaScript's NaN: the sign bit is clear.</summary>
    static readonly double JsNaN = BitConverter.Int64BitsToDouble(0x7FF8000000000000);

    public static Node Load(string name) => Files.GetOrAdd(name, static n =>
        (Node)Tree.Parse(Samples.Bytes(Path.Combine(Samples.DotnetRoot, "Fs.Solver.Tests", "TerrainFuel", "goldens", n + ".json.gz")))!);

    public static Node Map(object? node) => (Node)node!;
    public static List<object?> List(object? node) => (List<object?>)node!;
    public static IEnumerable<Node> Maps(object? node) => List(node).Cast<Node>();

    /// <summary>A number with TypeScript's NaN.</summary>
    public static double D(object? node)
    {
        double d = (double)node!;
        return double.IsNaN(d) ? JsNaN : d;
    }

    public static int I(object? node) => (int)(double)node!;
    public static string S(object? node) => (string)node!;
    public static bool B(object? node) => (bool)node!;
    public static double[] Doubles(object? node) => [.. List(node).Select(D)];
    public static float[] Floats(object? node) => [.. List(node).Select(v => (float)D(v))];
    public static byte[] Bytes(object? node) => [.. List(node).Select(v => (byte)I(v))];
    public static T Bind<T>(object? node) => Codec.Bind<T>(node);

    public static GridSpec Grid(object? node) => Bind<GridSpec>(node);

    /// <summary>The terrain of a golden case, built by the C# port: a new object at each call.</summary>
    public static Terrain BuildTerrain(Node c)
    {
        Fs.Solver.Terrain.BuildTerrainOptions? options = null;
        if (c.GetValueOrDefault("opts") is Node o && o.GetValueOrDefault("thresholds") is Node t)
            options = new Fs.Solver.Terrain.BuildTerrainOptions
            {
                Thresholds = x => { x.CliffSlopeDeg = D(t["cliffSlopeDeg"]); x.TpiMin = D(t["tpiMin"]); },
            };
        return Fs.Solver.Terrain.Analysis.BuildTerrain(Grid(c["grid"]), Floats(c["elevation"]), "golden " + S(c["name"]), options);
    }
}
