using System.Numerics;
using static Fs.Reference.Air.Physics;
using V = System.Numerics.Vector<double>;

namespace Fs.Reference.Air;

/// <summary>Diagnostic fields and the slow tendencies: advection (Wicker and Skamarock 2002, 5th order across, 3rd order up), pressure force, buoyancy.</summary>
public sealed partial class AirSolver
{
    /// <summary>Flux at the face between b (left) and c (right), stencil a2 a1 b | c d1 d2, for mass flux m.</summary>
    static V Flux5(V m, V a2, V a1, V b, V c, V d1, V d2)
    {
        V even = 37 * (b + c) - 8 * (a1 + d1) + (a2 + d2);
        V odd = (d2 - a2) - 5 * (d1 - a1) + 10 * (c - b);
        return (m * even - Vector.Abs(m) * odd) * new V(1.0 / 60);
    }

    static V Flux3(V m, V a1, V b, V c, V d1)
    {
        V even = 7 * (b + c) - (a1 + d1);
        V odd = 3 * (c - b) - (d1 - a1);
        return (m * even - Vector.Abs(m) * odd) * new V(1.0 / 12);
    }

    static V Flux5(V m, V a2, V a1, V b, V c, V d1, V d2, V upwind)
    {
        V even = 37 * (b + c) - 8 * (a1 + d1) + (a2 + d2);
        V odd = (d2 - a2) - 5 * (d1 - a1) + 10 * (c - b);
        return (m * even - upwind * Vector.Abs(m) * odd) * new V(1.0 / 60);
    }

    static V Flux3(V m, V a1, V b, V c, V d1, V upwind)
    {
        V even = 7 * (b + c) - (a1 + d1);
        V odd = 3 * (c - b) - (d1 - a1);
        return (m * even - upwind * Vector.Abs(m) * odd) * new V(1.0 / 12);
    }

    /// <summary>Slope part of the vertical mass flux at face k: B·(hx·rho·u + hy·rho·v), each a mean of the four faces around it.</summary>
    double MetricFlux(double[] mu, double[] mv, int i, int j, int k)
    {
        var g = G;
        double Mx(int ii) => g.Hx[g.Map(ii, j)] * (g.WUp[k] * mu[g.At(ii, j, k)] / JuX(ii, j, k) + g.WDn[k] * mu[g.At(ii, j, k - 1)] / JuX(ii, j, k - 1));
        double My(int jj) => g.Hy[g.Map(i, jj)] * (g.WUp[k] * mv[g.At(i, jj, k)] / JvY(i, jj, k) + g.WDn[k] * mv[g.At(i, jj, k - 1)] / JvY(i, jj, k - 1));
        return g.B[k] * 0.5 * (Mx(i) + Mx(i + 1) + (twoD ? 0 : My(j) + My(j + 1)));
    }

    double JuX(int i, int j, int k) => 1 + 0.5 * (G.H[G.Map(i - 1, j)] + G.H[G.Map(i, j)]) * G.DB[k];
    double JvY(int i, int j, int k) => 1 + 0.5 * (G.H[G.Map(i, j - 1)] + G.H[G.Map(i, j)]) * G.DB[k];

    /// <summary>The slope flux of one row as vectors; o = index of (i, j, k), m = map index of (i, j).</summary>
    V MetricRow(double[] mu, double[] mv, int o, int m, int k)
    {
        var g = G; int rs = g.RowStride, ss = g.SlabStride, ms = g.MapStride;
        V up = new(g.WUp[k]), dn = new(g.WDn[k]), half = new(0.5), one = V.One, dbU = new(g.DB[k]), dbD = new(g.DB[k - 1]);
        V h = L(g.H, m), hw = L(g.H, m - 1), he = L(g.H, m + 1);
        V jw = half * (hw + h), je = half * (h + he);
        V west = L(g.Hx, m) * (up * L(mu, o) / (one + jw * dbU) + dn * L(mu, o - rs) / (one + jw * dbD));
        V east = L(g.Hx, m + 1) * (up * L(mu, o + 1) / (one + je * dbU) + dn * L(mu, o + 1 - rs) / (one + je * dbD));
        V sum = west + east;
        if (!twoD)
        {
            V js = half * (L(g.H, m - ms) + h), jn = half * (h + L(g.H, m + ms));
            V south = L(g.Hy, m) * (up * L(mv, o) / (one + js * dbU) + dn * L(mv, o - rs) / (one + js * dbD));
            V north = L(g.Hy, m + ms) * (up * L(mv, o + ss) / (one + jn * dbU) + dn * L(mv, o + ss - rs) / (one + jn * dbD));
            sum += south + north;
        }
        return half * new V(g.B[k]) * sum;
    }

