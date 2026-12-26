// src/scenario/terrain.ts: the 10 m elevation model of an area with its fallbacks, and the fire-grid terrain made from it.
using System.Text.Json;
using Fs.Scenario.Data;
using Fs.Solver.Terrain;
using Terrain = Fs.Solver.Core.Terrain;

namespace Fs.Scenario;

public sealed class HiResDem
{
    public required GridSpec Grid { get; set; }
    public required float[] Elevation { get; set; }
    public required string Source { get; set; }
}

public enum TerrainOrigin
{
    [Wire("lidar")] Lidar,
    [Wire("pack")] Pack,
    [Wire("tiles")] Tiles,
    [Wire("synthetic")] Synthetic,
}

public sealed class LidarInfo
{
    public required DemoRasterMeta Meta { get; set; }
    public required double PngBytes { get; set; }
    public required double JsonBytes { get; set; }
    /// <summary>"serviceCopyright" of dem5m.json: the data layer's metadata does not carry it.</summary>
    public string? ServiceCopyright { get; set; }
}

public sealed class TilesInfo
{
    public required int Zoom { get; set; }
    public required int Tiles { get; set; }
    public required int SeaOrNoDataCells { get; set; }
    public TileOrigins? Origins { get; set; }
    public List<string>? Sites { get; set; }
    public List<string>? Packs { get; set; }
    public double? OldestCachedAt { get; set; }
    public int? DegradedFrom { get; set; }
}

/// <summary>Where the elevations came from, for the 'terrain' data set record.</summary>
public sealed class TerrainInfo
{
    public LidarInfo? Lidar { get; set; }
    public TilesInfo? Tiles { get; set; }
    public string? PackName { get; set; }
    public string? PackSource { get; set; }
    public string? SyntheticKind { get; set; }
    public string? SyntheticReason { get; set; }
    /// <summary>Wall time of the whole chain (ms).</summary>
    public required double DurationMs { get; set; }
    /// <summary>Sources tried before the one used.</summary>
    public required List<string> Skipped { get; set; }
}

public sealed class HiResResult
{
    public required HiResDem Dem { get; set; }
    public required TerrainOrigin Origin { get; set; }
    public required List<string> Warnings { get; set; }
    public string? SiteId { get; set; }
    public required TerrainInfo Info { get; set; }
}

public sealed class HiResRequest
{
    public required LatLon Centre { get; set; }
    public required double Extent { get; set; }
    public string? DemoSiteId { get; set; }
    public required bool Online { get; set; }
    public CancellationToken Signal { get; set; }
    public IKV? Kv { get; set; }
    public Action<double, string>? OnProgress { get; set; }
    public DatasetLedger? Ledger { get; set; }
}

public static class HiResTerrain
{
    public const string TerrainTag = "terrain";

    /// <summary>Slope (deg) of a DEM by central differences (one-sided at the edges).</summary>
    public static float[] SlopeDegOf(GridSpec g, float[] z, float[]? result = null)
    {
        int nx = g.Nx, ny = g.Ny;
        double h = g.CellSize;
        float[] slope = result ?? new float[nx * ny];
        for (int j = 0; j < ny; j++)
        {
            int jd = j > 0 ? j - 1 : j;
            int ju = j < ny - 1 ? j + 1 : j;
            double dyInv = 1 / (h * (ju - jd));
            for (int i = 0; i < nx; i++)
            {
                int il = i > 0 ? i - 1 : i;
                int ir = i < nx - 1 ? i + 1 : i;
                double dx = ((double)z[j * nx + ir] - z[j * nx + il]) / (h * (ir - il));
                double dy = ((double)z[ju * nx + i] - z[jd * nx + i]) * dyInv;
                slope[j * nx + i] = (float)(FsMath.Atan(Math.Sqrt(dx * dx + dy * dy)) * Units.Rad);
            }
        }
        return slope;
    }

