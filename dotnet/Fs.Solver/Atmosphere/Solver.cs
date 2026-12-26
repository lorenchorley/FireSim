// src/atmosphere/solver.ts: the multigrid and PCG solver of the elliptic equation on the terrain-following grid.
// The line relaxation, the gradient and the divergence are the kernels of Fs.Kernel.Air.
using Fs.Kernel.Air;

namespace Fs.Solver.Atmosphere;

public sealed class BoundaryMasks
{
    public required byte[] ActiveU { get; set; }
    public required byte[] ActiveV { get; set; }
    public required bool TopActive { get; set; }
}

public enum SolveMethod
{
    [Wire("dc")] Dc,
    [Wire("pcg")] Pcg,
    [Wire("none")] None,
}

public sealed class SolveResult
{
    public required int Iterations { get; set; }
    public required double RelResidual { get; set; }
    public required double Rate { get; set; }
    public required SolveMethod Method { get; set; }
}

public sealed class SolveOptions
{
    public required double Tol { get; set; }
    public int? MinIter { get; set; }
    public required int MaxIter { get; set; }
    public bool? AllowPcg { get; set; }
    public bool? CheckLast { get; set; }
}

public sealed class EllipticSolver
{
    /// <summary>Symmetric sweep pairs on the coarsest level (at most 8 x 8 columns).</summary>
    const int CoarseSweeps = 10;

    /// <summary>A multigrid level: float32 storage (the V-cycle is a preconditioner, the outer residual stays float64).</summary>
    internal sealed class Level
    {
        /// <summary>Cx, Cy, Cz, TInv, TC, X and B, as the relaxation kernel takes them.</summary>
        public required AirLevel Air;
        public required float[] Diag;
        public required float[] R;
        // Transfer to the next coarser level: per fine i (j) the two coarse indices and the weight of the second.
        public int[] Px0 = [], Px1 = [], Py0 = [], Py1 = [];
        public double[] Ax0 = [], Ax1 = [], Ay0 = [], Ay1 = [];
    }

    public AtmosGrid G { get; }
    public double Rh;
    public double Rv;
    public BoundaryMasks Masks;
    /// <summary>Set when the system has no Dirichlet face (compatibility: remove the mean).</summary>
    public bool Singular;
    /// <summary>How the kernels run (vector, threads). Every form gives the same bits.</summary>
    public AirExec Exec = AirExec.Vec;

    List<Level> _levels = [];
    /// <summary>Metric factor (1 - zetaF[m] / H') per w-face level.</summary>
    readonly double[] _fzeta;
    /// <summary>Coarse-row buffer of the separable transfers.</summary>
    readonly double[] _rowBuf;
    // PCG scratch.
    readonly double[] _pr, _pz, _pp, _pAp;
    readonly AirRelax _relax = new();
    readonly AirMasks _airMasks;
    readonly AirOps _ops;

    public EllipticSolver(AtmosGrid g, double Rh, double Rv, BoundaryMasks masks)
    {
        G = g;
        this.Rh = Rh;
        this.Rv = Rv;
        Masks = masks;
        _fzeta = new double[g.Nz + 1];
        for (int m = 0; m <= g.Nz; m++) _fzeta[m] = 1 - g.ZetaF[m] / g.Hp;
        _rowBuf = new double[g.Nx + 1];
        _pr = new double[g.N];
        _pz = new double[g.N];
        _pp = new double[g.N];
        _pAp = new double[g.N];
        var air = new AirGrid(g.Nx, g.Ny, g.Nz, g.Dx, g.Hp, g.Dzeta, g.DzetaW, g.J, g.Ju, g.Jv, g.Zsx, g.Zsy, _fzeta);
        _airMasks = new AirMasks(masks.ActiveU, masks.ActiveV, masks.TopActive);
        _ops = new AirOps(air, _airMasks);
        Build();
    }

    /// <summary>All lateral faces active (the mass-consistent problem).</summary>
    public static BoundaryMasks AllLateralActive(AtmosGrid g, bool topActive)
    {
        var u = new byte[g.NU];
        var v = new byte[g.NV];
        Array.Fill(u, (byte)1);
        Array.Fill(v, (byte)1);
        return new BoundaryMasks { ActiveU = u, ActiveV = v, TopActive = topActive };
    }

