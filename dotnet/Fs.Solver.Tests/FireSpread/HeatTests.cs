// The heat of a cell over the time in which the front crosses it (HeatParams.FollowsFront).
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Tests.Studies;

namespace Fs.Solver.Tests.FireSpread;

[TestClass]
public sealed class HeatTests
{
    private const double Step = 12;

    /// <summary>A round island of heath, 200 m to its shore, in ground that cannot burn; a circle of 60 m is lit in it.</summary>
    private static Scenario Island(bool follows, string rule)
    {
        var terrain = SpreadKit.SyntheticTerrain(1200, 30, (_, _) => 500);
        var fuel = SpreadKit.UniformFuel(terrain.Grid, FuelType.Heath, (x, y, _) => Math.Sqrt(x * x + y * y) > 200 ? FuelType.NonFuel : null);
        Scenario s = SpreadKit.Make(terrain, fuel, new Air(WindKmh: 7.2), p =>
        {
            GrassFireStudy.Rules[rule]?.Invoke(p);
            p.Heat.FollowsFront = follows;
        });
        s.Point(-100, 0, 60);
        return s;
    }

    /// <summary>Heat (kJ/m²) of every cell over the whole fire.</summary>
    private static double[] HeatOfTheWholeFire(Scenario s)
    {
        var sum = new double[s.G.Nx * s.G.Ny];
        SpreadKit.Run(s, 4 * 3600, Step, onStep: _ =>
        {
            float[] q = s.Model.HeatRelease();
            for (int k = 0; k < q.Length; k++) sum[k] += q[k] * Step;
        });
        return sum;
    }

    /// <summary>
    /// What:  the heat of every cell of an island of heath over the whole fire, with the option on against off, with today's front and the corrected one.
    /// Why:   the fire would warm the air with more or less heat than its fuel holds, and nothing else would show it.
    /// ELI18: Each square gives the same heat in all. Only the time at which it gives the heat changes.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow("today")]
    [DataRow("all")]
    public void HeatRelease_FollowsFront_GivesTheSameHeatInEveryCell(string rule)
    {
        // Arrange
        double[] off = HeatOfTheWholeFire(Island(false, rule));

        // Act
        double[] on = HeatOfTheWholeFire(Island(true, rule));

        // Assert
        double worst = Enumerable.Range(0, off.Length).Max(k => off[k] > 0 ? Math.Abs(on[k] / off[k] - 1) : on[k] > 0 ? 1 : 0);
        Assert.IsGreaterThan(100, off.Count(q => q > 0));
        Assert.IsLessThan(1e-5, worst);
    }

    /// <summary>
    /// What:  the arrival times of the same fire with the option on and off, in a wind that does not feel the heat.
    /// Why:   the option would change where the fire goes, not only when the heat comes.
    /// ELI18: The fire goes to the same places at the same times.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_FollowsFront_KeepsTheArrivalTimes()
    {
        // Arrange
        Scenario off = Island(false, "all"), on = Island(true, "all");
        SpreadKit.Run(off, 1800);

        // Act
        SpreadKit.Run(on, 1800);

        // Assert
        CollectionAssert.AreEqual(off.Model.Field.ArrivalTime, on.Model.Field.ArrivalTime);
    }

    /// <summary>
    /// What:  the heat of a run continued from a checkpoint in a new model, against the run without a stop, with the option on.
    /// Why:   going back in time would give another heat, because the cells that the front has only entered were lost.
    /// ELI18: The app saves the fire and loads it again. The heat goes on as if nothing happened.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Restore_FollowsFront_GivesTheSameHeatAsAnUninterruptedRun()
    {
        // Arrange
        Scenario a = Island(true, "all"), b = Island(true, "all");
        SpreadKit.Run(a, 420);
        FireSpreadCheckpoint saved = a.Model.Checkpoint();
        var first = new List<double>();
        var second = new List<double>();
        SpreadKit.Run(a, 600, onStep: _ => first.Add(a.Model.FirePowerW()));

        // Act
        b.Model.Restore(saved);
        SpreadKit.Run(b, 600, onStep: _ => second.Add(b.Model.FirePowerW()));

        // Assert
        CollectionAssert.AreEqual(first, second);
    }

    /// <summary>
    /// What:  the size of the saved state of the cells with every option on, with the limit of the test without them.
    /// Why:   the first version kept four numbers for every cell the fire had touched and went over the limit, so the history for going back in time would
    ///        fill the memory.
    /// ELI18: The options need a little more memory in a saved state. It stays under the limit.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Checkpoint_EveryOption_StaysWithinTheSizeLimit()
    {
        // Arrange
        Scenario s = StateTests.Busy(@params: GrassFireStudy.Rules["everything"]);
        SpreadKit.Run(s, 600);

        // Act
        FireSpreadCheckpoint saved = s.Model.Checkpoint();

        // Assert
        long bytes = saved.Cells.Arrays.Values.Sum(v => (long)Buffer.ByteLength(v)) + 12L * saved.Growth!.Cells.Length + 4L * saved.Heat!.Entered.Length + 16L * saved.Heat.Share.Length;
        Assert.IsLessThan((long)s.G.Nx * s.G.Ny * 30 + saved.Cells.Touched.Length * 260L, bytes);
    }

    /// <summary>
    /// What:  the share of a cell behind a straight front, for fronts along the cells and at 45 degrees.
    /// Why:   a wrong share gives the heat too early or too late.
    /// ELI18: A line cuts a square. We know how large each part is.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(0.0, 1.0, 0.0, 0.5)]
    [DataRow(0.25, 1.0, 0.0, 0.75)]
    [DataRow(-0.5, 0.0, -1.0, 0.0)]
    [DataRow(0.6, 0.0, 1.0, 1.0)]
    [DataRow(0.0, 0.7071067811865476, -0.7071067811865476, 0.5)]
    [DataRow(-0.35355339059327373, 0.7071067811865476, 0.7071067811865476, 0.125)]
    [DataRow(0.35355339059327373, 0.7071067811865476, 0.7071067811865476, 0.875)]
    public void ShareBehind_StraightFront_GivesTheCutArea(double depth, double nx, double ny, double share)
    {
        // Arrange
        double found;

        // Act
        found = FireSpreadModel.ShareBehind(depth, nx, ny);

        // Assert
        Assert.AreEqual(share, found, 1e-12);
    }
}
