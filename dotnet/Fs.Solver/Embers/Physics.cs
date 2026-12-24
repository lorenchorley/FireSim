// src/embers/physics.ts: firebrand fall, burnout, plume and ignition laws. Named EmberPhysics so that Core.Physics stays visible.
namespace Fs.Solver.Embers;

public sealed class BriggsRise
{
    public required double Flux { get; set; }
    public required double Windy { get; set; }
    public required double Calm { get; set; }
    public required double Rise { get; set; }
}

public static class EmberPhysics
{
    public static double TerminalVelocityPlate(double rhoS, double thicknessM, double rhoA = Physics.RhoRef, double cd = EmberConstants.AlbiniCd) => throw new NotImplementedException();
    public static double TerminalVelocityCylinder(double rhoS, double diameterM, double rhoA = Physics.RhoRef, double cd = EmberConstants.AlbiniCd) => throw new NotImplementedException();
    public static double AlbiniBurnoutTime(double vt0, double cd = EmberConstants.AlbiniCd, double k = EmberConstants.AlbiniK) => throw new NotImplementedException();
    public static double AlbiniFallHeight(double vt0, double cd = EmberConstants.AlbiniCd, double k = EmberConstants.AlbiniK) => throw new NotImplementedException();
    public static double PowN(double r, double n) => throw new NotImplementedException();
    public static double FallIntegral(double tauB, double n, double floor, double a0, double a1) => throw new NotImplementedException();
    public static double FallTime(double tauB, double n, double floor, double a0, double s) => throw new NotImplementedException();
    public static double BurnoutFallCoefficient(double n, double floor) => throw new NotImplementedException();
    /// <summary>A null <paramref name="chi"/> is <c>EMBER_PARAMS.transport.chi</c>.</summary>
    public static double LineBuoyancyFlux(double intensityKwM, double rhoA, double tK, double? chi = null) => throw new NotImplementedException();
    public static double ConvectiveNumber(double flMsCubed, double uMs, double rosMs) => throw new NotImplementedException();
    public static BriggsRise BriggsPlumeRise(double qPlumeW, double uMs, double nBv, double rhoA = 1.2, double tK = 293) => throw new NotImplementedException();
    /// <summary>A null <paramref name="hBark"/> is <c>EMBER_PARAMS.emission.hBark</c>.</summary>
    public static double BarkEngagement(double flameHeightM, double? hBark = null) => throw new NotImplementedException();
    public static double OnsetRamp(double intensityKwM, EmissionParams? p = null) => throw new NotImplementedException();
    public static double EmissionPerUnitLength(double intensityKwM, double barkHazard, double flameHeightM, EmissionParams? p = null) => throw new NotImplementedException();
    public static double HeatPerArea(double intensityKwM, double rosMs) => throw new NotImplementedException();
    public static double LoadFromIntensity(double intensityKwM, double rosMs) => throw new NotImplementedException();
}
