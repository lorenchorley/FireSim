// src/fire/spread/state.test.ts: heat release, the factor product, ignitions, evaluation, determinism and checkpoints.
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;

namespace Fs.Solver.Tests.FireSpread;

[TestClass]
public sealed class StateTests
{
    // ── Heat release and burn state ──

    /// <summary>One cell of forest in non-fuel, lit and run for ten flame residence times of 45 s.</summary>
    private static (Scenario S, int K, double Integral, double Power, List<(double Age, byte State)> States) OneCell()
    {
        var terrain = SpreadKit.SyntheticTerrain(600, 30, (_, _) => 500);
        GridSpec g = terrain.Grid;
        int kc = Grid.CellAt(g, 15, 15);
        Scenario s = SpreadKit.Make(
            terrain, SpreadKit.UniformFuel(g, FuelType.NonFuel, (_, _, k) => k == kc ? FuelType.DryForestShrubby : null), new Air(WindKmh: 10));
        Assert.IsTrue(s.Model.IgniteAt(15, 15, 0));
        double integral = 0;
        double power = 0;
        const double dt = 5;
        var states = new List<(double, byte)>();
        for (double t = 0; t < 10 * 45; t += dt)
        {
            s.Env.Time = t;
            s.Model.Prepare(s.Env);
            s.Model.Step(dt, s.Env);
            integral += s.Model.HeatRelease()[kc] * dt;
            power += s.Model.FirePowerW() * dt;
            states.Add((t + dt, s.Model.Field.BurnState[kc]));
        }
        return (s, kc, integral, power, states);
    }

    /// <summary>
    /// What:  the heat of one cell added over the steps, per cell and as fire power.
    /// Why:   the plume and the embers would get the wrong amount of energy.
    /// ELI18: The fire releases the heat of its fuel. The sum over time is equal to that heat.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_OneBurningCell_ReleasesTheHeatOfItsFuel()
    {
        // Arrange
        var (s, kc, integral, power, _) = OneCell();
        double w = s.Model.FuelConsumed(kc);

        // Act
        double expected = Core.Physics.HeatYieldKjPerKg * w / 10;

        // Assert
        Assert.IsGreaterThan(0, w);
        Assert.AreEqual(1, integral / expected, 0.001);
        Assert.AreEqual(1, power / (expected * 900 * 1000), 0.001);
        Assert.AreEqual(0f, s.Model.HeatRelease()[kc]);
    }

    /// <summary>
    /// What:  the burn state of a lit cell before and after three flame residence times.
    /// Why:   a cell would show flames for ever, or go out at once.
    /// ELI18: A cell burns for a short time. Then it is burnt out.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_OneBurningCell_BurnsOutAfterThreeResidenceTimes()
    {
        // Arrange
        var (_, _, _, _, states) = OneCell();

        // Act
        var wrong = states.Where(x => x.State != (byte)(x.Age < 3 * 45 ? BurnState.Burning : BurnState.BurntOut)).ToList();

        // Assert
        Assert.IsEmpty(wrong);
    }

    /// <summary>
    /// What:  no spread from a lit cell into non-fuel.
    /// Why:   fire would cross rock, water and roads.
    /// ELI18: Ground without fuel does not burn.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_CellSurroundedByNonFuel_BurnsNoOtherCell()
    {
        // Arrange
        var (s, _, _, _, _) = OneCell();

        // Act
        int burnt = s.Model.Field.ArrivalTime.Count(t => t < float.PositiveInfinity);

        // Assert
        Assert.AreEqual(1, burnt);
    }

    // ── Factors and attribution ──

