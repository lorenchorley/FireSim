// src/sim/fireWind.sim.test.ts: the wind the fire feels in the snapshots (FireWind: the fire-grid wind averaged over about
// 60 m, in hundredths of m/s). A synthetic area, flat in the west and sloping in the east, with a westerly of 20 km/h and a
// fire west of the centre: 3 km on the fast tier, 1.5 km with the 3-D air on the standard tier.
using Fs.Solver.Core;
using Fs.Solver.Sim;
using static Fs.Solver.Tests.SimRuns.Run;
using static Fs.Solver.Tests.SimRuns.Scenarios;

namespace Fs.Solver.Tests.SimRuns;

[TestClass]
public sealed class FireWindSimTests
{
    static ScenarioData Fast(double snapshotInterval = 60) => Synthetic([PointIgnition("a", -600, 0, 0, 60)], snapshotInterval: snapshotInterval, duration: 3600);

    static ScenarioData Standard() => Synthetic([PointIgnition("a", -600, 0, 0, 60)], extent: 1500, duration: 1800, tier: TierRequest.Standard);

    static SimulationOptions StandardTier() => new() { Tier = TierRequest.Standard };

    /// <summary>A run that also holds the snapshot of time 0, as the host posts it.</summary>
    static Run WithT0(ScenarioData sc, SimulationOptions? o = null)
    {
        Run r = Start(sc, o);
        SimSnapshot s = r.Sim.Snapshot();
        r.Snaps[s.Time] = s;
        return r;
    }

    static Run Whole(ScenarioData sc, double until, SimulationOptions? o = null)
    {
        Run r = WithT0(sc, o);
        r.Sim.SpinUp();
        r.Sim.Advance(until);
        return r;
    }

    static FireWindRaster Picture(SimSnapshot s)
    {
        Assert.IsNotNull(s.FireWind, $"the snapshot at {s.Time} s has no fire wind");
        return s.FireWind;
    }

    static FireWindRaster Stamped(FireWindRaster f, double time) => new() { Grid = f.Grid, U = f.U, V = f.V, Block = f.Block, Time = time };

    /// <summary>The picture without its stamp: what repeats while the engine has not refitted the wind.</summary>
    static uint Values(FireWindRaster f) => Hash.SnapshotHash(Stamped(f, 0), []);

    /// <summary>The whole picture, stamp and grid included.</summary>
    static uint All(FireWindRaster f) => Hash.SnapshotHash(f, []);

    static Dictionary<double, uint> Pictures(Run r) => r.Snaps.ToDictionary(s => s.Key, s => All(Picture(s.Value)));

    static void AssertSamePictures(IReadOnlyDictionary<double, uint> first, Run r, string label)
    {
        foreach (var (t, s) in r.Snaps) Assert.AreEqual(first[t], All(Picture(s)), $"{label} t={t}");
    }

    /// <summary>The mean of the fire cells of block (bi, bj) of the engine's own wind array: a plain loop.</summary>
    static double BlockMean(int nx, int ny, float[] a, int k, int bi, int bj)
    {
        double sum = 0;
        int n = 0;
        for (int j = bj * k; j < Math.Min(ny, (bj + 1) * k); j++)
            for (int i = bi * k; i < Math.Min(nx, (bi + 1) * k); i++, n++) sum += a[j * nx + i];
        return sum / n;
    }

    /// <summary>The picture against the engine's own wind, read now: every block within half a quantum.</summary>
    static (double MaxSpeed, double Spread) AssertEqualsEngineWind(Run r, SimSnapshot snap)
    {
        SimStateView v = r.Sim.StateView();
        GridSpec g = v.Terrain.Grid;
        FireWindRaster fw = Picture(snap);
        int k = FireWind.FireWindBlock(g.CellSize);
        Assert.AreEqual(k, fw.Block);
        Assert.AreEqual(Hash.SnapshotHash(FireWind.FireWindGrid(g, k), []), Hash.SnapshotHash(fw.Grid, []));
        double maxSpeed = 0;
        double lo = double.PositiveInfinity;
        double hi = double.NegativeInfinity;
        for (int bj = 0; bj < fw.Grid.Ny; bj++)
        {
            for (int bi = 0; bi < fw.Grid.Nx; bi++)
            {
                int o = bj * fw.Grid.Nx + bi;
                double mu = BlockMean(g.Nx, g.Ny, v.WindU, k, bi, bj);
                double mv = BlockMean(g.Nx, g.Ny, v.WindV, k, bi, bj);
                Assert.IsLessThanOrEqualTo(0.005 + 1e-6, Math.Abs(fw.U[o] * 0.01 - mu), $"u block {bi},{bj}");
                Assert.IsLessThanOrEqualTo(0.005 + 1e-6, Math.Abs(fw.V[o] * 0.01 - mv), $"v block {bi},{bj}");
                maxSpeed = Math.Max(maxSpeed, Math.Sqrt(mu * mu + mv * mv));
                lo = Math.Min(lo, mu);
                hi = Math.Max(hi, mu);
            }
        }
        return (maxSpeed, hi - lo);
    }

