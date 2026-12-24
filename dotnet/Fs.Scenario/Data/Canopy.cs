// src/data/canopy.ts: canopy height and cover from the Meta and WRI 1 m map: the bundled 20 m rasters of the demo sites
// (PNG, R = 90th percentile height, G = mean height, B = cover × 255, row 0 = north), or the remote GeoTIFFs (strips of
// one row, so slow: at most 3 km, rows sampled, results kept).
using System.Globalization;
using Fs.Solver;

namespace Fs.Scenario.Data;

public enum CanopyVia
{
    [Wire("bundled")] Bundled,
    [Wire("pack")] Pack,
    [Wire("remote")] Remote,
    [Wire("remote-cache")] RemoteCache,
}

public sealed class CanopyResult
{
    public required float[] Height { get; set; }
    public required float[] MeanHeight { get; set; }
    public required float[] Cover { get; set; }
    public required byte[] Valid { get; set; }
    public required double Coverage { get; set; }
    public required string Source { get; set; }
    public CanopyVia? Via { get; set; }
    public string? Site { get; set; }
    public double? NativeCellM { get; set; }
    public string[]? CogTiles { get; set; }
    public string? CapturedOn { get; set; }
    public double? StoredAt { get; set; }
}

public sealed class CanopyOptions
{
    public string? DemoSiteId { get; set; }
    public bool AllowRemote { get; set; }
    public CancellationToken Signal { get; set; }
    /// <summary>null is the shared cache.</summary>
    public IKV? Cache { get; set; }
    /// <summary>The TypeScript <c>cache: null</c>.</summary>
    public bool NoCache { get; set; }
    public double? MinCoverage { get; set; }
    public TraceOptions? Trace { get; set; }
}

public sealed class CanopyMeta
{
    public string Id { get; set; } = "";
    public double CellSize { get; set; }
    public double N { get; set; }
    public LatLon? Centre { get; set; }
    public double? Extent { get; set; }
    public string? Source { get; set; }
    public string? Encoding { get; set; }
    public string? CapturedOn { get; set; }
}

public sealed class BundledCanopyRaster
{
    public required GridSpec Grid { get; init; }
    public required float[] Height { get; init; }
    public required float[] MeanHeight { get; init; }
    public required float[] Cover { get; init; }
    public required CanopyMeta Meta { get; init; }
}

/// <summary>Destination cells as fractional source cells (both grids are separable).</summary>
public sealed class GridMap
{
    public required double[] Fi { get; init; }
    public required double[] Fj { get; init; }
    public required double ScaleX { get; init; }
    public required double ScaleY { get; init; }
}

public static class Canopy
{
    public const string ChmSource = "Meta & WRI 1 m canopy height (Tolan et al. 2024, CC BY 4.0)";
    public const double MaxRemoteCanopyExtent = 3000;
    public const double CanopyCoverThreshold = 2;

    /// <summary>A bundled demo raster when one covers the grid, else (when allowed) the remote map; null when nothing is there.</summary>
    public static async Task<CanopyResult?> LoadCanopy(GridSpec grid, CanopyOptions? opts = null)
    {
        opts ??= new CanopyOptions();
        double minCoverage = opts.MinCoverage ?? 0.5;
        foreach (string id in CandidateSites(grid, opts.DemoSiteId))
        {
            try
            {
                var r = await LoadBundledCanopy(grid, id, opts.Signal, opts.Trace).ConfigureAwait(false);
                if (r != null && r.Coverage >= minCoverage) return r;
            }
            catch (Exception e) when (!opts.Signal.IsCancellationRequested)
            {
                Console.Error.WriteLine($"[canopy] bundled canopy for '{id}' failed: {e.Message}");
            }
        }
        if (!opts.AllowRemote) return null;
        return await LoadRemoteCanopy(grid, opts).ConfigureAwait(false);
    }

