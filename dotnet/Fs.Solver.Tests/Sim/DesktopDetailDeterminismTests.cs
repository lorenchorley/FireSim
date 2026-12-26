// src/sim/desktopDetail.determinism.test.ts: with the desktop detail off the snapshot hashes are 0.8.0's; with a finer level
// the run is reproducible, differs from the standard detail, and keeps its grid and ember cap from start to end.
using Fs.Scenario;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using static Fs.Solver.Tests.SimRuns.DemoScenarios;
using static Fs.Solver.Tests.SimRuns.Scenarios;

namespace Fs.Solver.Tests.SimRuns;

[TestClass]
public sealed class DesktopDetailDeterminismTests
{
    /// <summary><c>time:hash</c> of every snapshot of the 0.8.0 run (Katoomba 6 km, fast tier, seed 11, fire at (-2170, 900), 900 s).</summary>
    const string Hashes080 = "60:1084538110 120:3498841198 180:1526728740 240:1652064113 300:3663678893 360:3575792216 420:2912366359 480:3708820897 540:3981135305 600:4269165313 660:1265999462 720:2911373612 780:3197235222 840:3229478989 900:3943397813";

    static ScenarioData Escarpment6()
    {
        ScenarioData b = Demo(startCivil: (2025, 12, 20, 14), extent: 6000, tier: TierRequest.Fast, duration: 3600);
        return WithIgnitions(b, [PointIgnition("escarpment", -2170, 900, 0, 60)], o =>
        {
            o.SnapshotInterval = 60;
            o.Tier = TierRequest.Fast;
            o.Seed = 11;
        });
    }

    static ScenarioData Katoomba3(bool finest)
    {
        var patch = new SimOptionsPatch();
        if (finest)
        {
            patch.DesktopDetail = DesktopDetailLevel.Finest;
            patch.FireCellSize = 10;
            patch.MaxEmbers = 8000;
        }
        ScenarioData b = Demo(startCivil: (2025, 12, 20, 14), extent: 3000, tier: TierRequest.Fast, duration: 3600, options: patch);
        return WithIgnitions(b, [PointIgnition("escarpment", -800, 300, 0, 60)], o =>
        {
            o.SnapshotInterval = 60;
            o.Tier = TierRequest.Fast;
            o.Seed = 11;
        });
    }

    /// <summary>
    /// What:  Katoomba 6 km on the fast tier, built by the C# builder and run to 900 s, gives the fifteen snapshot
    ///        hashes that the 0.8.0 source gave in Node.
    /// Why:   the port, the builder or a new option changes a result of the released app and nobody sees it.
    /// ELI18: The same fire must give the same pictures as the old version of the app.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRun")]
    public void Advance_DesktopDetailOff_GivesTheHashesOfVersion080()
    {
        // Arrange
        ScenarioData sc = Escarpment6();
        Assert.IsNull(sc.Options.DesktopDetail);
        Assert.AreEqual(30, sc.Terrain.Grid.CellSize);
        Assert.AreEqual(2000, sc.Options.MaxEmbers);
        Assert.AreEqual(30, sc.Options.FireCellSize);

        // Act
        Run r = Run.To(sc, 900, new SimulationOptions { HeadFire = HeadFireRule.AsInTypeScript });

        // Assert
        Assert.AreEqual(Hashes080, r.Trace());
    }

    /// <summary>
    /// What:  a 10 m run of the same scenario gives the same snapshot hashes twice.
    /// Why:   a finer level gives a different fire each time, and a saved run cannot be replayed.
    /// ELI18: With fine cells, run the same fire twice. Both runs must match.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRun")]
    public void Advance_FinestLevelTwice_GivesTheSameHashes()
    {
        // Arrange
        ScenarioData sc = Katoomba3(finest: true);
        Assert.AreEqual(DesktopDetailLevel.Finest, sc.Options.DesktopDetail);
        Assert.AreEqual(10, sc.Terrain.Grid.CellSize);
        Assert.AreEqual(300, sc.Terrain.Grid.Nx);
        Assert.AreEqual(8000, sc.Options.MaxEmbers);

        // Act
        Run a = Run.To(sc, 600);
        Run b = Run.To(sc, 600);

        // Assert
        Assert.IsGreaterThan(8, a.Snaps.Count);
        Assert.AreEqual(a.Trace(), b.Trace());
        Assert.IsTrue(a.Snaps[600].Fire.BurnState.Any(x => x is 1 or 2));
    }

    /// <summary>
    /// What:  the 10 m run differs from the 30 m run of the same area, on a fire grid three times as fine each way.
    /// Why:   the finer level is chosen and the engine still runs on the standard grid.
    /// ELI18: A finer grid is a different calculation. Its pictures are different.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRun")]
    public void Advance_FinestLevel_DiffersFromTheStandardDetail()
    {
        // Arrange
        ScenarioData finer = Katoomba3(finest: true);
        ScenarioData plain = Katoomba3(finest: false);

        // Act
        Run finest = Run.To(finer, 600);
        Run standard = Run.To(plain, 600);

        // Assert
        Assert.AreNotEqual(standard.Trace(), finest.Trace());
        Assert.AreEqual(300, finest.Snaps[600].Engine!.Fire.Nx);
        Assert.AreEqual(100, standard.Snaps[600].Engine!.Fire.Nx);
    }

    /// <summary>
    /// What:  a tier change, option changes and a rewind leave the fire grid and the ember cap of a finest run as they
    ///        were, and the scenario's options untouched.
    /// Why:   the detail level of a run changes in the middle of it, and its pictures no longer fit each other.
    /// ELI18: The level of detail is chosen at the start. Nothing changes it later.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRun")]
    public void Advance_FinestLevelWithChanges_KeepsGridAndEmberCap()
    {
        // Arrange
        ScenarioData sc = Katoomba3(finest: true);
        SimOptions before = sc.Options.Copy();
        Run r = Run.To(sc, 300);

        // Act
        r.Sim.SetQuality(QualityTier.Standard);
        r.Sim.SetOption(SimOptionKey.Embers, false);
        r.Sim.SetOption(SimOptionKey.Embers, true);
        r.Sim.SetOption(SimOptionKey.Coupling, 0.5);
        r.Sim.SetOption(SimOptionKey.MaxStepS, 5);
        r.Sim.Advance(600);
        r.Sim.Rewind(240);
        r.Sim.Advance(600);

        // Assert
        Assert.IsGreaterThan(8, r.Snaps.Count);
        foreach (var (t, s) in r.Snaps)
        {
            Assert.AreEqual(10, s.Engine!.Fire.CellM, $"cell at {t}");
            Assert.AreEqual(300, s.Engine!.Fire.Nx, $"nx at {t}");
            Assert.AreEqual(8000, s.Engine!.Embers.Max, $"embers at {t}");
        }
        Assert.AreEqual(before.MaxEmbers, sc.Options.MaxEmbers);
        Assert.AreEqual(before.Coupling, sc.Options.Coupling);
        Assert.AreEqual(DesktopDetailLevel.Finest, sc.Options.DesktopDetail);
        Assert.AreEqual(10, sc.Terrain.Grid.CellSize);
    }
}
