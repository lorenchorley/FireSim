// src/fire/spread/model.test.ts: calm planes, the wind ellipse, wind and slope, barriers and the ridge crest.
using Fs.Solver.Core;
using Fs.Solver.Fire.Models;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Fuel;
using ModelKernel = Fs.Solver.Fire.Models.Kernel;

namespace Fs.Solver.Tests.FireSpread;

[TestClass]
public sealed class ModelTests
{
    /// <summary>Bilinear arrival time (s) at a local point (∞ if any corner is unburnt).</summary>
    private static double TArrAt(Scenario s, double x, double y)
    {
        GridSpec g = s.G;
        float[] t = s.Model.Field.ArrivalTime;
        double fx = (x - g.X0) / g.CellSize;
        double fy = (y - g.Y0) / g.CellSize;
        int i = (int)Math.Floor(fx);
        int j = (int)Math.Floor(fy);
        double tx = fx - i;
        double ty = fy - j;
        int k = j * g.Nx + i;
        double a = t[k], b = t[k + 1], c = t[k + g.Nx], d = t[k + g.Nx + 1];
        return (a * (1 - tx) + b * tx) * (1 - ty) + (c * (1 - tx) + d * tx) * ty;
    }

    /// <summary>Rate (m/h) from the arrival times at distances s0 and s1 from (x0, y0) along azimuth az.</summary>
    private static double RosBetween(Scenario s, double x0, double y0, double az, double s0, double s1)
    {
        double ux = Math.Sin(az * SpreadKit.Deg);
        double uy = Math.Cos(az * SpreadKit.Deg);
        double t0 = TArrAt(s, x0 + s0 * ux, y0 + s0 * uy);
        double t1 = TArrAt(s, x0 + s1 * ux, y0 + s1 * uy);
        return (s1 - s0) / (t1 - t0) * 3600;
    }

    private static Func<double, double, double> Plane(double thetaDeg) => (_, y) => 500 + Math.Tan(thetaDeg * SpreadKit.Deg) * y;

    private static readonly Func<double, double, double> Flat = (_, _) => 500;

