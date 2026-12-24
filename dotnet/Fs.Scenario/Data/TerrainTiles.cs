// src/data/terrainTiles.ts: elevation from the AWS Terrain Tiles (Terrarium PNG: h = R × 256 + G + B / 256 − 32768 m).
// Each tile comes from the bundle, an area pack, the cache or the network, in that order; a source that does not decode
// gives way to the next one. The mosaic is sampled on the local grid by bilinear interpolation.
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using Fs.Solver;

namespace Fs.Scenario.Data;

public sealed class DecodedTerrarium
{
    public required int Width { get; init; }
    public required int Height { get; init; }
    /// <summary>Metres, row 0 = north.</summary>
    public required float[] Elevation { get; init; }
    public int? NoData { get; init; }
}

public sealed class ElevationRequest
{
    public required LatLon Centre { get; set; }
    public required double Extent { get; set; }
    public required double CellSize { get; set; }
    public string? DemoSiteId { get; set; }
    public double? Zoom { get; set; }
    public CancellationToken Signal { get; set; }
    /// <summary>null is the shared cache.</summary>
    public IKV? Cache { get; set; }
    /// <summary>The TypeScript <c>cache: null</c>: neither cache nor area packs.</summary>
    public bool NoCache { get; set; }
    public bool Offline { get; set; }
    public Action<int, int>? OnProgress { get; set; }
    public bool Lidar { get; set; } = true;
    public TraceOptions? Trace { get; set; }
    public ElevationRequest Copy() => (ElevationRequest)MemberwiseClone();
}

public enum TileOrigin
{
    [Wire("bundled")] Bundled,
    [Wire("pack")] Pack,
    [Wire("network")] Network,
    [Wire("cache")] Cache,
    [Wire("stale")] Stale,
}

public sealed class TileOrigins
{
    public int Bundled { get; set; }
    public int Pack { get; set; }
    public int Cache { get; set; }
    public int Network { get; set; }
    public int Stale { get; set; }
}

public sealed class ElevationResult
{
    public required GridSpec Grid { get; set; }
    /// <summary>Metres above sea level, row-major, row 0 = south.</summary>
    public required float[] Elevation { get; set; }
    public required string Source { get; set; }
    public required int Zoom { get; set; }
    public required int Tiles { get; set; }
    public required int SeaOrNoDataCells { get; set; }
    public TileOrigins? Origins { get; set; }
    public List<string>? Sites { get; set; }
    public List<string>? Packs { get; set; }
    public double? OldestCachedAt { get; set; }
    public int? DegradedFrom { get; set; }
}

/// <summary>A tile of a request, with its address and its cache key.</summary>
public sealed record TerrariumTile(int Z, int X, int Y, string Url, string Key);

public sealed class ElevationUnavailableError : Exception
{
    public ElevationUnavailableError(IReadOnlyList<TileXYZ> missing, IReadOnlyList<Exception> causes)
        : base($"Elevation unavailable for {missing.Count} tile(s): {string.Join(", ", missing.Select(t => $"{t.Z}/{t.X}/{t.Y}"))}")
    {
        Missing = missing;
        Causes = causes;
    }

    public IReadOnlyList<TileXYZ> Missing { get; }
    public IReadOnlyList<Exception> Causes { get; }
}

public static class TerrainTiles
{
    public const int TerrariumTileSize = 256;
    public const int TerrariumMaxZoom = 15;
    public const string TerrariumSource = "AWS Terrain Tiles (Terrarium, SRTM 1″ ≈ 30 m)";

    private const int MaxTiles = 100; // about 26 MB of mosaic: a guard against a huge request
    private const double NoDataBelow = -100; // no data, or deep sea

