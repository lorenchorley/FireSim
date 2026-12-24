// src/data/terrainTiles.test.ts.
using Fs.Scenario.Data;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.DataLoading;

[TestClass]
[DoNotParallelize]
public class TerrainTileTests
{
    [TestInitialize]
    public void UseTheRepositoryData()
    {
        Assets.SetNodePublicDir(Kit.Public);
        TerrainTiles.ClearDemoManifestCache();
    }

    [TestCleanup]
    public void Reset()
    {
        Assets.SetAssetLoader(null);
        Assets.SetNodePublicDir(null);
        Http.ResetHttpConfig();
        TerrainTiles.ClearDemoManifestCache();
    }

    private static DemoSite Site(string id) => DemoSites.All.Single(s => s.Id == id);
    private static LatLon Katoomba => Site("katoomba").Centre;

    private static (double Min, double Max) Range(float[] a) => (a.Min(), a.Max());

    private static double ColumnBandMean(GridSpec g, float[] f, int from, int to)
    {
        double sum = 0;
        for (int j = 0; j < g.Ny; j++)
            for (int i = from; i < to; i++) sum += f[j * g.Nx + i];
        return sum / (g.Ny * (to - from));
    }

    private static double[] SlopeDegrees(GridSpec g, float[] e)
    {
        var (dx, dy) = Grid.Gradient(g, e);
        return e.Select((_, k) => Math.Atan(Math.Sqrt((double)dx[k] * dx[k] + (double)dy[k] * dy[k])) * 180 / Math.PI).ToArray();
    }

    private static byte[] Tile(Func<int, int, double> value)
    {
        var e = new float[256 * 256];
        for (int r = 0; r < 256; r++)
            for (int c = 0; c < 256; c++) e[r * 256 + c] = (float)value(c, r);
        return Kit.Png(256, 256, 3, TerrainTiles.EncodeTerrariumPixels(e));
    }

    private static void TilesOnly(Func<string, byte[]?> tile) =>
        Assets.SetAssetLoader((path, _) => Task.FromResult(path.EndsWith(".png") ? tile(path) : null));

    private static void NothingBundled() => Assets.SetAssetLoader((_, _) => Task.FromResult<byte[]?>(null));

    private static byte[] BundledTile(string url)
    {
        var parts = url.Split('/');
        return Kit.PublicFile($"demo/katoomba/terrarium/{parts[^3]}/{parts[^2]}/{parts[^1]}");
    }

    private static FakeHandler Serve(Func<Call, HttpResponseMessage> answer)
    {
        var handler = FakeHandler.Of(answer);
        Http.SetHttpConfig(c => { c.Handler = handler; c.RetryDelayMs = 1; });
        return handler;
    }

    private static ElevationRequest Request(double extent, double cell, LatLon? centre = null, IKV? cache = null, bool offline = false) => new()
    {
        Centre = centre ?? Katoomba, Extent = extent, CellSize = cell, Lidar = false, Cache = cache, NoCache = cache == null, Offline = offline,
    };

    /// What:  a bundled Katoomba tile decodes to mountain elevations.
    /// Why:   the terrain of every place is wrong.
    /// ELI18: The program reads heights from a picture of the mountains.
    [TestMethod]
    [TestCategory("Terrain")]
    public void DecodeTerrarium_BundledTile_GivesPlausibleElevations()
    {
        // Arrange
        var png = Kit.PublicFile("demo/katoomba/terrarium/13/7515/4911.png");

        // Act
        var tile = TerrainTiles.DecodeTerrarium(png);

        // Assert
        var (min, max) = Range(tile.Elevation);
        Assert.AreEqual((256, 256), (tile.Width, tile.Height));
        Assert.IsTrue(min >= 200 && max <= 1200 && max - min > 300, $"{min}..{max}");
    }

