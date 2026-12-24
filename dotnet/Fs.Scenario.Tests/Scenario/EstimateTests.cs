// src/scenario/estimate.test.ts: planned data of a scenario (before any download): likely origins, estimated sizes, offline
// availability, no network.
using Fs.Solver.Core;
using Fs.Scenario.Data;
using Fs.Scenario.Tests.DataLoading;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
[DoNotParallelize]
public sealed class EstimateTests
{
    private static readonly LatLon Far = new() { Lat = -34.93, Lon = 149.87 };
    private static readonly double Now = ScenarioKit.KatoombaNow;

    [ClassInitialize]
    public static void Assets_(TestContext _) => Assets.SetNodePublicDir(Kit.Public + Path.DirectorySeparatorChar);

    private static ScenarioRequest Request(LatLon centre, bool online = true, string? site = null, double extent = 9000, WeatherMode? weather = null) => new()
    {
        Centre = centre,
        Extent = extent,
        DemoSiteId = site,
        Weather = weather ?? new WeatherMode.Now(),
        Duration = 3600,
        Online = online,
        Now = Now,
    };

    private static ScenarioRequest Katoomba() => Request(ScenarioKit.Katoomba, site: "katoomba");

    private static DatasetRecord One(DatasetRecord[] records, string id) => records.Single(r => r.Id == id);

    private static async Task<(DatasetRecord[] Plan, ScenarioKit.Network Net)> Plan(ScenarioRequest req, Func<IKV, Task>? prepare = null)
    {
        var net = new ScenarioKit.Network();
        if (prepare != null) await prepare(net.Kv);
        DatasetRecord[] plan = await Estimate.EstimateScenarioData(req, new EstimateOptions { Kv = net.Kv });
        return (plan, net);
    }

    /// What:  every record of a demo-site plan carries a plan and an estimate, with no network request.
    /// Why:   the Setup screen could download while it only plans.
    /// ELI18: Planning only reads what is on the device.
    [TestMethod]
    [TestCategory("Estimate")]
    public async Task EstimateScenarioData_AnyRequest_PlansWithoutANetworkRequest()
    {
        // Arrange
        ScenarioRequest req = Katoomba();

        // Act
        var (plan, net) = await Plan(req);

        // Assert
        using (net)
        {
            Assert.IsEmpty(net.Calls.ToArray());
            Assert.IsTrue(plan.All(r => r.Plan != null && r.Sizes.Estimate == true && r.Plan.LowBytes <= r.Plan.HighBytes));
        }
    }

    /// What:  the bundled files of a demo site are planned with their exact sizes.
    /// Why:   the plan would show invented sizes for files the app ships.
    /// ELI18: For files in the app, the planned size is the real size.
    [TestMethod]
    [DataRow("imagery", "imagery.jpg", "imagery.json")]
    [DataRow("canopy-height", "canopy.png", "canopy.json")]
    [DataRow("terrain", "dem5m.png", "dem5m.json")]
    [TestCategory("Estimate")]
    public async Task EstimateScenarioData_ADemoSite_PlansTheBundledFilesAtTheirExactSize(string id, string file, string json)
    {
        // Arrange
        BundleManifest manifest = (await BundleManifestExt.LoadBundleManifest(default))!;
        var files = manifest.Sites["katoomba"].Files;

        // Act
        var (plan, net) = await Plan(Katoomba());

        // Assert
        using (net)
        {
            DatasetRecord r = One(plan, id);
            Assert.AreEqual(DatasetOrigin.Bundled, r.Origin);
            Assert.AreEqual(files[file].Bytes + files[json].Bytes, r.Sizes.TransferredBytes);
            Assert.AreEqual(0, r.Sizes.NetworkBytes);
            Assert.IsTrue(r.Plan!.OfflineOk);
        }
    }

    /// What:  a demo site still downloads the weather, and the plan says it does not work offline.
    /// Why:   a user could leave with no weather and not know.
    /// ELI18: The weather must still be downloaded.
    [TestMethod]
    [TestCategory("Estimate")]
    public async Task EstimateScenarioData_ADemoSiteNow_PlansTheWeatherAsALiveDownload()
    {
        // Arrange
        ScenarioRequest req = Katoomba();

        // Act
        var (plan, net) = await Plan(req);

        // Assert
        using (net)
        {
            DatasetRecord w = One(plan, "weather");
            Assert.AreEqual((DatasetOrigin.Live, false), (w.Origin, w.Plan!.OfflineOk));
            Assert.IsGreaterThan(0, w.Plan.NetworkBytes);
            Assert.IsGreaterThan(0, One(plan, "upper-air").Sizes.TransferredBytes);
        }
    }

