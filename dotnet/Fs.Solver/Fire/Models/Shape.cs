// src/fire/models/shape.ts: the ellipse of the spread around the head.
namespace Fs.Solver.Fire.Models;

public sealed class EllipseCoeffs
{
    public double Lb;
    public double Cb;
    public double H;
    public double F;
    public double G;
}

public static class Shape
{
    public static double LbForest(double u) => throw new NotImplementedException();
    public static double LbGrass(double u) => throw new NotImplementedException();
    public static double LengthToBreadth(FuelFamily family, double uAxisKmh) => throw new NotImplementedException();
    public static EllipseCoeffs CreateEllipseCoeffs() => throw new NotImplementedException();
    public static EllipseCoeffs EllipseCoefficients(double lb, EllipseCoeffs @out) => throw new NotImplementedException();
    public static double EllipseSupportCos(EllipseCoeffs c, double cosPsi) => throw new NotImplementedException();
    public static double EllipseSupport(double lb, double psiDeg) => throw new NotImplementedException();
}
