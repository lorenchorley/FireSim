// src/scenario/weatherSources.test.ts: the weather sources by mode, the Open-Meteo fallbacks, the stored copies and the rate limit, and the
// daily history (spec §11.1, §5.7-5.8). The network is a fake one that serves the bundled live fixtures.
using System.Text.Json.Nodes;
using Fs.Scenario.Data;
using Fs.Solver.Core;
using Weather = Fs.Solver.Scenario.Weather;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
[DoNotParallelize]
public sealed class WeatherSourcesTests
{
    private const double H = 3.6e6;
    private const double Day = 86.4e6;
    private const double Now = ScenarioKit.KatoombaNow;

    private static LatLon Kat => ScenarioKit.Katoomba;
    private static LatLon Gospers => new() { Lat = -32.98, Lon = 150.6 };

    [ClassInitialize]
    public static void PublicFolder(TestContext _) => Assets.SetNodePublicDir(DataLoading.Kit.Public + Path.DirectorySeparatorChar);

    private static WeatherContext Ctx(IKV? kv = null, bool online = true, double now = Now, LatLon? centre = null, string siteId = "katoomba",
        List<BeltKitReading>? beltKit = null, Action<string>? onStatus = null) => new()
    {
        Centre = centre ?? Kat, SiteId = siteId, Online = online, Now = now, Duration = 4 * 3600, MedianElevation = 745, CentreElevation = 950,
        RateLimitBackoffMs = 1, Kv = kv, BeltKit = beltKit, OnStatus = onStatus,
    };

    private static Task<ResolvedWeather> Resolve(WeatherMode mode, WeatherContext ctx) => WeatherSources.ResolveWeather(mode, ctx);

    private static ScenarioKit.Network Network(params ScenarioKit.Route[] routes) => new(routes);

    private static ScenarioKit.Route Route(string body, params string[] match) => new(match, body);

    private static string Access => ScenarioKit.FixtureText("openmeteo-forecast-katoomba-access.json");
    private static string Forecast => ScenarioKit.FixtureText("openmeteo-forecast-katoomba.json");

    // The forecast fixture without its pressure-level variables.
    private static string StripLevels()
    {
        JsonNode json = JsonNode.Parse(Forecast)!;
        JsonObject hourly = json["hourly"]!.AsObject();
        foreach (string k in hourly.Select(p => p.Key).Where(k => k.EndsWith("hPa", StringComparison.Ordinal)).ToList()) hourly.Remove(k);
        return json.ToJsonString();
    }

    private static WeatherSeries Fixture() => OpenMeteo.ParseOpenMeteoHourly(ScenarioKit.Fixture("openmeteo-forecast-katoomba.json")).Series;

    /// What:  the requests planned for now and for a forecast.
    /// Why:   the app would ask another model first, or no fallback.
    /// ELI18: The app knows which weather service to ask first and second.
    [TestMethod]
    [TestCategory("Weather")]
    public void LivePlan_NowOrForecast_AsksTheForecastModelsInOrder()
    {
        // Arrange
        // Act
        LivePlan p = WeatherSources.LivePlan(Kat, Now, 4 * 3600, Now, false);
        LivePlan f = WeatherSources.LivePlan(Kat, Now + 12 * Day, 6 * 3600, Now, false);

        // Assert
        CollectionAssert.AreEqual(new[] { "best_match", "ecmwf_ifs" }, p.Surface.Select(s => s.Model).ToArray());
        CollectionAssert.AreEqual(new[] { "ecmwf_ifs025", "gfs_seamless" }, p.Levels.Select(s => s.Model).ToArray());
        StringAssert.Contains(p.Surface[0].Url, "api.open-meteo.com/v1/forecast");
        StringAssert.Contains(f.Surface[0].Url, "forecast_days=14");
    }

