// src/data/demoRasters.ts: the bundled layers of the demo sites (5 m elevation model, imagery, fire history, vegetation).
// Rasters: square of side "extent" on the site, row 0 = north, the cells of makeGridSpec(centre, extent, cell).
using System.Text.Json;

namespace Fs.Scenario.Data;

public sealed class DemoRasterMeta
{
    public string Id { get; set; } = "";
    public double CellSize { get; set; }
    public double N { get; set; }
    public LatLon? Centre { get; set; }
    public double Extent { get; set; }
    public string Source { get; set; } = "";
    public string Attribution { get; set; } = "";
    public string? Encoding { get; set; }
    public double? MinElevation { get; set; }
    public double? MaxElevation { get; set; }
    public string? CapturedOn { get; set; }
    public double? NodataCount { get; set; }
}

public sealed record DemoDemMeta(DemoRasterMeta Meta, int JsonBytes);
public sealed record DemoRasterBytes(int Png, int Json);
public sealed record DemoDem(GridSpec Grid, float[] Elevation, DemoRasterMeta Meta, DemoRasterBytes Bytes);
public sealed record DemoElevationHit(float[] Elevation, string Source, string SiteId, DemoRasterMeta Meta, DemoRasterBytes Bytes);
public sealed record DemoImageryInfo(string Url, DemoRasterMeta Meta);
/// <summary>Pixel window of an image; row 0 is north.</summary>
public sealed record ImageryWindowRect(double Sx, double Sy, double Sw, double Sh);

public static class DemoRasters
{
    public const string Dem5mSource = "NSW Spatial Services 5 m elevation model (NSW_5M_Elevation, © Spatial Services NSW, CC BY 4.0)";
    public const string LidarDemSource = Dem5mSource;

    public static GridSpec DemoRasterGrid(DemoRasterMeta meta) => Grid.MakeGridSpec(meta.Centre!, meta.Extent, meta.CellSize);

    public static async Task<DemoDemMeta?> LoadDemoDemMeta(string siteId, CancellationToken signal = default, TraceOptions? trace = null)
    {
        var bytes = await Assets.LoadAsset($"demo/{siteId}/dem5m.json", signal, trace).ConfigureAwait(false);
        var meta = bytes == null ? null : Assets.Parse<DemoRasterMeta>(bytes);
        if (meta == null || meta.CellSize == 0 || meta.N == 0 || meta.Centre == null) return null;
        return new DemoDemMeta(meta, bytes!.Length);
    }

    public static async Task<DemoDem?> LoadDemoDem(string siteId, CancellationToken signal = default, TraceOptions? trace = null, DemoDemMeta? pre = null)
    {
        var m = pre ?? await LoadDemoDemMeta(siteId, signal, trace).ConfigureAwait(false);
        if (m == null) return null;
        var meta = m.Meta;
        var png = await Assets.LoadAsset($"demo/{siteId}/dem5m.png", signal, trace).ConfigureAwait(false);
        if (png == null || !Png.HasSignature(png)) return null;
        var img = Png.Decode(png);
        int ch = img.Channels;
        if (img.Depth != 8 || ch < 3) throw new InvalidDataException($"dem5m.png for '{siteId}': expected 8-bit RGB, got {ch}×{img.Depth}-bit");
        var grid = DemoRasterGrid(meta);
        if (grid.Nx != img.Width || grid.Ny != img.Height) throw new InvalidDataException($"dem5m.png for '{siteId}': {img.Width}×{img.Height} does not match metadata n={JsText(meta.N)}");
        var elevation = new float[grid.Nx * grid.Ny];
        var d = img.Data;
        for (int r = 0; r < grid.Ny; r++)
        {
            int j = grid.Ny - 1 - r;
            for (int i = 0; i < grid.Nx; i++)
            {
                int o = (r * grid.Nx + i) * ch;
                elevation[j * grid.Nx + i] = (float)(d[o] * 256.0 + d[o + 1] + d[o + 2] / 256.0 - 32768);
            }
        }
        return new DemoDem(grid, elevation, meta, new DemoRasterBytes(png.Length, m.JsonBytes));
    }

