// src/terrain/analysis.ts: slopes, curvature, landforms and relief of the terrain.
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Fs.Solver.Terrain;

using Terrain = Fs.Solver.Core.Terrain;

public sealed class LandformThresholds
{
    public required double CliffSlopeDeg { get; set; }
    public required double FlatSlopeDeg { get; set; }
    public required double RidgeMaxSlopeDeg { get; set; }
    public required double SpurMinSlopeDeg { get; set; }
    public required double GullyMinSlopeDeg { get; set; }
    public required double ValleyFloorMaxSlopeDeg { get; set; }
    public required double CriticalMaxSlopeDeg { get; set; }
    public required double TpiSdFactor { get; set; }
    public required double TpiMin { get; set; }
    public required double TpiMax { get; set; }
    public required double TpiSmallSdFactor { get; set; }
    public required double TpiSmallMin { get; set; }
    public required double TpiSmallMax { get; set; }
    public required double Curvature { get; set; }
    public required double CriticalCurvature { get; set; }
    public required double CriticalRadiusM { get; set; }
    public required double LowerSlopeRelPos { get; set; }
    public required double UpperSlopeRelPos { get; set; }
    /// <summary>Set in <see cref="TerrainDerived.Thresholds"/> only.</summary>
    public double? TpiUnit { get; set; }
    public double? TpiSmallUnit { get; set; }
    public LandformThresholds Copy() => (LandformThresholds)MemberwiseClone();
}

public sealed class BuildTerrainOptions
{
    /// <summary><c>Partial&lt;LandformThresholds&gt;</c>: changes a copy of the defaults.</summary>
    public Action<LandformThresholds>? Thresholds { get; set; }
}

public sealed class TerrainDerived
{
    public required float[] TpiSmall { get; set; }
    public required float[] PlanCurvature { get; set; }
    public required float[] ProfileCurvature { get; set; }
    public required float[] Hxx { get; set; }
    public required float[] Hyy { get; set; }
    public required float[] Hxy { get; set; }
    public required float[] RelPos { get; set; }
    public required float[] LocalRelief { get; set; }
    public required float[] HeightAboveValley { get; set; }
    public required LandformThresholds Thresholds { get; set; }
}

public sealed class HessianInfo
{
    public required double LambdaMax { get; set; }
    public required double LambdaMin { get; set; }
    public required double AcrossValleyAzimuth { get; set; }
}

public enum ReliefClass
{
    [Wire("flat")] Flat,
    [Wire("undulating")] Undulating,
    [Wire("hilly")] Hilly,
    [Wire("mountainous")] Mountainous,
}

public sealed class ReliefStats
{
    public required double MinElevation { get; set; }
    public required double MaxElevation { get; set; }
    public required double Relief { get; set; }
    public required double MeanElevation { get; set; }
    public required double StdElevation { get; set; }
    public required double MeanSlopeDeg { get; set; }
    public required double MedianSlopeDeg { get; set; }
    public required double P90SlopeDeg { get; set; }
    public required double MaxSlopeDeg { get; set; }
    public required double FractionSteep20 { get; set; }
    public required double FractionSteep30 { get; set; }
    public required double MedianLocalRelief { get; set; }
    public required ReliefClass ReliefClass { get; set; }
    public required double MeanTRI { get; set; }
    public required double[] LandformFractions { get; set; }
}

public static class Analysis
{
    public const double FlatSlopeDeg = 0.5;
    public const double TpiRadiusM = 300;
    public const double TpiSmallRadiusM = 100;
    public const double CurvatureSmoothRadiusM = 50;
    public const double CriticalPointSmoothRadiusM = 150;
    public const double RelativePositionRadiusM = 1000;

    public static LandformThresholds DefaultLandformThresholds => new()
    {
        CliffSlopeDeg = 45,
        FlatSlopeDeg = 5,
        RidgeMaxSlopeDeg = 12,
        SpurMinSlopeDeg = 12,
        GullyMinSlopeDeg = 8,
        ValleyFloorMaxSlopeDeg = 8,
        CriticalMaxSlopeDeg = 15,
        TpiSdFactor = 1,
        TpiMin = 5,
        TpiMax = 25,
        TpiSmallSdFactor = 0.5,
        TpiSmallMin = 1.5,
        TpiSmallMax = 6,
        Curvature = 6e-4,
        CriticalCurvature = 2.5e-4,
        CriticalRadiusM = 200,
        LowerSlopeRelPos = 1.0 / 3,
        UpperSlopeRelPos = 2.0 / 3,
    };

