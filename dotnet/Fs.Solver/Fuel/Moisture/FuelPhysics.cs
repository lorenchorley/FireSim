// src/fuel/moisture/fuelPhysics.ts: equilibrium moisture, time lag, canopy transmittance, dew and ignition.
namespace Fs.Solver.Fuel.Moisture;

public sealed class ColumnInput
{
    public required double TC { get; set; }
    public required double Rh { get; set; }
    public required double Direct { get; set; }
    public required double Diffuse { get; set; }
    public required double Cover { get; set; }
    public required double Lai { get; set; }
    public required double SunElevDeg { get; set; }
    public required double UF { get; set; }
    public required double CloudFrac { get; set; }
}

/// <summary>A null params argument is MOISTURE_PARAMS.</summary>
public static class FuelPhysics
{
    public static double VanWagnerEd(double h, double tC) => throw new NotImplementedException();
    public static double VanWagnerEw(double h, double tC) => throw new NotImplementedException();
    public static double VanWagnerRate(double h, double wKmh, double tC) => throw new NotImplementedException();
    public static double ReferenceRate(MoistureParams? p = null) => throw new NotImplementedException();
    public static double TimeLagRatio(double hF, double u10Kmh, double tfC, bool wetting = false, MoistureParams? p = null) => throw new NotImplementedException();
    public static double RelaxMoisture(double mLag, double mEq, double fTau, double dtS, MoistureParams? p = null) => throw new NotImplementedException();
    public static double BeamTransmittance(double cover, double lai, double sunElevDeg, MoistureParams? p = null) => throw new NotImplementedException();
    public static double DiffuseTransmittance(double cover, double lai, MoistureParams? p = null) => throw new NotImplementedException();
    public static double LongwaveCooling(double cover, double sunElevDeg, double cloudFrac, MoistureParams? p = null) => throw new NotImplementedException();
    public static double LitterWind(double u10, double wrf, MoistureParams? p = null) => throw new NotImplementedException();
    public static double FuelTemperature(double tC, double sF, double uF, double dTlw, MoistureParams? p = null) => throw new NotImplementedException();
    public static double FuelHumidity(double eHpa, double tfC) => throw new NotImplementedException();
    public static (double SF, double TF, double HF, double E) ColumnEmc(ColumnInput c, MoistureParams? p = null) => throw new NotImplementedException();
    public static double DroughtDamping(double df, MoistureParams? p = null) => throw new NotImplementedException();
    public static double GullyOffsetBase(double tpiSmall, bool isGully, MoistureParams? p = null) => throw new NotImplementedException();
    public static double GullyKbdiFade(double kbdi, MoistureParams? p = null) => throw new NotImplementedException();
    public static double InterceptionCapacity(double cover, MoistureParams? p = null) => throw new NotImplementedException();
    public static double DryingClockRate(double sF, MoistureParams? p = null) => throw new NotImplementedException();
    public static double RainMemory(double p48Throughfall, double hE) => throw new NotImplementedException();
    public static double DewStore(double lDew, double tfC, double tdC, double sF, double dtH, MoistureParams? p = null) => throw new NotImplementedException();
    public static double DewTerm(double lDew, MoistureParams? p = null) => throw new NotImplementedException();
    public static double IgnitionProbability(double tfC, double mPct) => throw new NotImplementedException();
}
