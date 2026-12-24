// src/scenario/datasets.test.ts: the data set records of whole builds: the bundled demo, a place online on a fake network and then
// its stored copies, a small area inside a demo square, a saved pack and a place with no data. Not carried: the credit texts of
// Settings, structuredClone and the TypeScript's committed fixtures.
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Fs.Scenario.Data;
using Fs.Scenario.Tests.DataLoading;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
[DoNotParallelize]
public sealed class DatasetsTests
{
    private const double H = 3.6e6;
    private const double Now = ScenarioKit.KatoombaNow;
    private static LatLon Kat => ScenarioKit.Katoomba;

    [ClassInitialize]
    public static void PublicFolder(TestContext _) => Assets.SetNodePublicDir(Kit.Public + Path.DirectorySeparatorChar);

    private static DatasetRecord Rec(ScenarioData s, string id) =>
        Datasets.FindDataset(s.Datasets, id) ?? throw new AssertFailedException($"no record '{id}' (have {string.Join(", ", s.Datasets!.Select(x => x.Id))})");

    private static DatasetStat Stat(DatasetRecord r, string label) => r.Stats.Single(x => x.Label == label);

    private static string At(string path) => Path.Combine(Kit.Public, path);

    private static long Size(string path) => new FileInfo(At(path)).Length;

    private static double PresetStart => Presets.WeatherPresets["hot-nw-sw-change"].CanonicalStart(Kat.Lon, 2026);

    private static ScenarioRequest Demo(double extent, double duration) => new()
    {
        Centre = Kat, Extent = extent, DemoSiteId = "katoomba", Duration = duration, Online = false,
        Weather = new WeatherMode.Preset { PresetId = "hot-nw-sw-change", Start = PresetStart },
    };

    private static async Task<ScenarioData> Offline(ScenarioRequest req)
    {
        using var n = new ScenarioKit.Network();
        ScenarioData s = await Fs.Scenario.Build.BuildScenario(req);
        Assert.IsEmpty(n.Calls);
        return s;
    }

    // Everything a record set must satisfy, whatever the scenario.
    private static void CheckInventory(ScenarioData s)
    {
        DatasetRecord[] ds = s.Datasets!;
        DatasetSummary sum = s.DatasetSummary!;
        Assert.IsGreaterThanOrEqualTo(14, ds.Length);
        CollectionAssert.AreEqual(Array.Empty<string>(), Datasets.DatasetIssues(ds));
        CollectionAssert.AreEqual(Datasets.SortDatasets(ds).Select(r => r.Id).ToArray(), ds.Select(r => r.Id).ToArray());
        foreach (string id in new[] { "terrain", "imagery", "vegetation-svtm", "canopy-height", "fire-history", "fuel-derived", "weather", "upper-air", "drought-history", "roads", "fire-trails", "homes", "zones", "place-names", "user-edits" })
            Rec(s, id);
        Assert.AreEqual(ds.Length, sum.Totals.Count);
        Assert.AreEqual(ds.Sum(r => r.Sizes.TransferredBytes), sum.Totals.TransferredBytes);
        Assert.AreEqual(ds.Sum(r => r.Sizes.NetworkBytes), sum.Totals.NetworkBytes);
        Assert.AreEqual(ds.Sum(r => r.Sizes.Requests), sum.Totals.Requests);
        Assert.AreEqual(1, sum.Totals.CellShareByOrigin.Values.Sum(), 5e-5);
        GridSpec g = s.Terrain.Grid;
        Assert.AreEqual((g.Nx, g.Ny, g.CellSize, s.Extent), (sum.Model.Nx, sum.Model.Ny, sum.Model.CellSizeM, sum.Model.ExtentM));
        Assert.AreEqual((s.Id, s.Options.Seed, g.CellSize), (sum.Reproduce.ScenarioId, sum.Reproduce.Seed, sum.Reproduce.CellSizeM));
        Assert.AreEqual(g.Nx * g.Ny, sum.WorkingMemory!.Cells);
        Assert.IsGreaterThan(0, sum.WorkingMemory.TotalBytes);
        foreach (DatasetRecord r in ds.Where(Datasets.IsSubstitute)) Assert.IsTrue(sum.Fallbacks.Any(f => f.Id == r.Id), r.Id);
        string json = Datasets.DatasetsToJson(ds, sum);
        Assert.AreEqual(json, Datasets.DatasetsToJson(ds, sum));
        using (JsonDocument doc = JsonDocument.Parse(json)) Assert.AreEqual(ds.Length, doc.RootElement.GetProperty("datasets").GetArrayLength());
        string csv = Datasets.DatasetsToCsv(ds);
        Assert.HasCount(ds.Length + 1, csv.TrimEnd().Split("\r\n"));
        string txt = Datasets.DatasetsToText(ds, sum);
        foreach (string t in new[] { json, csv, Datasets.DatasetsToCsv(ds, true), txt }) Assert.DoesNotMatchRegex(new Regex(@"\bNaN\b|\bundefined\b|\bInfinity\b"), t);
        foreach (DatasetRecord r in ds) StringAssert.Contains(txt, r.Title);
    }

