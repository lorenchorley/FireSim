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
    const double Rs = FireModelParams.Lb.RampStart;
    const double Rw = FireModelParams.Lb.RampWidth;

    /// <summary>Forest and pine length-to-breadth ratio (U km/h along the head axis).</summary>
    public static double LbForest(double u)
    {
        if (!(u > 0)) return 1;
        if (u < 5)
        {
            double r = (u - Rs) / Rw;
            if (r <= 0) return 1;
            if (r > 1) r = 1;
            return 1 + (0.9286 * FsMath.Exp(0.0505 * u) - 1) * r;
        }
        return u < 25 ? 0.9286 * FsMath.Exp(0.0505 * u) : 0.1143 * u + 0.4143;
    }

    /// <summary>Grass and heath length-to-breadth ratio.</summary>
    public static double LbGrass(double u)
    {
        if (!(u >= Rs)) return 1;
        double r = (u - Rs) / Rw;
        if (r > 1) r = 1;
        return 1 + (1.1 * FsMath.Pow(u, 0.464) - 1) * r;
    }

    public static double LengthToBreadth(FuelFamily family, double uAxisKmh)
    {
        if (family == FuelFamily.Vesta2 || family == FuelFamily.Pine) return LbForest(uAxisKmh);
        if (family == FuelFamily.Grass || family == FuelFamily.Heath) return LbGrass(uAxisKmh);
        return 1;
    }

    public static EllipseCoeffs CreateEllipseCoeffs() => new() { Lb = 1, Cb = 1, H = 1, F = 1, G = 0 };

    /// <summary>Fills the ellipse coefficients for a length-to-breadth ratio (LB = 1 is a circle).</summary>
    public static EllipseCoeffs EllipseCoefficients(double lb, EllipseCoeffs @out)
    {
        double l = lb > 1 ? lb : 1;
        double cc = Math.Sqrt(1 - 1 / (l * l));
        double cb = (1 - cc) / (1 + cc);
        double f = (1 + cb) / 2;
        @out.Lb = l;
        @out.Cb = cb;
        @out.F = f;
        @out.G = (1 - cb) / 2;
        @out.H = f / l;
        return @out;
    }

    /// <summary>Support function at an angle with cosine cosPsi from the head.</summary>
    public static double EllipseSupportCos(EllipseCoeffs c, double cosPsi)
    {
        double c2 = cosPsi * cosPsi;
        return c.G * cosPsi + Math.Sqrt(c.H * c.H + (c.F * c.F - c.H * c.H) * c2);
    }

    /// <summary>Support function for LB at an angle (deg) from the head.</summary>
    public static double EllipseSupport(double lb, double psiDeg) =>
        EllipseSupportCos(EllipseCoefficients(lb, CreateEllipseCoeffs()), FsMath.Cos((psiDeg * Math.PI) / 180));
}