    /// What:  h = R × 256 + G + B / 256 − 32768, both ways.
    /// Why:   all heights are offset or scaled.
    /// ELI18: The colour of a point holds its height. The program writes it and reads it.
    [TestMethod]
    [TestCategory("Terrain")]
    public void DecodeTerrarium_EncodedPixels_GiveTheFormula()
    {
        // Arrange
        var png = Tile((c, r) => -50 + c * 7.25 + r * 0.00390625);
        var one = Kit.Png(1, 1, 3, [128, 10, 128]);

        // Act
        var tile = TerrainTiles.DecodeTerrarium(png);
        float single = TerrainTiles.DecodeTerrarium(one).Elevation[0];

        // Assert
        foreach (var (c, r) in new[] { (0, 0), (255, 0), (17, 200), (255, 255) })
            Assert.AreEqual(-50 + c * 7.25 + r * 0.00390625, tile.Elevation[r * 256 + c], 0.005);
        Assert.AreEqual(10.5f, single);
    }

    /// What:  RGBA is accepted and the no-data value becomes 0 and is counted.
    /// Why:   voids become pits of 32 km.
    /// ELI18: A point without a height is put at sea level.
    [TestMethod]
    [TestCategory("Terrain")]
    public void DecodeTerrarium_RgbaWithNoData_MapsItToZero()
    {
        // Arrange
        var png = Kit.Png(2, 1, 4, [0, 0, 0, 255, 128, 100, 0, 255]);

        // Act
        var tile = TerrainTiles.DecodeTerrarium(png);

        // Assert
        Assert.AreEqual((0f, 100f, 1), (tile.Elevation[0], tile.Elevation[1], tile.NoData!.Value));
    }

    /// What:  what is not a PNG is refused.
    /// Why:   an error page is read as terrain.
    /// ELI18: The program refuses a file that is not a picture.
    [TestMethod]
    [TestCategory("Terrain")]
    public void DecodeTerrarium_NotAPng_Throws()
    {
        // Arrange
        var html = "<html></html>"u8.ToArray();

        // Act
        var error = Assert.ThrowsExactly<InvalidDataException>(() => TerrainTiles.DecodeTerrarium(html));

        // Assert
        StringAssert.Contains(error.Message, "not a PNG");
    }

    /// What:  zoom 13 from 20 m cells up, zoom 14 below.
    /// Why:   four times too many tiles, or too coarse a terrain.
    /// ELI18: The size of the cells decides how detailed the map is.
    [TestMethod]
    [TestCategory("Terrain")]
    [DataRow(30.0, 13)]
    [DataRow(20.0, 13)]
    [DataRow(10.0, 14)]
    public void DefaultElevationZoom_CellSize_PicksTheZoom(double cell, int zoom)
    {
        // Arrange

        // Act
        int z = TerrainTiles.DefaultElevationZoom(cell);

        // Assert
        Assert.AreEqual(zoom, z);
    }

    /// What:  the tiles of a demo request are all bundled, with their address and key.
    /// Why:   prefetching for offline use misses tiles.
    /// ELI18: The program lists the map pieces that it needs.
    [TestMethod]
    [TestCategory("Terrain")]
    public void ElevationTilesFor_DemoRequest_ListsBundledTiles()
    {
        // Arrange
        using var manifest = System.Text.Json.JsonDocument.Parse(Kit.PublicFile("demo/katoomba/manifest.json"));
        var bundled = manifest.RootElement.GetProperty("tiles").EnumerateArray().Select(t => (t[0].GetInt32(), t[1].GetInt32())).ToHashSet();

        // Act
        var tiles = TerrainTiles.ElevationTilesFor(Request(6000, 30));

        // Assert
        Assert.IsTrue(tiles.Count is >= 4 and <= 9, $"{tiles.Count}");
        foreach (var t in tiles)
        {
            Assert.AreEqual(13, t.Z);
            Assert.IsTrue(bundled.Contains((t.X, t.Y)), t.Key);
            Assert.AreEqual(($"terrarium/13/{t.X}/{t.Y}", $"https://s3.amazonaws.com/elevation-tiles-prod/terrarium/13/{t.X}/{t.Y}.png"), (t.Key, t.Url));
        }
    }

