using System.Numerics;
using static Fs.Reference.Air.Physics;
using V = System.Numerics.Vector<double>;

namespace Fs.Reference.Air;

public sealed record AirOptions
{
    /// <summary>
    /// Off-centring of the implicit vertical solve is the smaller of <see cref="OffCentring"/> (constant in KSD07 and WRF, which is first order in time) and this
    /// rate (1/s) times the small step, so that it vanishes with the step and the core stays second order.
    /// </summary>
    public double FilterRate { get; init; } = 0.01;

    /// <summary>Largest off-centring of the implicit vertical solve.</summary>
    public double OffCentring { get; init; } = 0.1;

    /// <summary>
    /// Forward weighting of the pressure in the horizontal small step, which damps sound (KSD07; WRF). Here it works on the change of pressure less its mean over the
    /// neighbours: full strength for waves of two cells, almost nothing for long ones (the idea of the fourth order divergence damping of Zängl et al. 2015).
    /// </summary>
    public double DivergenceDamping { get; init; } = 0.1;

    /// <summary>Largest sound Courant number of a small step, sqrt(2) included in 3-D.</summary>
    public double SoundCourant { get; init; } = 0.7;

    /// <summary>Damping layer of w below the top: its lower edge (m) and the rate at the top (1/s). Off when the rate is 0.</summary>
    public double DampingFrom { get; init; } = double.PositiveInfinity;
    public double DampingRate { get; init; }

    /// <summary>Strength of the upwind part of the heat flux, across and up; 1 = the scheme. For the search of errors only.</summary>
    public double UpwindAcross { get; init; } = 1;
    public double UpwindUp { get; init; } = 1;

    /// <summary>
    /// Kinds of slope force, for the search of errors only. 0: cubic in the columns, one-sided at the ground. 1: the mirror image of the slope flux (what the pressure takes from one it gives
    /// to the other), with the weight of the lowest cell as the pressure change at the ground. 2: 1 and the inertia of the air that must follow the ground. 3: 1 with the pressure
    /// change at the ground drawn on from above (the first version). 4: 0, but at the lowest centre the mean of the face above and the weight. 5: 0, with the weight of the cell itself at the lowest centre.
    /// 6: balanced, see BalancedForce, nothing at the ground face; 7: 6, with the value of the face above at the ground.
    /// </summary>
    public int SlopeForce { get; init; }

    /// <summary>Weight of the air between centres: true = from four cells, false = from two. For the search of errors only.</summary>
    public bool WeightFromFour { get; init; } = true;

    /// <summary>Constant viscosity and heat diffusivity (m²/s), for published tests.</summary>
    public double ConstantViscosity { get; init; }

    /// <summary>Smagorinsky-Lilly closure: filter length (m), 0 = off. It belongs to the case, not to the grid (DESIGN.md 2.6).</summary>
    public double FilterLength { get; init; }
    public double SmagorinskyConstant { get; init; } = 0.18;
    public double TurbulentPrandtl { get; init; } = 1.0 / 3;
    public double Roughness { get; init; } = 0.1;

    /// <summary>Drag of the ground: neutral logarithmic law with the roughness.</summary>
    public bool GroundDrag { get; init; }

    public int MaxThreads { get; init; } = Environment.ProcessorCount;
}

/// <summary>
/// Dry compressible air, DESIGN.md section 2. Prognostic fields are J·density times 1, u, v, w and theta; mass and heat are stored as
/// departures from the resting sounding at each cell's true height. This file: fields, set-up, halos, the step. Slow terms are in
/// AirSolver.Slow.cs, sound and gravity waves in AirSolver.Fast.cs, turbulence in AirSolver.Turbulence.cs. Sides are periodic, or open (AirSolver.Edge.cs).
/// </summary>
public sealed partial class AirSolver
{
    const int Hl = AirGrid.Halo;

    public readonly AirGrid G;
    public readonly AirOptions Options;
    public readonly Sounding Base;
    public double Time { get; private set; }
    public long Steps { get; private set; }

