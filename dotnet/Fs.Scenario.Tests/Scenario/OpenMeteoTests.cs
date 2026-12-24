// src/scenario/openMeteo.test.ts: the Open-Meteo requests and their parsing (spec §11.1-§11.2, D34, D48): every bundled fixture,
// times, units, nulls, pressure levels, the wind profile, the clearness stamps, the daily figures and the URLs.
using System.Text.Json;
using System.Text.Json.Nodes;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
public sealed class OpenMeteoTests
{
    private const double H = 3.6e6;

    public static IEnumerable<object[]> Replays =>
        new[] { "katoomba-2013-10-16", "grose-2019-12-19", "gospers-2019-12-19", "kanangra-2019-12-17", "budawangs-2019-12-30", "thredbo-2020-01-02", "warrumbungles-2013-01-12" }
            .Select(id => new object[] { id });

    public static IEnumerable<object[]> Dailies =>
        Replays.Select(r => new object[] { $"replay-{r[0]}-daily365.json" }).Append(["openmeteo-archive-katoomba-365d.json"]);

    private static ParseHourlyResult Parse(string fixture, ParseHourlyOptions? opts = null) => OpenMeteo.ParseOpenMeteoHourly(ScenarioKit.Fixture(fixture), opts);

    private static List<DailyWeather> Daily(string fixture) => OpenMeteo.ParseOpenMeteoDaily(ScenarioKit.Fixture(fixture));

    /// What:  the forecast URL.
    /// Why:   the service would answer with other variables or units.
    /// ELI18: The request asks for all the values, in the right units.
    [TestMethod]
    [TestCategory("Weather")]
    public void ForecastUrl_ByDefault_AsksTheFullBestMatchForecast()
    {
        // Arrange
        // Act
        string u = OpenMeteo.ForecastUrl(ScenarioKit.Katoomba);

        // Assert
        Assert.HasCount(42, OpenMeteo.OmHourlyVars);
        foreach (string part in new[] { "models=best_match", "timezone=UTC", "wind_speed_unit=ms", "past_days=7", "forecast_days=7", "geopotential_height_500hPa" })
            StringAssert.Contains(u, part);
        Assert.DoesNotContain("bom_access", u);
        Assert.HasCount(42, u.Split("hourly=")[1].Split(','));
    }

    /// What:  too many days asked of the forecast.
    /// Why:   the service would refuse the request.
    /// ELI18: The number of days is kept inside what the service allows.
    [TestMethod]
    [TestCategory("Weather")]
    public void ForecastUrl_WithTooManyDays_IsClamped()
    {
        // Arrange
        var options = new ForecastUrlOptions { PastDays = 200, ForecastDays = 40 };

        // Act
        string u = OpenMeteo.ForecastUrl(ScenarioKit.Katoomba, options);

        // Assert
        StringAssert.Contains(u, "past_days=92");
        StringAssert.Contains(u, "forecast_days=16");
    }

    /// What:  the URLs of the past: historical forecast, ERA5 hourly and the daily archive.
    /// Why:   a replay or the drought figure would read another data set.
    /// ELI18: Old weather is asked from the right services.
    [TestMethod]
    [TestCategory("Weather")]
    public void ArchiveUrls_ForThePast_NameTheirModelDatesAndVariables()
    {
        // Arrange
        // Act
        string past = OpenMeteo.HistoricalForecastUrl(ScenarioKit.Katoomba, "2019-12-12", "2019-12-20");
        string era = OpenMeteo.ArchiveHourlyUrl(ScenarioKit.Katoomba, "2013-10-09", "2013-10-17");
        string daily = OpenMeteo.ArchiveDailyUrl(ScenarioKit.Katoomba, "2025-09-27", "2026-09-26");

        // Assert
        StringAssert.Matches(past, new("historical-forecast-api\\.open-meteo\\.com.*models=ecmwf_ifs.*start_date=2019-12-12&end_date=2019-12-20"));
        StringAssert.Contains(era, "models=era5");
        StringAssert.Contains(era, "wind_speed_100m");
        Assert.DoesNotContain("850hPa", era);
        StringAssert.Contains(daily, "daily=precipitation_sum,temperature_2m_max,temperature_2m_min");
        StringAssert.Contains(daily, "timezone=Australia%2FSydney");
    }