    /// What:  the requests planned for past dates of different ages.
    /// Why:   an old day would be asked from a service that no longer has it.
    /// ELI18: The older the day, the older the data set the app asks.
    [TestMethod]
    [TestCategory("Weather")]
    public void LivePlan_APastDate_PicksTheServiceByAge()
    {
        // Arrange
        // Act
        LivePlan recent = WeatherSources.LivePlan(Kat, Now - 30 * Day, 4 * 3600, Now, true);
        LivePlan y2019 = WeatherSources.LivePlan(Kat, ScenarioKit.Utc(2019, 12, 19), 4 * 3600, Now, true);
        LivePlan y2013 = WeatherSources.LivePlan(Kat, ScenarioKit.Utc(2013, 10, 16), 4 * 3600, Now, true);

        // Assert
        StringAssert.Matches(recent.Surface[0].Url, new("api\\.open-meteo\\.com.*past_days=37"));
        StringAssert.Contains(WeatherSources.LivePlan(Kat, Now, 4 * 3600, Now, false).Surface[0].Url, "past_days=7");
        StringAssert.Contains(WeatherSources.LivePlan(Kat, Now - 88 * Day, 4 * 3600, Now, true).Surface[0].Url, "historical-forecast-api");
        StringAssert.Contains(WeatherSources.LivePlan(Kat, Now - 85 * Day, 4 * 3600, Now, true).Surface[0].Url, "past_days=92");
        StringAssert.Matches(y2019.Surface[0].Url, new("historical-forecast-api.*models=ecmwf_ifs.*start_date=2019-12-12"));
        CollectionAssert.AreEqual(new[] { "ecmwf_ifs", "best_match", "era5" }, y2019.Surface.Select(s => s.Model).ToArray());
        StringAssert.Matches(y2019.Surface[2].Url, new("archive-api.*models=era5"));
        Assert.HasCount(1, y2013.Surface);
        StringAssert.Matches(y2013.Surface[0].Url, new("archive-api.*models=era5"));
        Assert.IsEmpty(y2013.Levels);
    }

    /// What:  the now mode with a working service.
    /// Why:   the live weather would come without its upper air or spin-up.
    /// ELI18: With a signal the app gets the current weather and the days before.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_NowOnline_UsesTheBestMatchForecast()
    {
        // Arrange
        using var n = Network(ScenarioKit.KatoombaNowRoutes());

        // Act
        ResolvedWeather w = await Resolve(new WeatherMode.Now(), Ctx(n.Kv));

        // Assert
        Assert.AreEqual((WeatherOrigin.Network, Now), (w.Origin, w.T0));
        Assert.AreEqual((UpperAirSource?)UpperAirSource.Model, w.Series.UpperAirSource);
        Assert.AreEqual(715, w.Series.SourceElevation);
        Assert.IsLessThanOrEqualTo(w.T0 - 168 * H, w.Series.Hours[0].Time);
        Assert.IsGreaterThan(4 * 3600, w.MaxDuration);
        Assert.IsEmpty(w.Warnings);
        Assert.IsFalse(n.Calls.Any(u => u.Contains("bom_access")));
    }

    /// What:  the drought figures of Katoomba now, with the archive gap filled from the forecast.
    /// Why:   the fire danger would be computed from a wrong dryness.
    /// ELI18: The app works out how dry the ground is from a year of rain.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveDrought_NowAtKatoomba_FillsTheGapFromTheForecast()
    {
        // Arrange
        using var n = Network(ScenarioKit.KatoombaNowRoutes());
        WeatherContext c = Ctx(n.Kv);
        ResolvedWeather w = await Resolve(new WeatherMode.Now(), c);

        // Act
        DroughtResult d = await WeatherSources.ResolveDrought(w, c);

        // Assert
        Assert.HasCount(365, d.Daily);
        Assert.AreEqual(("2025-09-27", "2026-09-26"), (d.Daily[0].Date, d.Daily[^1].Date));
        Assert.AreEqual(64.6, d.Kbdi, 3);
        Assert.AreEqual(8.47, d.Df, 0.3);
        Assert.AreEqual(1400, d.AnnualRainfall);
        Assert.Contains(Messages.DailyGapFilled(5), d.Warnings);
    }

    /// What:  the drought figures from the archive alone.
    /// Why:   the drought index would differ from the spec's vector.
    /// ELI18: A year of recorded rain gives the known dryness.
    [TestMethod]
    [TestCategory("Weather")]
    public void DroughtFromDaily_TheKatoombaArchive_MatchesTheSpecVector()
    {
        // Arrange
        DailyWeather[] daily = [.. OpenMeteo.ParseOpenMeteoDaily(ScenarioKit.Fixture("openmeteo-archive-katoomba-365d.json"))];

        // Act
        DroughtResult d = WeatherSources.DroughtFromDaily(daily, 1400, 0);

        // Assert
        Assert.AreEqual(58.2, d.Kbdi, 3);
        Assert.AreEqual(8.23, d.Df, 0.3);
    }

