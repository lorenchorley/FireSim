// src/atmosphere/grid.ts: the terrain-following grid of the air. The functions are statics of AtmosGrid (a class named Grid would hide Core.Grid).
using Fs.Solver.Terrain;

namespace Fs.Solver.Atmosphere;

using Terrain = Fs.Solver.Core.Terrain;

public class AtmosGridOptions
{
    public double? CellSize { get; set; }
    public int? Levels { get; set; }
    public double? Dz1 { get; set; }
    public double? AtmosTop { get; set; }
}

public sealed class AtmosGrid
{
    public required GridSpec Grid { get; set; }
    public required int Nx { get; set; }
    public required int Ny { get; set; }
    public required int Nz { get; set; }
    public required int Plane { get; set; }
    public required int N { get; set; }
    public required int NU { get; set; }
    public required int NV { get; set; }
    public required int NW { get; set; }
    public required double Dx { get; set; }
    [WireName("Hp")] public required double Hp { get; set; }
    public required double ZMin { get; set; }
    public required double ZTop { get; set; }
    public required double Stretch { get; set; }
    public required double Dz1 { get; set; }
    public required double[] Dzeta { get; set; }
    public required double[] ZetaC { get; set; }
    public required double[] ZetaF { get; set; }
    public required double[] DzetaW { get; set; }
    public required double[] Zs { get; set; }
    [WireName("J")] public required double[] J { get; set; }
    public required double[] Zsx { get; set; }
    public required double[] Zsy { get; set; }
    [WireName("Ju")] public required double[] Ju { get; set; }
    [WireName("Jv")] public required double[] Jv { get; set; }
    public required float[] HBar { get; set; }
    public required float[] Z0 { get; set; }
    public required float[] Disp { get; set; }
    public required float[] Cd { get; set; }
    public required int NDavies { get; set; }
    public required GridSpec FireGrid { get; set; }
    public required int[] ColOfFire { get; set; }
    public required int[] FireCount { get; set; }
    public required float[] ZFloor { get; set; }
    public required double ZP90 { get; set; }
    public required double Relief { get; set; }
    public required double MaxSlopeDeg { get; set; }
    public required int SmoothingPasses { get; set; }
    public required AtmosTierSettings Tier { get; set; }

    /// <summary>Solve dz1 (r^n - 1)/(r - 1) = Hp for r &gt;= 1 (bisection; r = 1 when n dz1 &gt;= Hp).</summary>
    public static double StretchRatio(int levels, double dz1, double Hp)
    {
        if (levels * dz1 >= Hp) return 1;
        double Sum(double r) => Math.Abs(r - 1) < 1e-12 ? levels * dz1 : (dz1 * (FsMath.Pow(r, levels) - 1)) / (r - 1);
        double lo = 1;
        double hi = 2;
        while (Sum(hi) < Hp) hi *= 1.5;
        for (int it = 0; it < 200; it++)
        {
            double mid = 0.5 * (lo + hi);
            if (Sum(mid) < Hp) lo = mid;
            else hi = mid;
        }
        return 0.5 * (lo + hi);
    }

    /// <summary>Horizontal cell size = clamp(extent / NTier, 100, 270) m.</summary>
    public static double AtmosCellSize(double extent, QualityTier tier)
        => Units.Clamp(extent / AtmosTiers.Of(tier).NTier, AtmosParams.MinCellSize, AtmosParams.MaxCellSize);

    public static (double Z0, double D, double Cd) CanopyDrag(double hBar, double z1)
    {
        double z0 = Math.Max(AtmosParams.Z0Min, AtmosParams.Z0Frac * hBar);
        double d = AtmosParams.DispFrac * hBar;
        double zEff = Math.Max(z1 - d, AtmosParams.ZEffZ0Mult * z0);
        double k = Physics.KappaVk / FsMath.Log(zEff / z0);
        double cd = Math.Min(AtmosParams.CdMax, k * k);
        return (z0, d, cd);
    }

    /// <summary>Block-average a high-resolution DEM onto the atmosphere columns (the cell that holds each hi-res centre).</summary>
    internal static (double[] Sum, double[] Cnt) BlockAverage(GridSpec g, TerrainHiRes hi)
    {
        var sum = new double[g.Nx * g.Ny];
        var cnt = new double[g.Nx * g.Ny];
        GridSpec hg = hi.Grid;
        for (int j = 0; j < hg.Ny; j++)
        {
            double y = hg.Y0 + j * hg.CellSize;
            double cj = FsConv.Round((y - g.Y0) / g.CellSize);
            if (cj < 0 || cj >= g.Ny) continue;
            for (int i = 0; i < hg.Nx; i++)
            {
                double x = hg.X0 + i * hg.CellSize;
                double ci = FsConv.Round((x - g.X0) / g.CellSize);
                if (ci < 0 || ci >= g.Nx) continue;
                double z = hi.Elevation[j * hg.Nx + i];
                if (!double.IsFinite(z)) continue;
                int c = FsConv.ToInt32(cj) * g.Nx + FsConv.ToInt32(ci);
                sum[c] += z;
                cnt[c] += 1;
            }
        }
        return (sum, cnt);
    }