    /// What:  local ISO times with the offset of the answer.
    /// Why:   the weather would be shifted by hours.
    /// ELI18: A local time becomes the right moment.
    [TestMethod]
    [TestCategory("Weather")]
    public void ParseOmTime_AnyForm_GivesUtcMilliseconds()
    {
        // Arrange
        // Act
        double local = OpenMeteo.ParseOmTime("2026-09-20T00:00", 36000);

        // Assert
        Assert.AreEqual(ScenarioKit.Utc(2026, 9, 19, 14), local);
        Assert.AreEqual(ScenarioKit.Utc(2019, 12, 19, 0), OpenMeteo.ParseOmTime("2019-12-19T10:00", 36000));
        using JsonDocument seconds = JsonDocument.Parse("[1700000000,null]");
        Assert.AreEqual(1_700_000_000_000.0, OpenMeteo.ParseOmTime(seconds.RootElement[0], 0));
        Assert.IsTrue(double.IsNaN(OpenMeteo.ParseOmTime(seconds.RootElement[1], 0)));
    }

    /// What:  gaps of up to three hours and longer ones.
    /// Why:   a long hole would be filled with invented weather.
    /// ELI18: Short holes are filled, long holes stay empty.
    [TestMethod]
    [TestCategory("Weather")]
    public void FillGaps_ShortAndLongGaps_FillsOnlyTheShortOnes()
    {
        // Arrange
        double[] t = [.. Enumerable.Range(0, 12).Select(i => i * H)];
        double n = double.NaN;
        double[] v = [0, n, n, n, 4, n, n, n, n, 9, 10, 11];
        double[] angles = [350, n, 10];

        // Act
        var r = OpenMeteo.FillGaps(t, v, 3 * H);
        OpenMeteo.FillGaps([0, 1, 2], angles, 10, true);

        // Assert
        CollectionAssert.AreEqual(new double[] { 0, 1, 2, 3, 4 }, v.Take(5).ToArray());
        Assert.IsTrue(double.IsNaN(v[5]));
        Assert.AreEqual(4 * H, r.LongestGapMs);
        Assert.AreEqual(0, angles[1], 5e-10);
    }

    /// What:  the bundled best_match forecast of Katoomba.
    /// Why:   the live forecast would be read wrongly.
    /// ELI18: The recorded forecast is read with the values it holds.
    [TestMethod]
    [TestCategory("Weather")]
    public void ParseOpenMeteoHourly_TheKatoombaForecast_HasItsValues()
    {
        // Arrange
        // Act
        ParseHourlyResult r = Parse("openmeteo-forecast-katoomba.json");

        // Assert
        WeatherSeries s = r.Series;
        Assert.IsEmpty(r.MissingRequired);
        Assert.HasCount(42, r.Present);
        Assert.HasCount(336, s.Hours);
        Assert.AreEqual(715, s.SourceElevation);
        Assert.AreEqual(-33.708, s.Location.Lat, 5e-4);
        Assert.AreEqual((UpperAirSource?)UpperAirSource.Model, s.UpperAirSource);
        Assert.AreEqual(4, r.Levels);
        Assert.AreEqual("Australia/Sydney", s.Timezone);
        WeatherHour h = s.Hours.Single(x => x.Time == ScenarioKit.Utc(2026, 9, 21, 2));
        Assert.AreEqual(25.5, h.Temperature, 0.05);
        Assert.AreEqual(28, h.RelativeHumidity, 0.5);
        Assert.AreEqual(5.8, h.DewPoint!.Value, 0.05);
        Assert.AreEqual(862, h.ShortwaveRadiation!.Value, 0.5);
        Assert.AreEqual(1505, h.BoundaryLayerHeight!.Value, 0.5);
        Assert.AreEqual(15.6, h.PressureLevels!.Single(l => l.HPa == 850).Temperature, 0.05);
        Assert.AreEqual(5785, h.PressureLevels!.Single(l => l.HPa == 500).Height, 0.5);
        CollectionAssert.AreEqual(new double[] { 925, 850, 700, 500 }, h.PressureLevels!.Select(l => l.HPa).ToArray());
        CollectionAssert.AreEqual(new double[] { 80, 120, 180 }, h.WindProfile!.Select(p => p.HeightAGL).ToArray());
        for (int i = 1; i < s.Hours.Length; i++) Assert.AreEqual(H, s.Hours[i].Time - s.Hours[i - 1].Time);
    }