    /// <summary>Everything that follows from the five stored fields.</summary>
    void Diagnose()
    {
        var g = G; int nx = g.Nx, nz = g.Nz, rs = g.RowStride, ss = g.SlabStride;
        V gamma = new(Gamma), half = new(0.5), one = V.One;
        Halo(mu); Halo(mv); Halo(mw); Halo(md); Halo(mt);
        Rows((j0, j1) =>
        {
            for (int j = j0; j < j1; j++)
            {
                for (int k = 0; k < nz; k++)
                {
                    int o = g.At(0, j, k);
                    for (int i = 0; i < nx; i += V.Count, o += V.Count)
                    {
                        V d = L(db, o) + L(md, o), t0 = L(tb, o), t1 = L(mt, o), t = t0 + t1, p0 = L(pb, o);
                        V p = p0 * (Vector.Exp(gamma * Vector.Log(one + t1 / t0)) - one);
                        (t / d).CopyTo(th, o);
                        p.CopyTo(pp, o);
                        (gamma * (p0 + p) / t).CopyTo(cc, o);
                        (L(mu, o) / (half * (d + L(db, o - 1) + L(md, o - 1)))).CopyTo(u, o);
                        (L(mv, o) / (half * (d + L(db, o - south) + L(md, o - south)))).CopyTo(v, o);
                    }
                }
                for (int k = 1; k < nz; k++)
                {
                    int o = g.At(0, j, k), m = g.Map(0, j);
                    V up = new(g.WUp[k]), dn = new(g.WDn[k]), dbw = new(g.DBW[k]);
                    for (int i = 0; i < nx; i += V.Count, o += V.Count, m += V.Count)
                    {
                        V d = up * (L(db, o) + L(md, o)) + dn * (L(db, o - rs) + L(md, o - rs)), mass = L(mw, o);
                        (mass / d).CopyTo(w, o);
                        V flux = mass / (one + L(g.H, m) * dbw);
                        if (!g.Flat) flux -= MetricRow(mu, mv, o, m, k);
                        flux.CopyTo(om, o);
                    }
                }
            }
        });
        Halo(th); Halo(pp); Halo(u); Halo(v); Halo(om); Halo(w);
        if (g.Flat) return;
        // the air at the ground moves along the ground
        Rows((j0, j1) =>
        {
            for (int j = j0; j < j1; j++)
                for (int i = 0; i < nx; i++)
                {
                    int o = g.At(i, j, 0), m = g.Map(i, j);
                    w[o] = g.B[0] * 0.5 * (g.Hx[m] * u[o] + g.Hx[m + 1] * u[o + 1] + (twoD ? 0 : g.Hy[m] * v[o] + g.Hy[m + g.MapStride] * v[o + ss]));
                }
        });
        Halo(w);
    }

