// src/fuel/accumulation.ts: fuel build-up with the time since fire.
namespace Fs.Solver.Fuel;

public sealed class CellHistory
{
    public required int N;
    public required double[] Tb;
    public required byte[] Kind;
}

public sealed class FuelState
{
    public double S;
    public double Ns;
    public double El;
    public double B;
    public double O;
    public double FhsS;
    public double FhsNs;
    public double FhsEl;
    public double BarkHazard;
    public double PostFireW;
    public double Tsf;
    public int LastKind;
}

public static class Accumulation
{
    public static double Olson(double xss, double x0, double k, double dtYears) => throw new NotImplementedException();
    public static CellHistory MakeCellHistory(int capacity = 64) => throw new NotImplementedException();
    public static CellHistory LoadCellHistory(FuelHistoryCompact? h, int k, CellHistory @out) => throw new NotImplementedException();
    public static CellHistory SyntheticCellHistory(double tb, CellHistory @out) => throw new NotImplementedException();
    public static double Evolve(double xss, double k, double retPb, double retUser, CellHistory h, double t0) => throw new NotImplementedException();
    public static FuelState MakeFuelState() => throw new NotImplementedException();
    public static bool PostFireEligible(ResolvedFuelClass cls) => throw new NotImplementedException();
    public static double PostFireWeight(double severity, FuelParams P) => throw new NotImplementedException();
    public static FuelState Accumulate(ResolvedFuelClass cls, CellHistory h, double t0, FuelParams P, double severity, FuelState @out) => throw new NotImplementedException();
}