    /// <summary>
    /// What:  every snapshot carries the picture on the 60 m grid, stamped with its own time, in arrays of its own.
    /// Why:   the map shows no wind, the wind of another time, or arrays the engine changes later.
    /// ELI18: Each picture of the fire also has a picture of the wind.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Snapshot_FastTier_CarriesAStampedPictureOfItsOwn()
    {
        // Arrange
        ScenarioData sc = Fast();

        // Act
        Run r = Whole(sc, 600);

        // Assert
        CollectionAssert.AreEqual(Every(0, 600), r.Snaps.Keys.ToArray());
        GridSpec g = r.Sim.StateView().Terrain.Grid;
        Assert.AreEqual((100, 100, 30d), (g.Nx, g.Ny, g.CellSize));
        foreach (var (t, s) in r.Snaps)
        {
            FireWindRaster fw = Picture(s);
            Assert.AreEqual(t, fw.Time, $"stamp at {t}");
            Assert.AreEqual(t, s.Time);
            Assert.AreEqual((50, 50, 60d, 2), (fw.Grid.Nx, fw.Grid.Ny, fw.Grid.CellSize, fw.Block));
            Assert.AreEqual(g.X0 + 15, fw.Grid.X0, 1e-9);
            Assert.AreEqual(g.Y0 + 15, fw.Grid.Y0, 1e-9);
            Assert.AreEqual(Hash.SnapshotHash(g.Origin, []), Hash.SnapshotHash(fw.Grid.Origin, []));
            Assert.AreEqual(2500, fw.U.Length);
            Assert.AreEqual(2500, fw.V.Length);
            Assert.AreNotSame(fw.U, fw.V);
            Assert.AreNotSame(fw.Grid, s.Fire.Grid);
        }
        Assert.AreNotSame(Picture(r.Snaps[60]).U, Picture(r.Snaps[120]).U);
    }

    /// <summary>
    /// What:  the picture is the block mean of the engine's own fire-grid wind within 0.005 m/s, at time 0 and after
    ///        600 s, and it is not empty.
    /// Why:   the screen shows another wind than the one that drives the fire.
    /// ELI18: The wind picture shows the wind the fire really feels.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Snapshot_FastTier_IsTheBlockMeanOfTheEngineWind()
    {
        // Arrange
        Run r = Whole(Fast(), 600);
        Run t0 = Start(Fast());

        // Act
        SimSnapshot now = r.Sim.Snapshot();
        var (maxSpeed, spread) = AssertEqualsEngineWind(r, now);
        AssertEqualsEngineWind(t0, t0.Sim.Snapshot());

        // Assert
        Assert.IsGreaterThan(3, maxSpeed);
        Assert.IsLessThan(40, maxSpeed);
        Assert.IsGreaterThan(0.05, spread);
    }

    /// <summary>
    /// What:  with a display step of 10 s the fast tier gives the same values for about a minute, stamped with each
    ///        snapshot's own time, and they change with the fire.
    /// Why:   the wind is computed at every picture, which costs time, or is never refreshed.
    /// ELI18: The wind picture changes once a minute.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Snapshot_FastTierEveryTenSeconds_RefitsOnceAMinute()
    {
        // Arrange
        ScenarioData sc = Fast(10);

        // Act
        Run r = Whole(sc, 360);
        var runs = new List<int>();
        uint? previous = null;
        foreach (SimSnapshot s in r.Snaps.Values)
        {
            uint h = Values(Picture(s));
            if (h != previous) runs.Add(1);
            else runs[^1]++;
            previous = h;
        }

        // Assert
        Assert.AreEqual(37, r.Snaps.Count);
        Assert.IsGreaterThanOrEqualTo(5, runs.Count);
        Assert.IsLessThanOrEqualTo(8, runs.Count);
        Assert.IsGreaterThanOrEqualTo(6, runs.Max());
        Assert.AreEqual(37, runs.Sum());
        Assert.AreEqual(Values(Picture(r.Snaps[20])), Values(Picture(r.Snaps[30])));
        Assert.AreNotEqual(All(Picture(r.Snaps[20])), All(Picture(r.Snaps[30])));
        Assert.AreEqual(30, Picture(r.Snaps[30]).Time);
    }