    /// <summary>Change weights and/or boundary masks and rebuild the hierarchy (O(N)).</summary>
    public void Reconfigure(double Rh, double Rv, BoundaryMasks masks)
    {
        this.Rh = Rh;
        this.Rv = Rv;
        Masks = masks;
        Build();
    }

    // ───────────── hierarchy ─────────────

    void Build()
    {
        AtmosGrid g = G;
        int nx = g.Nx, ny = g.Ny, nz = g.Nz, plane = g.Plane;
        double dx = g.Dx;
        byte[] activeU = Masks.ActiveU, activeV = Masks.ActiveV;
        bool topActive = Masks.TopActive;
        double Rh = this.Rh;
        double Rv = this.Rv;
        int nx1 = nx + 1;
        Level L0 = _levels.Count > 0 ? _levels[0] : AllocLevel(nx, ny, nz);
        AirLevel a0 = L0.Air;
        // x-faces
        bool anyDirichlet = topActive;
        for (int k = 0; k < nz; k++)
        {
            double dzk = g.Dzeta[k];
            for (int j = 0; j < ny; j++)
            {
                for (int iu = 0; iu <= nx; iu++)
                {
                    int f = (k * ny + j) * nx1 + iu;
                    bool bnd = iu == 0 || iu == nx;
                    double c = 0;
                    if (!bnd) c = (Rh * g.Ju[j * nx1 + iu] * dx * dzk) / dx;
                    else if (activeU[f] != 0)
                    {
                        c = (Rh * g.Ju[j * nx1 + iu] * dx * dzk) / (0.5 * dx);
                        anyDirichlet = true;
                    }
                    a0.Cx[f] = (float)c;
                }
            }
            for (int jv = 0; jv <= ny; jv++)
            {
                for (int i = 0; i < nx; i++)
                {
                    int f = (k * (ny + 1) + jv) * nx + i;
                    bool bnd = jv == 0 || jv == ny;
                    double c = 0;
                    if (!bnd) c = (Rh * g.Jv[jv * nx + i] * dx * dzk) / dx;
                    else if (activeV[f] != 0)
                    {
                        c = (Rh * g.Jv[jv * nx + i] * dx * dzk) / (0.5 * dx);
                        anyDirichlet = true;
                    }
                    a0.Cy[f] = (float)c;
                }
            }
        }
        double area = dx * dx;
        for (int m = 0; m <= nz; m++)
        {
            double fz = _fzeta[m];
            for (int c = 0; c < plane; c++)
            {
                double v = 0;
                if (m > 0 && m < nz)
                {
                    double zx = g.Zsx[c] * fz;
                    double zy = g.Zsy[c] * fz;
                    v = (area * (Rv + Rh * (zx * zx + zy * zy))) / (g.J[c] * g.DzetaW[m]);
                }
                else if (m == nz && topActive) v = (area * Rv) / (g.J[c] * g.DzetaW[m]);
                a0.Cz[m * plane + c] = (float)v;
            }
        }
        Singular = !anyDirichlet;
        _levels = [L0];
        FinishLevel(L0);
        // Coarse levels.
        Level fine = L0;
        while (fine.Air.Nx > 8 || fine.Air.Ny > 8)
        {
            if (fine.Air.Nx <= 2 && fine.Air.Ny <= 2) break;
            int cnx = fine.Air.Nx > 8 ? (fine.Air.Nx + 1) / 2 : fine.Air.Nx;
            int cny = fine.Air.Ny > 8 ? (fine.Air.Ny + 1) / 2 : fine.Air.Ny;
            Level C = AllocLevel(cnx, cny, nz);
            Coarsen(fine, C);
            FinishLevel(C);
            _levels.Add(C);
            fine = C;
        }
    }

    static Level AllocLevel(int nx, int ny, int nz)
    {
        var air = new AirLevel(nx, ny, nz);
        return new Level { Air = air, Diag = new float[air.N], R = new float[air.N] };
    }

