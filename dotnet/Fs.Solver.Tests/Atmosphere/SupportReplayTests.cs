// The shared support of the air (profile tables and the mass-consistent wind) against the recorded calls.
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.AirArea;

[TestClass]
public class SupportReplayTests
{
    static BackgroundProfile Background(object? v) => Codec.Bind<BackgroundProfile>(v);
    static List<ResolvedWindEdit> Edits(object? v) => [.. Codec.Bind<ResolvedWindEdit[]>(v)];
    static float[] Copy(object? v) => (float[])((float[])v!).Clone();

    /// What:  the block average of the fine elevation model on the air columns.
    /// Why:   the air terrain would shift by one cell without any error.
    /// ELI18: The test averages the fine ground heights. It must match the old program.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DynamicData(nameof(AirSamples.Scenarios), typeof(AirSamples))]
    public void BlockAverage_RecordedFrames_GivesTheRecordedSumsAndCounts(string scenario)
    {
        // Arrange
        foreach (RawFrame f in AirSamples.Frames(scenario, "A12/blockAverage"))
        {
            var g = Codec.Bind<GridSpec>(f.Args[0]);
            var hi = Codec.Bind<TerrainHiRes>(f.Args[1]);

            // Act
            var (sum, cnt) = AtmosGrid.BlockAverage(g, hi);

            // Assert
            var expected = (OrderedDictionary<string, object?>)f.Result!;
            Exact.Same(expected["sum"], sum, $"{f} sum");
            Exact.Same(expected["cnt"], cnt, $"{f} cnt");
        }
    }

    /// What:  the kappa tables of one weather stamp.
    /// Why:   the wind that the fire feels is scaled with these tables.
    /// ELI18: The test builds a table of wind ratios. It must match the old program.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DynamicData(nameof(AirSamples.Scenarios), typeof(AirSamples))]
    public void KappaTable_RecordedFrames_GivesTheRecordedTables(string scenario)
    {
        // Arrange
        foreach (RawFrame f in AirSamples.Frames(scenario, "A12/kappaTable"))
        {
            double zMax = f.Args.Count > 2 && f.Args[2] is double z ? z : 400;

            // Act
            KappaTable table = Profile.KappaTable(Background(f.Args[0]), (double[])f.Args[1]!, zMax);

            // Assert
            Exact.Same(f.Result, table, f.ToString());
        }
    }

    /// What:  the first guess of the wind on the faces.
    /// Why:   every later wind starts from this field.
    /// ELI18: The test makes the first rough wind. It must match the old program.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DynamicData(nameof(AirSamples.Scenarios), typeof(AirSamples))]
    public void FirstGuess_RecordedFrames_GivesTheRecordedFaces(string scenario)
    {
        // Arrange
        var mc = new MassConsistentSolver(AirSamples.Grid(scenario));
        foreach (RawFrame f in AirSamples.Frames(scenario, "A12/MassConsistentSolver.firstGuess"))
        {
            float[] u = Copy(f.Args[2]), v = Copy(f.Args[3]), w = Copy(f.Args[4]);

            // Act
            mc.FirstGuess(Background(f.Args[0]), Edits(f.Args[1]), u, v, w);

            // Assert
            Exact.Same(f.ArgsAfter[2], u, $"{f} u");
            Exact.Same(f.ArgsAfter[3], v, $"{f} v");
            Exact.Same(f.ArgsAfter[4], w, $"{f} w");
        }
    }

    /// What:  the whole mass-consistent solve of one weather stamp.
    /// Why:   it is the background wind of both atmospheres.
    /// ELI18: The test computes the wind over the hills. It must match the old program.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DynamicData(nameof(AirSamples.Scenarios), typeof(AirSamples))]
    public void Solve_RecordedFrames_GivesTheRecordedBackgroundWind(string scenario)
    {
        // Arrange
        var mc = new MassConsistentSolver(AirSamples.Grid(scenario));
        foreach (RawFrame f in AirSamples.Frames(scenario, "A12/MassConsistentSolver.solve"))
        {
            double[]? warm = f.Args.Count > 2 ? f.Args[2] as double[] : null;

            // Act
            BgWind bg = mc.Solve(Background(f.Args[0]), Edits(f.Args[1]), warm);

            // Assert
            Exact.Same(f.Result, bg, f.ToString());
        }
    }
}