    private static Task<ScenarioData>? _katoomba;
    private static Task<ScenarioData> Katoomba() => _katoomba ??= Offline(Demo(9000, 4 * 3600));

    /// What:  the whole set of records of the bundled demo.
    /// Why:   the Data screen would show wrong totals or a broken export.
    /// ELI18: The list of data is complete and its numbers add up.
    [TestMethod]
    [TestCategory("Datasets")]
    public async Task BuildScenario_TheBundledDemo_HasAConsistentInventory()
    {
        // Arrange
        // Act
        ScenarioData s = await Katoomba();

        // Assert
        CheckInventory(s);
    }

    /// What:  the sizes and dates of the bundled files.
    /// Why:   the app would claim a download, or a wrong date, for data it carries.
    /// ELI18: Carried files are reported with their real size and nothing from the network.
    [TestMethod]
    [TestCategory("Datasets")]
    public async Task BuildScenario_TheBundledDemo_ReportsItsFilesAndNoNetwork()
    {
        // Arrange
        // Act
        ScenarioData s = await Katoomba();

        // Assert
        DatasetRecord t = Rec(s, "terrain");
        Assert.AreEqual((DatasetOrigin.Bundled, DatasetStatus.Used, "Bundled demo site 'katoomba'"), (t.Origin, t.Status, t.OriginDetail));
        Assert.AreEqual(Size("demo/katoomba/dem5m.png") + Size("demo/katoomba/dem5m.json"), t.Sizes.TransferredBytes);
        Assert.AreEqual(0, t.Sizes.NetworkBytes);
        Assert.AreEqual(RetrievedBasis.BundleCapture, t.Vintage.RetrievedBasis);
        StringAssert.Matches(Datasets.IsoDate(t.Vintage.RetrievedAt), new Regex("^2026-09-2[0-9]$"));
        Assert.AreEqual(5, t.Native!.ResolutionM);
        Assert.AreEqual((30.0, 300, 300, DatasetResampling.BlockAverage), (t.Model!.ResolutionM!.Value, t.Model.Width!.Value, t.Model.Height!.Value, t.Model.Resampling));
        StringAssert.Contains(t.Model.Note, "Cliff faces are drawn steeper than the data so they read as rock walls. Fire, wind and slope numbers use the data as received.");
        Assert.IsGreaterThan(700, Stat(t, "Relief (highest minus lowest)").Raw!.Value);
        Assert.AreEqual(0, s.DatasetSummary!.Totals.NetworkBytes);
        StringAssert.Contains(Rec(s, "bundled-site").Stats.First(x => x.Label.Contains("Whole bundle")).Value, "MB");
    }