    // Demo sites whose bundle overlaps the grid: the named one first, then by distance.
    private static List<string> CandidateSites(GridSpec grid, string? preferred)
    {
        double halfX = (grid.Nx * grid.CellSize) / 2;
        double halfY = (grid.Ny * grid.CellSize) / 2;
        var scored = new List<(string Id, double Distance)>();
        foreach (var s in DemoSites.All)
        {
            if (s.Id == preferred) continue;
            double dy = Math.Abs(s.Centre.Lat - grid.Origin.Lat) * 111195;
            double dx = Math.Abs(s.Centre.Lon - grid.Origin.Lon) * 111195 * FsMath.Cos((grid.Origin.Lat * Math.PI) / 180);
            const double reach = DemoSites.DemoExtentM / 2;
            if (dx < reach + halfX && dy < reach + halfY) scored.Add((s.Id, FsMath.Hypot(dx, dy)));
        }
        List<string> ids = string.IsNullOrEmpty(preferred) ? [] : [preferred];
        ids.AddRange(scored.OrderBy(s => s.Distance).Select(s => s.Id));
        return ids;
    }

    // ── Bundled rasters ─────────────────────────────────────────────────────

    /// <summary>The bundled raster of a site on its own grid (j = 0 south), or null when the site has none.</summary>
    public static async Task<BundledCanopyRaster?> LoadBundledCanopyRaster(string siteId, CancellationToken signal = default, TraceOptions? trace = null)
    {
        var meta = await Assets.LoadAssetJson<CanopyMeta>($"demo/{siteId}/canopy.json", signal, trace).ConfigureAwait(false);
        if (meta == null || meta.CellSize == 0 || meta.N == 0 || meta.Centre == null) return null;
        var png = await Assets.LoadAsset($"demo/{siteId}/canopy.png", signal, trace).ConfigureAwait(false);
        if (png == null || !Png.HasSignature(png)) return null;
        var img = Png.Decode(png);
        int ch = img.Channels;
        if (img.Depth != 8 || ch < 3) throw new InvalidDataException($"canopy.png for '{siteId}': expected 8-bit RGB, got {ch}×{img.Depth}-bit");
        var grid = Grid.MakeGridSpec(meta.Centre, meta.Extent ?? meta.N * meta.CellSize, meta.CellSize);
        if (grid.Nx != img.Width || grid.Ny != img.Height)
        {
            // The image size wins; the cell size and centre of the metadata are kept.
            double half = ((img.Width - 1) * meta.CellSize) / 2;
            double halfY = ((img.Height - 1) * meta.CellSize) / 2;
            grid.Nx = img.Width;
            grid.Ny = img.Height;
            grid.X0 = -half;
            grid.Y0 = -halfY;
        }
        int n = grid.Nx * grid.Ny;
        var height = new float[n];
        var meanHeight = new float[n];
        var cover = new float[n];
        var d = img.Data;
        for (int r = 0; r < grid.Ny; r++)
        {
            int j = grid.Ny - 1 - r;
            for (int i = 0; i < grid.Nx; i++)
            {
                int o = (r * grid.Nx + i) * ch;
                int k = j * grid.Nx + i;
                height[k] = d[o];
                meanHeight[k] = d[o + 1];
                cover[k] = (float)(d[o + 2] / 255.0);
            }
        }
        return new BundledCanopyRaster { Grid = grid, Height = height, MeanHeight = meanHeight, Cover = cover, Meta = meta };
    }

    private static async Task<CanopyResult?> LoadBundledCanopy(GridSpec grid, string siteId, CancellationToken signal, TraceOptions? trace)
    {
        var raster = await LoadBundledCanopyRaster(siteId, signal, trace).ConfigureAwait(false);
        if (raster == null) return null;
        var map = MapGrids(raster.Grid, grid);
        var valid = new byte[grid.Nx * grid.Ny];
        var height = ResampleMapped(raster.Grid, raster.Height, grid, map);
        var meanHeight = ResampleMapped(raster.Grid, raster.MeanHeight, grid, map);
        var cover = ResampleMapped(raster.Grid, raster.Cover, grid, map, valid);
        int nValid = 0;
        foreach (byte v in valid) nValid += v;
        double coverage = (double)nValid / valid.Length;
        string how = Math.Abs(raster.Grid.CellSize - grid.CellSize) < 1e-6 ? "at" : $"{(UsesBox(map) ? "area-averaged" : "interpolated")} from";
        string covered = coverage < 0.999 ? $", {Text(FsConv.Round(coverage * 100))}% of area covered" : "";
        string source = $"{raster.Meta.Source ?? ChmSource}; bundled demo '{siteId}' {how} {Text(raster.Meta.CellSize)} m{covered}";
        return new CanopyResult
        {
            Height = height, MeanHeight = meanHeight, Cover = cover, Valid = valid, Coverage = coverage, Source = source,
            Via = CanopyVia.Bundled, Site = siteId, NativeCellM = raster.Meta.CellSize,
            CapturedOn = string.IsNullOrEmpty(raster.Meta.CapturedOn) ? null : raster.Meta.CapturedOn,
        };
    }

