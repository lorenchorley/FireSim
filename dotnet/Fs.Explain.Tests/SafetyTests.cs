// src/explain/safety.test.ts: Tobler walking speeds, the refuge rule and the dead-man zone sweep (spec §10.5).
using System.Diagnostics;
using Fs.Explain.Tests.Testing;
using Fs.Solver.Fire.Models;

namespace Fs.Explain.Tests;

[TestClass]
public sealed class SafetyTests
{
    /// What:  the Tobler walking speed at the vectors of spec §14.
    /// Why:   escape times are wrong.
    /// ELI18: A person walks slower on a steep slope. The numbers come from the specification.
    [TestMethod]
    [TestCategory("Explain")]
    [DataRow(0.0, 5.04)]
    [DataRow(-3.0, 5.95)]
    [DataRow(10.0, 2.72)]
    [DataRow(20.0, 1.41)]
    [DataRow(30.0, 0.67)]
    public void ToblerKmh_SpecVectors_GivesTheSpeed(double deg, double kmh)
    {
        // Arrange
        // Act
        double v = Safety.ToblerKmh(deg);

        // Assert
        Assert.AreEqual(kmh, v, 0.005);
    }

    /// What:  the firefighter speed is Tobler × 0.6 off the track × 0.8 with load.
    /// Why:   an escape on foot is promised too fast.
    /// ELI18: A firefighter with a pack, off the track, is slower.
    [TestMethod]
    [TestCategory("Explain")]
    public void WalkingSpeedKmh_OffTrackWithLoad_IsTheShareOfTobler()
    {
        // Arrange
        // Act
        double loaded = Safety.WalkingSpeedKmh(10), free = Safety.WalkingSpeedKmh(10, false, false);
        double fastest = Safety.ToblerKmh(Math.Atan(-0.05) * 180 / Math.PI);

        // Assert
        Assert.AreEqual(Safety.ToblerKmh(10) * 0.48, loaded, 1e-12);
        Assert.AreEqual(Safety.ToblerKmh(10), free, 1e-12);
        Assert.AreEqual(6, fastest, 1e-12);
        Assert.IsTrue(Safety.WalkingSpeedKmh(20) < 1);
    }

    /// What:  the clear distance is 4 × flame height, doubled above 11° of approach slope or 16 km/h of wind.
    /// Why:   a place is called far enough when it is not.
    /// ELI18: You need clear ground four times the flame height. More on a slope or in wind. No text says that you are safe.
    [TestMethod]
    [TestCategory("Explain")]
    public void RefugeCheck_SlopeOrWind_DoublesTheDistance()
    {
        // Arrange
        // Act
        RefugeCheck a = Safety.RefugeCheck(50, 10, 5, 10), b = Safety.RefugeCheck(50, 10, 15, 10), c = Safety.RefugeCheck(90, 10, 5, 20);

        // Assert
        Assert.AreEqual(40, a.RequiredM);
        CollectionAssert.AreEqual(new[] { false, true, true, false, true }, new[] { a.Doubled, a.Ok, b.Doubled, b.Ok, c.Ok });
        Assert.IsFalse((a.Note + b.Note).Contains("you are safe", StringComparison.OrdinalIgnoreCase));
        StringAssert.Contains(a.Note, "less exposed");
    }

    static TestWorld HotWorld(double extentM = 9030)
    {
        var w = new TestWorld(new WorldOptions { ExtentM = extentM, Temperature = 38, Rh = 10, DroughtFactor = 10, WindSpeed = 30 / 3.6, WindDir = 315 });
        w.IgniteDisc(0, 0, 300);
        return w;
    }

    static DmzResult Sweep(TestWorld w, DmzRosFn? ros = null)
    {
        CycleContext ctx = Context.StandaloneContext(w.View);
        var change = new DmzChange(w.StartMs + 30 * 60e3, 225, 50 / 3.6);
        return new DmzComputer(w.Terrain, w.Fuel).Compute(w.View, ctx.Front, ctx.NFront, change, ros);
    }

    /// <summary>Furthest DMZ cell from the disc edge along azimuth az (m).</summary>
    static double Extent(TestWorld w, float[] layer, double az)
    {
        double ux = Math.Sin(az * Math.PI / 180), uy = Math.Cos(az * Math.PI / 180), best = 0;
        for (double d = 300; d <= 2000; d += 10)
            if (layer[w.Cell(d * ux, d * uy)] > 0) best = d - 300;
        return best;
    }