    private static string JsText(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>true when every cell centre of the grid is in the raster (half a source cell of tolerance).</summary>
    public static bool RasterCovers(DemoRasterMeta meta, GridSpec grid)
    {
        var src = DemoRasterGrid(meta);
        var m = Canopy.MapGrids(src, grid);
        double lo = -0.5;
        double hiX = src.Nx - 0.5;
        double hiY = src.Ny - 0.5;
        return m.Fi[0] >= lo && m.Fi[grid.Nx - 1] <= hiX && m.Fj[0] >= lo && m.Fj[grid.Ny - 1] <= hiY;
    }

    /// <summary>Elevation on the grid from the 5 m model of the first site that covers it, or null.</summary>
    public static async Task<DemoElevationHit?> LoadDemoElevation(GridSpec grid, IReadOnlyList<string> siteIds, CancellationToken signal = default, TraceOptions? trace = null)
    {
        foreach (string id in siteIds)
        {
            // Coverage is decided from the metadata first: a site that does not cover costs a few hundred bytes, not the image.
            DemoDemMeta? pre;
            try
            {
                pre = await LoadDemoDemMeta(id, signal, trace).ConfigureAwait(false);
            }
            catch (Exception)
            {
                pre = null;
            }
            if (pre == null || !RasterCovers(pre.Meta, grid)) continue;
            DemoDem? dem;
            try
            {
                dem = await LoadDemoDem(id, signal, trace, pre).ConfigureAwait(false);
            }
            catch (Exception)
            {
                dem = null;
            }
            if (dem == null || !RasterCovers(dem.Meta, grid)) continue;
            var elevation = Canopy.ResampleMapped(dem.Grid, dem.Elevation, grid, Canopy.MapGrids(dem.Grid, grid));
            return new DemoElevationHit(elevation, $"{Dem5mSource}; bundled demo '{id}' at {JsText(dem.Meta.CellSize)} m", id, dem.Meta, dem.Bytes);
        }
        return null;
    }

    public static async Task<DemoImageryInfo?> LoadDemoImageryInfo(string siteId, CancellationToken signal = default, TraceOptions? trace = null)
    {
        var meta = await Assets.LoadAssetJson<DemoRasterMeta>($"demo/{siteId}/imagery.json", signal, trace).ConfigureAwait(false);
        if (meta == null || meta.CellSize == 0 || meta.N == 0) return null;
        return new DemoImageryInfo($"{Assets.ResolveAssetBase()}demo/{siteId}/imagery.jpg", meta);
    }

    /// <summary>The JPEG of a site's imagery (the screen decodes it), or null.</summary>
    public static Task<byte[]?> LoadDemoImageryBytes(string siteId, CancellationToken signal = default) => Assets.LoadAsset($"demo/{siteId}/imagery.jpg", signal);

    /// <summary>Pixel window of a bundled image that covers the whole domain of the grid (cell edges).</summary>
    public static ImageryWindowRect ImageryWindow(DemoRasterMeta meta, GridSpec grid)
    {
        var src = new LocalProjection(meta.Centre!);
        var dst = new LocalProjection(grid.Origin);
        double h = grid.CellSize / 2;
        double west = dst.ToLatLon(grid.X0 - h, 0).Lon;
        double east = dst.ToLatLon(grid.X0 + (grid.Nx - 1) * grid.CellSize + h, 0).Lon;
        double south = dst.ToLatLon(0, grid.Y0 - h).Lat;
        double north = dst.ToLatLon(0, grid.Y0 + (grid.Ny - 1) * grid.CellSize + h).Lat;
        double half = meta.Extent / 2;
        double Px(double lon) => (src.ToLocal(new LatLon { Lat = meta.Centre!.Lat, Lon = lon }).X + half) / meta.CellSize;
        double Py(double lat) => (half - src.ToLocal(new LatLon { Lat = lat, Lon = meta.Centre!.Lon }).Y) / meta.CellSize;
        double sx = Px(west);
        double sy = Py(north);
        return new ImageryWindowRect(sx, sy, Px(east) - sx, Py(south) - sy);
    }

    /// <summary>The GeoJSON document as read (the parsers of Fs.Solver.Fuel take it).</summary>
    public static Task<JsonElement?> LoadDemoFireHistoryGeoJson(string siteId, CancellationToken signal = default, TraceOptions? trace = null) =>
        Assets.LoadAssetJson($"demo/{siteId}/fire-history.geojson", signal, trace);

    public static Task<JsonElement?> LoadDemoVegetationGeoJson(string siteId, CancellationToken signal = default, TraceOptions? trace = null) =>
        Assets.LoadAssetJson($"demo/{siteId}/vegetation.geojson", signal, trace);
}
