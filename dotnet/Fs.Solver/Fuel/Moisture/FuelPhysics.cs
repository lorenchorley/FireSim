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
    public static double VanWagnerEd(double h, double tC) =>
        0.942 * FsMath.Pow(h, 0.679) + 11 * FsMath.Exp((h - 100) / 10) + 0.18 * (21.1 - tC) * (1 - FsMath.Exp(-0.115 * h));

    public static double VanWagnerEw(double h, double tC) =>
        0.618 * FsMath.Pow(h, 0.753) + 10 * FsMath.Exp((h - 100) / 10) + 0.18 * (21.1 - tC) * (1 - FsMath.Exp(-0.115 * h));

    public static double VanWagnerRate(double h, double wKmh, double tC)
    {
        double r = Units.Clamp(h, 0, 100) / 100;
        double r8 = r * r * r * r * r * r * r * r;
        return (0.424 * (1 - FsMath.Pow(r, 1.7)) + 0.0694 * Math.Sqrt(Math.Max(0, wKmh)) * (1 - r8)) * 0.0579 * FsMath.Exp(0.0365 * tC);
    }

    public static double ReferenceRate(MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        return VanWagnerRate(p.FTauRefH, p.FTauRefWKmh, p.FTauRefT);
    }

    public static double TimeLagRatio(double hF, double u10Kmh, double tfC, bool wetting = false, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        double k = VanWagnerRate(wetting ? 100 - hF : hF, u10Kmh, tfC);
        return Units.Clamp(ReferenceRate(p) / Math.Max(k, 1e-9), p.FTauMin, p.FTauMax);
    }

    public static double RelaxMoisture(double mLag, double mEq, double fTau, double dtS, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        double tauS = fTau * (mLag > mEq ? p.TauDry : p.TauWet) * 3600;
        return mEq + (mLag - mEq) * FsMath.Exp(-dtS / tauS);
    }

    public static double BeamTransmittance(double cover, double lai, double sunElevDeg, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        double s = Math.Max(p.SinSunFloor, FsMath.Sin((sunElevDeg * Math.PI) / 180));
        return 1 - cover + cover * FsMath.Exp((-p.BeamExtinction * lai) / s);
    }

    public static double DiffuseTransmittance(double cover, double lai, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        return 1 - cover + cover * FsMath.Exp(-p.DiffuseExtinction * lai);
    }

    public static double LongwaveCooling(double cover, double sunElevDeg, double cloudFrac, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        if (sunElevDeg >= 0) return 0;
        return -(p.LwCoolOpen * (1 - cover) + p.LwCoolCanopy * cover) * (1 - Units.Clamp(cloudFrac, 0, 1));
    }

    public static double LitterWind(double u10, double wrf, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        return u10 / (p.UFDivisor * Math.Max(wrf, 1e-3));
    }

    public static double FuelTemperature(double tC, double sF, double uF, double dTlw, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        return tC + (p.AS * sF) / (1 + p.BU * uF) + dTlw;
    }

    public static double FuelHumidity(double eHpa, double tfC) => Units.Clamp((100 * eHpa) / Physics.Esat(tfC), 1, 100);

    public static (double SF, double TF, double HF, double E) ColumnEmc(ColumnInput c, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        double tb = c.SunElevDeg > 0 ? BeamTransmittance(c.Cover, c.Lai, c.SunElevDeg, p) : 0;
        double td = DiffuseTransmittance(c.Cover, c.Lai, p);
        double sF = tb * c.Direct + td * c.Diffuse;
        double tF = FuelTemperature(c.TC, sF, c.UF, LongwaveCooling(c.Cover, c.SunElevDeg, c.CloudFrac, p), p);
        double hF = FuelHumidity((c.Rh / 100) * Physics.Esat(c.TC), tF);
        return (sF, tF, hF, VanWagnerEd(hF, tF));
    }

    public static double DroughtDamping(double df, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        return 1 - p.DroughtDampMax * Units.Smoothstep(p.DroughtDampDfLo, p.DroughtDampDfHi, df);
    }

    public static double GullyOffsetBase(double tpiSmall, bool isGully, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        return isGully ? p.GullyMaxPp * Units.Clamp(-tpiSmall / p.GullyTpiM, 0, 1) : 0;
    }

    public static double GullyKbdiFade(double kbdi, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        return 1 - Units.Smoothstep(p.GullyKbdiLo, p.GullyKbdiHi, kbdi);
    }

    public static double InterceptionCapacity(double cover, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        return p.InterceptBase + p.InterceptPerCover * cover;
    }

    public static double DryingClockRate(double sF, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        return Units.Clamp(1 + (sF - p.HeSfRef) / p.HeSfScale, p.HeRateMin, p.HeRateMax);
    }

    public static double RainMemory(double p48Throughfall, double hE) =>
        p48Throughfall > 0 ? 67.128 * (1 - FsMath.Exp(-3.132 * p48Throughfall)) * FsMath.Exp(-0.0858 * Math.Max(0, hE)) : 0;

    public static double DewStore(double lDew, double tfC, double tdC, double sF, double dtH, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        if (tfC < tdC) return lDew + Math.Min(p.DewRateMax, p.DewRateCoef * (tdC - tfC)) * dtH;
        if (tfC > tdC) return Math.Max(0, lDew - p.DewDryBase * (1 + sF / p.DewDrySf) * dtH);
        return lDew;
    }

    public static double DewTerm(double lDew, MoistureParams? p = null)
    {
        p ??= MoistureParams.Default;
        return Math.Min(p.DewMaxPp, (100 * lDew) / p.DewStoreMm);
    }

    public static double IgnitionProbability(double tfC, double mPct)
    {
        double m = Math.Max(0, mPct) / 100;
        double q = 144.51 - 0.266 * tfC - 0.00058 * tfC * tfC - tfC * m + 18.54 * (1 - FsMath.Exp(-15.1 * m)) + 640 * m;
        if (q > 400) q = 400;
        double x = (400 - q) / 10;
        if (!(x > 0)) return 0;
        return Units.Clamp((0.000048 * FsMath.Pow(x, 4.3)) / 50, 0, 1);
    }
}