    /// <summary>
    /// J·dp/dx at true height for one slab of u points (side = 1) or v points (side = slab), into <paramref name="to"/>. The two cells of a face lie at different heights;
    /// the part of their difference that comes from the height alone is taken out with the cubic through both ends: dz·(P1 + P2)/2 + dz²·(S1 - S2)/12, with P and S the first and
    /// second derivative of pressure with height in each column, from up to five levels (the idea of Shchepetkin and McWilliams 2003). DESIGN.md 2.5.
    /// </summary>
    void Force(double[] p, double[] d, int j, int side, int mapSide, double[] slope, double inv, double[] to)
    {
        var g = G; int rs = g.RowStride, nx = g.Nx, nz = g.Nz;
        V vi = new(inv), half = new(0.5), one = V.One, twelfth = new(1.0 / 12);
        if (g.Flat)
        {
            for (int k = 0; k < nz; k++)
                for (int i = 0, o = g.At(0, j, k), q = k * rs + Hl; i < nx; i += V.Count) ((L(p, o + i) - L(p, o + i - side)) * vi).CopyTo(to, q + i);
            return;
        }
        int m0 = g.Map(0, j);
        if (Options.SlopeForce >= 6) { BalancedForce(p, d, j, side, mapSide, slope, inv, to, ReferenceEquals(p, pp)); return; }
        if (Options.SlopeForce is >= 1 and <= 3) { MirrorForce(p, d, j, side, mapSide, slope, inv, to); return; }
        for (int k = 0; k < nz; k++)
        {
            int o = g.At(0, j, k), q = k * rs + Hl, m = m0, f = o + (g.Start[k] - k) * rs;
            double[] a1 = g.D1[k], a2 = g.D2[k];
            V db1 = half * new V(g.DB[k]), rise = new(g.BC[k] / inv), z1 = new(g.B1[k]), z2 = new(g.B2[k]);
            V c0 = new(a1[0]), c1 = new(a1[1]), c2 = new(a1[2]), c3 = new(a1[3]), c4 = new(a1[4]), e0 = new(a2[0]), e1 = new(a2[1]), e2 = new(a2[2]), e3 = new(a2[3]), e4 = new(a2[4]);
            for (int i = 0; i < nx; i += V.Count, o += V.Count, q += V.Count, m += V.Count, f += V.Count)
            {
                V ha = L(g.H, m), hb = L(g.H, m - mapSide), dz = L(slope, m) * rise;
                V r0 = L(p, f), r1 = L(p, f + rs), r2 = L(p, f + 2 * rs), r3 = L(p, f + 3 * rs), r4 = L(p, f + 4 * rs);
                V l0 = L(p, f - side), l1 = L(p, f + rs - side), l2 = L(p, f + 2 * rs - side), l3 = L(p, f + 3 * rs - side), l4 = L(p, f + 4 * rs - side);
                V ja = one / (one + ha * z1), jb = one / (one + hb * z1);
                V pa = (c0 * r0 + c1 * r1 + c2 * r2 + c3 * r3 + c4 * r4) * ja, pb = (c0 * l0 + c1 * l1 + c2 * l2 + c3 * l3 + c4 * l4) * jb;
                if (k == 0 && Options.SlopeForce >= 4)
                {
                    V wa = -new V(Physics.G) * L(d, o), wb = -new V(Physics.G) * L(d, o - side);
                    if (Options.SlopeForce == 5) { pa = wa * ja; pb = wb * jb; }
                    else { V idz = new(1 / g.DZW[1]); pa = half * ja * (wa + (L(p, o + rs) - L(p, o)) * idz); pb = half * jb * (wb + (L(p, o + rs - side) - L(p, o - side)) * idz); }
                }
                V sa = (e0 * r0 + e1 * r1 + e2 * r2 + e3 * r3 + e4 * r4 - pa * ha * z2) * ja * ja, sb = (e0 * l0 + e1 * l1 + e2 * l2 + e3 * l3 + e4 * l4 - pb * hb * z2) * jb * jb;
                ((one + (ha + hb) * db1) * vi * (L(p, o) - L(p, o - side) - dz * (half * (pa + pb) - dz * twelfth * (sa - sb)))).CopyTo(to, q);
            }
        }
    }

