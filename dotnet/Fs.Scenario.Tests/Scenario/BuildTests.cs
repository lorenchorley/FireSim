// src/scenario/build.test.ts: the build pipeline (spec §11.6, §0.2 grid identity, §15 V19): Katoomba offline, the replays, a place
// outside the demo sites, area packs, the online path on the fake network, request resolution, progress and cancellation.
// Not carried: the Building screen's step list (the screens are not part of this project).
using System.Text.Json;
using System.Text.Json.Nodes;
using Fs.Scenario.Data;
using Fs.Scenario.Tests.DataLoading;
using Fs.Solver.Core;
using Fs.Solver.Fire;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
[DoNotParallelize]
public sealed class BuildTests
{
    private const double H = 3.6e6;
    private const double Now = ScenarioKit.KatoombaNow;

    private static LatLon Kat => ScenarioKit.Katoomba;
    private static LatLon Bush => new() { Lat = -35.6, Lon = 149.3 };
    private static LatLon PackCentre => new() { Lat = -35.2, Lon = 148.8 };

    [ClassInitialize]
    public static void PublicFolder(TestContext _) => Assets.SetNodePublicDir(Kit.Public + Path.DirectorySeparatorChar);

    private static ScenarioKit.Network Offline() => new();

    private static ScenarioKit.Network Online() => new(ScenarioKit.KatoombaNowRoutes());

    private static double PresetStart(string id) => Presets.WeatherPresets[id].CanonicalStart(Kat.Lon, 2026);

    private static ScenarioRequest Req(LatLon? centre = null, double extent = 9000, WeatherMode? weather = null, double duration = 4 * 3600,
        bool online = false, string? site = null, double? now = null, BeltKitInput[]? beltKit = null, SimOptionsPatch? options = null) => new()
    {
        Centre = centre ?? Kat, Extent = extent, Weather = weather ?? new WeatherMode.Now(), Duration = duration, Online = online,
        DemoSiteId = site, Now = now, BeltKit = beltKit, Options = options,
    };

    private static Task<ScenarioData> Built(ScenarioRequest req, Action<BuildProgress>? progress = null, CancellationToken signal = default) =>
        Fs.Scenario.Build.BuildScenario(req, progress, signal);

    private static WeatherMode.Preset Preset(string id, double? start = null) => new() { PresetId = id, Start = start ?? PresetStart(id) };

    private static void Check(ScenarioData s)
    {
        GridSpec g = s.Terrain.Grid;
        int n = g.Nx * g.Ny;
        Assert.AreSame(g, s.Fuel.Grid);
        Assert.AreEqual(s.Options.FireCellSize, g.CellSize);
        Assert.AreEqual(s.Extent, g.Nx * g.CellSize);
        foreach (Array f in new Array[] { s.Terrain.Elevation, s.Terrain.SlopeDeg, s.Terrain.SlopeP90Deg!, s.Terrain.CliffFraction!, s.Fuel.SurfaceLoad, s.Fuel.Type })
            Assert.AreEqual(n, f.Length);
        TerrainHiRes hi = s.TerrainHiRes!;
        Assert.AreEqual(10, hi.Grid.CellSize);
        Assert.AreEqual(g.Nx * (g.CellSize / 10), hi.Grid.Nx);
        Assert.AreEqual(hi.Grid.Nx * hi.Grid.Ny, hi.Elevation.Length);
        Assert.AreEqual(n + 1, s.FuelHistory!.RecStart.Length);
        Assert.IsGreaterThanOrEqualTo(2, s.Weather.Hours.Length);
        Assert.IsLessThanOrEqualTo(s.StartTime, s.Weather.Hours[0].Time);
        Assert.IsGreaterThanOrEqualTo(s.StartTime + s.Duration * 1000, s.Weather.Hours[^1].Time);
        Assert.IsTrue(double.IsFinite(s.Weather.Kbdi!.Value));
        Assert.IsTrue(s.Weather.DroughtFactor is >= 0 and <= 10);
        for (int k = 0; k < n; k += 97)
        {
            Assert.IsTrue(float.IsFinite(s.Terrain.Elevation[k]));
            Assert.IsTrue(s.Terrain.CliffFraction![k] is >= 0 and <= 1);
        }
    }