    /// What:  a first model with no required values.
    /// Why:   the run would have no weather instead of the next model's.
    /// ELI18: When one model is empty the app asks the next one and says so.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_WithAnEmptyBestMatch_FallsBackToEcmwf()
    {
        // Arrange
        using var n = Network(Route(Access, "models=best_match"), Route(Forecast, "api.open-meteo.com/v1/forecast", "models=ecmwf_ifs&"));

        // Act
        ResolvedWeather w = await Resolve(new WeatherMode.Now(), Ctx(n.Kv));

        // Assert
        Assert.Contains(Messages.WeatherModelFallback("ecmwf_ifs"), w.Warnings);
        StringAssert.Contains(w.Series.Source, "ecmwf_ifs");
    }

    /// What:  a surface answer with no pressure levels.
    /// Why:   the plume would run on a made-up profile while a real one exists.
    /// ELI18: The air above is asked again from another model.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_WithoutLevels_MergesThemFromTheLevelModel()
    {
        // Arrange
        using var n = Network(Route(StripLevels(), "models=best_match"), Route(Forecast, "models=ecmwf_ifs025"));

        // Act
        ResolvedWeather w = await Resolve(new WeatherMode.Now(), Ctx(n.Kv));

        // Assert
        Assert.AreEqual((UpperAirSource?)UpperAirSource.Model, w.Series.UpperAirSource);
        Assert.Contains(Messages.PressureLevelFallback("ecmwf_ifs025"), w.Warnings);
        Assert.HasCount(4, w.Series.Hours[10].PressureLevels!);
        StringAssert.Contains(n.Calls.First(u => u.Contains("ecmwf_ifs025")), "geopotential_height_850hPa");
    }

    /// What:  no pressure levels from any model.
    /// Why:   the made profile would pass for a forecast.
    /// ELI18: With no data for the air above, the app says it makes one up.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_WithNoLevelsAnywhere_WarnsOfASyntheticProfile()
    {
        // Arrange
        using var n = Network(Route(StripLevels(), "models=best_match"));

        // Act
        ResolvedWeather w = await Resolve(new WeatherMode.Now(), Ctx(n.Kv));

        // Assert
        Assert.AreEqual((UpperAirSource?)UpperAirSource.Synthetic, w.Series.UpperAirSource);
        Assert.Contains(Messages.SyntheticUpperAir, w.Warnings);
    }

    /// What:  a service that answers "too many requests".
    /// Why:   the app would hammer the service or show no weather.
    /// ELI18: The app waits, tries again, then uses the copy it kept.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_WithARateLimit_WaitsThenUsesTheStaleCopy()
    {
        // Arrange
        IKV kv;
        using (var first = Network(ScenarioKit.KatoombaNowRoutes()))
        {
            kv = first.Kv;
            await Resolve(new WeatherMode.Now(), Ctx(kv));
        }
        using var limited = Network(new ScenarioKit.Route(["open-meteo"], "", 429));
        List<string> status = [];

        // Act
        ResolvedWeather w = await Resolve(new WeatherMode.Now(), Ctx(kv, onStatus: status.Add));

        // Assert
        Assert.IsGreaterThanOrEqualTo(3, status.Count(s => s.Contains("rate limit")));
        Assert.AreEqual(WeatherOrigin.Stale, w.Origin);
        Assert.IsGreaterThan(100, w.Series.Hours.Length);
    }

    /// What:  offline with a stored forecast that covers the start.
    /// Why:   the app would ignore the weather it kept.
    /// ELI18: With no signal the app uses the kept weather and says how old it is.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_OfflineWithAStoredForecast_UsesIt()
    {
        // Arrange
        using var n = Network(ScenarioKit.KatoombaNowRoutes());
        await Resolve(new WeatherMode.Now(), Ctx(n.Kv));

        // Act
        ResolvedWeather w = await Resolve(new WeatherMode.Now(), Ctx(n.Kv, online: false, now: Now + 20 * H));

        // Assert
        Assert.AreEqual((WeatherOrigin.Cache, Now + 20 * H), (w.Origin, w.T0));
        Assert.IsTrue(w.Warnings.Any(x => x.StartsWith("Offline: using weather stored", StringComparison.Ordinal)));
    }