    /// What:  the Katoomba grid from bundled tiles: size, range, escarpment, cliffs, source and progress.
    /// Why:   the main demo terrain is mirrored, shifted or flat.
    /// ELI18: The program builds the mountains of Katoomba. The valley is in the west and the high ground in the east.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_KatoombaBundled_BuildsTheEscarpment()
    {
        // Arrange
        var request = Request(6000, 30, cache: Cache.CreateMemoryKV());
        request.DemoSiteId = "katoomba";
        int progress = 0;
        request.OnProgress = (_, _) => progress++;

        // Act
        var r = await TerrainTiles.LoadElevation(request);

        // Assert
        var (min, max) = Range(r.Elevation);
        Assert.AreEqual((200, 200, 40_000), (r.Grid.Nx, r.Grid.Ny, r.Elevation.Length));
        Assert.IsTrue(min is >= 250 and <= 450 && max is >= 1000 and <= 1120, $"{min}..{max}");
        Assert.IsGreaterThan(150, ColumnBandMean(r.Grid, r.Elevation, 140, 200) - ColumnBandMean(r.Grid, r.Elevation, 0, 60));
        Assert.IsGreaterThan(55, SlopeDegrees(r.Grid, r.Elevation).Max());
        StringAssert.Contains(r.Source, "bundled");
        StringAssert.Contains(r.Source, "katoomba");
        Assert.AreEqual((13, r.Tiles, 0), (r.Zoom, progress, r.SeaOrNoDataCells));
    }

    /// What:  each cell equals a separate bilinear reading of its tile.
    /// Why:   the terrain is shifted by part of a pixel against roads and vegetation.
    /// ELI18: The test reads some points a second way and gets the same heights.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_Cells_EqualAnIndependentLookup()
    {
        // Arrange
        var request = Request(3000, 30);
        request.DemoSiteId = "katoomba";
        var tiles = new Dictionary<(int, int), float[]>();
        float Pixel(int gx, int gy)
        {
            var key = (gx / 256, gy / 256);
            if (!tiles.TryGetValue(key, out var e)) tiles[key] = e = TerrainTiles.DecodeTerrarium(Kit.PublicFile($"demo/katoomba/terrarium/13/{key.Item1}/{key.Item2}.png")).Elevation;
            return e[(gy - key.Item2 * 256) * 256 + (gx - key.Item1 * 256)];
        }

        // Act
        var r = await TerrainTiles.LoadElevation(request);

        // Assert
        var projection = new LocalProjection(r.Grid.Origin);
        foreach (var (i, j) in new[] { (0, 0), (99, 0), (0, 99), (37, 81), (50, 50), (99, 99) })
        {
            var ll = projection.ToLatLon(r.Grid.X0 + i * r.Grid.CellSize, r.Grid.Y0 + j * r.Grid.CellSize);
            var (fx, fy) = Geo.LonLatToTileFrac(ll.Lat, ll.Lon, 13);
            double u = fx * 256 - 0.5, v = fy * 256 - 0.5;
            int c = (int)Math.Floor(u), rr = (int)Math.Floor(v);
            double a = u - c, b = v - rr;
            double expected = (Pixel(c, rr) * (1 - a) + Pixel(c + 1, rr) * a) * (1 - b) + (Pixel(c, rr + 1) * (1 - a) + Pixel(c + 1, rr + 1) * a) * b;
            Assert.AreEqual(expected, r.Elevation[j * r.Grid.Nx + i], 0.05, $"cell {i},{j}");
        }
    }

