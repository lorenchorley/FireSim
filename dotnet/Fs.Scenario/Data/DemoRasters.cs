// src/data/demoRasters.ts: the bundled layers of the demo sites (5 m elevation model, imagery, fire history, vegetation).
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

    public static GridSpec DemoRasterGrid(DemoRasterMeta meta) => throw new NotImplementedException();
    public static Task<DemoDemMeta?> LoadDemoDemMeta(string siteId, CancellationToken signal = default, TraceOptions? trace = null) => throw new NotImplementedException();
    public static Task<DemoDem?> LoadDemoDem(string siteId, CancellationToken signal = default, TraceOptions? trace = null, DemoDemMeta? pre = null) => throw new NotImplementedException();
    public static bool RasterCovers(DemoRasterMeta meta, GridSpec grid) => throw new NotImplementedException();
    public static Task<DemoElevationHit?> LoadDemoElevation(GridSpec grid, IReadOnlyList<string> siteIds, CancellationToken signal = default, TraceOptions? trace = null) => throw new NotImplementedException();
    public static Task<DemoImageryInfo?> LoadDemoImageryInfo(string siteId, CancellationToken signal = default, TraceOptions? trace = null) => throw new NotImplementedException();
    public static Task<byte[]?> LoadDemoImageryBytes(string siteId, CancellationToken signal = default) => throw new NotImplementedException();
    public static ImageryWindowRect ImageryWindow(DemoRasterMeta meta, GridSpec grid) => throw new NotImplementedException();
    /// <summary>The GeoJSON document as read (the parsers of Fs.Solver.Fuel take it).</summary>
    public static Task<JsonElement?> LoadDemoFireHistoryGeoJson(string siteId, CancellationToken signal = default, TraceOptions? trace = null) => throw new NotImplementedException();
    public static Task<JsonElement?> LoadDemoVegetationGeoJson(string siteId, CancellationToken signal = default, TraceOptions? trace = null) => throw new NotImplementedException();
}
