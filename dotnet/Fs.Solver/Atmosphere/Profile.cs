// src/atmosphere/profile.ts: the background vertical profile of wind, temperature and humidity.
using Fs.Solver.Terrain;

namespace Fs.Solver.Atmosphere;

public sealed class BackgroundProfile
{
    public required double Time { get; set; }
    public required double Zgp { get; set; }
    public required UpperAirSource Source { get; set; }
    public required bool Synthetic { get; set; }
    public required double SunElevation { get; set; }
    public required double[] Wz { get; set; }
    public required double[] Ws { get; set; }
    public required double[] Wu { get; set; }
    public required double[] Wv { get; set; }
    public required double U10 { get; set; }
    public required double V10 { get; set; }
    public required double[] Tz { get; set; }
    public required double[] Th { get; set; }
    public required double[] Thd { get; set; }
    public required double[] Qv { get; set; }
    public required double PSfc { get; set; }
    public required double T2 { get; set; }
    public required double Td2 { get; set; }
    public required double MixedLayer { get; set; }
    public required double NSquared { get; set; }
    public required double Froude { get; set; }
    public required double FroudeU { get; set; }
}

public sealed class KappaTable
{
    public required float[] Mag { get; set; }
    public required float[] Re { get; set; }
    public required float[] Im { get; set; }
}

public static class Profile
{
    /// <summary>Hybrid vertical coordinate: ln z below 500 m, continued linearly above.</summary>
    static double SCoord(double z)
    {
        const double zt = AtmosParams.LnInterpTopAGL;
        double zz = Math.Max(z, 1e-3);
        return zz < zt ? FsMath.Log(zz) : FsMath.Log(zt) + (zz - zt) / zt;
    }

    static double MixingRatio(double tdC, double pHpa)
    {
        double e = Physics.Esat(tdC);
        return (0.622 * e) / Math.Max(1, pHpa - e);
    }

    /// <summary>Pressure (hPa) at height z (m ASL) from the surface pressure at the grid point, ISA-shaped.</summary>
    public static double PressureAt(BackgroundProfile p, double z) => p.PSfc * (Physics.PressureIsa(z) / Physics.PressureIsa(p.Zgp));

