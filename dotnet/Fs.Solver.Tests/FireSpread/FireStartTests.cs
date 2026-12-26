// The start of a fire by width and fuel (D44, BuildParams.ByWidthAndFuel): the table of the specification and the properties it asks for.
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Tests.Studies;

namespace Fs.Solver.Tests.FireSpread;

[TestClass]
public sealed class FireStartTests
{
    private static readonly Action<SpreadParams> Rule = p => p.Build.ByWidthAndFuel = true;

    /// <summary>
    /// What:  growth rate, start value and share of full speed for the 26 rows of the specification (section 5).
    /// Why:   a wrong constant would make every new fire too slow or too fast, and no picture would show it.
    /// ELI18: A new fire is slow. The app calculates how slow. The numbers must be those of the study.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(2, 20, 1, 6, 4, 0, false, 0, 0.215000, 0.000000, 0.100000)]
    [DataRow(2, 20, 1, 6, 4, 0, false, 5, 0.215000, 0.000000, 0.658702)]
    [DataRow(2, 20, 1, 6, 4, 0, false, 10, 0.215000, 0.000000, 0.883516)]
    [DataRow(2, 20, 1, 6, 4, 30, false, 0, 0.215000, 1.268457, 0.718735)]
    [DataRow(2, 20, 1, 6, 4, 50, false, 0, 0.215000, 1.716135, 0.820240)]
    [DataRow(2, 20, 1, 6, 4, 50, false, 2, 0.215000, 1.716135, 0.883065)]
    [DataRow(2, 20, 1, 6, 4, 200, false, 0, 0.215000, 2.302585, 0.900000)]
    [DataRow(2, 60, 1, 6, 4, 50, false, 0, 0.215000, 1.332456, 0.736172)]
    [DataRow(2, 90, 1, 6, 4, 50, false, 0, 0.215000, 1.332456, 0.736172)]
    [DataRow(1, 10, 3, 6, 10, 0, false, 10, 0.052000, 0.000000, 0.405479)]
    [DataRow(1, 10, 3, 6, 15, 0, false, 10, 0.106000, 0.000000, 0.653544)]
    [DataRow(1, 10, 3, 10, 15, 0, false, 10, 0.037000, 0.000000, 0.309266)]
    [DataRow(1, 20, 3, 6, 15, 0, false, 10, 0.140455, 0.000000, 0.754523)]
    [DataRow(1, 40, 3, 6, 15, 0, false, 10, 0.180000, 0.000000, 0.834701)]
    [DataRow(1, 40, 3, 6, 15, 0, true, 10, 0.360000, 0.000000, 0.972676)]
    [DataRow(1, 20, 3, 6, 15, 20, false, 0, 0.140455, 1.292186, 0.725330)]
    [DataRow(1, 20, 3, 6, 15, 50, false, 0, 0.140455, 2.302585, 0.900000)]
    [DataRow(1, 20, 3, 6, 15, 20, false, 5, 0.140455, 1.292186, 0.863913)]
    [DataRow(3, 25, 1.2, 8, 10, 0, false, 10, 0.115000, 0.000000, 0.683363)]
    [DataRow(3, 25, 1.2, 8, 10, 10, false, 0, 0.115000, 0.141850, 0.132248)]
    [DataRow(3, 25, 1.2, 8, 10, 20, false, 0, 0.115000, 0.331663, 0.282271)]
    [DataRow(3, 25, 1.2, 8, 10, 30, false, 0, 0.115000, 1.067938, 0.656283)]
    [DataRow(3, 25, 1.2, 8, 10, 50, false, 0, 0.115000, 2.302585, 0.900000)]
    [DataRow(4, 25, 3, 8, 10, 0, false, 10, 0.115000, 0.000000, 0.683363)]
    [DataRow(4, 25, 3, 8, 10, 20, false, 0, 0.115000, 1.058000, 0.652851)]
    [DataRow(4, 25, 3, 8, 10, 50, false, 0, 0.115000, 2.302585, 0.900000)]
    public void ShareOf_RowOfTheSpecification_GivesItsThreeNumbers(
        int family, double u10, double wrf, double moisture, double load, double width, bool eruptive, double minutes, double rate, double start, double share)
    {
        // Arrange
        const double tolerance = 1e-6;

        // Act
        double k = SpreadMath.GrowthRate(family, u10, wrf, moisture, load, eruptive);
        double g0 = SpreadMath.HeadStart(family, width, u10, k);
        double b = SpreadMath.ShareOf(g0 + k * minutes);

        // Assert
        Assert.AreEqual(rate, k, tolerance);
        Assert.AreEqual(start, g0, tolerance);
        Assert.AreEqual(share, b, tolerance);
    }

