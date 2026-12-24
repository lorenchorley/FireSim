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
    static readonly double Ln036_013 = FsMath.Log(0.36 / 0.13);
    static readonly double RhoTerm = Common.PowPos(FireModelParams.Pine.RhoC, 0.1901);

    /// <summary>Pine litter moisture (%).</summary>
    public static double PineLitterMoisture(double rh, double tC) => 4.3426 + 0.1188 * rh - 0.0211 * tC;

    /// <summary>Foliar moisture content (%).</summary>
    public static double PineFoliarMoisture(double df) => 150 - 5 * df;

    /// <summary>Van Wagner crown initiation intensity (kW/m).</summary>
    public static double PineCriticalIntensity(double cbh, double fmc)
    {
        double x = 0.01 * cbh * (460 + FireModelParams.Pine.VanWagnerC * fmc);
        return x > 0 ? x * Math.Sqrt(x) : 0;
    }

    /// <summary>Wind at stand height (km/h) from the 10 m open wind.</summary>
    public static double PineStandWind(double u10, double hStand)
    {
        double h = hStand > FireModelParams.Pine.HMin ? hStand : FireModelParams.Pine.HMin;
        return (u10 * Ln036_013) / FsMath.Log((10 + 0.36 * h) / (0.13 * h));
    }

    /// <summary>Active crown fire ROS (m/h).</summary>
    public static double PineActiveCrownRos(double wsKmh, double mPct) =>
        wsKmh > 0 ? 661.26 * RhoTerm * FsMath.Exp(0.8966 * FsMath.Log(wsKmh) - 0.1714 * mPct) : 0;

    public static PineOut CreatePineOut() => new() { Mk2 = VestaMk2.CreateMk2Out() };

    /// <summary>Surface intensity fuel (t/ha).</summary>
    public static double PineSurfaceFuel(double s, double ns, double el, double fa, double fhSurf) =>
        fa * ((s < 10 ? s : 10) + ns) + (fhSurf > 1 ? fa * el : 0);

    /// <summary>Crown fraction burnt from the surface and critical intensities.</summary>
    public static double PineCfb(double iSurf, double iCrit)
    {
        if (!(iCrit > 0)) return 0;
        double c = (iSurf - iCrit) / (FireModelParams.Pine.CfbSpan * iCrit);
        return c < 0 ? 0 : c > 1 ? 1 : c;
    }

    /// <summary>The pine model on flat ground.</summary>
    public static void PineCore(double u10, double mPct, double fa, double s, double ns, double el, double canopy, double hu, double hEl, double hStand, double wrf, double df, bool normalised, PineOut @out)
    {
        Mk2Out mk = @out.Mk2;
        VestaMk2.VestaMk2Core(u10, mPct, fa, s + ns, hu, wrf, normalised, mk, false);
        double rSurf = mk.Rw;
        double fhSurf = Common.FlameHeightVesta(rSurf, hEl);
        double wSurf = PineSurfaceFuel(s, ns, el, fa, fhSurf);
        double iSurf = Common.Byram * wSurf * rSurf;
        double iCrit = PineCriticalIntensity(FireModelParams.Pine.Cbh, PineFoliarMoisture(df));
        double ws = PineStandWind(u10 > 0 ? u10 : 0, hStand);
        double rActive = PineActiveCrownRos(ws, mPct);
        double cfb = PineCfb(iSurf, iCrit);
        double ros = rSurf + cfb * (rActive > rSurf ? rActive - rSurf : 0);
        double h = hStand > FireModelParams.Pine.HMin ? hStand : FireModelParams.Pine.HMin;
        double w = wSurf + cfb * fa * canopy;
        @out.RSurf = rSurf;
        @out.FhSurf = fhSurf;
        @out.WSurf = wSurf;
        @out.ISurf = iSurf;
        @out.ICrit = iCrit;
        @out.StandWind = ws;
        @out.RActive = rActive;
        @out.Cfb = cfb;
        @out.Ros = ros;
        @out.FlameHeight = fhSurf + cfb * (h > fhSurf ? h - fhSurf : 0);
        @out.W = w;
        @out.Intensity = Common.Byram * w * ros;
    }
}