    private static string Text(double v) => v.ToString(CultureInfo.InvariantCulture);

    // ── Resampling ──────────────────────────────────────────────────────────

    // Coordinates within 1e-6 cell of a source cell centre are that centre: aligned grids copy values exactly.
    private static double Snap(double v)
    {
        double r = FsConv.Round(v);
        return Math.Abs(v - r) < 1e-6 ? r : v;
    }

    public static GridMap MapGrids(GridSpec src, GridSpec dst)
    {
        var dp = new LocalProjection(dst.Origin);
        var sp = new LocalProjection(src.Origin);
        var fi = new double[dst.Nx];
        var fj = new double[dst.Ny];
        for (int i = 0; i < dst.Nx; i++)
        {
            var ll = dp.ToLatLon(dst.X0 + i * dst.CellSize, 0);
            fi[i] = Snap((sp.ToLocal(new LatLon { Lat = src.Origin.Lat, Lon = ll.Lon }).X - src.X0) / src.CellSize);
        }
        for (int j = 0; j < dst.Ny; j++)
        {
            var ll = dp.ToLatLon(0, dst.Y0 + j * dst.CellSize);
            fj[j] = Snap((sp.ToLocal(new LatLon { Lat = ll.Lat, Lon = src.Origin.Lon }).Y - src.Y0) / src.CellSize);
        }
        double scaleX = dst.Nx > 1 ? Math.Abs(fi[dst.Nx - 1] - fi[0]) / (dst.Nx - 1) : dst.CellSize / src.CellSize;
        double scaleY = dst.Ny > 1 ? Math.Abs(fj[dst.Ny - 1] - fj[0]) / (dst.Ny - 1) : dst.CellSize / src.CellSize;
        return new GridMap { Fi = fi, Fj = fj, ScaleX = scaleX, ScaleY = scaleY };
    }

    // Destination cells larger than this many source cells are area-averaged; smaller ones are interpolated.
    private const double BoxThreshold = 1.25;

    private static bool UsesBox(GridMap m) => m.ScaleX > BoxThreshold || m.ScaleY > BoxThreshold;

    /// <summary>Bilinear when the destination is finer or similar, area average when coarser; the edge is extended.</summary>
    public static float[] ResampleMapped(GridSpec src, float[] f, GridSpec dst, GridMap m, byte[]? valid = null)
    {
        int snx = src.Nx, sny = src.Ny;
        var output = new float[dst.Nx * dst.Ny];
        if (valid != null)
        {
            for (int j = 0; j < dst.Ny; j++)
            {
                bool inJ = m.Fj[j] >= -0.5 && m.Fj[j] <= sny - 0.5;
                for (int i = 0; i < dst.Nx; i++) valid[j * dst.Nx + i] = inJ && m.Fi[i] >= -0.5 && m.Fi[i] <= snx - 0.5 ? (byte)1 : (byte)0;
            }
        }
        if (!UsesBox(m))
        {
            // i1 and j1 are clamped apart so a source one cell wide or tall does not read out of bounds.
            var i0 = new int[dst.Nx];
            var i1 = new int[dst.Nx];
            var tx = new float[dst.Nx];
            for (int i = 0; i < dst.Nx; i++)
            {
                double u = Math.Max(0, Math.Min(snx - 1, m.Fi[i]));
                i0[i] = FsConv.ToInt32(Math.Max(0, Math.Min(snx - 2, Math.Floor(u))));
                i1[i] = Math.Min(snx - 1, i0[i] + 1);
                tx[i] = i1[i] == i0[i] ? 0 : (float)(u - i0[i]);
            }
            for (int j = 0; j < dst.Ny; j++)
            {
                double v = Math.Max(0, Math.Min(sny - 1, m.Fj[j]));
                int j0 = FsConv.ToInt32(Math.Max(0, Math.Min(sny - 2, Math.Floor(v))));
                int j1 = Math.Min(sny - 1, j0 + 1);
                double ty = j1 == j0 ? 0 : v - j0;
                int r0 = j0 * snx;
                int r1 = j1 * snx;
                int row = j * dst.Nx;
                for (int i = 0; i < dst.Nx; i++)
                {
                    int a = i0[i];
                    int b = i1[i];
                    double t = tx[i];
                    double a0 = f[r0 + a], a1 = f[r1 + a];
                    double top = a0 + ((double)f[r0 + b] - a0) * t;
                    double bot = a1 + ((double)f[r1 + b] - a1) * t;
                    output[row + i] = (float)(top + (bot - top) * ty);
                }
            }
            return output;
        }
        // Area average: a horizontal pass into tmp (sny × dst.Nx), then a vertical one.
        var wx = BoxWeights(m.Fi, m.ScaleX, snx);
        var wy = BoxWeights(m.Fj, m.ScaleY, sny);
        var tmp = new float[sny * dst.Nx];
        for (int r = 0; r < sny; r++)
        {
            int srow = r * snx;
            for (int i = 0; i < dst.Nx; i++)
            {
                double acc = 0;
                for (int q = wx.Start[i], e = wx.Start[i + 1]; q < e; q++) acc += (double)f[srow + wx.Index[q]] * wx.Weight[q];
                tmp[r * dst.Nx + i] = (float)acc;
            }
        }
        for (int j = 0; j < dst.Ny; j++)
        {
            int row = j * dst.Nx;
            for (int q = wy.Start[j], e = wy.Start[j + 1]; q < e; q++)
            {
                double w = wy.Weight[q];
                int trow = wy.Index[q] * dst.Nx;
                for (int i = 0; i < dst.Nx; i++) output[row + i] = (float)(output[row + i] + tmp[trow + i] * w);
            }
        }
        return output;
    }

