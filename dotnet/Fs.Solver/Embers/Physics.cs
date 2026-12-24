// src/embers/physics.ts: firebrand fall, burnout, plume and ignition laws. Named EmberPhysics so that Core.Physics stays visible.
// ignitionProbability, re-exported by the TypeScript, is Fs.Solver.Fuel.Moisture.FuelPhysics.IgnitionProbability.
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
    public static double TerminalVelocityPlate(double rhoS, double thicknessM, double rhoA = Physics.RhoRef, double cd = EmberConstants.AlbiniCd) =>
        Math.Sqrt((2 * rhoS * thicknessM * Physics.G) / (rhoA * cd));

    public static double TerminalVelocityCylinder(double rhoS, double diameterM, double rhoA = Physics.RhoRef, double cd = EmberConstants.AlbiniCd) =>
        Math.Sqrt((Math.PI * rhoS * diameterM * Physics.G) / (2 * cd * rhoA));

    public static double AlbiniBurnoutTime(double vt0, double cd = EmberConstants.AlbiniCd, double k = EmberConstants.AlbiniK) =>
        (4 * cd * vt0) / (Math.PI * k * Physics.G);

    public static double AlbiniFallHeight(double vt0, double cd = EmberConstants.AlbiniCd, double k = EmberConstants.AlbiniK) =>
        (2 * cd * vt0 * vt0) / (Math.PI * k * Physics.G);

    // r^(n+1) for the three exponents the classes use.
    private static double PowN1(double r, double n)
    {
        if (r <= 0) return 0;
        if (n == 1) return r * r;
        if (n == 0.5) return r * Math.Sqrt(r);
        if (n == 0.25) return r * Math.Sqrt(Math.Sqrt(r));
        return FsMath.Pow(r, n + 1);
    }

    public static double PowN(double r, double n)
    {
        if (r <= 0) return 0;
        if (n == 1) return r;
        if (n == 0.5) return Math.Sqrt(r);
        if (n == 0.25) return Math.Sqrt(Math.Sqrt(r));
        return FsMath.Pow(r, n);
    }

    // r^(1/n): the mass ratio below which the v_t floor applies.
    private static double FloorRatio(double floor, double n)
    {
        if (floor <= 0) return 0;
        if (n == 1) return floor;
        if (n == 0.5) return floor * floor;
        if (n == 0.25)
        {
            double f2 = floor * floor;
            return f2 * f2;
        }
        return FsMath.Pow(floor, 1 / n);
    }

    public static double FallIntegral(double tauB, double n, double floor, double a0, double a1)
    {
        if (a1 > tauB) a1 = tauB;
        if (!(a1 > a0)) return 0;
        double rc = FloorRatio(floor, n);
        double ac = tauB * (1 - rc);
        double s = 0;
        double inv = tauB / (n + 1);
        if (a0 < ac)
        {
            double b = a1 < ac ? a1 : ac;
            s += inv * (PowN1(1 - a0 / tauB, n) - PowN1(1 - b / tauB, n));
        }
        if (a1 > ac)
        {
            double b = a0 > ac ? a0 : ac;
            s += floor * (a1 - b);
        }
        return s;
    }

    public static double FallTime(double tauB, double n, double floor, double a0, double s)
    {
        if (!(s > 0)) return 0;
        if (!(a0 < tauB)) return double.PositiveInfinity;
        double rc = FloorRatio(floor, n);
        double ac = tauB * (1 - rc);
        if (a0 < ac)
        {
            double sp = FallIntegral(tauB, n, floor, a0, ac);
            if (s <= sp)
            {
                double q = PowN1(1 - a0 / tauB, n) - (s * (n + 1)) / tauB;
                double r = q > 0 ? FsMath.Pow(q, 1 / (n + 1)) : 0;
                return Math.Max(0, tauB * (1 - r) - a0);
            }
            if (!(floor > 0)) return double.PositiveInfinity;
            double t1 = ac - a0 + (s - sp) / floor;
            return a0 + t1 <= tauB ? t1 : double.PositiveInfinity;
        }
        if (!(floor > 0)) return double.PositiveInfinity;
        double t = s / floor;
        return a0 + t <= tauB ? t : double.PositiveInfinity;
    }

    public static double BurnoutFallCoefficient(double n, double floor) => FallIntegral(1, n, floor, 0, 1);

    /// <summary>A null <paramref name="chi"/> is <c>EMBER_PARAMS.transport.chi</c>.</summary>
    public static double LineBuoyancyFlux(double intensityKwM, double rhoA, double tK, double? chi = null) =>
        intensityKwM > 0 ? (Physics.G * (chi ?? EmberParams.Default.Transport.Chi) * intensityKwM * 1000) / (rhoA * Physics.CP * tK) : 0;

    public static double ConvectiveNumber(double flMsCubed, double uMs, double rosMs)
    {
        double d = Math.Max(0.1, uMs - rosMs);
        return (2 * flMsCubed) / (d * d * d);
    }

    public static BriggsRise BriggsPlumeRise(double qPlumeW, double uMs, double nBv, double rhoA = 1.2, double tK = 293)
    {
        double n = Math.Max(nBv, 1e-3);
        double f = qPlumeW > 0 ? (Physics.G * qPlumeW) / (Math.PI * rhoA * Physics.CP * tK) : 0;
        if (f <= 0) return new BriggsRise { Flux = 0, Windy = 0, Calm = 0, Rise = 0 };
        double u = Math.Max(uMs, 0.5);
        double windy = 2.6 * FsMath.Cbrt(f / (u * n * n));
        double calm = 5.0 * FsMath.Pow(f, 0.25) * FsMath.Pow(n, -0.75);
        return new BriggsRise { Flux = f, Windy = windy, Calm = calm, Rise = Math.Min(windy, calm) };
    }

    /// <summary>A null <paramref name="hBark"/> is <c>EMBER_PARAMS.emission.hBark</c>.</summary>
    public static double BarkEngagement(double flameHeightM, double? hBark = null)
    {
        double e = (flameHeightM - 1) / ((hBark ?? EmberParams.Default.Emission.HBark) - 1);
        return e < 0 ? 0 : e > 1 ? 1 : e;
    }

    public static double OnsetRamp(double intensityKwM, EmissionParams? p = null)
    {
        p ??= EmberParams.Default.Emission;
        double g = (intensityKwM - p.OnsetI0) / (p.OnsetI1 - p.OnsetI0);
        return g < 0 ? 0 : g > 1 ? 1 : g;
    }

    public static double EmissionPerUnitLength(double intensityKwM, double barkHazard, double flameHeightM, EmissionParams? p = null)
    {
        p ??= EmberParams.Default.Emission;
        return p.E0 *
            p.DensityScale *
            FsMath.Pow(p.BarkBase, barkHazard - p.BarkRef) *
            (intensityKwM / 1000) *
            BarkEngagement(flameHeightM, p.HBark) *
            OnsetRamp(intensityKwM, p);
    }

    public static double HeatPerArea(double intensityKwM, double rosMs) => intensityKwM / Math.Max(rosMs, 1e-3);

    public static double LoadFromIntensity(double intensityKwM, double rosMs) =>
        (10 * HeatPerArea(intensityKwM, rosMs)) / Physics.HeatYieldKjPerKg;
}
