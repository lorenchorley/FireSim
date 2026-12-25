// src/atmosphere/dynamics.ts: the column, advection and diffusion operators of the 3-D air.
// Advect is Fs.Kernel.Air.AirAdvect. Every float32 read is widened before any arithmetic, as JavaScript does.
using Fs.Kernel.Air;

namespace Fs.Solver.Atmosphere;

public sealed class ColumnMap
{
    public required int PlaneF { get; init; }
    public required int[] C0 { get; init; }
    public required int[] C1 { get; init; }
    public required double[] InvJ2 { get; init; }
}

public static class Dynamics
{
    public static void Collocate(AtmosGrid g, float[] u, float[] v, float[] w, float[] uc, float[] vc, float[] wc, float[]? Ui, float[]? Vi, float[]? Wi, double[]? stats = null)
    {
        int nx = g.Nx, ny = g.Ny, nz = g.Nz, plane = g.Plane;
        double dx = g.Dx;
        int nx1 = nx + 1;
        double invdx = 1 / dx;
        double mh = 0;
        double mv = 0;
        for (int k = 0; k < nz; k++)
        {
            double fz = 1 - g.ZetaC[k] / g.Hp;
            double idz = 1 / g.Dzeta[k];
            for (int j = 0; j < ny; j++)
            {
                int fu = (k * ny + j) * nx1;
                int fv = (k * (ny + 1) + j) * nx;
                int o = k * plane + j * nx;
                int col = j * nx;
                for (int i = 0; i < nx; i++)
                {
                    double a = 0.5 * (FsConv.D(u[fu + i]) + FsConv.D(u[fu + i + 1]));
                    double b = 0.5 * (FsConv.D(v[fv + i]) + FsConv.D(v[fv + i + nx]));
                    double c = 0.5 * (FsConv.D(w[o + i]) + FsConv.D(w[o + plane + i]));
                    uc[o + i] = (float)a;
                    vc[o + i] = (float)b;
                    wc[o + i] = (float)c;
                    if (Ui != null)
                    {
                        int cc = col + i;
                        double om = (c - fz * (a * g.Zsx[cc] + b * g.Zsy[cc])) / g.J[cc];
                        Ui[o + i] = (float)(a * invdx);
                        Vi![o + i] = (float)(b * invdx);
                        Wi![o + i] = (float)(om * idz);
                    }
                    if (stats != null)
                    {
                        double h = a > 0 ? a : -a;
                        double hb = b > 0 ? b : -b;
                        double vv = c > 0 ? c : -c;
                        if (h > mh) mh = h;
                        if (hb > mh) mh = hb;
                        if (vv > mv) mv = vv;
                    }
                }
            }
        }
        if (stats != null)
        {
            stats[0] = mh;
            stats[1] = mv;
        }
    }

    public static void Displacements(AtmosGrid g, float[] Ui, float[] Vi, float[] Wi, double dt, float[] Dx, float[] Dy, float[] Dz)
    {
        int nx = g.Nx, ny = g.Ny, nz = g.Nz, plane = g.Plane;
        int nxm = nx - 1;
        int nym = ny - 1;
        int nzm = nz - 1;
        int nxm2 = nx - 2;
        int nym2 = ny - 2;
        int nzm2 = nz - 2;
        double hdt = 0.5 * dt;
        for (int k = 0; k < nz; k++)
        {
            for (int j = 0; j < ny; j++)
            {
                int row = k * plane + j * nx;
                for (int i = 0; i < nx; i++)
                {
                    int o = row + i;
                    double xm = i - hdt * FsConv.D(Ui[o]);
                    double ym = j - hdt * FsConv.D(Vi[o]);
                    double zm = k - hdt * FsConv.D(Wi[o]);
                    double fx = xm < 0 ? 0 : xm > nxm ? nxm : xm;
                    double fy = ym < 0 ? 0 : ym > nym ? nym : ym;
                    double fz = zm < 0 ? 0 : zm > nzm ? nzm : zm;
                    int i0 = FsConv.ToInt32(fx);
                    if (i0 > nxm2) i0 = nxm2;
                    int j0 = FsConv.ToInt32(fy);
                    if (j0 > nym2) j0 = nym2;
                    int k0 = FsConv.ToInt32(fz);
                    if (k0 > nzm2) k0 = nzm2;
                    double tx = fx - i0;
                    double ty = fy - j0;
                    double tz = fz - k0;
                    int q = k0 * plane + j0 * nx + i0;
                    int a = q + 1;
                    int b = q + nx;
                    int c = b + 1;
                    int d = q + plane;
                    int e = d + 1;
                    int f = d + nx;
                    int h = f + 1;
                    double sx = 1 - tx;
                    double sy = 1 - ty;
                    double sz = 1 - tz;
                    double w00 = sx * sy;
                    double w10 = tx * sy;
                    double w01 = sx * ty;
                    double w11 = tx * ty;
                    double vx = sz * (w00 * FsConv.D(Ui[q]) + w10 * FsConv.D(Ui[a]) + w01 * FsConv.D(Ui[b]) + w11 * FsConv.D(Ui[c])) + tz * (w00 * FsConv.D(Ui[d]) + w10 * FsConv.D(Ui[e]) + w01 * FsConv.D(Ui[f]) + w11 * FsConv.D(Ui[h]));
                    double vy = sz * (w00 * FsConv.D(Vi[q]) + w10 * FsConv.D(Vi[a]) + w01 * FsConv.D(Vi[b]) + w11 * FsConv.D(Vi[c])) + tz * (w00 * FsConv.D(Vi[d]) + w10 * FsConv.D(Vi[e]) + w01 * FsConv.D(Vi[f]) + w11 * FsConv.D(Vi[h]));
                    double vz = sz * (w00 * FsConv.D(Wi[q]) + w10 * FsConv.D(Wi[a]) + w01 * FsConv.D(Wi[b]) + w11 * FsConv.D(Wi[c])) + tz * (w00 * FsConv.D(Wi[d]) + w10 * FsConv.D(Wi[e]) + w01 * FsConv.D(Wi[f]) + w11 * FsConv.D(Wi[h]));
                    Dx[o] = (float)(dt * vx);
                    Dy[o] = (float)(dt * vy);
                    Dz[o] = (float)(dt * vz);
                }
            }
        }
    }