    /// <summary>
    /// What:  the start share for lines of 0 to 300 m, in the four families of fuel, in weak and strong wind.
    /// Why:   a wider line could start slower than a narrow one.
    /// ELI18: A long line of fire never starts slower than a short line.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void HeadStart_WiderLine_NeverStartsSlower(int family)
    {
        // Arrange
        var falls = new List<string>();

        // Act
        foreach (double u in new[] { 0.0, 10, 30, 80 })
        {
            double k = SpreadMath.GrowthRate(family, u, 3, 6, 15), last = -1;
            for (double w = 0; w <= 300; w += 1)
            {
                double b = SpreadMath.ShareOf(SpreadMath.HeadStart(family, w, u, k));
                if (b < last || b is < 0.1 or > 0.9 + 1e-12) falls.Add($"wind {u}, width {w}: {b} after {last}");
                last = b;
            }
        }

        // Assert
        Assert.AreEqual("", string.Join("; ", falls));
    }

    private static Scenario Grass(Action<SpreadParams>? rule, double cell = 20)
    {
        var terrain = SpreadKit.SyntheticTerrain(2400, cell, (_, _) => 500);
        return SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.Grassland), new Air(WindKmh: 20, MoisturePct: 6), rule);
    }

    /// <summary>
    /// What:  the share of full speed of every burnt cell from one minute to the next in a whole fire.
    /// Why:   a fire would slow down for no reason, or a cell would take the state of a younger neighbour.
    /// ELI18: A new fire gets faster and faster. It never gets slower by itself.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_GrowingFire_ShareNeverGoesDown()
    {
        // Arrange
        Scenario s = Grass(Rule);
        s.Point(-900, 0);
        var last = new float[s.G.Nx * s.G.Ny];
        int falls = 0;

        // Act
        SpreadKit.Run(s, 1500, onStep: _ =>
        {
            float[] now = s.Model.Aux().Build;
            for (int k = 0; k < now.Length; k++)
            {
                if (now[k] < last[k] - 1e-6f || now[k] > 1) falls++;
                last[k] = now[k];
            }
        });

        // Assert
        Assert.AreEqual(0, falls);
        Assert.IsGreaterThan(0.95f, last.Max());
    }

    /// <summary>
    /// What:  the arrival times of a line without length against those of a point at the same place.
    /// Why:   the rule would read "line" as "wide", and give a match the speed of a front.
    /// ELI18: A line with no length is a point.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Ignite_LineWithoutLength_BurnsAsAPoint()
    {
        // Arrange
        Scenario line = Grass(Rule), point = Grass(Rule);
        line.Line(-900, 0, -900, 0);
        point.Point(-900, 0);

        // Act
        SpreadKit.Run(line, 900);
        SpreadKit.Run(point, 900);

        // Assert
        CollectionAssert.AreEqual(point.Model.Field.ArrivalTime, line.Model.Field.ArrivalTime);
    }

    /// <summary>
    /// What:  how far a 200 m line and a point have run after five minutes with the rule.
    /// Why:   the width of what was lit would not count, and the rule would do nothing for the fires it was made for.
    /// ELI18: A long line of fire runs at almost full speed at once. A small fire needs time.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Ignite_LongLine_RunsAheadOfAPoint()
    {
        // Arrange
        Scenario line = Grass(Rule), point = Grass(Rule);
        line.Line(-900, -100, -900, 100);
        point.Point(-900, 0);

        // Act
        SpreadKit.Run(line, 300);
        SpreadKit.Run(point, 300);

        // Assert
        Assert.IsGreaterThan(1.3 * Arrivals.Reach(point.G, point.Model.Field.ArrivalTime, 300, -900, 0, 90), Arrivals.Reach(line.G, line.Model.Field.ArrivalTime, 300, -900, 0, 90));
    }

    /// <summary>
    /// What:  a run continued from a checkpoint in a new model, against the run without a stop, with the rule on.
    /// Why:   going back in time would give another fire, because the numbers of a pass that is not over yet were lost.
    /// ELI18: The app saves the fire and loads it again. The fire then goes on as if nothing happened.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Restore_WithTheRule_GivesTheSameBitsAsAnUninterruptedRun()
    {
        // Arrange
        Scenario a = Grass(Rule);
        a.Line(-900, -20, -900, 20);
        SpreadKit.Run(a, 420);
        FireSpreadCheckpoint saved = a.Model.Checkpoint();
        SpreadKit.Run(a, 600);
        Scenario b = Grass(Rule);

        // Act
        b.Model.Restore(saved);
        SpreadKit.Run(b, 600);

        // Assert
        CollectionAssert.AreEqual(a.Model.Field.ArrivalTime, b.Model.Field.ArrivalTime);
    }

    /// <summary>
    /// What:  the size of the per-cell state in a checkpoint with the rule on, with the limit of the test without it.
    /// Why:   the first version kept four numbers for each cell and went over the limit, so the history for going back in time would fill the memory.
    /// ELI18: The rule needs a little more memory in a saved state. It stays under the limit.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Checkpoint_WithTheRule_StaysWithinTheSizeLimit()
    {
        // Arrange
        Scenario s = StateTests.Busy(@params: Rule);
        SpreadKit.Run(s, 600);

        // Act
        FireSpreadCheckpoint saved = s.Model.Checkpoint();

        // Assert
        long bytes = saved.Cells.Arrays.Values.Sum(v => (long)Buffer.ByteLength(v)) + 12L * saved.Growth!.Cells.Length;
        Assert.IsLessThan((long)s.G.Nx * s.G.Ny * 30 + saved.Cells.Touched.Length * 260L, bytes);
    }

    /// <summary>
    /// What:  the arrival times of a fire turned with its ground and its wind by one, two and three quarter turns.
    /// Why:   the first version of the rule read neighbours that the same pass had just changed, so the result depended on the order of the cells.
    /// ELI18: We turn the hills, the wind and the start of the fire. The fire must turn with them.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(101)]
    [DataRow(102)]
    [DataRow(103)]
    [DataRow(104)]
    [DataRow(105)]
    [DataRow(106)]
    [DataRow(107)]
    [DataRow(108)]
    public void Advance_MapTurnedByQuarterTurns_TurnsTheFire(int seed)
    {
        // Arrange
        const double toleranceS = 0.01; // rotation.toleranceMeasuredS of src/sim/validation/passMarks.json
        DrawnCase c = DrawnCase.Draw(seed, 2400);
        static float[] Burn(DrawnCase c)
        {
            var sim = new Synth
            {
                Extent = 2400, Elevation = c.Elevation, WindKmh = c.WindKmh, WindFromDeg = c.WindFromDeg, Duration = 3600, MoisturePct = 8, Heating = false, Spread = Rule,
                Ignitions = [Synth.Point(c.X, c.Y, 30)],
            }.Start();
            sim.Advance(3600);
            return sim.StateView().Fire.ArrivalTime;
        }
        float[] first = Burn(c);
        int n = (int)Math.Round(Math.Sqrt(first.Length));

        // Act
        double worst = 0;
        for (int q = 1; q <= 3; q++)
        {
            float[] turned = Burn(c.Turned(q));
            for (int k = 0; k < first.Length; k++)
            {
                int i = k % n, j = k / n;
                for (int t = 0; t < q; t++) (i, j) = (n - 1 - j, i);
                float a = first[k], b = turned[j * n + i];
                if (a != b) worst = Math.Max(worst, float.IsFinite(a) && float.IsFinite(b) ? Math.Abs(a - b) : double.PositiveInfinity);
            }
        }

        // Assert
        Assert.IsGreaterThan(100, first.Count(float.IsFinite));
        Assert.IsLessThanOrEqualTo(toleranceS, worst);
    }
}