    public static DecodedTerrarium DecodeTerrarium(byte[] png, double? noData = null)
    {
        double fill = noData ?? 0;
        if (!Png.HasSignature(png)) throw new InvalidDataException("decodeTerrarium: not a PNG");
        var img = Png.Decode(png);
        var data = img.Data;
        int channels = img.Channels;
        if (img.Palette != null)
        {
            data = Png.ConvertIndexedToRgb(img);
            channels = img.Palette.Length > 0 ? img.Palette[0].Length : 3;
        }
        if (img.Depth != 8 && img.Palette == null) throw new InvalidDataException($"decodeTerrarium: unsupported bit depth {img.Depth}");
        if (channels < 3) throw new InvalidDataException($"decodeTerrarium: expected RGB(A), got {channels} channel(s)");
        int n = img.Width * img.Height;
        var elevation = new float[n];
        int none = 0;
        for (int p = 0, o = 0; p < n; p++, o += channels)
        {
            double h = data[o] * 256.0 + data[o + 1] + data[o + 2] / 256.0 - 32768;
            if (h < NoDataBelow)
            {
                elevation[p] = (float)fill;
                none++;
            }
            else elevation[p] = (float)h;
        }
        return new DecodedTerrarium { Width = img.Width, Height = img.Height, Elevation = elevation, NoData = none };
    }

    public static byte[] EncodeTerrariumPixels(float[] elevation)
    {
        var output = new byte[elevation.Length * 3];
        for (int p = 0; p < elevation.Length; p++)
        {
            // 24-bit fixed point of 1/256 m.
            int q = FsConv.ToInt32(Math.Max(0, Math.Min(0xffffff, FsConv.Round((elevation[p] + 32768.0) * 256))));
            output[p * 3] = unchecked((byte)(q >>> 16));
            output[p * 3 + 1] = unchecked((byte)(q >>> 8));
            output[p * 3 + 2] = unchecked((byte)q);
        }
        return output;
    }

    public static int DefaultElevationZoom(double cellSize) => cellSize >= 20 ? 13 : 14;

    public static string TerrariumTileUrl(int z, int x, int y) => Http.ServiceUrl(ServiceId.Terrarium, $"/terrarium/{z}/{x}/{y}.png");

    public static string TerrariumTileKey(TileXYZ t) => $"terrarium/{t.Z}/{t.X}/{t.Y}";

    // Mercator pixel coordinates of each column and row (0 = centre of the first pixel of the mosaic) and the tiles that
    // hold them. Longitude depends on the column only and latitude on the row only.
    private sealed record SamplePlan(int Z, int Tx0, int Ty0, int TilesX, int TilesY, double[] U, double[] V);

    private static SamplePlan PlanSampling(GridSpec grid, int z)
    {
        var proj = new LocalProjection(grid.Origin);
        const int s = TerrariumTileSize;
        double worldPx = s * FsMath.Pow(2, z);
        var u = new double[grid.Nx];
        var v = new double[grid.Ny];
        double uMin = double.PositiveInfinity, uMax = double.NegativeInfinity, vMin = double.PositiveInfinity, vMax = double.NegativeInfinity;
        for (int i = 0; i < grid.Nx; i++)
        {
            var ll = proj.ToLatLon(grid.X0 + i * grid.CellSize, 0);
            u[i] = Geo.LonLatToTileFrac(grid.Origin.Lat, ll.Lon, z).X * s - 0.5;
            if (u[i] < uMin) uMin = u[i];
            if (u[i] > uMax) uMax = u[i];
        }
        for (int j = 0; j < grid.Ny; j++)
        {
            var ll = proj.ToLatLon(0, grid.Y0 + j * grid.CellSize);
            v[j] = Geo.LonLatToTileFrac(ll.Lat, grid.Origin.Lon, z).Y * s - 0.5;
            if (v[j] < vMin) vMin = v[j];
            if (v[j] > vMax) vMax = v[j];
        }
        double ClampPx(double p) => Math.Max(0, Math.Min(worldPx - 1, p));
        int tx0 = FsConv.ToInt32(Math.Floor(ClampPx(Math.Floor(uMin)) / s));
        int tx1 = FsConv.ToInt32(Math.Floor(ClampPx(Math.Floor(uMax) + 1) / s));
        int ty0 = FsConv.ToInt32(Math.Floor(ClampPx(Math.Floor(vMin)) / s));
        int ty1 = FsConv.ToInt32(Math.Floor(ClampPx(Math.Floor(vMax) + 1) / s));
        for (int i = 0; i < grid.Nx; i++) u[i] = u[i] - tx0 * s;
        for (int j = 0; j < grid.Ny; j++) v[j] = v[j] - ty0 * s;
        return new SamplePlan(z, tx0, ty0, tx1 - tx0 + 1, ty1 - ty0 + 1, u, v);
    }