    /// <summary>The grid as the kernels of <c>Fs.Kernel.Air</c> read it (shares the arrays).</summary>
    internal static AirGrid KernelGrid(AtmosGrid g)
    {
        var fzeta = new double[g.Nz + 1];
        for (int m = 0; m <= g.Nz; m++) fzeta[m] = 1 - g.ZetaF[m] / g.Hp;
        return new AirGrid(g.Nx, g.Ny, g.Nz, g.Dx, g.Hp, g.Dzeta, g.DzetaW, g.J, g.Ju, g.Jv, g.Zsx, g.Zsy, fzeta);
    }

    // Atmosphere keeps its own AirAdvect for its steps; this form is for a single call.
    public static void Advect(AtmosGrid g, float[] Dx, float[] Dy, float[] Dz, float[] src, float[] dst, int nxF, int nyF, int nzF, double ox, double oy, double oz, float[]? src2 = null, float[]? dst2 = null)
        => new AirAdvect(KernelGrid(g)).Run(Dx, Dy, Dz, src, dst, nxF, nyF, nzF, ox, oy, oz, src2, dst2, AirExec.Vec);

    public static void Smagorinsky(AtmosGrid g, double dt, float[] u, float[] v, float[] w, float[] uc, float[] vc, float[] wc, float[] th, float[] gth, float[] dth, float[] slopeLim, float[] kmh, float[] kmv, float[] khh, float[] khv)
    {
        int nx = g.Nx, ny = g.Ny, nz = g.Nz, plane = g.Plane;
        double dx = g.Dx;
        int nx1 = nx + 1;
        double csdx = AtmosParams.SmagCs * dx;
        double cs2h = csdx * csdx;
        double limH = (AtmosParams.SmagLimit * dx * dx) / dt;
        double invPr = 1 / AtmosParams.Prandtl;
        double invdx = 1 / dx;
        for (int k = 0; k < nz; k++)
        {
            int kd = k > 0 ? k - 1 : k;
            int ku = k < nz - 1 ? k + 1 : k;
            for (int j = 0; j < ny; j++)
            {
                int jd = j > 0 ? j - 1 : j;
                int ju = j < ny - 1 ? j + 1 : j;
                int fu = (k * ny + j) * nx1;
                int fv = (k * (ny + 1) + j) * nx;
                for (int i = 0; i < nx; i++)
                {
                    int col = j * nx + i;
                    int o = k * plane + col;
                    double J = g.J[col];
                    double dz = J * g.Dzeta[k];
                    int id = i > 0 ? i - 1 : i;
                    int iu = i < nx - 1 ? i + 1 : i;
                    double hxs = invdx / Math.Max(1, iu - id);
                    double hys = invdx / Math.Max(1, ju - jd);
                    double dzs = 1 / (J * Math.Max(1e-6, g.ZetaC[ku] - g.ZetaC[kd]));
                    double ux = (FsConv.D(u[fu + i + 1]) - FsConv.D(u[fu + i])) * invdx;
                    double vy = (FsConv.D(v[fv + i + nx]) - FsConv.D(v[fv + i])) * invdx;
                    double wz = (FsConv.D(w[o + plane]) - FsConv.D(w[o])) / dz;
                    int rj = k * plane;
                    double uy = (FsConv.D(uc[rj + ju * nx + i]) - FsConv.D(uc[rj + jd * nx + i])) * hys;
                    double vx = (FsConv.D(vc[rj + j * nx + iu]) - FsConv.D(vc[rj + j * nx + id])) * hxs;
                    double uz = (FsConv.D(uc[ku * plane + col]) - FsConv.D(uc[kd * plane + col])) * dzs;
                    double vz = (FsConv.D(vc[ku * plane + col]) - FsConv.D(vc[kd * plane + col])) * dzs;
                    double wx = (FsConv.D(wc[rj + j * nx + iu]) - FsConv.D(wc[rj + j * nx + id])) * hxs;
                    double wy = (FsConv.D(wc[rj + ju * nx + i]) - FsConv.D(wc[rj + jd * nx + i])) * hys;
                    double uyvx = uy + vx;
                    double uzwx = uz + wx;
                    double vzwy = vz + wy;
                    double d2 = 2 * (ux * ux + vy * vy + wz * wz) + uyvx * uyvx + uzwx * uzwx + vzwy * vzwy;
                    double n2 = FsConv.D(gth[o]) * (FsConv.D(dth[o]) + (FsConv.D(th[ku * plane + col]) - FsConv.D(th[kd * plane + col])) * dzs);
                    double s = d2 - n2 * invPr;
                    double r = s > 0 ? Math.Sqrt(s) : 0;
                    double limV = (AtmosParams.SmagLimit * dz * dz) / dt;
                    double csdz = AtmosParams.SmagCs * dz;
                    double cs2v = csdz * csdz;
                    double a = cs2h * r;
                    kmh[o] = (float)(a > limH ? limH : a);
                    a = cs2v * r;
                    kmv[o] = (float)(a > limV ? limV : a);
                    a = FsConv.D(kmh[o]) * invPr;
                    khh[o] = (float)((a > limH ? limH : a) * FsConv.D(slopeLim[o]));
                    a = FsConv.D(kmv[o]) * invPr;
                    khv[o] = (float)(a > limV ? limV : a);
                }
            }
        }
    }