    /// What:  the credits and coverage of the photo, vegetation, history and weather records.
    /// Why:   data would be shown without its credit or claimed complete when it is not.
    /// ELI18: Each set of data says who made it and how much of the area it covers.
    [TestMethod]
    [TestCategory("Datasets")]
    public async Task BuildScenario_TheBundledDemo_CreditsAndQualifiesItsData()
    {
        // Arrange
        // Act
        ScenarioData s = await Katoomba();

        // Assert
        DatasetRecord im = Rec(s, "imagery");
        Assert.AreEqual(DatasetOrigin.Bundled, im.Origin);
        StringAssert.Contains(im.Attribution, "Spatial Services");
        StringAssert.Contains(im.Vintage.CaptureSummary, "several capture dates");
        StringAssert.Matches(Datasets.ImageryCredit(s.Datasets), new Regex("^Aerial photo © State of New South Wales.*mosaic of several capture dates"));
        DatasetRecord v = Rec(s, "vegetation-svtm");
        Assert.AreEqual(DatasetStatus.Partial, v.Status);
        Assert.IsTrue(v.Coverage.Fraction is > 0.7 and < 1);
        StringAssert.Contains(v.Vintage.VersionNote, "not read from the service");
        DatasetRecord fh = Rec(s, "fire-history");
        Assert.AreEqual("2026-09-07", fh.Vintage.CurrentTo);
        Assert.AreEqual(1, fh.Distribution!.Values.Sum(), 5e-4);
        Assert.AreEqual((DatasetOrigin.Preset, DatasetStatus.Used), (Rec(s, "weather").Origin, Rec(s, "weather").Status));
        StringAssert.Contains(Rec(s, "upper-air").What, "850, 700 and 500 hPa");
        Assert.IsGreaterThan(100, Stat(Rec(s, "roads"), "Total length").Raw!.Value);
        Assert.AreEqual(DatasetStatus.Skipped, Rec(s, "user-edits").Status);
    }

    private sealed record Online(ScenarioData Live, ScenarioData Stored, int TileCalls, Dictionary<string, int> Served);

    private static Task<Online>? _online;
    private static Task<Online> Blackheath() => _online ??= BuildOnline();

    // A place with no bundle: the live services on a fake network, then seven hours later with no signal.
    private static async Task<Online> BuildOnline()
    {
        byte[][] tiles = [.. Directory.GetFiles(At("demo/katoomba/terrarium/13/7514")).Order(StringComparer.Ordinal).Select(File.ReadAllBytes)];
        JsonArray veg = JsonNode.Parse(File.ReadAllText(At("demo/katoomba/vegetation.geojson")))!["features"]!.AsArray();
        JsonArray fire = JsonNode.Parse(File.ReadAllText(At("demo/katoomba/fire-history.geojson")))!["features"]!.AsArray();
        var served = new Dictionary<string, int>(StringComparer.Ordinal);
        string Page(string url, JsonArray features)
        {
            Match m = Regex.Match(url, "resultOffset=([0-9]+)");
            int off = m.Success ? int.Parse(m.Groups[1].Value) : 0;
            var page = new JsonObject { ["type"] = "FeatureCollection", ["features"] = new JsonArray([.. features.Skip(off).Take(1000).Select(f => f!.DeepClone())]) };
            string text = page.ToJsonString();
            lock (served) served[url] = Encoding.UTF8.GetByteCount(text);
            return text;
        }
        ScenarioKit.Route[] routes = [.. ScenarioKit.KatoombaNowRoutes(), ScenarioKit.Of("openmeteo-archive-katoomba-365d.json", "archive-api.open-meteo.com/v1/archive", "daily=")];
        var nsw = new FakeNsw();
        var places = new HttpMessageInvoker(nsw.Handler);
        var handler = new FakeHandler(async (call, _, ct) =>
        {
            if (call.Url.Contains("elevation-tiles-prod/terrarium/14/"))
                return Reply.Response(tiles[int.Parse(Regex.Match(call.Url, "/([0-9]+)\\.png").Groups[1].Value) % tiles.Length]);
            if (call.Url.Contains("SVTM_NSW_Extant_PCT/MapServer/3/query")) return Reply.Response(Encoding.UTF8.GetBytes(Page(call.Url, veg)));
            if (call.Url.Contains("NPWS_Fire_History/MapServer/0/query")) return Reply.Response(Encoding.UTF8.GetBytes(Page(call.Url, fire)));
            if (routes.FirstOrDefault(r => r.Match.All(call.Url.Contains)) is { } r) return Reply.Response(Encoding.UTF8.GetBytes(r.Body), r.Status);
            return await places.SendAsync(new HttpRequestMessage(HttpMethod.Post, call.Url) { Content = new StringContent(call.Body ?? "", Encoding.UTF8, "application/x-www-form-urlencoded") }, ct);
        });
        IKV kv = Data.Cache.CreateMemoryKV();
        Func<double> clock = Fs.Scenario.Build.Clock;
        try
        {
            Data.Cache.SetDefaultCache(kv);
            Http.SetHttpConfig(c => { c.Handler = handler; c.Platform = HttpPlatform.Native; c.RetryDelayMs = 1; });
            var req = new ScenarioRequest { Name = "Blackheath (fake network)", Centre = FakeNsw.Centre, Extent = 4500, Weather = new WeatherMode.Now(), Duration = 4 * 3600, Online = true, Now = Now };
            Fs.Scenario.Build.Clock = () => Now;
            ScenarioData live = await Fs.Scenario.Build.BuildScenario(req);
            int tileCalls = handler.Calls.Count(c => c.Url.Contains("terrarium/14/"));
            // The store stamps its copies with the machine's clock: put them at the time of the live build.
            foreach (string key in await kv.Keys())
            {
                // A stored tile is a byte array and carries no time; the fetch records do (CacheRecord.T).
                if (await kv.Get<object>(key) is not JsonElement { ValueKind: JsonValueKind.Object } e || !e.TryGetProperty("T", out _)) continue;
                JsonNode node = JsonNode.Parse(e.GetRawText())!;
                node["T"] = Now;
                using JsonDocument doc = JsonDocument.Parse(node.ToJsonString());
                await kv.Put(key, doc.RootElement.Clone());
            }
            Fs.Scenario.Build.Clock = () => Now + 7 * H;
            req.Online = false;
            req.Now = Now + 7 * H;
            ScenarioData stored = await Fs.Scenario.Build.BuildScenario(req);
            return new Online(live, stored, tileCalls, served);
        }
        finally
        {
            Fs.Scenario.Build.Clock = clock;
            Http.ResetHttpConfig();
            Data.Cache.SetDefaultCache(null);
        }
    }