    /// <summary>Max slope (degrees) of a column field by central differences (one-sided at the edges).</summary>
    static double MaxSlope(int nx, int ny, double h, double[] z)
    {
        double m = 0;
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                int c = j * nx + i;
                int il = i > 0 ? c - 1 : c;
                int ir = i < nx - 1 ? c + 1 : c;
                int jd = j > 0 ? c - nx : c;
                int ju = j < ny - 1 ? c + nx : c;
                double gx = (z[ir] - z[il]) / (h * (ir - il != 0 ? ir - il : 1));
                double gy = (z[ju] - z[jd]) / (h * (ju - jd != 0 ? (double)(ju - jd) / nx : 1));
                double s = FsMath.Hypot(gx, gy);
                if (s > m) m = s;
            }
        }
        return (FsMath.Atan(m) * 180) / Math.PI;
    }

    /// <summary>One 3 x 3 Gaussian (1-2-1 by 1-2-1) pass with edge clamping.</summary>
    static void GaussPass(int nx, int ny, double[] z, double[] tmp)
    {
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                int il = i > 0 ? i - 1 : i;
                int ir = i < nx - 1 ? i + 1 : i;
                int r = j * nx;
                tmp[r + i] = 0.25 * z[r + il] + 0.5 * z[r + i] + 0.25 * z[r + ir];
            }
        }
        for (int j = 0; j < ny; j++)
        {
            int jd = j > 0 ? j - 1 : j;
            int ju = j < ny - 1 ? j + 1 : j;
            for (int i = 0; i < nx; i++) z[j * nx + i] = 0.25 * tmp[jd * nx + i] + 0.5 * tmp[j * nx + i] + 0.25 * tmp[ju * nx + i];
        }
    }

    /// <summary>The order of Float32Array.prototype.sort: ascending, -0 before +0, NaN last.</summary>
    static int TypedArrayOrder(float a, float b)
    {
        if (a < b) return -1;
        if (a > b) return 1;
        bool an = float.IsNaN(a), bn = float.IsNaN(b);
        if (an || bn) return an == bn ? 0 : an ? 1 : -1;
        bool am = float.IsNegative(a), bm = float.IsNegative(b);
        return am == bm ? 0 : am ? -1 : 1;
    }

    public static AtmosGrid BuildAtmosGrid(Terrain terrain, TerrainHiRes? hiRes, FuelMap? fuel, QualityTier tier, double extent, AtmosGridOptions? opts = null)
    {
        opts ??= new AtmosGridOptions();
        AtmosTierSettings ts = AtmosTiers.Of(tier);
        double dx = opts.CellSize ?? AtmosCellSize(extent, tier);
        GridSpec grid = Core.Grid.MakeGridSpec(terrain.Grid.Origin, extent, dx);
        int nx = grid.Nx, ny = grid.Ny;
        int plane = nx * ny;
        int nz = opts.Levels ?? ts.Levels;
        double dz1 = opts.Dz1 ?? ts.Dz1;

        // terrain: block average of the 10 m DEM, fallback fire-grid terrain
        var zs = new double[plane];
        var acc = hiRes != null ? BlockAverage(grid, hiRes) : default;
        GridSpec fg = terrain.Grid;
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                int c = j * nx + i;
                if (hiRes != null && acc.Cnt[c] > 0) zs[c] = acc.Sum[c] / acc.Cnt[c];
                else
                {
                    // Mean of the fire cells inside the column, else the nearest one.
                    double x = grid.X0 + i * dx;
                    double y = grid.Y0 + j * dx;
                    double s = 0;
                    int nn = 0;
                    double i0 = Math.Ceiling((x - dx / 2 - fg.X0) / fg.CellSize - 1e-9);
                    double i1 = Math.Floor((x + dx / 2 - fg.X0) / fg.CellSize - 1e-9);
                    double j0 = Math.Ceiling((y - dx / 2 - fg.Y0) / fg.CellSize - 1e-9);
                    double j1 = Math.Floor((y + dx / 2 - fg.Y0) / fg.CellSize - 1e-9);
                    for (double jj = Math.Max(0, j0); jj <= Math.Min(fg.Ny - 1, j1); jj++)
                    {
                        for (double ii = Math.Max(0, i0); ii <= Math.Min(fg.Nx - 1, i1); ii++)
                        {
                            s += terrain.Elevation[FsConv.ToInt32(jj) * fg.Nx + FsConv.ToInt32(ii)];
                            nn++;
                        }
                    }
                    if (nn > 0) zs[c] = s / nn;
                    else
                    {
                        int fi = FsConv.ToInt32(Units.Clamp(FsConv.Round((x - fg.X0) / fg.CellSize), 0, fg.Nx - 1));
                        int fj = FsConv.ToInt32(Units.Clamp(FsConv.Round((y - fg.Y0) / fg.CellSize), 0, fg.Ny - 1));
                        zs[c] = terrain.Elevation[fj * fg.Nx + fi];
                    }
                }
            }
        }
        // Smooth until the max slope is at most 35 degrees.
        var tmp = new double[plane];
        int passes = 0;
        double ms = MaxSlope(nx, ny, dx, zs);
        while (ms > AtmosParams.MaxSmoothedSlopeDeg && passes < AtmosParams.MaxSmoothingPasses)
        {
            GaussPass(nx, ny, zs, tmp);
            passes++;
            ms = MaxSlope(nx, ny, dx, zs);
        }
        double zMin = double.PositiveInfinity;
        double zMax = double.NegativeInfinity;
        for (int c = 0; c < plane; c++)
        {
            zMin = Math.Min(zMin, zs[c]);
            zMax = Math.Max(zMax, zs[c]);
        }
        double relief = zMax - zMin;
        double Hp = Math.Max(opts.AtmosTop ?? AtmosParams.AtmosTop, relief + AtmosParams.ReliefMargin);
        double zTop = zMin + Hp;

        // vertical levels
        double r = StretchRatio(nz, dz1, Hp);
        var dzeta = new double[nz];
        var zetaF = new double[nz + 1];
        var zetaC = new double[nz];
        double acc0 = 0;
        for (int k = 0; k < nz; k++)
        {
            dzeta[k] = dz1 * FsMath.Pow(r, k);
            zetaF[k] = acc0;
            acc0 += dzeta[k];
        }
        // Rescale so the faces end exactly at Hp (bisection residual).
        double sc = Hp / acc0;
        acc0 = 0;
        for (int k = 0; k < nz; k++)
        {
            dzeta[k] *= sc;
            zetaF[k] = acc0;
            zetaC[k] = acc0 + dzeta[k] / 2;
            acc0 += dzeta[k];
        }
        zetaF[nz] = Hp;
        var dzetaW = new double[nz + 1];
        dzetaW[0] = zetaC[0];
        for (int m = 1; m < nz; m++) dzetaW[m] = zetaC[m] - zetaC[m - 1];
        dzetaW[nz] = Hp - zetaC[nz - 1];

        // metric
        var J = new double[plane];
        var zsx = new double[plane];
        var zsy = new double[plane];
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                int c = j * nx + i;
                J[c] = (zTop - zs[c]) / Hp;
                int il = i > 0 ? c - 1 : c;
                int ir = i < nx - 1 ? c + 1 : c;
                int jd = j > 0 ? c - nx : c;
                int ju = j < ny - 1 ? c + nx : c;
                zsx[c] = (zs[ir] - zs[il]) / (dx * (ir - il != 0 ? ir - il : 1));
                zsy[c] = (zs[ju] - zs[jd]) / (dx * (ju - jd != 0 ? (double)(ju - jd) / nx : 1));
            }
        }
        var Ju = new double[(nx + 1) * ny];
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i <= nx; i++)
            {
                double a = J[j * nx + Math.Max(0, i - 1)];
                double b = J[j * nx + Math.Min(nx - 1, i)];
                Ju[j * (nx + 1) + i] = 0.5 * (a + b);
            }
        }
        var Jv = new double[nx * (ny + 1)];
        for (int j = 0; j <= ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                double a = J[Math.Max(0, j - 1) * nx + i];
                double b = J[Math.Min(ny - 1, j) * nx + i];
                Jv[j * nx + i] = 0.5 * (a + b);
            }
        }

        // fire-grid mapping
        int nf = fg.Nx * fg.Ny;
        var colOfFire = new int[nf];
        var fireCount = new int[plane];
        for (int j = 0; j < fg.Ny; j++)
        {
            int cj = FsConv.ToInt32(Units.Clamp(FsConv.Round((fg.Y0 + j * fg.CellSize - grid.Y0) / dx), 0, ny - 1));
            for (int i = 0; i < fg.Nx; i++)
            {
                int ci = FsConv.ToInt32(Units.Clamp(FsConv.Round((fg.X0 + i * fg.CellSize - grid.X0) / dx), 0, nx - 1));
                int c = cj * nx + ci;
                colOfFire[j * fg.Nx + i] = c;
                fireCount[c] += 1;
            }
        }

        // canopy roughness
        var hBar = new float[plane];
        var z0 = new float[plane];
        var disp = new float[plane];
        var cd = new float[plane];
        if (fuel != null)
        {
            var hsum = new double[plane];
            for (int k = 0; k < nf; k++)
            {
                double h = fuel.CanopyHeight[k] * Math.Min(1, fuel.CanopyCover[k] / AtmosParams.CanopyCoverRef);
                if (double.IsFinite(h)) hsum[colOfFire[k]] += h;
            }
            for (int c = 0; c < plane; c++) hBar[c] = (float)(fireCount[c] > 0 ? hsum[c] / fireCount[c] : 0);
        }
        for (int c = 0; c < plane; c++)
        {
            double z1 = zetaC[0] * J[c];
            var cdv = CanopyDrag(hBar[c], z1);
            z0[c] = (float)cdv.Z0;
            disp[c] = (float)cdv.D;
            cd[c] = (float)cdv.Cd;
        }

        // valley floor per column (column mean of the fire-grid heightAboveValley) and P90 of the fire terrain
        float[] hav = Analysis.TerrainDerived(terrain).HeightAboveValley;
        var havSum = new double[plane];
        for (int k = 0; k < nf; k++) havSum[colOfFire[k]] += hav[k];
        var zFloor = new float[plane];
        for (int c = 0; c < plane; c++) zFloor[c] = (float)(zs[c] - (fireCount[c] > 0 ? havSum[c] / fireCount[c] : 0));
        var sorted = (float[])terrain.Elevation.Clone();
        Array.Sort(sorted, TypedArrayOrder);
        double zP90 = sorted[Math.Min(sorted.Length - 1, FsConv.ToInt32(Math.Floor(0.9 * sorted.Length)))];

        int nDavies = FsConv.ToInt32(Math.Min(
            Math.Floor((Math.Min(nx, ny) - 1) / 2.0),
            Math.Max(AtmosParams.DaviesMinCells, FsConv.Round(AtmosParams.DaviesFraction * nx))));

        return new AtmosGrid
        {
            Grid = grid,
            Nx = nx,
            Ny = ny,
            Nz = nz,
            Plane = plane,
            N = plane * nz,
            NU = (nx + 1) * ny * nz,
            NV = nx * (ny + 1) * nz,
            NW = plane * (nz + 1),
            Dx = dx,
            Hp = Hp,
            ZMin = zMin,
            ZTop = zTop,
            Stretch = r,
            Dz1 = dz1,
            Dzeta = dzeta,
            ZetaC = zetaC,
            ZetaF = zetaF,
            DzetaW = dzetaW,
            Zs = zs,
            J = J,
            Zsx = zsx,
            Zsy = zsy,
            Ju = Ju,
            Jv = Jv,
            HBar = hBar,
            Z0 = z0,
            Disp = disp,
            Cd = cd,
            NDavies = nDavies,
            FireGrid = fg,
            ColOfFire = colOfFire,
            FireCount = fireCount,
            ZFloor = zFloor,
            ZP90 = zP90,
            Relief = relief,
            MaxSlopeDeg = ms,
            SmoothingPasses = passes,
            Tier = ts,
        };
    }

    /// <summary>Physical height AGL of zeta in column c.</summary>
    public static double AglOf(AtmosGrid g, int c, double zeta) => zeta * g.J[c];

    /// <summary>Fractional centre-level index (0 to nz-1, clamped) of a height AGL in column c.</summary>
    public static double LevelFrac(AtmosGrid g, int c, double zAgl)
    {
        double zeta = zAgl / g.J[c];
        double[] zc = g.ZetaC;
        int nz = g.Nz;
        if (zeta <= zc[0]) return 0;
        if (zeta >= zc[nz - 1]) return nz - 1;
        int lo = 0;
        int hi = nz - 1;
        while (hi - lo > 1)
        {
            int m = (lo + hi) >> 1;
            if (zc[m] <= zeta) lo = m;
            else hi = m;
        }
        return lo + (zeta - zc[lo]) / (zc[lo + 1] - zc[lo]);
    }
}
