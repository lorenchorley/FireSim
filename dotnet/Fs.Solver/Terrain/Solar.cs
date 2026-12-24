// src/terrain/solar.ts: sun position, clear-sky irradiance, shadows and insolation of the terrain.
using System.Runtime.CompilerServices;

namespace Fs.Solver.Terrain;

using Terrain = Fs.Solver.Core.Terrain;

public sealed class SolarPosition
{
    public required double Azimuth { get; set; }
    public required double Elevation { get; set; }
    public required double TrueElevation { get; set; }
    public required double Declination { get; set; }
    public required double EquationOfTime { get; set; }
    public required double HourAngle { get; set; }
    public required double DistanceAU { get; set; }
}

public sealed class SunTimes
{
    public required double Sunrise { get; set; }
    public required double SolarNoon { get; set; }
    public required double Sunset { get; set; }
    public required double DayLengthHours { get; set; }
    public required double NoonElevation { get; set; }
}

public sealed class Irradiance
{
    public required double Ghi { get; set; }
    public required double Dni { get; set; }
    public required double Dhi { get; set; }
}

public class InsolationOptions
{
    public double? Ghi { get; set; }
    public double? CloudCover { get; set; }
    public double? Albedo { get; set; }
    public double? LinkeTurbidity { get; set; }
    public LatLon? Location { get; set; }
}

public sealed class DailyInsolationOptions : InsolationOptions
{
    public double? StepMinutes { get; set; }
}

public sealed class InsolationResult
{
    public required float[] Total { get; set; }
    public required float[] Direct { get; set; }
    public required byte[] Shaded { get; set; }
    public required double SunAzimuth { get; set; }
    public required double SunElevation { get; set; }
    public required double Ghi { get; set; }
    public required double Dni { get; set; }
    public required double Dhi { get; set; }
}

public sealed class DailyInsolation
{
    public required float[] Energy { get; set; }
    public required float[] SunHours { get; set; }
}

public static class Solar
{
    public const double SolarConstant = 1361;
    public const double MaxClearSkyRatio = 1.2;

    const double DayMs = 86400000;
    static double Deg => Units.Deg;
    static double Rad => Units.Rad;

    /// <summary>Declination (deg), equation of time (min) and Earth-Sun distance (AU) at a Unix time (NOAA / Meeus).</summary>
    static (double Decl, double Eot, double R) SolarEphemeris(double timeMs)
    {
        double jd = timeMs / DayMs + 2440587.5;
        double T = (jd - 2451545) / 36525;
        double L0 = (((280.46646 + T * (36000.76983 + T * 0.0003032)) % 360) + 360) % 360;
        double M = 357.52911 + T * (35999.05029 - 0.0001537 * T);
        double e = 0.016708634 - T * (0.000042037 + 0.0000001267 * T);
        double Mr = M * Deg;
        double C =
            FsMath.Sin(Mr) * (1.914602 - T * (0.004817 + 0.000014 * T)) + FsMath.Sin(2 * Mr) * (0.019993 - 0.000101 * T) + FsMath.Sin(3 * Mr) * 0.000289;
        double trueLong = L0 + C;
        double v = (M + C) * Deg;
        double r = (1.000001018 * (1 - e * e)) / (1 + e * FsMath.Cos(v));
        double omega = (125.04 - 1934.136 * T) * Deg;
        double lambda = (trueLong - 0.00569 - 0.00478 * FsMath.Sin(omega)) * Deg;
        double eps0 = 23 + (26 + (21.448 - T * (46.815 + T * (0.00059 - T * 0.001813))) / 60) / 60;
        double eps = (eps0 + 0.00256 * FsMath.Cos(omega)) * Deg;
        double decl = FsMath.Asin(FsMath.Sin(eps) * FsMath.Sin(lambda)) * Rad;
        double tanHalf = FsMath.Tan(eps / 2);
        double y = tanHalf * tanHalf;
        double L0r = L0 * Deg;
        double eot =
            4 *
            Rad *
            (y * FsMath.Sin(2 * L0r) -
                2 * e * FsMath.Sin(Mr) +
                4 * e * y * FsMath.Sin(Mr) * FsMath.Cos(2 * L0r) -
                0.5 * y * y * FsMath.Sin(4 * L0r) -
                1.25 * e * e * FsMath.Sin(2 * Mr));
        return (decl, eot, r);
    }