    /// What:  an answer whose values are all null.
    /// Why:   a model with no data would be used as weather.
    /// ELI18: An empty answer is refused and the app says what is missing.
    [TestMethod]
    [TestCategory("Weather")]
    public void ParseOpenMeteoHourly_AnAllNullModel_ReportsTheRequiredValues()
    {
        // Arrange
        // Act
        ParseHourlyResult r = Parse("openmeteo-forecast-katoomba-access.json");

        // Assert
        CollectionAssert.AreEqual(new[] { "relative_humidity_2m", "temperature_2m", "wind_direction_10m", "wind_speed_10m" }, r.MissingRequired.Order(StringComparer.Ordinal).ToArray());
        Assert.IsEmpty(r.Series.Hours);
    }

    /// What:  every recorded replay hour file.
    /// Why:   a replay would not load or would carry impossible values.
    /// ELI18: Every recorded day of a past fire is read.
    [TestMethod]
    [DynamicData(nameof(Replays))]
    [TestCategory("Weather")]
    public void ParseOpenMeteoHourly_AReplay_IsHistoricalWeatherWithClearness(string id)
    {
        // Arrange
        JsonElement json = ScenarioKit.Fixture($"replay-{id}.json");

        // Act
        ParseHourlyResult r = OpenMeteo.ParseOpenMeteoHourly(json, new ParseHourlyOptions { Kind = WeatherSourceKind.Historical });

        // Assert
        WeatherSeries s = r.Series;
        bool era5 = id.Contains("2013");
        Assert.IsEmpty(r.MissingRequired);
        Assert.IsGreaterThanOrEqualTo(72, s.Hours.Length);
        Assert.AreEqual((UpperAirSource?)UpperAirSource.Synthetic, s.UpperAirSource);
        Assert.IsNull(s.Hours[0].PressureLevels);
        Assert.AreEqual(json.GetProperty("elevation").GetDouble(), s.SourceElevation);
        CollectionAssert.AreEqual(era5 ? new double[] { 100 } : [80, 120], s.Hours[0].WindProfile!.Select(p => p.HeightAGL).ToArray());
        Assert.IsTrue(s.Hours.All(h => h.Cape == null));
        Assert.AreEqual(era5, s.Hours.Any(h => h.BoundaryLayerHeight != null));
        Assert.IsTrue(s.Hours.All(h => h.WindSpeed10 >= 0 && h.RelativeHumidity is >= 0 and <= 100 && h.Clearness is >= 0 and <= 1.2));
    }

    /// What:  the extremes of the Gospers days.
    /// Why:   the worst day of the replay would be softened.
    /// ELI18: The hottest and windiest values of that fire are read.
    [TestMethod]
    [TestCategory("Weather")]
    public void ParseOpenMeteoHourly_TheGospersDays_HasTheirExtremes()
    {
        // Arrange
        // Act
        WeatherSeries s = Parse("replay-gospers-2019-12-19.json").Series;

        // Assert
        Assert.AreEqual(42.5, s.Hours.Max(h => h.Temperature), 0.05);
        Assert.AreEqual(11, s.Hours.Min(h => h.RelativeHumidity), 0.5);
        Assert.AreEqual(25.2, s.Hours.Max(h => h.WindGust10 ?? 0), 0.05);
    }

    /// What:  every recorded year of daily values.
    /// Why:   the drought factor would be made from too few days.
    /// ELI18: A year of days is read, in date order.
    [TestMethod]
    [DynamicData(nameof(Dailies))]
    [TestCategory("Weather")]
    public void ParseOpenMeteoDaily_AYear_Has365DatedDays(string name)
    {
        // Arrange
        // Act
        List<DailyWeather> d = Daily(name);

        // Assert
        Assert.HasCount(365, d);
        for (int i = 1; i < d.Count; i++) Assert.IsGreaterThan(0, string.CompareOrdinal(d[i].Date, d[i - 1].Date));
        Assert.IsTrue(d.All(x => x.Rain >= 0 && double.IsFinite(x.TMax)));
    }

    /// What:  the year of rain at Katoomba.
    /// Why:   the drought index would start from another rainfall.
    /// ELI18: The year of rain adds up to the recorded total.
    [TestMethod]
    [TestCategory("Weather")]
    public void ParseOpenMeteoDaily_TheKatoombaYear_AddsUpItsRain()
    {
        // Arrange
        // Act
        double rain = Daily("openmeteo-archive-katoomba-365d.json").Sum(x => x.Rain);

        // Assert
        Assert.AreEqual(800.8, rain, 0.5);
    }