    private static int ResolveZoom(double cellSize, double? zoom)
    {
        double z = FsConv.Round(zoom ?? DefaultElevationZoom(cellSize));
        return FsConv.ToInt32(Math.Max(0, Math.Min(TerrariumMaxZoom, z)));
    }

    /// <summary>The tiles of a request (to fetch them before going offline). Reads centre, extent, cell size and zoom.</summary>
    public static List<TerrariumTile> ElevationTilesFor(ElevationRequest req)
    {
        var grid = Grid.MakeGridSpec(req.Centre, req.Extent, req.CellSize);
        var plan = PlanSampling(grid, ResolveZoom(req.CellSize, req.Zoom));
        var tiles = new List<TerrariumTile>();
        for (int ty = 0; ty < plan.TilesY; ty++)
            for (int tx = 0; tx < plan.TilesX; tx++)
            {
                var t = new TileXYZ { Z = plan.Z, X = plan.Tx0 + tx, Y = plan.Ty0 + ty };
                tiles.Add(new TerrariumTile(t.Z, t.X, t.Y, TerrariumTileUrl(t.Z, t.X, t.Y), TerrariumTileKey(t)));
            }
        return tiles;
    }

    // ── Bundled demo tiles ──────────────────────────────────────────────────

    private sealed class DemoManifest
    {
        public string? Id { get; set; }
        public double Zoom { get; set; }
        public double[][]? Tiles { get; set; }
    }

    private static readonly ConcurrentDictionary<string, Task<HashSet<string>?>> manifestCache = new();

    // The "z/x/y" bundled for a site (kept once read), or null when it has no manifest.
    private static async Task<HashSet<string>?> DemoTileSet(string siteId, CancellationToken signal, TraceOptions? trace)
    {
        static async Task<HashSet<string>?> Load(string siteId, CancellationToken signal, TraceOptions? trace)
        {
            var m = await Assets.LoadAssetJson<DemoManifest>($"demo/{siteId}/manifest.json", signal, trace).ConfigureAwait(false);
            if (m?.Tiles == null) return null;
            return m.Tiles.Select(t => string.Create(CultureInfo.InvariantCulture, $"{m.Zoom}/{t[0]}/{t[1]}")).ToHashSet(StringComparer.Ordinal);
        }

        var load = manifestCache.GetOrAdd(siteId, static (id, state) => Load(id, state.signal, state.trace), (signal, trace));
        try
        {
            return await load.ConfigureAwait(false);
        }
        catch
        {
            manifestCache.TryRemove(siteId, out _); // a failure caused by an abort is not kept
            throw;
        }
    }

    public static void ClearDemoManifestCache() => manifestCache.Clear();

    private static bool SquaresOverlap(LatLon a, double sideA, LatLon b, double sideB)
    {
        double reach = (sideA + sideB) / 2;
        double dy = Math.Abs(a.Lat - b.Lat) * 111195;
        double dx = Math.Abs(a.Lon - b.Lon) * 111195 * FsMath.Cos((b.Lat * Math.PI) / 180);
        return dx < reach && dy < reach;
    }

    private static List<string> CandidateDemoSites(LatLon centre, double extent, string? preferred)
    {
        List<string> ids = string.IsNullOrEmpty(preferred) ? [] : [preferred];
        foreach (var s in DemoSites.All)
            if (s.Id != preferred && SquaresOverlap(s.Centre, DemoSites.DemoExtentM, centre, extent)) ids.Add(s.Id);
        return ids;
    }