    // Normalised overlap of each destination footprint [c - s/2, c + s/2] with the source cells, packed by row.
    private static (int[] Start, int[] Index, float[] Weight) BoxWeights(double[] centres, double s, int n)
    {
        var start = new int[centres.Length + 1];
        var index = new List<int>();
        var weight = new List<double>();
        double half = s / 2;
        for (int d = 0; d < centres.Length; d++)
        {
            start[d] = index.Count;
            double a = centres[d] - half;
            double b = centres[d] + half;
            // A footprint outside is moved inside, so the edge value is extended.
            if (b < -0.5) (a, b) = (-0.5, -0.5 + s);
            if (a > n - 0.5) (a, b) = (n - 0.5 - s, n - 0.5);
            double c0 = Math.Max(0, Math.Floor(a + 0.5));
            double c1 = Math.Min(n - 1, Math.Floor(b + 0.5));
            double total = 0;
            int first = index.Count;
            for (double c = c0; c <= c1; c++)
            {
                double w = Math.Min(b, c + 0.5) - Math.Max(a, c - 0.5);
                if (w > 0)
                {
                    index.Add(FsConv.ToInt32(c));
                    weight.Add(w);
                    total += w;
                }
            }
            if (total > 0)
            {
                for (int q = first; q < weight.Count; q++) weight[q] = weight[q] / total;
            }
            else
            {
                index.Add(FsConv.ToInt32(Math.Max(0, Math.Min(n - 1, FsConv.Round(centres[d])))));
                weight.Add(1);
            }
        }
        start[centres.Length] = index.Count;
        return (start, index.ToArray(), weight.Select(w => (float)w).ToArray());
    }

    // ── Remote map ──────────────────────────────────────────────────────────

    private const double MercR = 6378137;
    // Native pixel of the tiles (Web Mercator zoom 17 × 256 px): about 1.194 m.
    private const double ChmRes = (2 * Math.PI * MercR) / (1 << 25);
    private const string ChmPath = "/forests/v1/alsgedi_global_v6_float/chm/";
    private const int HistBins = 61; // 0..60 m, as in the bundling script
    // Small blocks: the strip index entries of neighbouring rows share one, so a sampled row costs one request.
    private const int CogBlockSize = 4096;
    private const int CogCacheSize = 512;

    /// <summary>Bing-style quadkey of the tile that holds a point.</summary>
    public static string Quadkey(double lat, double lon, int z)
    {
        double n = FsMath.Pow(2, z);
        int x = FsConv.ToInt32(Math.Floor(((lon + 180) / 360) * n));
        double r = (lat * Math.PI) / 180;
        int y = FsConv.ToInt32(Math.Floor(((1 - FsMath.Log(FsMath.Tan(r) + 1 / FsMath.Cos(r)) / Math.PI) / 2) * n));
        var q = new char[Math.Max(0, z)];
        for (int i = z; i > 0; i--) q[z - i] = (char)('0' + ((x >> (i - 1)) & 1) + (((y >> (i - 1)) & 1) << 1));
        return new string(q);
    }

