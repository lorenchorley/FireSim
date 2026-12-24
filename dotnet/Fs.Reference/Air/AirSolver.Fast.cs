using System.Numerics;
using static Fs.Reference.Air.Physics;
using V = System.Numerics.Vector<double>;

namespace Fs.Reference.Air;

/// <summary>
/// Sound and gravity waves in small steps (Klemp, Skamarock and Dudhia 2007): the unknowns are departures from the last stage. Momentum across goes
/// forward with the pressure, then w, mass and heat are solved together up each column.
/// </summary>
public sealed partial class AirSolver
{
    double Damp(double zeta)
    {
        if (!(Options.DampingRate > 0) || zeta <= Options.DampingFrom) return 0;
        double s = Math.Sin(0.5 * Math.PI * (zeta - Options.DampingFrom) / (G.ZF[G.Nz] - Options.DampingFrom));
        return Options.DampingRate * s * s;
    }

    /// <summary>Factors of the column solve for the unknown flux through the faces 1 to Nz - 1, from the state of the last stage.</summary>
    void Factor(double tau)
    {
        var g = G; int nx = g.Nx, nz = g.Nz, rs = g.RowStride;
        double a = 0.5 * tau * (1 + Options.OffCentring);
        V a2 = new(a * a), grav = new(Physics.G), one = V.One;
        Rows((j0, j1) =>
        {
            for (int j = j0; j < j1; j++)
                for (int k = 1; k < nz; k++)
                {
                    int o = g.At(0, j, k), m = g.Map(0, j);
                    double zUp = g.DZ[k], zDn = g.DZ[k - 1], zw = g.DZW[k];
                    V up = new(g.WUp[k]), dn = new(g.WDn[k]), dbw = new(g.DBW[k]), damp = new(1 + tau * Damp(g.ZF[k]));
                    V iu = new(1 / (zUp * zw)), id = new(1 / (zDn * zw)), ju = new(1 / zUp), jd = new(1 / zDn);
                    for (int i = 0; i < nx; i += V.Count, o += V.Count, m += V.Count)
                    {
                        V cu = L(cc, o), cd = L(cc, o - rs), t0 = Face(th, o, k);
                        V diag = (one + L(g.H, m) * dbw) * damp + a2 * (cu * t0 * iu + cd * t0 * id + grav * (up * ju - dn * jd));
                        V low = k > 1 ? a2 * (grav * dn * jd - cd * Face(th, o - rs, k - 1) * id) : V.Zero;
                        V high = k < nz - 1 ? -a2 * (cu * Face(th, o + rs, k + 1) * iu + grav * up * ju) : V.Zero;
                        V inv = one / (k > 1 ? diag - low * L(tg, o - rs) : diag);
                        low.CopyTo(ta, o); inv.CopyTo(ti, o); (high * inv).CopyTo(tg, o);
                    }
                }
        });
    }

    /// <summary>Value at face k by linear interpolation between the two centres.</summary>
    V Face(double[] q, int o, int k) => new V(G.WDn[k]) * L(q, o) + new V(G.WUp[k]) * L(q, o - G.RowStride);

