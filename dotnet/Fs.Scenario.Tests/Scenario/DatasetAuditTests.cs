// src/scenario/datasetAudit.test.ts: each figure of the records against a ground truth measured without the app's ledger or record
// helpers (file sizes on disk, a walk of its own over the arrays of the built scenario), plus the loader and labelling rules.
using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Fs.Scenario.Data;
using Fs.Scenario.Tests.DataLoading;
using Fs.Solver;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
[DoNotParallelize]
public sealed class DatasetAuditTests
{
    private const double Now = ScenarioKit.KatoombaNow;
    private static LatLon Kat => ScenarioKit.Katoomba;

    [ClassInitialize]
    public static void PublicFolder(TestContext _) => Assets.SetNodePublicDir(Kit.Public + Path.DirectorySeparatorChar);

    private static string At(string path) => Path.Combine(Kit.Public, path);

    private static long FileSize(string path) => new FileInfo(At(path)).Length;

    private static DatasetRecord Rec(ScenarioData s, string id) =>
        Datasets.FindDataset(s.Datasets, id) ?? throw new AssertFailedException($"no record '{id}'");

    private static DatasetStat Stat(DatasetRecord r, string label) => r.Stats.Single(x => x.Label == label);

    // A walk of its own: every typed array once. The number lists of the TypeScript are arrays here too and are marked [WirePlain].
    private static double ArrayBytes(object? root, bool withoutContext = false)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<object?>();
        stack.Push(root);
        double n = 0;
        while (stack.Count > 0)
        {
            object? v = stack.Pop();
            if (v is null or string || v.GetType().IsPrimitive || v.GetType().IsEnum || !seen.Add(v)) continue;
            switch (v)
            {
                case Array a when a.GetType().GetElementType()!.IsPrimitive:
                    n += Buffer.ByteLength(a);
                    break;
                case IDictionary d:
                    foreach (object? x in d.Values) stack.Push(x);
                    break;
                case IEnumerable e:
                    foreach (object? x in e) stack.Push(x);
                    break;
                default:
                    foreach (PropertyInfo p in v.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    {
                        if (p.GetIndexParameters().Length > 0 || p.GetCustomAttribute<WirePlainAttribute>() != null) continue;
                        if (v is ScenarioData && (p.Name == nameof(ScenarioData.Datasets) || (withoutContext && p.Name == nameof(ScenarioData.Context)))) continue;
                        stack.Push(p.GetValue(v));
                    }
                    break;
            }
        }
        return n;
    }

    private static async Task<ScenarioData> Offline(ScenarioRequest req, Func<IKV, Task>? setup = null)
    {
        using var n = new ScenarioKit.Network();
        if (setup != null) await setup(n.Kv);
        ScenarioData s = await Fs.Scenario.Build.BuildScenario(req);
        Assert.IsEmpty(n.Calls);
        return s;
    }

    private static WeatherMode Preset(double lon) => new WeatherMode.Preset { PresetId = "hot-nw-sw-change", Start = Presets.WeatherPresets["hot-nw-sw-change"].CanonicalStart(lon, 2026) };

    private static Task<ScenarioData>? _katoomba;
    private static Task<ScenarioData> Katoomba() => _katoomba ??= Offline(new ScenarioRequest
    {
        Centre = Kat, Extent = 9000, DemoSiteId = "katoomba", Duration = 4 * 3600, Online = false, Weather = Preset(Kat.Lon),
    });

    /// What:  the memory figure of each record against a walk of the scenario.
    /// Why:   arrays would be counted twice, or not at all.
    /// ELI18: The memory numbers add up to what the scenario really holds.
    [TestMethod]
    [TestCategory("Audit")]
    public async Task BuildScenario_RecordMemory_IsTheScenarioHeldTwice()
    {
        // Arrange
        ScenarioData s = await Katoomba();

        // Act
        double main = ArrayBytes(s), worker = ArrayBytes(s, withoutContext: true);

        // Assert
        Assert.IsLessThan(main, worker);
        Assert.AreEqual(main + worker, s.DatasetSummary!.Totals.MemoryBytes);
        Assert.AreEqual(2 * ArrayBytes(s.FuelHistory), Rec(s, "fire-history").Sizes.MemoryBytes);
        Assert.AreEqual(2 * ArrayBytes(s.Fuel), Rec(s, "fuel-derived").Sizes.MemoryBytes);
        Assert.AreEqual(2 * (ArrayBytes(s.Terrain) + ArrayBytes(s.TerrainHiRes)), Rec(s, "terrain").Sizes.MemoryBytes);
        Assert.IsNull(Rec(s, "place-names").Sizes.MemoryBytes);
    }