    /// <summary>LANDFORM_NAMES, indexed by <see cref="Landform"/>.</summary>
    public static IReadOnlyList<string> LandformNames { get; } = Array.AsReadOnly(new[]
    {
        "Flat ground", "Ridge top", "Spur", "Upper slope", "Mid slope", "Lower slope", "Gully", "Valley floor", "Saddle", "Peak", "Cliff",
    });

    static readonly ConditionalWeakTable<Terrain, TerrainDerived> DerivedCache = new();

    /// <summary>A field padded by P cells on every side (row-major, width pw = nx + 2P).</summary>
    sealed record Padded(float[] Data, GridSpec Grid, int P, int Pw);

    /// <summary>Pad by odd reflection so that planar surfaces remain planar outside the domain.</summary>
    static Padded PadOdd(GridSpec g, float[] f, int P)
    {
        int nx = g.Nx, ny = g.Ny;
        int pw = nx + 2 * P;
        int ph = ny + 2 * P;
        var @out = new float[pw * ph];
        for (int j = 0; j < ny; j++)
        {
            int s = j * nx;
            int o = (j + P) * pw + P;
            for (int i = 0; i < nx; i++) @out[o + i] = f[s + i];
            double left = f[s];
            double right = f[s + nx - 1];
            for (int t = 1; t <= P; t++)
            {
                int tl = t < nx - 1 ? t : nx - 1;
                @out[o - t] = (float)(2 * left - f[s + tl]);
                @out[o + nx - 1 + t] = (float)(2 * right - f[s + nx - 1 - tl]);
            }
        }
        int bottom = P * pw;
        int top = (P + ny - 1) * pw;
        for (int t = 1; t <= P; t++)
        {
            int tl = t < ny - 1 ? t : ny - 1;
            int ob = (P - t) * pw;
            int ot = (P + ny - 1 + t) * pw;
            int rb = (P + tl) * pw;
            int rt = (P + ny - 1 - tl) * pw;
            for (int c = 0; c < pw; c++)
            {
                @out[ob + c] = (float)(2 * (double)@out[bottom + c] - @out[rb + c]);
                @out[ot + c] = (float)(2 * (double)@out[top + c] - @out[rt + c]);
            }
        }
        GridSpec grid = g.Copy();
        grid.Nx = pw;
        grid.Ny = ph;
        grid.X0 = g.X0 - P * g.CellSize;
        grid.Y0 = g.Y0 - P * g.CellSize;
        return new Padded(@out, grid, P, pw);
    }

    /// <summary>Sliding-window minimum and maximum over a (2r+1) square clamped to the grid.</summary>
    public static (float[] Min, float[] Max) SlidingMinMax(GridSpec g, float[] f, int r) => SlidingMinMaxOf(g, f, r);
    public static (float[] Min, float[] Max) SlidingMinMax(GridSpec g, double[] f, int r) => SlidingMinMaxOf(g, f, r);

    static (float[] Min, float[] Max) SlidingMinMaxOf<T>(GridSpec g, T[] f, int r) where T : struct, IComparisonOperators<T, T, bool>, IConvertible
    {
        int nx = g.Nx, ny = g.Ny;
        int n = nx * ny;
        var rowMin = new float[n];
        var rowMax = new float[n];
        var min = new float[n];
        var max = new float[n];
        var dqMin = new int[Math.Max(nx, ny)];
        var dqMax = new int[Math.Max(nx, ny)];
        for (int j = 0; j < ny; j++) Pass(f, j * nx, 1, nx, r, dqMin, dqMax, rowMin, rowMax);
        // Columns: min of row-mins and max of row-maxes.
        var colMinTmp = new float[n];
        var colMaxTmp = new float[n];
        for (int i = 0; i < nx; i++)
        {
            Pass(rowMin, i, nx, ny, r, dqMin, dqMax, min, colMaxTmp);
            Pass(rowMax, i, nx, ny, r, dqMin, dqMax, colMinTmp, max);
        }
        return (min, max);
    }

