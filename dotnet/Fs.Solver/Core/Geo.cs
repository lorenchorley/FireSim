// src/core/geo.ts: local projection, distances and web-map tiles.
namespace Fs.Solver.Core;

public sealed class LatLon
{
    public required double Lat { get; set; }
    public required double Lon { get; set; }
    public LatLon Copy() => (LatLon)MemberwiseClone();
}

public sealed class BBox
{
    public required double South { get; set; }
    public required double West { get; set; }
    public required double North { get; set; }
    public required double East { get; set; }
}

public sealed class TileXYZ
{
    public required int X { get; set; }
    public required int Y { get; set; }
    public required int Z { get; set; }
}

public sealed class LocalProjection
{
    public LatLon Origin { get; }

    public LocalProjection(LatLon origin) => throw new NotImplementedException();

    public (double X, double Y) ToLocal(LatLon p) => throw new NotImplementedException();
    public LatLon ToLatLon(double x, double y) => throw new NotImplementedException();
}

public static class Geo
{
    /// <summary>EARTH_RADIUS (m).</summary>
    public const double EarthRadius = 6371008.8;

    public static double Haversine(LatLon a, LatLon b) => throw new NotImplementedException();
    public static (double X, double Y) LonLatToTileFrac(double lat, double lon, int z) => throw new NotImplementedException();
    public static LatLon TileFracToLonLat(double x, double y, int z) => throw new NotImplementedException();
    public static double MetresPerPixel(double lat, int z, double tileSize = 256) => throw new NotImplementedException();
    public static BBox BboxAround(LatLon c, double sizeM) => throw new NotImplementedException();
}