    /// What:  a place away from any demo site, online.
    /// Why:   the plan would claim data is on the device.
    /// ELI18: A new place is downloaded, and the photo is not available.
    [TestMethod]
    [TestCategory("Estimate")]
    public async Task EstimateScenarioData_ARemotePlaceOnline_PlansDownloads()
    {
        // Arrange
        ScenarioRequest req = Request(Far);

        // Act
        var (plan, net) = await Plan(req);

        // Assert
        using (net)
        {
            Assert.AreEqual(DatasetOrigin.Live, One(plan, "terrain").Origin);
            Assert.AreEqual(DatasetOrigin.Live, One(plan, "vegetation-svtm").Origin);
            Assert.AreEqual(DatasetOrigin.Live, One(plan, "roads").Origin);
            Assert.AreEqual(DatasetStatus.Unavailable, One(plan, "imagery").Status);
            // 9 km is over the limit of the remote canopy map.
            Assert.AreEqual(DatasetStatus.Fallback, One(plan, "canopy-height").Status);
            Assert.IsFalse(plan.Any(r => r.Id is "bundled-site" or "area-pack"));
            Assert.IsGreaterThan(1_000_000, Estimate.SummarisePlan(plan).NetworkMidBytes);
        }
    }

    /// What:  the same place offline with nothing stored.
    /// Why:   substitutes would be planned as real data.
    /// ELI18: With no internet the plan shows the made-up substitutes and asks for no bytes.
    [TestMethod]
    [TestCategory("Estimate")]
    public async Task EstimateScenarioData_ARemotePlaceOffline_PlansSubstitutesAndNoBytes()
    {
        // Arrange
        ScenarioRequest req = Request(Far, online: false);

        // Act
        var (plan, net) = await Plan(req);

        // Assert
        using (net)
        {
            Assert.AreEqual((DatasetOrigin.Synthetic, DatasetStatus.Fallback), (One(plan, "terrain").Origin, One(plan, "terrain").Status));
            Assert.AreEqual(DatasetStatus.Fallback, One(plan, "vegetation-svtm").Status);
            Assert.AreEqual(DatasetStatus.Unavailable, One(plan, "fire-history").Status);
            Assert.AreEqual(DatasetOrigin.Preset, One(plan, "weather").Origin);
            Assert.AreEqual(0, Estimate.SummarisePlan(plan).NetworkMidBytes);
        }
    }

    /// What:  stored tiles and a saved area pack are used by the plan.
    /// Why:   the plan would ask to download what the device already holds.
    /// ELI18: Saved data is counted as saved.
    [TestMethod]
    [TestCategory("Estimate")]
    public async Task EstimateScenarioData_WithAnAreaPack_PlansItsItems()
    {
        // Arrange
        ScenarioRequest req = Request(Far, online: false);
        async Task Save(IKV kv) => await Data.Cache.SaveAreaPack(new AreaPack
        {
            Id = "p1",
            Name = "Home",
            Centre = Far,
            Extent = 10_000,
            CreatedAt = Now,
            Items = new Dictionary<string, object> { ["dem10"] = new byte[1000], ["weather"] = new byte[200] },
        }, kv);

        // Act
        var (plan, net) = await Plan(req, Save);

        // Assert
        using (net)
        {
            Assert.AreEqual(DatasetOrigin.AreaPack, One(plan, "terrain").Origin);
            Assert.AreEqual(DatasetOrigin.AreaPack, One(plan, "weather").Origin);
            Assert.AreEqual("area pack 'Home'", One(plan, "terrain").OriginDetail);
            Assert.AreEqual(DatasetOrigin.AreaPack, One(plan, "area-pack").Origin);
        }
    }

    /// What:  typed, preset and replay weather need no download.
    /// Why:   the plan would ask for a network the run does not need.
    /// ELI18: Weather that is already here costs nothing.
    [TestMethod]
    [DataRow("preset", DatasetOrigin.Preset)]
    [DataRow("replay", DatasetOrigin.Bundled)]
    [TestCategory("Estimate")]
    public async Task EstimateScenarioData_PresetOrReplayWeather_NeedsNoNetwork(string kind, DatasetOrigin origin)
    {
        // Arrange
        WeatherMode mode = kind == "preset"
            ? new WeatherMode.Preset { PresetId = "hot-nw-sw-change", Start = Now }
            : new WeatherMode.Replay { ReplayId = "katoomba-2013-10-16" };

        // Act
        var (plan, net) = await Plan(Request(ScenarioKit.Katoomba, false, "katoomba", 9000, mode));

        // Assert
        using (net)
        {
            Assert.AreEqual(origin, One(plan, "weather").Origin);
            Assert.AreEqual(0, One(plan, "weather").Sizes.NetworkBytes);
            Assert.IsTrue(Estimate.SummarisePlan(plan).OfflineOk);
        }
    }

