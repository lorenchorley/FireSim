// The scenarios on the fire and its own wind of src/sim/validation/coupling.test.ts (V15, V22), in whole runs, with its marks.
using Fs.Scenario;
using Fs.Solver.Core;
using Fs.Solver.Tests.Studies;
using static Fs.Solver.Tests.Validity.ValidityKit;

namespace Fs.Solver.Tests.Validity;

[TestClass]
public sealed class CouplingTests
{
    static readonly Dictionary<QualityTier, (Watched Run, double Most)> PlumeRuns = [];

    /// <summary>A line fire on flat forest in catastrophic air with a light wind of 10 km/h, and its largest convective number.</summary>
    static (Watched Run, double Most) Plume(QualityTier tier)
    {
        lock (PlumeRuns)
        {
            if (PlumeRuns.TryGetValue(tier, out var known)) return known;
            var origin = new LatLon { Lat = -33.715, Lon = 150.285 };
            double start = Time.LmstToUtc("2025-12-30", 12, origin.Lon), most = 0;
            WeatherSeries weather = Presets.WeatherPresets["catastrophic-black-summer"].Build(start, 4, new PresetSite { Location = origin, SourceElevation = 500 });
            foreach (WeatherHour h in weather.Hours) (h.WindSpeed10, h.WindGust10) = (10 / 3.6, 15 / 3.6);
            Watched r = Watched.Run(
                new Synth { Extent = 6000, StartUtc = DateTime.UnixEpoch.AddMilliseconds(start), Duration = 3 * Hour, Weather = weather, Tier = tier, Ignitions = [Synth.Line((-1500, -700), (-1500, 700))] },
                2 * Hour, 300, (sim, _) => most = Math.Max(most, sim.Stats().ConvectiveNumber));
            Record($"V15 {tier}", new { convectiveNumber = most, maxIntensity = r.Sim.Stats().MaxIntensity, cards = r.Kinds });
            return PlumeRuns[tier] = (r, most);
        }
    }

    /// <summary>
    /// What:  V15. In hot, dry air with a light wind the convective number reaches 10, and the card on a plume-dominated fire comes.
    /// Why:   the app would not warn of a fire that makes its own weather.
    /// ELI18: A very hot fire in a light wind makes its own wind. The program must say so.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(QualityTier.Fast)]
    [DataRow(QualityTier.Standard)]
    public void Advance_HotDryAirAndLightWind_GivesAPlumeDominatedFire(QualityTier tier)
    {
        // Arrange, Act
        var (run, most) = Plume(tier);

        // Assert
        Assert.IsGreaterThanOrEqualTo(10, most);
        Assert.IsTrue(run.Has(InsightKind.PlumeDominated), run.Kinds);
    }

    /// <summary>
    /// What:  V15. The same fire gives the card on the wind that a fire makes.
    /// Why:   the card once stayed away at this intensity, because the wind beside the front changed from one minute to the next.
    /// ELI18: The fire pulls air to itself. The program must say so.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_HotDryAirAndLightWind_GivesTheFireWindCard()
    {
        // Arrange, Act
        Watched run = Plume(QualityTier.Fast).Run;

        // Assert
        Assert.IsTrue(run.Has(InsightKind.FireInducedWind), run.Kinds);
    }

    static readonly Lazy<(Watched Off, Watched On)> Heads = new(() =>
    {
        Watched Fire(double coupling) => Watched.Run(
            new Synth { Extent = 6000, Duration = 2 * Hour, MoisturePct = 8, Ignitions = [Synth.Line((-2000, -1000), (-2000, 1000))], Options = o => o.Coupling = coupling }, 2 * Hour, 1800);
        return (Fire(0), Fire(1));
    });