    /// <summary>NOAA atmospheric refraction correction (deg) for a geometric elevation (deg).</summary>
    static double Refraction(double el)
    {
        if (el > 85) return 0;
        double te = FsMath.Tan(el * Deg);
        double arcsec;
        if (el > 5) arcsec = 58.1 / te - 0.07 / FsMath.Pow(te, 3) + 0.000086 / FsMath.Pow(te, 5);
        else if (el > -0.575) arcsec = 1735 + el * (-518.2 + el * (103.4 + el * (-12.79 + el * 0.711)));
        else arcsec = -20.772 / te;
        return arcsec / 3600;
    }

    /// <summary>Position of the sun at a Unix time (ms, UTC); azimuth clockwise from north, elevation refracted.</summary>
    public static SolarPosition SolarPosition(double timeMs, double lat, double lon)
    {
        var (decl, eot, r) = SolarEphemeris(timeMs);
        double minutesUtc = (((timeMs % DayMs) + DayMs) % DayMs) / 60000;
        double tst = minutesUtc + eot + 4 * lon; // true solar time (min)
        double ha = tst / 4 - 180;
        ha = ((((ha + 180) % 360) + 360) % 360) - 180;
        double phi = lat * Deg;
        double d = decl * Deg;
        double H = ha * Deg;
        double cosZ = Math.Min(1, Math.Max(-1, FsMath.Sin(phi) * FsMath.Sin(d) + FsMath.Cos(phi) * FsMath.Cos(d) * FsMath.Cos(H)));
        double trueEl = 90 - FsMath.Acos(cosZ) * Rad;
        double az = FsMath.Atan2(-FsMath.Sin(H) * FsMath.Cos(d), FsMath.Sin(d) * FsMath.Cos(phi) - FsMath.Cos(d) * FsMath.Cos(H) * FsMath.Sin(phi)) * Rad;
        if (az < 0) az += 360;
        return new SolarPosition
        {
            Azimuth = az >= 360 ? 0 : az,
            Elevation = trueEl + Refraction(trueEl),
            TrueElevation = trueEl,
            Declination = decl,
            EquationOfTime = eot,
            HourAngle = ha,
            DistanceAU = r,
        };
    }

    /// <summary>Sunrise, solar noon and sunset for the local mean solar day containing <c>timeMs</c>.</summary>
    public static SunTimes SunTimes(double timeMs, double lat, double lon)
    {
        double lonMin = 4 * lon;
        double day = Math.Floor((timeMs / 60000 + lonMin) / 1440);
        double dayStartUtc = day * DayMs;
        double noon = dayStartUtc + (720 - lonMin) * 60000;
        for (int it = 0; it < 2; it++) noon = dayStartUtc + (720 - lonMin - SolarEphemeris(noon).Eot) * 60000;
        double noonEl = SolarPosition(noon, lat, lon).Elevation;
        double phi = lat * Deg;
        double cosZs = FsMath.Cos(90.833 * Deg);
        double Event(int sign)
        {
            double t = noon;
            for (int it = 0; it < 3; it++)
            {
                var eph = SolarEphemeris(t);
                double d = eph.Decl * Deg;
                double c = (cosZs - FsMath.Sin(phi) * FsMath.Sin(d)) / (FsMath.Cos(phi) * FsMath.Cos(d));
                if (c > 1 || c < -1) return c > 1 ? double.NegativeInfinity : double.PositiveInfinity; // polar night / polar day
                double haDeg = FsMath.Acos(c) * Rad;
                double eventNoon = dayStartUtc + (720 - lonMin - eph.Eot) * 60000;
                t = eventNoon + sign * haDeg * 4 * 60000;
            }
            return t;
        }
        double rise = Event(-1);
        double set = Event(1);
        if (!double.IsFinite(rise) || !double.IsFinite(set))
        {
            bool polarDay = rise == double.PositiveInfinity || set == double.PositiveInfinity;
            return new SunTimes { Sunrise = JsRules.NaN, Sunset = JsRules.NaN, SolarNoon = noon, DayLengthHours = polarDay ? 24 : 0, NoonElevation = noonEl };
        }
        return new SunTimes { Sunrise = rise, Sunset = set, SolarNoon = noon, DayLengthHours = (set - rise) / 3600000, NoonElevation = noonEl };
    }

