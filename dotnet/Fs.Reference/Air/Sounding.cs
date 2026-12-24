using static Fs.Reference.Air.Physics;

namespace Fs.Reference.Air;

/// <summary>A resting column of air in exact hydrostatic balance: pressure and potential temperature as functions of height.</summary>
public abstract class Sounding
{
    public abstract double Pressure(double z);
    public abstract double Theta(double z);

    public double Exner(double z) => Math.Pow(Pressure(z) / P0, Rd / Cp);
    public double Temperature(double z) => Theta(z) * Exner(z);
    public double Density(double z) => Pressure(z) / (Rd * Temperature(z));
}

/// <summary>Constant temperature.</summary>
public sealed class IsothermalSounding(double temperature, double groundPressure = P0) : Sounding
{
    public double T0 => temperature;
    public override double Pressure(double z) => groundPressure * Math.Exp(-G * z / (Rd * temperature));
    public override double Theta(double z) => temperature * Math.Pow(P0 / Pressure(z), Rd / Cp);
}

/// <summary>Potential temperature given at heights, linear between them and constant slope outside. Pressure is integrated exactly for that shape.</summary>
public sealed class LayeredSounding : Sounding
{
    readonly double[] z, theta, pi;

    public LayeredSounding(double[] heights, double[] thetas, double groundPressure = P0)
    {
        if (heights.Length != thetas.Length || heights.Length < 2) throw new ArgumentException("at least two heights, and one potential temperature for each");
        z = heights; theta = thetas; pi = new double[z.Length];
        pi[0] = Math.Pow(groundPressure / P0, Rd / Cp);
        for (int n = 1; n < z.Length; n++)
        {
            if (!(z[n] > z[n - 1])) throw new ArgumentException("heights must increase");
            pi[n] = pi[n - 1] - Drop(theta[n - 1], (theta[n] - theta[n - 1]) / (z[n] - z[n - 1]), z[n] - z[n - 1]);
        }
    }

    public static LayeredSounding Neutral(double theta) => new([0, 1000], [theta, theta]);

    // integral of g/(cp·theta) over a depth d, theta = t0 + s·d
    static double Drop(double t0, double s, double d)
    {
        double x = s * d / t0;
        double log = Math.Abs(x) < 1e-6 ? d / t0 * (1 - x / 2 + x * x / 3) : Math.Log(1 + x) / s;
        return G / Cp * log;
    }

    int Layer(double h)
    {
        int n = 0;
        while (n < z.Length - 2 && h >= z[n + 1]) n++;
        return n;
    }

    public override double Theta(double h)
    {
        int n = Layer(h);
        return theta[n] + (theta[n + 1] - theta[n]) / (z[n + 1] - z[n]) * (h - z[n]);
    }

    public override double Pressure(double h)
    {
        int n = Layer(h);
        double e = pi[n] - Drop(theta[n], (theta[n + 1] - theta[n]) / (z[n + 1] - z[n]), h - z[n]);
        return P0 * Math.Pow(e, Cp / Rd);
    }
}
