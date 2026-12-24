// src/data/contextLayers.test.ts, demoRasters.test.ts and demoSites.test.ts. "Inside New South Wales" belongs to the
// screens (ui/nsw.ts) and is not carried over here. The test that read demoSites.ts with a regular expression now
// checks that the C# registry agrees with that file.
using System.Text.Json;
using System.Text.RegularExpressions;
using Fs.Scenario.Data;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.DataLoading;

[TestClass]
[DoNotParallelize]
public class DemoDataTests
{
    [TestInitialize]
    public void UseTheRepositoryData()
    {
        Assets.SetNodePublicDir(Kit.Public);
        BundleManifestExt.ClearBundleManifestCache();
        TerrainTiles.ClearDemoManifestCache();
    }

    [TestCleanup]
    public void Reset()
    {
        Assets.SetNodePublicDir(null);
        BundleManifestExt.ClearBundleManifestCache();
        TerrainTiles.ClearDemoManifestCache();
    }

    private static DemoSite Katoomba => DemoSites.All.Single(s => s.Id == "katoomba");

    private const double KmPerDegree = 111.195;

    /// What:  a delta-coded line is projected to local metres with its length.
    /// Why:   every road and zone is drawn in the wrong place.
    /// ELI18: The file keeps small numbers. The program turns them into metres.
    [TestMethod]
    [TestCategory("ContextLayers")]
    public void DecodeLine_DeltaCodedIntegers_GivesLocalMetres()
    {
        // Arrange
        var projection = new LocalProjection(new LatLon { Lat = -33.715, Lon = 150.285 });

        // Act
        var (xy, length) = ContextLayersExt.DecodeLine([15028500, -3371500, 100, 100], projection);

        // Assert
        Assert.AreEqual(0, xy[0], 0.001);
        Assert.AreEqual(0, xy[1], 0.001);
        Assert.AreEqual(92.4, xy[2], 0.5);
        Assert.AreEqual(111.2, xy[3], 0.5);
        Assert.AreEqual(Math.Sqrt((double)xy[2] * xy[2] + (double)xy[3] * xy[3]), length, 0.001);
    }

    /// What:  the bundled Katoomba places load and are plausible.
    /// Why:   the demo site shows no roads or homes, or far from where they are.
    /// ELI18: The program reads the roads and houses of Katoomba. It checks that they make sense.
    [TestMethod]
    [TestCategory("ContextLayers")]
    public async Task LoadBundledContext_Katoomba_IsPlausible()
    {
        // Arrange

        // Act
        var c = await ContextLayersExt.LoadBundledContext("katoomba", Katoomba.Centre);

        // Assert
        Assert.IsNotNull(c);
        Assert.IsGreaterThan(1500, c.Roads.Length);
        Assert.IsGreaterThan(50, c.FireTrails.Length);
        Assert.IsGreaterThan(5000, c.Homes.Length / 2);
        Assert.IsTrue(c.Zones.Any(z => z.Kind == ZoneKind.Residential));
        Assert.IsTrue(c.Places.Any(p => p.Name == "Leura"));
        CollectionAssert.AreEquivalent(Enum.GetValues<ContextSourceId>(), c.Sources.Select(s => s.Id).ToArray());
        Assert.IsTrue(c.Roads.All(r => r.Xy.Where((_, i) => i % 2 == 0).All(x => Math.Abs(x) < 5100 + 20000)));
        Assert.IsTrue(c.Homes.All(v => Math.Abs(v) < 5100));
        var lengths = ContextLayersExt.RoadLengthByClass(c);
        Assert.IsGreaterThan(20_000, lengths[RoadClass.Local]);
        Assert.IsGreaterThan(5_000, lengths[RoadClass.Track] + lengths[RoadClass.Path]);
        Assert.IsTrue(c.Roads.Any(r => r.Name == "Megalong Road"));
    }

    /// What:  the highway through Katoomba is a main road.
    /// Why:   the road classes are mixed up and main roads are drawn as tracks.
    /// ELI18: The big road of the town is shown as a big road.
    [TestMethod]
    [TestCategory("ContextLayers")]
    public async Task LoadBundledContext_Katoomba_HasTheHighwayAsAMainRoad()
    {
        // Arrange

        // Act
        var c = await ContextLayersExt.LoadBundledContext("katoomba", Katoomba.Centre);

        // Assert
        var main = c!.Roads.Where(r => r.Name != null && r.Name.Contains("highway", StringComparison.OrdinalIgnoreCase)
            && r.Cls is RoadClass.Primary or RoadClass.Arterial or RoadClass.Motorway).ToList();
        Assert.IsNotEmpty(main);
        Assert.IsGreaterThan(3000, main.Sum(r => r.LengthM));
    }