    /// <summary>
    /// The force in two parts. First what is left between two cells of one level after the weight of the air between their heights is taken off, from the cubic through both ends:
    /// dp + g·dz·((r1 + r2)/2 - dz·(r1' - r2')/12), r = density departure and r' its change with height; the last term only for the <paramref name="slow"/> force. Second the slope times what the
    /// vertical motion feels, dp/dzeta + g·J·rho', the mirror image of the slope flux.
    /// </summary>
    void BalancedForce(double[] p, double[] d, int j, int side, int mapSide, double[] slope, double inv, double[] to, bool slow)
    {
        var g = G; int rs = g.RowStride, nx = g.Nx, nz = g.Nz, m0 = g.Map(0, j);
        V vi = new(inv), half = new(0.5), one = V.One, grav = new(Physics.G), twelfth = new(1.0 / 12);
        var s = Rent(); double[] lower = s[5], upper = s[6];
        bool four = slow && Options.WeightFromFour;
        // quarter of B times what the vertical motion feels at face k, both columns
        void Rest(int k, double[] into)
        {
            if (k == nz) { Array.Clear(into, 0, nx + V.Count); return; }
            int o = g.At(0, j, k), f = o + (g.QStart[k] - k) * rs; double[] w = g.Q[k];
            V c = new(0.25 * g.B[k]), iz = new(1 / g.DZW[k]), up = new(g.WUp[k]), dn = new(g.WDn[k]), w0 = new(w[0]), w1 = new(w[1]), w2 = new(w[2]), w3 = new(w[3]);
            for (int i = 0; i < nx; i += V.Count, o += V.Count, f += V.Count)
            {
                V dp = (L(p, o) + L(p, o - side) - L(p, o - rs) - L(p, o - rs - side)) * iz;
                V weight = four ? w0 * (L(d, f) + L(d, f - side)) + w1 * (L(d, f + rs) + L(d, f + rs - side)) + w2 * (L(d, f + 2 * rs) + L(d, f + 2 * rs - side)) + w3 * (L(d, f + 3 * rs) + L(d, f + 3 * rs - side))
                    : up * (L(d, o) + L(d, o - side)) + dn * (L(d, o - rs) + L(d, o - rs - side));
                (c * (dp + grav * weight)).CopyTo(into, i);
            }
        }
        if (Options.SlopeForce == 6) Array.Clear(lower, 0, nx + V.Count);
        else { Rest(1, lower); V c = new(g.B[0] / g.B[1]); for (int i = 0; i < nx; i += V.Count) (L(lower, i) * c).CopyTo(lower, i); }
        for (int k = 0; k < nz; k++)
        {
            Rest(k + 1, upper);
            int o = g.At(0, j, k), q = k * rs + Hl, m = m0, f = o + (g.Start[k] - k) * rs; double[] a1 = g.D1[k];
            V db = new(g.DB[k]), rise = new(g.BC[k] / inv), z1 = new(g.B1[k]);
            for (int i = 0; i < nx; i += V.Count, o += V.Count, q += V.Count, m += V.Count, f += V.Count)
            {
                V ha = L(g.H, m), hb = L(g.H, m - mapSide), ja = one + ha * db, jb = one + hb * db, dz = L(slope, m) * rise;
                V weight = half * (L(d, o) / ja + L(d, o - side) / jb);
                if (slow)
                {
                    V ra = V.Zero, rb = V.Zero;
                    for (int n = 0; n < 5; n++)
                    {
                        V c = new(a1[n]), dbn = new(g.DB[g.Start[k] + n]);
                        ra += c * L(d, f + n * rs) / (one + ha * dbn); rb += c * L(d, f + n * rs - side) / (one + hb * dbn);
                    }
                    weight -= dz * twelfth * (ra / (one + ha * z1) - rb / (one + hb * z1));
                }
                (half * (ja + jb) * vi * (L(p, o) - L(p, o - side) + grav * dz * weight) - L(slope, m) * (L(lower, i) + L(upper, i))).CopyTo(to, q);
            }
            (lower, upper) = (upper, lower);
        }
        scratch.Add(s);
    }