    /// <summary>
    /// What:  V22. The head of a 2 km line fire has the same speed with and without the fire's own wind, to 5 %.
    /// Why:   the fuel formula already holds the effect of the fire on the wind, and it would count twice.
    /// ELI18: The formula for the speed comes from real fires, with their own wind. That wind must not be added again.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_FireWindOnAndOff_GivesTheSameHeadSpeed()
    {
        // Arrange
        var (off, on) = Heads.Value;

        // Act
        double a = off.Speed(-2000, 0, 90, 600, 1800), b = on.Speed(-2000, 0, 90, 600, 1800);
        Record("V22 fast", new { offMh = a, onMh = b, ratio = b / a });

        // Assert
        Assert.IsLessThanOrEqualTo(0.05, Math.Abs(b / a - 1), $"{a} m/h without, {b} m/h with");
    }

    /// <summary>
    /// What:  V22. Without the coupling the fire makes no wind anywhere.
    /// Why:   the option to switch it off would not switch it off.
    /// ELI18: We switch off the wind of the fire. Then there must be none.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_FireWindOff_HasNone()
    {
        // Arrange
        SimStateView v = Heads.Value.Off.Sim.StateView();
        // Act
        int cells = v.FireIndU.Concat(v.FireIndV).Count(x => x != 0);
        // Assert
        Assert.AreEqual(0, cells);
    }

    /// <summary>
    /// What:  V22. With the coupling, the wind of the fire blows into the fire on more than 60 % of the edge.
    /// Why:   a wind with the wrong sign would push the fire outwards.
    /// ELI18: Hot air goes up over the fire, and air comes in from the sides. So the wind must go to the fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_FireWindOn_BlowsIntoTheFire()
    {
        // Arrange
        SimStateView v = Heads.Value.On.Sim.StateView();
        int[] windy = [.. v.Aux.Front.Where(k => Speed(v, k) >= 0.05)];

        // Act
        double share = windy.Count(k => Along(v, k) < 0) / (double)Math.Max(1, windy.Length);
        Record("V22 inward", new { cells = windy.Length, share });

        // Assert
        Assert.IsGreaterThan(0.6, share, $"{windy.Length} cells");
    }

    static double Speed(SimStateView v, int k) => Math.Sqrt((double)v.FireIndU[k] * v.FireIndU[k] + (double)v.FireIndV[k] * v.FireIndV[k]);

    /// <summary>The wind of the fire along the outward normal of the edge.</summary>
    static double Along(SimStateView v, int k) => (double)v.FireIndU[k] * v.Aux.FrontNormalX[k] + (double)v.FireIndV[k] * v.Aux.FrontNormalY[k];

    /// <summary>
    /// What:  V22 with the 3-D air. The head has the same speed with and without the coupling, to 5 %, and the wind of the fire blows into most of the flanks.
    /// Why:   the 3-D air once pushed the head to 1.7 times its speed.
    /// ELI18: The full air model must also not add the wind of the fire two times.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_FireWindInThe3DAir_KeepsTheHeadSpeedAndDrawsAirIntoTheFlanks()
    {
        // Arrange
        Watched Fire(double coupling) => Watched.Run(new Synth
        {
            Extent = 9000, TemperatureC = 34, Rh = 18, Duration = 2 * Hour, Tier = QualityTier.Standard, Ignitions = [Synth.Line((-4000, -1000), (-4000, 1000))], Options = o => o.Coupling = coupling,
        }, Hour, 1800);

        // Act
        double a = Fire(0).Speed(-4000, 0, 90, 1000, 2500);
        Watched on = Fire(1);
        double b = on.Speed(-4000, 0, 90, 1000, 2500);
        SimStateView v = on.Sim.StateView();
        int[] flank = [.. v.Aux.Front.Where(k => Math.Abs(v.Aux.FrontNormalX[k]) < 0.5 && Speed(v, k) >= 0.05)];
        int inward = flank.Count(k => Along(v, k) < 0);
        Record("V22 standard", new { offMh = a, onMh = b, ratio = b / a, flank = flank.Length, inward });

        // Assert
        Assert.IsLessThanOrEqualTo(0.05, Math.Abs(b / a - 1), $"{a} m/h without, {b} m/h with");
        Assert.IsGreaterThan(0.5 * flank.Length, inward, $"{flank.Length} flank cells");
    }
}