    /// What:  two grids with different origins agree on the same ground.
    /// Why:   the terrain moves when the area is moved.
    /// ELI18: The same place has the same height, wherever the map starts.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_ShiftedOrigin_GivesTheSameGround()
    {
        // Arrange
        var shifted = new LocalProjection(Katoomba).ToLatLon(600, -900);

        // Act
        var a = await TerrainTiles.LoadElevation(Request(4000, 30));
        var b = await TerrainTiles.LoadElevation(Request(4000, 30, shifted));

        // Assert
        var pa = new LocalProjection(a.Grid.Origin);
        var pb = new LocalProjection(b.Grid.Origin);
        double largest = 0;
        for (int j = 40; j < 100; j += 7)
            for (int i = 40; i < 100; i += 7)
            {
                var (x, y) = pa.ToLocal(pb.ToLatLon(b.Grid.X0 + i * 30, b.Grid.Y0 + j * 30));
                int ia = (int)Math.Round((x - a.Grid.X0) / 30), ja = (int)Math.Round((y - a.Grid.Y0) / 30);
                largest = Math.Max(largest, Math.Abs(a.Elevation[ja * a.Grid.Nx + ia] - b.Elevation[j * b.Grid.Nx + i]));
                double offX = x - (a.Grid.X0 + ia * 30), offY = y - (a.Grid.Y0 + ja * 30);
                Assert.IsLessThan(0.5, Math.Sqrt(offX * offX + offY * offY), "the shift is whole cells");
            }
        Assert.IsLessThan(0.5, largest);
    }

    /// What:  inside a demo square the bundled tiles are found without naming the site.
    /// Why:   offline, a place near a demo site has no terrain.
    /// ELI18: The program finds the stored map by itself.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_InsideADemoSquare_FindsItsTiles()
    {
        // Arrange
        var request = Request(2000, 30, offline: true);

        // Act
        var r = await TerrainTiles.LoadElevation(request);

        // Assert
        StringAssert.Contains(r.Source, "bundled (katoomba)");
    }

    /// What:  missing tiles are downloaded and stored, then served from the store with the same heights.
    /// Why:   a place cannot be run again offline.
    /// ELI18: The program downloads the map once and keeps it.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_NothingBundled_DownloadsThenUsesTheCache()
    {
        // Arrange
        NothingBundled();
        var handler = Serve(call => Reply.Response(BundledTile(call.Url)));
        var kv = Cache.CreateMemoryKV();

        // Act
        var first = await TerrainTiles.LoadElevation(Request(6000, 30, cache: kv));
        var second = await TerrainTiles.LoadElevation(Request(6000, 30, cache: kv, offline: true));
        Assets.SetAssetLoader(null);
        var bundled = await TerrainTiles.LoadElevation(Request(6000, 30));

        // Assert
        StringAssert.Contains(first.Source, $"{first.Tiles} downloaded");
        StringAssert.Contains(second.Source, $"{first.Tiles} cached");
        Assert.HasCount(first.Tiles, handler.Calls);
        Assert.IsTrue(handler.Calls.All(c => c.Url.StartsWith("https://s3.amazonaws.com/elevation-tiles-prod/terrarium/13/")));
        Assert.HasCount(first.Tiles, await kv.Keys("terrarium/13/"));
        CollectionAssert.AreEqual(first.Elevation, second.Elevation);
        CollectionAssert.AreEqual(first.Elevation, bundled.Elevation);
    }

    /// What:  offline with nothing stored names the missing tiles; an explicit zoom never falls back.
    /// Why:   a flat or coarser terrain is used without saying.
    /// ELI18: The program says which map pieces it does not have.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_OfflineAtAnExplicitZoom_ListsTheMissingTiles()
    {
        // Arrange
        var request = Request(3000, 10, cache: Cache.CreateMemoryKV(), offline: true);
        request.Zoom = 14;

        // Act
        var error = await Kit.Throws<ElevationUnavailableError>(() => TerrainTiles.LoadElevation(request));

        // Assert
        Assert.IsNotEmpty(error.Missing);
        Assert.IsTrue(error.Missing.All(t => t.Z == 14));
    }

    /// What:  far from the demo sites with a network that fails, the elevation is unavailable.
    /// Why:   a network fault gives an empty terrain.
    /// ELI18: Without a network and without a stored map the program says it can not do it.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_NetworkFails_IsUnavailable()
    {
        // Arrange
        Serve(_ => throw new HttpRequestException("fetch failed"));

        // Act
        var error = await Kit.Throws<ElevationUnavailableError>(() => TerrainTiles.LoadElevation(Request(2000, 30, new LatLon { Lat = -30.5, Lon = 152.0 })));

        // Assert
        Assert.IsNotEmpty(error.Causes);
    }