    /// <summary>
    /// Transfer weights for one direction: fine n to coarse nc (coarse cell I covers fine 2I, 2I+1 when coarsened). Fine value =
    /// a0 X[p0] + a1 X[p1]. Beyond the extreme coarse centres the interpolation goes toward the boundary ghost.
    /// </summary>
    static (int[] P0, int[] P1, double[] A0, double[] A1, int[] Start, int[] Width) Transfer(int n, int nc, bool dirLo, bool dirHi)
    {
        var p0 = new int[n];
        var p1 = new int[n];
        var a0 = new double[n];
        var a1 = new double[n];
        var start = new int[nc];
        var width = new int[nc];
        bool coarsened = nc < n;
        var cc = new double[nc];
        for (int I = 0; I < nc; I++)
        {
            start[I] = coarsened ? 2 * I : I;
            width[I] = coarsened ? Math.Min(2, n - 2 * I) : 1;
            cc[I] = start[I] + width[I] / 2.0;
        }
        for (int i = 0; i < n; i++)
        {
            double xi = i + 0.5;
            if (xi <= cc[0])
            {
                p0[i] = 0;
                p1[i] = 0;
                a0[i] = dirLo ? xi / cc[0] : 1;
                a1[i] = 0;
                continue;
            }
            if (xi >= cc[nc - 1])
            {
                p0[i] = nc - 1;
                p1[i] = nc - 1;
                a0[i] = dirHi ? (n - xi) / (n - cc[nc - 1]) : 1;
                a1[i] = 0;
                continue;
            }
            int I = 0;
            while (I < nc - 2 && cc[I + 1] < xi) I++;
            double w = (xi - cc[I]) / (cc[I + 1] - cc[I]);
            p0[i] = I;
            p1[i] = I + 1;
            a0[i] = 1 - w;
            a1[i] = w;
        }
        return (p0, p1, a0, a1, start, width);
    }

    /// <summary>A side counts as Dirichlet for the transfer when at least half of its boundary faces carry a coefficient.</summary>
    static (bool W, bool E, bool S, bool N) SideDirichlet(Level F)
    {
        AirLevel a = F.Air;
        int nx = a.Nx, ny = a.Ny, nz = a.Nz;
        int nx1 = nx + 1;
        int w = 0, e = 0, s = 0, n = 0;
        for (int k = 0; k < nz; k++)
        {
            for (int j = 0; j < ny; j++)
            {
                if (a.Cx[(k * ny + j) * nx1] > 0) w++;
                if (a.Cx[(k * ny + j) * nx1 + nx] > 0) e++;
            }
            for (int i = 0; i < nx; i++)
            {
                if (a.Cy[(k * (ny + 1)) * nx + i] > 0) s++;
                if (a.Cy[(k * (ny + 1) + ny) * nx + i] > 0) n++;
            }
        }
        return (2 * w >= ny * nz, 2 * e >= ny * nz, 2 * s >= nx * nz, 2 * n >= nx * nz);
    }

    /// <summary>Rediscretise the 7-point operator on the coarse level (sum rules of the flux form).</summary>
    static void Coarsen(Level F, Level C)
    {
        var side = SideDirichlet(F);
        AirLevel f = F.Air, c = C.Air;
        var tx = Transfer(f.Nx, c.Nx, side.W, side.E);
        var ty = Transfer(f.Ny, c.Ny, side.S, side.N);
        F.Px0 = tx.P0;
        F.Px1 = tx.P1;
        F.Ax0 = tx.A0;
        F.Ax1 = tx.A1;
        F.Py0 = ty.P0;
        F.Py1 = ty.P1;
        F.Ay0 = ty.A0;
        F.Ay1 = ty.A1;
        int nz = f.Nz;
        int fnx1 = f.Nx + 1;
        int cnx1 = c.Nx + 1;
        // x-faces: coarse face IU sits at fine face Start[IU] (or F.Nx at the east edge).
        for (int k = 0; k < nz; k++)
        {
            for (int J = 0; J < c.Ny; J++)
            {
                for (int IU = 0; IU <= c.Nx; IU++)
                {
                    int iu = IU < c.Nx ? tx.Start[IU] : f.Nx;
                    double s = 0;
                    for (int j = ty.Start[J]; j < ty.Start[J] + ty.Width[J]; j++) s += FsConv.D(f.Cx[(k * f.Ny + j) * fnx1 + iu]);
                    double d;
                    if (IU == 0) d = tx.Width[0];
                    else if (IU == c.Nx) d = tx.Width[c.Nx - 1];
                    else d = 0.5 * (tx.Width[IU - 1] + tx.Width[IU]);
                    c.Cx[(k * c.Ny + J) * cnx1 + IU] = (float)(s / d);
                }
            }
            for (int JV = 0; JV <= c.Ny; JV++)
            {
                int jv = JV < c.Ny ? ty.Start[JV] : f.Ny;
                for (int I = 0; I < c.Nx; I++)
                {
                    double s = 0;
                    for (int i = tx.Start[I]; i < tx.Start[I] + tx.Width[I]; i++) s += FsConv.D(f.Cy[(k * (f.Ny + 1) + jv) * f.Nx + i]);
                    double d;
                    if (JV == 0) d = ty.Width[0];
                    else if (JV == c.Ny) d = ty.Width[c.Ny - 1];
                    else d = 0.5 * (ty.Width[JV - 1] + ty.Width[JV]);
                    c.Cy[(k * (c.Ny + 1) + JV) * c.Nx + I] = (float)(s / d);
                }
            }
        }
        for (int m = 0; m <= nz; m++)
        {
            for (int J = 0; J < c.Ny; J++)
            {
                for (int I = 0; I < c.Nx; I++)
                {
                    double s = 0;
                    for (int j = ty.Start[J]; j < ty.Start[J] + ty.Width[J]; j++)
                    {
                        for (int i = tx.Start[I]; i < tx.Start[I] + tx.Width[I]; i++) s += FsConv.D(f.Cz[m * f.Plane + j * f.Nx + i]);
                    }
                    c.Cz[m * c.Plane + J * c.Nx + I] = (float)s;
                }
            }
        }
    }

