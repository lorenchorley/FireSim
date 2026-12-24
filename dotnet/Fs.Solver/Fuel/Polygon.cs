// src/fuel/polygon.ts: projected rings, the scanline rasteriser and point in rings.
namespace Fs.Solver.Fuel;

public sealed class Lattice
{
    public required double X0 { get; set; }
    public required double Y0 { get; set; }
    public required double Step { get; set; }
    public required int Nx { get; set; }
    public required int Ny { get; set; }
}

public delegate void SpanFn(int j, int i0, int i1);

/// <summary>A <c>LocalRings</c> is a <c>double[][]</c> (x, y pairs, flat).</summary>
public static class Polygon
{
    public static Lattice CellCentreLattice(GridSpec g) => throw new NotImplementedException();
    public static Lattice SubPointLattice(GridSpec g, int s) => throw new NotImplementedException();
    public static double[][] ProjectRings(IReadOnlyList<(double X, double Y)[]> rings, LocalProjection proj, int minPoints = 3) => throw new NotImplementedException();
    public static (double MinX, double MinY, double MaxX, double MaxY) RingsBounds(double[][] rings) => throw new NotImplementedException();
    public static bool PointInRings(double x, double y, double[][] rings) => throw new NotImplementedException();
}

public sealed class ScanlineRasteriser
{
    public int Rasterise(double[][] rings, Lattice lat, SpanFn fill) => throw new NotImplementedException();
}