    /// What:  the working memory rows of the worker's copy and of the fuel copies.
    /// Why:   the estimate would be a model's guess instead of the measured bytes.
    /// ELI18: The memory table uses real sizes.
    [TestMethod]
    [TestCategory("Audit")]
    public async Task BuildScenario_WorkingMemory_IsTheMeasuredBytes()
    {
        // Arrange
        ScenarioData s = await Katoomba();

        // Act
        WorkingMemory wm = s.DatasetSummary!.WorkingMemory!;
        double Item(string id) => wm.Items.Single(x => x.Id == id).Bytes;

        // Assert
        Assert.AreEqual(ArrayBytes(s), Item("scenario-main"));
        Assert.AreEqual(ArrayBytes(s, withoutContext: true), Item("scenario-worker"));
        Assert.AreEqual(2 * ArrayBytes(s.Fuel), Item("fuel"));
        Assert.AreEqual(wm.MainBytes + wm.WorkerBytes + wm.GpuBytes, wm.TotalBytes);
    }

    /// What:  the bytes read and the bundle record against the files on disk.
    /// Why:   a file read but not counted would hide.
    /// ELI18: The sizes shown are the sizes of the files.
    [TestMethod]
    [TestCategory("Audit")]
    public async Task BuildScenario_TheBundle_CountsEveryFile()
    {
        // Arrange
        ScenarioData s = await Katoomba();
        string[] read = ["dem5m.png", "dem5m.json", "imagery.jpg", "imagery.json", "vegetation.geojson", "canopy.png", "canopy.json", "fire-history.geojson", "context.json"];
        double readBytes = read.Sum(f => FileSize($"demo/katoomba/{f}"));
        string[] all = Directory.GetFiles(At("demo/katoomba"), "*", SearchOption.AllDirectories);
        string Mb(double bytes) => (bytes / 1e6).ToString("F1", CultureInfo.InvariantCulture) + " MB";

        // Act
        DatasetRecord b = Rec(s, "bundled-site");

        // Assert
        Assert.AreEqual(readBytes, s.DatasetSummary!.Totals.TransferredBytes);
        Assert.AreEqual(all.Length.ToString(CultureInfo.InvariantCulture), Stat(b, "Files").Value);
        Assert.AreEqual(Mb(all.Sum(f => new FileInfo(f).Length)), Stat(b, "Whole bundle for the site").Value);
        Assert.AreEqual(Mb(readBytes), Stat(b, "Read for this scenario").Value);
    }

    /// What:  the published resolution of terrain and imagery.
    /// Why:   the bundled copy's pixel size would pass for the provider's.
    /// ELI18: The app says how fine the original data is.
    [TestMethod]
    [TestCategory("Audit")]
    public async Task BuildScenario_AsPublished_IsTheProvidersResolution()
    {
        // Arrange
        ScenarioData s = await Katoomba();

        // Act
        DatasetRecord t = Rec(s, "terrain"), im = Rec(s, "imagery");

        // Assert
        Assert.AreEqual(5, t.Native!.ResolutionM);
        Assert.IsNull(t.Native.Width);
        Assert.AreEqual(40_075_016.686 * Math.Cos(Kat.Lat * Math.PI / 180) / Math.Pow(2, 23), im.Native!.ResolutionM!.Value, 0.05);
        Assert.AreEqual(8, im.Model!.ResolutionM);
    }

    /// What:  the grids and weather named by the records.
    /// Why:   a record could describe another scenario.
    /// ELI18: The list of data matches the model that was built.
    [TestMethod]
    [TestCategory("Audit")]
    public async Task BuildScenario_TheRecords_DescribeTheScenarioItself()
    {
        // Arrange
        ScenarioData s = await Katoomba();

        // Act
        GridSpec g = s.Terrain.Grid;
        DatasetModelInfo model = Rec(s, "terrain").Model!;

        // Assert
        Assert.AreEqual((g.Nx, g.Ny, g.CellSize), (model.Width!.Value, model.Height!.Value, model.ResolutionM!.Value));
        Assert.AreEqual(s.Weather.Hours.Count(), Rec(s, "weather").Native!.Records);
        CollectionAssert.AreEqual(Array.Empty<string>(), Datasets.DatasetIssues(s.Datasets!));
    }