    private static double MercY(double lat) => MercR * FsMath.Log(FsMath.Tan(Math.PI / 4 + (lat * Math.PI) / 360));
    private static double MercX(double lon) => (MercR * lon * Math.PI) / 180;
    private static double InvMercLat(double my) => ((2 * FsMath.Atan(FsMath.Exp(my / MercR)) - Math.PI / 2) * 180) / Math.PI;

    // The range requests of one file, through Http, with one retry of an error or a server failure.
    private static RangeReader ChmClient(string url, CancellationToken signal, TraceOptions? trace) => async (offset, length, _) =>
    {
        for (int attempt = 0; ; attempt++)
        {
            RawResponse r;
            try
            {
                var headers = new Dictionary<string, string> { ["range"] = $"bytes={offset}-{offset + length - 1}" };
                r = await Http.HttpRequest(url, Ledger.TraceFields(trace, new RequestOptions { Headers = headers, Signal = signal, TimeoutMs = 60_000, Route = false })).ConfigureAwait(false);
            }
            catch (Exception) when (attempt < 1 && !signal.IsCancellationRequested)
            {
                continue;
            }
            if (r.Status >= 500 && attempt < 1) continue;
            if (r.Status is < 200 or >= 300) throw new IOException("Error fetching data.");
            if (r.Status != 206) throw new IOException("Server responded with full file");
            long? total = null;
            if (r.Headers.TryGetValue("content-range", out string? range) && long.TryParse(range[(range.LastIndexOf('/') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out long t) && t > 0) total = t;
            return (r.Data, total);
        }
    };

    private sealed class RemoteCanopyRecord
    {
        public float[] Height { get; set; } = [];
        public float[] MeanHeight { get; set; } = [];
        public float[] Cover { get; set; } = [];
        public byte[] Valid { get; set; } = [];
        public string Source { get; set; } = "";
        /// <summary>false when a file could not be read: a partial result is not kept.</summary>
        public bool Complete { get; set; }
        public double? StoredAt { get; set; }
        public double? NativeCellM { get; set; }
        public string[]? CogTiles { get; set; }
    }

    /// <summary>The key under which the remote result for exactly this grid is kept.</summary>
    public static string RemoteCanopyCacheKey(GridSpec g) =>
        $"canopy/chm/{JsFormat.ToFixed(g.Origin.Lat, 5)},{JsFormat.ToFixed(g.Origin.Lon, 5)}/{g.Nx}x{g.Ny}@{Text(g.CellSize)}/{JsFormat.ToFixed(g.X0, 1)},{JsFormat.ToFixed(g.Y0, 1)}";

    private static double Size(RemoteCanopyRecord r) => r.Height.Length * 4.0 + r.MeanHeight.Length * 4.0 + r.Cover.Length * 4.0 + r.Valid.Length;

    /// <summary>Canopy of the grid from the remote map (slow, at most 3 km). null on failure or too large an area.</summary>
    public static async Task<CanopyResult?> LoadRemoteCanopy(GridSpec grid, CanopyOptions? opts = null)
    {
        opts ??= new CanopyOptions();
        double extentX = grid.Nx * grid.CellSize;
        double extentY = grid.Ny * grid.CellSize;
        if (Math.Max(extentX, extentY) > MaxRemoteCanopyExtent + 1e-6)
        {
            Console.Error.WriteLine($"[canopy] remote canopy limited to {Text(MaxRemoteCanopyExtent / 1000)} km areas (requested {JsFormat.ToFixed(Math.Max(extentX, extentY) / 1000, 1)} km)");
            return null;
        }
        var kv = opts.NoCache ? null : opts.Cache ?? Data.Cache.OpenCache();
        string key = RemoteCanopyCacheKey(grid);
        if (kv != null)
        {
            double t0 = opts.Trace?.Ledger?.Now() ?? 0;
            RemoteCanopyRecord? hit = null;
            try
            {
                hit = await kv.Get<RemoteCanopyRecord>(key).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // an entry that cannot be read is no entry
            }
            if (hit != null)
            {
                Ledger.TraceRead(opts.Trace, LedgerSource.Cache, new LedgerWhere { Host = "dataforgood-fb-data.s3.amazonaws.com", Path = "/forests/v1/alsgedi_global_v6_float/chm" }, Size(hit),
                    new TraceReadExtra { CachedAt = hit.StoredAt is > 0 ? hit.StoredAt : null, At = t0, DurationMs = opts.Trace?.Ledger is { } l ? l.Now() - t0 : 0 });
                var cached = Finish(hit.Height, hit.MeanHeight, hit.Cover, hit.Valid, $"{hit.Source} (cached)");
                if (cached != null)
                {
                    cached.Via = CanopyVia.RemoteCache;
                    cached.NativeCellM = hit.NativeCellM ?? Math.Max(grid.CellSize, 10);
                    cached.StoredAt = hit.StoredAt is > 0 ? hit.StoredAt : null;
                    cached.CogTiles = hit.CogTiles;
                }
                return cached;
            }
        }
        Console.Error.WriteLine("[canopy] reading remote canopy COGs: this is slow (1-row strips, one request per sampled row)");
        try
        {
            var rec = await ReadRemote(grid, opts.Signal, opts.Trace).ConfigureAwait(false);
            if (rec == null) return null;
            rec.StoredAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            // Only complete results are kept: a file that failed for a while must not leave a hole offline for ever.
            if (kv != null && rec.Complete)
            {
                bool written = true;
                try
                {
                    await kv.Put(key, rec).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    written = false;
                }
                if (written) opts.Trace?.Ledger?.Stored(opts.Trace.Tag ?? "other", Size(rec));
            }
            var r = Finish(rec.Height, rec.MeanHeight, rec.Cover, rec.Valid, rec.Source);
            if (r != null)
            {
                r.Via = CanopyVia.Remote;
                r.NativeCellM = rec.NativeCellM ?? Math.Max(grid.CellSize, 10);
                r.CogTiles = rec.CogTiles ?? [];
            }
            return r;
        }
        catch (Exception e) when (!opts.Signal.IsCancellationRequested)
        {
            Console.Error.WriteLine($"[canopy] remote canopy failed: {e.Message}");
            return null;
        }
    }

    private static CanopyResult? Finish(float[] height, float[] meanHeight, float[] cover, byte[] valid, string source)
    {
        int n = 0;
        foreach (byte v in valid) n += v;
        if (n == 0) return null;
        return new CanopyResult { Height = height, MeanHeight = meanHeight, Cover = cover, Valid = valid, Coverage = (double)n / valid.Length, Source = source };
    }

    private sealed record Accumulators(ushort[] Hist, double[] Sum, uint[] Cnt, uint[] Cov);

    private static async Task<RemoteCanopyRecord?> ReadRemote(GridSpec grid, CancellationToken signal, TraceOptions? trace)
    {
        // Aggregated on a working grid of 10 m or more (61 bins per cell), then resampled.
        double workCell = Math.Max(grid.CellSize, 10);
        int wnx = FsConv.ToInt32(Math.Max(1, FsConv.Round((grid.Nx * grid.CellSize) / workCell)));
        int wny = FsConv.ToInt32(Math.Max(1, FsConv.Round((grid.Ny * grid.CellSize) / workCell)));
        double left = grid.X0 - grid.CellSize / 2;
        double bottom = grid.Y0 - grid.CellSize / 2;
        var work = new GridSpec { Nx = wnx, Ny = wny, CellSize = workCell, X0 = left + workCell / 2, Y0 = bottom + workCell / 2, Origin = grid.Origin };
        var proj = new LocalProjection(grid.Origin);
        var sw = proj.ToLatLon(left, bottom);
        var ne = proj.ToLatLon(left + wnx * workCell, bottom + wny * workCell);

        int nCells = wnx * wny;
        var acc = new Accumulators(new ushort[nCells * HistBins], new double[nCells], new uint[nCells], new uint[nCells]);

        var qks = new[] { Quadkey(ne.Lat, sw.Lon, 9), Quadkey(ne.Lat, ne.Lon, 9), Quadkey(sw.Lat, sw.Lon, 9), Quadkey(sw.Lat, ne.Lon, 9) }.Distinct().ToArray();
        long read = 0;
        int failed = 0;
        foreach (string qk in qks)
        {
            string url = Http.ServiceUrl(ServiceId.Chm, $"{ChmPath}{qk}.tif");
            TiffImage img;
            try
            {
                var source = new BlockSource(ChmClient(url, signal, trace), CogBlockSize, CogCacheSize);
                img = await TiffImage.Open(source, signal).ConfigureAwait(false);
            }
            catch (Exception e) when (!signal.IsCancellationRequested)
            {
                Console.Error.WriteLine($"[canopy] CHM tile {qk} unavailable: {e.Message}");
                failed++;
                continue;
            }
            read += await AggregateTile(img, work, proj, sw, ne, acc, signal).ConfigureAwait(false);
        }
        if (read == 0) return null;

        var height = new float[nCells];
        var meanHeight = new float[nCells];
        var cover = new float[nCells];
        var validW = new byte[nCells];
        for (int k = 0; k < nCells; k++)
        {
            uint c = acc.Cnt[k];
            if (c == 0) continue;
            validW[k] = 1;
            double target = c * 0.9;
            double sum = 0;
            int p90 = HistBins - 1;
            for (int h = 0; h < HistBins; h++)
            {
                sum += acc.Hist[k * HistBins + h];
                if (sum >= target)
                {
                    p90 = h;
                    break;
                }
            }
            height[k] = p90;
            meanHeight[k] = (float)(acc.Sum[k] / c);
            cover[k] = (float)((double)acc.Cov[k] / c);
        }
        FillInvalidNearest(work, validW, [height, meanHeight, cover]);

        string description = $"{ChmSource}; remote COG {string.Join(',', qks)}, aggregated at {Text(workCell)} m";
        RemoteCanopyRecord Record(float[] h, float[] m, float[] c, byte[] v) => new()
        {
            Height = h, MeanHeight = m, Cover = c, Valid = v, Source = description, Complete = failed == 0, NativeCellM = workCell, CogTiles = qks,
        };
        if (work.Nx == grid.Nx && work.Ny == grid.Ny && Math.Abs(work.CellSize - grid.CellSize) < 1e-9) return Record(height, meanHeight, cover, validW);
        var map = MapGrids(work, grid);
        var validF = new float[nCells];
        for (int k = 0; k < nCells; k++) validF[k] = validW[k];
        var vr = ResampleMapped(work, validF, grid, map);
        var valid = new byte[grid.Nx * grid.Ny];
        for (int k = 0; k < valid.Length; k++) valid[k] = vr[k] >= 0.5 ? (byte)1 : (byte)0;
        return Record(ResampleMapped(work, height, grid, map), ResampleMapped(work, meanHeight, grid, map), ResampleMapped(work, cover, grid, map), valid);
    }

    // Adds the rows of one file that fall in the box to the cells; gives the number of pixels read.
    private static async Task<long> AggregateTile(TiffImage img, GridSpec work, LocalProjection proj, LatLon sw, LatLon ne, Accumulators acc, CancellationToken signal)
    {
        double minX = img.BoundingBox[0], minY = img.BoundingBox[1], maxX = img.BoundingBox[2], maxY = img.BoundingBox[3];
        double resX = Math.Abs(img.ResolutionX);
        double resY = Math.Abs(img.ResolutionY);
        if (!(resX > 0)) resX = ChmRes;
        if (!(resY > 0)) resY = ChmRes;
        double mx0 = MercX(sw.Lon);
        double mx1 = MercX(ne.Lon);
        double my0 = MercY(sw.Lat);
        double my1 = MercY(ne.Lat);
        double px0 = Math.Max(0, Math.Floor((Math.Max(mx0, minX) - minX) / resX));
        double px1 = Math.Min(img.Width, Math.Ceiling((Math.Min(mx1, maxX) - minX) / resX));
        double py0 = Math.Max(0, Math.Floor((maxY - Math.Min(my1, maxY)) / resY));
        double py1 = Math.Min(img.Height, Math.Ceiling((maxY - Math.Max(my0, minY)) / resY));
        if (px1 <= px0 || py1 <= py0) return 0;
        int x0 = FsConv.ToInt32(px0), x1 = FsConv.ToInt32(px1), y0 = FsConv.ToInt32(py0), y1 = FsConv.ToInt32(py1);
        int w = x1 - x0;

        // Column → column of the work grid (-1 outside).
        var colCell = new int[w];
        double left = work.X0 - work.CellSize / 2;
        double bottom = work.Y0 - work.CellSize / 2;
        for (int c = 0; c < w; c++)
        {
            double lon = ((minX + (x0 + c + 0.5) * resX) / MercR) * (180 / Math.PI);
            double x = proj.ToLocal(new LatLon { Lat = work.Origin.Lat, Lon = lon }).X;
            double i = Math.Floor((x - left) / work.CellSize);
            colCell[c] = i >= 0 && i < work.Nx ? FsConv.ToInt32(i) : -1;
        }

        // Strips of one row: every step-th row (about 4 per work cell), to limit requests. Blocks: all of them.
        int rowsPerBlock = img.TileHeight;
        int step = rowsPerBlock == 1 ? FsConv.ToInt32(Math.Max(1, Math.Floor(work.CellSize / (4 * resY)))) : 1;
        int chunk = rowsPerBlock == 1 ? 1 : Math.Max(rowsPerBlock, 64);
        var starts = new List<int>();
        for (int r = y0; r < y1; r += rowsPerBlock == 1 ? step : chunk) starts.Add(r);

        long pixels = 0;
        void Add(int r, double[] band)
        {
            int rEnd = rowsPerBlock == 1 ? r + 1 : Math.Min(y1, r + chunk);
            for (int yy = r; yy < rEnd; yy++)
            {
                double lat = InvMercLat(maxY - (yy + 0.5) * resY);
                double y = proj.ToLocal(new LatLon { Lat = lat, Lon = work.Origin.Lon }).Y;
                double j = Math.Floor((y - bottom) / work.CellSize);
                if (j < 0 || j >= work.Ny) continue;
                int @base = (yy - r) * w;
                int rowK = FsConv.ToInt32(j) * work.Nx;
                for (int c = 0; c < w; c++)
                {
                    int i = colCell[c];
                    if (i < 0) continue;
                    double h = band[@base + c];
                    if (!(h >= 0 && h <= 120)) continue; // no data, or not believable
                    int k = rowK + i;
                    int bin = FsConv.ToInt32(Math.Min(HistBins - 1, FsConv.Round(h)));
                    int hk = k * HistBins + bin;
                    if (acc.Hist[hk] < 65535) acc.Hist[hk]++;
                    acc.Sum[k] += h;
                    acc.Cnt[k]++;
                    if (h >= CanopyCoverThreshold) acc.Cov[k]++;
                    pixels++;
                }
            }
        }

        // 8 row reads at a time hide the delay of each request; the rows are added in their order, so the sums are the same.
        var pending = new Queue<(int Row, Task<double[]> Band)>();
        int next = 0;
        while (next < starts.Count || pending.Count > 0)
        {
            while (next < starts.Count && pending.Count < 8)
            {
                int r = starts[next++];
                pending.Enqueue((r, img.ReadWindow(x0, r, x1, rowsPerBlock == 1 ? r + 1 : Math.Min(y1, r + chunk), signal)));
            }
            var (row, task) = pending.Dequeue();
            try
            {
                Add(row, await task.ConfigureAwait(false));
            }
            catch
            {
                foreach (var (_, other) in pending) _ = other.ContinueWith(t => t.Exception, TaskScheduler.Default);
                throw;
            }
        }
        return pixels;
    }

    public static void FillInvalidNearest(GridSpec g, byte[] valid, IReadOnlyList<float[]> fields) => FillInvalidNearest(g.Nx, g.Ny, valid, fields);

    /// <summary>Fills each cell that is not valid from the nearest valid one (4 neighbours), by a breadth-first search.</summary>
    public static void FillInvalidNearest(int nx, int ny, byte[] valid, IReadOnlyList<float[]> fields)
    {
        int n = nx * ny;
        var known = (byte[])valid.Clone();
        var queue = new int[n];
        int head = 0, tail = 0;
        for (int k = 0; k < n; k++)
            if (known[k] != 0) queue[tail++] = k;
        if (tail == 0 || tail == n) return;
        int nf = fields.Count;
        while (head < tail)
        {
            int k = queue[head++];
            int i = k % nx;
            for (int q = 0; q < 4; q++)
            {
                int nb;
                if (q == 0) nb = i > 0 ? k - 1 : -1;
                else if (q == 1) nb = i < nx - 1 ? k + 1 : -1;
                else if (q == 2) nb = k >= nx ? k - nx : -1;
                else nb = k < n - nx ? k + nx : -1;
                if (nb < 0 || known[nb] != 0) continue;
                known[nb] = 1;
                for (int f = 0; f < nf; f++) fields[f][nb] = fields[f][k];
                queue[tail++] = nb;
            }
        }
    }
}
