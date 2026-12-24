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

    /// <summary>Calls the C# function on every record of a probe: the differences, and how many records there were.</summary>
    private (List<string> Differences, int Calls) Replay(ProbeSet set, string probe, Series series, Func<CallRecord, object?> call)
    {
        var differences = new List<string>();
        var records = set.Calls(probe);
        try
        {
            foreach (CallRecord r in records)
            {
                if (Exact.Diff(r.Args[0], series) is { } other) differences.Add($"{r}: not the series of the raw frame, {other}");
                else if (Exact.Diff(r.Result, call(r)) is { } d) differences.Add($"{r}: {d}");
            }
        }
        catch (NotImplementedException)
        {
            Assert.Inconclusive("Needs Terrain/Solar (area A2), not ported on this branch.");
        }
        TestContext.WriteLine($"{records.Count} calls");
        return (differences, records.Count);
    }

    private static void AssertSame(List<string> differences, int calls)
    {
        Assert.IsGreaterThan(0, calls);
        Assert.IsEmpty(differences, $"{differences.Count} differences\n{string.Join('\n', differences.Take(5))}");
    }

    private static double Time(CallRecord r) => (double)r.Args[1]!;

    /// <summary>
    /// What:  every recorded weatherAt call gives the recorded result.
    /// Why:   the weather drives moisture, air and fire at every step.
    /// ELI18: For the same time, C# gives the same weather as JavaScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void WeatherAt_RecordedCalls_GivesTheTypeScriptResults(string scenario)
    {
        // Arrange
        var set = ProbeSet.Open(scenario);
        Series series = SeriesOf(set);

        // Act
        var (differences, calls) = Replay(set, "A1/weatherAt", series, r => Scenario.Weather.WeatherAt(series, Time(r)));

        // Assert
        AssertSame(differences, calls);
    }

    /// <summary>
    /// What:  every recorded seriesWeatherAt call gives the recorded result.
    /// Why:   all weather of a run is interpolated by this function.
    /// ELI18: Between two hours, C# mixes the weather as JavaScript does.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-standard")]
    public void SeriesWeatherAt_RecordedCalls_GivesTheTypeScriptResults(string scenario)
    {
        // Arrange
        var set = ProbeSet.Open(scenario);
        Series series = SeriesOf(set);

        // Act
        var (differences, calls) = Replay(set, "A1/seriesWeatherAt", series, r => Weather.SeriesWeatherAt(series, Time(r)));

        // Assert
        AssertSame(differences, calls);
    }

    /// <summary>
    /// What:  every recorded clearnessAt call gives the recorded result.
    /// Why:   the cloud of a moment changes the sun on the fuel.
    /// ELI18: For the same time, C# gives the same clear-sky value.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    public void ClearnessAt_RecordedCalls_GivesTheTypeScriptResults()
    {
        // Arrange
        var set = ProbeSet.Open("katoomba3-fast");
        Series series = SeriesOf(set);

        // Act
        var (differences, calls) = Replay(set, "A1/clearnessAt", series, r => Scenario.Weather.ClearnessAt(series, Time(r)));

        // Assert
        AssertSame(differences, calls);
    }

    /// <summary>
    /// What:  every recorded rainBefore call gives the recorded result.
    /// Why:   the rain of the last day wets the fuel.
    /// ELI18: C# adds the same past rain as JavaScript.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    public void RainBefore_RecordedCalls_GivesTheTypeScriptResults()
    {
        // Arrange
        var set = ProbeSet.Open("katoomba3-fast");
        Series series = SeriesOf(set);

        // Act
        var (differences, calls) = Replay(set, "A1/rainBefore", series, r => Weather.RainBefore(series, Time(r), (double)r.Args[2]!));

        // Assert
        AssertSame(differences, calls);
    }

    /// <summary>
    /// What:  every recorded ghiAt call gives the recorded result.
    /// Why:   a wrong sunlight value shifts the fuel drying.
    /// ELI18: For the same time and place, C# gives the same sunlight.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    public void GhiAt_RecordedCalls_GivesTheTypeScriptResults()
    {
        // Arrange
        var set = ProbeSet.Open("katoomba3-fast");
        Series series = SeriesOf(set);

        // Act
        var (differences, calls) = Replay(set, "A1/ghiAt", series, r => Scenario.Weather.GhiAt(series, Time(r)));

        // Assert
        AssertSame(differences, calls);
    }

    /// <summary>
    /// What:  every recorded stableNightInputAt call gives the recorded result.
    /// Why:   a wrong sun position shifts the night.
    /// ELI18: For the same time and place, C# gives the same night values.
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    public void StableNightInputAt_RecordedCalls_GivesTheTypeScriptResults()
    {
        // Arrange
        var set = ProbeSet.Open("katoomba3-fast");
        Series series = SeriesOf(set);

        // Act
        var (differences, calls) = Replay(set, "A1/stableNightInputAt", series,
            r => Night.StableNightInputAt(series, Time(r), r.Args.Count > 2 && r.Args[2] is double rain ? rain : null));

        // Assert
        AssertSame(differences, calls);
    }

    /// <summary>
    /// What:  every recorded spinUpStableNight call gives the recorded result.
    /// Why:   a run would start with another cold pool.
    /// ELI18: C# calculates the past night in the same way as JavaScript.
    /// </summary>
    [TestMethod]
    [TestCategory("StableNight")]
    public void SpinUpStableNight_RecordedCalls_GivesTheTypeScriptResults()
    {
        // Arrange
        var set = ProbeSet.Open("katoomba3-fast");
        Series series = SeriesOf(set);

        // Act
        var (differences, calls) = Replay(set, "A1/spinUpStableNight", series, r => Night.SpinUpStableNight(series, Time(r)));

        // Assert
        AssertSame(differences, calls);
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

        // Act
        var differences = new List<string>();
        foreach (CallRecord r in records)
        {
            var state = Codec.Bind<StableNightState>(r.Args[0]);
            Physics.StableNight(state, Codec.Bind<StableNightInput>(r.Args[1]), (double)r.Args[2]!);
            if (Exact.Diff(r.ArgAfter(0), state) is { } d) differences.Add($"{r}: {d}");
        }

        // Assert
        TestContext.WriteLine($"{records.Count} steps");
        AssertSame(differences, records.Count);
    }

    private const double H = 3.6e6;

    private static WeatherHour Hour(int i, double dir = 0, double rain = 0, double? clearness = null) =>
        new() { Time = i * H, Temperature = 20 + i, RelativeHumidity = 50, WindSpeed10 = 5, WindDir10 = dir, Precipitation = rain, Clearness = clearness };

    private static Series Of(params WeatherHour[] hours) => new()
    {
        Kind = WeatherSourceKind.Preset, Source = "test", Location = new LatLon { Lat = -33.7, Lon = 150.3 }, Timezone = "Australia/Sydney", Hours = hours,
    };

    private static Series Winds() => Of(Hour(0, 350), Hour(1, 10));

    private static Series Showers() => Of(Hour(0), Hour(1, rain: 4), Hour(2, rain: 1));

    private static Series Clouds() => Of(Hour(0, clearness: 0.2), Hour(1, clearness: 0.6), Hour(2, clearness: 1.0));

    private static Series ThirtyWetHours() => Of([.. Enumerable.Range(0, 30).Select(i => Hour(i, rain: 1))]);

    /// <summary>Eight hours; the rain of hour i is i mm.</summary>
    private static Series EightHours() => new()
    {
        Kind = WeatherSourceKind.Manual, Source = "test", Location = new LatLon { Lat = -33.7, Lon = 150.3 }, Timezone = "Australia/Sydney",
        Hours = [.. Enumerable.Range(0, 8).Select(i => new WeatherHour
        {
            Time = i * H, Temperature = 20, RelativeHumidity = 50, WindSpeed10 = 5, WindDir10 = 0, Precipitation = i,
        })],
    };

    /// <summary>
    /// What:  wind between two stamps is the mean of the two vectors.
    /// Why:   a mean of the two angles would turn the wind to the south between 350 and 10 degrees.
    /// ELI18: Between a little west of north and a little east of north, the wind is from the north.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    public void SeriesWeatherAt_HalfWayBetweenTwoWinds_AddsThemAsVectors()
    {
        // Arrange
        Series series = Winds();

        // Act
        WeatherHour mid = Weather.SeriesWeatherAt(series, 0.5 * H);

        // Assert
        Assert.AreEqual(4.924, mid.WindSpeed10, 5e-4);
        Assert.IsLessThan(1e-6, Math.Min(mid.WindDir10, 360 - mid.WindDir10));
    }

    /// <summary>
    /// What:  temperature between two stamps is interpolated linearly.
    /// Why:   the temperature would jump at each hour.
    /// ELI18: Half way between two hours, the temperature is half way.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    public void SeriesWeatherAt_HalfWayBetweenTwoStamps_TakesTheMeanTemperature()
    {
        // Arrange
        Series series = Winds();

        // Act
        double temperature = Weather.SeriesWeatherAt(series, 0.5 * H).Temperature;

        // Assert
        Assert.AreEqual(20.5, temperature, 1e-9);
    }

    /// <summary>
    /// What:  the rain of a time is the rain of the hour that ends at the next stamp.
    /// Why:   a shower would arrive one hour early or late.
    /// ELI18: The rain of an hour is written at the end of the hour.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    [DataRow(0.25, 4.0)]
    [DataRow(1.0, 4.0)]
    [DataRow(1.5, 1.0)]
    [DataRow(2.0, 1.0)]
    [DataRow(3.0, 0.0)]
    [DataRow(-1.0, 0.0)]
    public void SeriesWeatherAt_Precipitation_IsThatOfTheHourEndingNext(double hour, double expected)
    {
        // Arrange
        Series series = Showers();

        // Act
        double? rain = Weather.SeriesWeatherAt(series, hour * H).Precipitation;

        // Assert
        Assert.AreEqual(expected, rain);
    }

    /// <summary>
    /// What:  the stamp index of a time between stamps is the earlier stamp.
    /// Why:   every interpolation would use the wrong pair of hours.
    /// ELI18: C# finds the hour before the time.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    public void StampIndex_BetweenTwoStamps_GivesTheEarlierOne()
    {
        // Arrange
        Series series = Showers();

        // Act
        int index = Weather.StampIndex(series.Hours, 1.5 * H);

        // Assert
        Assert.AreEqual(1, index);
    }

    /// <summary>
    /// What:  clearness is that of an hour at the middle of the hour, and is interpolated between the middles.
    /// Why:   the clouds would come half an hour early or late.
    /// ELI18: The cloud value of an hour belongs to the middle of the hour.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    [DataRow(0.5, 0.6)]
    [DataRow(1.0, 0.8)]
    public void ClearnessAt_Time_SitsAtMidHour(double hour, double expected)
    {
        // Arrange
        Series series = Clouds();

        // Act
        double? clearness = Weather.ClearnessAt(series.Hours, hour * H);

        // Assert
        Assert.AreEqual(expected, clearness!.Value, 1e-9);
    }

    /// <summary>
    /// What:  a series without clearness gives no clearness.
    /// Why:   an invented value would dim or brighten the sun.
    /// ELI18: Without cloud data there is no cloud value.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    public void ClearnessAt_NoClearnessData_IsNull()
    {
        // Arrange
        Series series = Winds();

        // Act
        double? clearness = Weather.ClearnessAt(series.Hours, 0.5 * H);

        // Assert
        Assert.IsNull(clearness);
    }

    /// <summary>
    /// What:  the rain before a time is that of the last 24 hours, or of the hours that there are.
    /// Why:   old rain would keep the fuel wet, or the first day would have no rain.
    /// ELI18: C# adds the rain of the last day.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    [DataRow(29, 24.0)]
    [DataRow(5, 6.0)]
    public void RainBefore_HourlyRain_SumsUpToTheLast24Hours(int hour, double expected)
    {
        // Arrange
        Series series = ThirtyWetHours();

        // Act
        double rain = Weather.RainBefore(series, hour * H);

        // Assert
        Assert.AreEqual(expected, rain);
    }

    /// <summary>
    /// What:  a trimmed series keeps one stamp beyond each end of the window.
    /// Why:   the interpolation at the ends of the window would have one point only.
    /// ELI18: When C# cuts a series, it keeps one hour more on each side.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    public void TrimSeries_WindowInsideTheSeries_KeepsOneStampBeyondEachEnd()
    {
        // Arrange
        Series series = EightHours();

        // Act
        Series trimmed = Scenario.Weather.TrimSeries(series, 2.5 * H, 5.5 * H);

        // Assert
        Assert.AreEqual(2 * H, trimmed.Hours[0].Time);
        Assert.AreEqual(6 * H, trimmed.Hours[^1].Time);
    }

    /// <summary>
    /// What:  a series covers a window only when its stamps reach over the whole window.
    /// Why:   a run would start on weather that is not there.
    /// ELI18: C# says if the series has all the hours that are necessary.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    [DataRow(2.5, true)]
    [DataRow(1.0, false)]
    public void SeriesCovers_TrimmedSeries_IsTrueOnlyInsideItsStamps(double from, bool expected)
    {
        // Arrange
        Series trimmed = Scenario.Weather.TrimSeries(EightHours(), 2.5 * H, 5.5 * H);

        // Act
        bool covers = Scenario.Weather.SeriesCovers(trimmed, from * H, 5.5 * H);

        // Assert
        Assert.AreEqual(expected, covers);
    }

    /// <summary>
    /// What:  a stamp inserted inside an hour splits the rain of that hour between the two parts.
    /// Why:   a belt-kit reading inserted into a series would change the rain of the day.
    /// ELI18: C# adds a time to the series, and the rain stays the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    public void InsertStamp_InsideAnHour_SplitsItsRain()
    {
        // Arrange
        Series series = EightHours();

        // Act
        var (stamp, _, rest) = Scenario.Weather.InsertStamp(series, 2.25 * H);

        // Assert
        Assert.AreEqual(0.75, stamp.Precipitation!.Value, 1e-12);
        Assert.AreEqual(2.25, rest!.Value, 1e-12);
    }

    /// <summary>
    /// What:  a stamp inserted inside an hour goes before the next stamp.
    /// Why:   the series would not be in time order.
    /// ELI18: C# puts the new time at the correct position.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    public void InsertStamp_InsideAnHour_GivesThePositionOfTheNextStamp()
    {
        // Arrange
        Series series = EightHours();

        // Act
        var (_, next, _) = Scenario.Weather.InsertStamp(series, 2.25 * H);

        // Assert
        Assert.AreEqual(3, next);
    }

    /// <summary>
    /// What:  the rain between two times adds every hour between them.
    /// Why:   the rain of a period would be counted wrongly.
    /// ELI18: C# adds the rain of all hours in the period.
    /// </summary>
    [TestMethod]
    [TestCategory("Weather")]
    public void RainBetween_WholeSeries_SumsEveryHour()
    {
        // Arrange
        Series series = EightHours();

        // Act
        double rain = Scenario.Weather.RainBetween(series, 0, 7 * H);

        // Assert
        Assert.AreEqual(28, rain, 1e-12);
    }
}