    /// <summary>Extraterrestrial normal irradiance (W/m2) at an Earth-Sun distance (AU).</summary>
    public static double Extraterrestrial(double distanceAU) => SolarConstant / (distanceAU * distanceAU);

    /// <summary>Kasten and Young (1989) relative optical air mass. Infinity below the horizon.</summary>
    public static double AirMass(double elevationDeg)
    {
        if (elevationDeg <= 0) return double.PositiveInfinity;
        double z = 90 - elevationDeg;
        return 1 / (FsMath.Cos(z * Deg) + 0.50572 * FsMath.Pow(96.07995 - z, -1.6364));
    }

    /// <summary>Haurwitz (1945) clear-sky GHI (W/m2).</summary>
    public static double ClearSkyGhiHaurwitz(double elevationDeg)
    {
        if (elevationDeg <= 0) return 0;
        double cz = FsMath.Sin(elevationDeg * Deg);
        return 1098 * cz * FsMath.Exp(-0.057 / cz);
    }

    /// <summary>Ineichen and Perez (2002) clear-sky irradiance.</summary>
    public static Irradiance ClearSkyIrradiance(double elevationDeg, double altitude = 0, double linkeTurbidity = 3, double distanceAU = 1)
    {
        if (elevationDeg <= 0) return new Irradiance { Ghi = 0, Dni = 0, Dhi = 0 };
        double cz = FsMath.Sin(elevationDeg * Deg);
        // Absolute (pressure-corrected) air mass, standard atmosphere scale height 8434.5 m (as in pvlib).
        double am = AirMass(elevationDeg) * FsMath.Exp(-altitude / 8434.5);
        double i0 = Extraterrestrial(distanceAU);
        double tl = linkeTurbidity;
        double fh1 = FsMath.Exp(-altitude / 8000);
        double fh2 = FsMath.Exp(-altitude / 1250);
        double cg1 = 5.09e-5 * altitude + 0.868;
        double cg2 = 3.92e-5 * altitude + 0.0387;
        double ghi = Math.Max(0, cg1 * i0 * cz * FsMath.Exp(-cg2 * am * (fh1 + fh2 * (tl - 1))));
        double b = 0.664 + 0.163 / fh1;
        double dni1 = Math.Max(0, b * i0 * FsMath.Exp(-0.09 * am * (tl - 1)));
        // Second beam estimate from the global (Ineichen and Perez 2002, eq. 9).
        double dni2 = (ghi * Math.Max(0, 1 - (0.1 - 0.2 * FsMath.Exp(-tl)) / (0.1 + 0.882 / fh1))) / cz;
        double dni = Math.Min(dni1, dni2);
        return new Irradiance { Ghi = ghi, Dni = dni, Dhi = Math.Max(0, ghi - dni * cz) };
    }

    /// <summary>Kasten and Czeplak (1980) GHI reduction by cloud cover (%).</summary>
    public static double CloudAttenuation(double cloudCover) => 1 - 0.75 * FsMath.Pow(Math.Min(1, Math.Max(0, cloudCover / 100)), 3.4);

    /// <summary>Erbs et al. (1982) decomposition of GHI into DNI and DHI from the clearness index.</summary>
    public static Irradiance ErbsDecomposition(double ghi, double elevationDeg, double distanceAU = 1)
    {
        if (elevationDeg <= 0 || ghi <= 0) return new Irradiance { Ghi = Math.Max(0, ghi), Dni = 0, Dhi = Math.Max(0, ghi) };
        double cz = FsMath.Sin(elevationDeg * Deg);
        double i0h = Extraterrestrial(distanceAU) * Math.Max(cz, 0.065);
        double kt = Math.Min(1, ghi / i0h);
        double kd;
        if (kt <= 0.22) kd = 1 - 0.09 * kt;
        else if (kt <= 0.8) kd = 0.9511 - 0.1604 * kt + 4.388 * (kt * kt) - 16.638 * FsMath.Pow(kt, 3) + 12.336 * FsMath.Pow(kt, 4);
        else kd = 0.165;
        double dhi = kd * ghi;
        double dni = Math.Min((ghi - dhi) / Math.Max(cz, 0.065), Extraterrestrial(distanceAU));
        return new Irradiance { Ghi = ghi, Dni = Math.Max(0, dni), Dhi = dhi };
    }