    void Fast(double tau, int n)
    {
        var g = G; int nx = g.Nx, ny = g.Ny, nz = g.Nz, rs = g.RowStride, ss = g.SlabStride, W = V.Count;
        double ix = 1 / g.Dx, iy = 1 / g.Dy;
        V dt = new(tau), a = new(0.5 * tau * (1 + Options.OffCentring)), b = new(0.5 * tau * (1 - Options.OffCentring));
        V grav = new(Physics.G), half = new(0.5), one = V.One, vix = new(ix), viy = new(iy), dd = new(Options.DivergenceDamping);

        // departures of the start of the step from the last stage
        Rows((j0, j1) =>
        {
            for (int o = g.At(-Hl, j0, 0); o < g.At(-Hl, j1, 0); o++)
            {
                u2[o] = mu0[o] - mu[o]; v2[o] = mv0[o] - mv[o]; w2[o] = mw0[o] - mw[o]; d2[o] = md0[o] - md[o]; t2[o] = mt0[o] - mt[o];
            }
        });
        Halo(u2); Halo(v2); Halo(t2);
        Rows((j0, j1) =>
        {
            for (int j = j0; j < j1; j++)
                for (int k = 0; k < nz; k++)
                {
                    int o = g.At(0, j, k), m = g.Map(0, j);
                    V dbw = new(g.DBW[k]);
                    for (int i = 0; i < nx; i += W, o += W, m += W)
                    {
                        V p = L(cc, o) * L(t2, o);
                        p.CopyTo(p2, o); p.CopyTo(q2, o);
                        if (k == 0) continue;
                        V f = L(w2, o) / (one + L(g.H, m) * dbw);
                        if (!g.Flat) f -= MetricRow(u2, v2, o, m, k);
                        f.CopyTo(o2, o);
                    }
                }
        });

        for (int step = 0; step < n; step++)
        {
            // p2 = pressure now, q2 = pressure weighted forward
            Halo(q2);
            Rows((j0, j1) =>
            {
                for (int j = j0; j < j1; j++)
                    for (int k = 0; k < nz; k++)
                    {
                        int o = g.At(0, j, k), m = g.Map(0, j);
                        for (int i = 0; i < nx; i += W, o += W, m += W)
                        {
                            (L(u2, o) + dt * (L(ru, o) - Force(q2, o, m, k, 1, 1, g.Hx, ix))).CopyTo(u2, o);
                            if (twoD) (L(v2, o) + dt * L(rv, o)).CopyTo(v2, o);
                            else (L(v2, o) + dt * (L(rv, o) - Force(q2, o, m, k, ss, g.MapStride, g.Hy, iy))).CopyTo(v2, o);
                        }
                    }
            });
            Halo(u2); Halo(v2);
            Rows((j0, j1) =>
            {
                var ds = new double[ss]; var ts = new double[ss]; var sl = new double[ss];
                for (int j = j0; j < j1; j++)
                {
                    for (int k = 0; k < nz; k++)
                    {
                        int o = g.At(0, j, k), q = k * rs + Hl;
                        V idz = b * new V(1 / g.DZ[k]);
                        for (int i = 0; i < nx; i += W, o += W, q += W)
                        {
                            V t0 = L(th, o), lo = k > 0 ? L(o2, o) : V.Zero, hi = k < nz - 1 ? L(o2, o + rs) : V.Zero;
                            V ue = L(u2, o + 1), uw = L(u2, o);
                            V dv = vix * (ue - uw), hv = vix * half * (ue * (t0 + L(th, o + 1)) - uw * (t0 + L(th, o - 1)));
                            if (!twoD)
                            {
                                V vn = L(v2, o + ss), vs = L(v2, o);
                                dv += viy * (vn - vs); hv += viy * half * (vn * (t0 + L(th, o + ss)) - vs * (t0 + L(th, o - ss)));
                            }
                            (L(d2, o) + dt * (L(rd, o) - dv) - idz * (hi - lo)).CopyTo(ds, q);
                            V tl = k > 0 ? lo * Face(th, o, k) : V.Zero, tu = k < nz - 1 ? hi * Face(th, o + rs, k + 1) : V.Zero;
                            (L(t2, o) + dt * (L(rt, o) - hv) - idz * (tu - tl)).CopyTo(ts, q);
                        }
                    }
                    for (int k = 1; k < nz; k++)
                    {
                        int o = g.At(0, j, k), q = k * rs + Hl, m = g.Map(0, j);
                        double rate = Damp(g.ZF[k]);
                        V idw = new(1 / g.DZW[k]), up = new(g.WUp[k]), dn = new(g.WDn[k]), dbw = new(g.DBW[k]), damp = new(1 + tau * rate), vr = new(rate);
                        for (int i = 0; i < nx; i += W, o += W, q += W, m += W)
                        {
                            V jac = (one + L(g.H, m) * dbw) * damp;
                            V r = L(w2, o) + dt * L(rw, o)
                                - b * ((L(p2, o) - L(p2, o - rs)) * idw + grav * (up * L(d2, o) + dn * L(d2, o - rs)))
                                - a * ((L(cc, o) * L(ts, q) - L(cc, o - rs) * L(ts, q - rs)) * idw + grav * (up * L(ds, q) + dn * L(ds, q - rs)));
                            if (rate > 0) r -= dt * vr * L(mw, o);
                            if (!g.Flat) { V s = MetricRow(u2, v2, o, m, k); s.CopyTo(sl, q); r -= jac * s; }
                            if (k > 1) r -= L(ta, o) * L(o2, o - rs);
                            (r * L(ti, o)).CopyTo(o2, o);
                        }
                    }
                    for (int k = nz - 2; k >= 1; k--)
                    {
                        int o = g.At(0, j, k);
                        for (int i = 0; i < nx; i += W, o += W) (L(o2, o) - L(tg, o) * L(o2, o + rs)).CopyTo(o2, o);
                    }
                    for (int k = 0; k < nz; k++)
                    {
                        int o = g.At(0, j, k), q = k * rs + Hl, m = g.Map(0, j);
                        V idz = a * new V(1 / g.DZ[k]), dbw = new(g.DBW[k]);
                        for (int i = 0; i < nx; i += W, o += W, q += W, m += W)
                        {
                            V lo = k > 0 ? L(o2, o) : V.Zero, hi = k < nz - 1 ? L(o2, o + rs) : V.Zero;
                            V tl = k > 0 ? lo * Face(th, o, k) : V.Zero, tu = k < nz - 1 ? hi * Face(th, o + rs, k + 1) : V.Zero;
                            V t = L(ts, q) - idz * (tu - tl);
                            t.CopyTo(t2, o); (L(ds, q) - idz * (hi - lo)).CopyTo(d2, o);
                            if (k > 0) ((one + L(g.H, m) * dbw) * (g.Flat ? lo : lo + L(sl, q))).CopyTo(w2, o);
                            V p = L(cc, o) * t;
                            (p + dd * (p - L(p2, o))).CopyTo(q2, o); p.CopyTo(p2, o);
                        }
                    }
                }
            });
        }

        Rows((j0, j1) =>
        {
            for (int o = g.At(-Hl, j0, 0); o < g.At(-Hl, j1, 0); o++) { mu[o] += u2[o]; mv[o] += v2[o]; mw[o] += w2[o]; md[o] += d2[o]; mt[o] += t2[o]; }
        });
    }
}