    /// What:  the extent asked, too large, too small and off the grid.
    /// Why:   a build would fail or leave a partial cell at the edge.
    /// ELI18: The area is kept between 3 and 12 kilometres and fits whole cells.
    [TestMethod]
    [TestCategory("Build")]
    public void ResolveRequest_AnyExtent_IsClampedAndSnapped()
    {
        // Arrange
        ScenarioRequest odd = Req(extent: 7550, online: true);

        // Act
        ResolvedRequest r = Fs.Scenario.Build.ResolveRequest(odd);

        // Assert
        Assert.AreEqual(12000, Fs.Scenario.Build.ResolveRequest(Req(extent: 20000, online: true)).Extent);
        Assert.AreEqual(3000, Fs.Scenario.Build.ResolveRequest(Req(extent: 1000, online: true)).Extent);
        Assert.AreEqual(30, r.FireCellSize);
        Assert.AreEqual(0, r.Extent % 30);
    }

    /// What:  when the 20 m cell is given.
    /// Why:   a large area with 20 m cells would be too slow.
    /// ELI18: Fine cells are used only for small areas.
    [TestMethod]
    [TestCategory("Build")]
    public void ResolveRequest_HighDetail_Gives20mOnlyUpTo6km()
    {
        // Arrange
        var fine = new SimOptionsPatch { FireCellSize = 20 };

        // Act
        ResolvedRequest big = Fs.Scenario.Build.ResolveRequest(Req(online: true, options: fine));

        // Assert
        Assert.AreEqual(20, Fs.Scenario.Build.ResolveRequest(Req(extent: 6000, online: true, options: fine)).FireCellSize);
        Assert.AreEqual(20, Fs.Scenario.Build.ResolveRequest(Req(extent: 6000, online: true, options: new SimOptionsPatch { Tier = TierRequest.High })).FireCellSize);
        Assert.AreEqual(30, big.FireCellSize);
        Assert.Contains(Messages.CellCoarsened(30), big.Warnings);
        Assert.AreEqual(30, Fs.Scenario.Build.ResolveRequest(Req(online: true, options: new SimOptionsPatch { FireCellSize = 40 })).FireCellSize);
    }

    /// What:  a replay and a demo site run offline.
    /// Why:   a replay would be built somewhere else or beyond its bundled data.
    /// ELI18: A recorded fire day runs at its own place, within the carried map.
    [TestMethod]
    [TestCategory("Build")]
    public void ResolveRequest_AReplayOrADemoSite_RunsAtItsPlaceWithinTheBundle()
    {
        // Arrange
        ScenarioRequest replay = Req(new LatLon { Lat = 0, Lon = 0 }, 12000, new WeatherMode.Replay { ReplayId = "gospers-2019-12-19" }, online: true);

        // Act
        ResolvedRequest r = Fs.Scenario.Build.ResolveRequest(replay);
        Action unknown = () => Fs.Scenario.Build.ResolveRequest(Req(weather: new WeatherMode.Replay { ReplayId = "x" }, online: true));

        // Assert
        Assert.AreEqual(("gospers", -32.98, 150.6, 9000.0, "Gospers Mountain, Dec 2019"), (r.DemoSiteId, r.Centre.Lat, r.Centre.Lon, r.Extent, r.Name));
        Assert.AreEqual(9000, Fs.Scenario.Build.ResolveRequest(Req(extent: 12000, site: "katoomba")).Extent);
        Assert.AreEqual(12000, Fs.Scenario.Build.ResolveRequest(Req(extent: 12000, site: "katoomba", online: true)).Extent);
        Exception? e = null;
        try { unknown(); }
        catch (Exception x) { e = x; }
        Assert.IsNotNull(e);
    }

    /// What:  the solver options of each quality tier.
    /// Why:   a tier would run with another atmosphere grid.
    /// ELI18: Each quality level has its own cell size for the air.
    [TestMethod]
    [TestCategory("Build")]
    public void ResolveOptions_ByTier_PicksTheAtmosphereCellAndKeepsUserValues()
    {
        // Arrange
        ScenarioRequest plain = Req(online: true);

        // Act
        SimOptions o = Fs.Scenario.Build.ResolveOptions(plain, 9000, 30);
        SimOptions high = Fs.Scenario.Build.ResolveOptions(Req(online: true, options: new SimOptionsPatch { Tier = TierRequest.High }), 6000, 20);
        SimOptions fast = Fs.Scenario.Build.ResolveOptions(Req(online: true, options: new SimOptionsPatch { Tier = TierRequest.Fast, MaxEmbers = 999 }), 12000, 30);

        // Assert
        Assert.AreEqual((30.0, 200.0, 20, 30.0, (TierRequest?)TierRequest.Auto, 4000), (o.FireCellSize, o.AtmosCellSize, o.AtmosLevels, o.AtmosDz1!.Value, o.Tier, o.MaxEmbers));
        Assert.AreEqual((100.0, 24, 25.0), (high.AtmosCellSize, high.AtmosLevels, high.AtmosDz1!.Value));
        Assert.AreEqual((267.0, 999), (fast.AtmosCellSize, fast.MaxEmbers));
    }

