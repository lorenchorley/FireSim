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
    public static GridSpec MakeGridSpec(LatLon origin, double extentM, double cellSize)
    {
        int n = FsConv.ToInt32(Math.Max(2, FsConv.Round(extentM / cellSize)));
        double half = ((n - 1) * cellSize) / 2;
        return new GridSpec { Nx = n, Ny = n, CellSize = cellSize, X0 = -half, Y0 = -half, Origin = origin.Copy() };
    }

    public static int CellCount(GridSpec g) => g.Nx * g.Ny;
    public static int Idx(GridSpec g, int i, int j) => j * g.Nx + i;
    public static double CellX(GridSpec g, double i) => g.X0 + i * g.CellSize;
    public static double CellY(GridSpec g, double j) => g.Y0 + j * g.CellSize;
    public static bool Inside(GridSpec g, double i, double j) => i >= 0 && j >= 0 && i < g.Nx && j < g.Ny;

    /// <summary>Fractional cell coordinates of a local point.</summary>
    public static (double I, double J) ToCellFrac(GridSpec g, double x, double y) => ((x - g.X0) / g.CellSize, (y - g.Y0) / g.CellSize);

    /// <summary>Nearest cell index for a local point, or -1 if outside the grid.</summary>
    public static int CellAt(GridSpec g, double x, double y)
    {
        double i = FsConv.Round((x - g.X0) / g.CellSize);
        double j = FsConv.Round((y - g.Y0) / g.CellSize);
        return Inside(g, i, j) ? Idx(g, FsConv.ToInt32(i), FsConv.ToInt32(j)) : -1;
    }

    /// <summary>Bilinear sample of a field at a local point (clamped to the grid edge).</summary>
    public static double SampleBilinear(GridSpec g, float[] f, double x, double y) =>
        Stencil(g, x, y, out int k, out double tx, out double ty) ? Mix(FsConv.D(f[k]), FsConv.D(f[k + 1]), FsConv.D(f[k + g.Nx]), FsConv.D(f[k + g.Nx + 1]), tx, ty) : double.NaN;

    public static double SampleBilinear(GridSpec g, double[] f, double x, double y) =>
        Stencil(g, x, y, out int k, out double tx, out double ty) ? Mix(f[k], f[k + 1], f[k + g.Nx], f[k + g.Nx + 1], tx, ty) : double.NaN;

    public static double SampleBilinear(GridSpec g, byte[] f, double x, double y) =>
        Stencil(g, x, y, out int k, out double tx, out double ty) ? Mix(f[k], f[k + 1], f[k + g.Nx], f[k + g.Nx + 1], tx, ty) : double.NaN;

    /// <summary>The lower left cell and the weights; false for a point that is not a number.</summary>
    private static bool Stencil(GridSpec g, double x, double y, out int k, out double tx, out double ty)
    {
        double fx = (x - g.X0) / g.CellSize;
        double fy = (y - g.Y0) / g.CellSize;
        fx = fx < 0 ? 0 : fx > g.Nx - 1 ? g.Nx - 1 : fx;
        fy = fy < 0 ? 0 : fy > g.Ny - 1 ? g.Ny - 1 : fy;
        double i0 = Math.Min(Math.Floor(fx), g.Nx - 2);
        double j0 = Math.Min(Math.Floor(fy), g.Ny - 2);
        tx = fx - i0;
        ty = fy - j0;
        double at = j0 * g.Nx + i0;
        k = double.IsNaN(at) ? 0 : FsConv.ToInt32(at);
        return !double.IsNaN(at);
    }

    private static double Mix(double a, double b, double c, double d, double tx, double ty) =>
        (a * (1 - tx) + b * tx) * (1 - ty) + (c * (1 - tx) + d * tx) * ty;

    /// <summary>
    /// Central-difference gradient (one-sided at the edges) of a scalar field.
    /// Returns d/dx (east) and d/dy (north) in field-units per metre.
    /// </summary>
    public static (float[] Dx, float[] Dy) Gradient(GridSpec g, float[] f) => GradientOf<float, F32>(g, f);

    public static (float[] Dx, float[] Dy) Gradient(GridSpec g, double[] f) => GradientOf<double, F64>(g, f);

    /// <summary>Separable box blur with radius r cells (edge-clamped). Used for smoothing and neighbourhood means.</summary>
    public static float[] BoxBlur(GridSpec g, float[] f, int r) => BlurOf<float, F32>(g, f, r);

    public static float[] BoxBlur(GridSpec g, double[] f, int r) => BlurOf<double, F64>(g, f, r);
    public static float[] BoxBlur(GridSpec g, byte[] f, int r) => BlurOf<byte, U8>(g, f, r);

    /// <summary>Resample a field from one grid onto another by bilinear interpolation in local coordinates.</summary>
    public static float[] Resample(GridSpec src, float[] f, GridSpec dst)
    {
        var @out = new float[dst.Nx * dst.Ny];
        for (int j = 0; j < dst.Ny; j++)
        {
            double y = dst.Y0 + j * dst.CellSize;
            for (int i = 0; i < dst.Nx; i++) @out[j * dst.Nx + i] = (float)SampleBilinear(src, f, dst.X0 + i * dst.CellSize, y);
        }
        return @out;
    }

    public static float[] Resample(GridSpec src, double[] f, GridSpec dst)
    {
        var @out = new float[dst.Nx * dst.Ny];
        for (int j = 0; j < dst.Ny; j++)
        {
            double y = dst.Y0 + j * dst.CellSize;
            for (int i = 0; i < dst.Nx; i++) @out[j * dst.Nx + i] = (float)SampleBilinear(src, f, dst.X0 + i * dst.CellSize, y);
        }
        return @out;
    }

    /// <summary>An element of a typed array as a JavaScript number.</summary>
    private interface IWiden<T>
    {
        static abstract double Value(T v);
    }

    private readonly struct F32 : IWiden<float>
    {
        public static double Value(float v) => v;
    }

    private readonly struct F64 : IWiden<double>
    {
        public static double Value(double v) => v;
    }

    private readonly struct U8 : IWiden<byte>
    {
        public static double Value(byte v) => v;
    }

    private static (float[] Dx, float[] Dy) GradientOf<T, TW>(GridSpec g, T[] f) where TW : struct, IWiden<T>
    {
        int nx = g.Nx, ny = g.Ny;
        double h = g.CellSize;
        var dx = new float[nx * ny];
        var dy = new float[nx * ny];
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                int k = j * nx + i;
                int il = i > 0 ? k - 1 : k;
                int ir = i < nx - 1 ? k + 1 : k;
                int jd = j > 0 ? k - nx : k;
                int ju = j < ny - 1 ? k + nx : k;
                dx[k] = (float)((TW.Value(f[ir]) - TW.Value(f[il])) / (h * ((i < nx - 1 ? 1 : 0) + (i > 0 ? 1 : 0))));
                dy[k] = (float)((TW.Value(f[ju]) - TW.Value(f[jd])) / (h * ((j < ny - 1 ? 1 : 0) + (j > 0 ? 1 : 0))));
            }
        }
        return (dx, dy);
    }

    private static float[] BlurOf<T, TW>(GridSpec g, T[] f, int r) where TW : struct, IWiden<T>
    {
        int nx = g.Nx, ny = g.Ny;
        var tmp = new float[nx * ny];
        var @out = new float[nx * ny];
        double w = 2 * r + 1;
        for (int j = 0; j < ny; j++)
        {
            int row = j * nx;
            double acc = 0;
            for (int t = -r; t <= r; t++) acc += TW.Value(f[row + Math.Min(nx - 1, Math.Max(0, t))]);
            for (int i = 0; i < nx; i++)
            {
                tmp[row + i] = (float)(acc / w);
                acc += TW.Value(f[row + Math.Min(nx - 1, i + r + 1)]) - TW.Value(f[row + Math.Max(0, i - r)]);
            }
        }
        for (int i = 0; i < nx; i++)
        {
            double acc = 0;
            for (int t = -r; t <= r; t++) acc += FsConv.D(tmp[Math.Min(ny - 1, Math.Max(0, t)) * nx + i]);
            for (int j = 0; j < ny; j++)
            {
                @out[j * nx + i] = (float)(acc / w);
                acc += FsConv.D(tmp[Math.Min(ny - 1, j + r + 1) * nx + i]) - FsConv.D(tmp[Math.Max(0, j - r) * nx + i]);
            }
        }
        return @out;
    }
}