    /// <summary>
    /// Partition the grid into parallel digital lines along (ux, uy) and call <c>cb</c> for each with its cells ordered along +u.
    /// <c>shift</c> is the displacement (m) from each cell centre to the exact line along the minor axis.
    /// </summary>
    static void ForEachDigitalLine(int nx, int ny, double h, double ux, double uy, int[] buf, double[] shift, Action<int[], double[], int, bool> cb)
    {
        bool rowMajor = Math.Abs(uy) >= Math.Abs(ux); // step one row at a time; minor axis = x
        int nMajor = rowMajor ? ny : nx;
        int nMinor = rowMajor ? nx : ny;
        double m = rowMajor ? ux / uy : uy / ux;
        var off = new int[nMajor];
        var frac = new double[nMajor];
        double omin = 0;
        double omax = 0;
        for (int a = 0; a < nMajor; a++)
        {
            double exact = a * m;
            double o = FsConv.Round(exact);
            off[a] = FsConv.ToInt32(o);
            frac[a] = (exact - o) * h; // exact - rounded, in metres along the minor axis
            if (o < omin) omin = o;
            if (o > omax) omax = o;
        }
        bool forward = rowMajor ? uy > 0 : ux > 0;
        int first = -FsConv.ToInt32(omax);
        int last = nMinor - 1 - FsConv.ToInt32(omin);
        for (int L = first; L <= last; L++)
        {
            int len = 0;
            for (int aa = 0; aa < nMajor; aa++)
            {
                int a = forward ? aa : nMajor - 1 - aa;
                int b = L + off[a];
                if (b >= 0 && b < nMinor)
                {
                    buf[len] = rowMajor ? a * nx + b : b * nx + a;
                    shift[len] = frac[a];
                    len++;
                }
            }
            if (len != 0) cb(buf, shift, len, rowMajor);
        }
    }

    sealed class TerrainSolarCache
    {
        /// <summary>Least recently used first.</summary>
        public readonly List<(string Key, float[] Shadow)> Shadows = new();
        public readonly Dictionary<int, float[]> Svf = new();
    }

    static readonly ConditionalWeakTable<Terrain, TerrainSolarCache> SolarCache = new();
    const int MaxShadowCache = 12;

    /// <summary>
    /// Cast-shadow fraction per cell (0 sunlit, 1 in the shadow of other terrain). Cached per terrain and sun position (0.01 deg):
    /// the returned array is shared, read only.
    /// </summary>
    public static float[] CastShadows(Terrain terrain, double sunAzimuth, double sunElevation)
    {
        TerrainSolarCache cache = SolarCache.GetOrCreateValue(terrain);
        string key = JsRules.ToFixed(sunAzimuth, 2) + "|" + JsRules.ToFixed(sunElevation, 2);
        lock (cache)
        {
            for (int i = 0; i < cache.Shadows.Count; i++)
            {
                var entry = cache.Shadows[i];
                if (!string.Equals(entry.Key, key, StringComparison.Ordinal)) continue;
                cache.Shadows.RemoveAt(i); // LRU refresh
                cache.Shadows.Add(entry);
                return entry.Shadow;
            }
        }
        GridSpec grid = terrain.Grid;
        float[] z = terrain.Elevation;
        int nx = grid.Nx, ny = grid.Ny;
        double h = grid.CellSize, x0 = grid.X0, y0 = grid.Y0;
        int n = nx * ny;
        var @out = new float[n];
        if (sunElevation <= 0) Array.Fill(@out, 1f);
        else if (sunElevation < 89.9)
        {
            double a = sunAzimuth * Deg;
            double sx = FsMath.Sin(a); // horizontal unit vector TOWARD the sun
            double sy = FsMath.Cos(a);
            double tanE = FsMath.Tan(sunElevation * Deg);
            // Soft shadow edge: the fraction ramps to 1 half a cell's sun-ray drop below the shadow surface.
            double invBand = 1 / (0.5 * h * tanE + 0.05);
            var buf = new int[Math.Max(nx, ny)];
            var shift = new double[Math.Max(nx, ny)];
            float[] dzdx = terrain.Dzdx, dzdy = terrain.Dzdy;
            // Lines ordered along +(sx, sy) go toward the sun; sweep them from the sun end backwards.
            ForEachDigitalLine(nx, ny, h, sx, sy, buf, shift, (line, sh, len, minorIsX) =>
            {
                double S = double.NegativeInfinity;
                double sPrev = 0;
                for (int t = len - 1; t >= 0; t--)
                {
                    int k = line[t];
                    double ex = minorIsX ? sh[t] : 0;
                    double ey = minorIsX ? 0 : sh[t];
                    double zk = z[k] + dzdx[k] * ex + dzdy[k] * ey;
                    double s = (x0 + (k % nx) * h + ex) * sx + (y0 + (k / nx) * h + ey) * sy;
                    if (t == len - 1)
                    {
                        @out[k] = 0;
                        S = zk;
                    }
                    else
                    {
                        double up = S - (sPrev - s) * tanE;
                        double f = (up - zk) * invBand;
                        @out[k] = (float)(f <= 0 ? 0 : f >= 1 ? 1 : f);
                        S = up > zk ? up : zk;
                    }
                    sPrev = s;
                }
            });
        }
        lock (cache)
        {
            int at = cache.Shadows.FindIndex(e => string.Equals(e.Key, key, StringComparison.Ordinal));
            if (at >= 0) cache.Shadows[at] = (key, @out);
            else cache.Shadows.Add((key, @out));
            if (cache.Shadows.Count > MaxShadowCache) cache.Shadows.RemoveAt(0);
        }
        return @out;
    }