    private static Task<(ScenarioData S, List<BuildProgress> Progress, int Calls)>? _katoomba;

    private static Task<(ScenarioData S, List<BuildProgress> Progress, int Calls)> Katoomba() => _katoomba ??= BuildKatoomba();

    private static async Task<(ScenarioData, List<BuildProgress>, int)> BuildKatoomba()
    {
        using ScenarioKit.Network n = Offline();
        List<BuildProgress> progress = [];
        ScenarioData s = await Built(Req(weather: Preset("hot-nw-sw-change"), site: "katoomba"), progress.Add);
        return (s, progress, n.Calls.Count());
    }

    /// What:  the Katoomba demo built with no signal.
    /// Why:   the demo would need the network or give a broken scenario.
    /// ELI18: The demo builds with everything it needs and asks nothing.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_KatoombaOffline_IsSoundWithNoRequest()
    {
        // Arrange
        // Act
        var (s, _, calls) = await Katoomba();

        // Assert
        Assert.AreEqual(0, calls);
        Check(s);
    }

    /// What:  the order and size of the progress steps.
    /// Why:   the progress bar would jump back or stop before the end.
    /// ELI18: The steps come in one order and count up to the end.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_Progress_FollowsTheStepsToOne()
    {
        // Arrange
        // Act
        var (_, progress, _) = await Katoomba();

        // Assert
        CollectionAssert.AreEqual(
            new[] { BuildStep.Terrain, BuildStep.Canopy, BuildStep.Vegetation, BuildStep.FireHistory, BuildStep.Weather, BuildStep.Drought, BuildStep.Fuel, BuildStep.Places, BuildStep.Done },
            progress.Select(p => p.Step).Distinct().ToArray());
        for (int i = 1; i < progress.Count; i++) Assert.IsGreaterThanOrEqualTo(progress[i - 1].Fraction, progress[i].Fraction);
        Assert.AreEqual(1, progress[^1].Fraction);
    }

    /// What:  the terrain of the Katoomba demo.
    /// Why:   the cliffs would vanish or the fire grid would not match the fine one.
    /// ELI18: The ground is the measured ground, with its cliffs.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_Katoomba_HasTheLidarTerrainWithItsCliffs()
    {
        // Arrange
        // Act
        var (s, _, _) = await Katoomba();

        // Assert
        StringAssert.Contains(s.Terrain.Source, "NSW_5M_Elevation");
        StringAssert.Contains(s.Terrain.Source, "3×3");
        Assert.AreEqual((300, 900), (s.Terrain.Grid.Nx, s.TerrainHiRes!.Grid.Nx));
        double m = 0;
        for (int bj = 0; bj < 3; bj++)
            for (int bi = 0; bi < 3; bi++) m += s.TerrainHiRes.Elevation[(450 + bj) * 900 + 450 + bi];
        Assert.AreEqual(m / 9, s.Terrain.Elevation[150 * 300 + 150], 5e-4);
        const int n = 300 * 300;
        Assert.IsGreaterThan(200, Enumerable.Range(0, n).Count(i => s.Terrain.CliffFraction![i] > 0));
        Assert.IsGreaterThan(0.9, Enumerable.Range(0, n).Count(i => s.Terrain.SlopeP90Deg![i] >= s.Terrain.SlopeDeg[i] - 1) / (double)n);
        Assert.IsGreaterThan(600, s.Terrain.MaxElevation - s.Terrain.MinElevation);
    }

    /// <summary>The cells that stop the fire in the spread model. An opened cell keeps its slope, so the slope does not tell.</summary>
    private static int WallCells(ScenarioData s) =>
        Fs.Solver.Terrain.TerrainFeaturesExt.ComputeTerrainFeatures(s.Terrain, Fs.Solver.Terrain.Analysis.TerrainDerived(s.Terrain)).Cliff.Count(c => c != 0);

    /// What:  the walls of the Katoomba demo built with cliffs under trees opened, against the same demo without it.
    /// Why:   the option would be read by nobody, or it would open every cliff.
    /// ELI18: With the option, some cliffs do not stop the fire. The other cliffs stay.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_OpenWoodedWalls_OpensSomeWallsAndKeepsTheOthers()
    {
        // Arrange
        var (closed, _, _) = await Katoomba();
        ScenarioRequest req = Req(weather: Preset("hot-nw-sw-change"), site: "katoomba");
        req.OpenWoodedWalls = true;
        using ScenarioKit.Network n = Offline();

        // Act
        ScenarioData opened = await Built(req);

        // Assert
        Assert.IsInRange(WallCells(closed) / 2, WallCells(closed) - 100, WallCells(opened));
    }