    // An answer of one day with the given hourly columns and units.
    private static JsonElement Answer(Dictionary<string, double?[]> hourly, Dictionary<string, string>? units = null)
    {
        var columns = new JsonObject
        {
            ["time"] = new JsonArray([.. Enumerable.Range(0, hourly["temperature_2m"].Length).Select(i => (JsonNode)JsonValue.Create($"2026-01-01T{i:00}:00")!)]),
        };
        foreach (var (name, values) in hourly) columns[name] = new JsonArray([.. values.Select(v => v is { } x ? (JsonNode?)JsonValue.Create(x) : null)]);
        var json = new JsonObject
        {
            ["latitude"] = -33.7, ["longitude"] = 150.3, ["elevation"] = 700, ["utc_offset_seconds"] = 0,
            ["hourly_units"] = new JsonObject((units ?? []).Select(u => KeyValuePair.Create(u.Key, (JsonNode?)JsonValue.Create(u.Value)))),
            ["hourly"] = columns,
        };
        using JsonDocument doc = JsonDocument.Parse(json.ToJsonString());
        return doc.RootElement.Clone();
    }

    private static double?[] Column(double v, int n = 3) => [.. Enumerable.Repeat((double?)v, n)];

    /// What:  winds given in km/h.
    /// Why:   the wind would be 3.6 times too strong.
    /// ELI18: The app changes the wind into metres per second.
    [TestMethod]
    [TestCategory("Weather")]
    public void ParseOpenMeteoHourly_WindInKmh_IsMetresPerSecond()
    {
        // Arrange
        JsonElement json = Answer(
            new() { ["temperature_2m"] = [20, 21], ["relative_humidity_2m"] = [50, 50], ["wind_speed_10m"] = [36, 18], ["wind_direction_10m"] = [90, 90], ["wind_gusts_10m"] = [72, 36] },
            new() { ["temperature_2m"] = "°C", ["relative_humidity_2m"] = "%", ["wind_speed_10m"] = "km/h", ["wind_direction_10m"] = "°", ["wind_gusts_10m"] = "km/h" });

        // Act
        ParseHourlyResult r = OpenMeteo.ParseOpenMeteoHourly(json);

        // Assert
        Assert.AreEqual(10, r.Series.Hours[0].WindSpeed10, 5e-10);
        Assert.AreEqual(10, r.Series.Hours[1].WindGust10!.Value, 5e-10);
    }

    /// What:  single missing values and missing values at the start.
    /// Why:   one hole would lose the whole forecast.
    /// ELI18: A short hole is filled and a hole at the start is cut off.
    [TestMethod]
    [TestCategory("Weather")]
    public void ParseOpenMeteoHourly_WithShortGaps_FillsAndTrims()
    {
        // Arrange
        double?[] t = [null, 10, null, 12, 13, 14, 15, 16, 17];
        JsonElement json = Answer(new() { ["temperature_2m"] = t, ["relative_humidity_2m"] = Column(50, 9), ["wind_speed_10m"] = Column(3, 9), ["wind_direction_10m"] = Column(350, 9) });

        // Act
        ParseHourlyResult r = OpenMeteo.ParseOpenMeteoHourly(json);

        // Assert
        Assert.IsEmpty(r.MissingRequired);
        Assert.HasCount(8, r.Series.Hours);
        Assert.AreEqual(11, r.Series.Hours[1].Temperature, 5e-10);
    }

    /// What:  a hole of more than three hours in a required value.
    /// Why:   invented wind would drive the fire.
    /// ELI18: A long hole in the wind makes the answer unusable.
    [TestMethod]
    [TestCategory("Weather")]
    public void ParseOpenMeteoHourly_WithALongGap_ReportsTheValue()
    {
        // Arrange
        JsonElement json = Answer(new() { ["temperature_2m"] = Column(20, 9), ["relative_humidity_2m"] = Column(50, 9), ["wind_speed_10m"] = [3, null, null, null, null, 3, 3, 3, 3], ["wind_direction_10m"] = Column(350, 9) });

        // Act
        ParseHourlyResult r = OpenMeteo.ParseOpenMeteoHourly(json);

        // Assert
        CollectionAssert.AreEqual(new[] { "wind_speed_10m" }, r.MissingRequired.ToArray());
    }