    /// What:  every demo site has a valid places file.
    /// Why:   one site has no places and nobody sees it.
    /// ELI18: The program reads the file of each example place.
    [TestMethod]
    [TestCategory("ContextLayers")]
    public async Task LoadBundledContext_EverySite_HasRoadsAndFiveSources()
    {
        // Arrange

        // Act
        var all = new List<(string Id, ContextLayers? Layers)>();
        foreach (var s in DemoSites.All) all.Add((s.Id, await ContextLayersExt.LoadBundledContext(s.Id, s.Centre)));

        // Assert
        foreach (var (id, c) in all)
        {
            Assert.IsNotNull(c, id);
            Assert.IsNotEmpty(c.Roads, id);
            Assert.HasCount(5, c.Sources, id);
        }
    }

    /// What:  a domain inside a demo square is given that site, one that sticks out is not.
    /// Why:   places of a site are used for an area they do not cover.
    /// ELI18: The program uses the stored places only when they cover the whole area.
    [TestMethod]
    [TestCategory("ContextLayers")]
    [DataRow(-33.715, 150.285, 6000.0, "katoomba")]
    [DataRow(-33.715, 150.4, 6000.0, null)]
    [DataRow(-33.715, 150.285, 12000.0, null)]
    public void DemoSiteCovering_Domain_NeedsToFitInTheSquare(double lat, double lon, double extent, string? expected)
    {
        // Arrange
        var centre = expected != null || extent > 9000 ? Katoomba.Centre : new LatLon { Lat = lat, Lon = lon };

        // Act
        string? site = ContextLayersExt.DemoSiteCovering(centre, extent);

        // Assert
        Assert.AreEqual(expected, site);
    }

    /// What:  a places file of another version is refused.
    /// Why:   a new format is read as the old one and gives nonsense.
    /// ELI18: The program refuses a file it does not know.
    [TestMethod]
    [TestCategory("ContextLayers")]
    public void DecodeContext_UnknownVersion_Throws()
    {
        // Arrange
        var file = new ContextFileV1 { Version = 2, Id = "x", Fetched = "", Bbox = [], Sources = [], Roads = [], FireTrails = [], Zones = [], Homes = [], Places = [] };

        // Act
        var error = Assert.ThrowsExactly<InvalidDataException>(() => ContextLayersExt.DecodeContext(file, Katoomba.Centre));

        // Assert
        StringAssert.Contains(error.Message, "version");
    }

    /// What:  the Katoomba 5 m model decodes to the elevation range of its description.
    /// Why:   the terrain of the demo sites is wrong.
    /// ELI18: The program reads the heights from the picture and checks the lowest and highest.
    [TestMethod]
    [TestCategory("DemoData")]
    public async Task LoadDemoDem_Katoomba_MatchesItsRange()
    {
        // Arrange

        // Act
        var dem = await DemoRasters.LoadDemoDem("katoomba");

        // Assert
        Assert.IsNotNull(dem);
        Assert.AreEqual(900, dem.Grid.Nx);
        Assert.AreEqual(dem.Meta.MinElevation!.Value, dem.Elevation.Min(), 0.5);
        Assert.AreEqual(dem.Meta.MaxElevation!.Value, dem.Elevation.Max(), 0.5);
    }

    /// What:  every demo site has an elevation model with real relief.
    /// Why:   one site is flat or missing and nobody sees it.
    /// ELI18: Each example place has mountains in its data.
    [TestMethod]
    [TestCategory("DemoData")]
    public async Task LoadDemoDem_EverySite_HasRelief()
    {
        // Arrange

        // Act
        var all = new List<(string Id, DemoDem? Dem)>();
        foreach (var s in DemoSites.All) all.Add((s.Id, await DemoRasters.LoadDemoDem(s.Id)));

        // Assert
        foreach (var (id, dem) in all)
        {
            Assert.IsNotNull(dem, id);
            Assert.IsGreaterThan(150, dem.Meta.MaxElevation!.Value - dem.Meta.MinElevation!.Value, id);
        }
    }

