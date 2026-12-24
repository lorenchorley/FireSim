// src/fire/models/pine.ts: pine plantation surface and crown fire.
namespace Fs.Solver.Fire.Models;

public sealed class PineOut
{
    public double RSurf;
    public double FhSurf;
    public double WSurf;
    public double ISurf;
    public double ICrit;
    public double StandWind;
    public double RActive;
    public double Cfb;
    public double Ros;
    public double FlameHeight;
    public double W;
    public double Intensity;
    public required Mk2Out Mk2;
}

public static class Pine
{
    public static double PineLitterMoisture(double rh, double tC) => throw new NotImplementedException();
    public static double PineFoliarMoisture(double df) => throw new NotImplementedException();
    public static double PineCriticalIntensity(double cbh, double fmc) => throw new NotImplementedException();
    public static double PineStandWind(double u10, double hStand) => throw new NotImplementedException();
    public static double PineActiveCrownRos(double wsKmh, double mPct) => throw new NotImplementedException();
    public static PineOut CreatePineOut() => throw new NotImplementedException();
    public static double PineSurfaceFuel(double s, double ns, double el, double fa, double fhSurf) => throw new NotImplementedException();
    public static double PineCfb(double iSurf, double iCrit) => throw new NotImplementedException();
    public static void PineCore(double u10, double mPct, double fa, double s, double ns, double el, double canopy, double hu, double hEl, double hStand, double wrf, double df, bool normalised, PineOut @out)
        => throw new NotImplementedException();
}
