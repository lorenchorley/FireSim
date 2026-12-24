// The weather series and the stable night (scenario/weather.ts, fuel/moisture/weather.ts and night.ts) against the
// recorded calls of area A1 (calls/A1.json): the same series and arguments give the same result, bit for bit.
using Fs.Solver.Core;
using Fs.Solver.Fuel.Moisture;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;
using Series = Fs.Solver.Core.WeatherSeries;

namespace Fs.Solver.Tests;

[TestClass]
public sealed class WeatherTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>The series the scenario was recorded with (from a raw frame of seriesWeatherAt).</summary>
    private static Series SeriesOf(ProbeSet set)
    {
        if (!set.Full) Assert.Inconclusive("No full recording: set FIX.");
        RawFrame frame = set.RawFrames("A1/seriesWeatherAt").First();
        return Codec.Bind<Series>(frame.Args[0]);
    }

    private void Replay(string scenario, string probe, Func<Series, CallRecord, object?> call)
    {
        var set = ProbeSet.Open(scenario);
        Series series = SeriesOf(set);
        var records = set.Calls(probe);
        try
        {
            foreach (CallRecord r in records)
            {
                Assert.IsNull(Exact.Diff(r.Args[0], series), $"{r}: not the series of the raw frame");
                Exact.Same(r.Result, call(series, r), r.ToString());
            }
        }
        catch (NotImplementedException)
        {
            Assert.Inconclusive("Needs Terrain/Solar (area A2), not ported on this branch.");
        }
        TestContext.WriteLine($"{records.Count} calls");
        Assert.IsGreaterThan(0, records.Count);
    }

    /// <summary>
    /// What:  every recorded weatherAt, seriesWeatherAt, clearnessAt and rainBefore call gives the recorded result.
    /// Why:   the weather drives moisture, air and fire at every step.
    /// ELI18: For the same time, C# gives the same weather as JavaScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    [DataRow("katoomba3-fast", "A1/weatherAt")]
    [DataRow("katoomba3-fast", "A1/seriesWeatherAt")]
    [DataRow("katoomba3-fast", "A1/clearnessAt")]
    [DataRow("katoomba3-fast", "A1/rainBefore")]
    [DataRow("katoomba3-standard", "A1/weatherAt")]
    [DataRow("katoomba3-standard", "A1/seriesWeatherAt")]
    public void WeatherAt_RecordedCalls_GiveTheTypeScriptResults(string scenario, string probe)
    {
        // Arrange, Act, Assert
        Replay(scenario, probe, (series, r) =>
        {
            double t = (double)r.Args[1]!;
            return probe switch
            {
                "A1/weatherAt" => Scenario.Weather.WeatherAt(series, t),
                "A1/seriesWeatherAt" => Weather.SeriesWeatherAt(series, t),
                "A1/clearnessAt" => Scenario.Weather.ClearnessAt(series, t),
                _ => Weather.RainBefore(series, t, (double)r.Args[2]!),
            };
        });
    }

    /// <summary>
    /// What:  every recorded ghiAt, stableNightInputAt and spinUpStableNight call gives the recorded result.
    /// Why:   these add the sun to the weather; a wrong value shifts the night and the fuel drying.
    /// ELI18: For the same time and place, C# gives the same sun and night values.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    [DataRow("A1/ghiAt")]
    [DataRow("A1/stableNightInputAt")]
    [DataRow("A1/spinUpStableNight")]
    public void StableNightInputAt_RecordedCalls_GiveTheTypeScriptResults(string probe)
    {
        // Arrange, Act, Assert
        Replay("katoomba3-fast", probe, (series, r) => probe switch
        {
            "A1/ghiAt" => Scenario.Weather.GhiAt(series, (double)r.Args[1]!),
            "A1/stableNightInputAt" => Night.StableNightInputAt(series, (double)r.Args[1]!, r.Args.Count > 2 && r.Args[2] is double rain ? rain : null),
            _ => Night.SpinUpStableNight(series, (double)r.Args[1]!),
        });
    }

    /// <summary>
    /// What:  every recorded stableNight step leaves the recorded state.
    /// Why:   the state is carried from step to step; one wrong bit stays.
    /// ELI18: After each step, C# has the same night values as JavaScript.
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void StableNight_RecordedSteps_LeaveTheRecordedState(string scenario)
    {
        // Arrange
        var records = ProbeSet.Open(scenario).Calls("A1/stableNight");

        // Act, Assert
        foreach (CallRecord r in records)
        {
            var state = Codec.Bind<StableNightState>(r.Args[0]);
            Physics.StableNight(state, Codec.Bind<StableNightInput>(r.Args[1]), (double)r.Args[2]!);
            Exact.Same(r.ArgAfter(0), state, r.ToString());
        }
        TestContext.WriteLine($"{records.Count} steps");
        Assert.IsGreaterThan(0, records.Count);
    }

    /// <summary>
    /// What:  wind interpolates as vectors, rain is the hour ending at the next stamp, clearness sits at mid-hour.
    /// Why:   these rules of the spec are invisible in a run until a wind change or a shower.
    /// ELI18: Between two hours, C# mixes the weather in the correct way.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    public void SeriesWeatherAt_BetweenTwoStamps_FollowsTheSpecRules()
    {
        // Arrange
        const double h = 3.6e6;
        static WeatherHour Hour(int i, double dir = 0, double rain = 0, double? clearness = null) =>
            new() { Time = i * 3.6e6, Temperature = 20 + i, RelativeHumidity = 50, WindSpeed10 = 5, WindDir10 = dir, Precipitation = rain, Clearness = clearness };
        static Series Of(params WeatherHour[] hours) => new()
        {
            Kind = WeatherSourceKind.Preset, Source = "test", Location = new LatLon { Lat = -33.7, Lon = 150.3 }, Timezone = "Australia/Sydney", Hours = hours,
        };
        Series wind = Of(Hour(0, 350), Hour(1, 10));
        Series rain = Of(Hour(0), Hour(1, rain: 4), Hour(2, rain: 1));
        Series sun = Of(Hour(0, clearness: 0.2), Hour(1, clearness: 0.6), Hour(2, clearness: 1.0));

        // Act
        WeatherHour mid = Weather.SeriesWeatherAt(wind, 0.5 * h);

        // Assert
        Assert.AreEqual(4.924, mid.WindSpeed10, 5e-4);
        Assert.IsLessThan(1e-6, Math.Min(mid.WindDir10, 360 - mid.WindDir10));
        Assert.AreEqual(20.5, mid.Temperature, 1e-9);
        double?[] precipitation = [.. new[] { 0.25, 1, 1.5, 2, 3, -1 }.Select(t => Weather.SeriesWeatherAt(rain, t * h).Precipitation)];
        CollectionAssert.AreEqual(new double?[] { 4, 4, 1, 1, 0, 0 }, precipitation);
        Assert.AreEqual(1, Weather.StampIndex(rain.Hours, 1.5 * h));
        Assert.AreEqual(0.6, Weather.ClearnessAt(sun.Hours, 0.5 * h)!.Value, 1e-9);
        Assert.AreEqual(0.8, Weather.ClearnessAt(sun.Hours, h)!.Value, 1e-9);
        Assert.IsNull(Weather.ClearnessAt(wind.Hours, 0.5 * h));
        var many = Of([.. Enumerable.Range(0, 30).Select(i => Hour(i, rain: 1))]);
        Assert.AreEqual(24, Weather.RainBefore(many, 29 * h));
        Assert.AreEqual(6, Weather.RainBefore(many, 5 * h));
    }

    /// <summary>
    /// What:  trimming keeps one stamp beyond each end, and an inserted stamp keeps the accumulated rain.
    /// Why:   a belt-kit reading inserted into a series would change the rain of the day.
    /// ELI18: C# can cut a weather series or add a time to it, and the rain stays the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    public void InsertStamp_InsideAnHour_SplitsItsRain()
    {
        // Arrange
        const double h = 3.6e6;
        static WeatherHour Hour(int i) =>
            new() { Time = i * 3.6e6, Temperature = 20, RelativeHumidity = 50, WindSpeed10 = 5, WindDir10 = 0, Precipitation = i };
        var series = new Series
        {
            Kind = WeatherSourceKind.Manual, Source = "test", Location = new LatLon { Lat = -33.7, Lon = 150.3 }, Timezone = "Australia/Sydney",
            Hours = [.. Enumerable.Range(0, 8).Select(Hour)],
        };

        // Act
        Series trimmed = Scenario.Weather.TrimSeries(series, 2.5 * h, 5.5 * h);
        var (stamp, next, rest) = Scenario.Weather.InsertStamp(series, 2.25 * h);

        // Assert
        Assert.AreEqual(2 * h, trimmed.Hours[0].Time);
        Assert.AreEqual(6 * h, trimmed.Hours[^1].Time);
        Assert.IsTrue(Scenario.Weather.SeriesCovers(trimmed, 2.5 * h, 5.5 * h));
        Assert.IsFalse(Scenario.Weather.SeriesCovers(trimmed, h, 5.5 * h));
        Assert.AreEqual(3, next);
        Assert.AreEqual(0.75, stamp.Precipitation!.Value, 1e-12);
        Assert.AreEqual(2.25, rest!.Value, 1e-12);
        Assert.AreEqual(28, Scenario.Weather.RainBetween(series, 0, 7 * h), 1e-12);
    }
}
