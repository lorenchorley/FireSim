// src/core/fireWind.ts: the block-averaged surface wind of a snapshot.
namespace Fs.Solver.Core;

public static class FireWind
{
    public const double FireWindQuantum = 0.01;
    public const double FireWindTargetCellM = 60;
    public const int FireWindFixedBytes = 64;

    /// <summary>Fire cells to a side of one block.</summary>
    public static int FireWindBlock(double cellSize)
        => cellSize > 0 && double.IsFinite(cellSize) ? FsConv.ToInt32(Math.Max(1, FsConv.Round(FireWindTargetCellM / cellSize))) : 1;

    /// <summary>The grid of the block centres of a fire grid taken k cells at a time.</summary>
    public static GridSpec FireWindGrid(GridSpec g, int k)
    {
        double half = ((k - 1) / 2.0) * g.CellSize;
        return new GridSpec
        {
            Nx = FsConv.ToInt32(Math.Ceiling((double)g.Nx / k)),
            Ny = FsConv.ToInt32(Math.Ceiling((double)g.Ny / k)),
            CellSize = g.CellSize * k,
            X0 = g.X0 + half,
            Y0 = g.Y0 + half,
            Origin = g.Origin.Copy(),
        };
    }

    /// <summary>Bytes a picture holds; 0 for none.</summary>
    public static double FireWindBytes(FireWindRaster? fw) => fw != null ? 2.0 * fw.U.Length + 2.0 * fw.V.Length + FireWindFixedBytes : 0;

    /// <summary>The bytes of the picture of a fire grid, before one is made.</summary>
    public static double FireWindBytesModel(int nx, int ny, double cellSize)
    {
        double k = FireWindBlock(cellSize);
        return 2 * 2 * Math.Ceiling(nx / k) * Math.Ceiling(ny / k) + FireWindFixedBytes;
    }

    /// <summary>The picture as m/s, on fw.Grid. Arrays of <paramref name="out"/> that hold the picture are reused.</summary>
    public static (GridSpec Grid, float[] U, float[] V) DecodeFireWind(FireWindRaster fw, (float[] U, float[] V)? @out = null)
    {
        int n = fw.U.Length;
        float[] u = @out is { } a && a.U.Length >= n ? a.U : new float[n];
        float[] v = @out is { } b && b.V.Length >= n ? b.V : new float[n];
        for (int k = 0; k < n; k++)
        {
            u[k] = (float)(fw.U[k] * FireWindQuantum);
            v[k] = (float)(fw.V[k] * FireWindQuantum);
        }
        return (fw.Grid, u, v);
    }
}
