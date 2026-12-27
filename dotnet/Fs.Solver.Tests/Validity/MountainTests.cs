// The sideways runs on a lee slope of src/sim/validation/mountain.test.ts (V10), in whole runs, with its marks: a ridge of 300 m, 20 degrees
// towards the wind and 28 degrees behind, a west wind, litter at 6 %, and a point fire on the side towards the wind.
using Fs.Solver.Core;
using Fs.Solver.Tests.FireSpread;
using Fs.Solver.Tests.Studies;
using static Fs.Solver.Tests.Validity.ValidityKit;

namespace Fs.Solver.Tests.Validity;

[TestClass]
public sealed class MountainTests
{
    public static double Ridge(double x) => 500 + Math.Max(0, 300 + (x < 0 ? Math.Tan(20 * SpreadKit.Deg) : -Math.Tan(28 * SpreadKit.Deg)) * x);

    static readonly Dictionary<(double, bool), (Watched Run, double[] Tip)> Runs = [];

    /// <summary>The run, and for each minute how far (m) along the upper lee slope the fire has gone to the side.</summary>
    static (Watched Run, double[] Tip) Lee(double windKmh, bool mountain)
    {
        lock (Runs)
        {
            if (Runs.TryGetValue((windKmh, mountain), out var known)) return known;
            var tip = new List<double>();
            Watched r = Watched.Run(new Synth
            {
                Extent = 6000, Elevation = (x, _) => Ridge(x), WindKmh = windKmh, Duration = 3 * Hour, MoisturePct = 6, Ignitions = [Synth.Point(-500, 0, 30)], Options = o => o.MountainPhenomena = mountain,
            }, 2 * Hour, 60, (sim, t) =>
            {
                GridSpec g = sim.Terrain.Grid;
                float[] arrival = sim.StateView().Fire.ArrivalTime;
                tip.Add(Enumerable.Range(0, g.Ny).Select(j => g.Y0 + j * g.CellSize).Where(y => y >= 0 && arrival[Grid.CellAt(g, 45, y)] <= t).Append(-1).Max());
            });
            return Runs[(windKmh, mountain)] = (r, [.. tip]);
        }
    }

    /// <summary>Mean speed (km/h) to the side on the upper lee slope.</summary>
    static double Sideways(Watched r, double y0, double y1) => 3.6 * (y1 - y0) / (Arrivals.At(r.Grid, r.Arrival, 45, y1) - Arrivals.At(r.Grid, r.Arrival, 45, y0));

    /// <summary>The share of the burnt lee cells that burnt in a sideways run.</summary>
    static double Share(Watched r)
    {
        FireField f = r.Sim.StateView().Fire;
        int[] lee = [.. Enumerable.Range(0, f.Ros.Length).Where(k => float.IsFinite(f.ArrivalTime[k]) && r.Grid.X0 + k % r.Grid.Nx * r.Grid.CellSize is > 0 and < 560)];
        return lee.Count(k => f.Driver[k] == (byte)SpreadDriver.LateralVorticity) / (double)Math.Max(1, lee.Length);
    }

    /// <summary>The time (minutes, 5 to 20) after which the advance of the tip looks most like itself.</summary>
    static int Pulse(double[] tip)
    {
        int from = Array.FindIndex(tip, y => y >= 150), to = Array.FindIndex(tip, y => y >= 2700);
        double[] steps = [.. Enumerable.Range(from, (to > 0 ? to : tip.Length) - 1 - from).Select(i => tip[i + 1] - tip[i])];
        double mean = steps.Average();
        return Enumerable.Range(5, 16).MaxBy(lag => Enumerable.Range(0, steps.Length - lag).Sum(i => (steps[i] - mean) * (steps[i + lag] - mean)) / (steps.Length - lag));
    }

    /// <summary>
    /// What:  V10. In 40 km/h of wind the fire runs to the side on the lee slope at 1.5 to 3 km/h, and three times as fast as without the mountain phenomena.
    /// Why:   the sudden widening of a fire behind a ridge would not show, or would look faster than has been seen.
    /// ELI18: Behind a hill the wind turns round. It can pull the fire to the side, fast.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_StrongWindOverARidge_RunsSideways()
    {
        // Arrange
        Watched on = Lee(40, true).Run, off = Lee(40, false).Run;

        // Act
        double with = Sideways(on, 300, 2400), without = Sideways(off, 150, 450);
        Record("V10 sideways", new { withKmh = with, withoutKmh = without });

        // Assert
        Assert.IsGreaterThanOrEqualTo(1.5, with);
        Assert.IsLessThanOrEqualTo(3, with);
        Assert.IsGreaterThan(3 * without, with);
    }

    /// <summary>
    /// What:  V10. The sideways run comes in pulses of 10 to 15 minutes.
    /// Why:   the run would look steady, and a pause would look safe.
    /// ELI18: The fire runs to the side, waits, and runs again. We measure the time between two runs.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_StrongWindOverARidge_Pulses()
    {
        // Arrange
        double[] tip = Lee(40, true).Tip;

        // Act
        int minutes = Pulse(tip);
        Record("V10 pulse", new { minutes });

        // Assert
        Assert.IsTrue(minutes is >= 10 and <= 15, $"{minutes} min");
    }

    /// <summary>
    /// What:  V10. At least 20 % of the lee cells have the sideways run as their reason, and its card comes. In a light wind, or without the mountain
    ///        phenomena, no cell and no card.
    /// Why:   the run would have no explanation, or the card would come where nothing like it happens.
    /// ELI18: The program must explain the run to the side. It must not speak of it when there is none.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(40, true, true)]
    [DataRow(40, false, false)]
    [DataRow(10, true, false)]
    public void Advance_WindOverARidge_ExplainsASidewaysRunOnlyWhereItIs(double windKmh, bool mountain, bool expected)
    {
        // Arrange
        Watched r = Lee(windKmh, mountain).Run;

        // Act
        double share = Share(r);
        bool card = r.Has(InsightKind.VorticityLateralSpread);
        Record($"V10 {windKmh} km/h, mountain {mountain}", new { share, card });

        // Assert
        Assert.AreEqual(expected, card, r.Kinds);
        if (expected) Assert.IsGreaterThanOrEqualTo(0.2, share);
        else Assert.AreEqual(0, share);
    }
}