    /// What:  the inventories of a live build and of the build from its stored copies.
    /// Why:   one of the two paths would show an incomplete list.
    /// ELI18: With or without a signal the list of data is complete.
    [TestMethod]
    [TestCategory("Datasets")]
    public async Task BuildScenario_APlaceOnlineThenOffline_HasConsistentInventories()
    {
        // Arrange
        // Act
        Online o = await Blackheath();

        // Assert
        CheckInventory(o.Live);
        CheckInventory(o.Stored);
    }

    /// What:  the terrain record of live tiles and of their stored copies.
    /// Why:   the bytes, the requests or the true resolution would be misreported.
    /// ELI18: The app says how much ground data it downloaded, and how coarse it is.
    [TestMethod]
    [TestCategory("Datasets")]
    public async Task BuildScenario_LiveTiles_AreCountedThenReadFromTheStore()
    {
        // Arrange
        // Act
        Online o = await Blackheath();

        // Assert
        DatasetRecord t = Rec(o.Live, "terrain"), again = Rec(o.Stored, "terrain");
        Assert.AreEqual(DatasetOrigin.Live, t.Origin);
        Assert.AreEqual(o.TileCalls, t.Sizes.Tiles);
        Assert.AreEqual(o.TileCalls, t.Endpoints.Single(e => e.Host == "s3.amazonaws.com").Requests);
        Assert.IsGreaterThanOrEqualTo(o.TileCalls, t.Sizes.Requests);
        Assert.IsGreaterThan(o.TileCalls * 20_000.0, t.Sizes.NetworkBytes);
        Assert.AreEqual(t.Sizes.NetworkBytes, t.Sizes.StoredOnDeviceBytes);
        Assert.AreEqual(("s3.amazonaws.com", "/elevation-tiles-prod/terrarium/14/{n}/{n}.png"), (t.Endpoints[0].Host, t.Endpoints[0].Path));
        Assert.AreEqual(RetrievedBasis.ThisBuild, t.Vintage.RetrievedBasis);
        Assert.AreEqual(30, t.Native!.ResolutionM);
        StringAssert.Contains(t.Native.Note, "interpolated from them: finer pixels, no extra detail");
        StringAssert.Contains(t.Model!.Note, "interpolated from 30 m satellite heights");
        Assert.AreEqual((DatasetOrigin.Cache, 0.0, RetrievedBasis.StoredCopy), (again.Origin, again.Sizes.NetworkBytes, again.Vintage.RetrievedBasis));
        Assert.IsGreaterThan(0, again.Sizes.CachedBytes);
    }