    /// <summary>
    /// What:  a second run, a display step of 300 s, no statistics and a wild clock give the same wind pictures.
    /// Why:   the history shows other winds after a replay.
    /// ELI18: The same fire gives the same wind pictures.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Snapshot_FastTier_DoesNotDependOnStepStatisticsOrClock()
    {
        // Arrange
        Dictionary<double, uint> first = Pictures(Whole(Fast(), 900));
        int n = 0;
        double Wild() => n += 1 + ((n * 7919) % 13) * 17;

        // Act
        Run again = Whole(Fast(), 900);
        Run five = Whole(Fast(300), 900);
        Run quiet = Whole(Fast(), 900, new SimulationOptions { PerfStats = false });
        Run jitter = Whole(Fast(), 900, new SimulationOptions { Clock = Wild });

        // Assert
        Assert.AreEqual(16, first.Count);
        AssertSamePictures(first, again, "second run");
        AssertSamePictures(first, five, "display step 300");
        AssertSamePictures(first, quiet, "no statistics");
        AssertSamePictures(first, jitter, "wild clock");
    }

    /// <summary>
    /// What:  extra snapshot calls between steps change no later wind picture and nothing else but the cards and the
    ///        overlays they consume.
    /// Why:   asking for a picture changes the fire.
    /// ELI18: Looking at the fire does not change it.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Snapshot_ExtraCallsBetweenSteps_ChangeNothingLater()
    {
        // Arrange
        Run a = Whole(Fast(), 900);
        Run b = WithT0(Fast());

        // Act
        for (int t = 60; t <= 900; t += 60)
        {
            b.Sim.Advance(t);
            b.Sim.Snapshot();
            b.Sim.Snapshot();
        }

        // Assert
        string[] skip = ["stats.msPerSimMinute", "insights", "layers"];
        foreach (var (t, s) in a.Snaps)
        {
            Assert.AreEqual(All(Picture(s)), All(Picture(b.Snaps[t])), $"t={t}");
            Assert.AreEqual(Hash.SnapshotHash(s, skip), Hash.SnapshotHash(b.Snaps[t], skip), $"whole snapshot t={t}");
        }
    }

    /// <summary>
    /// What:  a rewind to a checkpoint and a second run give the same wind pictures as the first run.
    /// Why:   the history that is rebuilt after a rewind shows other winds.
    /// ELI18: Go back and run again. The wind pictures match.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Rewind_FastTier_RepeatsThePictures()
    {
        // Arrange
        Run r = Whole(Fast(), 2400);
        Dictionary<double, uint> first = Pictures(r);

        // Act and Assert: 1900 restores the checkpoint at 1800, 900 the one at 0.
        foreach (double target in new double[] { 1900, 900 })
        {
            r.Snaps.Clear();
            r.Sim.Rewind(target);
            r.Sim.Advance(2400);
            Assert.IsGreaterThan(5, r.Snaps.Count, $"rewind {target}");
            AssertSamePictures(first, r, $"rewind {target}");
        }
    }

    /// <summary>
    /// What:  on the standard tier every snapshot carries the picture, it equals the engine's wind, and it changes from
    ///        one minute to the next.
    /// Why:   the 3-D air's wind is not the one shown, or stays still.
    /// ELI18: With the detailed air the wind picture moves all the time.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Snapshot_StandardTier_ChangesAtEveryAirStep()
    {
        // Arrange
        ScenarioData sc = Standard();

        // Act
        Run r = Whole(sc, 600, StandardTier());

        // Assert
        CollectionAssert.AreEqual(Every(0, 600), r.Snaps.Keys.ToArray());
        foreach (var (t, s) in r.Snaps)
        {
            FireWindRaster fw = Picture(s);
            Assert.AreEqual(t, fw.Time);
            Assert.AreEqual((25, 25, 60d, 2), (fw.Grid.Nx, fw.Grid.Ny, fw.Grid.CellSize, fw.Block));
        }
        var (maxSpeed, _) = AssertEqualsEngineWind(r, r.Sim.Snapshot());
        Assert.IsGreaterThan(2, maxSpeed);
        foreach (double t in Every(120, 600)) Assert.AreNotEqual(Values(Picture(r.Snaps[t - 60])), Values(Picture(r.Snaps[t])), $"t={t}");
    }

    /// <summary>
    /// What:  on the standard tier a second run and a rewind across a checkpoint give the same wind pictures.
    /// Why:   the 3-D air is not restored exactly and the history changes after a rewind.
    /// ELI18: With the detailed air, going back gives the same wind.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Rewind_StandardTier_RepeatsThePictures()
    {
        // Arrange
        Run a = Whole(Standard(), 1000, StandardTier());
        Dictionary<double, uint> first = Pictures(a);

        // Act
        Run again = Whole(Standard(), 1000, StandardTier());
        AssertSamePictures(first, again, "second run");
        a.Snaps.Clear();
        a.Sim.Rewind(300);
        a.Sim.Advance(1000);

        // Assert
        Assert.IsGreaterThan(5, a.Snaps.Count);
        AssertSamePictures(first, a, "after a rewind");
    }
}
