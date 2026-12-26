// The six TypeScript tests that failed with the new start of fires and whose cause was not shown (CONTRACT.md, section 8, condition 1), with longer
// windows. The marks are those of the TypeScript tests. The windows were chosen before the first run:
//  - forest at 8 % moisture grows with 0.037 per minute in calm air, so 99 % of full speed takes 124 minutes, against 40 minutes with the old rule;
//    each measure therefore starts at least two hours after the ignition, or farther from it, and the ground is larger where the fire needs it;
//  - a radius counted in cells of 10 m can only be right to 4 % when it is about 250 m or more: 14 hours at 20.7 m/h.
// Every test runs with the old rule and with the new one: a window that the old rule fails would say nothing.
using Fs.Solver.Core;
using Fs.Solver.Fire.Models;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Fuel;
using Fs.Solver.Sim;
using Fs.Solver.Tests.Studies;
using ModelKernel = Fs.Solver.Fire.Models.Kernel;

namespace Fs.Solver.Tests.FireSpread;

[TestClass]
public sealed class StartWindowTests
{
    private static Action<SpreadParams> Rule(bool on) => p => p.Build.ByWidthAndFuel = on;

    private static readonly double[] Eight = [0, 45, 90, 135, 180, 225, 270, 315];

    private static (float[] Arrival, GridSpec G) CalmFire(bool rule)
    {
        Simulation sim = new Synth { Extent = 1200, Cell = 10, WindKmh = 0, Duration = 14 * 3600, MoisturePct = 8, Heating = false, Spread = Rule(rule), Ignitions = [Synth.Point(0, 0, 12)] }.Start();
        sim.Advance(14 * 3600);
        return (sim.StateView().Fire.ArrivalTime, sim.Terrain.Grid);
    }

    /// <summary>
    /// What:  eight radii and the area of a calm fire on flat ground after 14 hours, in the whole model (V16, first test).
    /// Why:   the front would grow faster in some directions of the grid.
    /// ELI18: Without wind and slope, a fire is a circle.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(false)]
    [DataRow(true)]
    public void Advance_CalmFlatGround_BurnsACircle(bool rule)
    {
        // Arrange
        var (arrival, g) = CalmFire(rule);

        // Act
        double[] radii = [.. Eight.Select(a => Arrivals.Reach(g, arrival, 14 * 3600, 0, 0, a))];

        // Assert
        double mean = radii.Average(), area = arrival.Count(t => t <= 14 * 3600) * 100.0;
        foreach (double r in radii) Assert.IsLessThan(0.04, Math.Abs(r / mean - 1), string.Join(' ', radii));
        Assert.IsLessThan(0.06, Math.Abs(area / (Math.PI * mean * mean) - 1));
    }

    /// <summary>
    /// What:  the head speed of a point fire in 20 km/h of wind between 1,000 and 1,450 m, and the regularity of its steps (V16, second test).
    /// Why:   the whole model would slow, speed up or shake the front that the fuel formula describes.
    /// ELI18: Once the fire has grown, it runs at the speed of the formula, without jerks.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(false)]
    [DataRow(true)]
    public void Advance_WindOnFlatGround_RunsAtTheModelSpeed(bool rule)
    {
        // Arrange
        Simulation sim = new Synth { Extent = 6000, WindKmh = 20, Duration = 4 * 3600, MoisturePct = 8, Heating = false, Spread = Rule(rule), Ignitions = [Synth.Point(-1200, 0, 30)] }.Start();
        sim.Advance(3.5 * 3600);
        GridSpec g = sim.Terrain.Grid;
        float[] arrival = sim.StateView().Fire.ArrivalTime;
        HeadKernelOut k = ModelKernel.CreateHeadKernelOut();
        int middle = Grid.CellAt(g, 0, 0);
        ModelKernel.HeadRosKernel(FuelMapExt.FuelParamsAt(sim.Fuel, middle), 20, 8, sim.StateView().Availability[middle], k, sim.StateView().DroughtFactor);

        // Act
        double head = Arrivals.Speed(g, arrival, -1200, 0, 90, 1000, 1450) * 3600;
        double[] at = [.. Enumerable.Range(2, 47).Select(i => Arrivals.At(g, arrival, -1200 + 30 * i, 0))];
        double[] steps = [.. at.Zip(at.Skip(1), (a, b) => b - a)];
        double[] late = steps[^15..];

        // Assert
        Assert.IsLessThan(0.05, Math.Abs(head / k.Rw - 1), $"{head} m/h, model {k.Rw}");
        Assert.IsTrue(steps.All(s => s > 0));
        Assert.IsLessThan(0.05, late.Max(s => Math.Abs(s / late.Average() - 1)));
    }