    static void Pass<T>(T[] src, int off, int stride, int len, int r, int[] dqMin, int[] dqMax, float[] dMin, float[] dMax)
        where T : struct, IComparisonOperators<T, T, bool>, IConvertible
    {
        int h0 = 0, t0 = 0, h1 = 0, t1 = 0, next = 0;
        for (int i = 0; i < len; i++)
        {
            int hi = i + r < len - 1 ? i + r : len - 1;
            while (next <= hi)
            {
                T v = src[off + next * stride];
                while (t0 > h0 && src[off + dqMin[t0 - 1] * stride] >= v) t0--;
                dqMin[t0++] = next;
                while (t1 > h1 && src[off + dqMax[t1 - 1] * stride] <= v) t1--;
                dqMax[t1++] = next;
                next++;
            }
            int lo = i - r;
            while (dqMin[h0] < lo) h0++;
            while (dqMax[h1] < lo) h1++;
            dMin[off + i * stride] = src[off + dqMin[h0] * stride].ToSingle(CultureInfo.InvariantCulture);
            dMax[off + i * stride] = src[off + dqMax[h1] * stride].ToSingle(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Fill non-finite elevations ring by ring from the rim, then relax them towards the harmonic interpolant.
    /// Returns the input (same object) when it is clean.
    /// </summary>
    internal static float[] SanitiseElevation(GridSpec grid, float[] elevation)
    {
        int n = elevation.Length;
        int bad = 0;
        for (int k = 0; k < n; k++) if (!float.IsFinite(elevation[k])) bad++;
        if (bad == 0) return elevation;
        var @out = (float[])elevation.Clone();
        if (bad == n)
        {
            Array.Clear(@out);
            return @out;
        }
        int nx = grid.Nx, ny = grid.Ny;
        // 0 = unknown, 1 = known, 2 = queued in the current ring.
        var state = new byte[n];
        for (int k = 0; k < n; k++) if (float.IsFinite(@out[k])) state[k] = 1;
        var ring = new int[bad];
        var next = new int[bad];
        var vals = new float[bad];
        int len = 0;
        bool HasKnownNeighbour(int i, int j)
        {
            for (int dj = -1; dj <= 1; dj++)
            {
                int jj = j + dj;
                if (jj < 0 || jj >= ny) continue;
                for (int di = -1; di <= 1; di++)
                {
                    int ii = i + di;
                    if (ii >= 0 && ii < nx && state[jj * nx + ii] == 1) return true;
                }
            }
            return false;
        }
        for (int k = 0; k < n; k++)
        {
            if (state[k] == 0 && HasKnownNeighbour(k % nx, k / nx))
            {
                state[k] = 2;
                ring[len++] = k;
            }
        }
        while (len > 0)
        {
            // Values of the whole ring come from cells known before it, so the result does not depend on scan order.
            for (int q = 0; q < len; q++)
            {
                int k = ring[q];
                int i = k % nx;
                int j = k / nx;
                double s = 0;
                int c = 0;
                for (int dj = -1; dj <= 1; dj++)
                {
                    int jj = j + dj;
                    if (jj < 0 || jj >= ny) continue;
                    for (int di = -1; di <= 1; di++)
                    {
                        int ii = i + di;
                        if (ii < 0 || ii >= nx) continue;
                        int kk = jj * nx + ii;
                        if (state[kk] == 1)
                        {
                            s += @out[kk];
                            c++;
                        }
                    }
                }
                vals[q] = (float)(s / c); // c >= 1: every queued cell touches a known one
            }
            for (int q = 0; q < len; q++)
            {
                @out[ring[q]] = vals[q];
                state[ring[q]] = 1;
            }
            // Next ring: unknown neighbours of this one.
            int nl = 0;
            for (int q = 0; q < len; q++)
            {
                int k = ring[q];
                int i = k % nx;
                int j = k / nx;
                for (int dj = -1; dj <= 1; dj++)
                {
                    int jj = j + dj;
                    if (jj < 0 || jj >= ny) continue;
                    for (int di = -1; di <= 1; di++)
                    {
                        int ii = i + di;
                        if (ii < 0 || ii >= nx) continue;
                        int kk = jj * nx + ii;
                        if (state[kk] == 0)
                        {
                            state[kk] = 2;
                            next[nl++] = kk;
                        }
                    }
                }
            }
            (ring, next) = (next, ring);
            len = nl;
        }
        // Successive over-relaxation with the ring fill as the first guess.
        var holes = new int[bad];
        int nh = 0;
        for (int k = 0; k < n; k++) if (!float.IsFinite(elevation[k])) holes[nh++] = k;
        const double omega = 1.8;
        for (int it = 0; it < 300; it++)
        {
            double maxDelta = 0;
            for (int q = 0; q < nh; q++)
            {
                int k = holes[q];
                int i = k % nx;
                int j = k / nx;
                double s = 0;
                int c = 0;
                if (i > 0) { s += @out[k - 1]; c++; }
                if (i < nx - 1) { s += @out[k + 1]; c++; }
                if (j > 0) { s += @out[k - nx]; c++; }
                if (j < ny - 1) { s += @out[k + nx]; c++; }
                if (c == 0) continue;
                double d = omega * (s / c - @out[k]);
                @out[k] = (float)(@out[k] + d);
                double ad = d < 0 ? -d : d;
                if (ad > maxDelta) maxDelta = ad;
            }
            if (maxDelta < 1e-3) break;
        }
        return @out;
    }

    /// <summary>Wrap a finite angle (deg) to [0, period), never returning <c>period</c>.</summary>
    static double WrapPeriod(double a, double period)
    {
        double r = a % period;
        if (r < 0) r += period;
        return r >= period ? 0 : r;
    }

    static double StdDev(float[] f)
    {
        double s = 0;
        double s2 = 0;
        for (int k = 0; k < f.Length; k++)
        {
            double v = f[k];
            s += v;
            s2 += v * v;
        }
        double m = s / f.Length;
        return Math.Sqrt(Math.Max(0, s2 / f.Length - m * m));
    }

    static double ClampNum(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;

    /// <summary>Derive all terrain fields and classify landforms.</summary>
    public static Terrain BuildTerrain(GridSpec grid, float[] elevation, string source, BuildTerrainOptions? opts = null)
    {
        int nx = grid.Nx, ny = grid.Ny;
        double h = grid.CellSize;
        int n = nx * ny;
        if (elevation.Length != n) throw new ArgumentException($"buildTerrain: elevation has {elevation.Length} cells, grid has {n}");
        float[] z = SanitiseElevation(grid, elevation);

        // Radii in cells.
        int rL = Math.Max(1, FsConv.ToInt32(FsConv.Round(TpiRadiusM / h)));
        int rS = Math.Max(1, FsConv.ToInt32(FsConv.Round(TpiSmallRadiusM / h)));
        int rH = Math.Max(1, FsConv.ToInt32(FsConv.Round(CurvatureSmoothRadiusM / h)));
        int rC = Math.Max(1, FsConv.ToInt32(FsConv.Round(CriticalPointSmoothRadiusM / h)));
        int rR = Math.Max(1, FsConv.ToInt32(FsConv.Round(RelativePositionRadiusM / h)));
        // Padding large enough that no filter window of an interior cell reaches the (clamped) padded edge.
        int P = Math.Max(Math.Max(Math.Max(rL, rS), 2 * rH + 1), 2 * rC + 1);
        Padded pad = PadOdd(grid, z, P);
        float[] pz = pad.Data;
        int pw = pad.Pw;

        // Neighbourhood means and tent-smoothed surfaces on the padded grid.
        float[] meanL = Grid.BoxBlur(pad.Grid, pz, rL);
        float[] meanS = Grid.BoxBlur(pad.Grid, pz, rS);
        float[] smoothH = Grid.BoxBlur(pad.Grid, Grid.BoxBlur(pad.Grid, pz, rH), rH);
        float[] smoothC = Grid.BoxBlur(pad.Grid, Grid.BoxBlur(pad.Grid, pz, rC), rC);

        var slopeDeg = new float[n];
        var aspectDeg = new float[n];
        var dzdx = new float[n];
        var dzdy = new float[n];
        var tpi = new float[n];
        var tpiSmall = new float[n];
        var curvature = new float[n];
        var hxx = new float[n];
        var hyy = new float[n];
        var hxy = new float[n];
        var planCurvature = new float[n];
        var profileCurvature = new float[n];
        // Critical-point Hessian and gradient (coarse scale), used only during classification.
        var cxx = new float[n];
        var cyy = new float[n];
        var cxy = new float[n];
        var cgx = new float[n];
        var cgy = new float[n];

        double rad = Units.Rad;
        double inv8h = 1 / (8 * h);
        double invH2 = 1 / (h * h);
        double inv4H2 = 1 / (4 * h * h);
        double inv2h = 1 / (2 * h);
        double zMin = double.PositiveInfinity;
        double zMax = double.NegativeInfinity;

        for (int j = 0; j < ny; j++)
        {
            int p = (j + P) * pw + P;
            int k = j * nx;
            for (int i = 0; i < nx; i++, p++, k++)
            {
                double ze = pz[p];
                if (ze < zMin) zMin = ze;
                if (ze > zMax) zMax = ze;
                // Horn (1981): a b c / d e f / g h i with a, b, c on the NORTHERN row (j + 1).
                double a = pz[p + pw - 1];
                double b = pz[p + pw];
                double c = pz[p + pw + 1];
                double d = pz[p - 1];
                double f = pz[p + 1];
                double gg = pz[p - pw - 1];
                double hh = pz[p - pw];
                double ii = pz[p - pw + 1];
                double gx = (c + 2 * f + ii - (a + 2 * d + gg)) * inv8h;
                double gy = (a + 2 * b + c - (gg + 2 * hh + ii)) * inv8h;
                dzdx[k] = (float)gx;
                dzdy[k] = (float)gy;
                double sl = FsMath.Atan(Math.Sqrt(gx * gx + gy * gy)) * rad;
                slopeDeg[k] = (float)sl;
                if (sl < FlatSlopeDeg) aspectDeg[k] = JsRules.NaNf;
                else
                {
                    // Azimuth of the downhill vector. Rounded to float32 BEFORE the wrap test.
                    double az = FsMath.Atan2(-gx, -gy) * rad;
                    if (az < 0) az += 360;
                    double af = FsConv.Fround(az);
                    aspectDeg[k] = (float)(af >= 360 ? 0 : af);
                }
                tpi[k] = (float)(ze - meanL[p]);
                tpiSmall[k] = (float)(ze - meanS[p]);

                // Fine-scale Hessian and curvature.
                double s0 = smoothH[p];
                double sxx = (smoothH[p + 1] - 2 * s0 + smoothH[p - 1]) * invH2;
                double syy = (smoothH[p + pw] - 2 * s0 + smoothH[p - pw]) * invH2;
                double sxy = ((double)smoothH[p + pw + 1] - smoothH[p + pw - 1] - smoothH[p - pw + 1] + smoothH[p - pw - 1]) * inv4H2;
                hxx[k] = (float)sxx;
                hyy[k] = (float)syy;
                hxy[k] = (float)sxy;
                // Split the Laplacian into down-slope (profile) and across-slope (tangential) parts.
                double px = ((double)smoothH[p + 1] - smoothH[p - 1]) * inv2h;
                double py = ((double)smoothH[p + pw] - smoothH[p - pw]) * inv2h;
                double g2 = px * px + py * py;
                double lap = sxx + syy;
                double zss = g2 > 1e-10 ? (sxx * px * px + 2 * sxy * px * py + syy * py * py) / g2 : 0.5 * lap;
                double ztt = lap - zss;
                profileCurvature[k] = (float)(g2 > 1e-10 ? -zss : 0);
                planCurvature[k] = (float)(g2 > 1e-10 ? -ztt : 0);
                double beta = sl <= 2 ? 1 : sl >= 10 ? 0.25 : 1 - (0.75 * (sl - 2)) / 8;
                curvature[k] = (float)(-(ztt + beta * zss));

                // Coarse-scale Hessian and gradient for critical points.
                double c0 = smoothC[p];
                cxx[k] = (float)((smoothC[p + 1] - 2 * c0 + smoothC[p - 1]) * invH2);
                cyy[k] = (float)((smoothC[p + pw] - 2 * c0 + smoothC[p - pw]) * invH2);
                cxy[k] = (float)(((double)smoothC[p + pw + 1] - smoothC[p + pw - 1] - smoothC[p - pw + 1] + smoothC[p - pw - 1]) * inv4H2);
                cgx[k] = (float)(((double)smoothC[p + 1] - smoothC[p - 1]) * inv2h);
                cgy[k] = (float)(((double)smoothC[p + pw] - smoothC[p - pw]) * inv2h);
            }
        }

        // Relative slope position and local relief within about 1 km (window clamped to the domain).
        var mm = SlidingMinMax(grid, z, rR);
        var relPos = new float[n];
        var localRelief = new float[n];
        var heightAboveValley = new float[n];
        for (int k = 0; k < n; k++)
        {
            double range = (double)mm.Max[k] - mm.Min[k];
            localRelief[k] = (float)range;
            heightAboveValley[k] = (float)((double)z[k] - mm.Min[k]);
            relPos[k] = (float)(range > 1 ? ((double)z[k] - mm.Min[k]) / range : 0.5);
        }

        // Thresholds resolved for this domain.
        LandformThresholds thresholds = DefaultLandformThresholds;
        opts?.Thresholds?.Invoke(thresholds);
        double tL = ClampNum(thresholds.TpiSdFactor * StdDev(tpi), thresholds.TpiMin, thresholds.TpiMax);
        double tS = ClampNum(thresholds.TpiSmallSdFactor * StdDev(tpiSmall), thresholds.TpiSmallMin, thresholds.TpiSmallMax);
        thresholds.TpiUnit = tL;
        thresholds.TpiSmallUnit = tS;

        var landform = new byte[n];
        ClassifyLandforms(n, thresholds, slopeDeg, tpi, tpiSmall, curvature, planCurvature, relPos, cxx, cyy, cxy, cgx, cgy, landform);

        var terrain = new Terrain
        {
            Grid = grid,
            Elevation = z,
            SlopeDeg = slopeDeg,
            AspectDeg = aspectDeg,
            Dzdx = dzdx,
            Dzdy = dzdy,
            Tpi = tpi,
            Curvature = curvature,
            Landform = landform,
            MinElevation = zMin,
            MaxElevation = zMax,
            Source = source,
        };
        DerivedCache.AddOrUpdate(terrain, new TerrainDerived
        {
            TpiSmall = tpiSmall,
            PlanCurvature = planCurvature,
            ProfileCurvature = profileCurvature,
            Hxx = hxx,
            Hyy = hyy,
            Hxy = hxy,
            RelPos = relPos,
            LocalRelief = localRelief,
            HeightAboveValley = heightAboveValley,
            Thresholds = thresholds,
        });
        return terrain;
    }

    /// <summary>Landform decision list: cliff, peak, saddle, ridge, spur, gully, valley floor, flat, slope position.</summary>
    internal static void ClassifyLandforms(int n, LandformThresholds t, float[] slope, float[] tpi, float[] tpiS, float[] curv, float[] plan,
        float[] relPos, float[] cxx, float[] cyy, float[] cxy, float[] cgx, float[] cgy, byte[] @out)
    {
        double tL = t.TpiUnit!.Value;
        double tS = t.TpiSmallUnit!.Value;
        double kc = t.Curvature;
        double kcp = t.CriticalCurvature;
        double rc2 = t.CriticalRadiusM * t.CriticalRadiusM;
        for (int k = 0; k < n; k++)
        {
            double s = slope[k];
            double T = tpi[k];
            double Ts = tpiS[k];
            double cv = curv[k];
            Landform lf;
            if (s > t.CliffSlopeDeg)
            {
                @out[k] = (byte)Landform.Cliff;
                continue;
            }
            // Critical points of the coarse surface: eigen-decomposition of the 2x2 symmetric Hessian.
            if (s < t.CriticalMaxSlopeDeg)
            {
                double a = cxx[k];
                double c = cyy[k];
                double b = cxy[k];
                double mean = 0.5 * (a + c);
                double rad = Math.Sqrt(0.25 * (a - c) * (a - c) + b * b);
                double l1 = mean + rad; // larger eigenvalue
                double l2 = mean - rad;
                bool isPeak = l1 < -kcp && T > 0.5 * tL;
                bool isSaddle = l1 > kcp && l2 < -kcp && T > -0.5 * tL;
                if (isPeak || isSaddle)
                {
                    // Newton step to the critical point, measured in the eigenbasis.
                    double th = 0.5 * FsMath.Atan2(2 * b, a - c);
                    double e1x = FsMath.Cos(th);
                    double e1y = FsMath.Sin(th);
                    double gx = cgx[k];
                    double gy = cgy[k];
                    double g1 = gx * e1x + gy * e1y;
                    double g2 = -gx * e1y + gy * e1x;
                    double d1 = g1 / l1;
                    double d2 = g2 / l2;
                    if (d1 * d1 + d2 * d2 < rc2)
                    {
                        @out[k] = (byte)(isPeak ? Landform.Peak : Landform.Saddle);
                        continue;
                    }
                }
            }
            bool convex = cv > kc && Ts > tS;
            bool concave = cv < -kc && Ts < -tS;
            double pc = plan[k];
            if (s < t.RidgeMaxSlopeDeg && ((T > tL && Ts > 0) || (T > 0.5 * tL && convex))) lf = Landform.Ridge;
            else if (cv > kc && pc > 0.5 * kc && (Ts > tS || T > 0.5 * tL) && s >= t.SpurMinSlopeDeg) lf = Landform.Spur;
            else if (cv < -kc && pc < -0.5 * kc && (Ts < -tS || T < -0.5 * tL) && s >= t.GullyMinSlopeDeg) lf = Landform.Gully;
            else if (s < t.ValleyFloorMaxSlopeDeg && (T < -0.5 * tL || concave)) lf = Landform.ValleyFloor;
            else if (s < t.FlatSlopeDeg) lf = Landform.Flat;
            else
            {
                double rp = relPos[k];
                if (T > 0.5 * tL || (T > -0.5 * tL && rp > t.UpperSlopeRelPos)) lf = Landform.UpperSlope;
                else if (T < -0.5 * tL || (T < 0.5 * tL && rp < t.LowerSlopeRelPos)) lf = Landform.LowerSlope;
                else lf = Landform.MidSlope;
            }
            @out[k] = (byte)lf;
        }
    }

    /// <summary>Derived fields for a Terrain, cached per object; recomputed from its elevation for a Terrain built elsewhere.</summary>
    public static TerrainDerived TerrainDerived(Terrain terrain)
    {
        if (DerivedCache.TryGetValue(terrain, out TerrainDerived? d)) return d;
        Terrain rebuilt = BuildTerrain(terrain.Grid, terrain.Elevation, terrain.Source);
        DerivedCache.TryGetValue(rebuilt, out d);
        DerivedCache.AddOrUpdate(terrain, d!);
        return d!;
    }

    /// <summary>Slope angle (deg) along a compass azimuth at cell k: positive uphill.</summary>
    public static double DirectionalSlopeDeg(Terrain terrain, int k, double azimuthDeg)
    {
        double r = azimuthDeg * (Math.PI / 180);
        return FsMath.Atan(terrain.Dzdx[k] * FsMath.Sin(r) + terrain.Dzdy[k] * FsMath.Cos(r)) * Units.Rad;
    }

    /// <summary>Compass azimuth of steepest ascent at cell k; NaN on flat cells.</summary>
    public static double UpslopeAzimuth(Terrain terrain, int k)
    {
        if (!(terrain.SlopeDeg[k] >= FlatSlopeDeg)) return JsRules.NaN;
        return WrapPeriod(FsMath.Atan2(terrain.Dzdx[k], terrain.Dzdy[k]) * Units.Rad, 360);
    }

    public static HessianInfo HessianAt(Terrain terrain, int k)
    {
        TerrainDerived d = TerrainDerived(terrain);
        double a = d.Hxx[k];
        double c = d.Hyy[k];
        double b = d.Hxy[k];
        double mean = 0.5 * (a + c);
        double rad = Math.Sqrt(0.25 * (a - c) * (a - c) + b * b);
        double th = 0.5 * FsMath.Atan2(2 * b, a - c) * Units.Rad;
        return new HessianInfo { LambdaMax = mean + rad, LambdaMin = mean - rad, AcrossValleyAzimuth = WrapPeriod(90 - th, 180) };
    }

    /// <summary>Orientation (deg, [0, 180)) of a valley or gully axis at cell k; NaN where the terrain is not valley-shaped.</summary>
    public static double ValleyAxisAzimuth(Terrain terrain, int k)
    {
        TerrainDerived d = TerrainDerived(terrain);
        HessianInfo hs = HessianAt(terrain, k);
        if (!(hs.LambdaMax > d.Thresholds.Curvature * 0.5) || hs.LambdaMax < 2 * Math.Abs(hs.LambdaMin)) return JsRules.NaN;
        return WrapPeriod(hs.AcrossValleyAzimuth + 90, 180);
    }

    /// <summary>The valley axis oriented down-valley (deg, [0, 360)); NaN where there is no axis or it is level.</summary>
    public static double DownValleyAzimuth(Terrain terrain, int k)
    {
        double ax = ValleyAxisAzimuth(terrain, k);
        if (double.IsNaN(ax)) return JsRules.NaN;
        double along = DirectionalSlopeDeg(terrain, k, ax);
        if (Math.Abs(along) < 0.1) return JsRules.NaN;
        return along > 0 ? (ax + 180) % 360 : ax;
    }

    /// <summary>Winstral maximum upwind slope Sx (deg) for a wind from <c>windFromDeg</c>.</summary>
    public static float[] WindShelter(Terrain terrain, double windFromDeg, double maxDistM = 300)
    {
        GridSpec grid = terrain.Grid;
        float[] z = terrain.Elevation;
        int nx = grid.Nx, ny = grid.Ny;
        double h = grid.CellSize;
        var @out = new float[nx * ny];
        if (nx < 2 || ny < 2 || !double.IsFinite(windFromDeg)) return @out; // bilinear sampling needs a 2 x 2 stencil
        double r = windFromDeg * (Math.PI / 180);
        double di = FsMath.Sin(r);
        double dj = FsMath.Cos(r);
        double steps = Math.Max(1, FsConv.Round(maxDistM / h));
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                int k = j * nx + i;
                double z0 = z[k];
                double best = double.NegativeInfinity;
                for (int s = 1; s <= steps; s++)
                {
                    double fx = i + di * s;
                    double fy = j + dj * s;
                    if (fx < 0 || fy < 0 || fx > nx - 1 || fy > ny - 1) break;
                    int i0 = Math.Min(nx - 2, FsConv.ToInt32(Math.Floor(fx)));
                    int j0 = Math.Min(ny - 2, FsConv.ToInt32(Math.Floor(fy)));
                    double tx = fx - i0;
                    double ty = fy - j0;
                    int q = j0 * nx + i0;
                    double zs = (z[q] * (1 - tx) + z[q + 1] * tx) * (1 - ty) + (z[q + nx] * (1 - tx) + z[q + nx + 1] * tx) * ty;
                    double tan = (zs - z0) / (s * h);
                    if (tan > best) best = tan;
                }
                @out[k] = (float)(best == double.NegativeInfinity ? 0 : FsMath.Atan(best) * Units.Rad);
            }
        }
        return @out;
    }

    static readonly string[] CompassPoints = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];
    static readonly string[] CompassWords = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];

