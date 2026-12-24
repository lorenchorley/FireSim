// src/atmosphere/plume.ts: C-Haines, plume rise and the pyroconvection threshold.
namespace Fs.Solver.Atmosphere;

public sealed class PlumeResult
{
    public required double TopASL { get; set; }
    public required double Rise { get; set; }
    public required double LclASL { get; set; }
    public required double ThetaLcl { get; set; }
    public required double MaxW { get; set; }
    [WireName("F0")] public required double F0 { get; set; }
    public required double B0 { get; set; }
    public required double W0 { get; set; }
}

public static class Plume
{
    public static (double Ch, double Ca, double Cb) CHaines(double t850, double t700, double td850)
    {
        double ca = 0.5 * (t850 - t700) - 2;
        double cb = Math.Min(30, t850 - td850) / 3 - 1;
        if (cb > 5) cb = 5 + (cb - 5) / 2;
        return (ca + cb, ca, cb);
    }

    /// <summary>Buoyancy flux (m4/s3) of a convective heat release (W).</summary>
    public static double BuoyancyFlux(double convectiveW, double rho, double tK) => (Physics.G * convectiveW) / (Math.PI * rho * Physics.CP * tK);

    /// <summary>Briggs plume rise (m): the smaller of the stable windy and the calm forms.</summary>
    public static (double Rise, double Windy, double Calm, double F) BriggsRise(double convectiveW, double U, double n2, double rho, double tK)
    {
        double F = BuoyancyFlux(convectiveW, rho, tK);
        double N2 = Math.Max(n2, AtmosParams.N2Floor);
        double N = Math.Sqrt(N2);
        double windy = U > 0 ? 2.6 * FsMath.Cbrt(F / (U * N2)) : double.PositiveInfinity;
        double calm = 5.0 * FsMath.Pow(F, 0.25) * FsMath.Pow(N, -0.75);
        return (Math.Min(windy, calm), windy, calm, F);
    }

    /// <summary>Byram convective number, I in W/m.</summary>
    public static double ByramNc(double intensityWm, double uAlong, double ros, double rho, double tK)
    {
        double d = Math.Max(uAlong - ros, 0.5);
        return Math.Min(100, (2 * Physics.G * intensityWm) / (rho * Physics.CP * tK * d * d * d));
    }