    /// <summary>Diagonal = sum of face coefficients; pre-factorise every z-line (Thomas).</summary>
    static void FinishLevel(Level L)
    {
        AirLevel a = L.Air;
        int nx = a.Nx, ny = a.Ny, nz = a.Nz, plane = a.Plane;
        int nx1 = nx + 1;
        float[] cx = a.Cx, cy = a.Cy, cz = a.Cz;
        for (int k = 0; k < nz; k++)
        {
            for (int j = 0; j < ny; j++)
            {
                for (int i = 0; i < nx; i++)
                {
                    int c = j * nx + i;
                    int fu = (k * ny + j) * nx1 + i;
                    int fv = (k * (ny + 1) + j) * nx + i;
                    L.Diag[k * plane + c] = (float)(FsConv.D(cx[fu]) + FsConv.D(cx[fu + 1]) + FsConv.D(cy[fv]) + FsConv.D(cy[fv + nx]) + FsConv.D(cz[k * plane + c]) + FsConv.D(cz[(k + 1) * plane + c]));
                }
            }
        }
        for (int c = 0; c < plane; c++)
        {
            double cPrev = 0;
            for (int k = 0; k < nz; k++)
            {
                int idx = k * plane + c;
                double low = k > 0 ? cz[k * plane + c] : 0;
                double up = k < nz - 1 ? cz[(k + 1) * plane + c] : 0;
                double den = FsConv.D(L.Diag[idx]) - low * cPrev;
                double inv = den > 0 ? 1 / den : 0;
                a.TInv[idx] = (float)inv;
                cPrev = up * inv;
                a.TC[idx] = (float)cPrev;
            }
        }
    }

    // ───────────── full (fine) operator ─────────────

    AirMasks SyncMasks()
    {
        _airMasks.ActiveU = Masks.ActiveU;
        _airMasks.ActiveV = Masks.ActiveV;
        _airMasks.TopActive = Masks.TopActive;
        return _airMasks;
    }

    /// <summary>Physical gradient G phi on every face (0 on inactive faces), in scratch arrays that every call reuses.</summary>
    public (double[] Gu, double[] Gv, double[] Gw) Gradient(double[] phi)
    {
        _ops.Masks = SyncMasks();
        _ops.Gradient(phi, Exec);
        return (_ops.Gu, _ops.Gv, _ops.Gw);
    }

    /// <summary>Volume-integrated divergence of a face field (physical components).</summary>
    public void Divergence(float[] u, float[] v, float[] w, double[] @out, double scaleU = 1, double scaleW = 1)
        => _ops.Divergence(u, v, w, @out, scaleU, scaleW, Exec);

    public void Divergence(double[] u, double[] v, double[] w, double[] @out, double scaleU = 1, double scaleW = 1)
        => _ops.Divergence(u, v, w, @out, scaleU, scaleW, Exec);

    /// <summary>A phi = -D(R G phi).</summary>
    public void ApplyFull(double[] phi, double[] @out)
    {
        var (gu, gv, gw) = Gradient(phi);
        Divergence(gu, gv, gw, @out, Rh, Rv);
        for (int q = 0; q < @out.Length; q++) @out[q] = -@out[q];
    }