    static int Sector8(double azimuthDeg) => FsConv.ToInt32(FsConv.Round((((azimuthDeg % 360) + 360) % 360) / 45)) % 8;

    /// <summary>8-point compass abbreviation of an azimuth, or "" for NaN.</summary>
    public static string CompassPoint(double azimuthDeg) => double.IsFinite(azimuthDeg) ? CompassPoints[Sector8(azimuthDeg)] : "";

    /// <summary>Plain-language aspect, e.g. "north-west-facing", or "flat" where aspect is undefined.</summary>
    public static string AspectName(double aspectDeg) => double.IsFinite(aspectDeg) ? CompassWords[Sector8(aspectDeg)] + "-facing" : "flat";

    /// <summary>Domain-wide relief statistics.</summary>
    public static ReliefStats ReliefStats(Terrain terrain)
    {
        GridSpec grid = terrain.Grid;
        float[] z = terrain.Elevation;
        float[] slopeDeg = terrain.SlopeDeg;
        int nx = grid.Nx, ny = grid.Ny;
        int n = nx * ny;
        TerrainDerived d = TerrainDerived(terrain);
        double sum = 0;
        double sum2 = 0;
        double sSum = 0;
        double sMax = 0;
        int steep20 = 0;
        int steep30 = 0;
        var lf = new int[11];
        for (int k = 0; k < n; k++)
        {
            double v = z[k];
            sum += v;
            sum2 += v * v;
            double s = slopeDeg[k];
            sSum += s;
            if (s > sMax) sMax = s;
            if (s > 20) steep20++;
            if (s > 30) steep30++;
            int c = terrain.Landform[k];
            if (c < lf.Length) lf[c]++;
        }
        // Riley TRI.
        double tri = 0;
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                int k = j * nx + i;
                double zc = z[k];
                double acc = 0;
                int cnt = 0;
                for (int dj = -1; dj <= 1; dj++)
                {
                    int jj = j + dj;
                    if (jj < 0 || jj >= ny) continue;
                    for (int di = -1; di <= 1; di++)
                    {
                        int ii = i + di;
                        if ((di == 0 && dj == 0) || ii < 0 || ii >= nx) continue;
                        acc += Math.Abs(z[jj * nx + ii] - zc);
                        cnt++;
                    }
                }
                tri += cnt != 0 ? acc / cnt : 0;
            }
        }
        var sortedSlope = (float[])slopeDeg.Clone();
        JsRules.TypedSort(sortedSlope);
        var sortedRelief = (float[])d.LocalRelief.Clone();
        JsRules.TypedSort(sortedRelief);
        static double Q(float[] a, double p) => a[Math.Min(a.Length - 1, FsConv.ToInt32(Math.Floor(p * a.Length)))];
        double medRelief = Q(sortedRelief, 0.5);
        double mean = sum / n;
        var fractions = new double[lf.Length];
        for (int c = 0; c < lf.Length; c++) fractions[c] = (double)lf[c] / n;
        return new ReliefStats
        {
            MinElevation = terrain.MinElevation,
            MaxElevation = terrain.MaxElevation,
            Relief = terrain.MaxElevation - terrain.MinElevation,
            MeanElevation = mean,
            StdElevation = Math.Sqrt(Math.Max(0, sum2 / n - mean * mean)),
            MeanSlopeDeg = sSum / n,
            MedianSlopeDeg = Q(sortedSlope, 0.5),
            P90SlopeDeg = Q(sortedSlope, 0.9),
            MaxSlopeDeg = sMax,
            FractionSteep20 = (double)steep20 / n,
            FractionSteep30 = (double)steep30 / n,
            MedianLocalRelief = medRelief,
            ReliefClass = medRelief < 30 ? ReliefClass.Flat : medRelief < 90 ? ReliefClass.Undulating : medRelief < 300 ? ReliefClass.Hilly : ReliefClass.Mountainous,
            MeanTRI = tri / n,
            LandformFractions = fractions,
        };
    }
}
