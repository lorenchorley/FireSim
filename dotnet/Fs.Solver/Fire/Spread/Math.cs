// src/fire/spread/math.ts: the spread formulas of the model. Named SpreadMath so that System.Math stays visible.
// slopeFactor, which math.ts re-exports, is Fs.Solver.Fire.Models.Common.SlopeFactor.
namespace Fs.Solver.Fire.Spread;

using Fs.Solver.Fire.Models;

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
    const double Deg = Math.PI / 180;
    const double Rad = 180 / Math.PI;

    /// <summary>Azimuth (deg, [0, 360)) of a vector (east, north).</summary>
    public static double AzimuthOf(double x, double y)
    {
        double a = FsMath.Atan2(x, y) * Rad;
        return a < 0 ? a + 360 : a;
    }

    /// <summary>Unsigned angle between two azimuths (deg, [0, 180]).</summary>
    public static double AngleBetweenDeg(double a, double b) => Math.Abs((((a - b) % 360) + 540) % 360 - 180);

    // §7.3 Hybrid wind–slope head

    public static HybridOut CreateHybridOut() => new() { Ex = 0, Ey = 1 };

    /// <summary>Hybrid head of spec §7.3. (gx, gy) is the terrain gradient, (wx, wy) the unit vector the wind blows towards.</summary>
    public static HybridOut HybridHead(double r0, double rw, double gx, double gy, double wx, double wy, HybridOut @out, HybridParams? HY = null)
    {
        HY ??= SpreadParams.Default.Hybrid;
        double tanT = Math.Sqrt(gx * gx + gy * gy);
        bool flat = !(tanT > 0);
        double upX = flat ? 0 : gx / tanT;
        double upY = flat ? 0 : gy / tanT;
        if (!(wx * wx + wy * wy > 0))
        {
            wx = 0;
            wy = 1; // ψ_w := 0 when calm
        }
        double sMag = flat ? 0 : (Common.SlopeFactor(FsMath.Atan(tanT) * Rad) - 1) * r0;
        double wMag = rw - r0;
        double vx = sMag * upX + wMag * wx;
        double vy = sMag * upY + wMag * wy;
        double vm = Math.Sqrt(vx * vx + vy * vy);
        double ex;
        double ey;
        if (vm > HY.VecEps)
        {
            ex = vx / vm;
            ey = vy / vm;
        }
        else if (flat)
        {
            ex = wx;
            ey = wy;
        }
        else
        {
            ex = upX;
            ey = upY;
        }
        @out.Ex = ex;
        @out.Ey = ey;
        @out.E = AzimuthOf(ex, ey);
        @out.VMag = vm;
        @out.D = flat ? 0 : FsMath.Acos(Math.Max(-1, Math.Min(1, wx * upX + wy * upY))) * Rad;
        @out.Blend = Units.Smoothstep(HY.BlendLoDeg, HY.BlendHiDeg, @out.D);
        @out.RAdd = r0 + vm;
        FinishHybrid(rw, gx, gy, @out);
        return @out;
    }

    /// <summary>Recomputes θ_e, R_mult and R_hyb for the current ê of <paramref name="out"/>.</summary>
    public static void FinishHybrid(double rw, double gx, double gy, HybridOut @out)
    {
        double thetaE = FsMath.Atan(gx * @out.Ex + gy * @out.Ey) * Rad;
        @out.ThetaE = thetaE;
        double sfE = Common.SlopeFactor(thetaE);
        @out.RMult = rw * sfE;
        double r = (1 - @out.Blend) * @out.RMult + @out.Blend * @out.RAdd;
        if (thetaE < 0 && r > @out.RMult) r = @out.RMult;
        @out.RHyb = r;
    }

    /// <summary><see cref="HybridHead"/> with slope, upslope azimuth and wind-to azimuth (null: calm).</summary>
    public static HybridOut HybridHeadDeg(double r0, double rw, double slopeDeg, double upAzDeg, double? windToDeg, HybridOut? @out = null, HybridParams? HY = null)
    {
        @out ??= CreateHybridOut();
        double t = double.IsNaN(upAzDeg) ? 0 : FsMath.Tan(slopeDeg * Deg);
        double gx = t * FsMath.Sin(upAzDeg * Deg);
        double gy = t * FsMath.Cos(upAzDeg * Deg);
        double wx = windToDeg is null ? 0 : FsMath.Sin(windToDeg.Value * Deg);
        double wy = windToDeg is null ? 0 : FsMath.Cos(windToDeg.Value * Deg);
        return HybridHead(r0, rw, double.IsNaN(upAzDeg) ? 0 : gx, double.IsNaN(upAzDeg) ? 0 : gy, wx, wy, @out, HY);
    }

    // §7.7 Gully-axis steering

    /// <summary>Rotates ê toward the up-gully axis; returns the fraction applied (0: unchanged).</summary>
    public static double GullySteer(HybridOut @out, double trench, double axisDeg, double alphaDeg, GullyParams? GP = null)
    {
        GP ??= SpreadParams.Default.Gully;
        if (!(trench >= GP.MinTrench) || !(alphaDeg >= GP.MinAlongSlopeDeg) || double.IsNaN(axisDeg)) return 0;
        double diff = ((axisDeg - @out.E + 540) % 360) - 180; // signed shortest arc from e to the axis
        if (Math.Abs(diff) > GP.MaxAngleDeg) return 0;
        double w = Math.Min(1, (alphaDeg - GP.MinAlongSlopeDeg) / GP.SpanDeg);
        if (!(w > 0)) return 0;
        diff *= w;
        double e = @out.E + diff;
        @out.E = e < 0 ? e + 360 : e >= 360 ? e - 360 : e;
        @out.Ex = FsMath.Sin(@out.E * Deg);
        @out.Ey = FsMath.Cos(@out.E * Deg);
        return w;
    }

    // §7.4 Convex three-speed ellipse

    public static EllipseSpeedsOut CreateEllipseSpeedsOut() => new() { Lb = 1, LbB = 1, Cb = 1, H = 1 };

    /// <summary>The head, back and flank speeds of spec §7.4.</summary>
    public static EllipseSpeedsOut EllipseSpeeds(double rHyb, double gain, double build, double rw, double r0, double thetaEDeg, double thetaSideDeg, double lb, double capMh, EllipseSpeedsOut @out, bool roundWhenYoung = true)
    {
        double l = lb > 1 ? lb : 1;
        double lbB = roundWhenYoung ? 1 + (l - 1) * build : l;
        double cc = Math.Sqrt(1 - 1 / (lbB * lbB));
        double cb = (1 - cc) / (1 + cc);
        double f = (1 + cb) / 2;
        double h = f / lbB;
        double rH = rHyb * gain * build;
        bool capped = false;
        if (rH > capMh)
        {
            rH = capMh;
            capped = true;
        }
        double back = (cb * rw > r0 ? cb * rw : r0) * Common.SlopeFactor(-thetaEDeg) * build;
        @out.Lb = l;
        @out.LbB = lbB;
        @out.Cb = cb;
        @out.H = h;
        @out.RH = rH;
        @out.RB = back < rH ? back : rH;
        @out.RF = h * rw * 0.5 * (Common.SlopeFactor(thetaSideDeg) + Common.SlopeFactor(-thetaSideDeg)) * build;
        @out.Capped = capped;
        return @out;
    }

    /// <summary>Support function of the offset ellipse.</summary>
    public static double OffsetEllipseSpeed(double rH, double rB, double rF, double cosPsi)
    {
        double a = 0.5 * (rH + rB);
        double c = 0.5 * (rH - rB);
        double c2 = cosPsi * cosPsi;
        return c * cosPsi + Math.Sqrt(a * a * c2 + rF * rF * (1 - c2 > 0 ? 1 - c2 : 0));
    }

    // §7.2 CFL bound

    /// <summary>Δt_f (s; ∞ for R = 0).</summary>
    public static double CflBoundDt(double rMs, double nx, double ny, double dx, double? nu = null, double? safety = null, double? dy = null)
    {
        double v = nu ?? SpreadParams.Default.LevelSet.Nu;
        double s = safety ?? SpreadParams.Default.LevelSet.CflSafety;
        double c = rMs * ((Math.Abs(nx) + 2 * v) / dx + (Math.Abs(ny) + 2 * v) / (dy ?? dx));
        return c > 0 ? s / c : double.PositiveInfinity;
    }

    // §7.6 Attachment and eruptive amplifier

    /// <summary>S(x; c, w) = 1/(1 + exp(−4(x − c)/w)).</summary>
    public static double LogisticS(double x, double c, double w) => 1 / (1 + FsMath.Exp((-4 * (x - c)) / w));

    public static double AlignmentWeight(double dDeg, double u10Kmh, AttachmentParams? AP = null)
    {
        AP ??= SpreadParams.Default.Attachment;
        if (u10Kmh < AP.AlignWindKmh || !(dDeg > AP.AlignFullDeg)) return 1;
        double t = Math.Min(1, (dDeg - AP.AlignFullDeg) / (AP.AlignHalfDeg - AP.AlignFullDeg));
        return 1 - (1 - AP.AlignLowWeight) * t;
    }

    public static double AttachmentScore(double thetaEDeg, double trench, double wAlign, AttachmentParams? AP = null)
    {
        AP ??= SpreadParams.Default.Attachment;
        return LogisticS(thetaEDeg, AP.ThetaCentreDeg, AP.ThetaWidthDeg) * (trench > AP.TrenchFloor ? trench : AP.TrenchFloor) * wAlign;
    }

    public static double AmplifierGain(double a, double e, double sRes, double? gMax = null) =>
        1 + ((gMax ?? SpreadParams.Default.Attachment.GMax) - 1) * a * e * (1 - sRes);

    /// <summary>Exact exponential relaxation of the engagement toward A over dt.</summary>
    public static double RelaxEngagement(double e, double a, double dt, double? tau = null) =>
        dt > 0 ? a + (e - a) * FsMath.Exp(-dt / (tau ?? SpreadParams.Default.Attachment.TauE)) : e;

    // §7.8 Build-up

    public static double BuildFraction(double ageS, bool eruptive = false, BuildParams? BP = null)
    {
        BP ??= SpreadParams.Default.Build;
        double alpha = BP.AlphaPerMin * (eruptive ? BP.EruptiveAlphaFactor : 1);
        double b = ageS > 0 ? 1 - FsMath.Exp((-alpha * ageS) / 60) : 0;
        return b > BP.MinBuild ? b : BP.MinBuild;
    }

    /// <summary>Origin time of a line ignition of a given length.</summary>
    public static double LineIgnitionOrigin(double tIgn, double lengthM, BuildParams? BP = null)
    {
        BP ??= SpreadParams.Default.Build;
        double b0 = Math.Min(BP.LineMaxB0, Math.Max(0, lengthM) / BP.LineRefLengthM);
        return b0 > 0 ? tIgn + (60 * FsMath.Log(1 - b0)) / BP.AlphaPerMin : tIgn;
    }

    // The start of a fire by width and fuel (decision D44; not in the TypeScript, see BuildParams.ByWidthAndFuel)

    /// <summary>Share of full speed at the growth number <paramref name="g"/>.</summary>
    public static double ShareOf(double g, BuildParams? BP = null)
    {
        BP ??= SpreadParams.Default.Build;
        double b = 1 - FsMath.Exp(-g);
        return b > BP.MinBuild ? b : BP.MinBuild;
    }

    /// <summary>Growth rate (1/min) of the growth number. <paramref name="fam"/> is a family of <see cref="FuelCache"/>, the wind U10 in km/h, moisture in %, load in t/ha.</summary>
    public static double GrowthRate(int fam, double u10Kmh, double wrf, double mPct, double fineTha, bool eruptive = false, BuildParams? BP = null)
    {
        BP ??= SpreadParams.Default.Build;
        double k;
        if (fam == FuelCache.FamGrass) k = BP.GrassRate;
        else if (fam == FuelCache.FamHeath) k = BP.HeathRate;
        else if (fam == FuelCache.FamPine) k = BP.PineRate;
        else
        {
            double low = mPct > BP.ForestDampPct ? BP.ForestDamp : fineTha > BP.ForestHeavyTha ? BP.ForestDryHeavy : BP.ForestDryLight;
            double w = (u10Kmh / 3.6 / (wrf > 1 ? wrf : 1) - BP.ForestLowWindMs) / (BP.ForestHighWindMs - BP.ForestLowWindMs);
            k = low + (BP.ForestWindy - low) * (w < 0 ? 0 : w > 1 ? 1 : w);
        }
        return eruptive ? k * BP.EruptiveAlphaFactor : k;
    }

    /// <summary>Growth number at the ignition, from the greatest width (m) of what was lit; 0 for a point.</summary>
    public static double HeadStart(int fam, double widthM, double u10Kmh, double ratePerMin, BuildParams? BP = null)
    {
        BP ??= SpreadParams.Default.Build;
        if (!(widthM > 0)) return 0;
        double gMax = -FsMath.Log(1 - BP.LineMaxB0);
        double g;
        if (fam == FuelCache.FamGrass)
        {
            double u2 = Math.Min(BP.U2MaxMs, u10Kmh / 3.6 / BP.U10PerU2);
            g = -FsMath.Log(1 - FsMath.Exp(-(BP.GrassC0 + BP.GrassC1 * u2) / widthM));
        }
        else if (fam == FuelCache.FamHeath) g = -FsMath.Log(1 - 1 / (1 + BP.HeathA * FsMath.Exp(-BP.HeathB * widthM * widthM)));
        else g = ratePerMin * BP.WidthAgeMin * widthM / BP.WidthAgeM;
        return g < gMax ? g : gMax;
    }

    // Distance on the map of a distance along the ground (not in the TypeScript, see SpreadParams.RatesAlongGround)

    /// <summary>
    /// Metres on the map for one metre along the ground, in the map direction (<paramref name="ex"/>, <paramref name="ey"/>) (unit vector) on
    /// ground that rises by (<paramref name="gx"/>, <paramref name="gy"/>) metres for each metre east and north.
    /// </summary>
    public static double MapShare(double gx, double gy, double ex, double ey)
    {
        double rise = gx * ex + gy * ey;
        return 1 / Math.Sqrt(1 + rise * rise);
    }

    /// <summary>
    /// Metres along the ground for one metre on the map between two positions of a straight front, whose normal on the map is
    /// (<paramref name="nx"/>, <paramref name="ny"/>).
    /// </summary>
    public static double GroundShare(double gx, double gy, double nx, double ny)
    {
        double along = gy * nx - gx * ny;
        return Math.Sqrt((1 + gx * gx + gy * gy) / (1 + along * along));
    }

    // §7.9 VLS score and lee separation

    public static double LeeAlignment(double aspectDeg, double windToDeg) => double.IsNaN(aspectDeg) ? 0 : FsMath.Cos((aspectDeg - windToDeg) * Deg);

    /// <summary>VLS score; NaN U_ridge or moisture gives 0.</summary>
    public static double VlsScore(double slope30Deg, double lee, double uRidgeMs, double sRidge, double mPct, VlsParams? VP = null)
    {
        VP ??= SpreadParams.Default.Vls;
        if (!(sRidge > 0) || double.IsNaN(uRidgeMs) || double.IsNaN(mPct)) return 0;
        return
            Units.Smoothstep(VP.SlopeLoDeg, VP.SlopeHiDeg, slope30Deg) *
            Units.Smoothstep(FsMath.Cos(VP.AspectLoDeg * Deg), FsMath.Cos(VP.AspectHiDeg * Deg), lee) *
            Units.Smoothstep(VP.WindLoMs, VP.WindHiMs, uRidgeMs) *
            sRidge *
            Units.Smoothstep(VP.FuelWetPct, VP.FuelDryPct, mPct);
    }

    /// <summary>Lee separation weight.</summary>
    public static double LeeSeparation(double slope30Deg, double lee, double uRidgeMs, bool crestOk, SepParams? SP = null)
    {
        SP ??= SpreadParams.Default.Sep;
        if (!crestOk || double.IsNaN(uRidgeMs)) return 0;
        return
            Units.Smoothstep(SP.SlopeLoDeg, SP.SlopeHiDeg, slope30Deg) *
            Units.Smoothstep(FsMath.Cos(SP.LeeLoDeg * Deg), FsMath.Cos(SP.LeeHiDeg * Deg), lee) *
            Units.Smoothstep(SP.WindLoMs, SP.WindHiMs, uRidgeMs);
    }

    /// <summary>VLS lateral rate (m/s).</summary>
    public static double VlsLateralRate(double vls, double sinceActS, double periodS, VlsParams? VP = null)
    {
        VP ??= SpreadParams.Default.Vls;
        double v = (vls - 0.5) / 0.5;
        v = v < 0 ? 0 : v > 1 ? 1 : v;
        double mean = (VP.RateBaseKmh + VP.RateSpanKmh * v) / 3.6;
        return mean * (1 + VP.PulseAmplitude * FsMath.Sin((2 * Math.PI * sinceActS) / periodS));
    }

    // §7.10 Junctions, §7.4 breach, §8.10 N_c

    public static double JunctionGeometric(double theta0Deg) => 1 / FsMath.Sin((theta0Deg * Deg) / 2);

    public static double JunctionBoost(double theta0Deg, JunctionParams? JP = null)
    {
        JP ??= SpreadParams.Default.Junction;
        double g = theta0Deg > 0 ? JunctionGeometric(theta0Deg) : double.PositiveInfinity;
        return 1 + JP.BoostFraction * ((g < JP.GeomCap ? g : JP.GeomCap) - 1);
    }

    /// <summary>Wilson breach probability.</summary>
    public static double BreachProbability(double intensityKwm, double widthM, bool trees, BreachParams? BR = null)
    {
        BR ??= SpreadParams.Default.Breach;
        double z = FsMath.Exp(BR.C0 + BR.CI * intensityKwm - (trees ? BR.BTrees : BR.BOpen) * widthM);
        return z / (1 + z);
    }

    /// <summary>Byram convective number (capped).</summary>
    public static double ByramConvectiveNumber(double intensityKwm, double uAlongMs, double rosMs, double rho, double tempC, NcParams? NP = null)
    {
        NP ??= SpreadParams.Default.Nc;
        if (!(intensityKwm > 0)) return 0;
        double rel = uAlongMs - rosMs;
        if (!(rel > NP.MinRelWindMs)) rel = NP.MinRelWindMs;
        double nc = (2 * Physics.G * intensityKwm * 1000) / (rho * Physics.CP * (tempC + 273.15) * rel * rel * rel);
        return nc < NP.Cap ? nc : NP.Cap;
    }
}
