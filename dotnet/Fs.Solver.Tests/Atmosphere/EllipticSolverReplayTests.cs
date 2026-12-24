// The elliptic solver against the calls recorded from the TypeScript.
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.Air;

[TestClass]
public class EllipticSolverReplayTests
{
    static string? Named(string array, string? diff) => diff == null ? null : $"{array} {diff}";

    /// <summary>The gradient and the divergence are recorded without the solver's masks: every configuration that the scenario built is a candidate.</summary>
    static List<EllipticSolver> Built(AtmosGrid g, string scenario)
        => [.. AirSamples.Frames(scenario, "A13/EllipticSolver.solve").Concat(AirSamples.Frames(scenario, "A13/EllipticSolver.pcg")).Select(f => Solver(g, f))];

    static EllipticSolver Solver(AtmosGrid g, RawFrame f)
    {
        var s = f.State!;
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
            EllipticSolver solver = Solver(g, f);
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
            EllipticSolver solver = Solver(g, f);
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
        List<EllipticSolver> built = Built(g, scenario);
        foreach (RawFrame f in AirSamples.Frames(scenario, "A13/EllipticSolver.gradient"))
        {
            var expected = (OrderedDictionary<string, object?>)f.Result!;

            // Act
            var diffs = built.Select(solver =>
            {
                var (gu, gv, gw) = solver.Gradient((double[])f.Args[0]!);
                return Named("gu", Exact.Diff(expected["gu"], gu)) ?? Named("gv", Exact.Diff(expected["gv"], gv)) ?? Named("gw", Exact.Diff(expected["gw"], gw));
            }).ToList();

            // Assert
            Assert.IsTrue(diffs.Contains(null), $"{f}: {string.Join("; ", diffs.Distinct())}");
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
        List<EllipticSolver> built = Built(g, scenario);
        foreach (RawFrame f in AirSamples.Frames(scenario, "A13/EllipticSolver.divergence"))
        {
            var a = f.Args;
            double scaleU = a.Count > 4 && a[4] is double su ? su : 1;
            double scaleW = a.Count > 5 && a[5] is double sw ? sw : 1;

            // Act
            var diffs = built.Select(solver =>
            {
                var output = (double[])((double[])a[3]!).Clone();
                if (a[0] is float[] u) solver.Divergence(u, (float[])a[1]!, (float[])a[2]!, output, scaleU, scaleW);
                else solver.Divergence((double[])a[0]!, (double[])a[1]!, (double[])a[2]!, output, scaleU, scaleW);
                return Exact.Diff(f.ArgsAfter[3], output);
            }).ToList();

            // Assert
            Assert.IsTrue(diffs.Contains(null), $"{f}: {string.Join("; ", diffs.Distinct())}");
        }
    }
}