    public static BackgroundProfile BuildProfile(WeatherHour w, WeatherSeries series, double zDomainMin, double relief)
    {
        double zgp = series.SourceElevation ?? zDomainMin;
        double sun = Solar.SolarPosition(w.Time, series.Location.Lat, series.Location.Lon).Elevation;
        var levels = new List<PressureLevelData>();
        foreach (PressureLevelData l in w.PressureLevels ?? [])
        {
            if (double.IsFinite(l.Height) && double.IsFinite(l.Temperature) && l.Height - zgp >= AtmosParams.DropLevelsBelowAGL) levels.Add(l);
        }
        UpperAirSource? declared = series.UpperAirSource;
        bool hasLevels = levels.Count > 0
            && (declared == UpperAirSource.Model || declared == UpperAirSource.Preset || (declared == null && levels.Count >= 3));
        UpperAirSource source = hasLevels ? (declared ?? UpperAirSource.Model)
            : declared == UpperAirSource.Synthetic ? UpperAirSource.Synthetic
            : declared == null ? UpperAirSource.None : UpperAirSource.Synthetic;
        bool synthetic = !hasLevels;

        // wind samples
        var samples = new List<(double Z, double U, double V)>();
        var (u10, v10) = Units.WindToUV(Math.Max(0, w.WindSpeed10), w.WindDir10);
        samples.Add((10, u10, v10));
        foreach (WindAtHeight p in w.WindProfile ?? [])
        {
            if (!double.IsFinite(p.Speed) || !double.IsFinite(p.Dir) || !(p.HeightAGL > 10)) continue;
            var (u, v) = Units.WindToUV(p.Speed, p.Dir);
            samples.Add((p.HeightAGL, u, v));
        }
        if (hasLevels)
        {
            foreach (PressureLevelData l in levels)
            {
                if (!double.IsFinite(l.WindSpeed) || !double.IsFinite(l.WindDir)) continue;
                var (u, v) = Units.WindToUV(l.WindSpeed, l.WindDir);
                samples.Add((l.Height - zgp, u, v));
            }
        }
        var dedup = new List<(double Z, double U, double V)>();
        foreach (var s in samples.OrderBy(x => x.Z)) // a stable sort, as in the TypeScript
            if (dedup.Count == 0 || s.Z - dedup[^1].Z > 1) dedup.Add(s);
        // Synthetic upper air: extend with the power law up to synthTopAGL.
        if (synthetic)
        {
            var top = dedup[^1];
            if (top.Z < AtmosParams.SynthTopAGL)
            {
                double f = FsMath.Pow(AtmosParams.SynthTopAGL / top.Z, AtmosParams.SynthExponent);
                foreach (double z in (ReadOnlySpan<double>)[200, 350, 500, 700, AtmosParams.SynthTopAGL])
                {
                    if (z <= top.Z) continue;
                    double g = z == AtmosParams.SynthTopAGL ? f : FsMath.Pow(z / top.Z, AtmosParams.SynthExponent);
                    dedup.Add((z, top.U * g, top.V * g));
                }
            }
        }
        int nw = dedup.Count;
        var wz = new double[nw];
        var wsC = new double[nw];
        var wu = new double[nw];
        var wv = new double[nw];
        for (int q = 0; q < nw; q++)
        {
            wz[q] = dedup[q].Z;
            wsC[q] = SCoord(dedup[q].Z);
            wu[q] = dedup[q].U;
            wv[q] = dedup[q].V;
        }

        // potential temperature and humidity samples
        double pSfc = w.SurfacePressure is double sp && sp > 300 ? sp : Physics.PressureIsa(zgp);
        double t2 = w.Temperature;
        double td2 = w.DewPoint ?? Physics.DewPointC(w.Temperature, w.RelativeHumidity);
        double th2 = Physics.Theta(t2, pSfc);
        double q2 = MixingRatio(td2, pSfc);
        double blh = w.BoundaryLayerHeight is double h0 && h0 > 0 ? h0 : AtmosParams.DefaultMixedLayer;
        bool day = sun > AtmosParams.DaySunDeg;
        var tSamples = new List<(double Z, double Th, double Q)>();
        double lapse = AtmosParams.SynthLapseKPerKm / 1000;
        if (hasLevels)
        {
            tSamples.Add((zgp + 2, th2, q2));
            foreach (PressureLevelData l in levels)
            {
                double td = l.DewPoint ?? Physics.DewPointC(l.Temperature, Units.Clamp(l.RelativeHumidity, 1, 100));
                tSamples.Add((l.Height, Physics.Theta(l.Temperature, l.HPa), MixingRatio(td, l.HPa)));
            }
            tSamples = [.. tSamples.OrderBy(x => x.Z)];
        }
        else
        {
            double zMix = day ? blh : 0;
            double QAbove(double z)
            {
                double pz = pSfc * (Physics.PressureIsa(z) / Physics.PressureIsa(zgp));
                double T = (th2 + lapse * Math.Max(0, z - zgp - zMix)) * Physics.Exner(pz) - 273.15;
                return (0.622 * (AtmosParams.SynthRhAbove / 100) * Physics.Esat(T)) / Math.Max(1, pz - Physics.Esat(T));
            }
            if (day)
            {
                tSamples.Add((zgp - 3000, th2, q2));
                tSamples.Add((zgp + 2, th2, q2));
                tSamples.Add((zgp + zMix, th2, q2));
                tSamples.Add((zgp + zMix + 1, th2 + lapse, QAbove(zgp + zMix + 1)));
                tSamples.Add((zgp + 16000, th2 + lapse * (16000 - zMix), QAbove(zgp + 16000)));
            }
            else
            {
                tSamples.Add((zgp - 3000, th2 - lapse * 3002, q2));
                tSamples.Add((zgp + 2, th2, q2));
                tSamples.Add((zgp + 16000, th2 + lapse * 15998, QAbove(zgp + 16000)));
            }
        }
        // Extensions below and above the model samples (gradients clamped to stable values).
        if (hasLevels)
        {
            var lo = tSamples[0];
            (double Z, double Th, double Q) lo2 = tSamples.Count > 1 ? tSamples[1] : (lo.Z + 1000, lo.Th + 3.3, lo.Q);
            double gLo = Units.Clamp((lo2.Th - lo.Th) / (lo2.Z - lo.Z), 0, AtmosParams.ProfileGradMax);
            tSamples.Insert(0, (lo.Z - 3000, lo.Th - gLo * 3000, lo.Q));
            var hi = tSamples[^1];
            var hi2 = tSamples[^2];
            double gHi = Units.Clamp((hi.Th - hi2.Th) / (hi.Z - hi2.Z), lapse, AtmosParams.ProfileGradMax);
            tSamples.Add((Math.Max(hi.Z + 1000, zgp + 16000), hi.Th + gHi * (Math.Max(hi.Z + 1000, zgp + 16000) - hi.Z), hi.Q * AtmosParams.TopHumidityFactor));
        }
        int nt = tSamples.Count;
        var tz = new double[nt];
        var th = new double[nt];
        var thd = new double[nt];
        var qv = new double[nt];
        for (int q = 0; q < nt; q++)
        {
            tz[q] = tSamples[q].Z;
            th[q] = tSamples[q].Th;
            qv[q] = tSamples[q].Q;
        }
        // Non-decreasing copy (a superadiabatic 2 m value is mixed into the layer above).
        thd[nt - 1] = th[nt - 1];
        for (int q = nt - 2; q >= 0; q--) thd[q] = Math.Min(th[q], thd[q + 1]);

        var prof = new BackgroundProfile
        {
            Time = w.Time,
            Zgp = zgp,
            Source = source,
            Synthetic = synthetic,
            SunElevation = sun,
            Wz = wz,
            Ws = wsC,
            Wu = wu,
            Wv = wv,
            U10 = u10,
            V10 = v10,
            Tz = tz,
            Th = th,
            Thd = thd,
            Qv = qv,
            PSfc = pSfc,
            T2 = t2,
            Td2 = td2,
            MixedLayer = day ? blh : AtmosParams.NightZi,
            NSquared = 0,
            Froude = double.PositiveInfinity,
            FroudeU = 0,
        };
        // relief-layer stability and Froude number
        double zLo = zDomainMin;
        double h = Math.Max(relief, 1);
        double thLo = ThetaRaw(prof, zLo);
        double thHi = ThetaRaw(prof, zLo + h);
        double n2 = (Physics.G / (0.5 * (thLo + thHi))) * ((thHi - thLo) / h);
        var @out = new double[2];
        ProfileWind(prof, Math.Max(10, zLo + h - zgp), @out);
        double U = FsMath.Hypot(@out[0], @out[1]);
        prof.NSquared = n2;
        prof.FroudeU = U;
        prof.Froude = U / (Math.Sqrt(Math.Max(n2, AtmosParams.N2Floor)) * h);
        return prof;
    }