    /// <summary>
    /// What:  the product of the factors at the cells a point fire reached on a slope with a cross wind.
    /// Why:   the explanation of a speed would not add up to the speed.
    /// ELI18: The speed of the fire is made of parts. The parts multiply to the speed.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void FactorsAt_HeadFlankAndBack_MultiplyToTheArrivalRate()
    {
        // Arrange
        var terrain = SpreadKit.SyntheticTerrain(1600, 20, (_, y) => 500 + Math.Tan(20 * SpreadKit.Deg) * y);
        Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby), new Air(WindKmh: 20, WindFromDeg: 225));
        s.Point(-200, -300);
        SpreadKit.Run(s, 3600);
        var f = s.Model.Field;
        int n = 0, back = 0, head = 0;
        double worst = 0;

        // Act
        for (int k = 0; k < f.ArrivalTime.Length; k++)
        {
            if (!(f.ArrivalTime[k] > 0 && f.ArrivalTime[k] < float.PositiveInfinity)) continue;
            SpreadFactors x = s.Model.FactorsAt(k);
            double product = x.Base * x.Wind * x.Fuel * x.Moisture * x.Slope * x.Direction!.Value * x.Terrain;
            worst = Math.Max(worst, Math.Abs(product / f.Ros[k] - 1));
            n++;
            if (x.Direction <= 0.3) back++;
            if (x.Direction >= 0.95) head++;
        }

        // Assert
        Assert.IsLessThan(0.01, worst);
        Assert.IsGreaterThan(200, n);
        Assert.IsGreaterThan(10, back);
        Assert.IsGreaterThan(10, head);
    }

    private static Scenario FlatWindRun()
    {
        var terrain = SpreadKit.SyntheticTerrain(1600, 20, (_, _) => 500);
        Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby), new Air(WindKmh: 25));
        s.Point(-600, 0);
        SpreadKit.Run(s, 2 * 3600);
        return s;
    }

    /// <summary>
    /// What:  the evaluation of an unburnt cell ahead of the head against the recorded arrival behind it.
    /// Why:   "why here?" would describe a different fire from the one on the map.
    /// ELI18: The app predicts the speed for a place the fire has not reached. It agrees with the speed of the fire.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void EvaluateCell_AheadOfTheHead_AgreesWithTheHeadArrival()
    {
        // Arrange
        Scenario s = FlatWindRun();
        int kHead = s.Cell(300, 0);

        // Act
        CellEvaluation ev = s.Model.EvaluateCell(s.Cell(700, 0), s.Env);

        // Assert
        Assert.IsLessThan(float.PositiveInfinity, s.Model.Field.ArrivalTime[kHead]);
        Assert.AreEqual(90, ev.HeadDir, 5e-4);
        Assert.AreEqual(SpreadDriver.Wind, ev.Driver);
        Assert.IsGreaterThan(0, ev.Ros);
        Assert.IsLessThan(0.05, Math.Abs(ev.Ros / s.Model.Field.Ros[kHead] - 1));
        Assert.IsGreaterThan(0, ev.Intensity);
        Assert.AreEqual(1.0, ev.Factors.Direction);
    }

    /// <summary>
    /// What:  the state and the random generator before and after an evaluation.
    /// Why:   a click on the map would change the fire.
    /// ELI18: To ask about a place does not change the fire.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void EvaluateCell_AfterARun_ChangesNoState()
    {
        // Arrange
        Scenario s = FlatWindRun();
        FireSpreadCheckpoint before = s.Model.Checkpoint();

        // Act
        s.Model.EvaluateCell(s.Cell(700, 0), s.Env);

        // Assert
        FireSpreadCheckpoint after = s.Model.Checkpoint();
        CollectionAssert.AreEqual((float[])before.Cells.Arrays["pE"], (float[])after.Cells.Arrays["pE"]);
        Assert.AreEqual(before.Rng, after.Rng);
    }

    // ── Ignitions ──

    private static Scenario HalfWater()
    {
        var terrain = SpreadKit.SyntheticTerrain(900, 30, (_, _) => 500);
        return SpreadKit.Make(
            terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby, (x, _, _) => x > 200 ? FuelType.Water : null), new Air(WindKmh: 10));
    }

    /// <summary>
    /// What:  a spot ignition on water, outside the domain, and twice on one cell.
    /// Why:   embers would light water or light a cell again.
    /// ELI18: An ember starts a fire only on fuel that does not burn yet.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(300.0, 0.0, false)]
    [DataRow(5000.0, 0.0, false)]
    [DataRow(-15.0, -15.0, true)]
    public void IgniteAt_PlaceThatCannotOrAlreadyDoesBurn_IsRefused(double x, double y, bool burning)
    {
        // Arrange
        Scenario s = HalfWater();
        if (burning) Assert.IsTrue(s.Model.IgniteAt(x, y, 10));

        // Act
        bool lit = s.Model.IgniteAt(x, y, 20);

        // Assert
        Assert.IsFalse(lit);
    }

    /// <summary>
    /// What:  the record of a cell lit by a spot ignition.
    /// Why:   spot fires would not show as spot fires, or would start at the wrong time.
    /// ELI18: A fire that an ember starts has the label "spotting" and the time of the ember.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void IgniteAt_Fuel_RecordsASpottingArrival()
    {
        // Arrange
        Scenario s = HalfWater();
        int k = s.Cell(-15, -15);

        // Act
        bool lit = s.Model.IgniteAt(-15, -15, 10);
        s.Env.Time = 10;
        s.Model.Prepare(s.Env);

        // Assert
        Assert.IsTrue(lit);
        Assert.AreEqual(10f, s.Model.Field.ArrivalTime[k]);
        Assert.AreEqual((byte)SpreadDriver.Spotting, s.Model.Field.Driver[k]);
        Assert.AreEqual((byte)BurnState.Burning, s.Model.Field.BurnState[k]);
        Assert.AreEqual(0, s.Model.AgeAt(k));
        Assert.IsGreaterThan(0, s.Model.FrontCells().Length);
    }

    private static Scenario LineAndArea()
    {
        var terrain = SpreadKit.SyntheticTerrain(1500, 30, (_, _) => 500);
        Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby), new Air(WindKmh: 10));
        s.Model.Ignite(new Ignition
        {
            Id = "l", Kind = IgnitionKind.Line, Points = [(-300, -400), (-50, -400)], Time = 100, Origin = IgnitionOrigin.Backburn,
        });
        s.Model.Ignite(new Ignition
        {
            Id = "a", Kind = IgnitionKind.Area, Points = [(100, 100), (400, 100), (400, 400), (100, 400)], Time = 100, Origin = IgnitionOrigin.Observed,
        });
        s.Env.Time = 100;
        s.Model.Prepare(s.Env);
        return s;
    }

    /// <summary>
    /// What:  the fire age on a 250 m line ignition at the moment it is lit.
    /// Why:   a lit line would start as slowly as a single match.
    /// ELI18: A long line of fire starts fast. The model gives it some age at once.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Ignite_Line_StartsWithABuildHeadStart()
    {
        // Arrange
        Scenario s = LineAndArea();

        // Act
        double age = s.Model.AgeAt(s.Cell(-165, -405));

        // Assert
        Assert.AreEqual(-60 * Math.Log(1 - 0.5) / 0.115, age, 5e-7);
    }

    /// <summary>
    /// What:  the middle of an area ignition.
    /// Why:   an area ignition would light only its edge.
    /// ELI18: The whole lit area burns.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Ignite_Area_BurnsItsInterior()
    {
        // Arrange
        Scenario s = LineAndArea();

        // Act
        float tArr = s.Model.Field.ArrivalTime[s.Cell(255, 255)];

        // Assert
        Assert.AreEqual(100f, tArr);
        Assert.IsFalse(s.Model.Aux().LeftDomain);
    }

    // ── Determinism and checkpoints ──

    /// <summary>A mountain scenario that uses the generator (VLS periods, breaks, debris) and all lists.</summary>
    internal static Scenario Busy(double seed = 2, Action<SpreadParams>? @params = null)
    {
        const double h = 250;
        var terrain = SpreadKit.SyntheticTerrain(1800, 30, (x, _) =>
            400 + Math.Max(0, x < 0 ? h + x * Math.Tan(20 * SpreadKit.Deg) : h - x * Math.Tan(30 * SpreadKit.Deg)));
        GridSpec g = terrain.Grid;
        FuelMap fuel = SpreadKit.UniformFuel(g, FuelType.DryForestShrubby);
        Array.Fill(fuel.BarkHazard, 3.5f);
        var bw = new float[g.Nx * g.Ny];
        int ib = (int)Math.Round((-450 - g.X0) / g.CellSize);
        for (int j = 0; j < g.Ny; j++) bw[j * g.Nx + ib] = 3;
        fuel.BreakWidth = bw;
        Scenario s = SpreadKit.Make(terrain, fuel, new Air(WindKmh: 35, MoisturePct: 6, Mountain: true, CrestURidge: true), @params, seed);
        s.Line(-700, -200, -700, 200);
        s.Model.Ignite(new Ignition { Id = "s", Kind = IgnitionKind.Point, Points = [(-600, 400)], Time = 0, Origin = IgnitionOrigin.Spot });
        return s;
    }

    private static string[] Digests(Scenario s)
    {
        var f = s.Model.Field;
        FireAux a = s.Model.Aux();
        Array[] arrays =
        [
            f.ArrivalTime, f.Ros, f.Intensity, f.FlameHeight, f.SpreadDir, f.Driver, f.Phase, f.BurnState,
            a.Vls, a.Sep, a.Attach, a.Junction, a.HeatFlux, a.FrontDist, a.Nc,
        ];
        return [.. arrays.Select(Recording.Digest)];
    }

    /// <summary>
    /// What:  two runs with the same inputs and seed.
    /// Why:   a replay of a scenario would show another fire.
    /// ELI18: The same start gives the same fire.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_SameInputsAndSeed_GivesTheSameBits()
    {
        // Arrange
        Scenario a = Busy();
        Scenario b = Busy();

        // Act
        SpreadKit.Run(a, 2400);
        SpreadKit.Run(b, 2400);

        // Assert
        CollectionAssert.AreEqual(Digests(a), Digests(b));
        Assert.AreEqual(a.Model.Checkpoint().Rng, b.Model.Checkpoint().Rng);
        Assert.AreEqual(a.Model.Aux().Debris.Count, b.Model.Aux().Debris.Count);
    }

    /// <summary>
    /// What:  a run continued from a checkpoint in a model with another seed, against the uninterrupted run.
    /// Why:   a rewind would give another fire after it.
    /// ELI18: The test saves the fire and loads it again. It continues like the fire that did not stop.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Restore_ThenStep_GivesTheSameBitsAsAnUninterruptedRun()
    {
        // Arrange
        Scenario a = Busy();
        SpreadKit.Run(a, 1200);
        FireSpreadCheckpoint saved = a.Model.Checkpoint();
        SpreadKit.Run(a, 1200);
        Scenario b = Busy(99);

        // Act
        b.Model.Restore(saved);
        SpreadKit.Run(b, 1200);

        // Assert
        CollectionAssert.AreEqual(Digests(a), Digests(b));
        Assert.AreEqual(a.Model.Time, b.Model.Time);
        Assert.AreEqual(a.Model.FirePowerW(), b.Model.FirePowerW());
        CollectionAssert.AreEqual(a.Model.FrontCells(), b.Model.FrontCells());
        Assert.AreEqual(a.Model.Checkpoint().Rng, b.Model.Checkpoint().Rng);
    }

    /// <summary>
    /// What:  the size of the per-cell state in a checkpoint.
    /// Why:   the rewind history would fill the memory.
    /// ELI18: A saved state holds only the cells that the fire touched.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Checkpoint_AfterTenMinutes_HoldsTouchedCellsOnly()
    {
        // Arrange
        Scenario a = Busy();
        SpreadKit.Run(a, 600);
        int n = a.G.Nx * a.G.Ny;

        // Act
        FireSpreadCheckpoint saved = a.Model.Checkpoint();

        // Assert
        int touched = saved.Cells.Touched.Length;
        long bytes = saved.Cells.Arrays.Values.Sum(v => (long)Buffer.ByteLength(v));
        Assert.IsLessThan(n, touched);
        Assert.IsLessThan((long)n * 30 + touched * 260L, bytes);
    }

    private static Scenario Heath()
    {
        var terrain = SpreadKit.SyntheticTerrain(1200, 20, (_, _) => 500);
        Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.Heath), new Air(WindKmh: 30, MoisturePct: 6));
        s.Point(0, 0);
        SpreadKit.Run(s, 600);
        s.Model.Prepare(s.Env);
        return s;
    }

    /// <summary>
    /// What:  a fixed sub-step 1.2 times longer than the stable bound.
    /// Why:   a too long step would make the front jump over cells without a warning.
    /// ELI18: The model refuses a time step that is too long.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void StepFixed_AboveTheCflBound_Throws()
    {
        // Arrange
        Scenario s = Heath();
        double bound = s.Model.MaxStableDt();

        // Act
        Action act = () => s.Model.StepFixed(1.2 * bound, s.Env);

        // Assert
        Assert.IsTrue(double.IsFinite(bound) && bound > 0);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(act);
    }

    /// <summary>
    /// What:  a fixed sub-step of exactly the stable bound.
    /// Why:   a guard that refuses the bound itself would stop every test of the level set.
    /// ELI18: The model accepts the longest safe time step.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void StepFixed_AtTheCflBound_Advances()
    {
        // Arrange
        Scenario s = Heath();
        double bound = s.Model.MaxStableDt();
        double t0 = s.Model.Time;

        // Act
        s.Model.StepFixed(bound, s.Env);

        // Assert
        Assert.AreEqual(t0 + bound, s.Model.Time);
    }

    private static (Scenario S, int K) Lit()
    {
        var terrain = SpreadKit.SyntheticTerrain(900, 30, (_, _) => 500);
        Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby), new Air(WindKmh: 20));
        s.Point(0, 0);
        s.Model.RefreshMoistureCache(s.Env);
        s.Model.Prepare(s.Env);
        return (s, s.Cell(45, 15));
    }

    private static float Kernel(Scenario s, string name, int k)
    {
        FireSpreadCheckpoint c = s.Model.Checkpoint();
        return ((float[])c.Cells.Arrays[name])[Array.IndexOf(c.Cells.Touched, k)];
    }

    private static void Scale(float[] a, double f)
    {
        for (int i = 0; i < a.Length; i++) a[i] = (float)(a[i] * f);
    }

    /// <summary>
    /// What:  the wind kept by the kernel cache after a change of 1.5 % and then of 2 % more.
    /// Why:   the model would recompute every cell at every step, or never follow the wind.
    /// ELI18: A very small change of wind does not change the calculation. A larger change does.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(1.015, 1.0, true)]
    [DataRow(1.015, 1.02, false)]
    public void Prepare_WindChange_ReusesTheKernelWithinTwoPercent(double first, double second, bool reused)
    {
        // Arrange
        var (s, k) = Lit();
        float u0 = Kernel(s, "kU", k);
        Scale(s.Env.WindU, first);
        Scale(s.Env.WindU, second);

        // Act
        s.Model.Prepare(s.Env);

        // Assert
        Assert.AreEqual(20, u0, 5e-5);
        Assert.AreEqual(reused, Kernel(s, "kU", k) == u0);
    }

    /// <summary>
    /// What:  the moisture the kernel uses after the moisture field changed, before and after the cache is refreshed.
    /// Why:   moisture would change the fire between its 600 s updates, and the two solvers would differ.
    /// ELI18: The model keeps its own copy of the moisture. It changes only when the app refreshes it.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(false, 8f)]
    [DataRow(true, 9f)]
    public void Prepare_NewMoisture_IsUsedOnlyAfterTheCacheRefresh(bool refresh, float used)
    {
        // Arrange
        var (s, k) = Lit();
        Array.Fill(s.Env.Moisture, 9);
        if (refresh) s.Model.RefreshMoistureCache(s.Env);

        // Act
        s.Model.Prepare(s.Env);

        // Assert
        Assert.AreEqual(used, Kernel(s, "kM", k));
    }

    /// <summary>
    /// What:  a fuel map on another grid than the terrain.
    /// Why:   the model would read the fuel of the wrong places.
    /// ELI18: The fuel map and the ground must have the same cells.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Constructor_FuelGridDiffersFromTerrainGrid_Throws()
    {
        // Arrange
        var t = SpreadKit.SyntheticTerrain(600, 30, (_, _) => 500);
        var other = SpreadKit.SyntheticTerrain(900, 30, (_, _) => 500);
        Scenario s = SpreadKit.Make(t, SpreadKit.UniformFuel(t.Grid, FuelType.Heath));

        // Act
        Action act = () => _ = new FireSpreadModel(t, SpreadKit.UniformFuel(other.Grid, FuelType.Heath), s.Features, SimOptions.Default(), new Rng(1));

        // Assert
        Assert.ThrowsExactly<ArgumentException>(act);
    }
}