    /// <summary>u += scale R G phi on the active faces (w at interior faces and the active top).</summary>
    public void Correct(double[] phi, float[] u, float[] v, float[] w, double scale = 1)
    {
        var (gu, gv, gw) = Gradient(phi);
        double sh = scale * Rh;
        double sv = scale * Rv;
        for (int f = 0; f < u.Length; f++) u[f] = (float)(FsConv.D(u[f]) + sh * gu[f]);
        for (int f = 0; f < v.Length; f++) v[f] = (float)(FsConv.D(v[f]) + sh * gv[f]);
        int plane = G.Plane;
        for (int f = plane; f < w.Length; f++) w[f] = (float)(FsConv.D(w[f]) + sv * gw[f]);
    }

    // ───────────── multigrid on A7 ─────────────

    void Relax(Level L, int sweeps, bool reverse) => _relax.Run(L.Air, sweeps, reverse, Exec);

    /// <summary>r = b - A7 x on the lines of <paramref name="colour"/> only (-1: all lines).</summary>
    static void Residual7(Level L, int colour = -1)
    {
        AirLevel a = L.Air;
        int nx = a.Nx, ny = a.Ny, nz = a.Nz, plane = a.Plane;
        float[] cx = a.Cx, cy = a.Cy, cz = a.Cz, b = a.B, x = a.X, diag = L.Diag, r = L.R;
        int nx1 = nx + 1;
        int nxm = nx - 1;
        int step = colour < 0 ? 1 : 2;
        if (colour >= 0) Array.Clear(r);
        for (int k = 0; k < nz; k++)
        {
            bool hasD = k > 0;
            bool hasU = k < nz - 1;
            for (int j = 0; j < ny; j++)
            {
                bool hasS = j > 0;
                bool hasN = j < ny - 1;
                int row = k * plane + j * nx;
                int fuRow = (k * ny + j) * nx1;
                int fvRow = (k * (ny + 1) + j) * nx;
                for (int i = colour < 0 ? 0 : (j + colour) & 1; i < nx; i += step)
                {
                    int idx = row + i;
                    double s = F32Word.Load(b, idx) - F32Word.Load(diag, idx) * F32Word.Load(x, idx);
                    if (i > 0) s += F32Word.Load(cx, fuRow + i) * F32Word.Load(x, idx - 1);
                    if (i < nxm) s += F32Word.Load(cx, fuRow + i + 1) * F32Word.Load(x, idx + 1);
                    if (hasS) s += F32Word.Load(cy, fvRow + i) * F32Word.Load(x, idx - nx);
                    if (hasN) s += F32Word.Load(cy, fvRow + i + nx) * F32Word.Load(x, idx + nx);
                    if (hasD) s += F32Word.Load(cz, idx) * F32Word.Load(x, idx - plane);
                    if (hasU) s += F32Word.Load(cz, idx + plane) * F32Word.Load(x, idx + plane);
                    r[idx] = (float)s;
                }
            }
        }
    }

    /// <summary>C.b = P^T F.r (full weighting): separable, x-weights into a coarse row buffer, then the two coarse rows.</summary>
    void Restrict(Level F, Level C)
    {
        AirLevel f = F.Air, c = C.Air;
        float[] cb = c.B;
        Array.Clear(cb);
        int nx = f.Nx, ny = f.Ny, nz = f.Nz, plane = f.Plane;
        float[] r = F.R;
        int[] px0 = F.Px0, px1 = F.Px1, py0 = F.Py0, py1 = F.Py1;
        double[] ax0 = F.Ax0, ax1 = F.Ax1, ay0 = F.Ay0, ay1 = F.Ay1;
        int cnx = c.Nx;
        double[] row = _rowBuf;
        for (int k = 0; k < nz; k++)
        {
            int oc = k * c.Plane;
            for (int j = 0; j < ny; j++)
            {
                for (int I = 0; I < cnx; I++) row[I] = 0;
                int fr = k * plane + j * nx;
                for (int i = 0; i < nx; i++)
                {
                    double v = F32Word.Load(r, fr + i);
                    if (v == 0) continue;
                    row[px0[i]] += ax0[i] * v;
                    row[px1[i]] += ax1[i] * v;
                }
                int J0 = oc + py0[j] * cnx;
                int J1 = oc + py1[j] * cnx;
                double b0 = ay0[j];
                double b1 = ay1[j];
                for (int I = 0; I < cnx; I++)
                {
                    double v = row[I];
                    cb[J0 + I] = (float)(FsConv.D(cb[J0 + I]) + b0 * v);
                    cb[J1 + I] = (float)(FsConv.D(cb[J1 + I]) + b1 * v);
                }
            }
        }
    }

