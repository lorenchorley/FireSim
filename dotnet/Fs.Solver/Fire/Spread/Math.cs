// src/fire/spread/math.ts: the spread formulas of the model. Named SpreadMath so that System.Math stays visible.
// slopeFactor, which math.ts re-exports, is Fs.Solver.Fire.Models.Common.SlopeFactor.
namespace Fs.Solver.Fire.Spread;

public sealed class HybridOut
{
    public double Ex;
    public double Ey;
    public double E;
    public double ThetaE;
    public double VMag;
    public double RMult;
    public double RAdd;
    public double Blend;
    public double D;
    public double RHyb;
}

public sealed class EllipseSpeedsOut
{
    public double Lb;
    public double LbB;
    public double Cb;
    public double H;
    public double RH;
    public double RB;
    public double RF;
    public bool Capped;
}

/// <summary>A null params argument is the matching section of SPREAD_PARAMS.</summary>
public static class SpreadMath
{
    public static double AzimuthOf(double x, double y) => throw new NotImplementedException();
    public static double AngleBetweenDeg(double a, double b) => throw new NotImplementedException();
    public static HybridOut CreateHybridOut() => throw new NotImplementedException();
    public static HybridOut HybridHead(double r0, double rw, double gx, double gy, double wx, double wy, HybridOut @out, HybridParams? HY = null) => throw new NotImplementedException();
    public static void FinishHybrid(double rw, double gx, double gy, HybridOut @out) => throw new NotImplementedException();
    public static HybridOut HybridHeadDeg(double r0, double rw, double slopeDeg, double upAzDeg, double? windToDeg, HybridOut? @out = null, HybridParams? HY = null) => throw new NotImplementedException();
    public static double GullySteer(HybridOut @out, double trench, double axisDeg, double alphaDeg, GullyParams? GP = null) => throw new NotImplementedException();
    public static EllipseSpeedsOut CreateEllipseSpeedsOut() => throw new NotImplementedException();
    public static EllipseSpeedsOut EllipseSpeeds(double rHyb, double gain, double build, double rw, double r0, double thetaEDeg, double thetaSideDeg, double lb, double capMh, EllipseSpeedsOut @out)
        => throw new NotImplementedException();
    public static double OffsetEllipseSpeed(double rH, double rB, double rF, double cosPsi) => throw new NotImplementedException();
    public static double CflBoundDt(double rMs, double nx, double ny, double dx, double? nu = null, double? safety = null, double? dy = null) => throw new NotImplementedException();
    public static double LogisticS(double x, double c, double w) => throw new NotImplementedException();
    public static double AlignmentWeight(double dDeg, double u10Kmh, AttachmentParams? AP = null) => throw new NotImplementedException();
    public static double AttachmentScore(double thetaEDeg, double trench, double wAlign, AttachmentParams? AP = null) => throw new NotImplementedException();
    public static double AmplifierGain(double a, double e, double sRes, double? gMax = null) => throw new NotImplementedException();
    public static double RelaxEngagement(double e, double a, double dt, double? tau = null) => throw new NotImplementedException();
    public static double BuildFraction(double ageS, bool eruptive = false, BuildParams? BP = null) => throw new NotImplementedException();
    public static double LineIgnitionOrigin(double tIgn, double lengthM, BuildParams? BP = null) => throw new NotImplementedException();
    public static double LeeAlignment(double aspectDeg, double windToDeg) => throw new NotImplementedException();
    public static double VlsScore(double slope30Deg, double lee, double uRidgeMs, double sRidge, double mPct, VlsParams? VP = null) => throw new NotImplementedException();
    public static double LeeSeparation(double slope30Deg, double lee, double uRidgeMs, bool crestOk, SepParams? SP = null) => throw new NotImplementedException();
    public static double VlsLateralRate(double vls, double sinceActS, double periodS, VlsParams? VP = null) => throw new NotImplementedException();
    public static double JunctionGeometric(double theta0Deg) => throw new NotImplementedException();
    public static double JunctionBoost(double theta0Deg, JunctionParams? JP = null) => throw new NotImplementedException();
    public static double BreachProbability(double intensityKwm, double widthM, bool trees, BreachParams? BR = null) => throw new NotImplementedException();
    public static double ByramConvectiveNumber(double intensityKwm, double uAlongMs, double rosMs, double rho, double tempC, NcParams? NP = null) => throw new NotImplementedException();
}