    /// What:  the records of a replay's bundled weather files.
    /// Why:   the replay would claim files or a source it never read.
    /// ELI18: A replay names the two weather files it used.
    [TestMethod]
    [TestCategory("Audit")]
    public async Task BuildScenario_AReplay_NamesAndCountsItsFiles()
    {
        // Arrange
        var req = new ScenarioRequest { Centre = new LatLon { Lat = 0, Lon = 0 }, Extent = 9000, Duration = 4 * 3600, Online = false, Weather = new WeatherMode.Replay { ReplayId = "grose-2019-12-19" } };

        // Act
        ScenarioData s = await Offline(req);

        // Assert
        DatasetRecord w = Rec(s, "weather"), d = Rec(s, "drought-history");
        Assert.AreEqual(("bundled", "/replays/grose-2019-12-19.json", (int?)1), (w.Endpoints.Single().Host, w.Endpoints.Single().Path, w.Endpoints.Single().Requests));
        Assert.AreEqual(FileSize("replays/grose-2019-12-19.json"), w.Sizes.TransferredBytes);
        Assert.AreEqual(FileSize("replays/grose-2019-12-19-daily365.json"), d.Sizes.TransferredBytes);
        Assert.AreEqual(s.Weather.Daily!.Count(), d.Native!.Records);
        Assert.DoesNotMatchRegex(new Regex("ERA5 reanalysis daily|Grid point of the ERA5"), JsonSerializer.Serialize(d));
        Assert.AreEqual(2 * ArrayBytes(s.FuelHistory), Rec(s, "fire-history").Sizes.MemoryBytes);
    }

    /// What:  the records of a place with no bundle, offline.
    /// Why:   another site's photo details would be read and counted.
    /// ELI18: Away from the demo places nothing from them is read.
    [TestMethod]
    [TestCategory("Audit")]
    public async Task BuildScenario_AwayFromTheDemos_ReadsNoBundledFile()
    {
        // Arrange
        var req = new ScenarioRequest { Centre = new LatLon { Lat = -32.5, Lon = 149 }, Extent = 6000, Duration = 3 * 3600, Online = false, Weather = Preset(149) };

        // Act
        ScenarioData s = await Offline(req);

        // Assert
        Assert.AreEqual((0, 0.0), (Rec(s, "imagery").Sizes.Requests, Rec(s, "imagery").Sizes.TransferredBytes));
        Assert.AreEqual(0, s.DatasetSummary!.Totals.Requests);
        Assert.AreEqual(ArrayBytes(s) + ArrayBytes(s, withoutContext: true), s.DatasetSummary.Totals.MemoryBytes);
    }

    /// What:  a stored full forecast against a later stored answer with pressure levels only.
    /// Why:   offline the app would run on four variables and lose the cloud.
    /// ELI18: The complete stored forecast is used; the other one only adds the heights.
    [TestMethod]
    [TestCategory("Audit")]
    public async Task BuildScenario_Offline_PrefersTheStoredFullForecast()
    {
        // Arrange
        string[] keep = ["time", "temperature_2m", "relative_humidity_2m", "wind_speed_10m", "wind_direction_10m"];
        string Filtered(Func<string, bool> wanted)
        {
            JsonNode fc = JsonNode.Parse(ScenarioKit.FixtureText("openmeteo-forecast-katoomba.json"))!;
            JsonObject hourly = fc["hourly"]!.AsObject();
            foreach (string k in hourly.Select(p => p.Key).Where(k => !wanted(k)).ToList()) hourly.Remove(k);
            return fc.ToJsonString();
        }
        using JsonDocument full = JsonDocument.Parse(Filtered(k => !k.EndsWith("hPa", StringComparison.Ordinal)));
        using JsonDocument prof = JsonDocument.Parse(Filtered(k => keep.Contains(k) || k.EndsWith("hPa", StringComparison.Ordinal)));
        string uFull = OpenMeteo.ForecastUrl(Kat, new ForecastUrlOptions { Model = "ecmwf_ifs" });
        string uProf = OpenMeteo.LevelFallbackUrl(Kat, "ecmwf_ifs025", new LevelFallbackOptions());
        const double t = Now - 2 * 3.6e6;
        var req = new ScenarioRequest { Centre = Kat, Extent = 6000, DemoSiteId = "katoomba", Duration = 3 * 3600, Online = false, Now = Now, Weather = new WeatherMode.Now() };

        // Act
        ScenarioData s = await Offline(req, async kv =>
        {
            await kv.Put(WeatherSources.OmCacheKey(uFull), new CacheRecord<JsonElement> { T = t, Url = uFull, V = full.RootElement, N = 60_000 });
            await kv.Put(WeatherSources.OmCacheKey(uProf), new CacheRecord<JsonElement> { T = t + 5, Url = uProf, V = prof.RootElement, N = 40_000 });
        });

        // Assert
        DatasetRecord w = Rec(s, "weather"), u = Rec(s, "upper-air");
        Assert.AreEqual(DatasetOrigin.Cache, w.Origin);
        Assert.AreEqual("ECMWF IFS", Stat(w, "Model").Value);
        Assert.AreEqual((60_000.0, 60_000.0, 0.0), (w.Sizes.TransferredBytes, w.Sizes.CachedBytes, w.Sizes.NetworkBytes));
        Assert.IsTrue(s.Weather.Hours.Any(h => h.CloudCover != null));
        Assert.AreEqual(Fs.Solver.Core.UpperAirSource.Model, s.Weather.UpperAirSource);
        Assert.AreEqual((DatasetStatus.Used, DatasetOrigin.Cache), (u.Status, u.Origin));
        StringAssert.Matches(u.OriginDetail, new Regex("ecmwf_ifs025.*stored copy"));
        Assert.AreEqual((40_000.0, 40_000.0, 0.0, 1), (u.Sizes.TransferredBytes, u.Sizes.CachedBytes, u.Sizes.NetworkBytes, u.Sizes.Requests));
    }