    /// <summary>F.x += P C.x (bilinear): separable, the y-interpolated coarse row first, then x per fine point.</summary>
    void ProlongAdd(Level F, Level C)
    {
        AirLevel f = F.Air, c = C.Air;
        int nx = f.Nx, ny = f.Ny, nz = f.Nz, plane = f.Plane;
        float[] x = f.X;
        int[] px0 = F.Px0, px1 = F.Px1, py0 = F.Py0, py1 = F.Py1;
        double[] ax0 = F.Ax0, ax1 = F.Ax1, ay0 = F.Ay0, ay1 = F.Ay1;
        int cnx = c.Nx;
        float[] cx = c.X;
        double[] row = _rowBuf;
        for (int k = 0; k < nz; k++)
        {
            int oc = k * c.Plane;
            for (int j = 0; j < ny; j++)
            {
                int J0 = oc + py0[j] * cnx;
                int J1 = oc + py1[j] * cnx;
                double b0 = ay0[j];
                double b1 = ay1[j];
                for (int I = 0; I < cnx; I++) row[I] = b0 * F32Word.Load(cx, J0 + I) + b1 * F32Word.Load(cx, J1 + I);
                int fr = k * plane + j * nx;
                for (int i = 0; i < nx; i++) x[fr + i] = (float)(F32Word.Load(x, fr + i) + (ax0[i] * row[px0[i]] + ax1[i] * row[px1[i]]));
            }
        }
    }

    void Vcycle(int l, int nu1, int nu2, bool symmetric)
    {
        Level L = _levels[l];
        if (l == _levels.Count - 1)
        {
            if (Singular) RemoveMean(L.Air.B);
            Relax(L, CoarseSweeps, false);
            Relax(L, CoarseSweeps, true);
            return;
        }
        Relax(L, nu1, false);
        // The last pre-smoothing pass relaxed colour 1, so only colour-0 lines carry a residual.
        Residual7(L, nu1 > 0 ? 0 : -1);
        Level C = _levels[l + 1];
        Restrict(L, C);
        Array.Clear(C.Air.X);
        Vcycle(l + 1, nu1, nu2, symmetric);
        ProlongAdd(L, C);
        // The same colour order after the correction converges about 3x faster than the reversed one; PCG needs the symmetric form.
        Relax(L, nu2, symmetric);
    }

    static void Store(double[] src, float[] dst)
    {
        for (int q = 0; q < src.Length; q++) dst[q] = (float)src[q];
    }

    static void Widen(float[] src, double[] dst)
    {
        for (int q = 0; q < src.Length; q++) dst[q] = F32Word.Load(src, q);
    }

    /// <summary>Preconditioner: z = approximately A7^-1 r by one V(2,2) from zero (symmetric colour order for PCG).</summary>
    public void Precondition(double[] r, double[] z, bool symmetric = false)
    {
        AirLevel L0 = _levels[0].Air;
        Store(r, L0.B);
        if (Singular) RemoveMean(L0.B);
        Array.Clear(L0.X);
        Vcycle(0, 2, 2, symmetric);
        Widen(L0.X, z);
    }

    /// <summary>Fine-level smoothing only: <paramref name="sweeps"/> zebra z-line sweeps from zero.</summary>
    public void SmoothOnly(double[] r, double[] z, int sweeps)
    {
        Level L0 = _levels[0];
        Store(r, L0.Air.B);
        if (Singular) RemoveMean(L0.Air.B);
        Array.Clear(L0.Air.X);
        Relax(L0, sweeps, false);
        Widen(L0.Air.X, z);
    }

