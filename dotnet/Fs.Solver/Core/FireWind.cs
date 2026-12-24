// src/core/fireWind.ts: the block-averaged surface wind of a snapshot.
namespace Fs.Solver.Core;

public static class FireWind
{
    public const double FireWindQuantum = 0.01;
    public const double FireWindTargetCellM = 60;
    public const int FireWindFixedBytes = 64;

    public static int FireWindBlock(double cellSize) => throw new NotImplementedException();
    public static GridSpec FireWindGrid(GridSpec g, int k) => throw new NotImplementedException();
    public static double FireWindBytes(FireWindRaster? fw) => throw new NotImplementedException();
    public static double FireWindBytesModel(int nx, int ny, double cellSize) => throw new NotImplementedException();
    public static (GridSpec Grid, float[] U, float[] V) DecodeFireWind(FireWindRaster fw, (float[] U, float[] V)? @out = null) => throw new NotImplementedException();
}