    /// What:  small cells offline at a demo site use the zoom-13 tiles and say so.
    /// Why:   a demo site fails offline with fine cells.
    /// ELI18: The fine map is absent. The program uses the coarser map.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_FineCellsOffline_FallsBackToZoom13()
    {
        // Arrange
        var request = Request(3000, 10, cache: Cache.CreateMemoryKV(), offline: true);

        // Act
        var r = await TerrainTiles.LoadElevation(request);

        // Assert
        Assert.AreEqual((13, 10.0, 300, (int?)14), (r.Zoom, r.Grid.CellSize, r.Grid.Nx, r.DegradedFrom));
        StringAssert.Contains(r.Source, "bundled (katoomba)");
        StringAssert.Contains(r.Source, "zoom 14 unavailable");
        Assert.IsGreaterThan(250, r.Elevation.Min());
    }

    /// What:  single void pixels are filled from their neighbours.
    /// Why:   one void makes a pit of 800 m in the ground.
    /// ELI18: A hole in the map is filled from the points around it.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_IsolatedVoids_AreInterpolated()
    {
        // Arrange
        var png = Tile((c, r) => (c + r) % 37 == 0 ? -32768 : 800 + c * 0.5);
        TilesOnly(_ => png);

        // Act
        var r = await TerrainTiles.LoadElevation(Request(3000, 30, offline: true));

        // Assert
        var (min, max) = Range(r.Elevation);
        Assert.AreEqual(0, r.SeaOrNoDataCells);
        Assert.IsTrue(min >= 800 && max <= 800 + 255 * 0.5, $"{min}..{max}");
    }

    /// What:  tiles of an overlapping area pack are used offline, as bytes.
    /// Why:   a saved area cannot be used.
    /// ELI18: The program uses the map pieces that the user saved.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_AreaPack_SuppliesTheTiles()
    {
        // Arrange
        var tiles = TerrainTiles.ElevationTilesFor(Request(4000, 30));
        var items = tiles.ToDictionary(t => t.Key, t => (object)Kit.PublicFile($"demo/katoomba/terrarium/{t.Z}/{t.X}/{t.Y}.png"));
        var kv = Cache.CreateMemoryKV();
        await Cache.SaveAreaPack(new AreaPack { Id = "nn", Name = "Narrow Neck", Centre = Katoomba, Extent = 5000, CreatedAt = 1, Items = items }, kv);
        NothingBundled();

        // Act
        var r = await TerrainTiles.LoadElevation(Request(4000, 30, cache: kv, offline: true));
        Assets.SetAssetLoader(null);
        var bundled = await TerrainTiles.LoadElevation(Request(4000, 30, offline: true));

        // Assert
        StringAssert.Contains(r.Source, $"{tiles.Count} from area pack 'Narrow Neck'");
        CollectionAssert.AreEqual(bundled.Elevation, r.Elevation);
    }