    /// <summary>
    /// Solve A phi = rhs (phi holds the warm start): defect correction for MinIter to MaxIter cycles, then V-cycle-preconditioned CG when
    /// the measured reduction per cycle is worse than mgSlowRate and AllowPcg.
    /// </summary>
    public SolveResult Solve(double[] phi, double[] rhs, SolveOptions opts)
    {
        int n = G.N;
        if (Singular) RemoveMean(rhs);
        double nb = Norm2(rhs);
        if (!(nb > 0))
        {
            Array.Clear(phi);
            return new SolveResult { Iterations = 0, RelResidual = 0, Rate = 0, Method = SolveMethod.None };
        }
        double[] r = _pr;
        double[] z = _pz;
        int minIter = opts.MinIter ?? 1;
        int it = 0;
        double prev = double.NaN;
        double rel = double.NaN;
        double rate = 0;
        double first = double.NaN;
        for (; ; )
        {
            ApplyFull(phi, r);
            for (int q = 0; q < n; q++) r[q] = rhs[q] - r[q];
            if (Singular) RemoveMean(r);
            rel = Norm2(r) / nb;
            if (it == 0) first = rel;
            if (it > 0) rate = FsMath.Pow(rel / first, 1.0 / it);
            if ((rel <= opts.Tol && it >= minIter) || it >= opts.MaxIter) break;
            if (opts.AllowPcg == true && it >= 2 && rel / prev > AtmosParams.MgSlowRate)
            {
                return Pcg(phi, rhs, nb, opts.Tol, opts.MaxIter - it, it, first);
            }
            prev = rel;
            Precondition(r, z);
            for (int q = 0; q < n; q++) phi[q] = phi[q] + z[q];
            it++;
            if (it >= opts.MaxIter && opts.CheckLast != true)
            {
                rel = double.NaN;
                break;
            }
        }
        if (Singular) RemoveMean(phi);
        return new SolveResult { Iterations = it, RelResidual = rel, Rate = rate, Method = SolveMethod.Dc };
    }

    internal SolveResult Pcg(double[] phi, double[] rhs, double nb, double tol, int maxIter, int it0, double first)
    {
        int n = G.N;
        double[] r = _pr, z = _pz, p = _pp, Ap = _pAp;
        ApplyFull(phi, r);
        for (int q = 0; q < n; q++) r[q] = rhs[q] - r[q];
        if (Singular) RemoveMean(r);
        Precondition(r, z, true);
        Array.Copy(z, p, z.Length);
        double rz = Dot(r, z);
        double rel = Norm2(r) / nb;
        int it = 0;
        while (it < maxIter && rel > tol)
        {
            ApplyFull(p, Ap);
            double pAp = Dot(p, Ap);
            if (!(pAp > 0)) break;
            double alpha = rz / pAp;
            for (int q = 0; q < n; q++)
            {
                phi[q] = phi[q] + alpha * p[q];
                r[q] = r[q] - alpha * Ap[q];
            }
            if (Singular) RemoveMean(r);
            rel = Norm2(r) / nb;
            it++;
            if (rel <= tol) break;
            Precondition(r, z, true);
            double rz2 = Dot(r, z);
            double beta = rz2 / rz;
            rz = rz2;
            for (int q = 0; q < n; q++) p[q] = z[q] + beta * p[q];
        }
        if (Singular) RemoveMean(phi);
        int total = it0 + it;
        return new SolveResult { Iterations = total, RelResidual = rel, Rate = total > 0 ? FsMath.Pow(rel / first, 1.0 / total) : 0, Method = SolveMethod.Pcg };
    }

    /// <summary>Number of multigrid levels.</summary>
    public int LevelCount => _levels.Count;

    /// <summary>The levels, for the tests that compare the hierarchy with the TypeScript's.</summary>
    internal IReadOnlyList<Level> Levels => _levels;

    static double Norm2(double[] a)
    {
        double s = 0;
        for (int q = 0; q < a.Length; q++) s += a[q] * a[q];
        return Math.Sqrt(s);
    }

    static double Dot(double[] a, double[] b)
    {
        double s = 0;
        for (int q = 0; q < a.Length; q++) s += a[q] * b[q];
        return s;
    }

    static void RemoveMean(double[] a)
    {
        double s = 0;
        for (int q = 0; q < a.Length; q++) s += a[q];
        double m = s / a.Length;
        for (int q = 0; q < a.Length; q++) a[q] = a[q] - m;
    }

    static void RemoveMean(float[] a)
    {
        double s = 0;
        for (int q = 0; q < a.Length; q++) s += FsConv.D(a[q]);
        double m = s / a.Length;
        for (int q = 0; q < a.Length; q++) a[q] = (float)(FsConv.D(a[q]) - m);
    }
}