    /// <summary>Dozier and Frew (1990) sky-view factor per cell, computed once per terrain (read only).</summary>
    public static float[] SkyViewFactor(Terrain terrain, int directions = 16)
    {
        TerrainSolarCache cache = SolarCache.GetOrCreateValue(terrain);
        lock (cache)
        {
            if (cache.Svf.TryGetValue(directions, out float[]? hit)) return hit;
        }
        GridSpec grid = terrain.Grid;
        float[] z = terrain.Elevation, dzdx = terrain.Dzdx, dzdy = terrain.Dzdy;
        int nx = grid.Nx, ny = grid.Ny;
        double h = grid.CellSize, x0 = grid.X0, y0 = grid.Y0;
        int n = nx * ny;
        var acc = new float[n];
        var cosS = new float[n];
        for (int k = 0; k < n; k++)
        {
            double p = dzdx[k], q = dzdy[k];
            cosS[k] = (float)(1 / Math.Sqrt(1 + p * p + q * q));
        }
        var buf = new int[Math.Max(nx, ny)];
        var shift = new double[Math.Max(nx, ny)];
        var pos = new double[Math.Max(nx, ny)];
        var zl = new double[Math.Max(nx, ny)];
        var stack = new int[Math.Max(nx, ny)];
        const double halfPi = Math.PI / 2;
        for (int d = 0; d < directions; d++)
        {
            double phi = (d * 2 * Math.PI) / directions;
            double ux = FsMath.Sin(phi);
            double uy = FsMath.Cos(phi);
            ForEachDigitalLine(nx, ny, h, ux, uy, buf, shift, (line, sh, len, minorIsX) =>
            {
                // Positions along the look direction and heights, both on the exact straight line.
                for (int t = 0; t < len; t++)
                {
                    int k = line[t];
                    double ex = minorIsX ? sh[t] : 0;
                    double ey = minorIsX ? 0 : sh[t];
                    pos[t] = (x0 + (k % nx) * h + ex) * ux + (y0 + (k / nx) * h + ey) * uy;
                    zl[t] = z[k] + dzdx[k] * ex + dzdy[k] * ey;
                }
                // Scan from the far end back, maintaining the upper convex hull of the points ahead.
                int top = 0;
                for (int t = len - 1; t >= 0; t--)
                {
                    int k = line[t];
                    double zk = zl[t];
                    double sk = pos[t];
                    while (top >= 2)
                    {
                        int a = stack[top - 1];
                        int b = stack[top - 2];
                        // Pop a if b subtends at least as high an angle as a, seen from the current point.
                        if ((zl[b] - zk) * (pos[a] - sk) >= (zl[a] - zk) * (pos[b] - sk)) top--;
                        else break;
                    }
                    double gu = dzdx[k] * ux + dzdy[k] * uy; // slope of the local plane along the look direction
                    double tanH = gu > 0 ? gu : 0; // horizon never below the horizontal or the local plane
                    if (top > 0)
                    {
                        int q = stack[top - 1];
                        double tq = (zl[q] - zk) / (pos[q] - sk);
                        if (tq > tanH) tanH = tq;
                    }
                    stack[top++] = t;
                    double c2 = 1 / (1 + tanH * tanH);
                    acc[k] = (float)(acc[k] + cosS[k] * (c2 - gu * (halfPi - FsMath.Atan(tanH) - tanH * c2)));
                }
            });
        }
        double inv = 1.0 / directions;
        for (int k = 0; k < n; k++)
        {
            double v = acc[k] * inv;
            acc[k] = (float)(v < 0 ? 0 : v > 1 ? 1 : v);
        }
        lock (cache)
        {
            cache.Svf[directions] = acc;
        }
        return acc;
    }

