// src/core/grid.ts: the horizontal grid and the operations on fields over it.
namespace Fs.Solver.Core;

public sealed class GridSpec
{
    public required int Nx { get; set; }
    public required int Ny { get; set; }
    public required double CellSize { get; set; }
    public required double X0 { get; set; }
    public required double Y0 { get; set; }
    public required LatLon Origin { get; set; }
    public GridSpec Copy() => (GridSpec)MemberwiseClone();
}

public static class Grid
{
    public static GridSpec MakeGridSpec(LatLon origin, double extentM, double cellSize) => throw new NotImplementedException();
    public static int CellCount(GridSpec g) => throw new NotImplementedException();
    public static int Idx(GridSpec g, int i, int j) => throw new NotImplementedException();
    public static double CellX(GridSpec g, double i) => throw new NotImplementedException();
    public static double CellY(GridSpec g, double j) => throw new NotImplementedException();
    public static bool Inside(GridSpec g, double i, double j) => throw new NotImplementedException();
    public static (double I, double J) ToCellFrac(GridSpec g, double x, double y) => throw new NotImplementedException();
    public static int CellAt(GridSpec g, double x, double y) => throw new NotImplementedException();
    public static double SampleBilinear(GridSpec g, float[] f, double x, double y) => throw new NotImplementedException();
    public static double SampleBilinear(GridSpec g, double[] f, double x, double y) => throw new NotImplementedException();
    public static double SampleBilinear(GridSpec g, byte[] f, double x, double y) => throw new NotImplementedException();
    public static (float[] Dx, float[] Dy) Gradient(GridSpec g, float[] f) => throw new NotImplementedException();
    public static (float[] Dx, float[] Dy) Gradient(GridSpec g, double[] f) => throw new NotImplementedException();
    public static float[] BoxBlur(GridSpec g, float[] f, int r) => throw new NotImplementedException();
    public static float[] BoxBlur(GridSpec g, double[] f, int r) => throw new NotImplementedException();
    public static float[] BoxBlur(GridSpec g, byte[] f, int r) => throw new NotImplementedException();
    public static float[] Resample(GridSpec src, float[] f, GridSpec dst) => throw new NotImplementedException();
    public static float[] Resample(GridSpec src, double[] f, GridSpec dst) => throw new NotImplementedException();
}