    static (double U, double V) Wind(BackgroundProfile p, double zAgl)
    {
        int n = p.Wz.Length;
        const double z0 = AtmosParams.OpenZ0;
        if (zAgl <= p.Wz[0])
        {
            // Log law below the 10 m sample.
            double f = zAgl <= z0 ? 0 : FsMath.Log(zAgl / z0) / FsMath.Log(p.Wz[0] / z0);
            return (p.Wu[0] * f, p.Wv[0] * f);
        }
        if (zAgl >= p.Wz[n - 1]) return (p.Wu[n - 1], p.Wv[n - 1]);
        int q = 0;
        while (q < n - 2 && p.Wz[q + 1] < zAgl) q++;
        double t = (SCoord(zAgl) - p.Ws[q]) / (p.Ws[q + 1] - p.Ws[q]);
        return (p.Wu[q] + (p.Wu[q + 1] - p.Wu[q]) * t, p.Wv[q] + (p.Wv[q + 1] - p.Wv[q]) * t);
    }

    /// <summary>The wind of the grid-point column at a height AGL, into out[0..1].</summary>
    public static void ProfileWind(BackgroundProfile p, double zAgl, double[] @out)
    {
        var (u, v) = Wind(p, zAgl);
        @out[0] = u;
        @out[1] = v;
    }

    public static void ProfileWind(BackgroundProfile p, double zAgl, float[] @out)
    {
        var (u, v) = Wind(p, zAgl);
        @out[0] = (float)u;
        @out[1] = (float)v;
    }

    static double InterpT(double[] z, double[] v, double x)
    {
        int n = z.Length;
        if (x <= z[0]) return v[0];
        if (x >= z[n - 1]) return v[n - 1];
        int q = 0;
        while (q < n - 2 && z[q + 1] < x) q++;
        return v[q] + ((v[q + 1] - v[q]) * (x - z[q])) / (z[q + 1] - z[q]);
    }

