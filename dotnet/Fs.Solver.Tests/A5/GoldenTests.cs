// The answers of the TypeScript to generated inputs (p3.json.gz, made by golden/make.mjs), for the functions of areas
// A5 and A6, and above all the ones no recording reaches.
using Fs.Solver.Core;
using System.IO.Compression;
using System.Text.Json;
using Fs.Kernel.LevelSet;
using Fs.Solver.Fire.Models;
using Fs.Solver.Fire.Spread;
using LevelSetCore = Fs.Solver.Fire.Spread.LevelSetCore;

namespace Fs.Solver.Tests.A5;

using Kernel = Fs.Solver.Fire.Models.Kernel;

// The kernel switches and the fuel catalogue are shared by the whole process.
[TestClass]
[DoNotParallelize]
public sealed class GoldenTests
{
    public TestContext TestContext { get; set; } = null!;

    static readonly Lazy<List<JsonElement>> Cases = new(() =>
    {
        using var gz = new GZipStream(File.OpenRead(Path.Combine(RecordedTests.Root(), "Fs.Solver.Tests", "A5", "p3.json.gz")), CompressionMode.Decompress);
        using JsonDocument doc = JsonDocument.Parse(gz);
        return [.. doc.RootElement.GetProperty("cases").EnumerateArray().Select(c => c.Clone())];
    });

    static string Name(JsonElement c) => c.GetProperty("f").GetString()!;

    static bool IsState(string f) => f is "FireModelOptions.Set" or "FireModelOptions.Reset" or "FuelRef.RegisterFuelCatalogue";

    public static IEnumerable<object[]> Functions => Cases.Value.Select(Name).Where(f => !IsState(f)).Distinct().Select(f => new object[] { f });

    /// <summary>What:  one function of the port gives the answer of the TypeScript for every generated input.
    /// Why:   the recordings reach a part of the branches only; a wrong branch would stay silent without this test.
    /// ELI18: We ask the old program many questions. The new program must give the same answers, bit for bit.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    [DynamicData(nameof(Functions))]
    public void Generated_InputsOfOneFunction_SameBits(string function)
    {
        // Arrange
        var failures = new List<string>();
        int n = 0;

        // Act
        try
        {
            foreach (JsonElement c in Cases.Value)
            {
                string f = Name(c);
                if (f == "FireModelOptions.Set") FireModelOptions.SetFireModelOptions(Replay.Bind<FireModelOptionsPatch>(c.GetProperty("a")[0]));
                else if (f == "FireModelOptions.Reset") FireModelOptions.ResetFireModelOptions();
                else if (f == "FuelRef.RegisterFuelCatalogue") Replay.Call(f, c);
                else if (f == function)
                {
                    n++;
                    if (Run(f, c) is { } diff) failures.Add($"case {n}: {diff}");
                }
            }
        }
        finally
        {
            FireModelOptions.ResetFireModelOptions();
            FuelRef.RegisterFuelCatalogue(null);
        }

        // Assert
        TestContext.WriteLine($"{function}: {n} cases, {failures.Count} different");
        Assert.IsEmpty(failures, string.Join("\n", failures.Take(5)));
    }

