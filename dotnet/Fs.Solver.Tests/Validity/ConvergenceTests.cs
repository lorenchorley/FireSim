// The same fire with a smaller step, finer cells or another air: src/sim/validation/convergence.test.ts and studies/simulation-validity/tiers, with
// the marks of passMarks.json. To agree is not to be right: the marks only ask that the numerics do not use up the whole error that is allowed.
using System.Text.Json;
using Fs.Scenario;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Tests.SimRuns;
using Fs.Solver.Tests.Studies;
using static Fs.Solver.Tests.Validity.ValidityKit;

namespace Fs.Solver.Tests.Validity;

[TestClass]
public sealed class ConvergenceTests
{
    static readonly Dictionary<string, (double X, double Y, int Hours)> Sites = new() { ["katoomba"] = (-2170, 900, 3), ["warrumbungles"] = (-1500, 1000, 2) };

    /// <summary>Burnt area (ha) after one hour on seeded ground, with cells of this size and no step longer than this (0: automatic).</summary>
    static double Area(int seed, double cell, double step)
    {
        DrawnCase c = DrawnCase.Draw(seed, Extent, 15, 35);
        return RunOf(On(c) with { Cell = cell, Options = o => o.MaxStepS = step }).AreaHa;
    }

    /// <summary>The same at a bundled site, 6 km wide. The cells of 10 m are those of the finest desktop detail, with nothing else of it.</summary>
    static double Area(string site, double cell, double step)
    {
        ScenarioData s = DemoScenarios.Demo(site: site, startCivil: (2025, 12, 20, 14), duration: 4 * Hour, extent: 6000, tier: TierRequest.Fast,
            options: new SimOptionsPatch { FireCellSize = cell, Embers = false, Seed = 1, MaxStepS = step, DesktopDetail = cell == 10 ? DesktopDetailLevel.Finest : null });
        Assert.AreEqual(cell, s.Terrain.Grid.CellSize);
        var (x, y, _) = Sites[site];
        ScenarioData lit = DemoScenarios.WithIgnitions(s, [SimRuns.Scenarios.PointIgnition("a", x, y, 0, 60)], o => o.DesktopDetail = null);
        return Watched.Run(new Synth { Given = lit }, Hour, 600).Sim.Stats().BurntAreaHa;
    }

    static double Area(object place, double cell, double step) => place is int seed ? Area(seed, cell, step) : Area((string)place, cell, step);

    /// <summary>
    /// What:  the burnt area after one hour with steps of 5 s and 2 s, against the automatic step, to 10 %, on seeded ground and at the bundled sites.
    ///        Seed 601 at 2 s is the known finding F2 of the TypeScript (10.4 %): the test holds it, and fails on the day that it comes inside the mark.
    /// Why:   a step that is too long would change the size of the fire, and a person would read an error of the numbers as fire behaviour.
    /// ELI18: We take smaller steps in time. The fire must stay about the same size.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(601)]
    [DataRow(602)]
    [DataRow(603)]
    [DataRow(604)]
    [DataRow("katoomba")]
    [DataRow("warrumbungles")]
    public void Advance_ShorterSteps_KeepTheSizeOfTheFire(object place)
    {
        // Arrange
        double band = Mark("stepConvergence", "bandFraction").GetDouble();

        // Act
        double automatic = Area(place, 30, 0), five = Area(place, 30, 5), two = Area(place, 30, 2);
        double[] outside = [.. new[] { five, two }.Where(a => Math.Abs(a / automatic - 1) > band)];
        Record($"P-stepConvergence {place}", new { automaticHa = automatic, fiveHa = five, twoHa = two });

        // Assert
        CollectionAssert.AreEqual(place is 601 ? new[] { two } : [], outside, $"{automatic} ha, {five} ha at 5 s, {two} ha at 2 s");
    }

    /// <summary>
    /// What:  the burnt area after one hour with cells of 30 and 20 m, against cells of 10 m, to 35 %, and 20 m not farther from it than 30 m.
    /// Why:   the size of a cell could decide the size of the fire, and the choice of detail would teach something false.
    /// ELI18: We use smaller squares. The fire must stay about the same size.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(601)]
    [DataRow(602)]
    [DataRow(603)]
    [DataRow(604)]
    [DataRow("katoomba")]
    [DataRow("warrumbungles")]
    public void Advance_FinerCells_KeepTheSizeOfTheFire(object place)
    {
        // Arrange
        double band = Mark("gridConvergence", "bandFraction").GetDouble();

        // Act
        double coarse = Area(place, 30, 0), middle = Area(place, 20, 0), fine = Area(place, 10, 0);
        Record($"P-gridConvergence {place}", new { at30 = coarse, at20 = middle, at10 = fine });

        // Assert
        string got = $"{coarse} ha at 30 m, {middle} ha at 20 m, {fine} ha at 10 m";
        Assert.IsTrue(Math.Abs(coarse / fine - 1) <= band && Math.Abs(middle / fine - 1) <= band, got);
        Assert.IsLessThanOrEqualTo(Math.Abs(coarse - fine), Math.Abs(middle - fine), got);
    }