    void MirrorForce(double[] p, double[] d, int j, int side, int mapSide, double[] slope, double inv, double[] to)
    {
        var g = G; int rs = g.RowStride, nx = g.Nx, nz = g.Nz, m0 = g.Map(0, j), kind = Options.SlopeForce;
        V vi = new(inv), half = new(0.5), one = V.One, far = new((g.ZF[1] - g.ZF[0]) / (g.ZF[2] - g.ZF[1])), grav = new(Physics.G);
        for (int k = 0; k < nz; k++)
        {
            int o = g.At(0, j, k), q = k * rs + Hl, m = m0;
            // the slope flux takes WUp of the cell above a face and WDn of the one below, over the depth of the cell: here the same weights
            V up = new(k + 1 < nz ? 0.5 * g.B[k + 1] * g.WDn[k + 1] / g.DZ[k] : 0), dn = new(k > 0 ? 0.5 * g.B[k] * g.WUp[k] / g.DZ[k] : 0), db1 = half * new V(g.DB[k]);
            V ground = new(0.25 * g.B[0]), i1 = new(1 / g.DZW[1]), i2 = new(1 / g.DZW[2]);
            for (int i = 0; i < nx; i += V.Count, o += V.Count, q += V.Count, m += V.Count)
            {
                V a = L(p, o), b = L(p, o - side), change = V.Zero, jj = one + (L(g.H, m) + L(g.H, m - mapSide)) * db1, s = L(slope, m), mass = one;
                if (k + 1 < nz) change += up * (L(p, o + rs) + L(p, o + rs - side) - a - b);
                if (k > 0) change += dn * (a + b - L(p, o - rs) - L(p, o - rs - side));
                else if (kind == 3)
                {
                    V p1 = L(p, o + rs) + L(p, o + rs - side), g1 = (p1 - a - b) * i1, g2 = (L(p, o + 2 * rs) + L(p, o + 2 * rs - side) - p1) * i2;
                    change += ground * (g1 + (g1 - g2) * far);
                }
                else
                {
                    change -= ground * grav * (L(d, o) + L(d, o - side));
                    if (kind == 2) mass = one + half * s * s / jj;
                }
                ((jj * (a - b) * vi - s * change) / mass).CopyTo(to, q);
            }
        }
    }

    /// <summary>J·dp/dx at the west face of one cell, for the tests.</summary>
    public double ForceAt(Func<double, double> pressureOfHeight, int i, int j, int k)
    {
        var p = new double[G.Size]; var to = new double[G.SlabStride + G.RowStride];
        for (int jj = -Hl; jj < G.Ny + Hl; jj++) for (int kk = 0; kk < G.Nz; kk++) for (int ii = -Hl; ii < G.Nx + Hl; ii++) p[G.At(ii, jj, kk)] = pressureOfHeight(G.CentreHeight(ii, jj, kk));
        Force(p, md, j, 1, 1, G.Hx, 1 / G.Dx, to);
        return to[k * G.RowStride + Hl + i];
    }