    /// What:  inside a demo square the 5 m model is used, and it is near the 30 m tiles.
    /// Why:   the better model is ignored, or is placed wrong.
    /// ELI18: The program takes the finer map. It is close to the coarser map.
    [TestMethod]
    [TestCategory("DemoData")]
    public async Task LoadElevation_InADemoSquare_PrefersTheFineModel()
    {
        // Arrange
        var request = new ElevationRequest { Centre = Katoomba.Centre, Extent = 6000, CellSize = 30, NoCache = true, Offline = true };
        var tilesOnly = request.Copy();
        tilesOnly.Lidar = false;

        // Act
        var fine = await TerrainTiles.LoadElevation(request);
        var coarse = await TerrainTiles.LoadElevation(tilesOnly);

        // Assert
        StringAssert.Contains(fine.Source, "NSW_5M_Elevation");
        Assert.IsFalse(coarse.Source.Contains("NSW_5M_Elevation"));
        double difference = 0;
        for (int k = 0; k < fine.Elevation.Length; k++) difference += Math.Abs(fine.Elevation[k] - coarse.Elevation[k]);
        Assert.IsLessThan(40, difference / fine.Elevation.Length);
    }

    /// What:  a domain larger than the 5 m model does not use it.
    /// Why:   the model is cut and its edge is stretched over the area.
    /// ELI18: When the area is too large for the fine map, the program does not use it.
    [TestMethod]
    [TestCategory("DemoData")]
    public async Task LoadDemoElevation_BeyondTheModel_IsNull()
    {
        // Arrange
        var grid = Grid.MakeGridSpec(Katoomba.Centre, 12000, 60);

        // Act
        var hit = await DemoRasters.LoadDemoElevation(grid, ["katoomba"]);

        // Assert
        Assert.IsNull(hit);
    }

    /// What:  the image window covers the part of the site asked for.
    /// Why:   the aerial picture is shifted or scaled on the terrain.
    /// ELI18: The program cuts the right part out of the picture.
    [TestMethod]
    [TestCategory("DemoData")]
    public async Task ImageryWindow_FullAndHalf_CoverTheRequestedSquare()
    {
        // Arrange
        var info = await DemoRasters.LoadDemoImageryInfo("katoomba");

        // Act
        var full = DemoRasters.ImageryWindow(info!.Meta, Grid.MakeGridSpec(Katoomba.Centre, 9000, 30));
        var half = DemoRasters.ImageryWindow(info.Meta, Grid.MakeGridSpec(Katoomba.Centre, 4500, 30));

        // Assert
        Assert.AreEqual(0, full.Sx, 0.05);
        Assert.AreEqual(1125, full.Sw, 0.5);
        Assert.AreEqual(1125 / 4.0, half.Sx, 0.5);
        Assert.AreEqual(1125 / 2.0, half.Sh, 0.5);
    }

    /// What:  the bundled fire history and vegetation have the fields that are read.
    /// Why:   the fuel map of a demo site is built from nothing.
    /// ELI18: The files of past fires and plants contain what the program needs.
    [TestMethod]
    [TestCategory("DemoData")]
    public async Task LoadDemoGeoJson_Katoomba_HasTheExpectedFields()
    {
        // Arrange

        // Act
        var history = await DemoRasters.LoadDemoFireHistoryGeoJson("katoomba");
        var vegetation = await DemoRasters.LoadDemoVegetationGeoJson("katoomba");

        // Assert
        var types = history!.Value.GetProperty("features").EnumerateArray().Select(f => f.GetProperty("properties").GetProperty("FireType").GetDouble()).ToHashSet();
        var forms = vegetation!.Value.GetProperty("features").EnumerateArray()
            .Select(f => f.GetProperty("properties").TryGetProperty("vegForm", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "").ToHashSet();
        Assert.IsGreaterThan(10, history.Value.GetProperty("features").GetArrayLength());
        Assert.IsTrue(types.Contains(1) && types.Contains(2));
        Assert.Contains("Heathlands", forms);
        Assert.IsTrue(forms.Any(f => f.StartsWith("Dry Sclerophyll")));
    }

    /// What:  ids are unique lower-case letters and every site has a name, a region and one sentence.
    /// Why:   a site cannot be found by its id, or its card is empty.
    /// ELI18: Each example place has a short name in small letters and a description.
    [TestMethod]
    [TestCategory("DemoData")]
    public void DemoSites_All_HaveUniqueIdsAndTexts()
    {
        // Arrange
        var sites = DemoSites.All;

        // Act
        int ids = sites.Select(s => s.Id).Distinct().Count();
        int names = sites.Select(s => s.Name).Distinct().Count();

        // Assert
        Assert.AreEqual((sites.Count, sites.Count), (ids, names));
        foreach (var s in sites)
        {
            Assert.IsTrue(Regex.IsMatch(s.Id, @"^[a-z]+\z"), s.Id);
            Assert.IsTrue(s.Name.Length > 3 && s.Region.Length > 3, s.Id);
            Assert.IsTrue(Regex.IsMatch(s.Teaching, @"^[A-Z].{40,260}[.]\z"), s.Id);
        }
    }

    /// What:  the C# registry agrees with demoSites.ts.
    /// Why:   a site moves in one version only and the bundled data no longer match.
    /// ELI18: The two lists of places are the same.
    [TestMethod]
    [TestCategory("DemoData")]
    public void DemoSites_All_AgreeWithTheTypeScript()
    {
        // Arrange
        string source = File.ReadAllText(Path.Combine(Kit.RepoRoot, "src", "data", "demoSites.ts"));

        // Act
        var written = Regex.Matches(source, @"id: '([a-z]+)'[\s\S]*?centre: \{ lat: (-?[0-9.]+), lon: (-?[0-9.]+) \}")
            .Select(m => (m.Groups[1].Value, double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), double.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture)))
            .ToArray();

