// The two fields inside a whole simulation: a fire in dry forest on a slope.
using Fs.Solver.Core;
using Fs.Solver.Derived;
using Fs.Solver.Sim;
using Fs.Solver.Tests.SimRuns;

namespace Fs.Solver.Tests.Derived;

[TestClass]
public sealed class DerivedRunTests
{
    const double End = 3600;

    static ScenarioData Fire() => Scenarios.Synthetic([Scenarios.PointIgnition("a", -600, 0)], windKmh: 40);

    static Run Go(bool on, int threads = 0, TierRequest tier = TierRequest.Fast, double end = End) => Run.To(Fire(), end, new SimulationOptions
    {
        Tier = tier, Threads = threads, Derived = on ? new DerivedOptions { Ash = true, LeafDrying = true } : null,
    });

    static readonly Lazy<Run> On = new(() => Go(true));

    static readonly string[] Added = ["layers", "layers." + DerivedFields.AshLayer, "layers." + DerivedFields.LeafLayer];

    static float[] Last(Run r, string layer) => r.Snaps[End].Layers![layer];

    /// <summary>
    /// What:  a run that asks for nothing has no layer of ash or of dry leaves.
    /// Why:   the recorded samples and every user without these looks would pay for them.
    /// ELI18: Nobody asked for the ash. The program must not make it.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void Snapshot_NothingAskedFor_HasNoDerivedLayer()
    {
        // Arrange
        Run off = Go(false, end: 120);

        // Act
        bool any = off.Snaps[120].Layers!.ContainsKey(DerivedFields.AshLayer) || off.Snaps[120].Layers!.ContainsKey(DerivedFields.LeafLayer);

        // Assert
        Assert.IsFalse(any);
    }

    /// <summary>
    /// What:  every part of every picture but the two new layers is the same, bit for bit, with the fields on and off.
    /// Why:   this proof needs no recording, so it runs on every computer.
    /// ELI18: Run the fire with the ash and without it. The fire must be the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void Snapshot_FieldsOnAndOff_HasTheSameFire()
    {
        // Arrange
        Run off = Go(false);

        // Act
        Run on = On.Value;

        // Assert
        Run.AssertSame(on, off, Run.Every(60, End), "on and off", Added);
    }

    /// <summary>
    /// What:  the share of the leaf water that is gone stays between 0 and 1, and some cells have dried.
    /// Why:   a share above 1 breaks the colour of the plants; a field of zeros would pass every other limit.
    /// ELI18: A leaf can lose all its water, and not more.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void LeafLayer_ForestFire_StaysBetweenZeroAndOne()
    {
        // Arrange
        Run run = On.Value;

        // Act
        float[] lost = Last(run, DerivedFields.LeafLayer);

        // Assert
        Assert.IsTrue(lost.All(v => v is >= 0 and <= 1) && lost.Any(v => v > 0), $"from {lost.Min()} to {lost.Max()}");
    }

    /// <summary>
    /// What:  no leaf has dried farther than 8 cells from burnt ground.
    /// Why:   brown leaves far from the fire would show a fire that is not there.
    /// ELI18: Only leaves close to the fire may turn brown.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void LeafLayer_ForestFire_IsZeroFarFromTheFire()
    {
        // Arrange
        SimSnapshot s = On.Value.Snaps[End];
        float[] lost = s.Layers![DerivedFields.LeafLayer];
        int nx = s.Fire.Grid.Nx, ny = s.Fire.Grid.Ny;
        bool Near(int k)
        {
            for (int j = Math.Max(0, k / nx - 9); j <= Math.Min(ny - 1, k / nx + 9); j++)
                for (int i = Math.Max(0, k % nx - 9); i <= Math.Min(nx - 1, k % nx + 9); i++)
                    if (s.Fire.ArrivalTime[j * nx + i] <= End) return true;
            return false;
        }

        // Act
        int far = Enumerable.Range(0, lost.Length).Count(k => lost[k] > 0 && !Near(k));

        // Assert
        Assert.AreEqual(0, far);
    }

    /// <summary>
    /// What:  updating the leaves every 30 s gives the share of an update at each step, to 0.10 on average over the cells that dried.
    /// Why:   the longer time saves cost; without the heat just before the front it lost two in three of the dry cells.
    /// ELI18: We look at the leaves less often to save time. The result must stay nearly the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void LeafLayer_UpdateEvery30Seconds_AgreesWithEachStep()
    {
        // Arrange
        Run each = Run.To(Fire(), End, new SimulationOptions { Tier = TierRequest.Fast, Derived = new DerivedOptions { LeafDrying = true, LeafUpdateSeconds = 0 } });
        float[] a = Last(each, DerivedFields.LeafLayer);

        // Act
        float[] b = Last(On.Value, DerivedFields.LeafLayer);

        // Assert
        int[] dried = [.. Enumerable.Range(0, a.Length).Where(k => a[k] > 0 || b[k] > 0)];
        double mean = dried.Average(k => Math.Abs(a[k] - (double)b[k]));
        Assert.IsTrue(dried.Length > 100 && mean <= 0.10, $"mean difference {mean:F3} over {dried.Length} cells, dry {a.Count(v => v >= 1)} and {b.Count(v => v >= 1)}");
    }

    /// <summary>
    /// What:  going back to 15 minutes and running on gives the same ash and the same dry leaves, bit for bit.
    /// Why:   the replay after a rewind starts from a checkpoint; a field left out of it would stay in the future.
    /// ELI18: Go back in time and run again. You must see the same ash and the same leaves.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void Rewind_ThenRunOn_GivesTheSameFields()
    {
        // Arrange
        Run run = Go(true);
        float[] ash = Last(run, DerivedFields.AshLayer), lost = Last(run, DerivedFields.LeafLayer);

        // Act
        run.Sim.Rewind(900);
        run.Snaps.Remove(End);
        run.Sim.Advance(End);

        // Assert
        Assert.IsTrue(ash.SequenceEqual(Last(run, DerivedFields.AshLayer)) && lost.SequenceEqual(Last(run, DerivedFields.LeafLayer)));
    }

    /// <summary>
    /// What:  the fields are the same, bit for bit, on 1 and on 4 threads with the 3-D air.
    /// Why:   two computers would show two maps of the same fire.
    /// ELI18: The number of workers must not change the result.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void Snapshot_OneAndFourThreads_HasTheSameFields()
    {
        // Arrange
        Run one = Go(true, 1, TierRequest.Standard, 600);

        // Act
        Run four = Go(true, 4, TierRequest.Standard, 600);

        // Assert
        Run.AssertSame(one, four, Run.Every(60, 600), "1 and 4 threads");
    }
}
