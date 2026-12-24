// src/sim/headFireCap.test.ts: the speeds, intensities and factors shown at the cells an ignition set alight stay at
// the speed limit of the solver.
using System.Reflection;
using Fs.Explain;
using Fs.Kernel;
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Sim;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.SimRuns;

[TestClass]
public sealed class HeadFireCapTests
{
    static readonly double Cap = SpreadParams.Default.LevelSet.RosMaxMs;

    /// <summary>Dry heath on a 35 degree slope rising east, a strong west wind, a line lit along the contour.</summary>
    static ScenarioData Steep()
    {
        ScenarioData s = Scenarios.Synthetic(
            [new Ignition { Id = "l", Kind = IgnitionKind.Line, Points = [(-300, -200), (-300, 200)], Time = 0, Origin = IgnitionOrigin.Observed }],
            extent: 900, embers: false, seed: 3);
        GridSpec grid = s.Terrain.Grid;
        double tan = FsMath.Tan((35 * Math.PI) / 180);
        var z = new float[grid.Nx * grid.Ny];
        for (int j = 0; j < grid.Ny; j++)
            for (int i = 0; i < grid.Nx; i++) z[j * grid.Nx + i] = (float)(800 + tan * (grid.X0 + i * 30));
        s.Terrain = Analysis.BuildTerrain(grid, z, "synthetic");
        Array.Fill(s.Fuel.Type, (byte)FuelType.Heath);
        foreach (WeatherHour h in s.Weather.Hours) h.WindSpeed10 = 80 / 3.6;
        s.Weather.DroughtFactor = 10;
        s.Duration = 600;
        s.Options.Coupling = 0;
        s.Options.MaxEmbers = 2000;
        return s;
    }

    sealed record Run(Simulation Sim, List<SimSnapshot> Snaps, FireField Field, int Lit, double X, double Y, GridSpec Grid);

    static readonly Lazy<Run> Lit = new(() =>
    {
        ScenarioData scenario = Steep();
        var snaps = new List<SimSnapshot>();
        var sim = new Simulation(scenario, new SimulationOptions
        {
            Tier = TierRequest.Fast,
            TestHooks = new SimulationTestHooks { Moisture = (field, _, _) => Array.Fill(field, 4f) },
            Hooks = new SimulationHooks { Snapshot = snaps.Add },
            ExplainFactory = InsightEngine.Create,
        });
        sim.SpinUp();
        for (double t = 60; t <= 300; t += 60) sim.Advance(t);
        var fire = (FireSpreadModel)typeof(Simulation).GetField("_fire", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(sim)!;
        int lit = Array.FindIndex(fire.Field.Ros, r => r > Cap);
        GridSpec g = scenario.Terrain.Grid;
        return new Run(sim, snaps, fire.Field, lit, g.X0 + (lit % g.Nx) * g.CellSize, g.Y0 + (lit / g.Nx) * g.CellSize, g);
    });

    /// <summary>
    /// What:  in this scenario the solver stores a rate above the limit at a cell that the ignition set alight.
    /// Why:   the other tests here would pass without testing anything.
    /// ELI18: The other tests need a very fast fire. This test makes sure that the fire is fast enough.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_LineLitOnSteepGround_StoresARateAboveTheLimit()
    {
        // Arrange
        Run run = Lit.Value;

        // Act
        int[] over = Enumerable.Range(0, run.Field.Ros.Length).Where(k => run.Field.Ros[k] > Cap).ToArray();

        // Assert
        Assert.IsNotEmpty(over);
        Assert.IsTrue(over.All(k => run.Field.ArrivalTime[k] == 0));
        Assert.AreEqual(run.Lit, Grid.CellAt(run.Grid, run.X, run.Y));
    }

    /// <summary>
    /// What:  the head fire speed of every picture of a line lit on steep heath in a strong wind.
    /// Why:   the screen would show a speed that the fire of the model cannot have.
    /// ELI18: The model has a speed limit for the fire. The head fire number must obey it.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Snapshot_HeadRos_IsAtOrBelowTheLimit()
    {
        // Arrange
        Run run = Lit.Value;

        // Act
        double[] heads = run.Snaps.Select(s => s.Stats.HeadRos).ToArray();

        // Assert
        Assert.IsLessThanOrEqualTo(Cap, heads.Max());
    }

    /// <summary>
    /// What:  the speed of every cell in every picture.
    /// Why:   the speed map would show a speed above the limit at the line that was lit.
    /// ELI18: No speed in a picture can be above the limit.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Snapshot_CellRos_IsAtOrBelowTheLimit()
    {
        // Arrange
        Run run = Lit.Value;

        // Act
        float fastest = run.Snaps.Max(s => s.Fire.Ros.Max());

        // Assert
        Assert.IsLessThanOrEqualTo(Cap, fastest);
    }

    /// <summary>
    /// What:  the intensity shown at an ignition cell is the intensity at the limit speed.
    /// Why:   the map would show the heat of a speed that is not shown.
    /// ELI18: When the picture shows the limit speed, it shows the heat for the limit speed.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Snapshot_IntensityAtAnIgnitionCell_IsThatOfTheLimitSpeed()
    {
        // Arrange
        Run run = Lit.Value;
        double atLimit = (run.Field.Intensity[run.Lit] * Cap) / run.Field.Ros[run.Lit]; // heath: in proportion to the speed

        // Act
        double shown = run.Snaps[^1].Fire.Intensity[run.Lit];

        // Assert
        Assert.AreEqual(1, shown / atLimit, 5e-6);
    }

    /// <summary>
    /// What:  "Why here?" at an ignition cell gives the limit speed.
    /// Why:   the panel would disagree with the map.
    /// ELI18: The panel must not show a speed above the limit.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Explain_IgnitionCell_GivesTheLimitSpeed()
    {
        // Arrange
        Run run = Lit.Value;

        // Act
        CellExplanation why = run.Sim.Explain(run.X, run.Y);

        // Assert
        Assert.AreEqual(Cap, why.Ros);
    }

    /// <summary>
    /// What:  the factors of "Why here?" at an ignition cell multiply to the speed beside them.
    /// Why:   the factors would explain another speed.
    /// ELI18: The causes multiplied together must give the speed.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Explain_IgnitionCell_FactorsMultiplyToTheSpeed()
    {
        // Arrange
        Run run = Lit.Value;

        // Act
        CellExplanation why = run.Sim.Explain(run.X, run.Y);
        SpreadFactors f = why.Factors;

        // Assert
        Assert.AreEqual(1, (f.Base * f.Wind * f.Fuel * f.Moisture * f.Slope * f.Terrain * f.Direction!.Value) / why.Ros, 5e-5);
    }
}
