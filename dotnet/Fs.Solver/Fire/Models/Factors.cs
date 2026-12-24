// src/fire/models/factors.ts: the wind, fuel and moisture factors against the reference fuel.
namespace Fs.Solver.Fire.Models;

public sealed class ReferenceFactorsOut
{
    public double Base;
    public double Wind;
    public double Fuel;
    public double Moisture;
    public double Rw;
}

public static class Factors
{
    public const double FactorRefMoisture = 10;
    public const double FactorRefAvailability = 1;

    [ThreadStatic] static HeadKernelOut? t_k;

    public static ReferenceFactorsOut CreateReferenceFactorsOut() => new() { Base = 0, Wind = 1, Fuel = 1, Moisture = 1, Rw = 0 };

    public static ReferenceFactorsOut ReferenceFactors(CellFuelParams p, double u10kmh, double mPct, double fa, ReferenceFactorsOut @out, double? df = null, CellFuelParams? generic = null)
    {
        HeadKernelOut k = t_k ??= Kernel.CreateHeadKernelOut();
        CellFuelParams g = generic ?? FuelRef.GenericCellParams(p.Type);
        Kernel.HeadRosKernel(g, 0, FactorRefMoisture, FactorRefAvailability, k, df);
        double @base = k.Rw;
        Kernel.HeadRosKernel(g, u10kmh, FactorRefMoisture, FactorRefAvailability, k, df);
        double rGen = k.Rw;
        Kernel.HeadRosKernel(p, u10kmh, FactorRefMoisture, FactorRefAvailability, k, df);
        double rCellRef = k.Rw;
        Kernel.HeadRosKernel(p, u10kmh, mPct, fa, k, df);
        double rw = k.Rw;
        @out.Base = @base / 3600;
        @out.Wind = @base > 0 ? rGen / @base : 1;
        @out.Fuel = rGen > 0 ? rCellRef / rGen : rCellRef > 0 ? double.PositiveInfinity : @base > 0 ? 0 : 1;
        @out.Moisture = rCellRef > 0 ? rw / rCellRef : 1;
        @out.Rw = rw;
        return @out;
    }
}