    /// What:  offline with nothing stored.
    /// Why:   the build would fail with no signal.
    /// ELI18: With no signal and nothing kept, a made weather day is used.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_OfflineWithNothingStored_UsesTheFallbackPreset()
    {
        // Arrange
        using var n = Network();

        // Act
        ResolvedWeather w = await Resolve(new WeatherMode.Forecast { Start = Now + 5 * H }, Ctx(n.Kv, online: false));

        // Assert
        Assert.AreEqual((WeatherOrigin.Fallback, WeatherSourceKind.Preset, Now + 5 * H), (w.Origin, w.Series.Kind, w.T0));
        Assert.IsTrue(w.Warnings.Any(x => x.Contains("choose a preset, manual entry or a replay")));
        Assert.IsEmpty(n.Calls);
    }

    /// What:  the daily history offline with nothing stored.
    /// Why:   the drought figures would be zero, or the build would stop.
    /// ELI18: With no rain history the app uses its safe default dryness.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task DailyHistory_OfflineWithNothingStored_GivesTheDroughtDefaults()
    {
        // Arrange
        using var n = Network();
        WeatherContext c = Ctx(n.Kv, online: false);
        ResolvedWeather w = await Resolve(new WeatherMode.Now(), c);

        // Act
        DroughtResult preset = await WeatherSources.ResolveDrought(w, c);
        DailyHistory hist = await WeatherSources.DailyHistory(Kat, Now, c);
        DroughtResult none = WeatherSources.DroughtFromDaily([], null, 0);

        // Assert
        Assert.AreEqual(120, preset.Kbdi);
        Assert.IsEmpty(hist.Daily);
        Assert.AreEqual((7.0, 60.0), (none.Df, none.Kbdi));
        Assert.Contains(Messages.DroughtDefaults, none.Warnings);
    }

    /// What:  a day in 2019, served by the historical forecast.
    /// Why:   a past day would be built with no warning about its thin data.
    /// ELI18: An old day loads and the app says what is missing.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_APastDay_TriesTheLevelModelsAndWarns()
    {
        // Arrange
        using var n = Network(Route(ScenarioKit.FixtureText("replay-gospers-2019-12-19.json"), "historical-forecast-api", "models=ecmwf_ifs&"));
        double t0 = ScenarioKit.Utc(2019, 12, 19, 3);

        // Act
        ResolvedWeather w = await Resolve(new WeatherMode.Past { Start = t0 }, Ctx(n.Kv, centre: Gospers, siteId: "gospers"));

        // Assert
        Assert.AreEqual(WeatherSourceKind.Historical, w.Series.Kind);
        Assert.AreEqual((UpperAirSource?)UpperAirSource.Synthetic, w.Series.UpperAirSource);
        Assert.Contains(Messages.SyntheticUpperAir, w.Warnings);
        Assert.IsTrue(w.Warnings.Any(x => x.StartsWith("Only", StringComparison.Ordinal)));
        Assert.IsTrue(n.Calls.Any(u => u.Contains("ecmwf_ifs025")));
    }

    /// What:  a past day when only the reanalysis answers.
    /// Why:   the last fallback would be lost.
    /// ELI18: If the first services fail, the old-weather archive is used.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_WithOnlyTheArchive_FallsBackToEra5()
    {
        // Arrange
        using var n = Network(Route(ScenarioKit.FixtureText("replay-gospers-2019-12-19.json"), "archive-api.open-meteo.com/v1/archive", "models=era5", "hourly="));
        double t0 = ScenarioKit.Utc(2019, 12, 19, 3);

        // Act
        ResolvedWeather w = await Resolve(new WeatherMode.Past { Start = t0 }, Ctx(n.Kv, centre: Gospers, siteId: "gospers"));

        // Assert
        Assert.AreEqual(WeatherOrigin.Network, w.Origin);
        StringAssert.Contains(w.Series.Source, "era5 ERA5 reanalysis");
        Assert.Contains(Messages.WeatherModelFallback("era5"), w.Warnings);
        Assert.Contains(Messages.SyntheticUpperAir, w.Warnings);
    }

    /// What:  a preset weather.
    /// Why:   a preset would ask the network or stand at the wrong height.
    /// ELI18: A made weather day needs no signal.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_APreset_StandsAtTheMedianHeightWithNoNetwork()
    {
        // Arrange
        using var n = Network();

        // Act
        ResolvedWeather w = await Resolve(new WeatherMode.Preset { PresetId = "mild-spring-hr", Start = ScenarioKit.Utc(2026, 10, 15) }, Ctx(n.Kv));
        DroughtResult d = await WeatherSources.ResolveDrought(w, Ctx(n.Kv));

        // Assert
        Assert.AreEqual(((double?)745, (double?)1400), (w.Series.SourceElevation, w.Series.AnnualRainfall));
        Assert.IsEmpty(n.Calls);
        Assert.AreEqual((8.0, 60.0), (d.Df, d.Kbdi));
    }