    private static Scenario Forest(double extent, double cell, Func<double, double, double> z, Air air)
    {
        var terrain = SpreadKit.SyntheticTerrain(extent, cell, z);
        return SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby), air);
    }

    // ── Calm planes: upslope 2^(θ/10), Kataburn backing ──

    // Calm, dry forest, M 8 %, DF 10, 10 m cells: R0 = 20.7 m/h.
    private static readonly Lazy<Scenario> FlatCalm = new(() =>
    {
        Scenario s = Forest(800, 10, Flat, new Air());
        s.Point(0, 0);
        SpreadKit.Run(s, 17 * 3600, dtA: 300);
        return s;
    });

    /// <summary>
    /// What:  the spread rate in eight directions of a calm fire on flat ground.
    /// Why:   every other rate is a multiple of this one.
    /// ELI18: With no wind and no slope, the fire goes at its basic speed in all directions.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_CalmFlat_SpreadsAtTheBasicRate()
    {
        // Arrange
        Scenario s = FlatCalm.Value;

        // Act
        double[] rates = [.. new double[] { 0, 45, 90, 135, 180, 225, 270, 315 }.Select(az => RosBetween(s, 0, 0, az, 100, 300))];

        // Assert
        foreach (double v in rates) Assert.IsLessThan(0.03, Math.Abs(v / 20.7 - 1));
    }

    /// <summary>
    /// What:  the radius of the burnt area in sixteen directions of a calm fire on flat ground.
    /// Why:   the grid would give the fire a square or a star shape.
    /// ELI18: A fire with no wind makes a circle.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_CalmFlat_BurnsACircle()
    {
        // Arrange
        Scenario s = FlatCalm.Value;
        const double t = 14 * 3600;
        var radii = new List<double>();

        // Act
        for (int q = 0; q < 16; q++)
        {
            double az = q * 22.5;
            double lo = 0, hi = 380;
            for (int it = 0; it < 40; it++)
            {
                double mid = 0.5 * (lo + hi);
                if (TArrAt(s, mid * Math.Sin(az * SpreadKit.Deg), mid * Math.Cos(az * SpreadKit.Deg)) <= t) lo = mid;
                else hi = mid;
            }
            radii.Add(lo);
        }

        // Assert
        double mean = radii.Average();
        foreach (double r in radii) Assert.IsLessThan(0.02, Math.Abs(r / mean - 1));
    }

    private static readonly Dictionary<double, Lazy<Scenario>> CalmPlanes = new()
    {
        [30] = new(() => CalmPlane(30)),
        [20] = new(() => CalmPlane(20)),
    };

    private static Scenario CalmPlane(double theta)
    {
        Scenario s = Forest(800, 10, Plane(theta), new Air());
        s.Point(0, -250);
        SpreadKit.Run(s, 9 * 3600, dtA: 300);
        return s;
    }

    /// <summary>
    /// What:  head and back rates on a calm plane against the flat ground.
    /// Why:   the slope effect of every fire would be wrong.
    /// ELI18: A fire goes faster up a slope and slower down it.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(30.0, 8.0, 0.533)]
    [DataRow(20.0, 4.0, 0.571)]
    public void Step_CalmPlane_HeadAndBackFollowTheSlopeFactor(double theta, double up, double down)
    {
        // Arrange
        Scenario s = CalmPlanes[theta].Value;
        double flatHead = RosBetween(FlatCalm.Value, 0, 0, 0, 100, 300);
        double flatBack = RosBetween(FlatCalm.Value, 0, 0, 180, 20, 60);

        // Act
        double head = RosBetween(s, 0, -250, 0, 100, 300);
        double back = RosBetween(s, 0, -250, 180, 20, 60);

        // Assert
        Assert.IsLessThan(0.05, Math.Abs(head / flatHead / up - 1));
        Assert.IsLessThan(0.05, Math.Abs(back / flatBack / down - 1));
        Assert.IsGreaterThanOrEqualTo(0.5 * 0.95, back / flatBack);
    }

    /// <summary>
    /// What:  the label of the head and of the back of a calm fire on a slope.
    /// Why:   the map of causes would name the wrong cause.
    /// ELI18: The app says why the fire moves: the slope at the front, and "backing" behind.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(30.0)]
    [DataRow(20.0)]
    public void Step_CalmPlane_AttributesTheHeadToSlopeAndTheBackToBacking(double theta)
    {
        // Arrange
        Scenario s = CalmPlanes[theta].Value;

        // Act
        byte head = s.Model.Field.Driver[s.Cell(0, -50)];
        byte back = s.Model.Field.Driver[s.Cell(0, -290)];

        // Assert
        Assert.AreEqual((byte)SpreadDriver.Slope, head);
        Assert.AreEqual((byte)SpreadDriver.Backing, back);
    }

    /// <summary>
    /// What:  head rate on a 20° plane with the mountain phenomena on.
    /// Why:   the attachment amplifier would speed up every ordinary slope.
    /// ELI18: A plain slope gets almost no extra boost.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_MountainPhenomenaOnA20DegreePlane_KeepsTheAmplifierSmall()
    {
        // Arrange
        Scenario s = Forest(800, 10, Plane(20), new Air(Mountain: true));
        s.Point(0, -250);
        SpreadKit.Run(s, 4 * 3600, dtA: 300);
        double flat = RosBetween(FlatCalm.Value, 0, 0, 0, 100, 300);

        // Act
        double ratio = RosBetween(s, 0, -250, 0, 100, 300) / flat;

        // Assert
        Assert.IsGreaterThan(3.8, ratio);
        Assert.IsLessThan(4.2 * 1.03, ratio);
    }

    // ── Wind on flat ground ──

    private static readonly Lazy<Scenario> Windy = new(() =>
    {
        Scenario s = Forest(1600, 10, Flat, new Air(WindKmh: 20));
        s.Point(-600, 0);
        SpreadKit.Run(s, 3600 * 2.2, dtA: 30);
        return s;
    });

    /// <summary>
    /// What:  the head rate downwind against the rate of the fuel model.
    /// Why:   the level set would slow or speed the fire the model describes.
    /// ELI18: The front of the fire goes at the speed the fuel formula gives.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_WindOnFlatGround_GivesTheModelHeadRate()
    {
        // Arrange
        Scenario s = Windy.Value;
        HeadKernelOut k = ModelKernel.CreateHeadKernelOut();
        ModelKernel.HeadRosKernel(FuelMapExt.FuelParamsAt(s.Fuel, 0), 20, 8, s.Env.Availability[0], k, 10);

        // Act
        double head = RosBetween(s, -600, 0, 90, 400, 700);

        // Assert
        Assert.IsLessThan(0.05, Math.Abs(head / k.Rw - 1));
    }

    /// <summary>
    /// What:  length over breadth of the burnt shape in a 20 km/h wind.
    /// Why:   the flanks of every wind-driven fire would be too wide or too narrow.
    /// ELI18: Wind makes the fire long and thin, like an egg.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_WindOnFlatGround_GivesTheModelLengthToBreadth()
    {
        // Arrange
        Scenario s = Windy.Value;
        GridSpec g = s.G;
        const double t = 2 * 3600;
        double xmin = double.PositiveInfinity, xmax = double.NegativeInfinity;
        double ymin = double.PositiveInfinity, ymax = double.NegativeInfinity;

        // Act
        for (int k = 0; k < g.Nx * g.Ny; k++)
        {
            if (!(s.Model.Field.ArrivalTime[k] <= t)) continue;
            double x = g.X0 + k % g.Nx * g.CellSize;
            double y = g.Y0 + k / g.Nx * g.CellSize;
            xmin = Math.Min(xmin, x);
            xmax = Math.Max(xmax, x);
            ymin = Math.Min(ymin, y);
            ymax = Math.Max(ymax, y);
        }
        double lb = (xmax - xmin) / (ymax - ymin);

        // Assert
        Assert.IsLessThan(0.1, Math.Abs(lb / Shape.LbForest(20) - 1));
    }

    // ── Wind and slope ──

    /// <summary>
    /// What:  a line fire with a wind blowing up a 10° slope, against the same on flat ground.
    /// Why:   wind and slope together would add wrongly.
    /// ELI18: A 10 degree slope doubles the speed, also with wind.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_SlopeAlignedWithTheWind_DoublesTheHeadRate()
    {
        // Arrange
        static double Run(double theta)
        {
            Scenario s = Forest(2400, 20, Plane(theta), new Air(WindKmh: 30, WindFromDeg: 180));
            s.Line(-500, -900, 500, -900);
            SpreadKit.Run(s, 3600);
            return RosBetween(s, 0, -900, 0, 200, 600);
        }

        // Act
        double ratio = Run(10) / Run(0);

        // Assert
        Assert.IsLessThan(0.05, Math.Abs(ratio / 2 - 1));
    }

    private static (Scenario S, CellEvaluation Ev, HeadKernelOut K) CrossSlope()
    {
        Scenario s = Forest(2000, 20, Plane(20), new Air(WindKmh: 30));
        int k = s.Cell(0, 0);
        s.Model.Prepare(s.Env);
        CellEvaluation ev = s.Model.EvaluateCell(k, s.Env);
        HeadKernelOut kernel = ModelKernel.CreateHeadKernelOut();
        ModelKernel.HeadRosKernel(FuelMapExt.FuelParamsAt(s.Fuel, k), 30, 8, s.Env.Availability[k], kernel, 10);
        return (s, ev, kernel);
    }

    /// <summary>
    /// What:  the head direction with a wind across the slope.
    /// Why:   the fire would ignore the slope or the wind.
    /// ELI18: The fire goes between the wind direction and straight uphill.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void EvaluateCell_CrossSlopeWind_PutsTheHeadBetweenWindAndUpslope()
    {
        // Arrange
        var (_, ev, k) = CrossSlope();

        // Act
        double sum = Math.Atan2(k.Rw - k.R0, 3 * k.R0) / SpreadKit.Deg;

        // Assert
        Assert.IsGreaterThan(0, ev.HeadDir);
        Assert.IsLessThan(90, ev.HeadDir);
        Assert.IsLessThan(5, Math.Abs(ev.HeadDir - sum));
    }

    /// <summary>
    /// What:  the head rate with a wind across the slope against the flat wind rate.
    /// Why:   wind and slope would add as if they pointed the same way.
    /// ELI18: A side wind and a slope do not give their full sum.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void EvaluateCell_CrossSlopeWind_StaysNearTheFlatWindRate()
    {
        // Arrange
        var (_, ev, k) = CrossSlope();

        // Act
        double head = ev.RH * 3600;

        // Assert
        Assert.IsLessThanOrEqualTo(1.2 * k.Rw, head);
    }

    // ── Barriers ──

    /// <summary>
    /// What:  a wind-driven fire against a strip without fuel.
    /// Why:   roads and firebreaks would not stop the fire.
    /// ELI18: The fire stops at ground that cannot burn.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(30.0)]
    [DataRow(60.0)]
    public void Step_NonFuelStrip_StopsTheFire(double width)
    {
        // Arrange
        var terrain = SpreadKit.SyntheticTerrain(1800, 30, Flat);
        FuelMap fuel = SpreadKit.UniformFuel(
            terrain.Grid, FuelType.DryForestShrubby, (x, _, _) => x >= -15 && x <= -15 + width - 1 ? FuelType.NonFuel : null);
        Scenario s = SpreadKit.Make(terrain, fuel, new Air(WindKmh: 25, MoisturePct: 7));
        s.Line(-600, -300, -600, 300);
        GridSpec g = s.G;
        int beyond = 0, before = 0, stripOther = 0;

        // Act
        SpreadKit.Run(s, 3 * 3600);

        // Assert
        for (int k = 0; k < g.Nx * g.Ny; k++)
        {
            double x = g.X0 + k % g.Nx * g.CellSize;
            double y = g.Y0 + k / g.Nx * g.CellSize;
            bool burnt = s.Model.Field.ArrivalTime[k] < float.PositiveInfinity;
            if (x > -15 + width && burnt) beyond++;
            if (x < -45 && x > -300 && Math.Abs(y) < 200 && burnt) before++;
            if (x >= -15 && x < -15 + width && s.Model.Field.BurnState[k] != (byte)BurnState.NonFlammable) stripOther++;
        }
        Assert.IsGreaterThan(50, before);
        Assert.AreEqual(0, beyond);
        Assert.AreEqual(0, stripOther);
    }

    /// <summary>
    /// What:  the draws of a break narrower than a cell.
    /// Why:   narrow breaks would stop nothing, or be drawn again at every step.
    /// ELI18: A narrow break can stop the fire. The model decides once for each cell, with chance.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_SubCellBreak_DrawsEachCellOnce()
    {
        // Arrange
        var terrain = SpreadKit.SyntheticTerrain(1200, 30, Flat);
        GridSpec g = terrain.Grid;
        FuelMap fuel = SpreadKit.UniformFuel(g, FuelType.DryForestShrubby);
        var bw = new float[g.Nx * g.Ny];
        int iBreak = (int)Math.Round(-g.X0 / g.CellSize);
        for (int j = 0; j < g.Ny; j++) bw[j * g.Nx + iBreak] = 4;
        fuel.BreakWidth = bw;
        Scenario s = SpreadKit.Make(terrain, fuel, new Air(WindKmh: 20));
        s.Line(-300, -200, -300, 200);
        var events = new List<BreachEvent>();

        // Act
        SpreadKit.Run(s, 3600, onStep: _ => events.AddRange(s.Model.TakeBreachEvents()));

        // Assert
        Assert.IsGreaterThan(5, events.Count);
        foreach (BreachEvent e in events)
        {
            Assert.IsGreaterThan(0, e.Probability);
            Assert.IsLessThan(1, e.Probability);
            Assert.AreEqual(iBreak, e.Cell % g.Nx);
        }
        // Held cells are drawn again only after 30 minutes.
        Assert.IsGreaterThan(0.5 * events.Count, events.Select(e => e.Cell).Distinct().Count());
    }

    // ── Ridge crest ──

    private const double RidgeHeight = 300;

    private static readonly Lazy<Scenario> Ridge = new(() =>
    {
        double l = RidgeHeight / Math.Tan(25 * SpreadKit.Deg);
        Scenario s = Forest(2400, 20, (x, _) => 400 + Math.Max(0, RidgeHeight - Math.Abs(x) * Math.Tan(25 * SpreadKit.Deg)), new Air(WindKmh: 20));
        s.Line(-l, -400, -l, 400);
        SpreadKit.Run(s, 3 * 3600);
        return s;
    });

    /// <summary>
    /// What:  the rate just after the crest of a 25° ridge against the rate approaching it.
    /// Why:   fire would run down lee slopes as fast as it runs up.
    /// ELI18: After the top of a hill, the fire slows down.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_RidgeCrestAcrossTheWind_SlowsTheLeeSide()
    {
        // Arrange
        Scenario s = Ridge.Value;
        double before = RosBetween(s, 0, 0, 270, 100, 40);

        // Act
        double after = RosBetween(s, 0, 0, 90, 10, 50);

        // Assert
        Assert.IsGreaterThan(0, Math.Abs(before));
        Assert.IsLessThan(0.4, after / Math.Abs(before));
    }

    /// <summary>
    /// What:  the causes named on the two sides of a ridge.
    /// Why:   the map of causes would be the same on both sides.
    /// ELI18: Before the top the slope helps. After the top it does not.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_RidgeCrestAcrossTheWind_ChangesTheDriver()
    {
        // Arrange
        Scenario s = Ridge.Value;

        // Act
        var windward = (SpreadDriver)s.Model.Field.Driver[s.Cell(-200, 0)];
        var lee = (SpreadDriver)s.Model.Field.Driver[s.Cell(200, 0)];

        // Assert
        Assert.Contains(windward, new[] { SpreadDriver.Slope, SpreadDriver.WindAndSlope });
        Assert.Contains(lee, new[] { SpreadDriver.Backing, SpreadDriver.Wind });
    }
}
