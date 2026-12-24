// src/data/terrainTiles.ts: elevation from the AWS Terrain Tiles (Terrarium PNG), from the bundle, area packs, the cache or the network.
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
    public ElevationUnavailableError(IReadOnlyList<TileXYZ> missing, IReadOnlyList<Exception> causes) => throw new NotImplementedException();
    public IReadOnlyList<TileXYZ> Missing { get; }
    public IReadOnlyList<Exception> Causes { get; }
}

public static class TerrainTiles
{
    public const int TerrariumTileSize = 256;
    public const int TerrariumMaxZoom = 15;
    public const string TerrariumSource = "AWS Terrain Tiles (Terrarium, SRTM 1″ ≈ 30 m)";

    public static DecodedTerrarium DecodeTerrarium(byte[] png, double? noData = null) => throw new NotImplementedException();
    public static byte[] EncodeTerrariumPixels(float[] elevation) => throw new NotImplementedException();
    public static int DefaultElevationZoom(double cellSize) => throw new NotImplementedException();
    public static string TerrariumTileUrl(int z, int x, int y) => throw new NotImplementedException();
    public static string TerrariumTileKey(TileXYZ t) => throw new NotImplementedException();
    public static List<TerrariumTile> ElevationTilesFor(ElevationRequest req) => throw new NotImplementedException();
    public static void ClearDemoManifestCache() => throw new NotImplementedException();
    public static Task<ElevationResult> LoadElevation(ElevationRequest req) => throw new NotImplementedException();
}