    /// What:  the zone runs downwind of the new wind at about the head speed for 5 minutes, little upwind.
    /// Why:   the zone points the wrong way after a wind change.
    /// ELI18: The dangerous area is on the side where the new wind pushes the fire.
    [TestMethod]
    [TestCategory("Explain")]
    public void DmzCompute_WindChange_RunsDownwindOfTheNewWind()
    {
        // Arrange
        TestWorld w = HotWorld();
        double load = (double)w.Fuel.SurfaceLoad[0] + w.Fuel.NearSurfaceLoad[0] + w.Fuel.ElevatedLoad[0];
        double ffdi = Mcarthur.Ffdi(38, 10, 50, 10);
        double head = Mcarthur.Mk5(ffdi, load).RosMh / 3600 * 300;

        // Act
        DmzResult r = Sweep(w);

        // Assert
        Assert.IsTrue(r.Cells > 0 && ffdi > 90);
        double ne = Extent(w, r.Layer, 45), sw = Extent(w, r.Layer, 225), se = Extent(w, r.Layer, 135);
        Assert.IsTrue(ne > 0.7 * head && ne < 1.6 * head + 60 && sw <= 90 && ne > 1.5 * se, $"ne {ne} sw {sw} se {se} head {head}");
        double max = 0;
        for (int k = 0; k < w.N; k++)
        {
            if (r.Layer[k] > 0) Assert.AreEqual((byte)BurnState.Unburnt, w.View.Fire.BurnState[k]);
            max = Math.Max(max, r.Layer[k]);
        }
        Assert.IsTrue(max <= 1 && max > 0.8, $"max {max}");
        Assert.AreEqual(r.Cells * 900 / 1e4, r.AreaHa, 1e-9);
        Assert.IsTrue(r.X > 0 && r.Y > 0);
    }

    /// What:  a strip of rock stops the zone.
    /// Why:   the zone jumps over ground that cannot burn.
    /// ELI18: Fire does not cross a wide band of rock.
    [TestMethod]
    [TestCategory("Explain")]
    public void DmzCompute_NonFuelStrip_StopsTheZone()
    {
        // Arrange
        TestWorld w = HotWorld(6030);
        w.ForEach((k, x, y) =>
        {
            double a = (x + y) / Math.Sqrt(2);
            if (a < 330 || a > 480) return;
            w.Fuel.Type[k] = (byte)FuelType.NonFuel;
            w.View.Fire.BurnState[k] = (byte)BurnState.NonFlammable;
        });

        // Act
        DmzResult r = Sweep(w);

        // Assert
        var beyond = w.Cells((k, x, y) => (x + y) / Math.Sqrt(2) > 540 && r.Layer[k] != 0);
        Assert.AreEqual(0, beyond.Count);
        Assert.IsTrue(r.Cells > 0);
    }

    /// What:  a rate of spread given by the caller is used.
    /// Why:   the simulation's own rate of spread is silently ignored.
    /// ELI18: The caller can give the speed of the fire.
    [TestMethod]
    [TestCategory("Explain")]
    public void DmzCompute_GivenRateOfSpread_IsUsed()
    {
        // Arrange
        TestWorld w = HotWorld(6030);

        // Act
        DmzResult r = Sweep(w, (_, _, to, speeds) =>
        {
            speeds.RH = 2;
            speeds.RB = 2;
            speeds.RF = 2;
            speeds.E = to;
        });

        // Assert
        double e = Extent(w, r.Layer, 90);
        Assert.IsTrue(e > 480 && e < 760, $"{e}");
    }

    /// What:  the sweep of a 90 000-cell fire grid takes at most 100 ms (spec §10.5).
    /// Why:   the simulation stutters at each wind change.
    /// ELI18: The program computes the danger area quickly.
    [TestMethod]
    [TestCategory("Performance")]
    public void DmzCompute_LargeGrid_IsWithinTheBudget()
    {
        // Arrange
        TestWorld w = HotWorld(9030);
        CycleContext ctx = Context.StandaloneContext(w.View);
        var dmz = new DmzComputer(w.Terrain, w.Fuel);
        var change = new DmzChange(w.StartMs + 30 * 60e3, 225, 50 / 3.6);
        dmz.Compute(w.View, ctx.Front, ctx.NFront, change);
        var ms = new List<double>();

        // Act
        for (int a = 0; a < 5; a++)
        {
            long t0 = Stopwatch.GetTimestamp();
            dmz.Compute(w.View, ctx.Front, ctx.NFront, change);
            ms.Add(Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
        }

        // Assert
        ms.Sort();
        Assert.IsTrue(w.N >= 90000 && ms[2] < 100, $"{ms[2]} ms on {w.N} cells");
    }
}
