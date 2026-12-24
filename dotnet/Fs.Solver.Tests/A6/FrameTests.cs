// The raw frames of area A6 (dotnet/ts-export/probes): the whole state before and after one call of the TypeScript.
// Only the full recordings in FIX hold them.
using Fs.Solver.Core;
using System.Buffers.Binary;
using System.Text.Json;
using Fs.Kernel.LevelSet;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Tests.A5;
using LevelSetCore = Fs.Solver.Fire.Spread.LevelSetCore;

namespace Fs.Solver.Tests.A6;

[TestClass]
public sealed class FrameTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>One frame: u32 header length, JSON header, zeros up to a multiple of 8, array bytes.</summary>
    sealed class Frame
    {
        readonly byte[] _bytes;
        readonly int _body;
        public JsonElement Root { get; }

        public Frame(string path)
        {
            _bytes = File.ReadAllBytes(path);
            int header = (int)BinaryPrimitives.ReadUInt32LittleEndian(_bytes);
            _body = (4 + header + 7) / 8 * 8;
            using JsonDocument doc = JsonDocument.Parse(_bytes.AsMemory(4, header));
            Root = doc.RootElement.Clone();
        }

        public T[] Array<T>(JsonElement ta) where T : unmanaged
        {
            var a = new T[ta.GetProperty("n").GetInt32()];
            Span<byte> bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan());
            _bytes.AsSpan(_body + ta.GetProperty("o").GetInt32(), bytes.Length).CopyTo(bytes);
            return a;
        }
    }

    static List<string> Files(string probe)
    {
        string? fix = Environment.GetEnvironmentVariable("FIX");
        if (string.IsNullOrEmpty(fix) || !Directory.Exists(fix)) return [];
        return [.. Directory.EnumerateFiles(fix, $"A6_{probe}-*.bin", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
    }

    static void RequireFrames(List<string> files)
    {
        if (files.Count == 0) Assert.Inconclusive("The raw frames are in the full recordings only (FIX).");
    }

    static bool SameBytes<T>(T[] a, T[] b) where T : unmanaged =>
        System.Runtime.InteropServices.MemoryMarshal.AsBytes(a.AsSpan()).SequenceEqual(System.Runtime.InteropServices.MemoryMarshal.AsBytes(b.AsSpan()));

    static void Same<T>(Frame f, JsonElement state, string name, T[] actual, List<string> diffs) where T : unmanaged
    {
        T[] expected = f.Array<T>(state.GetProperty(name));
        if (SameBytes(expected, actual)) return;
        int i = 0;
        while (i < expected.Length && i < actual.Length && EqualityComparer<T>.Default.Equals(expected[i], actual[i])) i++;
        diffs.Add($"{name}[{i}]: TS {(i < expected.Length ? expected[i] : default)}, C# {(i < actual.Length ? actual[i] : default)}");
    }

    /// <summary>The core of a frame with the state before the call.</summary>
    static LevelSetCore Load(Frame f)
    {
        JsonElement s = f.Root.GetProperty("before").GetProperty("state");
        var grid = new GridSpec
        {
            Nx = s.GetProperty("nx").GetInt32(), Ny = s.GetProperty("ny").GetInt32(), CellSize = s.GetProperty("h").GetDouble(), X0 = 0, Y0 = 0, Origin = default!,
        };
        var ls = new LevelSetCore(grid);
        void Copy<T>(string name, T[] target) where T : unmanaged => f.Array<T>(s.GetProperty(name)).CopyTo(target, 0);
        Copy("phi", ls.Phi);
        Copy("phiS", ls.PhiS);
        Copy("sA2", ls.SA2);
        Copy("sB2", ls.SB2);
        Copy("sC", ls.SC);
        Copy("sEx", ls.SEx);
        Copy("sEy", ls.SEy);
        Copy("sVls", ls.SVls);
        Copy("sJun", ls.SJun);
        Copy("sBurnt", ls.SBurnt);
        Copy("sTx", ls.STx);
        Copy("sTy", ls.STy);
        Copy("prepStamp", ls.PrepStamp);
        Copy("band", ls.Band);
        Copy("inBand", ls.InBand);
        Copy("touched", ls.Touched);
        ls.BandCount = s.GetProperty("bandCount").GetInt32();
        ls.Stamp = s.GetProperty("stamp").GetInt32();
        ls.SubCount = s.GetProperty("subCount").GetInt32();
        ls.LastBound = Replay.Number(s.GetProperty("lastBound"));
        ls.Lazy = s.GetProperty("lazy").GetBoolean();
        Assert.AreEqual(0, s.GetProperty("pendingCount").GetInt32(), "a frame with queued cells is not supported");
        return ls;
    }

    static void Compare(Frame f, LevelSetCore ls, List<string> diffs)
    {
        JsonElement s = f.Root.GetProperty("after").GetProperty("state");
        Same(f, s, "phi", ls.Phi, diffs);
        Same(f, s, "phiS", ls.PhiS, diffs);
        Same(f, s, "sA2", ls.SA2, diffs);
        Same(f, s, "sB2", ls.SB2, diffs);
        Same(f, s, "sC", ls.SC, diffs);
        Same(f, s, "sEx", ls.SEx, diffs);
        Same(f, s, "sEy", ls.SEy, diffs);
        Same(f, s, "sVls", ls.SVls, diffs);
        Same(f, s, "sJun", ls.SJun, diffs);
        Same(f, s, "sBurnt", ls.SBurnt, diffs);
        Same(f, s, "prepStamp", ls.PrepStamp, diffs);
        Same(f, s, "inBand", ls.InBand, diffs);
        Same(f, s, "touched", ls.Touched, diffs);
        int count = s.GetProperty("bandCount").GetInt32();
        if (count != ls.BandCount) diffs.Add($"bandCount: TS {count}, C# {ls.BandCount}");
        else if (!f.Array<int>(s.GetProperty("band")).AsSpan(0, count).SequenceEqual(ls.Band.AsSpan(0, count))) diffs.Add("band list differs");
        if (s.GetProperty("subCount").GetInt32() != ls.SubCount) diffs.Add("subCount differs");
        if (!Replay.SameBits(Replay.Number(s.GetProperty("lastBound")), ls.LastBound)) diffs.Add($"lastBound: C# {ls.LastBound:R}");
    }

    /// <summary>The speed coefficients that the fire model filled during the call, taken from the recorded state after it.</summary>
    sealed class RecordedSpeeds(Frame f, LevelSetCore ls) : ILevelSetHooks
    {
        readonly float[][] _after = [.. new[] { "sA2", "sB2", "sC", "sEx", "sEy", "sVls", "sJun" }.Select(n => f.Array<float>(f.Root.GetProperty("after").GetProperty("state").GetProperty(n)))];

        public void EnsureSpeed(int k)
        {
            float[][] target = [ls.SA2, ls.SB2, ls.SC, ls.SEx, ls.SEy, ls.SVls, ls.SJun];
            for (int i = 0; i < target.Length; i++) target[i][k] = _after[i][k];
            ls.PrepStamp[k] = ls.Stamp;
        }

        public void OnArrival(int k, double tA, double r, double nx, double ny) { }
    }

    /// <summary>What:  the tendencies, the normal speeds and the CFL maximum of a recorded state.
    /// Why:   every sub-step of the front starts with these numbers.
    /// ELI18: For each square near the fire, both programs compute the same speed.</summary>
    [TestMethod]
    [TestCategory("LevelSet")]
    public void Evaluate_RecordedFrames_SameTendencies()
    {
        // Arrange
        List<string> files = Files("LevelSetCore.evaluate");
        RequireFrames(files);
        var diffs = new List<string>();

        // Act
        foreach (string file in files)
        {
            var f = new Frame(file);
            LevelSetCore ls = Load(f);
            ls.Hooks = new RecordedSpeeds(f, ls);
            JsonElement before = f.Root.GetProperty("before").GetProperty("args"), after = f.Root.GetProperty("after").GetProperty("args");
            double[] src = f.Array<double>(before[0]);
            double[]? @out = before[1].ValueKind == JsonValueKind.Null ? null : f.Array<double>(before[1]);
            bool stage1 = before[2].GetBoolean();
            double max = ls.Core.Evaluate(src, @out, stage1, ls.Exec);
            var found = new List<string>();
            if (!Replay.SameBits(max, Replay.Number(f.Root.GetProperty("after").GetProperty("ret")))) found.Add($"maxC: C# {max:R}");
            JsonElement state = f.Root.GetProperty("after").GetProperty("state");
            int count = ls.BandCount;
            if (@out is not null && !SameBytes(f.Array<double>(after[1]).AsSpan(0, count).ToArray(), @out.AsSpan(0, count).ToArray())) found.Add("out differs");
            if (stage1 && @out is not null)
            {
                Same(f, state, "r1", ls.Core.R1, found);
                Same(f, state, "n1x", ls.Core.N1x, found);
                Same(f, state, "n1y", ls.Core.N1y, found);
            }
            Same(f, state, "sC", ls.SC, found);
            Same(f, state, "prepStamp", ls.PrepStamp, found);
            if (found.Count > 0) diffs.Add($"{Path.GetFileName(file)}: {string.Join("; ", found.Take(4))}");
        }

        // Assert
        TestContext.WriteLine($"evaluate: {files.Count} frames, {diffs.Count} different");
        Assert.IsEmpty(diffs, string.Join("\n", diffs));
    }

    /// <summary>What:  one sub-step on a recorded state gives the recorded state and time step.
    /// Why:   the front of the C# solver would differ from the reference from the first step.
    /// ELI18: We give both programs the same map. One step later, the maps must be equal.</summary>
    [TestMethod]
    [TestCategory("LevelSet")]
    public void Advance_RecordedFrames_SameState()
    {
        // Arrange
        List<string> files = Files("LevelSetCore.advance");
        RequireFrames(files);
        var diffs = new List<string>();

        // Act
        foreach (string file in files)
        {
            var f = new Frame(file);
            LevelSetCore ls = Load(f);
            ls.Hooks = new RecordedSpeeds(f, ls);
            JsonElement args = f.Root.GetProperty("before").GetProperty("args");
            double dt = ls.Advance(Replay.Number(args[0]), Replay.Number(args[1]));
            var found = new List<string>();
            if (!Replay.SameBits(dt, Replay.Number(f.Root.GetProperty("after").GetProperty("ret")))) found.Add($"dt: C# {dt:R}");
            Compare(f, ls, found);
            if (found.Count > 0) diffs.Add($"{Path.GetFileName(file)}: {string.Join("; ", found.Take(4))}");
        }

        // Assert
        TestContext.WriteLine($"advance: {files.Count} frames, {diffs.Count} different");
        Assert.IsEmpty(diffs, string.Join("\n", diffs));
    }

    /// <summary>What:  a re-distancing of a recorded state gives the recorded state.
    /// Why:   the distances near the front would drift after ten steps.
    /// ELI18: The program measures the distance to the front again. It must find the same distances.</summary>
    [TestMethod]
    [TestCategory("LevelSet")]
    public void Reinit_RecordedFrames_SameState()
    {
        // Arrange
        List<string> files = Files("LevelSetCore.reinit");
        RequireFrames(files);
        var diffs = new List<string>();

        // Act
        foreach (string file in files)
        {
            var f = new Frame(file);
            LevelSetCore ls = Load(f);
            ls.Reinit();
            var found = new List<string>();
            Compare(f, ls, found);
            if (found.Count > 0) diffs.Add($"{Path.GetFileName(file)}: {string.Join("; ", found.Take(4))}");
        }

        // Assert
        TestContext.WriteLine($"reinit: {files.Count} frames, {diffs.Count} different");
        Assert.IsEmpty(diffs, string.Join("\n", diffs));
    }

    /// <summary>What:  the recorded distance transforms give the recorded distances.
    /// Why:   the distance to the front shown to the user would differ.
    /// ELI18: For each square, the distance to the fire must be equal.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Compute_RecordedFrames_SameDistances()
    {
        // Arrange
        List<string> files = Files("DistanceTransform.compute");
        RequireFrames(files);
        var diffs = new List<string>();

        // Act
        foreach (string file in files)
        {
            var f = new Frame(file);
            JsonElement args = f.Root.GetProperty("after").GetProperty("args");
            float[] expected = f.Array<float>(args[2]);
            // The source mask is a function: the sources are the cells at distance 0.
            int n = (int)Math.Round(Math.Sqrt(expected.Length));
            var @out = new float[expected.Length];
            new DistanceTransform(n, expected.Length / n).Compute(k => expected[k] == 0, Replay.Number(args[1]), @out);
            if (!SameBytes(expected, @out)) diffs.Add(Path.GetFileName(file));
        }

        // Assert
        TestContext.WriteLine($"distance transform: {files.Count} frames, {diffs.Count} different");
        Assert.IsEmpty(diffs, string.Join("\n", diffs));
    }

    /// <summary>What:  the recorded component labellings give the recorded labels and count.
    /// Why:   the lee slope zones would get other numbers.
    /// ELI18: Each group of squares must get the same number.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void LabelComponents4_RecordedFrames_SameLabels()
    {
        // Arrange
        List<string> files = Files("labelComponents4");
        RequireFrames(files);
        var diffs = new List<string>();

        // Act
        foreach (string file in files)
        {
            var f = new Frame(file);
            JsonElement before = f.Root.GetProperty("before").GetProperty("args"), after = f.Root.GetProperty("after").GetProperty("args");
            int nx = before[0].GetInt32(), ny = before[1].GetInt32(), n = before[3].GetInt32();
            int[] cells = f.Array<int>(before[2]);
            int[] labels = f.Array<int>(before[5]);
            int[] expected = f.Array<int>(after[5]);
            // The mask is a function: it is true where the call left a label.
            int count = Geometry.LabelComponents4(nx, ny, cells, n, k => expected[k] != 0, labels, f.Array<int>(before[6]));
            if (count != f.Root.GetProperty("after").GetProperty("ret").GetInt32() || !SameBytes(expected, labels)) diffs.Add(Path.GetFileName(file));
        }

        // Assert
        TestContext.WriteLine($"labelling: {files.Count} frames, {diffs.Count} different");
        Assert.IsEmpty(diffs, string.Join("\n", diffs));
    }
}
