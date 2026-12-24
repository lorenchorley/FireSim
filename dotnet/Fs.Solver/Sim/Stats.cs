// src/sim/stats.ts: the statistics of the fire for the picture and the panels.
namespace Fs.Solver.Sim;

public sealed class FireStats
{
    public required double BurntAreaHa { get; set; }
    public required int BurningCells { get; set; }
    public required double PerimeterKm { get; set; }
    public required double MaxRos { get; set; }
    public required double MaxIntensity { get; set; }
    public required double HeadDir { get; set; }
    public required double HeadRos { get; set; }
    public required int HeadIndex { get; set; }
    public required double ConvectiveNumber { get; set; }
    public required int BurntCells { get; set; }
}

public static class Stats
{
    public static FireStats FireStats(FireField field, FireAux aux, double t) => throw new NotImplementedException();
    public static double MoistureMean(float[] moisture, FireField field, float[] frontDist, bool hasFire, double radius = SimParams.MoistureMeanRadiusM)
        => throw new NotImplementedException();
    public static FuelType DominantFuelType(FuelMap fuel) => throw new NotImplementedException();
    public static void FrontRosBlocks(FireField field, FireAux aux, int b, float[] @out, int bnx) => throw new NotImplementedException();
    public static double FrontRosAt(GridSpec grid, float[] blocks, int b, int bnx, int bny, int k) => throw new NotImplementedException();
}
