// The scenarios on made-up slopes of src/sim/validation/slope.test.ts (V1 to V5 and V11), in whole runs, with its marks.
using Fs.Scenario;
using Fs.Solver.Core;
using Fs.Solver.Tests.FireSpread;
using Fs.Solver.Tests.Studies;
using static Fs.Solver.Tests.Validity.ValidityKit;

namespace Fs.Solver.Tests.Validity;

[TestClass]
public sealed class SlopeTests
{
    static double Tan(double degrees) => Math.Tan(degrees * SpreadKit.Deg);

    /// <summary>The rule for slopes: twice the speed for each ten degrees up, and never less than half of it down.</summary>
    static double Rule(double degrees)
    {
        double s = Math.Pow(2, Math.Abs(degrees) / 10);
        return degrees >= 0 ? Math.Min(16, s) : s / (2 * s - 1);
    }

    static Action<SimOptions> Coupled(double coupling) => o => o.Coupling = coupling;

    /// <summary>
    /// What:  V2. The head of a line fire with 30 km/h of wind: the speed of the fuel formula on flat ground, twice that on 10 degrees uphill.
    /// Why:   wind and slope together would no longer multiply, and an uphill run would look too slow.
    /// ELI18: Wind pushes the fire up a slope. The slope of 10 degrees must make it two times faster.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(0)]
    [DataRow(1)]
    public void Advance_WindUpTheSlope_MultipliesTheTwo(double coupling)
    {
        // Arrange
        Watched Fire(double slope) => Watched.Run(new Synth
        {
            Elevation = (x, _) => 500 + Tan(slope) * x, WindKmh = 30, Duration = Hour, Ignitions = [Synth.Line((-400, -500), (-400, 500))], Options = Coupled(coupling),
        }.Plain(), Hour, 900);
        (double Speed, double Formula, double Wind) Measure(Watched r)
        {
            double u = r.WindKmh(-200, 200, 0);
            return (r.Speed(-400, 0, 90, 200, 600), r.Formula(0, 0, u, 8).Rw, u);
        }

        // Act
        var flat = Measure(Fire(0));
        var slope = Measure(Fire(10));
        Record($"V2 coupling {coupling}", new { flatMh = flat.Speed, flatFormula = flat.Formula, flatWind = flat.Wind, slopeMh = slope.Speed, twiceFormula = 2 * slope.Formula, slopeWind = slope.Wind });

        // Assert
        Assert.IsLessThan(0.01, Math.Abs(flat.Wind / 30 - 1), $"{flat}");
        Assert.IsLessThan(0.05, Math.Abs(flat.Speed / flat.Formula - 1), $"{flat}");
        Assert.IsLessThan(0.05, Math.Abs(slope.Speed / (2 * slope.Formula) - 1), $"{slope}");
        Assert.IsLessThan(0.1, Math.Abs(slope.Wind / 30 - 1), $"{slope}");
    }

    /// <summary>
    /// What:  V3. A fire with the wind across a slope of 20 degrees goes between the two, in the direction of their sum, at 1.2 times the wind speed run at most.
    /// Why:   the slope would multiply a wind that does not blow up it.
    /// ELI18: The wind blows along the hill. The fire goes a little uphill, but the hill does not make it much faster.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow(0)]
    [DataRow(1)]
    public void Advance_WindAcrossTheSlope_HeadsBetweenTheTwo(double coupling)
    {
        // Arrange
        Watched r = Watched.Run(new Synth
        {
            Elevation = (x, _) => 500 + Tan(20) * x, WindKmh = 25, WindFromDeg = 180, Duration = Hour, Ignitions = [Synth.Point(-300, -600, 30)], Options = Coupled(coupling),
        }.Plain(), Hour, 900);
        float[] arrival = r.Arrival;
        var (r0, rw) = r.Formula(-300, -300, r.WindKmh(-300, -300, -300), 8);
        double sum = Math.Atan2((Rule(20) - 1) * r0, rw - r0) / SpreadKit.Deg;

        // Act
        double head = Enumerable.Range(0, 361).Select(i => -60 + 0.5 * i).MaxBy(a => Arrivals.Reach(r.Grid, arrival, Hour, -300, -600, a));
        double speed = r.Speed(-300, -600, head, 300, 900);
        Record($"V3 coupling {coupling}", new { head, vectorSum = sum, r0, rw, speedMh = speed, ratio = speed / rw });

        // Assert
        Assert.IsLessThanOrEqualTo(5, Math.Abs(Units.AngleDiffDeg(head, sum)), $"head {head}, sum {sum}");
        Assert.IsLessThanOrEqualTo(1.2 * rw, speed);
    }