    private static Scenario Fire(double extent, double cell, Func<double, double, double> z, Air air, bool rule)
    {
        var terrain = SpreadKit.SyntheticTerrain(extent, cell, z);
        return SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby), air, Rule(rule));
    }

    /// <summary>
    /// What:  head distance and burnt cells after three hours with the wind along the grid and along its diagonal.
    /// Why:   the fire would depend on the direction of the grid.
    /// ELI18: The fire is the same when the wind turns by 45 degrees.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(false)]
    [DataRow(true)]
    [Ignore("Fails with both rules, and the mark of 5 % is not moved: burnt cells differ by 11.4 % (old rule) and 9.1 % (new rule) after three hours. See reports/SPREAD-RULES.md.")]
    public void Step_WindAlongTheDiagonalForThreeHours_AgreesWithTheGridAxis(bool rule)
    {
        // Arrange
        Action<SpreadParams> change = Rule(rule);

        // Act
        var axis = ThreeHours(270, change);
        var diagonal = ThreeHours(225, change);

        // Assert
        Assert.IsLessThan(0.05, Math.Abs(diagonal.Head / axis.Head - 1), $"{diagonal} {axis}");
        Assert.IsLessThan(0.05, Math.Abs((double)diagonal.Area / axis.Area - 1), $"{diagonal} {axis}");
    }

    /// <summary>
    /// What:  the same with the three corrections of the front: no junction inside one fire, slopes of second order, slopes from the side where the fire comes from.
    /// Why:   the corrections exist for this, and would lose it without a sign.
    /// ELI18: With the corrections, the fire is the same when the wind turns by 45 degrees.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(false)]
    [DataRow(true)]
    public void Step_DiagonalForThreeHoursWithFrontCorrections_AgreesWithTheGridAxis(bool rule)
    {
        // Arrange
        void Change(SpreadParams p)
        {
            Rule(rule)(p);
            p.Junction.OnlyClosing = p.LevelSet.SecondOrder = p.LevelSet.Characteristic = true;
        }

        // Act
        var axis = ThreeHours(270, Change);
        var diagonal = ThreeHours(225, Change);

        // Assert
        Assert.IsLessThan(0.05, Math.Abs(diagonal.Head / axis.Head - 1), $"{diagonal} {axis}");
        Assert.IsLessThan(0.05, Math.Abs((double)diagonal.Area / axis.Area - 1), $"{diagonal} {axis}");
    }

    private static (double Head, int Area) ThreeHours(double from, Action<SpreadParams> change)
    {
        var terrain = SpreadKit.SyntheticTerrain(6000, 30, (_, _) => 500);
        Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby), new Air(WindKmh: 25, WindFromDeg: from), change);
        double az = from - 180, ux = Math.Sin(az * SpreadKit.Deg), uy = Math.Cos(az * SpreadKit.Deg);
        s.Point(-1500 * ux, -1500 * uy);
        SpreadKit.Run(s, 3 * 3600);
        float[] t = s.Model.Field.ArrivalTime;
        return (Arrivals.Reach(s.G, t, 3 * 3600, -1500 * ux, -1500 * uy, az), t.Count(x => x <= 3 * 3600));
    }

    private static double Between(Scenario s, double y0, double az, double from, double to)
    {
        double u = az == 0 ? 1 : -1;
        double T(double d) => Arrivals.At(s.G, s.Model.Field.ArrivalTime, 0, y0 + u * d);
        return (to - from) / (T(to) - T(from)) * 3600;
    }

    private static Scenario Calm(double theta, bool rule, double hours, bool mountain = false)
    {
        Scenario s = Fire(1200, 10, (_, y) => 500 + Math.Tan(theta * SpreadKit.Deg) * y, new Air(Mountain: mountain), rule);
        s.Point(0, -250);
        SpreadKit.Run(s, hours * 3600, dtA: 300);
        return s;
    }

    /// <summary>
    /// What:  head speed (200 to 400 m) and back speed (100 to 200 m) of a calm fire on a plane of 30 degrees, against flat ground.
    /// Why:   the slope effect of every fire would be wrong.
    /// ELI18: A fire goes faster up a slope and slower down it.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(false)]
    [DataRow(true)]
    public void Step_CalmPlaneFartherOut_HeadAndBackFollowTheSlopeFactor(bool rule)
    {
        // Arrange
        Scenario flat = Calm(0, rule, 26), plane = Calm(30, rule, 26);

        // Act
        double head = Between(plane, -250, 0, 200, 400) / Between(flat, -250, 0, 200, 400);
        double back = Between(plane, -250, 180, 100, 200) / Between(flat, -250, 180, 100, 200);

        // Assert
        Assert.IsLessThan(0.05, Math.Abs(head / 8 - 1), $"head {head}");
        Assert.IsLessThan(0.05, Math.Abs(back / 0.533 - 1), $"back {back}");
    }

    /// <summary>
    /// What:  head speed between 200 and 400 m on a plane of 20 degrees with the mountain phenomena on, against flat ground.
    /// Why:   the attachment amplifier would speed up every ordinary slope.
    /// ELI18: A plain slope gets almost no extra boost.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(false)]
    [DataRow(true)]
    public void Step_MountainPhenomenaFartherOut_KeepsTheAmplifierSmall(bool rule)
    {
        // Arrange
        Scenario flat = Calm(0, rule, 26), plane = Calm(20, rule, 12, mountain: true);

        // Act
        double ratio = Between(plane, -250, 0, 200, 400) / Between(flat, -250, 0, 200, 400);

        // Assert
        Assert.IsGreaterThan(3.8, ratio);
        Assert.IsLessThan(4.2 * 1.03, ratio);
    }

    /// <summary>
    /// What:  the snapshots of the hours 3 to 4 made again after going back in time, with spot fires in the state (V18, first test).
    /// Why:   going back in time would give another fire.
    /// ELI18: We go back one hour and run again. Every picture is the same.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(false)]
    [DataRow(true)]
    public void Rewind_AfterSpotFires_RepeatsEverySnapshot(bool rule)
    {
        // Arrange
        var sink = new Dictionary<double, uint>();
        double tan = Math.Tan(15 * SpreadKit.Deg);
        Simulation Start(double seed) => new Synth
        {
            Extent = 4000, Elevation = (x, _) => 500 + Math.Max(0, x) * tan, WindKmh = 30, Duration = 6 * 3600, Spread = Rule(rule), Ignitions = [Synth.Point(-900, 0, 45)],
            Options = o =>
            {
                o.Embers = true;
                o.MaxEmbers = 1500;
                o.Seed = seed;
            },
            OnSnapshot = s => sink[s.Time] = Hash.SnapshotHash(s, ["stats.msPerSimMinute"]),
        }.Start();
        // Spot fires are rare here: the TypeScript test took seed 5, which has one. The first seed from 5 on that has one within three hours is used.
        Simulation sim = null!;
        for (int seed = 5; seed < 17; seed++)
        {
            sink.Clear();
            sim = Start(seed);
            sim.Advance(3 * 3600);
            if (sim.SpotFires.Length > 0) break;
        }
        sim.Advance(4 * 3600);
        var first = new Dictionary<double, uint>(sink);
        int spots = sim.SpotFires.Length;
        sink.Clear();

        // Act
        sim.Rewind(3 * 3600);
        sim.Advance(4 * 3600);

        // Assert
        Assert.IsGreaterThan(0, spots);
        Assert.IsNotEmpty(sink);
        Assert.AreEqual("", string.Join(' ', sink.Where(p => first[p.Key] != p.Value).Select(p => p.Key)));
    }

    /// <summary>
    /// What:  the head speed that the app shows after one hour on flat ground, at five wind speeds, on a ground of 5.4 km (P-moreWind).
    /// Why:   the figure on the screen could fall while the wind rises.
    /// ELI18: On flat ground we blow harder. The speed that the app shows must not go down.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(false)]
    [DataRow(true)]
    public void Advance_StrongerWind_NeverShowsASlowerHead(bool rule)
    {
        // Arrange
        double[] winds = [5, 10, 20, 30, 40];

        // Act
        double[] kmh = [.. winds.Select(u =>
        {
            Simulation sim = new Synth { Extent = 5400, WindKmh = u, Duration = 3600, MoisturePct = 8, Heating = false, Spread = Rule(rule), Ignitions = [Synth.Point(0, 0, 30)] }.Start();
            sim.Advance(3600);
            return 3.6 * sim.Stats().HeadRos;
        })];

        // Assert
        string got = string.Join(' ', kmh.Select(v => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
        CollectionAssert.AreEqual(kmh.Order().ToArray(), kmh, got);
        if (rule) Assert.AreEqual("0.19 0.36 0.71 1.00 1.46", got); // RESULTS.md of the study
    }
}
