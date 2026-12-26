// src/atmosphere/massConsistent.ts: the mass-consistent background wind over the terrain.
namespace Fs.Solver.Atmosphere;

public sealed class ResolvedWindEdit
{
    public required double X { get; set; }
    public required double Y { get; set; }
    public required double Radius { get; set; }
    public required double Speed { get; set; }
    public required double Dir { get; set; }
    public required double StartMs { get; set; }
}

public sealed class BgWind
{
    public required double Time { get; set; }
    public required BackgroundProfile Profile { get; set; }
    public required float[] U { get; set; }
    public required float[] V { get; set; }
    public required float[] W { get; set; }
    public required float[] Uc { get; set; }
    public required float[] Vc { get; set; }
    public required float[] Wc { get; set; }
    public required double[] Phi { get; set; }
    public required double AlphaV { get; set; }
    public required SolveResult Result { get; set; }
}

public static class MassConsistent
{
    public static ResolvedWindEdit[] ResolveWindEdits(WindEdit[] edits, double scenarioStartMs)
    {
        var @out = new ResolvedWindEdit[edits.Length];
        for (int i = 0; i < edits.Length; i++)
        {
            WindEdit e = edits[i];
            @out[i] = new ResolvedWindEdit { X = e.X, Y = e.Y, Radius = e.Radius, Speed = e.Speed, Dir = e.Dir, StartMs = scenarioStartMs + e.Time * 1000 };
        }
        return @out;
    }

    /// <summary>Physical w at the ground face = u z_x + v z_y (no penetration).</summary>
    public static void SetGroundW(AtmosGrid g, float[] u, float[] v, float[] w)
    {
        int nx = g.Nx, ny = g.Ny;
        int nx1 = nx + 1;
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                int c = j * nx + i;
                double uc = 0.5 * (FsConv.D(u[j * nx1 + i]) + FsConv.D(u[j * nx1 + i + 1]));
                double vc = 0.5 * (FsConv.D(v[j * nx + i]) + FsConv.D(v[(j + 1) * nx + i]));
                w[c] = (float)(uc * g.Zsx[c] + vc * g.Zsy[c]);
            }
        }
    }

    /// <summary>Face to cell-centre averages.</summary>
    public static void FacesToCentres(AtmosGrid g, float[] u, float[] v, float[] w, float[] uc, float[] vc, float[] wc)
    {
        int nx = g.Nx, ny = g.Ny, nz = g.Nz, plane = g.Plane;
        int nx1 = nx + 1;
        for (int k = 0; k < nz; k++)
        {
            for (int j = 0; j < ny; j++)
            {
                int fu = (k * ny + j) * nx1;
                int fv = (k * (ny + 1) + j) * nx;
                int o = k * plane + j * nx;
                for (int i = 0; i < nx; i++)
                {
                    uc[o + i] = (float)(0.5 * (FsConv.D(u[fu + i]) + FsConv.D(u[fu + i + 1])));
                    vc[o + i] = (float)(0.5 * (FsConv.D(v[fv + i]) + FsConv.D(v[fv + i + nx])));
                    wc[o + i] = (float)(0.5 * (FsConv.D(w[o + i]) + FsConv.D(w[o + plane + i])));
                }
            }
        }
    }
}

public sealed class MassConsistentSolver
{
    public AtmosGrid G { get; }
    public EllipticSolver Solver { get; }
    // Face heights (AGL, ASL), static.
    readonly float[] _uAgl, _uAsl, _vAgl, _vAsl;
    readonly double[] _rhs;

    public MassConsistentSolver(AtmosGrid g)
    {
        G = g;
        Solver = new EllipticSolver(g, 0.5, 0.5, EllipticSolver.AllLateralActive(g, true));
        int nx = g.Nx, ny = g.Ny, nz = g.Nz;
        int nx1 = nx + 1;
        _uAgl = new float[g.NU];
        _uAsl = new float[g.NU];
        _vAgl = new float[g.NV];
        _vAsl = new float[g.NV];
        for (int k = 0; k < nz; k++)
        {
            double zc = g.ZetaC[k];
            for (int j = 0; j < ny; j++)
            {
                for (int iu = 0; iu <= nx; iu++)
                {
                    int f = (k * ny + j) * nx1 + iu;
                    double a = g.Zs[j * nx + Math.Max(0, iu - 1)];
                    double b = g.Zs[j * nx + Math.Min(nx - 1, iu)];
                    double agl = zc * g.Ju[j * nx1 + iu];
                    _uAgl[f] = (float)agl;
                    _uAsl[f] = (float)(0.5 * (a + b) + agl);
                }
            }
            for (int jv = 0; jv <= ny; jv++)
            {
                for (int i = 0; i < nx; i++)
                {
                    int f = (k * (ny + 1) + jv) * nx + i;
                    double a = g.Zs[Math.Max(0, jv - 1) * nx + i];
                    double b = g.Zs[Math.Min(ny - 1, jv) * nx + i];
                    double agl = zc * g.Jv[jv * nx + i];
                    _vAgl[f] = (float)agl;
                    _vAsl[f] = (float)(0.5 * (a + b) + agl);
                }
            }
        }
        _rhs = new double[g.N];
    }

