// The geographic point and the raster grid. From src/core/geo.ts (LatLon, LocalProjection, bboxAround) and src/core/grid.ts.
namespace Fs.App.Contracts;

public sealed record LatLon(double Lat, double Lon);

/// <summary>k = j * Nx + i, i east, j north. Cell (i, j) has its centre at (X0 + i*CellSize, Y0 + j*CellSize).</summary>
public sealed record GridSpec(int Nx, int Ny, double CellSize, double X0, double Y0, LatLon Origin);

public static class Grids
{
    public static GridSpec MakeGridSpec(LatLon origin, double extentM, double cellSize)
    {
        var n = (int)Math.Max(2, Math.Floor(extentM / cellSize + 0.5));
        var half = (n - 1) * cellSize / 2;
        return new GridSpec(n, n, cellSize, -half, -half, origin);
    }

    /// <summary>Nearest cell index for a local point, or -1 outside the grid.</summary>
    public static int CellAt(GridSpec g, double x, double y)
    {
        var i = (int)Math.Floor((x - g.X0) / g.CellSize + 0.5);
        var j = (int)Math.Floor((y - g.Y0) / g.CellSize + 0.5);
        return i >= 0 && j >= 0 && i < g.Nx && j < g.Ny ? j * g.Nx + i : -1;
    }
}

/// <summary>Local tangent-plane projection about an origin: x metres east, y metres north.</summary>
public sealed class LocalProjection
{
    public const double EarthRadius = 6371008.8;
    private const double Deg = Math.PI / 180;
    private readonly double _kx;
    private readonly double _ky;

    public LocalProjection(LatLon origin)
    {
        Origin = origin;
        _ky = EarthRadius * Deg;
        _kx = EarthRadius * Deg * Math.Cos(origin.Lat * Deg);
    }

    public LatLon Origin { get; }

    public (double X, double Y) ToLocal(LatLon p) => ((p.Lon - Origin.Lon) * _kx, (p.Lat - Origin.Lat) * _ky);

    public LatLon ToLatLon(double x, double y) => new(Origin.Lat + y / _ky, Origin.Lon + x / _kx);
}