    static string? Run(string f, JsonElement c)
    {
        var diffs = new List<string>();
        JsonElement A(int i) => c.GetProperty("a")[i];
        JsonElement R() => c.GetProperty("r");
        void Members(JsonElement expected, object actual)
        {
            foreach (JsonProperty p in expected.EnumerateObject())
                Replay.Compare(p.Value, actual.GetType().GetProperty(char.ToUpperInvariant(p.Name[0]) + p.Name[1..])!.GetValue(actual), p.Name, diffs);
        }
        switch (f)
        {
            case "FireModelParams":
                Replay.Compare(R(), typeof(FireModelParams), "FIRE_MODEL_PARAMS", diffs);
                break;
            case "DefaultFireModelOptions":
                Replay.Compare(R(), FireModelOptions.Default(), "options", diffs);
                break;
            case "Kernel.BuildKernelCache":
                Members(R(), Kernel.BuildKernelCache(Replay.Bind<CellFuelParams[]>(A(0))));
                break;
            case "Kernel.HeadRosKernelCached":
            {
                KernelCellCache cache = Kernel.BuildKernelCache(Replay.Bind<CellFuelParams[]>(A(0)));
                HeadKernelOut o = Kernel.CreateHeadKernelOut();
                foreach (JsonElement call in A(1).EnumerateArray())
                {
                    double D(string name) => Replay.Number(call.GetProperty(name));
                    Kernel.HeadRosKernelCached(cache, call.GetProperty("k").GetInt32(), D("u"), D("m"), D("fa"), o);
                    Replay.Compare(call.GetProperty("out"), o, $"cell {call.GetProperty("k")}", diffs);
                }
                break;
            }
            case "SpreadParams.Resolve":
            {
                SpreadParams p = c.GetProperty("a").GetArrayLength() == 0
                    ? SpreadParams.ResolveSpreadParams()
                    : SpreadParams.ResolveSpreadParams(o => Replay.BindInto(A(0), o));
                Replay.Compare(R(), p, "params", diffs);
                break;
            }
            case "DistanceTransform.Compute":
            {
                int nx = A(0).GetInt32(), ny = A(1).GetInt32();
                int[] mask = Replay.Bind<int[]>(A(2));
                var @out = new float[nx * ny];
                new DistanceTransform(nx, ny).Compute(k => mask[k] == 1, Replay.Number(A(3)), @out);
                Replay.Compare(R(), @out, "out", diffs);
                break;
            }
            case "Geometry.LabelComponents4":
            {
                int nx = A(0).GetInt32(), ny = A(1).GetInt32();
                int[] cells = Replay.Bind<int[]>(A(2)), mask = Replay.Bind<int[]>(A(3));
                var labels = new int[nx * ny];
                int count = Geometry.LabelComponents4(nx, ny, cells, cells.Length, k => mask[k] == 1, labels, new int[nx * ny]);
                Replay.Compare(R(), count, "count", diffs);
                Replay.Compare(c.GetProperty("z").GetProperty("labels"), labels, "labels", diffs);
                break;
            }
            case "FuelCache":
            {
                var cache = new FuelCache(A(0).GetInt32());
                CellFuelParams[] cells = Replay.Bind<CellFuelParams[]>(A(1));
                for (int k = 0; k < cells.Length; k++) cache.Store(k, cells[k]);
                Members(R(), cache);
                int q = 0;
                foreach (JsonElement expected in c.GetProperty("z").GetProperty("loaded").EnumerateArray())
                {
                    CellFuelParams @out = Replay.Bind<CellFuelParams>(A(2));
                    Replay.Compare(expected, cache.Load(q, @out), $"load({q++})", diffs);
                }
                break;
            }
            case "StateRegistry":
                Registry(c, diffs);
                break;
            case "LevelSetCore":
                LevelSet(c, diffs);
                break;
            default:
                return Replay.Call(f, c);
        }
        return diffs.Count == 0 ? null : $"{f}: {string.Join("; ", diffs.Take(4))}";
    }

    static void Registry(JsonElement c, List<string> diffs)
    {
        JsonElement before = c.GetProperty("a")[0], later = c.GetProperty("a")[2];
        float[] a = Replay.Bind<float[]>(before.GetProperty("a"));
        double[] b = Replay.Bind<double[]>(before.GetProperty("b"));
        int[] ci = Replay.Bind<int[]>(before.GetProperty("c"));
        byte[] d = Replay.Bind<byte[]>(before.GetProperty("d"));
        ushort[] e = Replay.Bind<ushort[]>(before.GetProperty("e"));
        var registry = new StateRegistry();
        registry.Touched("a", a, -1f);
        registry.Full("b", b);
        registry.Touched("c", ci, 7);
        registry.Touched("d", d, (byte)255);
        registry.Full("e", e);
        byte[] flags = Replay.Bind<byte[]>(c.GetProperty("a")[1]);
        PackedState packed = registry.Pack(flags);
        JsonElement r = c.GetProperty("r");
        Replay.Compare(r.GetProperty("touched"), packed.Touched, "touched", diffs);
        foreach (JsonProperty p in r.GetProperty("arrays").EnumerateObject()) Replay.Compare(p.Value, packed.Arrays[p.Name], p.Name, diffs);
        Replay.Bind<float[]>(later.GetProperty("a")).CopyTo(a, 0);
        Replay.Bind<double[]>(later.GetProperty("b")).CopyTo(b, 0);
        Replay.Bind<int[]>(later.GetProperty("c")).CopyTo(ci, 0);
        Replay.Bind<byte[]>(later.GetProperty("d")).CopyTo(d, 0);
        Replay.Bind<ushort[]>(later.GetProperty("e")).CopyTo(e, 0);
        var restored = new byte[flags.Length];
        Array.Fill(restored, (byte)1);
        registry.Unpack(packed, restored);
        JsonElement z = c.GetProperty("z");
        Replay.Compare(z.GetProperty("restored"), restored, "restored", diffs);
        JsonElement after = z.GetProperty("after");
        Replay.Compare(after.GetProperty("a"), a, "a", diffs);
        Replay.Compare(after.GetProperty("b"), b, "b", diffs);
        Replay.Compare(after.GetProperty("c"), ci, "c", diffs);
        Replay.Compare(after.GetProperty("d"), d, "d", diffs);
        Replay.Compare(after.GetProperty("e"), e, "e", diffs);
    }