    /// What:  a preset id that does not exist.
    /// Why:   a wrong id would build some other weather.
    /// ELI18: An unknown made day is an error.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_AnUnknownPreset_Throws()
    {
        // Arrange
        var mode = new WeatherMode.Preset { PresetId = "nope", Start = 0 };

        // Act
        Func<Task> act = () => Resolve(mode, Ctx());

        // Assert
        Exception e = await Assert.ThrowsAsync<Exception>(act);
        StringAssert.Contains(e.Message, "Unknown weather preset");
    }

    /// What:  a bundled fire day.
    /// Why:   a replay would need the network or lose its drought.
    /// ELI18: A recorded fire day works with no signal.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_AReplay_ReadsTheBundledDayAndItsDrought()
    {
        // Arrange
        using var n = Network();
        WeatherContext c = Ctx(n.Kv, centre: Gospers, siteId: "gospers");

        // Act
        ResolvedWeather w = await Resolve(new WeatherMode.Replay { ReplayId = "gospers-2019-12-19" }, c);
        DroughtResult d = await WeatherSources.ResolveDrought(w, c);

        // Assert
        Assert.AreEqual(WeatherOrigin.Bundled, w.Origin);
        Assert.AreEqual(125.4, d.Kbdi, 3);
        Assert.AreEqual(10, d.Df, 0.05);
        Assert.IsEmpty(n.Calls);
    }

    /// What:  readings typed by hand.
    /// Why:   a manual run would have no days before it, or no drought index.
    /// ELI18: The typed weather starts a day early and gets a dryness figure.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_AManualSeries_IsHeldBackForTheSpinUp()
    {
        // Arrange
        var series = new WeatherSeries
        {
            Kind = WeatherSourceKind.Manual, Source = "Manual entry", Location = Kat, Timezone = "Australia/Sydney", DroughtFactor = 9,
            Hours = [.. Enumerable.Range(0, 4).Select(i => new WeatherHour { Time = Now + (i - 1) * H, Temperature = 34, RelativeHumidity = 15, WindSpeed10 = 8, WindDir10 = 315 })],
        };

        // Act
        ResolvedWeather w = await Resolve(new WeatherMode.Manual { Series = series }, Ctx());
        DroughtResult d = await WeatherSources.ResolveDrought(w, Ctx());

        // Assert
        Assert.AreEqual(Now, w.T0);
        Assert.AreEqual(Now - 24 * H, w.Series.Hours[0].Time);
        Assert.AreEqual(950, w.Series.SourceElevation);
        Assert.IsGreaterThan(60, w.Series.Kbdi!.Value);
        Assert.AreEqual(0, WeatherSources.RainTodayBefore(w.Series, w.T0));
        Assert.AreEqual(9, d.Df);
    }

    /// What:  a belt-kit reading on top of a forecast.
    /// Why:   the reading taken on the ground would change nothing.
    /// ELI18: What the crew measures changes the forecast near them.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_ABeltKitReadingOnAForecast_AdjustsItAndAddsAWindEdit()
    {
        // Arrange
        using var n = Network(ScenarioKit.KatoombaNowRoutes());
        var reading = new BeltKitReading
        {
            Time = Now, Temperature = 40, RelativeHumidity = 10, DewPoint = 2, WindSpeed10 = 9, WindDir10 = 290, PressureHpa = 900,
            Exposure = BeltExposure.Open, Elevation = 950,
        };

        // Act
        ResolvedWeather w = await Resolve(new WeatherMode.Now(), Ctx(n.Kv, beltKit: [reading]));

        // Assert
        Assert.HasCount(1, w.Edits);
        Assert.AreEqual(1000, w.Edits[0].Radius);
        Assert.IsGreaterThan(Fixture().Hours.Single(h => h.Time == Now).Temperature, w.Series.Hours.Single(h => h.Time == Now).Temperature);
        Assert.IsTrue(w.Warnings.Any(x => x.StartsWith("Belt-kit reading applied", StringComparison.Ordinal)));
    }