    /// What:  the vegetation and fire history records of live pages and of their stored copies.
    /// Why:   the download size would not be what the service sent.
    /// ELI18: The bytes on the record are the bytes received.
    [TestMethod]
    [TestCategory("Datasets")]
    public async Task BuildScenario_LiveLayers_ReportTheServedBytesThenTheStore()
    {
        // Arrange
        // Act
        Online o = await Blackheath();

        // Assert
        DatasetRecord v = Rec(o.Live, "vegetation-svtm");
        Assert.AreEqual(DatasetOrigin.Live, v.Origin);
        Assert.AreEqual(o.Served.Where(p => p.Key.Contains("SVTM")).Sum(p => p.Value), v.Sizes.NetworkBytes);
        Assert.AreEqual(o.Served.Keys.Count(k => k.Contains("SVTM")), v.Sizes.Requests);
        Assert.AreEqual("mapprod3.environment.nsw.gov.au", v.Endpoints[0].Host);
        Assert.AreEqual(DatasetOrigin.Live, Rec(o.Live, "fire-history").Origin);
        Assert.AreEqual(DatasetOrigin.Cache, Rec(o.Stored, "vegetation-svtm").Origin);
        Assert.AreEqual(DatasetOrigin.Cache, Rec(o.Stored, "fire-history").Origin);
    }

    /// What:  the weather record, live and seven hours old.
    /// Why:   an old forecast would look current.
    /// ELI18: After six hours the app says the forecast is old.
    [TestMethod]
    [TestCategory("Datasets")]
    public async Task BuildScenario_TheForecast_IsStaleAfterSixHours()
    {
        // Arrange
        // Act
        Online o = await Blackheath();

        // Assert
        DatasetRecord w = Rec(o.Live, "weather"), old = Rec(o.Stored, "weather");
        Assert.AreEqual(DatasetOrigin.Live, w.Origin);
        Assert.AreEqual((RetrievedBasis.ThisBuild, (double?)6, (bool?)null), (w.Vintage.RetrievedBasis, w.Vintage.StaleAfterHours, w.Vintage.Stale));
        Assert.IsTrue(w.Endpoints.Any(e => $"{e.Host}{e.Path}" == "api.open-meteo.com/v1/forecast"));
        Assert.AreEqual("Open-Meteo 'best match'", Stat(w, "Model").Value);
        StringAssert.StartsWith(Stat(w, "Downloaded").Value, $"{RecordKit.Day(w.Vintage.RetrievedAt)} (");
        Assert.DoesNotContain("ACCESS-G", string.Join(' ', w.Stats.Select(x => x.Value)));
        Assert.AreEqual(DatasetOrigin.Live, Rec(o.Live, "upper-air").Origin);
        Assert.AreEqual(DatasetOrigin.Live, Rec(o.Live, "drought-history").Origin);
        Assert.AreEqual((DatasetOrigin.Cache, (bool?)true), (old.Origin, old.Vintage.Stale));
        Assert.IsGreaterThanOrEqualTo(7, old.Vintage.AgeHoursAtBuild!.Value);
        StringAssert.Contains(string.Join(' ', old.Warnings), "older than 6 h");
        Assert.IsTrue(o.Stored.DatasetSummary!.Fallbacks.Any(f => f.Id == "weather"));
    }

    /// What:  the endpoints of every record of the live places.
    /// Why:   a query or a key would be shown and exported.
    /// ELI18: The app lists which services it asked, without the details of the question.
    [TestMethod]
    [TestCategory("Datasets")]
    public async Task BuildScenario_LiveServices_LeaveNoQueryInAnyEndpoint()
    {
        // Arrange
        // Act
        Online o = await Blackheath();

        // Assert
        DatasetRecord roads = Rec(o.Live, "roads");
        Assert.AreEqual(DatasetOrigin.Live, roads.Origin);
        Assert.IsGreaterThan(0, roads.Sizes.NetworkBytes);
        foreach (DatasetRecord r in o.Live.Datasets!.Concat(o.Stored.Datasets!))
            foreach (DatasetEndpoint e in r.Endpoints.Concat(r.SourceServices))
                Assert.DoesNotMatchRegex(new Regex("[?&=#]|token|key=", RegexOptions.IgnoreCase), $"{e.Host}{e.Path}");
        Assert.IsGreaterThan(0, o.Live.DatasetSummary!.Totals.StoredBytes);
    }

    private static Task<ScenarioData>? _small;
    private static Task<ScenarioData> Small() => _small ??= Offline(Demo(4000, 2 * 3600));