    public static void DiffuseH(AtmosGrid g, double dt, float[] K, float[] src, float[] dst, int nxF, int nyF, int nzF, double ox, double oy, double oz)
    {
        int nx = g.Nx, ny = g.Ny, nz = g.Nz, plane = g.Plane;
        double dx = g.Dx;
        int planeF = nxF * nyF;
        double c = dt / (dx * dx);
        for (int kF = 0; kF < nzF; kF++)
        {
            int kc0 = Math.Min(nz - 1, Math.Max(0, kF - (oz > 0 ? 1 : 0)));
            int kc1 = Math.Min(nz - 1, kF);
            for (int jF = 0; jF < nyF; jF++)
            {
                int jc0 = Math.Min(ny - 1, Math.Max(0, jF - (oy > 0 ? 1 : 0)));
                int jc1 = Math.Min(ny - 1, jF);
                int row = kF * planeF + jF * nxF;
                for (int iF = 0; iF < nxF; iF++)
                {
                    int ic0 = Math.Min(nx - 1, Math.Max(0, iF - (ox > 0 ? 1 : 0)));
                    int ic1 = Math.Min(nx - 1, iF);
                    double Kf = 0.5 * (FsConv.D(K[kc0 * plane + jc0 * nx + ic0]) + FsConv.D(K[kc1 * plane + jc1 * nx + ic1]));
                    int q = row + iF;
                    double s0 = FsConv.D(src[q]);
                    double lap = 0;
                    if (iF > 0) lap += FsConv.D(src[q - 1]) - s0;
                    if (iF < nxF - 1) lap += FsConv.D(src[q + 1]) - s0;
                    if (jF > 0) lap += FsConv.D(src[q - nxF]) - s0;
                    if (jF < nyF - 1) lap += FsConv.D(src[q + nxF]) - s0;
                    dst[q] = (float)(s0 + c * Kf * lap);
                }
            }
        }
    }

