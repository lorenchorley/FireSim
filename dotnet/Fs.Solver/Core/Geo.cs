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
    private readonly double _kx;
    private readonly double _ky;

    public LocalProjection(LatLon origin)
    {
        Origin = origin.Copy();
        _ky = Geo.EarthRadius * Units.Deg;
        _kx = Geo.EarthRadius * Units.Deg * FsMath.Cos(origin.Lat * Units.Deg);
    }

    public (double X, double Y) ToLocal(LatLon p) => ((p.Lon - Origin.Lon) * _kx, (p.Lat - Origin.Lat) * _ky);

    public LatLon ToLatLon(double x, double y) => new() { Lat = Origin.Lat + y / _ky, Lon = Origin.Lon + x / _kx };
}

public static class Geo
{
    /// <summary>EARTH_RADIUS (m).</summary>
    public const double EarthRadius = 6371008.8;

    /// <summary>Great-circle distance in metres.</summary>
    public static double Haversine(LatLon a, LatLon b)
    {
        double dLat = (b.Lat - a.Lat) * Units.Deg;
        double dLon = (b.Lon - a.Lon) * Units.Deg;
        double s = FsMath.Pow(FsMath.Sin(dLat / 2), 2) + FsMath.Cos(a.Lat * Units.Deg) * FsMath.Cos(b.Lat * Units.Deg) * FsMath.Pow(FsMath.Sin(dLon / 2), 2);
        return 2 * EarthRadius * FsMath.Asin(Math.Min(1, Math.Sqrt(s)));
    }

    // Web-Mercator slippy-map tile maths (used by terrain and imagery tile providers).

    /// <summary>Fractional tile coordinates of a lat/lon at zoom z.</summary>
    public static (double X, double Y) LonLatToTileFrac(double lat, double lon, int z)
    {
        double n = FsMath.Pow(2, z);
        double x = ((lon + 180) / 360) * n;
        double latR = lat * Units.Deg;
        double y = ((1 - FsMath.Log(FsMath.Tan(latR) + 1 / FsMath.Cos(latR)) / Math.PI) / 2) * n;
        return (x, y);
    }

    /// <summary>Lat/lon of the north-west corner of fractional tile coords.</summary>
    public static LatLon TileFracToLonLat(double x, double y, int z)
    {
        double n = FsMath.Pow(2, z);
        double lon = (x / n) * 360 - 180;
        double lat = FsMath.Atan(FsMath.Sinh(Math.PI * (1 - (2 * y) / n))) * Units.Rad;
        return new LatLon { Lat = lat, Lon = lon };
    }

    /// <summary>Ground resolution (m/pixel) of a 256-px Web-Mercator tile pyramid at latitude and zoom.</summary>
    public static double MetresPerPixel(double lat, int z, double tileSize = 256) =>
        (2 * Math.PI * 6378137 * FsMath.Cos(lat * Units.Deg)) / (tileSize * FsMath.Pow(2, z));

    /// <summary>Lat/lon bounding box of a square of side sizeM metres centred on c.</summary>
    public static BBox BboxAround(LatLon c, double sizeM)
    {
        var proj = new LocalProjection(c);
        double h = sizeM / 2;
        LatLon sw = proj.ToLatLon(-h, -h);
        LatLon ne = proj.ToLatLon(h, h);
        return new BBox { South = sw.Lat, West = sw.Lon, North = ne.Lat, East = ne.Lon };
    }
}