    /// What:  the places figures of a 4 km area inside the 9 km demo square.
    /// Why:   homes the fire cannot reach would be counted.
    /// ELI18: The counts are for your area, not for the whole map file.
    [TestMethod]
    [TestCategory("Datasets")]
    public async Task BuildScenario_ASmallAreaOfADemo_CountsOnlyWhatIsInside()
    {
        // Arrange
        using JsonDocument file = JsonDocument.Parse(File.ReadAllText(At("demo/katoomba/context.json")));
        int fileRoads = file.RootElement.GetProperty("roads").GetArrayLength(), fileHomes = file.RootElement.GetProperty("homes").GetArrayLength();

        // Act
        ScenarioData s = await Small();

        // Assert
        DatasetRecord roads = Rec(s, "roads");
        double inside = Stat(roads, "Road and track segments").Raw!.Value;
        Assert.IsTrue(inside > 0 && inside < fileRoads);
        Assert.AreEqual((fileRoads, inside, 1.0), (roads.Native!.Features!.Value, roads.Model!.Features!.Value, roads.Coverage.Fraction));
        Assert.IsLessThan(fileHomes / 2.0, Stat(Rec(s, "homes"), "Home address points").Raw!.Value);
        double zoned = Stat(Rec(s, "zones"), "Total area").Raw!.Value;
        Assert.IsTrue(zoned is > 0 and <= 16);
    }

    /// What:  the inputs named on the fuel record.
    /// Why:   a made-up drought would be called real data.
    /// ELI18: The fuel record says which of its inputs are real.
    [TestMethod]
    [TestCategory("Datasets")]
    public async Task BuildScenario_WithAPreset_SaysTheDroughtIsDesigned()
    {
        // Arrange
        // Act
        ScenarioData s = await Small();

        // Assert
        DatasetRecord fuel = Rec(s, "fuel-derived");
        Assert.AreEqual("real data", fuel.Parts!.Single(p => p.Label == "Ground height").Note);
        Assert.AreEqual("designed by the app, not real data", fuel.Parts!.Single(p => p.Label == "Rainfall history and drought").Note);
        StringAssert.Contains(fuel.Coverage.Note, "Every cell has a value");
    }

    /// What:  the day written on a record.
    /// Why:   a morning download would carry the day before.
    /// ELI18: Dates are the days in New South Wales.
    [TestMethod]
    [DataRow(2026, 10, 4, 19, 12, "2026-10-05")]
    [DataRow(2026, 6, 30, 14, 30, "2026-07-01")]
    [TestCategory("Datasets")]
    public void Day_NearMidnightUtc_IsTheSydneyDay(int y, int m, int d, int h, int min, string want)
    {
        // Arrange
        double ms = ScenarioKit.Utc(y, m, d, h, min);

        // Act
        string day = RecordKit.Day(ms);

        // Assert
        Assert.AreEqual(want, day);
        Assert.AreNotEqual(want, RecordKit.DayUtc(ms));
        Assert.AreEqual("", RecordKit.Day(0));
    }

