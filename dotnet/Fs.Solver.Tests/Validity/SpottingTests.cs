// The embers of a whole run, src/sim/validation/spotting.test.ts (V9 and the ridge), with its marks. The fire is that of the model.
using Fs.Solver.Core;
using Fs.Solver.Embers;
using Fs.Solver.Tests.Studies;
using static Fs.Solver.Tests.Validity.ValidityKit;

namespace Fs.Solver.Tests.Validity;

[TestClass]
public sealed class SpottingTests
{
    /// <summary>The distance (m) that a share of the landings, by weight, does not pass.</summary>
    static double Quantile(IEnumerable<EmberLandingEvent> landings, double share)
    {
        EmberLandingEvent[] order = [.. landings.OrderBy(e => e.Travel)];
        double sum = 0, total = order.Sum(e => e.Weight);
        return order.FirstOrDefault(e => (sum += e.Weight) >= share * total)?.Travel ?? double.NaN;
    }

    /// <summary>
    /// What:  V9. How far 95 % of the embers that can light a fire go, on flat ground at a fire danger index of 25, 50 and 100: in that order, and from half
    ///        to twice the distance of the McArthur Mk5 meter.
    /// Why:   spot fires would land at a distance that nobody has seen.
    /// ELI18: On a worse day, embers fly farther. We compare the distance with the rule of the fire services.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(QualityTier.Fast)]
    [DataRow(QualityTier.Standard)]
    public void Advance_WorseFireDanger_ThrowsEmbersFarther(QualityTier tier)
    {
        // Arrange
        double[] winds = [7.5, 37.1, 66.7], meter = [1290, 2950, 6250];
        double Reach(double wind)
        {
            // The strongest fire starts farther west and stops earlier: its embers must land on the map.
            double x = wind > 50 ? -4300 : -4000, until = wind > 50 ? 1500 : 2700;
            var landings = new List<EmberLandingEvent>();
            Watched.Run(new Synth
            {
                Extent = 9000, TemperatureC = 34, Rh = 18, WindKmh = wind, Duration = 2 * Hour, Tier = tier, Ignitions = [Synth.Line((x, -1000), (x, 1000))],
                Options = o => (o.Embers, o.MaxEmbers) = (true, 4000), OnLanding = e => { if (e.P >= 0.05) landings.Add(e); },
            }, until, 300);
            return Quantile(landings, 0.95);
        }

        // Act
        double[] reach = [.. winds.Select(Reach)];
        Record($"V9 {tier}", new { p95M = reach });

        // Assert
        string got = string.Join(' ', reach);
        Assert.IsTrue(reach[0] < reach[1] && reach[1] < reach[2], got);
        for (int i = 0; i < 3; i++) Assert.IsTrue(reach[i] / meter[i] is >= 0.5 and <= 2, $"{got} against {string.Join(' ', meter)}");
    }

    /// <summary>
    /// What:  embers thrown just before the top of a ridge fall more than 50 m below their start in the valley behind, and go at least 90 % as far as on
    ///        flat ground.
    /// Why:   a fire that stops at the ridge would look safe for those in the valley behind it.
    /// ELI18: Embers fly over the hill and fall into the valley. They fall for a longer time, so they go far.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_FireBelowARidge_ThrowsEmbersIntoTheValleyBehind()
    {
        // Arrange
        static List<EmberLandingEvent> Over(bool ridge)
        {
            var landings = new List<EmberLandingEvent>();
            GridSpec g = Watched.Run(new Synth
            {
                Extent = 7000, WindKmh = 40, Duration = 2 * Hour, Elevation = ridge ? (x, _) => MountainTests.Ridge(x) : (_, _) => 500, Ignitions = [Synth.Line((-1500, -600), (-1500, 600))],
                Options = o => (o.Embers, o.MaxEmbers) = (true, 4000), OnLanding = e => { if (e.P >= 0.05 && e.MaxHeightAGL > 20) landings.Add(e); },
            }, Hour, 600).Grid;
            // From the last 400 m before the top, to a place behind it.
            return [.. landings.Where(e => e.X > 100 && g.X0 + e.SourceCell % g.Nx * g.CellSize is > -400 and <= 0)];
        }

        // Act
        List<EmberLandingEvent> behind = Over(true), flat = Over(false);
        double drop = behind.Sum(e => e.RidgeDrop * e.Weight) / Math.Max(1e-9, behind.Sum(e => e.Weight)), far = Quantile(behind, 0.95), farFlat = Quantile(flat, 0.95);
        Record("ridge spotting", new { landings = behind.Count, landingsFlat = flat.Count, dropM = drop, p95M = far, p95FlatM = farFlat });

        // Assert
        Assert.IsTrue(behind.Count > 10 && flat.Count > 10, $"{behind.Count} and {flat.Count} landings");
        Assert.IsGreaterThan(50, drop);
        Assert.IsGreaterThanOrEqualTo(0.9 * farFlat, far);
    }
}