    /// <summary>Raw environmental potential temperature at z ASL (diagnostics).</summary>
    public static double ThetaRaw(BackgroundProfile p, double zAsl) => InterpT(p.Tz, p.Th, zAsl);
    /// <summary>Non-decreasing potential temperature at z ASL, for the 3-D dynamics.</summary>
    public static double ThetaEnv(BackgroundProfile p, double zAsl) => InterpT(p.Tz, p.Thd, zAsl);
    /// <summary>Mixing ratio (kg/kg) at z ASL.</summary>
    public static double MixingRatioAt(BackgroundProfile p, double zAsl) => InterpT(p.Tz, p.Qv, zAsl);

    public static double DThetaEnvDz(BackgroundProfile p, double zAsl, double dz = 10) => (ThetaEnv(p, zAsl + dz) - ThetaEnv(p, zAsl - dz)) / (2 * dz);

    /// <summary>Environmental temperature (deg C) at z ASL from the raw profile.</summary>
    public static double TempAt(BackgroundProfile p, double zAsl) => ThetaRaw(p, zAsl) * Physics.Exner(PressureAt(p, zAsl)) - 273.15;

    public static double NSquaredBetween(BackgroundProfile p, double z0, double z1)
    {
        double a = ThetaRaw(p, z0);
        double b = ThetaRaw(p, z1);
        return (Physics.G / (0.5 * (a + b))) * ((b - a) / (z1 - z0));
    }

    /// <summary>Open log-law ratio ln(10/z0)/ln(z/z0), the fallback of kappa.</summary>
    public static double LogLawKappa(double z)
    {
        const double z0 = AtmosParams.OpenZ0;
        return FsMath.Log(10 / z0) / FsMath.Log(Math.Max(z, 10) / z0);
    }

    /// <summary>Kappa lookup tables of one stamp at 1 m steps: magnitude and the complex factor (with the veer).</summary>
    public static KappaTable KappaTable(BackgroundProfile p, double[] levelZ, double zMax = 400)
    {
        int size = FsConv.ToInt32(zMax + 1);
        var mag = new float[size];
        var re = new float[size];
        var im = new float[size];
        var @out = new double[2];
        var lu = new double[levelZ.Length];
        var lv = new double[levelZ.Length];
        for (int k = 0; k < levelZ.Length; k++)
        {
            ProfileWind(p, levelZ[k], @out);
            lu[k] = @out[0];
            lv[k] = @out[1];
        }
        double s10 = FsMath.Hypot(p.U10, p.V10);
        for (int z = 0; z <= zMax; z++)
        {
            double u;
            double v;
            if (z <= levelZ[0])
            {
                u = lu[0];
                v = lv[0];
            }
            else
            {
                int k = 0;
                while (k < levelZ.Length - 2 && levelZ[k + 1] < z) k++;
                double t = Units.Clamp((z - levelZ[k]) / (levelZ[k + 1] - levelZ[k]), 0, 1);
                u = lu[k] + (lu[k + 1] - lu[k]) * t;
                v = lv[k] + (lv[k + 1] - lv[k]) * t;
            }
            double sp = FsMath.Hypot(u, v);
            if (sp < AtmosParams.KappaMinSpeed)
            {
                mag[z] = (float)LogLawKappa(z);
                re[z] = mag[z];
                im[z] = 0;
            }
            else
            {
                mag[z] = (float)(s10 / sp);
                if (s10 >= AtmosParams.KappaMinSpeed)
                {
                    double d = sp * sp;
                    re[z] = (float)((p.U10 * u + p.V10 * v) / d);
                    im[z] = (float)((p.V10 * u - p.U10 * v) / d);
                }
                else
                {
                    re[z] = mag[z];
                    im[z] = 0;
                }
            }
        }
        return new KappaTable { Mag = mag, Re = re, Im = im };
    }

    /// <summary>Kappa at height z from a table (linear).</summary>
    public static double KappaLookup(float[] tab, double z)
    {
        if (double.IsNaN(z)) return double.NaN;
        int n = tab.Length - 1;
        double zc = z < 0 ? 0 : z > n ? n : z;
        int i = Math.Min(n - 1, FsConv.ToInt32(Math.Floor(zc)));
        double t = zc - i;
        return tab[i] + ((double)tab[i + 1] - tab[i]) * t;
    }

    /// <summary>alpha_v / alpha_h from the relief-layer Froude number: clamp(1/Fr, 1, 10); not finite gives 1.</summary>
    public static double AlphaVRatio(BackgroundProfile p)
    {
        double r = Units.Clamp(1 / p.Froude, 1, AtmosParams.AlphaVMaxRatio);
        return double.IsFinite(r) ? r : 1;
    }
}
