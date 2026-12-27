// src/fire/spread/validation.test.ts: wind change, grid orientation, heat of a whole fire, the domain edge, downslope wind,
// speed limits, debris in pits, parameter overrides, the clock, evaluation before any fire and a front that resumes.
using Fs.Solver.Core;
using Fs.Solver.Fire.Models;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Fuel;
using ModelKernel = Fs.Solver.Fire.Models.Kernel;

namespace Fs.Solver.Tests.FireSpread;

[TestClass]
public sealed class ValidationTests
{
    private static readonly Func<double, double, double> Flat = (_, _) => 500;

    private static Func<double, double, double> Plane(double thetaDeg) => (_, y) => 500 + Math.Tan(thetaDeg * SpreadKit.Deg) * y;

    private static Scenario Fire(double extent, double cell, Func<double, double, double> z, Air air, FuelType type = FuelType.DryForestShrubby)
    {
        var terrain = SpreadKit.SyntheticTerrain(extent, cell, z);
        return SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, type), air);
    }

    /// <summary>Largest projection of the burnt cells (tArr ≤ t) on the unit vector (ux, uy) about (x0, y0).</summary>
    private static double Extent(Scenario s, double t, double x0, double y0, double ux, double uy)
    {
        GridSpec g = s.G;
        double d = double.NegativeInfinity;
        for (int k = 0; k < g.Nx * g.Ny; k++)
        {
            if (!(s.Model.Field.ArrivalTime[k] <= t)) continue;
            double p = (g.X0 + k % g.Nx * g.CellSize - x0) * ux + (g.Y0 + k / g.Nx * g.CellSize - y0) * uy;
            if (p > d) d = p;
        }
        return d;
    }

    private static HeadKernelOut KernelAt(Scenario s, int k, double uKmh, double m)
    {
        HeadKernelOut o = ModelKernel.CreateHeadKernelOut();
        ModelKernel.HeadRosKernel(FuelMapExt.FuelParamsAt(s.Fuel, k), uKmh, m, s.Env.Availability[k], o, s.Env.DroughtFactor);
        return o;
    }

    private static void SetWind(Scenario s, double kmh, double fromDeg)
    {
        var (u, v) = Units.WindToUV(kmh / 3.6, fromDeg);
        Array.Fill(s.Env.WindU, (float)u);
        Array.Fill(s.Env.WindV, (float)v);
        Array.Fill(s.Env.WindBgU, (float)u);
        Array.Fill(s.Env.WindBgV, (float)v);
        s.Env.Weather.WindSpeed10 = kmh / 3.6;
        s.Env.Weather.WindDir10 = fromDeg;
    }

    /// <summary>
    /// What:  the north flank of a fire after the wind turns from west to south.
    /// Why:   a wind change, the most dangerous moment, would not turn the fire.
    /// ELI18: When the wind turns, the side of the fire becomes its front.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_WindTurnsNinetyDegrees_MakesTheFlankTheHead()
    {
        // Arrange
        Scenario s = Fire(3000, 30, Flat, new Air(WindKmh: 20));
        s.Point(-900, -600);
        SpreadKit.Run(s, 3600);
        double rw = KernelAt(s, 0, 20, 8).Rw;
        double n0 = Extent(s, 3600, -900, -600, 0, 1);
        SetWind(s, 20, 180);

        // Act
        SpreadKit.Run(s, 1200);
        double n1 = Extent(s, 4800, -900, -600, 0, 1);
        SpreadKit.Run(s, 1800);
        double n2 = Extent(s, 6600, -900, -600, 0, 1);

        // Assert
        Assert.IsGreaterThan(n0 + 0.5 * rw * (1200.0 / 3600), n1);
        Assert.IsLessThan(0.1, Math.Abs((n2 - n1) / 1800 * 3600 / rw - 1));
        Assert.AreEqual((byte)SpreadDriver.Wind, s.Model.Field.Driver[s.Cell(-900, n2 - 600 - 60)],
            $"arrival at the point {s.TArr(-900, n2 - 600 - 60)} s, farthest north {n2} m, 120 m east of the point {s.TArr(-780, n2 - 600 - 60)} s");
    }

    /// <summary>
    /// What:  head distance and burnt cells with the wind along the grid and along its diagonal.
    /// Why:   the fire would depend on the direction of the grid.
    /// ELI18: The fire is the same when the wind turns by 45 degrees.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_WindAlongTheDiagonal_AgreesWithTheGridAxis()
    {
        // Arrange
        static (double Head, int Area) Run(double from)
        {
            Scenario s = Fire(2400, 30, Flat, new Air(WindKmh: 25, WindFromDeg: from));
            double to = (from + 180) * SpreadKit.Deg;
            double ux = Math.Sin(to), uy = Math.Cos(to);
            s.Point(-700 * ux, -700 * uy);
            SpreadKit.Run(s, 5400);
            return (Extent(s, 5400, -700 * ux, -700 * uy, ux, uy), s.Model.Field.ArrivalTime.Count(t => t <= 5400));
        }

        // Act
        var axis = Run(270);
        var diagonal = Run(225);

        // Assert
        Assert.IsLessThan(0.05, Math.Abs(diagonal.Head / axis.Head - 1));
        Assert.IsLessThan(0.05, Math.Abs((double)diagonal.Area / axis.Area - 1));
    }

    /// <summary>
    /// What:  the heat of a closed fuel patch added over the whole fire, and the lists when it is out.
    /// Why:   energy would be lost or made, and a dead fire would keep sending embers.
    /// ELI18: All the fuel gives all its heat. Then the fire is out.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void HeatRelease_ClosedPatchBurntOut_SumsToTheHeatOfTheFuel()
    {
        // Arrange
        var terrain = SpreadKit.SyntheticTerrain(900, 30, Flat);
        FuelMap fuel = SpreadKit.UniformFuel(
            terrain.Grid, FuelType.DryForestShrubby, (x, y, _) => Math.Sqrt(x * x + y * y) > 200 ? FuelType.NonFuel : null);
        Scenario s = SpreadKit.Make(terrain, fuel, new Air(WindKmh: 15, MoisturePct: 7));
        s.Point(-100, 0);
        double released = 0;
        const double dtA = 12;

        // Act
        SpreadKit.Run(s, 3 * 3600, dtA: dtA, onStep: _ =>
        {
            double q = 0;
            foreach (float h in s.Model.HeatRelease()) q += h;
            released += q * dtA;
        });

        // Assert
        double expected = 0;
        for (int k = 0; k < s.Model.Field.ArrivalTime.Length; k++)
        {
            if (s.Model.Field.ArrivalTime[k] < float.PositiveInfinity) expected += Core.Physics.HeatYieldKjPerKg * s.Model.FuelConsumed(k) / 10;
        }
        Assert.IsGreaterThan(100, s.Model.Field.ArrivalTime.Count(t => t < float.PositiveInfinity));
        Assert.IsLessThan(0.002, Math.Abs(released / expected - 1));
        Assert.AreEqual(0, s.Model.FirePowerW());
        Assert.IsEmpty(s.Model.FrontCells());
    }

    /// <summary>
    /// What:  a grass fire that runs out of the domain.
    /// Why:   the edge would crash the step or leave numbers that are not numbers.
    /// ELI18: The fire can leave the map. The app says so and goes on.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_FireRunsOffTheDomain_SetsLeftDomain()
    {
        // Arrange
        Scenario s = Fire(900, 30, Flat, new Air(WindKmh: 30, MoisturePct: 5), FuelType.Grassland);
        s.Point(0, 0);
        GridSpec g = s.G;

        // Act
        SpreadKit.Run(s, 3600);

        // Assert
        var f = s.Model.Field;
        Assert.IsTrue(s.Model.Aux().LeftDomain);
        Assert.IsGreaterThan(3, Enumerable.Range(0, g.Ny).Count(j => f.ArrivalTime[j * g.Nx + g.Nx - 1] < float.PositiveInfinity));
        Assert.IsFalse(f.ArrivalTime.Any(float.IsNaN));
        Assert.IsTrue(f.Ros.All(float.IsFinite));
        Assert.IsTrue(f.Intensity.All(float.IsFinite));
        Assert.IsFalse(double.IsNaN(s.Model.MaxStableDt()));
    }

    /// <summary>
    /// What:  a wind that blows down a 20° slope.
    /// Why:   the fire would run downhill as fast as on flat ground.
    /// ELI18: A slope down slows the fire, also when the wind pushes it down.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_WindDownTheSlope_KeepsTheDownslopeBound()
    {
        // Arrange
        Scenario s = Fire(2400, 20, Plane(20), new Air(WindKmh: 20, WindFromDeg: 0));
        s.Line(-500, 700, 500, 700);
        SpreadKit.Run(s, 2 * 3600);
        HeadKernelOut k = KernelAt(s, s.Cell(0, 0), 20, 8);
        double bound = k.Rw * Common.SlopeFactor(-20);

        // Act
        double ros = 300 / (s.TArr(0, 100) - s.TArr(0, 400)) * 3600;

        // Assert
        Assert.IsGreaterThan(3 * k.R0, k.Rw - k.R0);
        Assert.IsLessThanOrEqualTo(bound * 1.03, ros);
        Assert.IsGreaterThan(0.85 * bound, ros);
    }

    private static Scenario SteepInStrongWind(FuelType type)
    {
        Scenario s = Fire(3000, 30, Plane(30), new Air(WindKmh: 60, WindFromDeg: 180, MoisturePct: 4), type);
        s.Line(-600, -1300, 600, -1300);
        SpreadKit.Run(s, 900);
        return s;
    }

    /// <summary>
    /// What:  the head rate of a forest fire on a steep slope in a strong wind.
    /// Why:   forest fires would be shown faster than any observed one, as if the number were reliable.
    /// ELI18: A forest fire is held to 15 km per hour, and the app marks it as less certain.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_SteepForestInStrongWind_IsHeldTo15KmH()
    {
        // Arrange
        Scenario s = SteepInStrongWind(FuelType.DryForestShrubby);
        var f = s.Model.Field;
        double max = 0;
        int capped = 0;

        // Act
        for (int k = 0; k < f.Ros.Length; k++)
        {
            if (!(f.ArrivalTime[k] > 0 && f.ArrivalTime[k] < float.PositiveInfinity)) continue;
            max = Math.Max(max, f.Ros[k]);
            if (!s.Model.ValidatedAt(k)) capped++;
        }

        // Assert
        Assert.IsLessThanOrEqualTo(15 * 1.0001, max * 3.6);
        Assert.IsGreaterThan(14, max * 3.6);
        Assert.IsGreaterThan(0, capped);
    }

    /// <summary>
    /// What:  the head rate of a grass fire in the same conditions.
    /// Why:   grass fires would be slowed by the forest limit.
    /// ELI18: Grass can burn faster than a forest, up to the limit of the model.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_SteepGrassInStrongWind_IsNotHeldByTheForestLimit()
    {
        // Arrange
        Scenario s = SteepInStrongWind(FuelType.Grassland);
        var f = s.Model.Field;

        // Act
        double max = Enumerable.Range(0, f.Ros.Length).Where(k => f.ArrivalTime[k] > 0).Max(k => (double)f.Ros[k]);

        // Assert
        Assert.IsGreaterThan(15, max * 3.6);
        Assert.IsLessThanOrEqualTo(6 + 1e-6, max);
    }

    /// <summary>
    /// What:  the paths of debris that reaches a one-cell trench across a steep slope.
    /// Why:   debris would roll out of a pit along the filled surface, uphill.
    /// ELI18: Things that roll stop in a hole. They never go up.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void MinuteTasks_TrenchAcrossTheSlope_StopsDebrisThere()
    {
        // Arrange
        var terrain = SpreadKit.SyntheticTerrain(1200, 20, (_, y) =>
            600 + Math.Tan(35 * SpreadKit.Deg) * Math.Max(-300, y) + (Math.Abs(y - 50) < 5 ? -20 : 0));
        FuelMap fuel = SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby);
        Array.Fill(fuel.BarkHazard, 3.5f);
        Scenario s = SpreadKit.Make(terrain, fuel, new Air(WindKmh: 10, WindFromDeg: 180, MoisturePct: 5, Mountain: true));
        s.Line(-300, 100, 300, 100);
        float[] z = terrain.Elevation;
        int seen = 0, uphill = 0, inTrench = 0;

        // Act
        SpreadKit.Run(s, 3600, onStep: _ =>
        {
            foreach (DebrisPath d in s.Model.Aux().Debris)
            {
                seen++;
                if (Math.Abs(d.Path[^1] - 50) < 5) inTrench++;
                for (int q = 2; q < d.Path.Length; q += 2)
                {
                    if (z[s.Cell(d.Path[q], d.Path[q + 1])] >= z[s.Cell(d.Path[q - 2], d.Path[q - 1])]) uphill++;
                }
            }
        });

        // Assert
        Assert.IsGreaterThan(0, seen);
        Assert.IsGreaterThan(0, inTrench);
        Assert.AreEqual(0, uphill);
    }

    private static (Scenario Base, Scenario Tuned, int K) Overridden()
    {
        var terrain = SpreadKit.SyntheticTerrain(900, 30, Plane(20));
        FuelMap fuel = SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby);
        Scenario standard = SpreadKit.Make(terrain, fuel);
        Scenario tuned = SpreadKit.Make(terrain, fuel, @params: p =>
        {
            p.Build.MinBuild = 0.5;
            p.Attribution.BackingDirection = 0;
        });
        foreach (Scenario s in new[] { standard, tuned })
        {
            s.Point(0, 0);
            s.Model.Prepare(s.Env);
        }
        return (standard, tuned, standard.Cell(0, 0));
    }

    /// <summary>
    /// What:  the build-up at the moment of ignition with the default and with an overridden floor.
    /// Why:   a changed parameter would not reach the formulas.
    /// ELI18: A setting that the caller changes has an effect.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Constructor_BuildFloorOverride_ReachesTheFormula()
    {
        // Arrange
        var (standard, tuned, k) = Overridden();

        // Act
        double? a = standard.Model.EvaluateCell(k, standard.Env).Factors.Build;
        double? b = tuned.Model.EvaluateCell(k, tuned.Env).Factors.Build;

        // Assert
        Assert.AreEqual(0.1, a!.Value, 5e-10);
        Assert.AreEqual(0.5, b!.Value, 5e-10);
    }

    /// <summary>
    /// What:  the cells labelled "backing" with the default and with an overridden threshold.
    /// Why:   the thresholds of the causes could not be tuned.
    /// ELI18: A setting changes which cause the app names.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Constructor_AttributionOverride_ReachesTheDriver()
    {
        // Arrange
        var (standard, tuned, _) = Overridden();

        // Act
        foreach (Scenario s in new[] { standard, tuned }) SpreadKit.Run(s, 4 * 3600, dtA: 300);

        // Assert
        Assert.IsGreaterThan(0, standard.Model.Field.Driver.Count(d => d == (byte)SpreadDriver.Backing));
        Assert.AreEqual(0, tuned.Model.Field.Driver.Count(d => d == (byte)SpreadDriver.Backing));
    }

    /// <summary>
    /// What:  minute tasks called with the time of the start of the step.
    /// Why:   the model clock would go back and give wrong fire ages.
    /// ELI18: The clock of the fire never goes back.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void MinuteTasks_EnvironmentAtTheStepStart_DoesNotRewindTheClock()
    {
        // Arrange
        Scenario s = Fire(900, 30, Flat, new Air(WindKmh: 15));
        s.Point(0, 0);
        s.Model.RefreshMoistureCache(s.Env);
        var wrong = new List<double>();

        // Act
        for (double t = 0; t < 600; t += 12)
        {
            s.Env.Time = t;
            if (t % 60 == 0) s.Model.RefreshMasks(s.Env);
            s.Model.Prepare(s.Env);
            s.Model.Step(12, s.Env);
            if ((t + 12) % 60 == 0) s.Model.MinuteTasks(s.Env); // env.Time is still t here
            if (s.Model.Time != t + 12) wrong.Add(t);
        }

        // Assert
        Assert.IsEmpty(wrong);
        Assert.AreEqual(600, s.Model.AgeAt(s.Cell(0, 0)));
    }

    /// <summary>
    /// What:  the evaluation of a cell before any fire is lit.
    /// Why:   "why here?" before the start would show the slow rate of a fire that has just been lit.
    /// ELI18: Before a fire starts, the app describes a fire that has had time to grow.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void EvaluateCell_BeforeAnyIgnition_DescribesADevelopedFire()
    {
        // Arrange
        Scenario s = Fire(900, 30, Flat, new Air(WindKmh: 20));
        int k = s.Cell(0, 0);
        double rw = KernelAt(s, k, 20, 8).Rw;

        // Act
        CellEvaluation ev = s.Model.EvaluateCell(k, s.Env);

        // Assert
        Assert.AreEqual(1.0, ev.Factors.Build);
        Assert.IsLessThan(1e-4, Math.Abs(ev.Ros * 3600 / rw - 1));
        Assert.AreEqual(90, ev.HeadDir, 5e-7);
        Assert.AreEqual(SpreadDriver.Wind, ev.Driver);
    }

    /// <summary>
    /// What:  a front that waited three hours at a strip without fuel, after the strip is edited to forest.
    /// Why:   after a fuel edit the fire would jump across the strip at once, or not move at all.
    /// ELI18: When fuel appears in front of a stopped fire, the fire starts again at its normal speed.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void RefreshFuel_StripBecomesForest_LetsTheFrontResumeAtTheSteadyRate()
    {
        // Arrange
        var terrain = SpreadKit.SyntheticTerrain(1800, 30, Flat);
        GridSpec g = terrain.Grid;
        FuelMap fuel = SpreadKit.UniformFuel(g, FuelType.DryForestShrubby, (x, _, _) => x >= 0 && x < 60 ? FuelType.NonFuel : null);
        Scenario s = SpreadKit.Make(terrain, fuel, new Air(WindKmh: 20));
        s.Line(-600, -400, -600, 400);
        SpreadKit.Run(s, 3 * 3600);
        int kStrip = s.Cell(0, 0);
        Assert.AreEqual(float.PositiveInfinity, s.Model.Field.ArrivalTime[kStrip]);
        var cells = new List<int>();
        for (int k = 0; k < g.Nx * g.Ny; k++)
        {
            double x = g.X0 + k % g.Nx * g.CellSize;
            if (x >= 0 && x < 60)
            {
                cells.Add(k);
                fuel.Type[k] = (byte)FuelType.DryForestShrubby;
            }
        }

        // Act
        s.Model.RefreshFuel([.. cells]);
        double t0 = s.Model.Time;
        SpreadKit.Run(s, 3600);

        // Assert
        double perCell = 30 / KernelAt(s, kStrip, 20, 8).Rw * 3600;
        double TA(double x) => s.TArr(x, 0) - t0;
        Assert.IsGreaterThan(0.25 * perCell, TA(0));
        foreach (double x in new[] { 90.0, 120, 150 }) Assert.IsLessThan(0.1, Math.Abs((TA(x) - TA(x - 30)) / perCell - 1));
    }
}
