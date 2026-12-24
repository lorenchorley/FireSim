// src/fire/models/common.ts: Byram intensity, slope factor, fuel availability and flame heights.
// The availability functions it re-exports are in Fuel.Moisture.Availability.
namespace Fs.Solver.Fire.Models;

public static class Common
{
    public static double Byram => throw new NotImplementedException();
    public static double PowPos(double x, double a) => throw new NotImplementedException();
    public static double ByramIntensity(double wTha, double rosMh) => throw new NotImplementedException();
    public static double SlopeFactor(double thetaDeg) => throw new NotImplementedException();
    public static bool SlopeFactorCapped(double thetaDeg) => throw new NotImplementedException();
    public static bool WetC1OutOfDomain(double wrf) => throw new NotImplementedException();
    public static double FuelAvailabilityAfdrs(double df, bool wet, double kbdi, double wrf) => throw new NotImplementedException();
    public static double FlameHeightVesta(double rosMh, double hElM) => throw new NotImplementedException();
    public static double FlameHeightShrub(double iKwm) => throw new NotImplementedException();
    public static double FlameHeightGrass(double rosMh, bool natural) => throw new NotImplementedException();
    public static double ByramFlameLength(double iKwm) => throw new NotImplementedException();
}