    private static readonly byte[] broken = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 1, 2, 3];

    /// What:  a download that is not a PNG fails and is not stored.
    /// Why:   an error page stays in the cache for ever.
    /// ELI18: The program does not keep a wrong file.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_HtmlDownload_IsNeverCached()
    {
        // Arrange
        TilesOnly(_ => broken);
        Serve(_ => Reply.Text("<!doctype html><title>proxy error</title>")());
        var kv = Cache.CreateMemoryKV();

        // Act
        await Kit.Throws<ElevationUnavailableError>(() => TerrainTiles.LoadElevation(Request(2000, 30, cache: kv)));

        // Assert
        Assert.IsEmpty(await kv.Keys("terrarium/"));
    }

    /// What:  a broken bundled tile gives way to the network.
    /// Why:   one damaged file makes the place unusable.
    /// ELI18: A stored piece is broken. The program downloads it.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_CorruptBundledTile_FallsThroughToTheNetwork()
    {
        // Arrange
        TilesOnly(_ => broken);
        Serve(call => Reply.Response(BundledTile(call.Url)));

        // Act
        var r = await TerrainTiles.LoadElevation(Request(2000, 30, cache: Cache.CreateMemoryKV()));

        // Assert
        StringAssert.Contains(r.Source, "downloaded");
        Assert.IsGreaterThan(250, r.Elevation.Min());
    }

    /// What:  a broken stored tile is dropped, downloaded again and replaced.
    /// Why:   a damaged cache entry is served for ever.
    /// ELI18: A broken copy is thrown away and fetched again.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_CorruptCachedTile_IsReplaced()
    {
        // Arrange
        NothingBundled();
        var tiles = TerrainTiles.ElevationTilesFor(Request(1000, 30));
        var kv = Cache.CreateMemoryKV();
        foreach (var t in tiles)
            await kv.Put(t.Key, new CacheRecord<byte[]> { T = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Url = t.Url, V = broken });
        var handler = Serve(call => Reply.Response(BundledTile(call.Url)));

        // Act
        var r = await TerrainTiles.LoadElevation(Request(1000, 30, cache: kv));
        var again = await TerrainTiles.LoadElevation(Request(1000, 30, cache: kv, offline: true));

        // Assert
        Assert.HasCount(tiles.Count, handler.Calls);
        StringAssert.Contains(r.Source, $"{tiles.Count} downloaded");
        StringAssert.Contains(again.Source, $"{tiles.Count} cached");
    }

    /// What:  sea and no data become 0 m and are counted.
    /// Why:   the ground is below the sea or full of voids.
    /// ELI18: Points under the sea are put at sea level.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_SeaAndNoData_AreZeroAndCounted()
    {
        // Arrange
        var png = Tile((c, _) => c < 128 ? -32768 : -12);
        TilesOnly(_ => png);

        // Act
        var r = await TerrainTiles.LoadElevation(Request(2000, 50, offline: true));

        // Assert
        Assert.AreEqual((0f, 0f, r.Elevation.Length), (r.Elevation.Min(), r.Elevation.Max(), r.SeaOrNoDataCells));
    }

    /// What:  a cancelled request loads nothing.
    /// Why:   a cancelled loading goes on.
    /// ELI18: The user stops the work before it starts.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_AbortedSignal_Throws()
    {
        // Arrange
        var request = Request(2000, 30);
        request.Signal = new CancellationToken(true);

        // Act
        var error = await Kit.Throws<OperationCanceledException>(() => TerrainTiles.LoadElevation(request));

        // Assert
        Assert.IsNotNull(error);
    }

    /// What:  a request that needs too many tiles is refused.
    /// Why:   a wrong size downloads thousands of tiles.
    /// ELI18: The area is too large. The program refuses it.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadElevation_HugeArea_IsRefused()
    {
        // Arrange
        var request = Request(60_000, 10);

        // Act
        var error = await Kit.Throws<ArgumentOutOfRangeException>(() => TerrainTiles.LoadElevation(request));

        // Assert
        StringAssert.Contains(error.Message, "tiles needed");
    }

    /// What:  other demo sites load without holes.
    /// Why:   one site is broken and nobody sees it.
    /// ELI18: Three other example places also load.
    [TestMethod]
    [TestCategory("Terrain")]
    [DataRow("grose", 200)]
    [DataRow("kanangra", 200)]
    [DataRow("thredbo", 1200)]
    public async Task LoadElevation_DemoSite_HasNoGaps(string id, int floor)
    {
        // Arrange
        var request = Request(6000, 30, Site(id).Centre, offline: true);
        request.DemoSiteId = id;

        // Act
        var r = await TerrainTiles.LoadElevation(request);

        // Assert
        var (min, max) = Range(r.Elevation);
        Assert.IsTrue(r.Elevation.All(float.IsFinite));
        Assert.IsTrue(min > floor && max - min > 300, $"{id}: {min}..{max}");
    }
}