    private static Dictionary<string, double?[]> Surface(params int[] levels)
    {
        var h = new Dictionary<string, double?[]> { ["temperature_2m"] = Column(20), ["relative_humidity_2m"] = Column(50), ["wind_speed_10m"] = Column(3), ["wind_direction_10m"] = Column(270) };
        foreach (int p in levels)
        {
            h[$"temperature_{p}hPa"] = Column(10);
            h[$"relative_humidity_{p}hPa"] = Column(40);
            h[$"wind_speed_{p}hPa"] = Column(10);
            h[$"wind_direction_{p}hPa"] = Column(270);
            h[$"geopotential_height_{p}hPa"] = Column(1500);
        }
        return h;
    }

    /// What:  two and three complete pressure levels.
    /// Why:   a thin profile would be taken as a measured upper air.
    /// ELI18: The air above is used only when there are three levels of it.
    [TestMethod]
    [DataRow(new[] { 850, 700 }, UpperAirSource.Synthetic, false)]
    [DataRow(new[] { 850, 700, 500 }, UpperAirSource.Model, true)]
    [TestCategory("Weather")]
    public void ParseOpenMeteoHourly_WithPressureLevels_NeedsThreeOfThem(int[] levels, UpperAirSource source, bool kept)
    {
        // Arrange
        JsonElement json = Answer(Surface(levels));

        // Act
        ParseHourlyResult r = OpenMeteo.ParseOpenMeteoHourly(json);

        // Assert
        Assert.AreEqual((UpperAirSource?)source, r.Series.UpperAirSource);
        Assert.AreEqual(kept, r.Series.Hours[0].PressureLevels != null);
        if (kept) Assert.IsLessThan(10, r.Series.Hours[0].PressureLevels![0].DewPoint!.Value);
    }

    /// What:  levels merged into a series that had none.
    /// Why:   the upper air of the fallback model would be lost.
    /// ELI18: Upper air from a second request is added to the weather.
    [TestMethod]
    [TestCategory("Weather")]
    public void MergePressureLevels_IntoASyntheticSeries_MakesItAModelOne()
    {
        // Arrange
        WeatherSeries levels = OpenMeteo.ParseOpenMeteoHourly(Answer(Surface(850, 700, 500))).Series;
        WeatherSeries target = OpenMeteo.ParseOpenMeteoHourly(Answer(Surface())).Series;

        // Act
        int merged = OpenMeteo.MergePressureLevels(target, levels);

        // Assert
        Assert.AreEqual(3, merged);
        Assert.AreEqual((UpperAirSource?)UpperAirSource.Model, target.UpperAirSource);
    }

    /// What:  the clearness of every hour of the forecast.
    /// Why:   the sun on the fuel would be wrong.
    /// ELI18: The app compares the sunlight with the sunlight of a clear sky.
    [TestMethod]
    [TestCategory("Weather")]
    public void ParseOpenMeteoHourly_TheForecast_StampsTheClearness()
    {
        // Arrange
        WeatherSeries s = Parse("openmeteo-forecast-katoomba.json").Series;

        // Act
        WeatherHour noon = s.Hours.Single(h => h.Time == ScenarioKit.Utc(2026, 9, 21, 2));

        // Assert
        foreach (WeatherHour h in s.Hours)
        {
            double clear = OpenMeteo.ClearSkyGhi(h.Time - 1.8e6, s.Location.Lat, s.Location.Lon, 715);
            if (clear >= 20) Assert.AreEqual(Math.Min(1.2, h.ShortwaveRadiation!.Value / clear), h.Clearness!.Value, 5e-7);
            else Assert.IsGreaterThan(0, h.Clearness!.Value);
        }
        Assert.IsTrue(noon.Clearness is > 0.8 and < 1.1);
    }

    /// What:  daily figures made from the hourly forecast.
    /// Why:   the drought factor would count other days.
    /// ELI18: The hours of a day give the same day as the daily record.
    [TestMethod]
    [TestCategory("Weather")]
    public void DailyFromHourly_TheForecast_AgreesWithTheArchiveDays()
    {
        // Arrange
        WeatherSeries s = Parse("openmeteo-forecast-katoomba.json").Series;
        List<DailyWeather> archive = Daily("openmeteo-archive-katoomba-365d.json");

        // Act
        List<DailyWeather> days = OpenMeteo.DailyFromHourly(s);

        // Assert
        Assert.AreEqual("2026-09-20", days[0].Date);
        foreach (string date in new[] { "2026-09-20", "2026-09-21" })
            Assert.IsLessThan(4, Math.Abs(archive.Single(d => d.Date == date).TMax - days.Single(d => d.Date == date).TMax));
        Assert.IsTrue(days.All(d => d.TMin!.Value <= d.TMax));
    }
}
