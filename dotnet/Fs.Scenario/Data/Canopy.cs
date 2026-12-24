// src/data/canopy.ts: canopy height and cover from the Meta and WRI 1 m map (bundled rasters, or the remote GeoTIFFs).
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

    public static Task<CanopyResult?> LoadCanopy(GridSpec grid, CanopyOptions? opts = null) => throw new NotImplementedException();
    public static Task<BundledCanopyRaster?> LoadBundledCanopyRaster(string siteId, CancellationToken signal = default, TraceOptions? trace = null) => throw new NotImplementedException();
    public static GridMap MapGrids(GridSpec src, GridSpec dst) => throw new NotImplementedException();
    public static float[] ResampleMapped(GridSpec src, float[] f, GridSpec dst, GridMap m, byte[]? valid = null) => throw new NotImplementedException();
    public static string Quadkey(double lat, double lon, int z) => throw new NotImplementedException();
    public static string RemoteCanopyCacheKey(GridSpec g) => throw new NotImplementedException();
    public static Task<CanopyResult?> LoadRemoteCanopy(GridSpec grid, CanopyOptions? opts = null) => throw new NotImplementedException();
    public static void FillInvalidNearest(GridSpec g, byte[] valid, IReadOnlyList<float[]> fields) => throw new NotImplementedException();
    public static void FillInvalidNearest(int nx, int ny, byte[] valid, IReadOnlyList<float[]> fields) => throw new NotImplementedException();
}
