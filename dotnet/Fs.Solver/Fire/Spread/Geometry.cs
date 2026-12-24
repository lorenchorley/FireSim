// src/fire/spread/geometry.ts: distances to lines and polygons, the distance transform and connected components.
namespace Fs.Solver.Fire.Spread;

public static class Geometry
{
    public static double DistToSegment(double x, double y, double ax, double ay, double bx, double by) => throw new NotImplementedException();
    public static double DistToPolyline(double x, double y, IReadOnlyList<(double X, double Y)> pts) => throw new NotImplementedException();
    public static bool PointInPolygon(double x, double y, IReadOnlyList<(double X, double Y)> pts) => throw new NotImplementedException();
    public static double SignedDistToPolygon(double x, double y, IReadOnlyList<(double X, double Y)> pts) => throw new NotImplementedException();
    public static double PolylineLength(IReadOnlyList<(double X, double Y)> pts, bool closed = false) => throw new NotImplementedException();
    public static int LabelComponents4(int nx, int ny, int[] cells, int n, Func<int, bool> mask, int[] labels, int[] stack) => throw new NotImplementedException();
}

public sealed class DistanceTransform
{
    public DistanceTransform(int nx, int ny) => throw new NotImplementedException();

    public void Compute(Func<int, bool> isSource, double cellSize, float[] @out) => throw new NotImplementedException();
}