    static readonly ConditionalWeakTable<Terrain, StrongBox<double>> MeanElevationCache = new();

    static double MeanElevation(Terrain t) => MeanElevationCache.GetValue(t, static terrain =>
    {
        double s = 0;
        for (int k = 0; k < terrain.Elevation.Length; k++) s += terrain.Elevation[k];
        return new StrongBox<double>(s / terrain.Elevation.Length);
    }).Value;

    static double ErbsDiffuseFraction(double ghi, double elevationDeg, double distanceAU)
    {
        Irradiance d = ErbsDecomposition(ghi, elevationDeg, distanceAU);
        return ghi > 0 ? d.Dhi / ghi : 1;
    }

    /// <summary>Split a (cloudy or measured) GHI into beam and diffuse, continuous with the clear-sky split.</summary>
    static Irradiance SplitGhi(double ghi, Irradiance clear, double elevationDeg, double distanceAU)
    {
        if (!(ghi > 0) || !(clear.Ghi > 0))
        {
            double v = ghi == 0 || double.IsNaN(ghi) ? 0 : ghi;
            return new Irradiance { Ghi = Math.Max(0, v), Dni = 0, Dhi = Math.Max(0, v) };
        }
        double cz = FsMath.Sin(elevationDeg * Deg);
        double r = ghi / clear.Ghi;
        double f = Math.Min(1, Math.Max(0, (r - 0.25) / 0.75));
        double kdClear = clear.Dhi / clear.Ghi;
        double kd = ErbsDiffuseFraction(ghi, elevationDeg, distanceAU) + f * (kdClear - ErbsDiffuseFraction(clear.Ghi, elevationDeg, distanceAU));
        kd = kd < 0 ? 0 : kd > 1 ? 1 : kd;
        double dni = Math.Min(((1 - kd) * ghi) / cz, clear.Dni);
        return new Irradiance { Ghi = ghi, Dni = dni, Dhi = Math.Max(0, ghi - dni * cz) };
    }

    /// <summary>Horizontal irradiance components: measured GHI, else cloud cover, else the clear sky.</summary>
    public static Irradiance HorizontalIrradiance(SolarPosition sun, double altitude, InsolationOptions? opts = null)
    {
        double el = sun.Elevation;
        if (!(el > 0)) return new Irradiance { Ghi = 0, Dni = 0, Dhi = 0 };
        Irradiance clear = ClearSkyIrradiance(el, altitude, opts?.LinkeTurbidity ?? 3, sun.DistanceAU);
        if (opts?.Ghi is double ghi && double.IsFinite(ghi))
        {
            return SplitGhi(Math.Min(Math.Max(0, ghi), MaxClearSkyRatio * clear.Ghi), clear, el, sun.DistanceAU);
        }
        if (opts?.CloudCover is double cloud && double.IsFinite(cloud) && cloud > 0)
        {
            return SplitGhi(clear.Ghi * CloudAttenuation(cloud), clear, el, sun.DistanceAU);
        }
        return clear;
    }

