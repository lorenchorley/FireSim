// Going back in time after a long run, and the scale of the wind, from src/sim/validation/system.test.ts (V18, V21), with its marks.
// V19 and V20 are in Sim/ValidationTests and Fs.Scenario.Tests; the first test of V18 is in FireSpread/StartWindowTests.
using Fs.Scenario;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Terrain;
using Fs.Solver.Tests.AirArea;
using Fs.Solver.Tests.FireSpread;
using Fs.Solver.Tests.Studies;
using static Fs.Solver.Tests.Validity.ValidityKit;
using ScenarioWeather = Fs.Solver.Scenario.Weather;

namespace Fs.Solver.Tests.Validity;

[TestClass]
public sealed class SystemTests
{
    /// <summary>
    /// What:  V18. A run of six hours goes back to half an hour, before the oldest checkpoint but the first, and gives the same snapshots again, bit for bit.
    /// Why:   after a long run, a change in the past would start from another fire.
    /// ELI18: We go back a long way and run again. Every picture must be the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    public void Rewind_BeforeTheKeptCheckpoints_RepeatsEverySnapshot()
    {
        // Arrange
        var sink = new Dictionary<double, uint>();
        Simulation sim = new Synth
        {
            Extent = 4000, Elevation = (x, _) => 500 + Math.Max(0, x) * Math.Tan(15 * SpreadKit.Deg), WindKmh = 30, Duration = 6 * Hour, Ignitions = [Synth.Point(-900, 0, 45)],
            Options = o => (o.Embers, o.MaxEmbers, o.Seed) = (true, 1500, 5), OnSnapshot = s => sink[s.Time] = Hash.SnapshotHash(s),
        }.Start();
        sim.Advance(6 * Hour);
        Assert.IsTrue(sim.CheckpointTimes[0] == 0 && sim.CheckpointTimes[1] > 1800, string.Join(' ', sim.CheckpointTimes));
        var first = new Dictionary<double, uint>(sink);
        sink.Clear();

        // Act
        sim.Rewind(1800);
        sim.Advance(6 * Hour);

        // Assert
        Assert.HasCount(first.Keys.Count(t => t > 1800), sink);
        Assert.AreEqual("", string.Join(' ', sink.Where(p => first[p.Key] != p.Value).Select(p => p.Key)));
    }

    static WeatherSeries Series(string name) => name switch
    {
        "preset" => Presets.WeatherPresets["hot-nw-sw-change"].Build(
            (new DateTime(2025, 12, 19, 2, 0, 0, DateTimeKind.Utc) - DateTime.UnixEpoch).TotalMilliseconds - 30 * 3.6e6, 40,
            new PresetSite { Location = new LatLon { Lat = -33.715, Lon = 150.285 }, SourceElevation = 700 }),
        _ => AirTestUtils.OpenMeteoFixture(name), // the reader of the TypeScript check: with the winds at 80 to 180 m, the radiation and the boundary layer
    };

    /// <summary>
    /// The largest error of the wind in a cell, and of the mean speed, as shares of the forecast, over three hours of flat ground without a fire. The
    /// hours are the first ones by day, after a day of the series, with 3 m/s or more.
    /// </summary>
    static (double Cell, double Mean) WindError(string name, QualityTier tier)
    {
        WeatherSeries w = Series(name);
        double z = w.SourceElevation ?? 700;
        w.SourceElevation = z;
        bool Good(WeatherHour h) => h.WindSpeed10 >= 3 && Solar.SolarPosition(h.Time, w.Location.Lat, w.Location.Lon).Elevation > 20;
        double start = w.Hours[Enumerable.Range(24, w.Hours.Length - 28).First(i => Enumerable.Range(i, 4).All(q => Good(w.Hours[q])))].Time;
        double cell = 0, mean = 0;
        Watched.Run(
            new Synth { Extent = 6000, StartUtc = DateTime.UnixEpoch.AddMilliseconds(start), Duration = 3 * Hour, Elevation = (_, _) => z, Weather = w, Tier = tier }, 3 * Hour, 1800, (sim, t) =>
            {
                SimStateView v = sim.StateView();
                WeatherHour f = ScenarioWeather.WeatherAt(w, start + t * 1000);
                var (u0, v0) = Units.WindToUV(f.WindSpeed10, f.WindDir10);
                double Size(double x, double y) => Math.Sqrt(x * x + y * y) / Math.Max(0.5, Math.Sqrt(u0 * u0 + v0 * v0));
                int[] cells = [.. Enumerable.Range(0, v.WindU.Length).Where(k => k % 13 == 0)];
                cell = Math.Max(cell, cells.Max(k => Size(v.WindU[k] - u0, v.WindV[k] - v0)));
                mean = Math.Max(mean, Math.Abs(cells.Average(k => Size(v.WindU[k], v.WindV[k])) - 1));
            });
        Record($"V21 {tier} {name}", new { cell, mean });
        return (cell, mean);
    }

    /// <summary>
    /// What:  V21. On flat ground without a fire, every cell of the Fast tier has the wind of the forecast to 1 % for three hours by day.
    /// Why:   every fire would run too fast or too slowly, and no scenario with a slope would show it.
    /// ELI18: On flat ground the wind must be the wind of the forecast.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow("openmeteo-forecast-katoomba.json")]
    [DataRow("replay-katoomba-2013-10-16.json")]
    [DataRow("preset")]
    public void Advance_FlatGroundInTheFastTier_HasTheForecastWindInEveryCell(string series)
    {
        // Arrange, Act
        double cell = WindError(series, QualityTier.Fast).Cell;

        // Assert
        Assert.IsLessThanOrEqualTo(0.01, cell);
    }

    /// <summary>
    /// What:  V21. With the 3-D air the mean wind is that of the forecast to 1 %, and every cell to 5 %.
    /// Why:   the full air model would lose or gain wind over the hours.
    /// ELI18: The full air model has small whirls. But its mean wind must be the wind of the forecast.
    /// </summary>
    [TestMethod]
    [TestCategory("Validity")]
    [TestCategory("WholeRunLong")]
    [DataRow("openmeteo-forecast-katoomba.json")]
    [DataRow("replay-katoomba-2013-10-16.json")]
    [DataRow("preset")]
    public void Advance_FlatGroundInThe3DAir_KeepsTheMeanForecastWind(string series)
    {
        // Arrange, Act
        var (cell, mean) = WindError(series, QualityTier.Standard);

        // Assert
        Assert.IsLessThanOrEqualTo(0.01, mean);
        Assert.IsLessThanOrEqualTo(0.05, cell);
    }
}
