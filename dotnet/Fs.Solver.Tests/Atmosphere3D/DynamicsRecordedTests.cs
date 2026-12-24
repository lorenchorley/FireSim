// The operators of src/atmosphere/dynamics.ts against the recorded calls of the TypeScript (raw frames of area A17).
using System.Runtime.InteropServices;
using Fs.Kernel.Air;
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;

namespace Fs.Solver.Tests.Atmosphere3D;

[TestClass]
public sealed class DynamicsRecordedTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>
    /// What:  each recorded call of one operator, run on the recorded inputs, leaves the recorded arrays.
    /// Why:   one float32 sum instead of a double sum changes the air of every later step without any error.
    /// ELI18: C# gets the same numbers as TypeScript. C# must write the same numbers as TypeScript. The test compares each bit.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow("collocate")]
    [DataRow("displacements")]
    [DataRow("advect")]
    [DataRow("smagorinsky")]
    [DataRow("diffuseH")]
    [DataRow("diffuseVLevels")]
    [DataRow("diffuseVW")]
    public void Operator_RecordedCalls_SameBits(string name)
    {
        // Arrange
        var frames = Recorded.Frames($"A17_{name}-*.bin");
        if (frames.Count == 0) Assert.Inconclusive("No recorded frames (set FIX).");
        var failures = new List<string>();
        int arrays = 0;

        foreach (string path in frames)
        {
            var frame = Recorded.Frame(path);
            var args = Recorded.List(frame, "before", "args");
            var after = Recorded.List(frame, "after", "args");

            // Act
            Run(name, args);

            // Assert
            for (int i = 1; i < args.Count; i++)
            {
                if (args[i] is not (float[] or double[])) continue;
                arrays++;
                string? diff = Recorded.Diff(after[i], args[i]);
                if (diff != null) failures.Add($"{Path.GetFileName(path)} argument {i}: {diff}");
            }
        }
        TestContext.WriteLine($"{name}: {frames.Count} frames, {arrays} arrays compared");
        Assert.AreEqual(0, failures.Count, string.Join("\n", failures.Take(10)));
    }

    /// <summary>
    /// What:  the column maps built by ColumnMap are those the recorded diffusion calls received.
    /// Why:   a wrong neighbour column or Jacobian changes the vertical mixing.
    /// ELI18: C# makes a table for each column. The table must be equal to the TypeScript table.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void ColumnMap_GridOfARecordedCall_SameTables()
    {
        // Arrange
        var frames = Recorded.Frames("A17_diffuseVLevels-*.bin");
        if (frames.Count == 0) Assert.Inconclusive("No recorded frames (set FIX).");
        var failures = new List<string>();

        foreach (string path in frames)
        {
            var args = Recorded.List(Recorded.Frame(path), "before", "args");
            var g = Recorded.Grid(args[0]);
            var expected = Recorded.Map(args[4]);
            bool u = expected.PlaneF == (g.Nx + 1) * g.Ny, v = expected.PlaneF == g.Nx * (g.Ny + 1);

            // Act
            var actual = u ? Dynamics.ColumnMap(g, g.Nx + 1, g.Ny, 0.5, 0, g.Ju)
                : v ? Dynamics.ColumnMap(g, g.Nx, g.Ny + 1, 0, 0.5, g.Jv)
                : Dynamics.ColumnMap(g, g.Nx, g.Ny, 0, 0, g.J);

            // Assert
            if (!actual.C0.AsSpan().SequenceEqual(expected.C0) || !actual.C1.AsSpan().SequenceEqual(expected.C1) || Recorded.Diff(expected.InvJ2, actual.InvJ2) != null)
                failures.Add(Path.GetFileName(path));
        }
        Assert.AreEqual(0, failures.Count, string.Join(", ", failures));
    }

    /// <summary>
    /// What:  the advection of a recorded call gives the recorded field on 1, 2 and 4 threads.
    /// Why:   a result that depends on the number of threads cannot be replayed or compared.
    /// ELI18: The computer can use one, two or four workers. The numbers must not change.
    /// </summary>
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(4)]
    public void Advect_ThreadCount_SameBits(int threads)
    {
        // Arrange
        var frames = Recorded.Frames("A17_advect-*.bin");
        if (frames.Count == 0) Assert.Inconclusive("No recorded frames (set FIX).");
        var failures = new List<string>();

        foreach (string path in frames)
        {
            var frame = Recorded.Frame(path);
            var a = Recorded.List(frame, "before", "args");
            var after = Recorded.List(frame, "after", "args");
            var g = Recorded.Grid(a[0]);
            var src2 = a.Count > 12 ? a[12] as float[] : null;
            var dst2 = a.Count > 13 ? a[13] as float[] : null;

            // Act
            new AirAdvect(Dynamics.KernelGrid(g)).Run((float[])a[1]!, (float[])a[2]!, (float[])a[3]!, (float[])a[4]!, (float[])a[5]!,
                Recorded.Int(a[6]), Recorded.Int(a[7]), Recorded.Int(a[8]), Recorded.Num(a[9]), Recorded.Num(a[10]), Recorded.Num(a[11]), src2, dst2, AirExec.ParVec(threads));

            // Assert
            string? diff = Recorded.Diff(after[5], a[5]) ?? (dst2 == null ? null : Recorded.Diff(after[13], dst2));
            if (diff != null) failures.Add($"{Path.GetFileName(path)}: {diff}");
        }
        Assert.AreEqual(0, failures.Count, string.Join("\n", failures));
    }

    private static void Run(string name, List<object?> a)
    {
        var g = Recorded.Grid(a[0]);
        float[] F(int i) => (float[])a[i]!;
        float[]? Opt(int i) => i < a.Count ? a[i] as float[] : null;
        double N(int i) => Recorded.Num(a[i]);
        int I(int i) => Recorded.Int(a[i]);
        switch (name)
        {
            case "collocate":
                Dynamics.Collocate(g, F(1), F(2), F(3), F(4), F(5), F(6), Opt(7), Opt(8), Opt(9), a.Count > 10 ? a[10] as double[] : null);
                break;
            case "displacements":
                Dynamics.Displacements(g, F(1), F(2), F(3), N(4), F(5), F(6), F(7));
                break;
            case "advect":
                Dynamics.Advect(g, F(1), F(2), F(3), F(4), F(5), I(6), I(7), I(8), N(9), N(10), N(11), Opt(12), Opt(13));
                break;
            case "smagorinsky":
                Dynamics.Smagorinsky(g, N(1), F(2), F(3), F(4), F(5), F(6), F(7), F(8), F(9), F(10), F(11), F(12), F(13), F(14), F(15));
                break;
            case "diffuseH":
                Dynamics.DiffuseH(g, N(1), F(2), F(3), F(4), I(5), I(6), I(7), N(8), N(9), N(10));
                break;
            case "diffuseVLevels":
                Dynamics.DiffuseVLevels(g, N(1), F(2), F(3), Recorded.Map(a[4]), (double[])a[5]!, (double[])a[6]!);
                break;
            case "diffuseVW":
                Dynamics.DiffuseVW(g, N(1), F(2), F(3), (double[])a[4]!, (double[])a[5]!);
                break;
        }
    }
}
