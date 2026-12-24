// src/data/canopy.test.ts (without the case that reads the real canopy service).
using System.Buffers.Binary;
using System.Diagnostics;
using Fs.Scenario.Data;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.DataLoading;

[TestClass]
[DoNotParallelize]
public class CanopyTests
{
    [TestInitialize]
    public void UseTheRepositoryData() => Assets.SetNodePublicDir(Kit.Public);

    [TestCleanup]
    public void Reset()
    {
        Assets.SetAssetLoader(null);
        Assets.SetNodePublicDir(null);
        Http.ResetHttpConfig();
    }

    private static LatLon Site(string id) => DemoSites.All.Single(s => s.Id == id).Centre;
    private static LatLon Katoomba => Site("katoomba");

    private static CanopyOptions For(string id, double? minCoverage = null) => new() { DemoSiteId = id, MinCoverage = minCoverage };

    private static double Mean(float[] a) => a.Average(v => (double)v);

    /// What:  the bundled raster is decoded on its grid with row 0 in the south.
    /// Why:   the canopy is upside down on the terrain.
    /// ELI18: The program reads the tree heights from a picture and puts north up.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadBundledCanopyRaster_Katoomba_HasRowZeroSouth()
    {
        // Arrange
        var png = Fs.Scenario.Data.Png.Decode(Kit.PublicFile("demo/katoomba/canopy.png"));

        // Act
        var r = (await Canopy.LoadBundledCanopyRaster("katoomba"))!;

        // Assert
        Assert.AreEqual((450, 20.0), (r.Grid.Nx, r.Grid.CellSize));
        Assert.AreEqual(-4490, r.Grid.X0, 0.001);
        foreach (var (i, j) in new[] { (0, 0), (449, 0), (10, 400), (225, 225) })
        {
            int o = ((449 - j) * 450 + i) * 3, k = j * 450 + i;
            Assert.AreEqual(((float)png.Data[o], (float)png.Data[o + 1]), (r.Height[k], r.MeanHeight[k]));
            Assert.AreEqual(png.Data[o + 2] / 255.0, r.Cover[k], 1e-6);
        }
        Assert.IsTrue(r.Height.Max() <= 60 && r.Cover.Max() <= 1);
    }

    /// What:  a site without a raster gives null.
    /// Why:   a missing file raises an error in the loading.
    /// ELI18: When there is no file, the answer is nothing.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadBundledCanopyRaster_UnknownSite_IsNull()
    {
        // Arrange

        // Act
        var r = await Canopy.LoadBundledCanopyRaster("nowhere");

        // Assert
        Assert.IsNull(r);
    }

    /// What:  Katoomba at 30 m: full coverage, forest values, p90 not under the mean, area-averaged source.
    /// Why:   the fire model gets wrong trees.
    /// ELI18: The program reads the trees of Katoomba. The numbers look like a forest.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadCanopy_Katoomba30m_IsAPlausibleForest()
    {
        // Arrange
        var grid = Grid.MakeGridSpec(Katoomba, 6000, 30);

        // Act
        var c = (await Canopy.LoadCanopy(grid, For("katoomba")))!;

        // Assert
        Assert.AreEqual((grid.Nx * grid.Ny, 1.0), (c.Height.Length, c.Coverage));
        Assert.IsTrue(c.Height.All(float.IsFinite) && c.MeanHeight.All(float.IsFinite) && c.Cover.All(float.IsFinite));
        Assert.IsTrue(c.Height.Min() >= 0 && c.Height.Max() <= 60 && c.Cover.Min() >= 0 && c.Cover.Max() <= 1);
        Assert.IsTrue(Mean(c.Height) is > 5 and < 30 && Mean(c.Cover) > 0.3);
        Assert.IsLessThan(0.01, c.Height.Where((h, k) => h + 1 < c.MeanHeight[k]).Count() / (double)c.Height.Length);
        StringAssert.Contains(c.Source, "bundled demo 'katoomba'");
        StringAssert.Contains(c.Source, "averaged");
    }

    /// What:  on the grid of the raster the values are copied exactly.
    /// Why:   resampling blurs or shifts aligned data.
    /// ELI18: The same grid gives the same numbers.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadCanopy_RasterGrid_ReproducesTheRaster()
    {
        // Arrange
        var raster = (await Canopy.LoadBundledCanopyRaster("katoomba"))!;

        // Act
        var c = (await Canopy.LoadCanopy(raster.Grid, For("katoomba")))!;

        // Assert
        CollectionAssert.AreEqual(raster.Height, c.Height);
        CollectionAssert.AreEqual(raster.Cover, c.Cover);
    }