    static readonly Lazy<(Watched Slope, Watched Flat, Dictionary<double, double> Heads)> Night = new(() =>
    {
        var origin = new LatLon { Lat = -33.715, Lon = 150.285 };
        double start = Time.LmstToUtc("2025-12-20", 13, origin.Lon);
        WeatherSeries weather = Presets.WeatherPresets["hot-nw-sw-change"].Build(start, 14, new PresetSite { Location = origin, SourceElevation = 500 });
        // No wind, so that the slowing at night is that of the fuel.
        foreach (WeatherHour h in weather.Hours) (h.WindSpeed10, h.WindGust10) = (0, 0);
        var heads = new Dictionary<double, double>();
        Synth flat = new() { Cell = 10, StartUtc = DateTime.UnixEpoch.AddMilliseconds(start), Duration = 14 * Hour, Weather = weather, Ignitions = [Synth.Point(-600, 0, 20)] };
        return (Watched.Run(flat with { Elevation = (x, _) => 500 + Tan(20) * x }, 13 * Hour, 1800, (sim, t) => heads[t] = sim.Stats().HeadRos), Watched.Run(flat, 13 * Hour, 1800), heads);
    });

    /// <summary>
    /// What:  V5, first part. On a slope of 20 degrees without wind, the head at 02:00 has at most 35 % of its speed of 14:30.
    /// Why:   the fire would run through the night as by day.
    /// ELI18: At night the litter gets wet. The fire must become slow.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_NightOnASlope_SlowsTheHead()
    {
        // Arrange
        var heads = Night.Value.Heads;

        // Act
        double afternoon = 3600 * heads[1.5 * Hour], night = 3600 * heads[13 * Hour];
        Record("V5 head", new { at1430 = afternoon, at0200 = night, ratio = night / afternoon });

        // Assert
        Assert.IsLessThanOrEqualTo(0.35 * afternoon, night);
    }

    /// <summary>
    /// What:  V5, second part. Between 19:30 and 22:00 the fire backs down the slope with at least half the speed of the fire on flat ground.
    /// Why:   the app would teach that a fire above you is safe at night.
    /// ELI18: A fire also comes down a hill at night. It is slow, but it does not stop.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_NightOnASlope_KeepsBackingDown()
    {
        // Arrange
        static double Speed(Watched r, Func<double, bool> direction)
        {
            FireField f = r.Sim.StateView().Fire;
            return 3600 * Watched.Median(Enumerable.Range(0, f.Ros.Length)
                .Where(k => f.ArrivalTime[k] >= 6.5 * Hour && f.ArrivalTime[k] <= 9 * Hour && direction(f.SpreadDir[k]) && f.Driver[k] != (byte)SpreadDriver.Spotting).Select(k => (double)f.Ros[k]));
        }

        // Act
        double down = Speed(Night.Value.Slope, d => Math.Abs(Units.AngleDiffDeg(d, 270)) <= 45), flat = Speed(Night.Value.Flat, _ => true);
        Record("V5 backing", new { downMh = down, flatMh = flat });

        // Assert
        Assert.IsGreaterThanOrEqualTo(0.5 * flat, down);
    }

    /// <summary>
    /// What:  V5, third part. The run through the night gives the card on the slowing at night.
    /// Why:   the fire slows and the screen does not say why.
    /// ELI18: The fire becomes slow at night. The program must explain it.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Advance_NightOnASlope_GivesTheNightCard()
    {
        // Arrange
        Watched r = Night.Value.Slope;
        // Act
        bool shown = r.Has(InsightKind.NightSlowdown);
        // Assert
        Assert.IsTrue(shown, r.Kinds);
    }
}