    /// <summary>First guess on the faces, with the wind edits active at the stamp time.</summary>
    public void FirstGuess(BackgroundProfile p, IReadOnlyList<ResolvedWindEdit> edits, float[] u, float[] v, float[] w)
    {
        AtmosGrid g = G;
        int nx = g.Nx, ny = g.Ny, nz = g.Nz;
        double dx = g.Dx;
        int nx1 = nx + 1;
        var o1 = new double[2];
        var o2 = new double[2];
        var active = new List<ResolvedWindEdit>();
        foreach (ResolvedWindEdit e in edits)
            if (p.Time >= e.StartMs && e.Radius > 0) active.Add(e);
        double s10 = FsMath.Hypot(p.U10, p.V10);
        double Blend(double agl, double asl, int comp, double x, double y)
        {
            Profile.ProfileWind(p, agl, o1);
            double val = o1[comp];
            if (agl > AtmosParams.FirstGuessLow)
            {
                Profile.ProfileWind(p, Math.Max(10, asl - p.Zgp), o2);
                double t = Math.Min(1, (agl - AtmosParams.FirstGuessLow) / (AtmosParams.FirstGuessHigh - AtmosParams.FirstGuessLow));
                val = val * (1 - t) + o2[comp] * t;
            }
            foreach (ResolvedWindEdit e in active)
            {
                double d = FsMath.Hypot(x - e.X, y - e.Y);
                double q = d / e.Radius;
                double wgt = FsMath.Exp(-(q * q)) * (1 - Units.Smoothstep(0, AtmosParams.WindEditFadeTop, agl));
                if (wgt < 1e-6) continue;
                var (eu, ev) = Units.WindToUV(e.Speed, e.Dir);
                // The edit is a 10 m open-equivalent reading: scale it with the profile shape.
                Profile.ProfileWind(p, agl, o2);
                double shape = s10 > AtmosParams.KappaMinSpeed ? FsMath.Hypot(o2[0], o2[1]) / s10 : 1;
                val = (1 - wgt) * val + wgt * (comp == 0 ? eu : ev) * shape;
            }
            return val;
        }
        for (int k = 0; k < nz; k++)
        {
            for (int j = 0; j < ny; j++)
            {
                double y = g.Grid.Y0 + j * dx;
                for (int iu = 0; iu <= nx; iu++)
                {
                    int f = (k * ny + j) * nx1 + iu;
                    u[f] = (float)Blend(FsConv.D(_uAgl[f]), FsConv.D(_uAsl[f]), 0, g.Grid.X0 + (iu - 0.5) * dx, y);
                }
            }
            for (int jv = 0; jv <= ny; jv++)
            {
                double y = g.Grid.Y0 + (jv - 0.5) * dx;
                for (int i = 0; i < nx; i++)
                {
                    int f = (k * (ny + 1) + jv) * nx + i;
                    v[f] = (float)Blend(FsConv.D(_vAgl[f]), FsConv.D(_vAsl[f]), 1, g.Grid.X0 + i * dx, y);
                }
            }
        }
        Array.Clear(w);
    }

    /// <summary>Solve one stamp. <paramref name="warm"/> is the potential of the previous stamp (deterministic warm start).</summary>
    public BgWind Solve(BackgroundProfile p, IReadOnlyList<ResolvedWindEdit> edits, double[]? warm)
    {
        AtmosGrid g = G;
        var u = new float[g.NU];
        var v = new float[g.NV];
        var w = new float[g.NW];
        FirstGuess(p, edits, u, v, w);
        double ratio = Configure(p);
        Solver.Divergence(u, v, w, _rhs);
        double[] phi = warm != null ? (double[])warm.Clone() : new double[g.N];
        SolveResult result = Solver.Solve(phi, _rhs, new SolveOptions { Tol = AtmosParams.McTol, MaxIter = AtmosParams.McMaxIter, AllowPcg = true });
        return Finish(p, u, v, w, phi, ratio, result);
    }

    /// <summary>Rebuild a stamp's background from its stored potential (checkpoint restore): bit-identical to the original solve.</summary>
    public BgWind FromPotential(BackgroundProfile p, IReadOnlyList<ResolvedWindEdit> edits, double[] phi)
    {
        AtmosGrid g = G;
        var u = new float[g.NU];
        var v = new float[g.NV];
        var w = new float[g.NW];
        FirstGuess(p, edits, u, v, w);
        double ratio = Configure(p);
        return Finish(p, u, v, w, (double[])phi.Clone(), ratio, new SolveResult { Iterations = 0, RelResidual = double.NaN, Rate = 0, Method = SolveMethod.None });
    }

    /// <summary>Stability weighting of the two directions; returns alpha_v / alpha_h.</summary>
    internal double Configure(BackgroundProfile p)
    {
        const double aH = AtmosParams.AlphaH;
        double ratio = Profile.AlphaVRatio(p);
        double aV = aH * ratio;
        double Rh = 1 / (2 * aH * aH);
        double Rv = 1 / (2 * aV * aV);
        if (Solver.Rh != Rh || Solver.Rv != Rv) Solver.Reconfigure(Rh, Rv, Solver.Masks);
        return ratio;
    }

    internal BgWind Finish(BackgroundProfile p, float[] u, float[] v, float[] w, double[] phi, double ratio, SolveResult result)
    {
        AtmosGrid g = G;
        Solver.Correct(phi, u, v, w);
        MassConsistent.SetGroundW(g, u, v, w);
        var uc = new float[g.N];
        var vc = new float[g.N];
        var wc = new float[g.N];
        MassConsistent.FacesToCentres(g, u, v, w, uc, vc, wc);
        return new BgWind { Time = p.Time, Profile = p, U = u, V = v, W = w, Uc = uc, Vc = vc, Wc = wc, Phi = phi, AlphaV = ratio, Result = result };
    }
}
