using System.Numerics;
using static Fs.Reference.Air.Physics;
using V = System.Numerics.Vector<double>;

namespace Fs.Reference.Air;

/// <summary>
/// Turbulent (or, for published tests, constant) stresses and heat fluxes on the bent grid, once a step, held over its three stages. Smagorinsky-Lilly with
/// the wall length of Mason and Thomson 1992 (DESIGN.md 2.6). The ground is free of stress, or has the drag of a neutral logarithmic wind over the roughness.
/// </summary>
public sealed partial class AirSolver
{
    /// <summary>Largest 2·K·(1/dx² + 1/dy² + 1/dz²) of the last step (1/s), K = diffusivity of heat: the closure is applied once a step, which is stable up to a step of 1 over this.</summary>
    public double LargestDiffusiveRate { get; private set; }

    void Turbulence()
    {
        var g = G; int nx = g.Nx, nz = g.Nz, rs = g.RowStride, ss = g.SlabStride, W = V.Count, ms = twoD ? 0 : g.MapStride;
        // the small-step fields are free at this point
        double[] s11 = u2, s22 = v2, s33 = w2, s12 = d2, s13 = t2, s23 = ti, q1 = p2, q2y = q2, q3 = tg, rk = ta;
        V half = new(0.5), two = new(2), quarter = new(0.25), one = V.One, vix = new(1 / g.Dx), viy = new(1 / g.Dy);

        // slope up the column at a centre, of the mean of two neighbours
        V UpC(double[] f, int o, int o1, int k)
        {
            if (k == 0) return half * (L(f, o + rs) + L(f, o1 + rs) - L(f, o) - L(f, o1)) / new V(g.DZW[1]);
            if (k == nz - 1) return half * (L(f, o) + L(f, o1) - L(f, o - rs) - L(f, o1 - rs)) / new V(g.DZW[nz - 1]);
            return half * (L(f, o + rs) + L(f, o1 + rs) - L(f, o - rs) - L(f, o1 - rs)) / new V(g.ZC[k + 1] - g.ZC[k - 1]);
        }
        V UpF(double[] f, int o, int o1, int k) => half * (L(f, o + rs) + L(f, o1 + rs) - L(f, o - rs) - L(f, o1 - rs)) / new V(g.ZF[k + 1] - g.ZF[k - 1]);

        // rates of strain
        Rows((j0, j1) =>
        {
            for (int j = j0; j < j1; j++)
                for (int k = 0; k < nz; k++)
                {
                    int o0 = g.At(0, j, k), m0 = g.Map(0, j);
                    V bc = new(g.BC[k]), db1 = new(g.DB[k]), bf = new(g.B[k]), dbw = new(g.DBW[k]), idz = new(1 / g.DZ[k]), idw = new(1 / g.DZW[k]);
                    for (int i = 0; i < nx; i += W)
                    {
                        int o = o0 + i, m = m0 + i;
                        V h = L(g.H, m), hx = L(g.Hx, m), hy = L(g.Hy, m);
                        V ij = one / (one + h * db1);
                        V e11 = vix * (L(u, o + 1) - L(u, o)) - bc * half * (hx + L(g.Hx, m + 1)) * ij * UpC(u, o, o + 1, k);
                        V e22 = twoD ? V.Zero : viy * (L(v, o + ss) - L(v, o)) - bc * half * (hy + L(g.Hy, m + ms)) * ij * UpC(v, o, o + ss, k);
                        (two * e11).CopyTo(s11, o); (two * e22).CopyTo(s22, o);
                        (two * (L(w, o + rs) - L(w, o)) * idz * ij).CopyTo(s33, o);
                        V hs = L(g.H, m - ms), hw = L(g.H, m - 1), hsw = L(g.H, m - ms - 1);
                        V ijc = one / (one + quarter * (h + hs + hw + hsw) * db1);
                        V e12 = vix * (L(v, o) - L(v, o - 1)) - bc * half * (hx + L(g.Hx, m - ms)) * ijc * UpC(v, o, o - 1, k);
                        if (!twoD) e12 += viy * (L(u, o) - L(u, o - ss)) - bc * half * (hy + L(g.Hy, m - 1)) * ijc * UpC(u, o, o - ss, k);
                        e12.CopyTo(s12, o);
                        if (k == 0) { V.Zero.CopyTo(s13, o); V.Zero.CopyTo(s23, o); continue; }
                        V jx = one / (one + half * (h + hw) * dbw), jy = one / (one + half * (h + hs) * dbw);
                        ((L(u, o) - L(u, o - rs)) * idw * jx + vix * (L(w, o) - L(w, o - 1)) - bf * hx * jx * UpF(w, o, o - 1, k)).CopyTo(s13, o);
                        V e23 = (L(v, o) - L(v, o - rs)) * idw * jy;
                        if (!twoD) e23 += viy * (L(w, o) - L(w, o - ss)) - bf * hy * jy * UpF(w, o, o - ss, k);
                        e23.CopyTo(s23, o);
                    }
                }
        });
        Halo(s12); Halo(s13); Halo(s23);

        // density times viscosity at centres
        var most = new double[g.Ny];
        Rows((j0, j1) =>
        {
            for (int j = j0; j < j1; j++)
            {
                double big = 0, across = 1 / (g.Dx * g.Dx) + (twoD ? 0 : 1 / (g.Dy * g.Dy)), heat = Options.FilterLength > 0 ? 1 / Options.TurbulentPrandtl : 1;
                for (int k = 0; k < nz; k++)
                    for (int i = 0; i < nx; i++)
                    {
                        int o = g.At(i, j, k);
                        double jac = g.J(i, j, k), rho = (db[o] + md[o]) / jac, nu = Options.ConstantViscosity;
                        if (Options.FilterLength > 0)
                        {
                            double a = 0, b = 0, c = 0;
                            void Add(ref double s, double x) => s += 0.25 * x * x;
                            Add(ref a, s12[o]); Add(ref a, s12[o + 1]); Add(ref a, s12[o + south]); Add(ref a, s12[o + 1 + south]);
                            // the faces at the ground and the top carry no strain of their own: the mean is taken over the others
                            double fw = k == 0 || k == nz - 1 ? 2 : 1;
                            if (k > 0) { Add(ref b, s13[o]); Add(ref b, s13[o + 1]); Add(ref c, s23[o]); Add(ref c, s23[o + south]); }
                            if (k < nz - 1) { Add(ref b, s13[o + rs]); Add(ref b, s13[o + 1 + rs]); Add(ref c, s23[o + rs]); Add(ref c, s23[o + south + rs]); }
                            double strain = 0.5 * (s11[o] * s11[o] + s22[o] * s22[o] + s33[o] * s33[o]) + a + fw * (b + c);
                            double dth = k == 0 ? (th[o + rs] - th[o]) / g.DZW[1] : k == nz - 1 ? (th[o] - th[o - rs]) / g.DZW[k] : (th[o + rs] - th[o - rs]) / (g.ZC[k + 1] - g.ZC[k - 1]);
                            double n2 = Physics.G / th[o] * dth / jac;
                            double wall = Karman * (g.CentreHeight(i, j, k) - g.H[g.Map(i, j)] + Options.Roughness), far = Options.SmagorinskyConstant * Options.FilterLength;
                            double l2 = Options.WallLength ? 1 / (1 / (far * far) + 1 / (wall * wall)) : far * far;
                            nu += l2 * Math.Sqrt(Math.Max(0, strain - n2 / Options.TurbulentPrandtl));
                        }
                        double dz = g.DZ[k] * jac;
                        big = Math.Max(big, 2 * heat * nu * (across + 1 / (dz * dz)));
                        rk[o] = rho * nu;
                    }
                most[j] = big;
            }
        });
        double largest = 0;
        foreach (double x in most) largest = Math.Max(largest, x);
        LargestDiffusiveRate = largest;
        Halo(rk);

        // stresses and heat fluxes. Heat diffuses 1/Pr times faster in the closure, equally fast with a constant viscosity.
        V pr = new(Options.FilterLength > 0 ? 1 / Options.TurbulentPrandtl : 1);
        Rows((j0, j1) =>
        {
            for (int j = j0; j < j1; j++)
                for (int k = 0; k < nz; k++)
                {
                    int o0 = g.At(0, j, k), m0 = g.Map(0, j);
                    V bc = new(g.BC[k]), db1 = new(g.DB[k]), dbw = new(g.DBW[k]), idw = new(1 / g.DZW[k]), up = new(g.WUp[k]), dn = new(g.WDn[k]);
                    for (int i = 0; i < nx; i += W)
                    {
                        int o = o0 + i, m = m0 + i;
                        V r = L(rk, o), rw1 = L(rk, o - 1), rs1 = L(rk, o - south), h = L(g.H, m);
                        (r * L(s11, o)).CopyTo(s11, o); (r * L(s22, o)).CopyTo(s22, o); (r * L(s33, o)).CopyTo(s33, o);
                        (quarter * (r + rw1 + rs1 + L(rk, o - south - 1)) * L(s12, o)).CopyTo(s12, o);
                        V jx = one + half * (h + L(g.H, m - 1)) * db1;
                        (pr * half * (r + rw1) * (vix * (L(th, o) - L(th, o - 1)) - bc * L(g.Hx, m) / jx * UpC(th, o, o - 1, k))).CopyTo(q1, o);
                        if (!twoD)
                        {
                            V jy = one + half * (h + L(g.H, m - ms)) * db1;
                            (pr * half * (r + rs1) * (viy * (L(th, o) - L(th, o - ss)) - bc * L(g.Hy, m) / jy * UpC(th, o, o - ss, k))).CopyTo(q2y, o);
                        }
                        if (k == 0) { V.Zero.CopyTo(q3, o); continue; }
                        V rf = up * r + dn * L(rk, o - rs), rfw = up * rw1 + dn * L(rk, o - 1 - rs), rfs = up * rs1 + dn * L(rk, o - south - rs);
                        (half * (rf + rfw) * L(s13, o)).CopyTo(s13, o);
                        (half * (rf + rfs) * L(s23, o)).CopyTo(s23, o);
                        (pr * rf * (L(th, o) - L(th, o - rs)) * idw / (one + h * dbw)).CopyTo(q3, o);
                    }
                }
        });
        Halo(s11); Halo(s22); Halo(s33); Halo(s12); Halo(s13); Halo(s23); Halo(q1); if (!twoD) Halo(q2y);

        // their divergence, and the drag
        double law = Karman / Math.Log(g.ZC[0] / Options.Roughness + 1);
        V drag = new(law * law);
        Rows((j0, j1) =>
        {
            // flux of u, v and heat up through face k; of w through centre k
            V Zu(int o, int m, int k)
            {
                if (k == 0 || k == nz) return V.Zero;
                V z = L(s13, o);
                if (g.Flat) return z;
                V up = new(g.WUp[k]), dn = new(g.WDn[k]), b = new(g.B[k]);
                z -= b * L(g.Hx, m) * half * (up * (L(s11, o) + L(s11, o - 1)) + dn * (L(s11, o - rs) + L(s11, o - 1 - rs)));
                if (!twoD) z -= b * quarter * half * (L(g.Hy, m) + L(g.Hy, m - 1) + L(g.Hy, m + ms) + L(g.Hy, m + ms - 1)) * (up * (L(s12, o) + L(s12, o + ss)) + dn * (L(s12, o - rs) + L(s12, o + ss - rs)));
                return z;
            }
            V Zv(int o, int m, int k)
            {
                if (k == 0 || k == nz) return V.Zero;
                V z = L(s23, o);
                if (g.Flat) return z;
                V up = new(g.WUp[k]), dn = new(g.WDn[k]), b = new(g.B[k]);
                z -= b * L(g.Hy, m) * half * (up * (L(s22, o) + L(s22, o - south)) + dn * (L(s22, o - rs) + L(s22, o - south - rs)));
                z -= b * quarter * half * (L(g.Hx, m) + L(g.Hx, m + 1) + L(g.Hx, m - ms) + L(g.Hx, m - ms + 1)) * (up * (L(s12, o) + L(s12, o + 1)) + dn * (L(s12, o - rs) + L(s12, o + 1 - rs)));
                return z;
            }
            V Zt(int o, int m, int k)
            {
                if (k == 0 || k == nz) return V.Zero;
                V z = L(q3, o);
                if (g.Flat) return z;
                V up = new(g.WUp[k]), dn = new(g.WDn[k]), b = new(g.B[k]), hx = L(g.Hx, m), hx1 = L(g.Hx, m + 1);
                z -= b * half * (up * (hx * L(q1, o) + hx1 * L(q1, o + 1)) + dn * (hx * L(q1, o - rs) + hx1 * L(q1, o + 1 - rs)));
                if (!twoD) { V hy = L(g.Hy, m), hy1 = L(g.Hy, m + ms); z -= b * half * (up * (hy * L(q2y, o) + hy1 * L(q2y, o + ss)) + dn * (hy * L(q2y, o - rs) + hy1 * L(q2y, o + ss - rs))); }
                return z;
            }
            V Zw(int o, int m, int k)
            {
                V z = L(s33, o);
                if (g.Flat) return z;
                V b0 = new(g.B[k]), b1 = new(g.B[k + 1]);
                V hx = L(g.Hx, m), hx1 = L(g.Hx, m + 1);
                z -= quarter * (b0 * (hx * L(s13, o) + hx1 * L(s13, o + 1)) + (k + 1 < nz ? b1 * (hx * L(s13, o + rs) + hx1 * L(s13, o + 1 + rs)) : V.Zero));
                if (!twoD) { V hy = L(g.Hy, m), hy1 = L(g.Hy, m + ms); z -= quarter * (b0 * (hy * L(s23, o) + hy1 * L(s23, o + ss)) + (k + 1 < nz ? b1 * (hy * L(s23, o + rs) + hy1 * L(s23, o + ss + rs)) : V.Zero)); }
                return z;
            }
            for (int j = j0; j < j1; j++)
                for (int k = 0; k < nz; k++)
                {
                    int o0 = g.At(0, j, k), m0 = g.Map(0, j);
                    V db1 = new(g.DB[k]), dbw = new(g.DBW[k]), idz = new(1 / g.DZ[k]), idw = new(1 / g.DZW[k]);
                    for (int i = 0; i < nx; i += W)
                    {
                        int o = o0 + i, m = m0 + i;
                        V h = L(g.H, m), hw = L(g.H, m - 1), he = L(g.H, m + 1), hs = L(g.H, m - ms), hn = L(g.H, m + ms), hsw = L(g.H, m - ms - 1), hnw = L(g.H, m + ms - 1), hse = L(g.H, m - ms + 1);
                        V j0c = one + h * db1, jw = one + hw * db1, js = one + hs * db1;
                        V jxw = one + half * (h + hw) * db1, jxe = one + half * (h + he) * db1, jys = one + half * (h + hs) * db1, jyn = one + half * (h + hn) * db1;
                        V csw = one + quarter * (h + hw + hs + hsw) * db1, cnw = one + quarter * (h + hw + hn + hnw) * db1, cse = one + quarter * (h + he + hs + hse) * db1;

                        V du = vix * (j0c * L(s11, o) - jw * L(s11, o - 1)) + idz * (Zu(o + rs, m, k + 1) - Zu(o, m, k));
                        V dv = vix * (cse * L(s12, o + 1) - csw * L(s12, o)) + idz * (Zv(o + rs, m, k + 1) - Zv(o, m, k));
                        V dh = vix * (jxe * L(q1, o + 1) - jxw * L(q1, o)) + idz * (Zt(o + rs, m, k + 1) - Zt(o, m, k));
                        if (!twoD)
                        {
                            du += viy * (cnw * L(s12, o + ss) - csw * L(s12, o));
                            dv += viy * (j0c * L(s22, o) - js * L(s22, o - ss));
                            dh += viy * (jyn * L(q2y, o + ss) - jys * L(q2y, o));
                        }
                        if (k == 0 && Options.GroundDrag)
                        {
                            V ua = L(u, o), va = L(v, o), v4 = quarter * (va + L(v, o - 1) + L(v, o + south) + L(v, o + south - 1)), u4 = quarter * (ua + L(u, o + 1) + L(u, o - south) + L(u, o - south + 1));
                            V rho = L(db, o) + L(md, o);
                            du -= idz * drag * half * (rho / j0c + (L(db, o - 1) + L(md, o - 1)) / jw) * Vector.SquareRoot(ua * ua + v4 * v4) * ua;
                            dv -= idz * drag * half * (rho / j0c + (L(db, o - south) + L(md, o - south)) / js) * Vector.SquareRoot(va * va + u4 * u4) * va;
                        }
                        du.CopyTo(fu!, o); dv.CopyTo(fv!, o); dh.CopyTo(ft!, o);
                        if (k == 0) continue;
                        V fxw = one + half * (h + hw) * dbw, fxe = one + half * (h + he) * dbw, fys = one + half * (h + hs) * dbw, fyn = one + half * (h + hn) * dbw;
                        V dw = vix * (fxe * L(s13, o + 1) - fxw * L(s13, o)) + idw * (Zw(o, m, k) - Zw(o - rs, m, k - 1));
                        if (!twoD) dw += viy * (fyn * L(s23, o + ss) - fys * L(s23, o));
                        dw.CopyTo(fw!, o);
                    }
                }
        });
    }
}