    /// What:  averaging to 60 m keeps the mean cover, and each cell is the mean of its 3 × 3 block.
    /// Why:   coarse runs have more or less forest than there is.
    /// ELI18: A large cell holds the average of the small cells inside it.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadCanopy_CoarserGrid_AreaAverages()
    {
        // Arrange
        var raster = (await Canopy.LoadBundledCanopyRaster("katoomba"))!;
        var grid = new GridSpec { Nx = 100, Ny = 100, CellSize = 60, X0 = -2970, Y0 = -2970, Origin = raster.Grid.Origin };

        // Act
        var c = (await Canopy.LoadCanopy(grid, For("katoomba")))!;

        // Assert
        double sum = 0;
        int n = 0;
        for (int j = 0; j < 450; j++)
            for (int i = 0; i < 450; i++)
            {
                double x = raster.Grid.X0 + i * 20, y = raster.Grid.Y0 + j * 20;
                if (x > -3000 && x < 3000 && y > -3000 && y < 3000)
                {
                    sum += raster.Cover[j * 450 + i];
                    n++;
                }
            }
        Assert.AreEqual(sum / n, Mean(c.Cover), 0.0005);
        int ci = (int)Math.Round((grid.X0 + 40 * 60 - raster.Grid.X0) / 20), cj = (int)Math.Round((grid.Y0 + 55 * 60 - raster.Grid.Y0) / 20);
        double block = 0;
        for (int dj = -1; dj <= 1; dj++)
            for (int di = -1; di <= 1; di++) block += raster.Height[(cj + dj) * 450 + ci + di];
        Assert.AreEqual(block / 9, c.Height[55 * 100 + 40], 0.0005);
    }

    /// What:  a grid with another origin reads the same ground.
    /// Why:   the canopy moves with the area.
    /// ELI18: The same place has the same trees, wherever the map starts.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadCanopy_ShiftedOrigin_ReadsTheSameGround()
    {
        // Arrange
        var shifted = new LocalProjection(Katoomba).ToLatLon(1000, -700);
        var aGrid = Grid.MakeGridSpec(Katoomba, 3000, 20);
        var bGrid = Grid.MakeGridSpec(shifted, 3000, 20);

        // Act
        var a = (await Canopy.LoadCanopy(aGrid, For("katoomba")))!;
        var b = (await Canopy.LoadCanopy(bGrid, For("katoomba")))!;

        // Assert
        var pa = new LocalProjection(Katoomba);
        var pb = new LocalProjection(shifted);
        double difference = 0;
        int n = 0;
        for (int j = 60; j < 140; j += 5)
            for (int i = 10; i < 60; i += 5)
            {
                var (x, y) = pa.ToLocal(pb.ToLatLon(bGrid.X0 + i * 20, bGrid.Y0 + j * 20));
                int ia = (int)Math.Round((x - aGrid.X0) / 20), ja = (int)Math.Round((y - aGrid.Y0) / 20);
                difference += Math.Abs(a.Height[ja * aGrid.Nx + ia] - b.Height[j * bGrid.Nx + i]);
                n++;
            }
        Assert.IsLessThan(0.5, difference / n);
    }

    /// What:  inside a demo square the raster is found without naming the site.
    /// Why:   places near a demo site have no canopy offline.
    /// ELI18: The program finds the stored trees by itself.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadCanopy_InsideADemoSquare_FindsTheRaster()
    {
        // Arrange
        var grid = Grid.MakeGridSpec(Katoomba, 2000, 30);

        // Act
        var c = await Canopy.LoadCanopy(grid);

        // Assert
        StringAssert.Contains(c!.Source, "'katoomba'");
    }

    /// What:  a grid half outside the raster is refused by default and reports its coverage when allowed.
    /// Why:   extended edge values are used as if they were data.
    /// ELI18: The program says how much of the area has real data.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadCanopy_PartlyOutside_ReportsTheCoverage()
    {
        // Arrange
        var grid = Grid.MakeGridSpec(new LocalProjection(Katoomba).ToLatLon(5000, 0), 6000, 30);

        // Act
        var refused = await Canopy.LoadCanopy(grid, For("katoomba"));
        var part = (await Canopy.LoadCanopy(grid, For("katoomba", 0.3)))!;

        // Assert
        Assert.IsNull(refused);
        Assert.IsTrue(part.Coverage is > 0.38 and < 0.46, $"{part.Coverage}");
        Assert.AreEqual(((byte)1, (byte)0), (part.Valid[100 * grid.Nx + 10], part.Valid[100 * grid.Nx + 190]));
        Assert.IsTrue(part.Height.All(float.IsFinite));
        StringAssert.Contains(part.Source, "% of area covered");
    }