    public static ColumnMap ColumnMap(AtmosGrid g, int nxF, int nyF, double ox, double oy, double[] Jf)
    {
        int nx = g.Nx, ny = g.Ny;
        int planeF = nxF * nyF;
        var c0 = new int[planeF];
        var c1 = new int[planeF];
        var invJ2 = new double[planeF];
        for (int jF = 0; jF < nyF; jF++)
        {
            int jc0 = Math.Min(ny - 1, Math.Max(0, jF - (oy > 0 ? 1 : 0)));
            int jc1 = Math.Min(ny - 1, jF);
            for (int iF = 0; iF < nxF; iF++)
            {
                int ic0 = Math.Min(nx - 1, Math.Max(0, iF - (ox > 0 ? 1 : 0)));
                int ic1 = Math.Min(nx - 1, iF);
                int q = jF * nxF + iF;
                c0[q] = jc0 * nx + ic0;
                c1[q] = jc1 * nx + ic1;
                double J = Jf[q];
                invJ2[q] = 1 / (J * J);
            }
        }
        return new ColumnMap { PlaneF = planeF, C0 = c0, C1 = c1, InvJ2 = invJ2 };
    }

    public static void DiffuseVLevels(AtmosGrid g, double dt, float[] K, float[] f, ColumnMap map, double[] cp, double[] kw)
    {
        int nz = g.Nz, plane = g.Plane;
        int planeF = map.PlaneF;
        int[] c0 = map.C0, c1 = map.C1;
        double[] invJ2 = map.InvJ2;
        double[] dz = g.Dzeta;
        double[] dzw = g.DzetaW;
        for (int q = 0; q < planeF; q++) kw[q] = 0;
        for (int k = 0; k < nz; k++)
        {
            int o = k * planeF;
            int ok = k * plane;
            int ok1 = (k + 1) * plane;
            bool hasU = k < nz - 1;
            double fa = dt / (dz[k] * dzw[k]);
            double fc = hasU ? dt / (dz[k] * dzw[k + 1]) : 0;
            for (int q = 0; q < planeF; q++)
            {
                int a0 = c0[q];
                int a1 = c1[q];
                double ij2 = invJ2[q];
                double a = fa * kw[q] * ij2;
                double ku = 0;
                if (hasU) ku = 0.25 * (FsConv.D(K[ok + a0]) + FsConv.D(K[ok + a1]) + FsConv.D(K[ok1 + a0]) + FsConv.D(K[ok1 + a1]));
                kw[q] = ku;
                double cc = fc * ku * ij2;
                int idx = o + q;
                if (k == 0)
                {
                    double den = 1 + cc;
                    cp[idx] = cc / den;
                    f[idx] = (float)(FsConv.D(f[idx]) / den);
                }
                else
                {
                    double den = 1 + a + cc - a * cp[idx - planeF];
                    cp[idx] = cc / den;
                    f[idx] = (float)((FsConv.D(f[idx]) + a * FsConv.D(f[idx - planeF])) / den);
                }
            }
        }
        for (int k = nz - 2; k >= 0; k--)
        {
            int o = k * planeF;
            for (int q = 0; q < planeF; q++)
            {
                int idx = o + q;
                f[idx] = (float)(FsConv.D(f[idx]) + cp[idx] * FsConv.D(f[idx + planeF]));
            }
        }
    }

    public static void DiffuseVW(AtmosGrid g, double dt, float[] K, float[] w, double[] invJ2, double[] cp)
    {
        int nz = g.Nz, plane = g.Plane;
        if (nz < 2) return;
        double[] dz = g.Dzeta;
        double[] dzw = g.DzetaW;
        for (int m = 1; m < nz; m++)
        {
            int o = m * plane;
            double fa = dt / (dzw[m] * dz[m - 1]);
            double fc = dt / (dzw[m] * dz[m]);
            bool first = m == 1;
            bool last = m == nz - 1;
            for (int c = 0; c < plane; c++)
            {
                double ij2 = invJ2[c];
                double a = fa * FsConv.D(K[o - plane + c]) * ij2;
                double cc = fc * FsConv.D(K[o + c]) * ij2;
                int idx = o + c;
                double rhs = FsConv.D(w[idx]);
                if (first) rhs += a * FsConv.D(w[c]);
                if (last) rhs += cc * FsConv.D(w[o + plane + c]);
                double aa = first ? 0 : a;
                double den = 1 + a + cc - aa * (first ? 0 : cp[idx - plane]);
                cp[idx] = last ? 0 : cc / den;
                w[idx] = (float)((rhs + (first ? 0 : aa * FsConv.D(w[idx - plane]))) / den);
            }
        }
        for (int m = nz - 2; m >= 1; m--)
        {
            int o = m * plane;
            for (int c = 0; c < plane; c++)
            {
                int idx = o + c;
                w[idx] = (float)(FsConv.D(w[idx]) + cp[idx] * FsConv.D(w[idx + plane]));
            }
        }
    }
}