    private static void UseHandler(FakeHandler handler) => Http.SetHttpConfig(c => c.Handler = handler);

    /// What:  the records when a live places query fails half way.
    /// Why:   requests that were made would vanish when the stored file stands in.
    /// ELI18: A question that failed is still counted.
    [TestMethod]
    [TestCategory("Audit")]
    public async Task BuildScenario_APlacesQueryThatDies_KeepsItsRequests()
    {
        // Arrange
        byte[][] tiles = [.. Directory.GetFiles(At("demo/katoomba/terrarium/13/7514")).Order(StringComparer.Ordinal).Select(File.ReadAllBytes)];
        ScenarioKit.Route[] routes = [.. ScenarioKit.KatoombaNowRoutes(), ScenarioKit.Of("openmeteo-archive-katoomba-365d.json", "archive-api.open-meteo.com/v1/archive", "daily=")];
        var nsw = new FakeNsw();
        var places = new HttpMessageInvoker(nsw.Handler);
        var dying = new FakeHandler(async (call, _, ct) =>
        {
            if (call.Url.Contains("elevation-tiles-prod/terrarium/14/"))
                return Reply.Response(tiles[int.Parse(Regex.Match(call.Url, "/([0-9]+)\\.png").Groups[1].Value, CultureInfo.InvariantCulture) % tiles.Length]);
            if (call.Url.Contains("SVTM_NSW_Extant_PCT") || call.Url.Contains("NPWS_Fire_History")) return Reply.Response([], 500);
            if (routes.FirstOrDefault(r => r.Match.All(call.Url.Contains)) is { } r) return Reply.Response(Encoding.UTF8.GetBytes(r.Body), r.Status);
            string body = call.Body ?? "";
            if (body.Contains("objectIds=") && !body.Contains("returnIdsOnly=true")) throw new HttpRequestException("Failed to fetch");
            return await places.SendAsync(new HttpRequestMessage(HttpMethod.Post, call.Url) { Content = new StringContent(body, Encoding.UTF8, "application/x-www-form-urlencoded") }, ct);
        });
        using var n = new ScenarioKit.Network();
        UseHandler(dying);

        // Act
        ScenarioData s = await Fs.Scenario.Build.BuildScenario(new ScenarioRequest { Centre = FakeNsw.Centre, Extent = 4500, Duration = 3 * 3600, Online = true, Now = Now, Weather = new WeatherMode.Now() });

        // Assert
        CollectionAssert.AreEqual(Array.Empty<string>(), Datasets.DatasetIssues(s.Datasets!));
        int ids = nsw.Calls.Count(c => c.Ids);
        Assert.IsGreaterThan(0, ids);
        DatasetRecord[] layers = [.. new[] { "roads", "fire-trails", "homes", "zones", "place-names" }.Select(id => Rec(s, id))];
        Assert.IsGreaterThanOrEqualTo(ids, layers.Sum(r => r.Sizes.Requests));
        foreach (DatasetRecord r in layers.Where(r => r.Origin != DatasetOrigin.Live))
            Assert.IsGreaterThanOrEqualTo(r.Sizes.NetworkUnmeasuredBytes ?? 0, r.Sizes.NetworkBytes);
        Assert.IsTrue(layers.Any(r => r.Origin == DatasetOrigin.Bundled), "the bundled file stands in");
    }