    void Slow()
    {
        var g = G; int nx = g.Nx, ny = g.Ny, nz = g.Nz, rs = g.RowStride, ss = g.SlabStride;
        double ix = 1 / g.Dx, iy = 1 / g.Dy;
        int W = V.Count;
        V half = new(0.5), vix = new(ix), viy = new(iy), grav = new(Physics.G), across = new(Options.UpwindAcross), upward = new(Options.UpwindUp);

        Rows((j0, j1) =>
        {
            // fluxes across the south face of the row (u, w, theta) or the centre south of it (v); carried from row to row
            var su = new double[ss]; var sv = new double[ss]; var sw = new double[ss]; var st = new double[ss];
            var nu = new double[ss]; var nv = new double[ss]; var nw = new double[ss]; var nt = new double[ss];
            var x1 = new double[rs]; var x2 = new double[rs]; var x3 = new double[rs]; var x4 = new double[rs];
            var zu = new double[ss + rs]; var zv = new double[ss + rs]; var zw = new double[ss + rs]; var zt = new double[ss + rs];
            var px = new double[ss + rs]; var py = new double[ss + rs];

            void South(int j, double[] fu, double[] fv, double[] fw, double[] ft)
            {
                for (int k = 0; k < nz; k++)
                {
                    int o = g.At(0, j, k), q = k * rs + Hl;
                    V up = new(g.WUp[k]), dn = new(g.WDn[k]);
                    for (int i = 0; i < nx; i += W, o += W, q += W)
                    {
                        V m = L(mv, o);
                        Flux5(m, L(th, o - 3 * ss), L(th, o - 2 * ss), L(th, o - ss), L(th, o), L(th, o + ss), L(th, o + 2 * ss), across).CopyTo(ft, q);
                        Flux5(half * (m + L(mv, o - 1)), L(u, o - 3 * ss), L(u, o - 2 * ss), L(u, o - ss), L(u, o), L(u, o + ss), L(u, o + 2 * ss)).CopyTo(fu, q);
                        // v lives on this face; its flux is at the centre of row j - 1
                        Flux5(half * (m + L(mv, o - ss)), L(v, o - 3 * ss), L(v, o - 2 * ss), L(v, o - ss), L(v, o), L(v, o + ss), L(v, o + 2 * ss)).CopyTo(fv, q);
                        if (k > 0)
                            Flux5(up * m + dn * L(mv, o - rs), L(w, o - 3 * ss), L(w, o - 2 * ss), L(w, o - ss), L(w, o), L(w, o + ss), L(w, o + 2 * ss)).CopyTo(fw, q);
                    }
                }
            }

            if (!twoD) South(j0, su, sv, sw, st);
            for (int j = j0; j < j1; j++)
            {
                if (!twoD) South(j + 1, nu, nv, nw, nt);

                Force(pp, md, j, 1, 1, g.Hx, ix, px);
                if (!twoD) Force(pp, md, j, ss, g.MapStride, g.Hy, iy, py);

                // fluxes up through the lower face k (u, v, theta) and through the centre k (w)
                for (int k = 1; k < nz; k++)
                {
                    int o = g.At(0, j, k), q = k * rs + Hl;
                    bool wide = k >= 2 && k <= nz - 2;
                    for (int i = 0; i < nx; i += W, o += W, q += W)
                    {
                        V m = L(om, o), mw1 = half * (m + L(om, o - 1)), ms1 = half * (m + L(om, o - south));
                        if (wide)
                        {
                            Flux3(m, L(th, o - 2 * rs), L(th, o - rs), L(th, o), L(th, o + rs), upward).CopyTo(zt, q);
                            Flux3(mw1, L(u, o - 2 * rs), L(u, o - rs), L(u, o), L(u, o + rs)).CopyTo(zu, q);
                            Flux3(ms1, L(v, o - 2 * rs), L(v, o - rs), L(v, o), L(v, o + rs)).CopyTo(zv, q);
                        }
                        else
                        {
                            (m * half * (L(th, o - rs) + L(th, o))).CopyTo(zt, q);
                            (mw1 * half * (L(u, o - rs) + L(u, o))).CopyTo(zu, q);
                            (ms1 * half * (L(v, o - rs) + L(v, o))).CopyTo(zv, q);
                        }
                    }
                }
                for (int k = 0; k < nz; k++)
                {
                    int o = g.At(0, j, k), q = k * rs + Hl;
                    bool wide = k >= 1 && k <= nz - 2;
                    for (int i = 0; i < nx; i += W, o += W, q += W)
                    {
                        V m = half * (L(om, o) + L(om, o + rs));
                        if (wide) Flux3(m, L(w, o - rs), L(w, o), L(w, o + rs), L(w, o + 2 * rs)).CopyTo(zw, q);
                        else (m * half * (L(w, o) + L(w, o + rs))).CopyTo(zw, q);
                    }
                }

                for (int k = 0; k < nz; k++)
                {
                    int o0 = g.At(0, j, k), q0 = k * rs + Hl;
                    V idz = new(1 / g.DZ[k]), idw = new(1 / g.DZW[k]), up = new(g.WUp[k]), dn = new(g.WDn[k]);
                    // weight of the air between the centres k - 1 and k: exact for a cubic
                    double[] w4 = g.Q[k]; int below = (g.QStart[k] - k) * rs;
                    if (!Options.WeightFromFour) { w4 = new double[4]; w4[k - 1 - g.QStart[k] < 0 ? 0 : k - 1 - g.QStart[k]] = g.WDn[k]; w4[Math.Max(1, k - g.QStart[k])] = g.WUp[k]; }
                    V h0 = grav * new V(w4[0]), h1 = grav * new V(w4[1]), h2 = grav * new V(w4[2]), h3 = grav * new V(w4[3]);
                    // fluxes along x: theta and w at the west face of cell i, u at the centre of cell i - 1, v at the corner
                    for (int i = 0; i < nx + 1; i += W)
                    {
                        int o = o0 + i, q = Hl + i; V m = L(mu, o);
                        Flux5(m, L(th, o - 3), L(th, o - 2), L(th, o - 1), L(th, o), L(th, o + 1), L(th, o + 2), across).CopyTo(x4, q);
                        Flux5(half * (m + L(mu, o - 1)), L(u, o - 3), L(u, o - 2), L(u, o - 1), L(u, o), L(u, o + 1), L(u, o + 2)).CopyTo(x1, q);
                        Flux5(half * (m + L(mu, o - south)), L(v, o - 3), L(v, o - 2), L(v, o - 1), L(v, o), L(v, o + 1), L(v, o + 2)).CopyTo(x2, q);
                        if (k > 0) Flux5(up * m + dn * L(mu, o - rs), L(w, o - 3), L(w, o - 2), L(w, o - 1), L(w, o), L(w, o + 1), L(w, o + 2)).CopyTo(x3, q);
                    }
                    for (int i = 0; i < nx; i += W)
                    {
                        int o = o0 + i, q = q0 + i, x = Hl + i;
                        V a = -vix * (L(mu, o + 1) - L(mu, o)) - idz * (L(om, o + rs) - L(om, o));
                        V b = -vix * (L(x4, x + 1) - L(x4, x)) - idz * (L(zt, q + rs) - L(zt, q));
                        // the u flux at slot i is the one at centre i - 1: the control volume of u(i) lies between slots i and i + 1
                        V c = -vix * (L(x1, x + 1) - L(x1, x)) - idz * (L(zu, q + rs) - L(zu, q)) - L(px, q);
                        V d = -vix * (L(x2, x + 1) - L(x2, x)) - idz * (L(zv, q + rs) - L(zv, q));
                        if (!twoD)
                        {
                            a -= viy * (L(mv, o + ss) - L(mv, o));
                            b -= viy * (L(nt, q) - L(st, q));
                            c -= viy * (L(nu, q) - L(su, q));
                            d -= viy * (L(nv, q) - L(sv, q)) + L(py, q);
                        }
                        if (HeatSource != null) b += L(HeatSource, o);
                        if (this.fu != null) { b += L(this.ft!, o); c += L(this.fu, o); d += L(this.fv!, o); }
                        a.CopyTo(rd, o); b.CopyTo(rt, o); c.CopyTo(ru, o); d.CopyTo(rv, o);
                        if (k == 0) continue;
                        V e = -vix * (L(x3, x + 1) - L(x3, x)) - idw * (L(zw, q) - L(zw, q - rs))
                            - idw * (L(pp, o) - L(pp, o - rs)) - (h0 * L(md, o + below) + h1 * L(md, o + below + rs) + h2 * L(md, o + below + 2 * rs) + h3 * L(md, o + below + 3 * rs));
                        if (!twoD) e -= viy * (L(nw, q) - L(sw, q));
                        if (this.fu != null) e += L(this.fw!, o);
                        e.CopyTo(rw, o);
                    }
                }
                (su, nu) = (nu, su); (sv, nv) = (nv, sv); (sw, nw) = (nw, sw); (st, nt) = (nt, st);
            }
        });
    }
}