    /// <summary>Shortwave irradiance on every cell's sloping surface at a time.</summary>
    public static InsolationResult Insolation(Terrain terrain, double timeMs, InsolationOptions? opts = null)
    {
        LatLon loc = opts?.Location ?? terrain.Grid.Origin;
        SolarPosition sun = SolarPosition(timeMs, loc.Lat, loc.Lon);
        int n = terrain.Elevation.Length;
        var total = new float[n];
        var direct = new float[n];
        var shaded = new byte[n];
        Irradiance irr = HorizontalIrradiance(sun, MeanElevation(terrain), opts);
        var result = new InsolationResult
        {
            Total = total,
            Direct = direct,
            Shaded = shaded,
            SunAzimuth = sun.Azimuth,
            SunElevation = sun.Elevation,
            Ghi = irr.Ghi,
            Dni = irr.Dni,
            Dhi = irr.Dhi,
        };
        // Night, or a non-finite time: no sun anywhere.
        if (!(sun.Elevation > 0))
        {
            Array.Fill(shaded, (byte)1);
            return result;
        }
        float[] svf = SkyViewFactor(terrain);
        float[] shadow = CastShadows(terrain, sun.Azimuth, sun.Elevation);
        double albedo = opts?.Albedo ?? 0.15;
        double a = sun.Azimuth * Deg;
        double e = sun.Elevation * Deg;
        double lx = FsMath.Sin(a) * FsMath.Cos(e);
        double ly = FsMath.Cos(a) * FsMath.Cos(e);
        double lz = FsMath.Sin(e);
        double cosZ = Math.Max(lz, 0.087); // Rb floor at 85 deg zenith (Hay-Davies)
        double ai = Math.Min(1, irr.Dni / Extraterrestrial(sun.DistanceAU));
        double dhiIso = irr.Dhi * (1 - ai);
        double dhiCirc = irr.Dhi * ai;
        double refl = albedo * irr.Ghi;
        float[] dzdx = terrain.Dzdx, dzdy = terrain.Dzdy;
        for (int k = 0; k < n; k++)
        {
            double p = dzdx[k];
            double q = dzdy[k];
            double cosi = (lz - p * lx - q * ly) / Math.Sqrt(1 + p * p + q * q);
            double lit = cosi > 0 ? 1 - (double)shadow[k] : 0;
            double beam = cosi > 0 ? irr.Dni * cosi * lit : 0;
            double v = svf[k];
            direct[k] = (float)beam;
            total[k] = (float)(beam + (cosi > 0 ? (dhiCirc * cosi * lit) / cosZ : 0) + dhiIso * v + refl * (1 - v));
            shaded[k] = lit < 0.5 ? (byte)1 : (byte)0;
        }
        return result;
    }

    /// <summary>Integrate <see cref="Insolation"/> over the local mean solar day containing <c>dayTimeMs</c> (trapezoid rule).</summary>
    public static DailyInsolation DailyInsolation(Terrain terrain, double dayTimeMs, DailyInsolationOptions? opts = null)
    {
        LatLon loc = opts?.Location ?? terrain.Grid.Origin;
        SunTimes st = SunTimes(dayTimeMs, loc.Lat, loc.Lon);
        int n = terrain.Elevation.Length;
        var energy = new float[n];
        var sunHours = new float[n];
        double t0 = st.Sunrise;
        double t1 = st.Sunset;
        if (!double.IsFinite(t0) || !double.IsFinite(t1))
        {
            if (st.DayLengthHours < 24) return new DailyInsolation { Energy = energy, SunHours = sunHours }; // polar night
            t0 = st.SolarNoon - DayMs / 2;
            t1 = st.SolarNoon + DayMs / 2;
        }
        var stepOpts = new InsolationOptions
        {
            CloudCover = opts?.CloudCover,
            Albedo = opts?.Albedo,
            LinkeTurbidity = opts?.LinkeTurbidity,
            Location = opts?.Location,
        };
        double stepS = Math.Max(1, (opts?.StepMinutes ?? 30) * 60);
        double steps = Math.Max(1, Math.Ceiling((t1 - t0) / 1000 / stepS));
        double dt = (t1 - t0) / 1000 / steps;
        for (int s = 0; s <= steps; s++)
        {
            double w = (s == 0 || s == steps ? 0.5 : 1) * dt;
            InsolationResult r = Insolation(terrain, t0 + s * dt * 1000, stepOpts);
            for (int k = 0; k < n; k++)
            {
                energy[k] = (float)(energy[k] + r.Total[k] * w * 1e-6);
                if (r.Shaded[k] == 0) sunHours[k] = (float)(sunHours[k] + w / 3600);
            }
        }
        return new DailyInsolation { Energy = energy, SunHours = sunHours };
    }
}