    private const string DailyLimit = "{\"reason\":\"Daily API request limit exceeded. Please try again tomorrow.\",\"error\":true}";

    /// What:  the answer to Open-Meteo's daily limit.
    /// Why:   the app would wait three minutes for a limit that lasts a day.
    /// ELI18: When the service says "come back tomorrow", the app does not wait.
    [TestMethod]
    [TestCategory("Audit")]
    public async Task ResolveWeather_TheDailyLimit_IsNotWaitedOut()
    {
        // Arrange
        using var n = new ScenarioKit.Network();
        UseHandler(FakeHandler.Of(call => call.Url.Contains("open-meteo.com") ? Reply.Response(Encoding.UTF8.GetBytes(DailyLimit), 429) : throw new HttpRequestException($"no route: {call.Url}")));
        var status = new List<string>();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        // Act
        ResolvedWeather w = await WeatherSources.ResolveWeather(new WeatherMode.Now(), new WeatherContext
        {
            Centre = Kat, Online = true, Now = Now, Duration = 3 * 3600, MedianElevation = 745, CentreElevation = 950, RateLimitBackoffMs = 60_000, OnStatus = status.Add,
        });

        // Assert
        Assert.IsLessThan(20_000, watch.ElapsedMilliseconds);
        Assert.IsEmpty(status.Where(m => m.Contains("rate limit", StringComparison.OrdinalIgnoreCase)));
        Assert.AreEqual(WeatherOrigin.Fallback, w.Origin);
    }

    /// What:  the rainfall history record when the archive refuses.
    /// Why:   the fallback would not say why.
    /// ELI18: The app tells the reason for its stand-in.
    [TestMethod]
    [TestCategory("Audit")]
    public async Task BuildScenario_ARefusingArchive_IsNamedAsTheReason()
    {
        // Arrange
        ScenarioKit.Route forecast = ScenarioKit.KatoombaNowRoutes()[0];
        using var n = new ScenarioKit.Network();
        UseHandler(FakeHandler.Of(call =>
            forecast.Match.All(call.Url.Contains) ? Reply.Response(Encoding.UTF8.GetBytes(forecast.Body), forecast.Status)
            : call.Url.Contains("archive-api.open-meteo.com") ? Reply.Response(Encoding.UTF8.GetBytes(DailyLimit), 429)
            : throw new HttpRequestException($"no route: {call.Url}")));

        // Act
        ScenarioData s = await Fs.Scenario.Build.BuildScenario(new ScenarioRequest { Centre = Kat, Extent = 6000, DemoSiteId = "katoomba", Duration = 3 * 3600, Online = true, Now = Now, Weather = new WeatherMode.Now() });

        // Assert
        DatasetRecord d = Rec(s, "drought-history");
        Assert.AreEqual(DatasetStatus.Fallback, d.Status);
        StringAssert.Matches(d.FallbackReason, new Regex(@"daily request limit was reached \(HTTP 429\)"));
        StringAssert.Contains(s.DatasetSummary!.Fallbacks.Single(f => f.Id == "drought-history").Reason, "HTTP 429");
        Assert.IsGreaterThanOrEqualTo(2, d.Sizes.Requests);
    }

    /// What:  the origin of data after a failed request answered from a stale copy.
    /// Why:   an old copy would be labelled live.
    /// ELI18: "Live" is only for a download that worked.
    [TestMethod]
    [TestCategory("Audit")]
    public void OriginOf_AStaleCopyAfterAFailure_IsAStoredCopy()
    {
        // Arrange
        var l = new DatasetLedger();
        LedgerInput Input(string path) => new() { Tag = "vegetation-svtm", Host = "mapprod3.environment.nsw.gov.au", Path = path };
        LedgerInput failed = Input("/q"), stale = Input("/q"), good = Input("/q2");
        (failed.Status, failed.Bytes) = (500, 30);
        (stale.Source, stale.Bytes, stale.CachedAt) = (LedgerSource.Stale, 5000, 1);
        (good.Status, good.Bytes) = (200, 5000);

        // Act
        l.Record(failed);
        l.Record(stale);
        DatasetOrigin before = DatasetRecords.OriginOf(LayerOrigin.Network, l, ["vegetation-svtm"]);
        l.Record(good);
        DatasetOrigin after = DatasetRecords.OriginOf(LayerOrigin.Network, l, ["vegetation-svtm"]);

        // Assert
        Assert.AreEqual(DatasetOrigin.Cache, before);
        Assert.AreEqual(DatasetOrigin.Live, after);
    }
}