    // prognostic: J·rho·u, J·rho·v, J·rho·w, J·rho', J·(rho·theta)'
    readonly double[] mu, mv, mw, md, mt;
    // the same at the start of the step
    readonly double[] mu0, mv0, mw0, md0, mt0;
    // resting state: J·rho, J·rho·theta, p
    readonly double[] db, tb, pb;
    // diagnostic: p', dp/d(J·rho·theta), theta, velocities, vertical mass flux through coordinate surfaces
    readonly double[] pp, cc, th, u, v, w, om;
    // slow tendencies, and the turbulent part held over the step
    readonly double[] ru, rv, rw, rd, rt;
    readonly double[]? fu, fv, fw, ft;
    // small-step departures and the tridiagonal factors
    readonly double[] u2, v2, w2, d2, t2, p2, q2, e2, ta, ti, tg;

    /// <summary>Heating J·rho·q/(cp·pi) in the units of the heat equation, set by the caller; null = none.</summary>
    public double[]? HeatSource;

    readonly ParallelOptions par;
    readonly bool twoD;

    /// <summary>Distance to the row south of a cell: 0 when there is only one row, which is then its own neighbour.</summary>
    readonly int south;

    public AirSolver(AirGrid grid, Sounding sounding, AirOptions? options = null)
    {
        G = grid; Base = sounding; Options = options ?? new AirOptions();
        par = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Options.MaxThreads) };
        twoD = grid.Ny == 1; south = twoD ? 0 : grid.SlabStride;
        double[] New() => new double[grid.Size];
        mu = New(); mv = New(); mw = New(); md = New(); mt = New();
        mu0 = New(); mv0 = New(); mw0 = New(); md0 = New(); mt0 = New();
        db = New(); tb = New(); pb = New();
        pp = New(); cc = New(); th = New(); u = New(); v = New(); w = New(); om = New();
        ru = New(); rv = New(); rw = New(); rd = New(); rt = New();
        u2 = New(); v2 = New(); w2 = New(); d2 = New(); t2 = New(); p2 = New(); q2 = New(); e2 = New(); ta = New(); ti = New(); tg = New();
        if (Options.ConstantViscosity > 0 || Options.FilterLength > 0) { fu = New(); fv = New(); fw = New(); ft = New(); }
        Array.Fill(db, 1); Array.Fill(tb, 300); Array.Fill(pb, P0);
        for (int j = -Hl; j < grid.Ny + Hl; j++)
            for (int k = 0; k < grid.Nz; k++)
                for (int i = -Hl; i < grid.Nx + Hl; i++)
                {
                    double z = grid.CentreHeight(i, j, k), jac = grid.J(i, j, k), rho = sounding.Density(z);
                    int o = grid.At(i, j, k);
                    db[o] = jac * rho; tb[o] = jac * rho * sounding.Theta(z); pb[o] = sounding.Pressure(z);
                }
    }

    public delegate (double Theta, double Pressure) Air(double x, double y, double z);
    public delegate (double U, double V) Wind(double x, double y, double z);

    /// <summary>Set the state from potential temperature, pressure and horizontal wind at true positions. x = 0 is the west edge, y = 0 the south edge. 
    /// The wind follows the levels, or is <paramref name="level"/> (w = 0) when the ground is flat.</summary>
    public void Set(Air? air, Wind? wind, bool level = false)
    {
        var g = G;
        Time = 0; Steps = 0;
        Array.Clear(mw); Array.Clear(md); Array.Clear(mt); Array.Clear(mu); Array.Clear(mv);
        for (int j = 0; j < g.Ny; j++)
            for (int k = 0; k < g.Nz; k++)
                for (int i = 0; i < g.Nx; i++)
                {
                    int o = g.At(i, j, k);
                    double z = g.CentreHeight(i, j, k), jac = g.J(i, j, k);
                    if (air != null)
                    {
                        var (t, p) = air((i + 0.5) * g.Dx, (j + 0.5) * g.Dy, z);
                        double rho = p / (Rd * t * Math.Pow(p / P0, Rd / Cp));
                        md[o] = jac * rho - db[o]; mt[o] = jac * rho * t - tb[o];
                        if (t == Base.Theta(z) && p == Base.Pressure(z)) { md[o] = 0; mt[o] = 0; }
                    }
                }
        Halo(md); Halo(mt);
        if (wind != null)
            for (int j = 0; j < g.Ny; j++)
                for (int k = 0; k < g.Nz; k++)
                    for (int i = 0; i < g.Nx; i++)
                    {
                        int o = g.At(i, j, k), ox = o - 1, oy = o - south;
                        double zu = 0.5 * (g.CentreHeight(i, j, k) + g.CentreHeight(i - 1, j, k)), zv = 0.5 * (g.CentreHeight(i, j, k) + g.CentreHeight(i, j - 1, k));
                        mu[o] = 0.5 * (db[o] + md[o] + db[ox] + md[ox]) * wind(i * g.Dx, (j + 0.5) * g.Dy, zu).U;
                        mv[o] = 0.5 * (db[o] + md[o] + db[oy] + md[oy]) * wind((i + 0.5) * g.Dx, j * g.Dy, zv).V;
                    }
        Halo(mu); Halo(mv);
        for (int j = 0; j < g.Ny && !level; j++)
            for (int k = 1; k < g.Nz; k++)
                for (int i = 0; i < g.Nx; i++)
                    mw[g.At(i, j, k)] = (1 + g.H[g.Map(i, j)] * g.DBW[k]) * MetricFlux(mu, mv, i, j, k);
        Halo(mw);
        Diagnose();
    }

    /// <summary>Set the state from the resting sounding of other air (not the one that is subtracted).</summary>
    public void SetResting(Sounding actual) => Set((x, y, z) => (actual.Theta(z), actual.Pressure(z)), null);

    // ---- reading the state ----
    public double U(int i, int j, int k) => u[G.At(i, j, k)];
    public double Vy(int i, int j, int k) => v[G.At(i, j, k)];
    public double W(int i, int j, int k) => w[G.At(i, j, k)];
    public double ThetaPrime(int i, int j, int k) => th[G.At(i, j, k)] - Base.Theta(G.CentreHeight(i, j, k));
    public double Theta(int i, int j, int k) => th[G.At(i, j, k)];
    public double PressurePrime(int i, int j, int k) => pp[G.At(i, j, k)];
    public double MassFluxU(int i, int j, int k) => mu[G.At(i, j, k)];

    /// <summary>Total mass divided by the cell area: departure and resting part, each summed row by row and then in order, so that the number does not depend on threads.</summary>
    public (double Departure, double Resting) Mass() => (Sum(md), Sum(db));

    double Sum(double[] a)
    {
        double s = 0;
        for (int j = 0; j < G.Ny; j++)
            for (int k = 0; k < G.Nz; k++)
            {
                double r = 0; int o = G.At(0, j, k);
                for (int i = 0; i < G.Nx; i++) r += a[o + i];
                s += r * G.DZ[k];
            }
        return s;
    }

    /// <summary>Copy of the five stored fields without halos, for comparison of runs.</summary>
    public double[][] Snapshot()
    {
        double[] Copy(double[] a)
        {
            var r = new double[G.Nx * G.Ny * G.Nz];
            int n = 0;
            for (int j = 0; j < G.Ny; j++) for (int k = 0; k < G.Nz; k++) { Array.Copy(a, G.At(0, j, k), r, n, G.Nx); n += G.Nx; }
            return r;
        }
        return [Copy(mu), Copy(mv), Copy(mw), Copy(md), Copy(mt)];
    }

    /// <summary>Largest |u|, |v|, |w| (m/s).</summary>
    public (double U, double V, double W) MaxSpeed()
    {
        double a = 0, b = 0, c = 0;
        for (int j = 0; j < G.Ny; j++)
            for (int k = 0; k < G.Nz; k++)
            {
                int o = G.At(0, j, k);
                for (int i = 0; i < G.Nx; i++)
                {
                    a = Math.Max(a, Math.Abs(u[o + i])); b = Math.Max(b, Math.Abs(v[o + i])); c = Math.Max(c, Math.Abs(w[o + i]));
                }
            }
        return (a, b, c);
    }

    /// <summary>Everything that the rest of the run depends on, but not the sides, which the caller sets again.</summary>
    public void Save(BinaryWriter to)
    {
        to.Write(G.Nx); to.Write(G.Ny); to.Write(G.Nz); to.Write(Time); to.Write(Steps);
        foreach (var a in new[] { mu, mv, mw, md, mt }) Binary.Write(to, a);
    }

    public void Load(BinaryReader from)
    {
        if (from.ReadInt32() != G.Nx || from.ReadInt32() != G.Ny || from.ReadInt32() != G.Nz) throw new InvalidDataException("the restart file has another air grid");
        Time = from.ReadDouble(); Steps = from.ReadInt64();
        foreach (var a in new[] { mu, mv, mw, md, mt }) Binary.Read(from, a);
        Diagnose();
    }

    /// <summary>Take the state of another box of the same grid.</summary>
    public void CopyFrom(AirSolver other)
    {
        double[][] to = [mu, mv, mw, md, mt], from = [other.mu, other.mv, other.mw, other.md, other.mt];
        for (int n = 0; n < 5; n++) Array.Copy(from[n], to[n], G.Size);
        Time = other.Time; Steps = other.Steps;
        if (other.Open) SetSides(other.edgeA!, other.edgeB!);
        Diagnose();
    }

    // ---- halos and threads ----

    /// <summary>Rows j0 to j1 are given to one thread; what is written depends only on the row.</summary>
    void Rows(Action<int, int> body)
    {
        int n = G.Ny, parts = Math.Min(n, 4 * par.MaxDegreeOfParallelism);
        if (par.MaxDegreeOfParallelism == 1 || n == 1) { body(0, n); return; }
        Parallel.For(0, parts, par, p => body((int)((long)n * p / parts), (int)((long)n * (p + 1) / parts)));
    }

    /// <summary>Fill the halo from the other side (periodic), or with the outermost cell when the sides are open. A run with one row never reads the halo rows south and north of it.</summary>
    void Halo(double[] a)
    {
        int nx = G.Nx, ny = G.Ny, rs = G.RowStride, ss = G.SlabStride, nk = G.Nz + 1;
        Rows((j0, j1) =>
        {
            for (int j = j0; j < j1; j++)
            {
                int s = (j + Hl) * ss + Hl;
                for (int k = 0; k < nk; k++, s += rs)
                    for (int m = 1; m <= Hl; m++)
                    {
                        a[s - m] = a[s + (Open ? 0 : Mod(-m, nx))];
                        a[s + nx + m - 1] = a[s + (Open ? nx - 1 : Mod(m - 1, nx))];
                    }
            }
        });
        if (twoD) return;
        for (int m = 1; m <= Hl; m++)
        {
            Array.Copy(a, ((Open ? 0 : Mod(-m, ny)) + Hl) * ss, a, (Hl - m) * ss, ss);
            Array.Copy(a, ((Open ? ny - 1 : Mod(m - 1, ny)) + Hl) * ss, a, (Hl + ny + m - 1) * ss, ss);
        }
    }

    static int Mod(int a, int n) => ((a % n) + n) % n;

    static V L(double[] a, int o) => new(a, o);

    // ---- the step ----

    /// <summary>Number of small steps for a step dt: a multiple of 6, so that all three stages use the same small step.</summary>
    public int SmallSteps(double dt)
    {
        double sound = Math.Sqrt(Gamma * Rd * 320), limit = Options.SoundCourant / (sound * (twoD ? 1 / G.Dx : Math.Sqrt(1 / (G.Dx * G.Dx) + 1 / (G.Dy * G.Dy))));
        return 6 * (int)Math.Ceiling(dt / (6 * limit) - 1e-12);
    }

    /// <summary>One step with a given number of small steps (0 = from the sound limit).</summary>
    public void Step(double dt, int small = 0)
    {
        int n = small > 0 ? small : SmallSteps(dt);
        if (n % 6 != 0) throw new ArgumentException("the number of small steps must be a multiple of 6");
        Array.Copy(mu, mu0, mu.Length); Array.Copy(mv, mv0, mu.Length); Array.Copy(mw, mw0, mu.Length); Array.Copy(md, md0, mu.Length); Array.Copy(mt, mt0, mu.Length);
        if (fu != null) Turbulence();
        double tau = dt / n; stepStart = Time;
        Stage(tau, n / 3, 0);
        Stage(tau, n / 2, dt / 3);
        Stage(tau, n, dt / 2);
        Time += dt; Steps++;
    }

    /// <param name="at">time since the start of the step of the state that gives the slow terms</param>
    void Stage(double tau, int n, double at)
    {
        Factor(tau);
        Slow();
        Pull(stepStart + at);
        Fast(tau, n);
        Diagnose();
    }
}