    /// What:  the terrain tiles of a new place are counted exactly and the per-km² basis names the bundled areas.
    /// Why:   the planned download would be a made-up figure.
    /// ELI18: The app counts the map pieces it must get, and says how it knows the sizes.
    [TestMethod]
    [TestCategory("Estimate")]
    public async Task PlanScenarioData_ARemotePlaceOnline_CountsTheTilesAndCitesTheBundledSites()
    {
        // Arrange
        var bilpin = new LatLon { Lat = -33.498, Lon = 150.522 };
        BundleManifest manifest = (await BundleManifestExt.LoadBundleManifest(default))!;
        int tiles = TerrainTiles.ElevationTilesFor(new ElevationRequest { Centre = bilpin, Extent = 6000, CellSize = 10 }).Count;

        // Act
        DatasetRecord[] plan = Estimate.PlanScenarioData(Request(bilpin, extent: 6000), new PlanFacts { Manifest = manifest, Packs = [], CachedKeys = new HashSet<string>(), StoredWeather = false });

        // Assert
        DatasetRecord terrain = One(plan, "terrain");
        Assert.AreEqual(tiles, terrain.Sizes.Requests);
        Assert.AreEqual(tiles * Typical.TerrariumTile.Mid, terrain.Plan!.NetworkBytes);
        StringAssert.Contains(terrain.Plan.Basis, $"{tiles} zoom-14 tiles");
        Assert.HasCount(DemoSites.All.Count, manifest.Sites);
        StringAssert.Contains(One(plan, "vegetation-svtm").Plan!.Basis, $"median of the {DemoSites.All.Count} bundled demo areas");
        StringAssert.Matches(One(plan, "vegetation-svtm").Plan!.Basis, new System.Text.RegularExpressions.Regex(@"fetched 2026-\d\d-\d\d to 2026-\d\d-\d\d"));
        PlanSummary sum = Estimate.SummarisePlan(plan);
        CollectionAssert.Contains(sum.NotOffline, "Ground height");
        Assert.IsTrue(sum.NetworkLowBytes < sum.NetworkMidBytes && sum.NetworkMidBytes < sum.NetworkHighBytes);
    }

    /// What:  the plan of the bundled Katoomba request against what its build really reads.
    /// Why:   the planned sizes could drift from the builder.
    /// ELI18: What the app planned to read must be what it reads.
    [TestMethod]
    [TestCategory("Estimate")]
    public async Task EstimateScenarioData_TheBundledKatoombaBuild_ReadsThePlannedBytes()
    {
        // Arrange
        var start = new WeatherMode.Preset { PresetId = "hot-nw-sw-change", Start = Presets.WeatherPresets["hot-nw-sw-change"].CanonicalStart(ScenarioKit.Katoomba.Lon, 2026) };
        ScenarioRequest req = Request(ScenarioKit.Katoomba, false, "katoomba", 9000, start);
        req.Duration = 4 * 3600;
        using var net = new ScenarioKit.Network();
        DatasetRecord[] plan = await Estimate.EstimateScenarioData(req, new EstimateOptions { Kv = net.Kv });

        // Act
        ScenarioData s = await Fs.Scenario.Build.BuildScenario(req);

        // Assert
        foreach (string id in (string[])["terrain", "vegetation-svtm", "fire-history", "canopy-height"])
            Assert.AreEqual(One(plan, id).Plan!.HighBytes, One(s.Datasets!, id).Sizes.TransferredBytes, id);
        foreach (string id in (string[])["roads", "fire-trails", "homes", "zones", "place-names"])
        {
            Assert.AreEqual(One(plan, id).Plan!.HighBytes, One(s.Datasets!, id).Sizes.TransferredBytes, 1, id);
            string who = id == "zones" ? "Planning" : "Spatial Services";
            StringAssert.Contains(One(plan, id).Provider.Name, who);
            StringAssert.Contains(One(s.Datasets!, id).Provider.Name, who);
        }
    }

    /// What:  the sizes of a recorded live build of a new place against the planned ranges.
    /// Why:   the planned ranges could be far from what a real download costs.
    /// ELI18: A real download must fall near the plan, within a factor of two.
    [TestMethod]
    [TestCategory("Estimate")]
    public async Task PlanScenarioData_TheRecordedLiveBuild_FallsInsideThePlannedRanges()
    {
        // Arrange
        var bilpin = new LatLon { Lat = -33.498, Lon = 150.522 };
        using var live = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(Kit.RepoRoot, "tests", "fixtures", "datasets", "live-nondemo.json")));
        BundleManifest manifest = (await BundleManifestExt.LoadBundleManifest(default))!;
        ScenarioRequest req = Request(bilpin, extent: 6000);
        req.Duration = 4 * 3600;

        // Act
        DatasetRecord[] plan = Estimate.PlanScenarioData(req, new PlanFacts { Manifest = manifest, Packs = [], CachedKeys = new HashSet<string>(), StoredWeather = false });

        // Assert
        int checkedSets = 0;
        foreach (var r in live.RootElement.GetProperty("datasets").EnumerateArray())
        {
            var sizes = r.GetProperty("sizes");
            double got = sizes.TryGetProperty("networkDecodedBytes", out var decoded) ? decoded.GetDouble() : sizes.GetProperty("networkBytes").GetDouble();
            if (r.GetProperty("origin").GetString() != "live" || got < 20_000) continue;
            string id = r.GetProperty("id").GetString()!;
            DatasetPlan p = One(plan, id).Plan!;
            Assert.IsTrue(got >= p.LowBytes / 2 && got <= p.HighBytes * 2, $"{id}: {got} outside {p.LowBytes} to {p.HighBytes}");
            checkedSets++;
        }
        Assert.IsGreaterThanOrEqualTo(6, checkedSets);
    }
}
