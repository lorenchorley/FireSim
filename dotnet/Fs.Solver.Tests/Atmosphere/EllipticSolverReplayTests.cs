// The elliptic solver against the calls recorded from the TypeScript.
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.AirArea;

[TestClass]
public class EllipticSolverReplayTests
{
    static EllipticSolver Solver(AtmosGrid g, OrderedDictionary<string, object?> s)
    {
        return new EllipticSolver(g, AirSamples.Number(s["Rh"]), AirSamples.Number(s["Rv"]), Codec.Bind<BoundaryMasks>(s["masks"]));
    }

    /// What:  Solve on every recorded frame, with the potential and the result compared bit for bit.
    /// Why:   a changed sum order in the multigrid changes the wind of every run and nothing else shows it.
    /// ELI18: The test gives the solver the same input as the old program. The answer must be the same.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DynamicData(nameof(AirSamples.Scenarios), typeof(AirSamples))]
    public void Solve_RecordedFrames_GivesTheRecordedPotentialAndResult(string scenario)
    {
        // Arrange
        AtmosGrid g = AirSamples.Grid(scenario);
        foreach (RawFrame f in AirSamples.Frames(scenario, "A13/EllipticSolver.solve"))
        {
            EllipticSolver solver = Solver(g, f.State!);
            var phi = (double[])((double[])f.Args[0]!).Clone();

            // Act
            SolveResult result = solver.Solve(phi, (double[])f.Args[1]!, Codec.Bind<SolveOptions>(f.Args[2]));

            // Assert
            Exact.Same(f.ArgsAfter[0], phi, $"{f} phi");
            Exact.Same(f.Result, result, $"{f} result");
        }
    }

    /// What:  the conjugate gradient fallback on every recorded frame.
    /// Why:   it runs only when the V-cycle converges badly, so a fault in it stays unseen in most runs.
    /// ELI18: The test gives the second method the same input. The answer must be the same.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DynamicData(nameof(AirSamples.Scenarios), typeof(AirSamples))]
    public void Pcg_RecordedFrames_GivesTheRecordedPotentialAndResult(string scenario)
    {
        // Arrange
        AtmosGrid g = AirSamples.Grid(scenario);
        foreach (RawFrame f in AirSamples.Frames(scenario, "A13/EllipticSolver.pcg"))
        {
            EllipticSolver solver = Solver(g, f.State!);
            var phi = (double[])((double[])f.Args[0]!).Clone();
            var a = f.Args;

            // Act
            SolveResult result = solver.Pcg(phi, (double[])a[1]!, AirSamples.Number(a[2]), AirSamples.Number(a[3]),
                FsConv.ToInt32(AirSamples.Number(a[4])), FsConv.ToInt32(AirSamples.Number(a[5])), AirSamples.Number(a[6]));

            // Assert
            Exact.Same(f.ArgsAfter[0], phi, $"{f} phi");
            Exact.Same(f.Result, result, $"{f} result");
        }
    }

    /// <summary>The first face that is neither the value of an active boundary face nor the zero of an inactive one; null when none.</summary>
    static string? FirstOutside(double[] recorded, double[] active, double[] inactive)
    {
        if (recorded.Length != active.Length) return $"{recorded.Length} elements, actual {active.Length}";
        for (int q = 0; q < recorded.Length; q++)
        {
            long r = BitConverter.DoubleToInt64Bits(recorded[q]);
            if (r != BitConverter.DoubleToInt64Bits(active[q]) && r != BitConverter.DoubleToInt64Bits(inactive[q]))
                return $"face {q}: expected {recorded[q]:R}, actual {active[q]:R} or {inactive[q]:R}";
        }
        return null;
    }

    /// What:  the face gradient of a potential on every recorded frame.
    /// Why:   a wrong metric term bends the wind over slopes without any error.
    /// ELI18: The test computes the slope of a field. It must match the old program.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DynamicData(nameof(AirSamples.Scenarios), typeof(AirSamples))]
    public void Gradient_RecordedFrames_GivesTheRecordedFaces(string scenario)
    {
        // Arrange
        AtmosGrid g = AirSamples.Grid(scenario);
        // The masks of a gradient call are not recorded and only change boundary faces: each one is active or inactive.
        var all = new EllipticSolver(g, 1, 1, EllipticSolver.AllLateralActive(g, true));
        var none = new EllipticSolver(g, 1, 1, new BoundaryMasks { ActiveU = new byte[g.NU], ActiveV = new byte[g.NV], TopActive = false });
        foreach (RawFrame f in AirSamples.Frames(scenario, "A13/EllipticSolver.gradient"))
        {
            var expected = (OrderedDictionary<string, object?>)f.Result!;
            var phi = (double[])f.Args[0]!;

            // Act
            var (au, av, aw) = all.Gradient(phi);
            var (iu, iv, iw) = none.Gradient(phi);

            // Assert
            Assert.IsNull(FirstOutside((double[])expected["gu"]!, au, iu), $"{f} gu");
            Assert.IsNull(FirstOutside((double[])expected["gv"]!, av, iv), $"{f} gv");
            Assert.IsNull(FirstOutside((double[])expected["gw"]!, aw, iw), $"{f} gw");
        }
    }

    /// What:  the divergence of a face wind on every recorded frame.
    /// Why:   the solver would remove the wrong divergence and leave air that appears from nowhere.
    /// ELI18: The test measures how much air leaves each box. It must match the old program.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DynamicData(nameof(AirSamples.Scenarios), typeof(AirSamples))]
    public void Divergence_RecordedFrames_GivesTheRecordedField(string scenario)
    {
        // Arrange
        AtmosGrid g = AirSamples.Grid(scenario);
        var solver = new EllipticSolver(g, 1, 1, EllipticSolver.AllLateralActive(g, true)); // the divergence reads no mask
        foreach (RawFrame f in AirSamples.Frames(scenario, "A13/EllipticSolver.divergence"))
        {
            var a = f.Args;
            var output = (double[])((double[])a[3]!).Clone();
            double scaleU = a.Count > 4 && a[4] is double su ? su : 1;
            double scaleW = a.Count > 5 && a[5] is double sw ? sw : 1;

            // Act
            if (a[0] is float[] u) solver.Divergence(u, (float[])a[1]!, (float[])a[2]!, output, scaleU, scaleW);
            else solver.Divergence((double[])a[0]!, (double[])a[1]!, (double[])a[2]!, output, scaleU, scaleW);

            // Assert
            Exact.Same(f.ArgsAfter[3], output, $"{f} out");
        }
    }
}