    /// What:  a raster of one cell is resampled without a wrong index.
    /// Why:   a small raster makes values that are not numbers.
    /// ELI18: A picture of one point fills the map with that point.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadCanopy_OneCellRaster_FillsTheGrid()
    {
        // Arrange
        var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { id = "tiny", cellSize = 20, n = 1, centre = new { lat = Katoomba.Lat, lon = Katoomba.Lon }, extent = 20 });
        var png = Kit.Png(1, 1, 3, [18, 9, 204]);
        Assets.SetAssetLoader((p, _) => Task.FromResult(p == "demo/tiny/canopy.json" ? json : p == "demo/tiny/canopy.png" ? png : null));

        // Act
        var c = (await Canopy.LoadCanopy(new GridSpec { Nx = 3, Ny = 3, CellSize = 5, X0 = -5, Y0 = -5, Origin = Katoomba }, For("tiny")))!;

        // Assert
        CollectionAssert.AreEqual(Enumerable.Repeat(18f, 9).ToArray(), c.Height);
        CollectionAssert.AreEqual(Enumerable.Repeat(9f, 9).ToArray(), c.MeanHeight);
        foreach (float v in c.Cover) Assert.AreEqual(0.8, v, 1e-6);
    }

    /// What:  far from the demo sites, without remote access, there is no canopy.
    /// Why:   the program calls the remote service without permission.
    /// ELI18: The program does not download when it is not allowed.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadCanopy_FarAwayWithoutRemote_IsNull()
    {
        // Arrange
        var grid = Grid.MakeGridSpec(new LatLon { Lat = -30.5, Lon = 152.0 }, 3000, 30);

        // Act
        var c = await Canopy.LoadCanopy(grid);

        // Assert
        Assert.IsNull(c);
    }

    /// What:  a damaged bundle is passed over.
    /// Why:   one bad file stops the loading of a scenario.
    /// ELI18: A broken file is ignored.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadCanopy_CorruptBundle_IsNull()
    {
        // Arrange
        var json = System.Text.Encoding.UTF8.GetBytes("{\"id\":\"x\",\"cellSize\":20,\"n\":450,\"centre\":{\"lat\":-33.715,\"lon\":150.285},\"extent\":9000}");
        Assets.SetAssetLoader((p, _) => Task.FromResult<byte[]?>(p.EndsWith("canopy.json") ? json : [1, 2, 3]));

        // Act
        var c = await Canopy.LoadCanopy(Grid.MakeGridSpec(Katoomba, 3000, 30), For("katoomba"));

        // Assert
        Assert.IsNull(c);
    }

    /// What:  grose, kanangra, thredbo and katoomba load fully; the alpine site has lower trees.
    /// Why:   one bundled raster is broken or swapped.
    /// ELI18: Each example place has its trees. The snow mountains have shorter trees.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadCanopy_DemoSites_LoadFully()
    {
        // Arrange
        var means = new Dictionary<string, double>();

        // Act
        foreach (string id in new[] { "katoomba", "grose", "kanangra", "thredbo" })
        {
            var c = (await Canopy.LoadCanopy(Grid.MakeGridSpec(Site(id), 6000, 30), For(id)))!;
            Assert.AreEqual(1.0, c.Coverage, id);
            Assert.IsTrue(c.Height.All(float.IsFinite) && c.Height.Max() > 15, id);
            means[id] = Mean(c.Height);
        }

        // Assert
        Assert.IsLessThan(means["katoomba"], means["thredbo"]);
    }

    /// What:  the quadkey of a point, as the bundling script computes it.
    /// Why:   another file of the world is read.
    /// ELI18: The program finds the number of the map piece.
    [TestMethod]
    [TestCategory("Canopy")]
    public void Quadkey_Katoomba_IsTheKnownKey()
    {
        // Arrange

        // Act
        string key = Canopy.Quadkey(-33.715, 150.285, 9);

        // Assert
        Assert.AreEqual("311230121", key);
    }

    /// What:  more than 3 km is refused before any request.
    /// Why:   a large area downloads for hours.
    /// ELI18: The area is too large. The program does not use the network.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadRemoteCanopy_Above3Km_SendsNothing()
    {
        // Arrange
        var handler = FakeHandler.Script(Reply.Text("no", 500));
        Http.SetHttpConfig(c => c.Handler = handler);

        // Act
        var c = await Canopy.LoadRemoteCanopy(Grid.MakeGridSpec(Katoomba, 6000, 30), new CanopyOptions { NoCache = true });

        // Assert
        Assert.IsNull(c);
        Assert.IsEmpty(handler.Calls);
    }

    private sealed record Stored(float[] Height, float[] MeanHeight, float[] Cover, byte[] Valid, string Source);

    /// What:  a stored remote result is served from the cache.
    /// Why:   each run reads the slow remote map again.
    /// ELI18: The program keeps the result and uses it the next time.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadCanopy_StoredRemoteResult_IsServed()
    {
        // Arrange
        var kv = Cache.CreateMemoryKV();
        var grid = Grid.MakeGridSpec(new LatLon { Lat = -30.5, Lon = 152.0 }, 200, 20);
        int n = grid.Nx * grid.Ny;
        float[] Filled(float v) => Enumerable.Repeat(v, n).ToArray();
        await kv.Put(Canopy.RemoteCanopyCacheKey(grid), new Stored(Filled(12), Filled(8), Filled(0.7f), Enumerable.Repeat((byte)1, n).ToArray(), "test"));

        // Act
        var r = (await Canopy.LoadCanopy(grid, new CanopyOptions { AllowRemote = true, Cache = kv }))!;

        // Assert
        Assert.AreEqual(("test (cached)", 12f, 1.0, (CanopyVia?)CanopyVia.RemoteCache), (r.Source, r.Height[0], r.Coverage, r.Via));
    }

    /// What:  strips of one row give p90, mean and cover with north up, with few range requests.
    /// Why:   the canopy is mirrored, or one request is made for each value.
    /// ELI18: A false map server gives four different quarters. The program finds each one in its place.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadRemoteCanopy_FakeServer_AggregatesEachQuadrant()
    {
        // Arrange
        var grid = Grid.MakeGridSpec(Katoomba, 600, 20);
        var server = new FakeChm(grid, _ => true);
        Http.SetHttpConfig(c => c.Handler = server.Handler);

        // Act
        var r = await Canopy.LoadRemoteCanopy(grid, new CanopyOptions { NoCache = true });

        // Assert
        Assert.IsNotNull(r);
        Assert.AreEqual(1.0, r.Coverage);
        Assert.IsTrue(server.Handler.Calls.All(c => c.Url.Contains("/forests/v1/alsgedi_global_v6_float/chm/311230121.tif")));
        Assert.IsTrue(server.RangeRequests is > 20 and < 200, $"{server.RangeRequests} range requests");
        int checked_ = 0;
        for (int j = 0; j < grid.Ny; j++)
            for (int i = 0; i < grid.Nx; i++)
            {
                double x = grid.X0 + i * 20, y = grid.Y0 + j * 20;
                if (Math.Abs(x) < 30 || Math.Abs(y) < 30) continue; // cells across a quadrant edge
                int k = j * grid.Nx + i;
                var (p90, mean, cover) = Quadrant(x, y);
                Assert.AreEqual(p90, r.Height[k], $"p90 at {x},{y}");
                Assert.AreEqual(mean, r.MeanHeight[k], mean == 20 ? 0.5 : 0.000005, $"mean at {x},{y}");
                Assert.AreEqual(cover, r.Cover[k], $"cover at {x},{y}");
                checked_++;
            }
        Assert.IsGreaterThan(600, checked_);
    }

    /// What:  a result with a file missing is not stored; a complete one is stored and served.
    /// Why:   a passing fault leaves a hole for ever.
    /// ELI18: The program keeps only a complete result.
    [TestMethod]
    [TestCategory("Canopy")]
    public async Task LoadRemoteCanopy_OneFileFails_IsNotStored()
    {
        // Arrange
        var grid = Grid.MakeGridSpec(new LatLon { Lat = -33.715, Lon = 150.46875 }, 400, 20); // across two files
        string west = Canopy.Quadkey(-33.715, 150.46, 9);
        var kv = Cache.CreateMemoryKV();
        var options = new CanopyOptions { Cache = kv };
        var half = new FakeChm(grid, url => url.Contains($"/{west}.tif"));
        var whole = new FakeChm(grid, _ => true);

        // Act
        Http.SetHttpConfig(c => c.Handler = half.Handler);
        var partial = await Canopy.LoadRemoteCanopy(grid, options);
        var keptAfterPartial = await kv.Keys("canopy/");
        Http.SetHttpConfig(c => c.Handler = whole.Handler);
        var complete = await Canopy.LoadRemoteCanopy(grid, options);
        int requests = whole.Handler.Calls.Count;
        var cached = await Canopy.LoadRemoteCanopy(grid, options);

        // Assert
        Assert.AreNotEqual(west, Canopy.Quadkey(-33.715, 150.48, 9));
        Assert.IsNotNull(partial);
        Assert.IsEmpty(keptAfterPartial);
        Assert.AreEqual(1.0, complete!.Coverage);
        Assert.HasCount(1, await kv.Keys("canopy/"));
        Assert.EndsWith("(cached)", cached!.Source);
        Assert.HasCount(requests, whole.Handler.Calls);
    }

    /// What:  each invalid cell takes the value of a valid cell at the smallest 4-neighbour distance.
    /// Why:   holes are filled from far away.
    /// ELI18: An empty cell copies the nearest full cell.
    [TestMethod]
    [TestCategory("Canopy")]
    public void FillInvalidNearest_ScatteredCells_CopiesTheNearest()
    {
        // Arrange
        const int nx = 37, ny = 23;
        var valid = new byte[nx * ny];
        var f = Enumerable.Repeat(-1f, nx * ny).ToArray();
        uint seed = 12345;
        for (int k = 0; k < valid.Length; k++)
        {
            seed = unchecked(seed * 1103515245 + 12345);
            if (seed / 4294967296.0 < 0.04)
            {
                valid[k] = 1;
                f[k] = k;
            }
        }
        var g = (float[])f.Clone();
        static int Distance(int a, int b) => Math.Abs(a % nx - b % nx) + Math.Abs(a / nx - b / nx);

        // Act
        Canopy.FillInvalidNearest(nx, ny, valid, [f, g]);

        // Assert
        var sources = Enumerable.Range(0, valid.Length).Where(q => valid[q] != 0).ToArray();
        for (int k = 0; k < f.Length; k++)
        {
            int source = (int)f[k];
            Assert.IsGreaterThanOrEqualTo(0, source);
            Assert.AreEqual(f[k], g[k]);
            Assert.AreEqual(1, valid[source]);
            Assert.AreEqual(sources.Min(q => Distance(k, q)), Distance(k, source));
        }
    }

    /// What:  a million cells with one valid cell fill in under a second.
    /// Why:   the search becomes quadratic and freezes the program.
    /// ELI18: The fill stays fast on a very large map.
    [TestMethod]
    [TestCategory("Canopy")]
    public void FillInvalidNearest_MillionCells_IsFast()
    {
        // Arrange
        const int n = 1000;
        var valid = new byte[n * n];
        valid[123 * n + 456] = 1;
        var f = new float[n * n];
        f[123 * n + 456] = 7;
        var watch = Stopwatch.StartNew();

        // Act
        Canopy.FillInvalidNearest(n, n, valid, [f]);

        // Assert
        Assert.IsLessThan(1000, watch.ElapsedMilliseconds);
        Assert.AreEqual((7f, 7f, (byte)0), (f[0], f[n * n - 1], valid[0]));
    }

    // ── A false canopy service: an uncompressed 8-bit GeoTIFF in Web Mercator with strips of one row ──

    private const double MercR = 6378137;
    private const double ChmRes = 2 * Math.PI * MercR / (1 << 25);

    private static (float P90, double Mean, float Cover) Quadrant(double x, double y)
    {
        if (x > 0 && y > 0) return (30, 20, 1); // north-east: columns of 10 m and 30 m
        if (x <= 0 && y > 0) return (0, 0, 0); // north-west: bare
        return x > 0 ? (5, 5, 1) : (1, 1, 0); // south-east regrowth; south-west heath under the 2 m of cover
    }

    private static byte QuadrantPixel(double x, double y, int column)
    {
        if (x > 0 && y > 0) return (byte)(column % 2 != 0 ? 30 : 10);
        if (x <= 0 && y > 0) return 0;
        return (byte)(x > 0 ? 5 : 1);
    }

    private static byte[] StripTiff(int w, int h, byte[] pixels, double minX, double maxY)
    {
        const int entries = 13;
        int off = 8 + 2 + entries * 12 + 4;
        int offsetsAt = off; off += 4 * h;
        int countsAt = off; off += 4 * h;
        int scaleAt = off; off += 24;
        int tieAt = off; off += 48;
        var file = new byte[off + w * h];
        var span = file.AsSpan();
        void U16(int at, int v) => BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(at), (ushort)v);
        void U32(int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(at), v);
        U16(0, 0x4949);
        U16(2, 42);
        U32(4, 8);
        const int shortType = 3, longType = 4, doubleType = 12;
        (int Tag, int Type, int Count, int Value)[] table =
        [
            (256, longType, 1, w), (257, longType, 1, h), (258, shortType, 1, 8), (259, shortType, 1, 1), (262, shortType, 1, 1),
            (273, longType, h, offsetsAt), (277, shortType, 1, 1), (278, longType, 1, 1), (279, longType, h, countsAt),
            (284, shortType, 1, 1), (339, shortType, 1, 1), (33550, doubleType, 3, scaleAt), (33922, doubleType, 6, tieAt),
        ];
        U16(8, entries);
        for (int e = 0; e < table.Length; e++)
        {
            int p = 10 + e * 12;
            U16(p, table[e].Tag);
            U16(p + 2, table[e].Type);
            U32(p + 4, table[e].Count);
            if (table[e].Type == shortType && table[e].Count == 1) U16(p + 8, table[e].Value);
            else U32(p + 8, table[e].Value);
        }
        for (int r = 0; r < h; r++)
        {
            U32(offsetsAt + 4 * r, off + r * w);
            U32(countsAt + 4 * r, w);
        }
        double[] scale = [ChmRes, ChmRes, 0], tie = [0, 0, 0, minX, maxY, 0];
        for (int n = 0; n < 3; n++) BinaryPrimitives.WriteDoubleLittleEndian(span[(scaleAt + 8 * n)..], scale[n]);
        for (int n = 0; n < 6; n++) BinaryPrimitives.WriteDoubleLittleEndian(span[(tieAt + 8 * n)..], tie[n]);
        pixels.CopyTo(file, off);
        return file;
    }

    private sealed class FakeChm
    {
        private int ranges;

        public FakeHandler Handler { get; }
        public int RangeRequests => ranges;

        /// <summary>Covers the grid and a margin, for the addresses <paramref name="serve"/> accepts; 404 for the others.</summary>
        public FakeChm(GridSpec grid, Func<string, bool> serve)
        {
            var projection = new LocalProjection(grid.Origin);
            double half = grid.Nx * grid.CellSize / 2 + 60;
            var sw = projection.ToLatLon(-half, -half);
            var ne = projection.ToLatLon(half, half);
            static double Mx(double lon) => MercR * lon * Math.PI / 180;
            static double My(double lat) => MercR * Math.Log(Math.Tan(Math.PI / 4 + lat * Math.PI / 360));
            double minX = Mx(sw.Lon), maxY = My(ne.Lat);
            int w = (int)Math.Ceiling((Mx(ne.Lon) - minX) / ChmRes);
            int h = (int)Math.Ceiling((maxY - My(sw.Lat)) / ChmRes);
            var pixels = new byte[w * h];
            for (int r = 0; r < h; r++)
            {
                double lat = (2 * Math.Atan(Math.Exp((maxY - (r + 0.5) * ChmRes) / MercR)) - Math.PI / 2) * 180 / Math.PI;
                double y = projection.ToLocal(new LatLon { Lat = lat, Lon = grid.Origin.Lon }).Y;
                for (int c = 0; c < w; c++)
                {
                    double lon = (minX + (c + 0.5) * ChmRes) / MercR * 180 / Math.PI;
                    double x = projection.ToLocal(new LatLon { Lat = grid.Origin.Lat, Lon = lon }).X;
                    pixels[r * w + c] = QuadrantPixel(x, y, c);
                }
            }
            var tiff = StripTiff(w, h, pixels, minX, maxY);
            Handler = FakeHandler.Of(call =>
            {
                if (!serve(call.Url)) return Reply.Text("not found", 404)();
                var m = System.Text.RegularExpressions.Regex.Match(call.Headers.GetValueOrDefault("range") ?? "", @"bytes=(\d+)-(\d+)");
                if (!m.Success) return Reply.Response(tiff);
                Interlocked.Increment(ref ranges);
                int a = int.Parse(m.Groups[1].Value);
                int b = (int)Math.Min(long.Parse(m.Groups[2].Value), tiff.Length - 1);
                return Reply.Response(tiff[a..(b + 1)], 206, ("Content-Range", $"bytes {a}-{b}/{tiff.Length}"), ("Content-Type", "image/tiff"));
            });
        }
    }
}