    /// <summary>fireCell / hiResCell; throws unless it is an integer of at least 1.</summary>
    public static int BlockFactor(double hiCell, double fireCell)
    {
        double b = FsConv.Round(fireCell / hiCell);
        if (b < 1 || Math.Abs(b * hiCell - fireCell) > 1e-6)
            throw new ArgumentOutOfRangeException(null, $"Fire cell {Js.Str(fireCell)} m is not a multiple of the {Js.Str(hiCell)} m DEM cell");
        return FsConv.ToInt32(b);
    }

    /// <summary>Fire-grid terrain: b×b block average, derived layers, and the slope statistics of the sub-cells.</summary>
    public static Terrain FireTerrainFromHiRes(HiResDem hi, double fireCell)
    {
        GridSpec src = hi.Grid;
        int b = BlockFactor(src.CellSize, fireCell);
        int nx = src.Nx / b;
        int ny = src.Ny / b;
        if (nx < 2 || ny < 2) throw new ArgumentOutOfRangeException(null, "fireTerrainFromHiRes: domain too small");
        var grid = new GridSpec
        {
            Nx = nx,
            Ny = ny,
            CellSize = fireCell,
            X0 = src.X0 + (b - 1) * src.CellSize / 2,
            Y0 = src.Y0 + (b - 1) * src.CellSize / 2,
            Origin = src.Origin.Copy(),
        };
        int n = nx * ny;
        var z = new float[n];
        var p90 = new float[n];
        var cliff = new float[n];
        float[] s10 = SlopeDegOf(src, hi.Elevation);
        int bb = b * b;
        var vals = new float[bb];
        double inv = 1.0 / bb;
        double pos = ScenarioParams.SlopePercentile * (bb - 1);
        int pLo = FsConv.ToInt32(Math.Floor(pos));
        int pHi = Math.Min(bb - 1, pLo + 1);
        double pw = pos - pLo;
        double cliffDeg = ScenarioParams.CliffSlopeDeg;
        float[] e = hi.Elevation;
        int snx = src.Nx;
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                double s = 0;
                int c = 0;
                int nc = 0;
                for (int bj = 0; bj < b; bj++)
                {
                    int row = (j * b + bj) * snx + i * b;
                    for (int bi = 0; bi < b; bi++)
                    {
                        int kk = row + bi;
                        s += e[kk];
                        float sl = s10[kk];
                        if (sl > cliffDeg) nc++;
                        // Insertion sort into vals[0..c].
                        int q = c++;
                        while (q > 0 && vals[q - 1] > sl)
                        {
                            vals[q] = vals[q - 1];
                            q--;
                        }
                        vals[q] = sl;
                    }
                }
                int k = j * nx + i;
                z[k] = (float)(s * inv);
                p90[k] = (float)(vals[pLo] + ((double)vals[pHi] - vals[pLo]) * pw);
                cliff[k] = (float)(nc * inv);
            }
        }
        Terrain t = Analysis.BuildTerrain(grid, z, $"{hi.Source} (block-averaged {Js.Str(b)}×{Js.Str(b)} to {Js.Str(fireCell)} m)");
        t.SlopeP90Deg = p90;
        t.CliffFraction = cliff;
        return t;
    }

    /// <summary>Median of a field (copy and sort; no NaN).</summary>
    public static double MedianOf(ReadOnlySpan<float> f)
    {
        float[] a = f.ToArray();
        Array.Sort(a);
        int n = a.Length;
        if (n == 0) return double.NaN;
        return n % 2 != 0 ? a[(n - 1) >> 1] : 0.5 * ((double)a[n / 2 - 1] + a[n / 2]);
    }

    /// <summary>Bilinear elevation of the fire grid at local (x, y) (m).</summary>
    public static double ElevationAtLocal(Terrain t, double x, double y)
    {
        GridSpec g = t.Grid;
        double fx = Math.Min(g.Nx - 1, Math.Max(0, (x - g.X0) / g.CellSize));
        double fy = Math.Min(g.Ny - 1, Math.Max(0, (y - g.Y0) / g.CellSize));
        int i0 = Math.Min(FsConv.ToInt32(Math.Floor(fx)), g.Nx - 2);
        int j0 = Math.Min(FsConv.ToInt32(Math.Floor(fy)), g.Ny - 2);
        double tx = fx - i0;
        double ty = fy - j0;
        int k = j0 * g.Nx + i0;
        float[] z = t.Elevation;
        return (z[k] * (1 - tx) + z[k + 1] * tx) * (1 - ty) + (z[k + g.Nx] * (1 - tx) + z[k + g.Nx + 1] * tx) * ty;
    }

    /// <summary>Demo sites whose 9 km square holds the centre (the named one first).</summary>
    public static List<string> DemoSitesNear(LatLon centre, string? preferred = null)
    {
        var sites = new List<string>();
        if (!string.IsNullOrEmpty(preferred)) sites.Add(preferred);
        double half = ScenarioParams.DemoExtentM / 2;
        foreach (DemoSite s in DemoSites.All)
        {
            if (s.Id == preferred) continue;
            double dy = Math.Abs(centre.Lat - s.Centre.Lat) * 111195;
            double dx = Math.Abs(centre.Lon - s.Centre.Lon) * 111195 * FsMath.Cos(s.Centre.Lat * Math.PI / 180);
            if (dx < half && dy < half) sites.Add(s.Id);
        }
        return sites;
    }

    /// <summary>The 10 m DEM of the area: bundled LiDAR, area pack, terrain tiles, synthetic.</summary>
    public static async Task<HiResResult> LoadHiResDem(HiResRequest req)
    {
        GridSpec grid = Fs.Solver.Core.Grid.MakeGridSpec(req.Centre, req.Extent, ScenarioParams.HiResCellM);
        var warnings = new List<string>();
        var skipped = new List<string>();
        double Clock() => req.Ledger != null ? req.Ledger.Now() : Build.Now();
        double t0 = Clock();
        TraceOptions? trace = req.Ledger != null ? new TraceOptions { Tag = TerrainTag, Ledger = req.Ledger } : null;
        // 1. Bundled LiDAR (demo sites; works offline).
        List<string> sites = DemoSitesNear(req.Centre, req.DemoSiteId);
        req.OnProgress?.Invoke(0.1, "Reading bundled LiDAR terrain…");
        DemoElevationHit? lidar = null;
        try { lidar = await DemoRasters.LoadDemoElevation(grid, sites, req.Signal, trace); }
        catch (Exception e) when (e is not NotImplementedException) { }
        req.Signal.ThrowIfCancellationRequested();
        if (lidar != null)
        {
            string? copyright = null;
            try
            {
                if (await Assets.LoadAssetJson($"demo/{lidar.SiteId}/dem5m.json", req.Signal) is { ValueKind: JsonValueKind.Object } raw
                    && raw.TryGetProperty("serviceCopyright", out JsonElement c) && c.ValueKind == JsonValueKind.String) copyright = c.GetString();
            }
            catch (Exception e) when (e is not (NotImplementedException or OperationCanceledException)) { }
            return new HiResResult
            {
                Dem = new HiResDem { Grid = grid, Elevation = lidar.Elevation, Source = lidar.Source },
                Origin = TerrainOrigin.Lidar,
                Warnings = warnings,
                SiteId = lidar.SiteId,
                Info = new TerrainInfo { Lidar = new LidarInfo { Meta = lidar.Meta, PngBytes = lidar.Bytes.Png, JsonBytes = lidar.Bytes.Json, ServiceCopyright = copyright }, DurationMs = Clock() - t0, Skipped = skipped },
            };
        }
        skipped.Add(sites.Count > 0 ? "bundled LiDAR does not cover the whole area" : "no bundled LiDAR here");
        // 2. Area pack with a stored 10 m DEM.
        IKV? kv = req.Kv;
        try
        {
            foreach (AreaPackMeta m in await Data.Cache.FindAreaPacks(req.Centre, req.Extent, kv))
            {
                if (!m.ItemNames.Contains("dem10")) continue;
                HiResDem? item = await Data.Cache.LoadAreaPackItem<HiResDem>(m.Id, "dem10", kv, trace);
                if (item?.Grid == null || item.Elevation == null) continue;
                float[] elevation = Canopy.ResampleMapped(item.Grid, item.Elevation, grid, Canopy.MapGrids(item.Grid, grid));
                warnings.Add(Messages.TerrainFromPack(m.Name));
                return new HiResResult
                {
                    Dem = new HiResDem { Grid = grid, Elevation = elevation, Source = $"{item.Source} (area pack '{m.Name}')" },
                    Origin = TerrainOrigin.Pack,
                    Warnings = warnings,
                    Info = new TerrainInfo { PackName = m.Name, PackSource = item.Source, DurationMs = Clock() - t0, Skipped = skipped },
                };
            }
        }
        catch (Exception e) when (e is not (OperationCanceledException or NotImplementedException))
        {
            // No pack store.
        }
        req.Signal.ThrowIfCancellationRequested();
        skipped.Add("no saved area pack with terrain");
        // 3. Terrarium tiles: bundled, area-pack tiles, cache, then the network when online.
        req.OnProgress?.Invoke(0.3, req.Online ? "Downloading terrain tiles…" : "Reading stored terrain tiles…");
        Exception tileError;
        try
        {
            ElevationResult r = await TerrainTiles.LoadElevation(new ElevationRequest
            {
                Centre = req.Centre,
                Extent = req.Extent,
                CellSize = ScenarioParams.HiResCellM,
                Lidar = false,
                Offline = !req.Online,
                Signal = req.Signal,
                DemoSiteId = string.IsNullOrEmpty(req.DemoSiteId) ? null : req.DemoSiteId,
                Cache = kv,
                Trace = trace,
                OnProgress = (d, t) => req.OnProgress?.Invoke(0.3 + 0.6 * d / Math.Max(1, t), $"Terrain tiles {Js.Str(d)}/{Js.Str(t)}"),
            });
            return new HiResResult
            {
                Dem = new HiResDem { Grid = grid, Elevation = r.Elevation, Source = r.Source },
                Origin = TerrainOrigin.Tiles,
                Warnings = warnings,
                Info = new TerrainInfo
                {
                    Tiles = new TilesInfo { Zoom = r.Zoom, Tiles = r.Tiles, SeaOrNoDataCells = r.SeaOrNoDataCells, Origins = r.Origins, Sites = r.Sites, Packs = r.Packs, OldestCachedAt = r.OldestCachedAt, DegradedFrom = r.DegradedFrom },
                    DurationMs = Clock() - t0,
                    Skipped = skipped,
                },
            };
        }
        catch (Exception e) when (e is not NotImplementedException)
        {
            req.Signal.ThrowIfCancellationRequested();
            tileError = e;
            if (!ScenarioParams.SyntheticTerrainFallback) throw;
        }
        // 4. Synthetic terrain, warned prominently.
        warnings.Add(Messages.SyntheticTerrain);
        const string kindName = ScenarioParams.SyntheticTerrainKind;
        SyntheticTerrainKind kind = SyntheticTerrainKind.Escarpment;
        skipped.Add(req.Online ? "terrain tiles could not be downloaded" : "no stored terrain tiles");
        return new HiResResult
        {
            Dem = new HiResDem { Grid = grid, Elevation = Data.SyntheticTerrain.SyntheticElevation(grid, kind, 1), Source = Data.SyntheticTerrain.SyntheticSource(kind) },
            Origin = TerrainOrigin.Synthetic,
            Warnings = warnings,
            Info = new TerrainInfo { SyntheticKind = kindName, SyntheticReason = tileError.Message, DurationMs = Clock() - t0, Skipped = skipped },
        };
    }
}