    /// What:  the past days asked of the forecast for any start.
    /// Why:   the moisture would be spun up from too few days.
    /// ELI18: The app always asks a full week before the start.
    [TestMethod]
    [TestCategory("Weather")]
    public void ForecastPastDaysFor_AnyStart_ReachesSevenDaysBack()
    {
        // Arrange
        double[] nows = [ScenarioKit.Utc(2026, 9, 27, 0, 5), Now, ScenarioKit.Utc(2026, 9, 27, 23, 50)];

        // Act
        var cases = (from now in nows from back in new[] { 0, 0.3, 1, 5.5, 30, 80 } select (now, t0: now - back * Day, p: WeatherSources.ForecastPastDaysFor(now - back * Day, now))).ToList();

        // Assert
        foreach (var (now, t0, p) in cases)
        {
            double dataStart = Math.Floor(now / Day) * Day - p * Day;
            Assert.IsLessThanOrEqualTo(t0 - 7 * Day, dataStart);
            Assert.IsGreaterThan(t0 - 8 * Day - 1, dataStart);
        }
        foreach (double now in nows) Assert.AreEqual(7, WeatherSources.ForecastPastDaysFor(now + 3 * Day, now));
    }

    /// What:  a stored forecast that ends just after the start.
    /// Why:   the last stored hour would be held for the whole run.
    /// ELI18: A kept forecast is used only when it still covers the run.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_OfflineNearTheEndOfTheStoredForecast_UsesItOnlyWithAnHourLeft()
    {
        // Arrange
        using var n = Network(ScenarioKit.KatoombaNowRoutes());
        await Resolve(new WeatherMode.Now(), Ctx(n.Kv));
        double last = Fixture().Hours[^1].Time;

        // Act
        ResolvedWeather late = await Resolve(new WeatherMode.Forecast { Start = last - 0.5 * H }, Ctx(n.Kv, online: false));
        ResolvedWeather ok = await Resolve(new WeatherMode.Forecast { Start = last - 2 * H }, Ctx(n.Kv, online: false));

        // Assert
        Assert.AreEqual(WeatherOrigin.Fallback, late.Origin);
        Assert.AreEqual(WeatherOrigin.Cache, ok.Origin);
        Assert.AreEqual(2 * 3600, ok.MaxDuration, 5e-7);
    }

    /// What:  a signal but no usable model answer.
    /// Why:   the message would blame the signal when the service failed.
    /// ELI18: The app says the service gave nothing, not that you are offline.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_OnlineWithNoUsableAnswer_SaysUnavailableNotOffline()
    {
        // Arrange
        using var n = Network(Route(Access, "api.open-meteo.com/v1/forecast"));

        // Act
        ResolvedWeather w = await Resolve(new WeatherMode.Now(), Ctx(n.Kv));

        // Assert
        Assert.AreEqual(WeatherOrigin.Fallback, w.Origin);
        Assert.IsTrue(w.Warnings.Any(x => x.StartsWith("No usable forecast from the weather service", StringComparison.Ordinal)));
        Assert.IsFalse(w.Warnings.Any(x => x.StartsWith("Offline", StringComparison.Ordinal)));
    }

    /// What:  belt-kit readings as the weather of a manual run.
    /// Why:   the wet bulb or the hand-held wind would be read wrongly.
    /// ELI18: The crew's readings become the weather of the run.
    [TestMethod]
    [TestCategory("Weather")]
    public async Task ResolveWeather_BeltKitReadingsInAManualRun_AreTheWeather()
    {
        // Arrange
        BeltKitReading r = BeltKit.BeltKitReading(new BeltKitInput { DryBulb = 32, WetBulb = 19, WindKmh = 25, WindDir = 315, Time = Now, Elevation = 950 });
        var series = new WeatherSeries { Kind = WeatherSourceKind.Manual, Source = "UI", Location = Kat, Timezone = "Australia/Sydney", Hours = [], DroughtFactor = 8 };

        // Act
        ResolvedWeather w = await Resolve(new WeatherMode.Manual { Series = series }, Ctx(beltKit: [r]));
        WeatherHour h = Weather.WeatherAt(w.Series, Now);

        // Assert
        Assert.AreEqual(Now, w.T0);
        Assert.AreEqual(WeatherSourceKind.BeltKit, w.Series.Kind);
        Assert.AreEqual(25 / 3.6 * 1.25, h.WindSpeed10, 5e-10);
        Assert.AreEqual(BeltKit.PsychrometerRh(32, 19, Physics.PressureIsa(950)), h.RelativeHumidity, 5e-10);
        Assert.AreEqual((950.0, 8.0), (w.Series.SourceElevation!.Value, w.Series.DroughtFactor!.Value));
        Assert.IsGreaterThanOrEqualTo(Now + 4 * H, w.Series.Hours[^1].Time);
    }
}