    private static async Task<(byte[] Bytes, string Site)?> LoadDemoTile(List<string> sites, TileXYZ t, CancellationToken signal, TraceOptions? trace)
    {
        string key = $"{t.Z}/{t.X}/{t.Y}";
        foreach (string site in sites)
        {
            var set = await DemoTileSet(site, signal, trace).ConfigureAwait(false);
            if (set != null && !set.Contains(key)) continue; // not bundled: no request
            var bytes = await Assets.LoadAsset($"demo/{site}/terrarium/{key}.png", signal, trace).ConfigureAwait(false);
            if (bytes != null && Png.HasSignature(bytes)) return (bytes, site);
        }
        return null;
    }

    // ── Area packs ──────────────────────────────────────────────────────────

    private sealed record PackRef(string Id, string Name, HashSet<string> Tiles);

    // Packs that overlap the request and hold tiles, newest first. Never throws.
    private static async Task<List<PackRef>> TilePacks(IKV kv, LatLon centre, double extent)
    {
        try
        {
            var found = new List<PackRef>();
            foreach (var m in await Data.Cache.ListAreaPacks(kv).ConfigureAwait(false))
            {
                if (!SquaresOverlap(m.Centre, m.Extent, centre, extent)) continue;
                var tiles = m.ItemNames.Where(n => n.StartsWith("terrarium/", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
                if (tiles.Count > 0) found.Add(new PackRef(m.Id, m.Name, tiles));
            }
            return found;
        }
        catch (Exception)
        {
            return [];
        }
    }

    // The bytes of a pack item: a byte or typed array, or a cache record { v } copied into the pack.
    private static byte[]? ItemBytes(object? v)
    {
        switch (v)
        {
            case byte[] b: return b;
            case Array a when a.GetType().GetElementType() is { IsPrimitive: true }: return Http.ToArrayBuffer(a);
            case JsonElement { ValueKind: JsonValueKind.Object } e:
                foreach (var p in e.EnumerateObject())
                {
                    if (!p.Name.Equals("v", StringComparison.OrdinalIgnoreCase)) continue;
                    if (p.Value.ValueKind == JsonValueKind.String && p.Value.TryGetBytesFromBase64(out var bytes)) return bytes;
                    return ItemBytes(p.Value);
                }
                return null;
            default: return null;
        }
    }

    private static async Task<(byte[] Bytes, string Pack)?> LoadPackTile(IKV kv, List<PackRef> packs, string key, TraceOptions? trace)
    {
        foreach (var p in packs)
        {
            if (!p.Tiles.Contains(key)) continue;
            byte[]? bytes;
            try
            {
                bytes = ItemBytes(await Data.Cache.LoadAreaPackItem<object>(p.Id, key, kv, trace).ConfigureAwait(false));
            }
            catch (Exception)
            {
                bytes = null;
            }
            if (bytes != null && Png.HasSignature(bytes)) return (bytes, p.Name);
        }
        return null;
    }

    // ── Loading ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Elevation of the square on the grid of makeGridSpec. <see cref="ElevationUnavailableError"/> when tiles are
    /// missing: the caller can then use synthetic terrain.
    /// </summary>
    public static async Task<ElevationResult> LoadElevation(ElevationRequest req)
    {
        req.Signal.ThrowIfCancellationRequested();
        // A bundled 5 m model that covers the whole square comes first (demo sites, offline).
        if (req.Lidar)
        {
            var grid = Grid.MakeGridSpec(req.Centre, req.Extent, req.CellSize);
            var hit = await DemoRasters.LoadDemoElevation(grid, CandidateDemoSites(req.Centre, req.Extent, req.DemoSiteId), req.Signal, req.Trace).ConfigureAwait(false);
            if (hit != null) return new ElevationResult { Grid = grid, Elevation = hit.Elevation, Source = hit.Source, Zoom = 0, Tiles = 0, SeaOrNoDataCells = 0 };
        }
        int z = ResolveZoom(req.CellSize, req.Zoom);
        try
        {
            return await LoadElevationAtZoom(req, z).ConfigureAwait(false);
        }
        catch (ElevationUnavailableError e) when (req.Zoom == null && z > DemoSites.DemoTileZoom && !req.Signal.IsCancellationRequested)
        {
            // Bundled and earlier stored tiles exist at zoom 13 only: better those than nothing (SRTM is 30 m anyway).
            try
            {
                var r = await LoadElevationAtZoom(req, DemoSites.DemoTileZoom).ConfigureAwait(false);
                r.Source = $"{r.Source} (zoom {z} unavailable)";
                r.DegradedFrom = z;
                return r;
            }
            catch (Exception) when (!req.Signal.IsCancellationRequested)
            {
                ExceptionDispatchInfo.Throw(e);
                throw;
            }
        }
    }

    private sealed class Outcome
    {
        public TileOrigin? Origin;
        public string? Site;
        public string? Pack;
        public double? CachedAt;
        public readonly List<Exception> Causes = [];
    }

    private static async Task<ElevationResult> LoadElevationAtZoom(ElevationRequest req, int z)
    {
        var grid = Grid.MakeGridSpec(req.Centre, req.Extent, req.CellSize);
        var plan = PlanSampling(grid, z);
        if ((long)plan.TilesX * plan.TilesY > MaxTiles)
            throw new ArgumentOutOfRangeException(null, $"loadElevation: {(long)plan.TilesX * plan.TilesY} tiles needed at zoom {z} (max {MaxTiles}); use a larger cell size or lower zoom");
        const int s = TerrariumTileSize;
        int mw = plan.TilesX * s;
        int mh = plan.TilesY * s;
        var mosaic = new float[mw * mh];
        var sites = CandidateDemoSites(req.Centre, req.Extent, req.DemoSiteId);
        var kv = req.NoCache ? null : req.Cache ?? Data.Cache.OpenCache();

        var tiles = new List<TileXYZ>();
        for (int ty = 0; ty < plan.TilesY; ty++)
            for (int tx = 0; tx < plan.TilesX; tx++) tiles.Add(new TileXYZ { Z = z, X = plan.Tx0 + tx, Y = plan.Ty0 + ty });

        var packs = kv != null ? await TilePacks(kv, req.Centre, req.Extent).ConfigureAwait(false) : [];
        var outcomes = new Outcome[tiles.Count];
        int done = 0;
        var progress = new Lock();

        async Task GetTile(int index)
        {
            var t = tiles[index];
            var outcome = outcomes[index] = new Outcome();
            string key = TerrariumTileKey(t);
            // Into the mosaic; false (the cause noted) when the bytes are not a tile. No data stays NaN for the sampler.
            bool Place(byte[] bytes)
            {
                try
                {
                    Blit(DecodeTerrarium(bytes, double.NaN), mosaic, mw, (t.X - plan.Tx0) * s, (t.Y - plan.Ty0) * s);
                    return true;
                }
                catch (Exception e)
                {
                    outcome.Causes.Add(e);
                    return false;
                }
            }

            // 1. Bundled with the application.
            if (await LoadDemoTile(sites, t, req.Signal, req.Trace).ConfigureAwait(false) is { } demo && Place(demo.Bytes))
                (outcome.Origin, outcome.Site) = (TileOrigin.Bundled, demo.Site);
            // 2. Area packs.
            if (outcome.Origin == null && kv != null && packs.Count > 0
                && await LoadPackTile(kv, packs, key, req.Trace).ConfigureAwait(false) is { } packed && Place(packed.Bytes))
                (outcome.Origin, outcome.Pack) = (TileOrigin.Pack, packed.Pack);
            // 3 and 4. Cache, then network.
            if (outcome.Origin == null)
            {
                try
                {
                    string url = TerrariumTileUrl(t.Z, t.X, t.Y);
                    if (kv != null)
                    {
                        for (int pass = 0; pass < 2 && outcome.Origin == null; pass++)
                        {
                            var options = Ledger.TraceFields(req.Trace, new CachedFetchOptions { Kv = kv, Signal = req.Signal });
                            var r = await Data.Cache.CachedFetch<byte[]>(url, key, req.Offline ? OfflineFetch : FetchTilePng, options, CachePolicy.CacheFirst).ConfigureAwait(false);
                            if (Place(r.Data))
                            {
                                outcome.Origin = r.From switch { CacheOrigin.Network => TileOrigin.Network, CacheOrigin.Cache => TileOrigin.Cache, _ => TileOrigin.Stale };
                                if (r.From != CacheOrigin.Network) outcome.CachedAt = r.FetchedAt;
                            }
                            else
                            {
                                if (r.From == CacheOrigin.Network) break; // a fresh download that does not decode
                                // A broken stored copy would be served for ever: dropped, then the network is tried.
                                try
                                {
                                    await kv.Del(key).ConfigureAwait(false);
                                }
                                catch (Exception)
                                {
                                    // it stays
                                }
                                if (req.Offline) break;
                            }
                        }
                    }
                    else if (!req.Offline && Place(await FetchTilePng(url, Ledger.TraceFields(req.Trace, new RequestOptions { Signal = req.Signal })).ConfigureAwait(false)))
                    {
                        outcome.Origin = TileOrigin.Network;
                    }
                }
                catch (Exception e) when (!req.Signal.IsCancellationRequested)
                {
                    outcome.Causes.Add(e);
                }
            }
            lock (progress) req.OnProgress?.Invoke(++done, tiles.Count);
        }

        int next = -1;
        async Task Worker()
        {
            for (int i = Interlocked.Increment(ref next); i < tiles.Count; i = Interlocked.Increment(ref next)) await GetTile(i).ConfigureAwait(false);
        }
        var workers = new List<Task>();
        for (int w = 0; w < Math.Min(6, tiles.Count); w++) workers.Add(Worker());
        await Task.WhenAll(workers).ConfigureAwait(false);
        req.Signal.ThrowIfCancellationRequested();

        // Put together in the order of the tiles, whatever order they arrived in.
        var origins = new TileOrigins();
        List<string> usedSites = [], usedPacks = [];
        double? oldestCached = null;
        var missing = new List<TileXYZ>();
        var causes = new List<Exception>();
        for (int i = 0; i < tiles.Count; i++)
        {
            var o = outcomes[i];
            causes.AddRange(o.Causes);
            switch (o.Origin)
            {
                case TileOrigin.Bundled: origins.Bundled++; break;
                case TileOrigin.Pack: origins.Pack++; break;
                case TileOrigin.Cache: origins.Cache++; break;
                case TileOrigin.Network: origins.Network++; break;
                case TileOrigin.Stale: origins.Stale++; break;
                default: missing.Add(tiles[i]); break;
            }
            if (o.Site != null && !usedSites.Contains(o.Site)) usedSites.Add(o.Site);
            if (o.Pack != null && !usedPacks.Contains(o.Pack)) usedPacks.Add(o.Pack);
            if (o.CachedAt is double at) oldestCached = oldestCached is double old ? Math.Min(old, at) : at;
        }
        if (missing.Count > 0) throw new ElevationUnavailableError(missing, causes);

        var (elevation, clamped) = SampleMosaic(grid, plan, mosaic, mw, mh);
        var parts = new List<string>();
        if (origins.Bundled > 0) parts.Add($"{origins.Bundled} bundled{(usedSites.Count > 0 ? $" ({string.Join(", ", usedSites)})" : "")}");
        if (origins.Pack > 0) parts.Add($"{origins.Pack} from area pack{(usedPacks.Count > 1 ? "s" : "")} {string.Join(", ", usedPacks.Select(n => $"'{n}'"))}");
        if (origins.Cache > 0) parts.Add($"{origins.Cache} cached");
        if (origins.Stale > 0) parts.Add($"{origins.Stale} cached (stale)");
        if (origins.Network > 0) parts.Add($"{origins.Network} downloaded");
        string source = $"{TerrariumSource}, zoom {z}, {tiles.Count} tile{(tiles.Count == 1 ? "" : "s")}: {string.Join(", ", parts)}";
        return new ElevationResult
        {
            Grid = grid, Elevation = elevation, Source = source, Zoom = z, Tiles = tiles.Count, SeaOrNoDataCells = clamped,
            Origins = origins, Sites = usedSites, Packs = usedPacks, OldestCachedAt = oldestCached,
        };
    }

    private static Task<byte[]> OfflineFetch(string url, RequestOptions opts) => Task.FromException<byte[]>(new IOException("offline: tile not cached"));

    // What is not a PNG (an HTML error page) is refused, so it is never stored.
    private static async Task<byte[]> FetchTilePng(string url, RequestOptions opts)
    {
        var buf = await Http.FetchBinary(url, opts).ConfigureAwait(false);
        if (!Png.HasSignature(buf)) throw new HttpError(HttpErrorKind.Parse, url, $"Not a PNG tile: {url}", 200);
        return buf;
    }

    private static void Blit(DecodedTerrarium tile, float[] mosaic, int mw, int ox, int oy)
    {
        if (tile.Width != TerrariumTileSize || tile.Height != TerrariumTileSize) throw new InvalidDataException($"Unexpected tile size {tile.Width}×{tile.Height}");
        for (int r = 0; r < tile.Height; r++) Array.Copy(tile.Elevation, r * tile.Width, mosaic, (oy + r) * mw + ox, tile.Width);
    }

    private static (float[] Elevation, int Clamped) SampleMosaic(GridSpec grid, SamplePlan plan, float[] mosaic, int mw, int mh)
    {
        int nx = grid.Nx, ny = grid.Ny;
        var output = new float[nx * ny];
        var c0 = new int[nx];
        var wx = new float[nx];
        for (int i = 0; i < nx; i++)
        {
            double u = Math.Max(0, Math.Min(mw - 1.000001, plan.U[i]));
            c0[i] = FsConv.ToInt32(Math.Floor(u));
            wx[i] = (float)(u - c0[i]);
        }
        int clamped = 0;
        for (int j = 0; j < ny; j++)
        {
            double v = Math.Max(0, Math.Min(mh - 1.000001, plan.V[j]));
            int r0 = FsConv.ToInt32(Math.Floor(v));
            double wy = v - r0;
            int top = r0 * mw;
            int bot = top + mw;
            int row = j * nx;
            for (int i = 0; i < nx; i++)
            {
                int c = c0[i];
                double tx = wx[i];
                double a = mosaic[top + c];
                double b = mosaic[top + c + 1];
                double d = mosaic[bot + c];
                double e = mosaic[bot + c + 1];
                double h = (a + (b - a) * tx) * (1 - wy) + (d + (e - d) * tx) * wy;
                if (!(h >= 0))
                {
                    // NaN: a neighbour has no data. The valid ones only, so a single hole does not fall to sea level.
                    if (double.IsNaN(h)) h = BilinearValid(a, b, d, e, tx, wy);
                    // Sea, or no data at all: the models need a real surface.
                    if (!(h >= 0))
                    {
                        h = 0;
                        clamped++;
                    }
                }
                output[row + i] = (float)h;
            }
        }
        return (output, clamped);
    }

    // Over the corners that have data (a, b upper row; c, d lower), the weights made whole again.
    private static double BilinearValid(double a, double b, double c, double d, double tx, double ty)
    {
        double wa = (1 - tx) * (1 - ty);
        double wb = tx * (1 - ty);
        double wc = (1 - tx) * ty;
        double wd = tx * ty;
        double s = 0, w = 0, sum = 0;
        int n = 0;
        if (!double.IsNaN(a)) { s += a * wa; w += wa; sum += a; n++; }
        if (!double.IsNaN(b)) { s += b * wb; w += wb; sum += b; n++; }
        if (!double.IsNaN(c)) { s += c * wc; w += wc; sum += c; n++; }
        if (!double.IsNaN(d)) { s += d * wd; w += wd; sum += d; n++; }
        return w > 1e-6 ? s / w : n > 0 ? sum / n : double.NaN;
    }
}