    /// What:  the fuel of the Katoomba demo.
    /// Why:   the forest or the burnt ground would be lost.
    /// ELI18: The bush comes from the vegetation map and the fire history.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_Katoomba_HasRealVegetationAndHistory()
    {
        // Arrange
        // Act
        var (s, _, _) = await Katoomba();

        // Assert
        string src = string.Join(" | ", s.Fuel.Sources);
        StringAssert.Contains(src, "SVTM");
        StringAssert.Contains(src, "NPWS");
        StringAssert.Contains(src, "anopy");
        Assert.IsGreaterThan(1000, s.Fuel.TimeSinceFire.Count(v => v < 10));
        Assert.IsGreaterThan(0.3, s.Fuel.Type.Count(t => t == 4) / (double)s.Fuel.Type.Length);
    }

    /// What:  the preset weather of the Katoomba demo.
    /// Why:   the preset would stand at another height or lose its drought.
    /// ELI18: The made weather is placed at the middle height of the area.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_Katoomba_HasThePresetAtTheMedianHeight()
    {
        // Arrange
        // Act
        var (s, _, _) = await Katoomba();

        // Assert
        Assert.AreEqual(WeatherSourceKind.Preset, s.Weather.Kind);
        Assert.AreEqual(HiResTerrain.MedianOf(s.Terrain.Elevation), s.Weather.SourceElevation!.Value, 5e-7);
        Assert.AreEqual((UpperAirSource?)UpperAirSource.Preset, s.Weather.UpperAirSource);
        Assert.AreEqual((9.0, 120.0, 1400.0), (s.Weather.DroughtFactor!.Value, s.Weather.Kbdi!.Value, s.Weather.AnnualRainfall!.Value));
        Assert.AreEqual(11, Physics.LmstHour(s.StartTime, Kat.Lon), 5e-4);
        Assert.AreEqual((30.0, (TierRequest?)TierRequest.Auto), (s.Options.FireCellSize, s.Options.Tier));
        StringAssert.Contains(s.Name, "Katoomba");
    }

    /// What:  the Katoomba 2013 replay offline.
    /// Why:   the replay would start at another hour or with another drought.
    /// ELI18: The recorded day starts at ten in the morning with its dryness.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_TheKatoombaReplay_HasItsEra5Day()
    {
        // Arrange
        using ScenarioKit.Network _ = Offline();

        // Act
        ScenarioData s = await Built(Req(weather: new WeatherMode.Replay { ReplayId = "katoomba-2013-10-16" }, duration: 6 * 3600));

        // Assert
        Check(s);
        Assert.AreEqual(WeatherSourceKind.Historical, s.Weather.Kind);
        StringAssert.Contains(s.Weather.Source, "ERA5");
        Assert.AreEqual(10, Physics.LmstHour(s.StartTime, s.Weather.Location.Lon), 0.05);
        Assert.AreEqual(74.9, s.Weather.Kbdi!.Value, 3);
        Assert.HasCount(365, s.Weather.Daily!);
        Assert.Contains(Messages.SyntheticUpperAir, s.Weather.Warnings!);
    }