    static void LevelSet(JsonElement c, List<string> diffs)
    {
        JsonElement grid = c.GetProperty("a")[0], speeds = c.GetProperty("a")[2];
        var spec = new GridSpec
        {
            Nx = grid.GetProperty("nx").GetInt32(), Ny = grid.GetProperty("ny").GetInt32(), CellSize = Replay.Number(grid.GetProperty("cellSize")),
            X0 = 0, Y0 = 0, Origin = default!,
        };
        SpreadParams p = SpreadParams.ResolveSpreadParams(o => Replay.BindInto(c.GetProperty("a")[1], o.LevelSet));
        var ls = new LevelSetCore(spec, p.LevelSet) { Lazy = false };
        void Fill(string name, float[] target) => Replay.Bind<float[]>(speeds.GetProperty(name)).CopyTo(target, 0);
        Fill("sA2", ls.SA2);
        Fill("sB2", ls.SB2);
        Fill("sC", ls.SC);
        Fill("sEx", ls.SEx);
        Fill("sEy", ls.SEy);
        Fill("sVls", ls.SVls);
        Fill("sJun", ls.SJun);
        Fill("sTx", ls.STx);
        Fill("sTy", ls.STy);
        Fill("sBurnt", ls.SBurnt);
        Array.Fill(ls.PrepStamp, ls.Stamp);
        int q = 0;
        foreach (JsonElement op in c.GetProperty("a")[3].EnumerateArray())
        {
            double D(string name) => Replay.Number(op.GetProperty(name));
            int K() => op.GetProperty("k").GetInt32();
            q++;
            switch (op.GetProperty("op").GetString())
            {
                case "lowerPhi": Replay.Compare(op.GetProperty("r"), ls.LowerPhi(K(), D("v")), $"op {q} lowerPhi", diffs); break;
                case "commit": ls.CommitInserts(); break;
                case "setPhi": ls.SetPhi(K(), D("v")); break;
                case "reinit": ls.Reinit(); break;
                case "setBand":
                {
                    int[] cells = Replay.Bind<int[]>(op.GetProperty("cells"));
                    ls.SetBand(cells, cells.Length);
                    break;
                }
                case "bound": Replay.Compare(op.GetProperty("r"), ls.Bound(), $"op {q} bound", diffs); break;
                case "advance": Replay.Compare(op.GetProperty("r"), ls.Advance(D("t"), D("dtMax")), $"op {q} advance", diffs); break;
                default: throw new FormatException("unknown op");
            }
        }
        JsonElement r = c.GetProperty("r");
        Replay.Compare(r.GetProperty("phi"), ls.Phi, "phi", diffs);
        Replay.Compare(r.GetProperty("phiS"), ls.PhiS, "phiS", diffs);
        Replay.Compare(r.GetProperty("band"), ls.Band[..ls.BandCount], "band", diffs);
        Replay.Compare(r.GetProperty("inBand"), ls.InBand, "inBand", diffs);
        Replay.Compare(r.GetProperty("touched"), ls.Touched, "touched", diffs);
        Replay.Compare(r.GetProperty("sBurnt"), ls.SBurnt, "sBurnt", diffs);
        Replay.Compare(r.GetProperty("subCount"), ls.SubCount, "subCount", diffs);
        Replay.Compare(r.GetProperty("lastBound"), ls.LastBound, "lastBound", diffs);
    }
}