        // Assert
        CollectionAssert.AreEqual(written, DemoSites.All.Select(s => (s.Id, s.Centre.Lat, s.Centre.Lon)).ToArray());
        Assert.AreEqual(int.Parse(Regex.Match(source, @"DEMO_EXTENT_M = (\d+)").Groups[1].Value), Fs.Solver.FsConv.ToInt32(DemoSites.DemoExtentM));
        Assert.AreEqual(DemoSites.DemoTileZoom, int.Parse(Regex.Match(source, @"DEMO_TILE_ZOOM = (\d+)").Groups[1].Value));
    }

    /// What:  no two demo squares overlap by more than 5 %.
    /// Why:   two sites show the same ground.
    /// ELI18: The example places are apart from each other.
    [TestMethod]
    [TestCategory("DemoData")]
    public void DemoSites_Squares_BarelyOverlap()
    {
        // Arrange
        var sites = DemoSites.All;
        const double side = DemoSites.DemoExtentM / 1000;
        var tooClose = new List<string>();

        // Act
        for (int i = 0; i < sites.Count; i++)
            for (int j = i + 1; j < sites.Count; j++)
            {
                var (a, b) = (sites[i], sites[j]);
                double dy = Math.Abs(a.Centre.Lat - b.Centre.Lat) * KmPerDegree;
                double dx = Math.Abs(a.Centre.Lon - b.Centre.Lon) * KmPerDegree * Math.Cos(a.Centre.Lat * Math.PI / 180);
                if (Math.Max(0, side - dx) * Math.Max(0, side - dy) / (side * side) >= 0.05) tooClose.Add($"{a.Id} and {b.Id}");
            }

        // Assert
        Assert.IsEmpty(tooClose);
    }

    /// What:  every site has a complete folder listed in the manifest, and no folder is without a site.
    /// Why:   a site is offered without its data.
    /// ELI18: Each example place has all its files.
    [TestMethod]
    [TestCategory("DemoData")]
    public async Task DemoSites_Folders_AreComplete()
    {
        // Arrange
        string[] files = ["dem5m.png", "dem5m.json", "imagery.jpg", "imagery.json", "canopy.png", "canopy.json", "vegetation.geojson", "fire-history.geojson", "context.json", "manifest.json", "terrarium"];
        var ids = DemoSites.All.Select(s => s.Id).Order().ToArray();

        // Act
        var manifest = await BundleManifestExt.LoadBundleManifest();

        // Assert
        CollectionAssert.AreEqual(ids, manifest!.Sites.Keys.Order().ToArray());
        CollectionAssert.AreEqual(ids, Directory.GetDirectories(Path.Combine(Kit.Public, "demo")).Select(Path.GetFileName).Order().ToArray());
        foreach (var s in DemoSites.All)
            foreach (string f in files)
            {
                var entry = manifest.Sites[s.Id].Files.GetValueOrDefault(f);
                Assert.IsTrue(Path.Exists(Path.Combine(Kit.Public, "demo", s.Id, f)), $"{s.Id}/{f}");
                Assert.IsTrue(entry is { Bytes: > 0 }, $"{s.Id}/{f} in provenance.json");
                Assert.IsTrue(Regex.IsMatch(entry!.CapturedOn ?? "", @"^\d{4}-\d{2}-\d{2}\z"), $"{s.Id}/{f} capture date");
            }
    }

    private static JsonElement Json(string site, string name) => JsonDocument.Parse(Kit.PublicFile($"demo/{site}/{name}")).RootElement;

    /// What:  the description files agree with the registry.
    /// Why:   a data file of another area or size is read as this site.
    /// ELI18: The files say the same place and size as the list.
    [TestMethod]
    [TestCategory("DemoData")]
    public void DemoSites_Sidecars_AgreeWithTheRegistry()
    {
        // Arrange
        (string Name, int Cell, int N)[] rasters = [("dem5m.json", 10, 900), ("imagery.json", 8, 1125), ("canopy.json", 20, 450)];

        // Act
        var sites = DemoSites.All;

        // Assert
        foreach (var s in sites)
        {
            foreach (var (name, cell, n) in rasters)
            {
                var j = Json(s.Id, name);
                Assert.AreEqual((s.Id, s.Centre.Lat, s.Centre.Lon), (j.GetProperty("id").GetString(), j.GetProperty("centre").GetProperty("lat").GetDouble(), j.GetProperty("centre").GetProperty("lon").GetDouble()), $"{s.Id}/{name}");
                Assert.AreEqual((DemoSites.DemoExtentM, cell, n), (j.GetProperty("extent").GetDouble(), j.GetProperty("cellSize").GetInt32(), j.GetProperty("n").GetInt32()), $"{s.Id}/{name}");
            }
            var dem = Json(s.Id, "dem5m.json");
            Assert.IsGreaterThan(150, dem.GetProperty("maxElevation").GetDouble() - dem.GetProperty("minElevation").GetDouble(), s.Id);
            Assert.AreEqual(0, dem.GetProperty("nodataCount").GetInt32(), s.Id);
            var vegetation = Json(s.Id, "vegetation.geojson");
            Assert.IsGreaterThan(100, vegetation.GetProperty("features").GetArrayLength(), s.Id);
            var box = vegetation.GetProperty("clippedTo").EnumerateArray().Select(v => v.GetDouble()).ToArray();
            Assert.IsTrue(box[0] < s.Centre.Lon && box[2] > s.Centre.Lon && box[1] < s.Centre.Lat && box[3] > s.Centre.Lat, $"{s.Id} clip box around the centre");
            Assert.IsGreaterThan(0, Json(s.Id, "fire-history.geojson").GetProperty("features").GetArrayLength(), s.Id);
            var context = Json(s.Id, "context.json");
            Assert.AreEqual((s.Id, 1), (context.GetProperty("id").GetString(), context.GetProperty("version").GetInt32()), s.Id);
        }
    }

    /// What:  the terrain tiles each site names exist and cover its square.
    /// Why:   offline, a demo site has holes in its terrain.
    /// ELI18: All the map pieces of a place are on the disk.
    [TestMethod]
    [TestCategory("DemoData")]
    public void DemoSites_Tiles_ExistAndCoverTheSquare()
    {
        // Arrange
        var sites = DemoSites.All;
        var missing = new List<string>();

        // Act
        foreach (var s in sites)
        {
            var manifest = Json(s.Id, "manifest.json");
            int zoom = manifest.GetProperty("zoom").GetInt32();
            var tiles = manifest.GetProperty("tiles").EnumerateArray().Select(t => (X: t[0].GetInt32(), Y: t[1].GetInt32())).ToHashSet();
            if (zoom != DemoSites.DemoTileZoom) missing.Add($"{s.Id}: zoom {zoom}");
            foreach (var (x, y) in tiles)
                if (!File.Exists(Path.Combine(Kit.Public, "demo", s.Id, "terrarium", $"{zoom}", $"{x}", $"{y}.png"))) missing.Add($"{s.Id} file {x}/{y}");
            double n = Math.Pow(2, zoom);
            (double X, double Y) Frac(double lat, double lon)
            {
                double r = lat * Math.PI / 180;
                return ((lon + 180) / 360 * n, (1 - Math.Log(Math.Tan(r) + 1 / Math.Cos(r)) / Math.PI) / 2 * n);
            }
            double dLat = DemoSites.DemoExtentM / 2 / 111195;
            double dLon = dLat / Math.Cos(s.Centre.Lat * Math.PI / 180);
            var (x0, y0) = Frac(s.Centre.Lat + dLat, s.Centre.Lon - dLon);
            var (x1, y1) = Frac(s.Centre.Lat - dLat, s.Centre.Lon + dLon);
            for (double x = Math.Floor(x0); x <= Math.Floor(x1); x++)
                for (double y = Math.Floor(y0); y <= Math.Floor(y1); y++)
                    if (!tiles.Contains((Fs.Solver.FsConv.ToInt32(x), Fs.Solver.FsConv.ToInt32(y)))) missing.Add($"{s.Id} needs {x}/{y}");
        }

        // Assert
        Assert.IsEmpty(missing);
    }
}