    /// <summary>One row of the tier study: the burnt area (ha) at each hour, and the blocks of 60 m of which half has burnt at the end.</summary>
    static (double[] AreaHa, bool[] Blocks) Row(string site, string row, bool embers)
    {
        var (x, y, hours) = Sites[site];
        double cell = row[1] == '3' ? 30 : 20;
        QualityTier tier = row[0] switch { 'F' => QualityTier.Fast, 'S' => QualityTier.Standard, _ => QualityTier.High };
        var options = new SimOptionsPatch { FireCellSize = cell, Embers = embers, Seed = 1, SnapshotInterval = 60 };
        // The air of the High tier over cells of 30 m, which the builder does not make by itself.
        bool airOnly = row == "H30";
        if (airOnly) (options.AtmosCellSize, options.AtmosLevels, options.AtmosDz1) = (100, 24, 25);
        ScenarioData s = DemoScenarios.Demo(site: site, startCivil: (2025, 12, 20, 14), duration: 4 * Hour, extent: 6000, tier: airOnly ? TierRequest.Standard : Enum.Parse<TierRequest>(tier.ToString()), options: options);
        Simulation sim = new Synth { Given = DemoScenarios.WithIgnitions(s, [SimRuns.Scenarios.PointIgnition("a", x, y, 0, 60)]), Tier = tier }.Start();
        var area = new List<double>();
        float[] arrival = [];
        for (int h = 1; h <= hours; h++)
        {
            sim.Advance(h * Hour);
            arrival = sim.StateView().Fire.ArrivalTime;
            area.Add(arrival.Count(t => t <= h * Hour) * cell * cell / 1e4);
        }
        int nx = sim.Terrain.Grid.Nx, per = (int)(60 / cell), n = nx / per;
        var burnt = new int[n * n];
        for (int k = 0; k < arrival.Length; k++)
            if (float.IsFinite(arrival[k])) burnt[k / nx / per * n + k % nx / per]++;
        return ([.. area], [.. burnt.Select(c => 2 * c >= per * per)]);
    }

    static readonly Dictionary<string, (double[] AreaHa, bool[] Blocks)> Rows = [];

    static (double[] AreaHa, bool[] Blocks) Known(string site, string row, bool embers)
    {
        string key = $"{site} {row} {embers}";
        lock (Rows) return Rows.TryGetValue(key, out var r) ? r : Rows[key] = Row(site, row, embers);
    }

    /// <summary>
    /// What:  the 3-D tiers against the Fast tier at a bundled site: the burnt area at each hour to 35 %, and 80 % of the burnt blocks of 60 m in both
    ///        (FS_TIERS=1). Four of the twelve comparisons missed the mark in the TypeScript, and are held as known misses: a test fails on the day that
    ///        its comparison changes side.
    /// Why:   the level of detail could change what the fire teaches, and nobody would know by how much.
    /// ELI18: We run the same fire with a simple and with a full air model. We compare the burnt ground.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow("katoomba", "S30", false, true)]
    [DataRow("katoomba", "H30", false, true)]
    [DataRow("katoomba", "H20", false, false)]
    [DataRow("katoomba", "S30", true, false)]
    [DataRow("katoomba", "H30", true, false)]
    [DataRow("katoomba", "H20", true, false)]
    [DataRow("warrumbungles", "S30", false, true)]
    [DataRow("warrumbungles", "H30", false, true)]
    [DataRow("warrumbungles", "H20", false, true)]
    [DataRow("warrumbungles", "S30", true, true)]
    [DataRow("warrumbungles", "H30", true, true)]
    [DataRow("warrumbungles", "H20", true, true)]
    public void Advance_FullerAir_BurnsAboutTheSameGround(string site, string row, bool embers, bool meetsTheMark)
    {
        // Arrange
        if (Environment.GetEnvironmentVariable("FS_TIERS") != "1") Assert.Inconclusive("Long: set FS_TIERS=1.");
        double band = Mark("tiers", "bandFraction").GetDouble(), least = Mark("tiers", "jaccardMin").GetDouble();
        var fast = Known(site, "F30", embers);

        // Act
        var other = Known(site, row, embers);
        double[] ratio = [.. other.AreaHa.Zip(fast.AreaHa, (b, a) => b / a)];
        double both = fast.Blocks.Zip(other.Blocks).Count(p => p.First && p.Second), either = fast.Blocks.Zip(other.Blocks).Count(p => p.First || p.Second);
        Record($"tiers {site} {row} {(embers ? "embers" : "noembers")}", new { fastHa = fast.AreaHa, areaHa = other.AreaHa, ratio, overlap = both / either });

        // Assert
        Assert.AreEqual(meetsTheMark, ratio.All(r => Math.Abs(r - 1) <= band) && both / either >= least, $"ratios {string.Join(' ', ratio)}, overlap {both / either}");
    }
}