    /// What:  the Gospers replay with the fire that was burning (V19).
    /// Why:   the fire's own burnt ground would take the fuel away from it.
    /// ELI18: A fire that was still burning does not count as old burnt ground.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_TheGospersReplay_KeepsTheFuelInsideTheActiveFire()
    {
        // Arrange
        using ScenarioKit.Network _ = Offline();
        List<string[]> warnings = [];

        // Act
        ScenarioData s = await Built(Req(weather: new WeatherMode.Replay { ReplayId = "gospers-2019-12-19" }), p => warnings.Add(p.Warnings));

        // Assert
        Check(s);
        Assert.AreEqual(125, s.Weather.Kbdi!.Value, 3);
        Assert.AreEqual(10, s.Weather.DroughtFactor!.Value, 0.05);
        string all = string.Join(" | ", warnings[^1]);
        StringAssert.Contains(all, Messages.SyntheticUpperAir);
        StringAssert.Contains(all, "Gospers Mountain");
        FireHistoryRecord gm = s.ActiveFires!.First(r => r.Name == "Gospers Mountain");
        var proj = new LocalProjection(s.Origin);
        var ring = gm.Rings[0].Select(p => proj.ToLocal(new LatLon { Lat = p.Y, Lon = p.X })).ToArray();
        bool Inside(double x, double y)
        {
            bool c = false;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                var (xi, yi) = ring[i];
                var (xj, yj) = ring[j];
                if (yi > y != yj > y && x < (xj - xi) * (y - yi) / (yj - yi) + xi) c = !c;
            }
            return c;
        }
        GridSpec g = s.Terrain.Grid;
        List<float> inside = [];
        for (int j = 0; j < g.Ny; j += 7)
            for (int i = 0; i < g.Nx; i += 7)
                if (Inside(g.X0 + i * g.CellSize, g.Y0 + j * g.CellSize)) inside.Add(s.Fuel.TimeSinceFire[j * g.Nx + i]);
        Assert.IsGreaterThan(10, inside.Count);
        Assert.IsTrue(inside.All(v => float.IsNaN(v) || v > 0.2));
    }

    /// What:  the fires burning at each replay date (§11.4).
    /// Why:   a replay would treat a burning fire as old burnt ground.
    /// ELI18: Each old fire day knows which fire was burning.
    [TestMethod]
    [DataRow("grose-2019-12-19", "Gospers Mountain")]
    [DataRow("gospers-2019-12-19", "Gospers Mountain")]
    [DataRow("kanangra-2019-12-17", "Green Wattle Creek")]
    [DataRow("budawangs-2019-12-30", "Currowan")]
    [DataRow("thredbo-2020-01-02", "Pilot Lookout")]
    [DataRow("warrumbungles-2013-01-12", "Wambelong")]
    [TestCategory("Build")]
    public async Task BuildScenario_AReplay_HasItsActiveFireAndDrought(string id, string fire)
    {
        // Arrange
        using ScenarioKit.Network _ = Offline();

        // Act
        ScenarioData s = await Built(Req(weather: new WeatherMode.Replay { ReplayId = id }));

        // Assert
        Assert.IsTrue(s.ActiveFires!.Any(f => (f.Name ?? "").Contains(fire)));
        Assert.AreEqual((UpperAirSource?)UpperAirSource.Synthetic, s.Weather.UpperAirSource);
        Assert.Contains(Messages.SyntheticUpperAir, s.Weather.Warnings!);
        Assert.HasCount(365, s.Weather.Daily!);
        Assert.HasCount(20, s.Weather.RainLast20!);
        Assert.AreEqual(10, Physics.LmstHour(s.StartTime, s.Weather.Location.Lon), 0.05);
    }

    /// What:  a place outside the demo sites with no signal.
    /// Why:   the build would fail instead of using substitutes and saying so.
    /// ELI18: Far from any data the app makes stand-ins and warns for each one.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_OfflineOutsideTheDemoSites_UsesSubstitutesWithWarnings()
    {
        // Arrange
        using ScenarioKit.Network _ = Offline();
        List<BuildProgress> progress = [];

        // Act
        ScenarioData s = await Built(Req(Bush, 6000, duration: 3 * 3600, now: Now), progress.Add);

        // Assert
        Check(s);
        string[] w = progress[^1].Warnings;
        foreach (string m in new[] { Messages.SyntheticTerrain, Messages.VegetationInferred, Messages.FireHistoryUnavailable, Messages.CanopyUnavailable }) Assert.Contains(m, w);
        Assert.IsTrue(w.Any(x => x.Contains("choose a preset, manual entry or a replay")));
        StringAssert.Contains(s.Terrain.Source, "Synthetic");
        Assert.AreEqual((WeatherSourceKind.Preset, Now, 6000.0), (s.Weather.Kind, s.StartTime, s.Extent));
        Assert.IsGreaterThan(0.9, s.Fuel.Flags!.Count(f => (f & (int)FuelFlag.InferredVegetation) != 0) / (double)s.Fuel.Flags!.Length);
        Assert.IsTrue(s.Fuel.TimeSinceFire.All(float.IsNaN));
    }

    /// What:  readings typed for a manual run away from the demo sites.
    /// Why:   the run would ignore the readings or have no drought index.
    /// ELI18: The typed weather drives the run.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_WithManualWeather_UsesTheReadings()
    {
        // Arrange
        using ScenarioKit.Network _ = Offline();
        var series = new WeatherSeries
        {
            Kind = WeatherSourceKind.BeltKit, Source = "Belt weather kit reading", Location = Bush, Timezone = "Australia/Sydney", DroughtFactor = 8,
            Hours = [.. new[] { 0, 1 }.Select(i => new WeatherHour { Time = Now + i * H, Temperature = 31, RelativeHumidity = 18, WindSpeed10 = 7, WindDir10 = 300 })],
        };

        // Act
        ScenarioData s = await Built(Req(Bush, 3000, new WeatherMode.Manual { Series = series, Start = Now }, 2 * 3600));

        // Assert
        Check(s);
        Assert.AreEqual((WeatherSourceKind.BeltKit, Now, 8.0), (s.Weather.Kind, s.StartTime, s.Weather.DroughtFactor!.Value));
        Assert.IsGreaterThan(40, s.Weather.Kbdi!.Value);
        Assert.IsGreaterThan(0, s.Weather.SourceElevation!.Value);
    }

    private static Task<AreaPackMeta> SavePack(IKV kv, string id, string name, double extent, double createdAt, Dictionary<string, object> items) =>
        Data.Cache.SaveAreaPack(new AreaPack { Id = id, Name = name, Centre = PackCentre, Extent = extent, CreatedAt = createdAt, Items = items }, kv);

    private static JsonElement Json(string text)
    {
        using JsonDocument doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    /// What:  a build from a stored area pack with no signal.
    /// Why:   the pack made for the field would not be used.
    /// ELI18: A saved area gives the ground and the weather without a signal.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_FromAnAreaPackOffline_UsesItsTerrainAndWeather()
    {
        // Arrange
        using ScenarioKit.Network n = Offline();
        GridSpec g10 = Grid.MakeGridSpec(PackCentre, 7000, 10);
        JsonNode fc = JsonNode.Parse(ScenarioKit.FixtureText("openmeteo-forecast-katoomba.json"))!;
        fc["latitude"] = PackCentre.Lat;
        fc["longitude"] = PackCentre.Lon;
        await SavePack(n.Kv, "test-pack", "Test pack", 7000, Now - H, new()
        {
            ["dem10"] = new HiResDem { Grid = g10, Elevation = SyntheticTerrain.SyntheticElevation(g10, SyntheticTerrainKind.Ridges, 3), Source = "Test DEM" },
            ["weather"] = Json(fc.ToJsonString()),
            ["daily"] = new PackDaily { Daily = [.. OpenMeteo.ParseOpenMeteoDaily(ScenarioKit.Fixture("openmeteo-archive-katoomba-365d.json"))], AnnualRainfall = 900, FetchedAt = Now },
        });
        List<BuildProgress> progress = [];

        // Act
        ScenarioData s = await Built(Req(PackCentre, 6000, now: Now), progress.Add);

        // Assert
        Check(s);
        StringAssert.Contains(s.Terrain.Source, "area pack 'Test pack'");
        Assert.AreEqual((WeatherSourceKind.Forecast, (UpperAirSource?)UpperAirSource.Model, 900.0), (s.Weather.Kind, s.Weather.UpperAirSource, s.Weather.AnnualRainfall!.Value));
        Assert.IsGreaterThan(300, s.Weather.Daily!.Length);
        string[] w = progress[^1].Warnings;
        Assert.IsTrue(w.Any(x => x.StartsWith("Offline: using weather stored", StringComparison.Ordinal)));
        Assert.DoesNotContain(Messages.SyntheticTerrain, w);
    }

    /// What:  a download of an area and a later build from it alone.
    /// Why:   a pack would miss a layer and the field crew would find out too late.
    /// ELI18: Saving an area keeps all the parts a build needs.
    [TestMethod]
    [TestCategory("Build")]
    public async Task DownloadAreaPack_ThenOffline_BuildsFromThePackAlone()
    {
        // Arrange
        IKV kv;
        AreaPackResult r;
        using (ScenarioKit.Network n = Online())
        {
            kv = n.Kv;
            r = await AreaPacks.DownloadAreaPack(new AreaPackRequest { Name = "Katoomba field pack", Centre = Kat, Extent = 3000, DemoSiteId = "katoomba", Now = Now, Kv = kv });
        }
        HiResDem dem = (await Data.Cache.LoadAreaPackItem<HiResDem>("katoomba-field-pack", "dem10", kv))!;
        PackDaily daily = (await Data.Cache.LoadAreaPackItem<PackDaily>("katoomba-field-pack", "daily", kv))!;
        await Data.Cache.ClearCache("openmeteo/", kv);
        using ScenarioKit.Network off = Offline();
        Data.Cache.SetDefaultCache(kv);

        // Act
        ScenarioData s = await Built(Req(extent: 3000, site: "katoomba", duration: 3 * 3600, now: Now + H));

        // Assert
        foreach (string item in new[] { "dem10", "canopy", "vegetation", "fireHistory", "weather", "daily" }) Assert.Contains(item, r.Meta.ItemNames);
        CollectionAssert.AreEqual(new[] { "katoomba-field-pack" }, (await Data.Cache.ListAreaPacks(kv)).Select(p => p.Id).ToArray());
        Assert.AreEqual(300, dem.Grid.Nx);
        StringAssert.Contains(dem.Source, "NSW_5M_Elevation");
        Assert.HasCount(365, daily.Daily!);
        Assert.AreEqual(WeatherSourceKind.Forecast, s.Weather.Kind);
        Assert.AreEqual(64.6, s.Weather.Kbdi!.Value, 3);
        Assert.IsEmpty(off.Calls);
    }

    /// What:  the live build of Katoomba now.
    /// Why:   the live weather or the fine grid would be lost.
    /// ELI18: With a signal the build uses the current weather.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_KatoombaNowOnline_UsesTheForecastAndTheGapFill()
    {
        // Arrange
        using ScenarioKit.Network n = Online();

        // Act
        ScenarioData s = await Built(Req(extent: 6000, online: true, site: "katoomba", now: Now, options: new SimOptionsPatch { FireCellSize = 20 }));

        // Assert
        Check(s);
        Assert.AreEqual((20.0, 300), (s.Options.FireCellSize, s.Terrain.Grid.Nx));
        StringAssert.Contains(s.Terrain.Source, "2×2");
        Assert.AreEqual(((UpperAirSource?)UpperAirSource.Model, 715.0), (s.Weather.UpperAirSource, s.Weather.SourceElevation!.Value));
        Assert.AreEqual(64.6, s.Weather.Kbdi!.Value, 3);
        Assert.AreEqual(8.47, s.Weather.DroughtFactor!.Value, 0.3);
        Assert.IsTrue(n.Calls.All(u => u.Contains("open-meteo.com")));
    }

    private static BeltKitInput Reading(double dry, double wet, double windKmh = 20, double windDir = 280) =>
        new() { DryBulb = dry, WetBulb = wet, WindKmh = windKmh, WindDir = windDir, Time = Now };

    private static Task<ScenarioData> WithReadings(params BeltKitInput[] readings) =>
        Built(Req(extent: 3000, online: true, site: "katoomba", duration: 2 * 3600, now: Now, beltKit: readings));

    /// What:  a belt-kit reading in a forecast run.
    /// Why:   the wind measured on the ground would be lost.
    /// ELI18: A crew reading changes the wind around the crew.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_WithABeltKitReading_AddsAWindEdit()
    {
        // Arrange
        using ScenarioKit.Network _ = Online();

        // Act
        ScenarioData s = await WithReadings(Reading(30, 18));

        // Assert
        WindEdit e = (WindEdit)s.Edits.Single();
        Assert.AreEqual((1000.0, 280.0, 0.0), (e.Radius, e.Dir, e.Time));
    }

    /// What:  a reading with the wet bulb warmer than the dry bulb.
    /// Why:   one typing error would stop the whole build.
    /// ELI18: An impossible reading is left out and the app says so.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_WithAnImpossibleReading_SkipsItWithAWarning()
    {
        // Arrange
        using ScenarioKit.Network _ = Online();

        // Act
        ScenarioData s = await WithReadings(Reading(20, 24), Reading(30, 18));

        // Assert
        Assert.HasCount(1, s.Edits);
        Assert.IsTrue(s.Weather.Warnings!.Any(w => w.StartsWith("Belt-kit reading ignored", StringComparison.Ordinal)));
    }

    /// What:  belt-kit readings in a manual run (D38, D39).
    /// Why:   the humidity would be computed at sea-level pressure.
    /// ELI18: The readings are converted at the height of the place.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_AManualRunWithAReading_ConvertsItAtTheSiteHeight()
    {
        // Arrange
        using ScenarioKit.Network _ = Offline();
        var series = new WeatherSeries { Kind = WeatherSourceKind.Manual, Source = "UI", Location = Kat, Timezone = "Australia/Sydney", Hours = [], DroughtFactor = 9 };

        // Act
        ScenarioData s = await Built(Req(extent: 3000, site: "katoomba", weather: new WeatherMode.Manual { Series = series }, duration: 2 * 3600, beltKit: [Reading(33, 19, 30, 300)]));

        // Assert
        Check(s);
        Assert.AreEqual((Now, WeatherSourceKind.BeltKit, 9.0), (s.StartTime, s.Weather.Kind, s.Weather.DroughtFactor!.Value));
        WeatherHour h = s.Weather.Hours.Single(x => x.Time == Now);
        Assert.AreEqual(30 / 3.6 * 1.25, h.WindSpeed10, 5e-10);
        double zc = HiResTerrain.ElevationAtLocal(s.Terrain, 0, 0);
        Assert.AreEqual(zc, s.Weather.SourceElevation!.Value, 5e-7);
        Assert.AreEqual(BeltKit.PsychrometerRh(33, 19, Physics.PressureIsa(zc)), h.RelativeHumidity, 5e-10);
        Assert.IsGreaterThan(BeltKit.PsychrometerRh(33, 19, 1013.25), h.RelativeHumidity);
    }

    /// What:  the warnings of the progress and of the scenario.
    /// Why:   a warning would be shown while building and lost afterwards.
    /// ELI18: Every warning of the build stays with the scenario.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_Warnings_TravelOnTheWeather()
    {
        // Arrange
        using ScenarioKit.Network _ = Offline();
        List<BuildProgress> progress = [];

        // Act
        ScenarioData s = await Built(Req(Bush, 3000, Preset("mild-spring-hr", Now), 3600), progress.Add);

        // Assert
        Assert.AreEqual(BuildStep.Done, progress[^1].Step);
        foreach (string w in progress[^1].Warnings) Assert.Contains(w, s.Weather.Warnings!);
        Assert.Contains(Messages.SyntheticTerrain, s.Weather.Warnings!);
        Assert.Contains(Messages.VegetationInferred, s.Weather.Warnings!);
    }

    /// What:  a pack refreshed while the layer services are down.
    /// Why:   a refresh would erase the layers the pack had.
    /// ELI18: A failed update keeps the old vegetation map.
    [TestMethod]
    [TestCategory("Build")]
    public async Task DownloadAreaPack_RefreshedWithServicesDown_KeepsItsLayers()
    {
        // Arrange
        using ScenarioKit.Network n = Offline();
        JsonElement veg = Json("""{"type":"FeatureCollection","features":[{"type":"Feature","properties":{"vegForm":"Dry sclerophyll forests (shrubby sub-formation)","vegClass":"Southern Tableland Dry Sclerophyll Forests"},"geometry":{"type":"Polygon","coordinates":[[[148.79,-35.21],[148.81,-35.21],[148.81,-35.19],[148.79,-35.21]]]}}]}""");
        await SavePack(n.Kv, "refresh-pack", "Refresh pack", 5000, Now - 86.4e6, new() { ["vegetation"] = veg, ["fireHistory"] = Json("""{"type":"FeatureCollection","features":[]}""") });

        // Act
        AreaPackResult r = await AreaPacks.DownloadAreaPack(new AreaPackRequest { Id = "refresh-pack", Name = "Refresh pack", Centre = PackCentre, Extent = 5000, Weather = false, Now = Now, Kv = n.Kv });

        // Assert
        Assert.Contains("vegetation", r.Meta.ItemNames);
        Assert.Contains("fireHistory", r.Meta.ItemNames);
        JsonElement kept = await Data.Cache.LoadAreaPackItem<JsonElement>("refresh-pack", "vegetation", n.Kv);
        Assert.AreEqual(1, kept.GetProperty("features").GetArrayLength());
    }

    /// What:  a cancel before the build.
    /// Why:   a cancelled build would still run.
    /// ELI18: A stopped build ends at once.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_AlreadyCancelled_Throws()
    {
        // Arrange
        using ScenarioKit.Network _ = Offline();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act
        Func<Task> act = () => Built(Req(extent: 3000, site: "katoomba", weather: Preset("mild-spring-hr", Now), duration: 3600), _ => { }, cts.Token);

        // Assert
        await Assert.ThrowsAsync<OperationCanceledException>(act);
    }

    /// What:  a cancel in the middle of the build.
    /// Why:   the build would go on after the user left.
    /// ELI18: Cancel stops the build between two steps.
    [TestMethod]
    [TestCategory("Build")]
    public async Task BuildScenario_CancelledDuringTheBuild_Stops()
    {
        // Arrange
        using ScenarioKit.Network _ = Offline();
        using var cts = new CancellationTokenSource();

        // Act
        Func<Task> act = () => Built(Req(site: "katoomba", weather: Preset("mild-spring-hr", Now), duration: 3600), p => { if (p.Step == BuildStep.Vegetation) cts.Cancel(); }, cts.Token);

        // Assert
        await Assert.ThrowsAsync<OperationCanceledException>(act);
    }
}