    /// <summary>1-D bent-over MTT top-hat plume, RK2 in z with 20 m steps through the stamp's sounding.</summary>
    public static PlumeResult PlumeColumn(BackgroundProfile p, double powerW, double burningArea, double zSource, double rhoSrc, double tSrcK)
    {
        var @out = new PlumeResult { TopASL = zSource, Rise = 0, LclASL = double.NaN, ThetaLcl = double.NaN, MaxW = 0, F0 = 0, B0 = 0, W0 = 0 };
        if (!(powerW > 0)) return @out;
        double F0 = BuoyancyFlux(AtmosParams.ChiC * powerW, rhoSrc, tSrcK);
        double b0 = Math.Max(AtmosParams.PlumeB0Min, Math.Sqrt(Math.Max(0, burningArea) / Math.PI));
        double w0 = Math.Max(AtmosParams.PlumeW0Min, FsMath.Cbrt(F0 / b0));
        @out.F0 = F0;
        @out.B0 = b0;
        @out.W0 = w0;
        var env = new double[2];
        var env0 = new double[2];
        void EnvAt(double z)
        {
            double agl = z - zSource;
            if (agl <= AtmosParams.FirstGuessLow) Profile.ProfileWind(p, Math.Max(10, agl), env);
            else
            {
                double[] a0 = env0;
                Profile.ProfileWind(p, Math.Max(10, agl), a0);
                Profile.ProfileWind(p, Math.Max(10, z - p.Zgp), env);
                double t = Units.Clamp((agl - AtmosParams.FirstGuessLow) / (AtmosParams.FirstGuessHigh - AtmosParams.FirstGuessLow), 0, 1);
                env[0] = a0[0] * (1 - t) + env[0] * t;
                env[1] = a0[1] * (1 - t) + env[1] * t;
            }
        }
        double z0 = zSource + 10;
        EnvAt(z0);
        // State: Q, M, F, Pu, Pv, W
        var s = new double[6];
        s[0] = b0 * b0 * w0;
        s[1] = b0 * b0 * w0 * w0;
        s[2] = F0;
        s[3] = s[0] * env[0];
        s[4] = s[0] * env[1];
        s[5] = s[0] * Profile.MixingRatioAt(p, z0);
        double N2At(double z)
        {
            double a = Profile.ThetaRaw(p, z - 10);
            double b = Profile.ThetaRaw(p, z + 10);
            return Math.Max((Physics.G / (0.5 * (a + b))) * ((b - a) / 20), AtmosParams.N2Floor);
        }
        bool Deriv(double z, double[] y, double[] d)
        {
            double Q = y[0];
            double M = y[1];
            if (!(Q > 0) || !(M > 0)) return false;
            double b = Q / Math.Sqrt(M);
            double w = M / Q;
            double up = y[3] / Q;
            double vp = y[4] / Q;
            EnvAt(z);
            double du = env[0] - up;
            double dv = env[1] - vp;
            double ve = AtmosParams.PlumeAlpha * Math.Abs(w) + AtmosParams.PlumeBeta * FsMath.Hypot(du, dv);
            double ent = 2 * b * ve;
            d[0] = ent;
            d[1] = (Q * y[2]) / M;
            d[2] = -Q * N2At(z);
            d[3] = ent * env[0];
            d[4] = ent * env[1];
            d[5] = ent * Profile.MixingRatioAt(p, z);
            return true;
        }
        var k1 = new double[6];
        var k2 = new double[6];
        var mid = new double[6];
        const double dz = AtmosParams.PlumeDz;
        double z = z0;
        @out.MaxW = w0;
        for (; z < zSource + AtmosParams.PlumeCap; z += dz)
        {
            if (!Deriv(z, s, k1)) break;
            for (int q = 0; q < 6; q++) mid[q] = s[q] + 0.5 * dz * k1[q];
            if (!Deriv(z + 0.5 * dz, mid, k2))
            {
                for (int q = 0; q < 6; q++) s[q] = mid[q];
                z += 0.5 * dz;
                break;
            }
            for (int q = 0; q < 6; q++) s[q] = s[q] + dz * k2[q];
            double Q = s[0];
            double M = s[1];
            if (!(M > 0) || !(Q > 0))
            {
                z += dz;
                break;
            }
            double w = M / Q;
            if (w > @out.MaxW) @out.MaxW = w;
            double zn = z + dz;
            if (double.IsNaN(@out.LclASL))
            {
                double gp = s[2] / Q;
                double thE = Profile.ThetaRaw(p, zn);
                double thP = thE + (gp * thE) / Physics.G;
                double pz = Profile.PressureAt(p, zn);
                double tpC = thP * Physics.Exner(pz) - 273.15;
                double es = Physics.Esat(tpC);
                double qsat = (0.622 * es) / Math.Max(1, pz - es);
                if (s[5] / Q >= qsat)
                {
                    @out.LclASL = zn;
                    @out.ThetaLcl = thP;
                }
            }
            if (w < AtmosParams.PlumeWStop)
            {
                z += dz;
                break;
            }
        }
        @out.TopASL = Math.Min(z, zSource + AtmosParams.PlumeCap);
        @out.Rise = @out.TopASL - zSource;
        return @out;
    }

    /// <summary>Pyrocumulonimbus firepower threshold (GW); null when the parcel never reaches free convection.</summary>
    public static (double Pft, double ZfcAGL)? PyroFirepowerThreshold(BackgroundProfile p, PlumeResult pl, double zSource)
    {
        if (!double.IsFinite(pl.LclASL) || !double.IsFinite(pl.ThetaLcl)) return null;
        const double dz = AtmosParams.PlumeDz;
        double z = pl.LclASL;
        double T = pl.ThetaLcl * Physics.Exner(Profile.PressureAt(p, z)); // K
        double zfc = double.NaN;
        for (; z < zSource + AtmosParams.PlumeCap; z += dz)
        {
            double pz = Profile.PressureAt(p, z);
            double th = T / Physics.Exner(pz);
            if (th >= Profile.ThetaRaw(p, z))
            {
                zfc = z;
                break;
            }
            // Saturated adiabatic lapse rate.
            double es = Physics.Esat(T - 273.15);
            double qs = (0.622 * es) / Math.Max(1, pz - es);
            double gm = (Physics.G * (1 + (Physics.LV * qs) / (Physics.RD * T))) / (Physics.CP + (Physics.LV * Physics.LV * qs * 0.622) / (Physics.RD * T * T));
            T -= gm * dz;
        }
        if (!double.IsFinite(zfc)) return null;
        double zfcAGL = zfc - zSource;
        var o = new double[2];
        double su = 0;
        int n = 0;
        for (double h = 10; h <= zfcAGL; h += 50)
        {
            Profile.ProfileWind(p, Math.Max(10, zSource + h - p.Zgp), o);
            su += FsMath.Hypot(o[0], o[1]);
            n++;
        }
        double U = n != 0 ? su / n : 0;
        double dTh = Profile.ThetaRaw(p, zfc) - Profile.ThetaRaw(p, zSource + 2);
        double zk = zfcAGL / 1000;
        return (AtmosParams.PftCoef * (zk * zk) * U * dTh, zfcAGL);
    }
}
