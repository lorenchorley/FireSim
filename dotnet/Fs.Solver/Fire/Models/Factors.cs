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

    public static ReferenceFactorsOut CreateReferenceFactorsOut() => throw new NotImplementedException();
    public static ReferenceFactorsOut ReferenceFactors(CellFuelParams p, double u10kmh, double mPct, double fa, ReferenceFactorsOut @out, double? df = null, CellFuelParams? generic = null)
        => throw new NotImplementedException();
}