    /// What:  the records of a build from a saved area pack.
    /// Why:   the field crew would not see that the data is the saved copy.
    /// ELI18: The list says which data comes from the saved area.
    [TestMethod]
    [TestCategory("Datasets")]
    public async Task BuildScenario_FromASavedPack_ReportsThePackAsTheOrigin()
    {
        // Arrange
        using var n = new ScenarioKit.Network();
        var centre = new LatLon { Lat = -35.2, Lon = 148.8 };
        GridSpec g10 = Grid.MakeGridSpec(centre, 7000, 10);
        JsonNode fc = JsonNode.Parse(ScenarioKit.FixtureText("openmeteo-forecast-katoomba.json"))!;
        fc["latitude"] = centre.Lat;
        fc["longitude"] = centre.Lon;
        using JsonDocument weather = JsonDocument.Parse(fc.ToJsonString());
        await Data.Cache.SaveAreaPack(new AreaPack
        {
            Id = "snowy", Name = "Snowy camp", Centre = centre, Extent = 7000, CreatedAt = Now - H,
            Items = new()
            {
                ["dem10"] = new HiResDem { Grid = g10, Elevation = SyntheticTerrain.SyntheticElevation(g10, SyntheticTerrainKind.Ridges, 3), Source = "AWS Terrain Tiles (Terrarium, SRTM 1″ ≈ 30 m), zoom 14, 20 tiles: 20 downloaded" },
                ["weather"] = weather.RootElement.Clone(),
                ["daily"] = new PackDaily { Daily = [.. OpenMeteo.ParseOpenMeteoDaily(ScenarioKit.Fixture("openmeteo-archive-katoomba-365d.json"))], AnnualRainfall = 900, FetchedAt = Now },
            },
        }, n.Kv);

        // Act
        ScenarioData s = await Fs.Scenario.Build.BuildScenario(new ScenarioRequest { Centre = centre, Extent = 6000, Weather = new WeatherMode.Now(), Duration = 4 * 3600, Online = false, Now = Now });

        // Assert
        CheckInventory(s);
        Assert.AreEqual((DatasetOrigin.AreaPack, "Area pack 'Snowy camp'"), (Rec(s, "terrain").Origin, Rec(s, "terrain").OriginDetail));
        Assert.IsGreaterThan(1_000_000, Rec(s, "terrain").Sizes.CachedBytes);
        Assert.AreEqual(DatasetOrigin.AreaPack, Rec(s, "weather").Origin);
        Assert.AreEqual(DatasetOrigin.AreaPack, Rec(s, "drought-history").Origin);
        DatasetRecord p = Rec(s, "area-pack");
        Assert.AreEqual((DatasetRole.Pack, DatasetOrigin.AreaPack, DatasetStatus.Used), (p.Role, p.Origin, p.Status));
        foreach (string part in new[] { "Snowy camp: ground height (10 m)", "Snowy camp: weather forecast", "Snowy camp: rainfall history" })
            Assert.IsTrue(p.Parts!.Any(x => x.Label == part), part);
        Assert.IsGreaterThan(1_000_000, p.Sizes.StoredOnDeviceBytes!.Value);
        StringAssert.Contains(Stat(p, "Pack 'Snowy camp' holds").Value, "ground height");
    }

    private static Task<ScenarioData>? _nowhere;
    private static Task<ScenarioData> Nowhere() => _nowhere ??= Offline(new ScenarioRequest
    {
        Name = "Somewhere offline", Centre = new LatLon { Lat = -34.4, Lon = 150.0 }, Extent = 6000, Weather = new WeatherMode.Now(), Duration = 3 * 3600, Online = false, Now = Now,
    });

    /// What:  the records of a build with no data for the place.
    /// Why:   made-up data would pass for real data.
    /// ELI18: Every stand-in says it is a stand-in.
    [TestMethod]
    [TestCategory("Datasets")]
    public async Task BuildScenario_AwayFromAllDataOffline_MarksEverySubstitute()
    {
        // Arrange
        // Act
        ScenarioData s = await Nowhere();

        // Assert
        CheckInventory(s);
        Assert.AreEqual((DatasetStatus.Fallback, DatasetOrigin.Synthetic), (Rec(s, "terrain").Status, Rec(s, "terrain").Origin));
        Assert.IsFalse(string.IsNullOrEmpty(Rec(s, "terrain").FallbackReason));
        Assert.AreEqual(DatasetStatus.Fallback, Rec(s, "vegetation-svtm").Status);
        Assert.AreEqual(DatasetStatus.Unavailable, Rec(s, "fire-history").Status);
        Assert.AreEqual((DatasetStatus.Fallback, DatasetOrigin.Preset), (Rec(s, "weather").Status, Rec(s, "weather").Origin));
        Assert.AreEqual(DatasetStatus.Unavailable, Rec(s, "imagery").Status);
        Assert.AreEqual(DatasetStatus.Unavailable, Rec(s, "roads").Status);
        Assert.AreEqual(0, s.DatasetSummary!.Totals.NetworkBytes);
        Assert.IsGreaterThan(0, s.DatasetSummary.Totals.CellShareByOrigin[DatasetOrigin.Synthetic]);
        Assert.IsEmpty(Datasets.CreditLines(s.Datasets));
    }

    /// What:  the fuel sources when there is no fire history.
    /// Why:   the fuel map would claim a history it never had.
    /// ELI18: With no fire history the app says so.
    [TestMethod]
    [TestCategory("Datasets")]
    public async Task BuildScenario_WithNoFireHistory_NeverClaimsIt()
    {
        // Arrange
        // Act
        ScenarioData s = await Nowhere();

        // Assert
        Assert.DoesNotMatchRegex(new Regex("NPWS Fire History(?! \\(|: unavailable)"), string.Join(" | ", s.Fuel.Sources));
        CollectionAssert.Contains(s.Fuel.Sources, "No fire history: steady-state fuel assumed");
    }
}
