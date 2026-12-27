// src/fire/spread/mountain.test.ts: lee-slope vorticity, attachment in a gully, junctions and rolling debris.
using Fs.Solver.Core;
using Fs.Solver.Fire.Models;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Fuel;
using ModelKernel = Fs.Solver.Fire.Models.Kernel;

namespace Fs.Solver.Tests.FireSpread;

[TestClass]
public sealed class MountainTests
{
    // ── Vorticity-driven lateral spread on a lee slope ──

    // N–S ridge at x = 0: windward slope 15°, lee slope 28°, relief 250 m; west wind; M 6 %.
    private static Scenario LeeRun(bool mountain, double windKmh)
    {
        const double h = 250;
        var terrain = SpreadKit.SyntheticTerrain(2400, 30, (x, _) =>
            400 + Math.Max(0, x < 0 ? h + x * Math.Tan(15 * SpreadKit.Deg) : h - x * Math.Tan(28 * SpreadKit.Deg)));
        Scenario s = SpreadKit.Make(
            terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby),
            new Air(WindKmh: windKmh, MoisturePct: 6, Mountain: mountain, CrestURidge: true));
        s.Line(-800, -300, -800, 300);
        SpreadKit.Run(s, 3600, leeBlend: true);
        return s;
    }

    private static readonly Lazy<Scenario> Strong = new(() => LeeRun(true, 40));
    private static readonly Lazy<Scenario> StrongOff = new(() => LeeRun(false, 40));
    private static readonly Lazy<Scenario> Weak = new(() => LeeRun(true, 10));

    /// <summary>Widest burnt |y|, burnt cells and the share labelled lateral vorticity, in the lee strip 0 &lt; x &lt; 160 m.</summary>
    private static (double YMax, double LvShare) Lee(Scenario s)
    {
        GridSpec g = s.G;
        double ymax = 0;
        int n = 0, lv = 0;
        for (int k = 0; k < g.Nx * g.Ny; k++)
        {
            double x = g.X0 + k % g.Nx * g.CellSize;
            if (!(x > 0 && x < 160) || !(s.Model.Field.ArrivalTime[k] < float.PositiveInfinity)) continue;
            ymax = Math.Max(ymax, Math.Abs(g.Y0 + k / g.Nx * g.CellSize));
            n++;
            if (s.Model.Field.Driver[k] == (byte)SpreadDriver.LateralVorticity) lv++;
        }
        return (ymax, n > 0 ? (double)lv / n : 0);
    }

    /// <summary>
    /// What:  vorticity zones and the lee-separation weight in a strong wind over a ridge.
    /// Why:   the dangerous lee slopes would not be found.
    /// ELI18: Strong wind over a steep hill makes a danger area behind the top.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void RefreshMasks_StrongWindOverARidge_MarksTheLeeSlope()
    {
        // Arrange
        Scenario s = Strong.Value;

        // Act
        FireAux a = s.Model.Aux();

        // Assert
        Assert.IsGreaterThan(100, a.Vls.Count(v => v >= 0.5));
        Assert.IsGreaterThan(0.9, a.Sep[s.Cell(100, 0)]);
        Assert.AreEqual(0f, a.Sep[s.Cell(-300, 0)]);
    }

    /// <summary>
    /// What:  lateral spread along the lee slope with the mountain phenomena on, and with them off.
    /// Why:   the fire would not spread sideways along a lee slope, which surprises crews.
    /// ELI18: Behind a ridge the fire can run sideways very fast.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_VorticityOnALeeSlope_SpreadsAlongIt()
    {
        // Arrange
        Scenario s = Strong.Value;
        var on = Lee(s);
        var off = Lee(StrongOff.Value);

        // Act
        double rate = 360 / (s.TArr(45, 1005) - s.TArr(45, 645)) * 3.6;

        // Assert
        Assert.IsGreaterThanOrEqualTo(0.2, on.LvShare);
        Assert.IsGreaterThan(1.5, rate);
        Assert.IsLessThan(4, rate);
        Assert.AreEqual(0, off.LvShare);
        Assert.IsGreaterThan(off.YMax + 300, on.YMax);
    }

    /// <summary>
    /// What:  a 10 km/h wind over the same ridge.
    /// Why:   every ridge would be shown as dangerous on a quiet day.
    /// ELI18: A light wind does not make the sideways effect.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void RefreshMasks_TenKmhWind_FormsNoVorticityZone()
    {
        // Arrange
        Scenario s = Weak.Value;

        // Act
        FireAux a = s.Model.Aux();

        // Assert
        Assert.AreEqual(0, a.Vls.Count(v => v >= 0.5));
        Assert.AreEqual(0, a.VlsActive.Sum(v => v));
        Assert.AreEqual(0, Lee(s).LvShare);
    }

    // ── Attachment in a V-gully ──

    private static readonly Lazy<Scenario> Gully = new(() =>
    {
        double t30 = Math.Tan(30 * SpreadKit.Deg);
        double t25 = Math.Tan(25 * SpreadKit.Deg);
        double wall = 60 / t25;
        // Gully along x = −300 (up-gully north); open 30° plane elsewhere.
        var terrain = SpreadKit.SyntheticTerrain(1600, 10, (x, y) => 500 + t30 * y + (Math.Abs(x + 300) < wall ? t25 * Math.Abs(x + 300) - 60 : 0));
        Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby), new Air(Mountain: true));
        s.Point(-300, -600);
        s.Point(400, -600);
        SpreadKit.Run(s, 2.5 * 3600, dtA: 60);
        return s;
    });

    /// <summary>
    /// What:  head rate up a 30° gully against the open 30° slope.
    /// Why:   the chimney effect, which kills, would be missing.
    /// ELI18: A fire goes much faster in a steep narrow valley.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_SteepGully_RunsFasterThanTheOpenSlope()
    {
        // Arrange
        Scenario s = Gully.Value;
        double Ros(double x) => 200 / (s.TArr(x, -300) - s.TArr(x, -500)) * 3600;

        // Act
        double ratio = Ros(-300) / Ros(400);

        // Assert
        Assert.IsGreaterThanOrEqualTo(1.8, ratio);
    }

    /// <summary>
    /// What:  the label and the validity of a cell in the gully.
    /// Why:   a speed outside the range of the formulas would be shown as reliable.
    /// ELI18: The app says that the fire is eruptive here and that the number is less certain.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_SteepGully_IsEruptiveAndNotValidated()
    {
        // Arrange
        Scenario s = Gully.Value;
        int k = s.Cell(-300, -350);

        // Act
        byte driver = s.Model.Field.Driver[k];

        // Assert
        Assert.AreEqual((byte)SpreadDriver.Eruptive, driver);
        Assert.IsFalse(s.Model.ValidatedAt(k));
        Assert.IsGreaterThan(0.3, s.Model.Aux().Attach[k]);
    }

    // ── Junctions ──

    private static (Scenario S, FuelMap Fuel) Wedge(double extent, double length, double south, double duration, bool pyrogenic, Action<SpreadParams>? change = null)
    {
        var terrain = SpreadKit.SyntheticTerrain(extent, 10, (_, _) => 500);
        FuelMap fuel = SpreadKit.UniformFuel(terrain.Grid, FuelType.Heath);
        Scenario s = SpreadKit.Make(terrain, fuel, new Air(Pyrogenic: pyrogenic), change);
        double sx = length * Math.Sin(15 * SpreadKit.Deg);
        double sy = length * Math.Cos(15 * SpreadKit.Deg);
        s.Model.Ignite(new Ignition
        {
            Id = "v", Kind = IgnitionKind.Line, Points = [(-sx, sy - south), (0, -south), (sx, sy - south)], Time = 0, Origin = IgnitionOrigin.Observed,
        });
        SpreadKit.Run(s, duration, dtA: 30);
        return (s, fuel);
    }

    /// <summary>
    /// What:  the closing speed of two line fires that meet at 30°, without the air model's own effect.
    /// Why:   merging fires would not speed up.
    /// ELI18: Two fires that come together go faster where they meet.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void MinuteTasks_TwoLinesAt30Degrees_CloseTheWedgeFaster()
    {
        // Arrange
        var (s, fuel) = Wedge(1400, 500, 300, 2400, false);
        HeadKernelOut k = ModelKernel.CreateHeadKernelOut();
        ModelKernel.HeadRosKernel(FuelMapExt.FuelParamsAt(fuel, 0), 0, 8, 1, k, 10);

        // Act
        double close = 150 / (s.TArr(0, -50) - s.TArr(0, -200)) * 3600;

        // Assert
        Assert.IsGreaterThanOrEqualTo(0.9 * SpreadMath.JunctionGeometric(30) * k.Rw, close);
        Assert.IsGreaterThan(3, s.Model.Field.Driver.Count(d => d == (byte)SpreadDriver.Junction));
    }

    /// <summary>
    /// What:  the same wedge when the air model already pulls the fires together.
    /// Why:   the effect would count two times.
    /// ELI18: When the wind of the fire is calculated, the extra rule is off.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void MinuteTasks_PyrogenicOn_GivesNoJunctionBoost()
    {
        // Arrange
        var (s, _) = Wedge(1000, 300, 200, 1200, true);

        // Act
        float[] junction = s.Model.Aux().Junction;

        // Assert
        Assert.IsTrue(junction.All(j => j == 1));
    }

    /// <summary>
    /// What:  the same wedge when only fronts that close on each other count.
    /// Why:   the switch could remove the effect where it is right.
    /// ELI18: Two fires that come together still go faster where they meet.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void MinuteTasks_WedgeWithOnlyClosing_KeepsTheJunctionBoost()
    {
        // Arrange
        var (s, _) = Wedge(1400, 500, 300, 1200, false, p => p.Junction.OnlyClosing = true);

        // Act
        float[] junction = s.Model.Aux().Junction;

        // Assert
        Assert.IsGreaterThan(1.5f, junction.Max());
    }

    /// <summary>
    /// What:  one narrow fire in the wind when only fronts that close on each other count.
    /// Why:   the two sides of its tip move apart, but the old rule takes them for two fires that meet and makes the tip faster.
    /// ELI18: One fire alone does not meet another fire. Its tip gets no extra speed.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void MinuteTasks_OneFireWithOnlyClosing_GivesNoJunctionBoost()
    {
        // Arrange
        var terrain = SpreadKit.SyntheticTerrain(3600, 30, (_, _) => 500);
        Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby), new Air(WindKmh: 25, WindFromDeg: 270), p => p.Junction.OnlyClosing = true);
        s.Point(-1200, 12);

        // Act
        SpreadKit.Run(s, 5400, dtA: 12);

        // Assert
        Assert.IsTrue(s.Model.Aux().Junction.All(j => j == 1));
    }

    // ── Rolling debris ──

    /// <summary>
    /// What:  burning stringybark on a steep slope releases items that roll down and are kept for ten minutes.
    /// Why:   fires would start only above and beside the front, never below it.
    /// ELI18: Burning bark can roll down a hill and start a fire there.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void MinuteTasks_BurningSteepStringybark_RollsItemsDownhill()
    {
        // Arrange
        var terrain = SpreadKit.SyntheticTerrain(1200, 20, (_, y) => 600 + Math.Tan(35 * SpreadKit.Deg) * Math.Max(-300, y));
        FuelMap fuel = SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby);
        Array.Fill(fuel.BarkHazard, 3.5f);
        Scenario s = SpreadKit.Make(terrain, fuel, new Air(WindKmh: 10, WindFromDeg: 180, MoisturePct: 5, Mountain: true));
        s.Line(-300, 100, 300, 100);
        int seen = 0, downhill = 0;
        float[] z = terrain.Elevation;

        // Act
        SpreadKit.Run(s, 3600, onStep: _ =>
        {
            foreach (DebrisPath d in s.Model.Aux().Debris)
            {
                seen++;
                int n = d.Path.Length;
                if (z[s.Cell(d.Path[n - 2], d.Path[n - 1])] <= z[s.Cell(d.Path[0], d.Path[1])]) downhill++;
            }
        });

        // Assert
        Assert.IsGreaterThan(0, seen);
        Assert.AreEqual(seen, downhill);
        foreach (DebrisPath d in s.Model.Aux().Debris) Assert.IsGreaterThanOrEqualTo(s.Model.Time - 600 - 60, d.T);
        foreach (DebrisIgnition ig in s.Model.TakeDebrisIgnitions())
        {
            Assert.AreEqual((byte)SpreadDriver.Spotting, s.Model.Field.Driver[s.Cell(ig.X, ig.Y)]);
        }
    }
}
