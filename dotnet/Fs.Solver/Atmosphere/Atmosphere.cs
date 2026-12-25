// src/atmosphere/atmosphere.ts: the prognostic 3-D atmosphere (standard and high tiers).
// Advection runs in Fs.Kernel.Air; every float32 read is widened before any arithmetic, as JavaScript does.
using System.Runtime.CompilerServices;
using Fs.Kernel.Air;
using Fs.Solver.Terrain;

namespace Fs.Solver.Atmosphere;

using Terrain = Fs.Solver.Core.Terrain;

/// <summary><c>Atmosphere.state</c>.</summary>
public sealed class AtmosphereState
{
    public required float[] U { get; init; }
    public required float[] V { get; init; }
    public required float[] W { get; init; }
    public required float[] Theta { get; init; }
    public required float[] Smoke { get; init; }
    public required float[] Uc { get; init; }
    public required float[] Vc { get; init; }
    public required float[] Wc { get; init; }
}

/// <summary>What <c>checkpoint()</c> returns.</summary>
public sealed class AtmosCheckpoint
{
    public string Kind { get; init; } = "atmosphere";
    public required BaseCheckpoint Base { get; init; }
    public required float[] U { get; init; }
    public required float[] V { get; init; }
    public required float[] W { get; init; }
    public required float[] Th { get; init; }
    public required float[] Sm { get; init; }
    public required double[] Phi { get; init; }
    public required bool Initialised { get; init; }
    public required double SpinTime { get; init; }
    public required double MaxU { get; init; }
    public required double MaxW { get; init; }
    public required bool SmokeActive { get; init; }
    public required double[] QfS { get; init; }
    public required double[] QfC { get; init; }
    public required double[] HC { get; init; }
    public required int[] FireCols { get; init; }
}

public sealed partial class Atmosphere : AtmosBase
{
    private sealed class StampDyn
    {
        public required float[] Gth;
        public required float[] Dth;
        public required float[] Hc;
    }

    /// <summary>How the advection kernel runs. Every setting gives the same bits.</summary>
    public AirExec Exec = AirExec.Vec;

    // state
    private float[] u, v, w, th, sm;
    private readonly double[] phi, dphi, invVol;
    // scratch
    private float[] u2, v2, w2, th2, sm2;
    private readonly float[] uc, vc, wc, Ui, Vi, Wi, kmh, kmv, khh, khv;
    private readonly double[] rhs, cpScratch, kwScratch;
    private readonly ColumnMap mapU, mapV, mapC;
    private readonly AirAdvect advection;
    // blended background and per-cell environment
    private readonly float[] bgU, bgV, bgW, gth, dth, hc;
    private readonly ConditionalWeakTable<Stamp, StampDyn> dyn = new();
    private (double A, double B, double Wgt)? blendKey;
    private Stamp? maskKey;
    // static geometry
    private readonly float[] fS, fF;
    private readonly int nSurfLevels;
    private readonly float[] zAslC, zAglU, zAslU, zAglV, zAslV, zAglW, zAslW, dvU, dvV, dvC;
    /// <summary>Indices (per plane) of the Davies-zone points of the u, v and centre grids.</summary>
    private readonly int[] dzU, dzV, dzC;
    private readonly float[] spongeW, spongeC, slopeLim;
    private readonly ushort[] bin;
    private readonly double[] binSum, binCnt;
    private readonly double dzMin;
    private readonly float[] piFire;
    /// <summary>8-point stencil of every fire cell's z_cell + 2 m point (airAt).</summary>
    private readonly int[] st2O;
    private readonly float[] st2W;
    /// <summary>Highest flat centre index (exclusive) the 2 m stencil reads.</summary>
    private readonly int st2Top;
    /// <summary>Scratch: anomaly θ′ − θ′_cp on the lowest levels.</summary>
    private readonly float[] thA;
    // night-dependent
    private readonly float[] nuU, nuV, nuW;
    /// <summary>Background-compensation weight of drag and diffusion per face (1 = u_bg is an equilibrium).</summary>
    private readonly float[] cmpU, cmpV, cmpW, cbU, cbV, cbW, cpT;
    // fire heat (per column, consumed by the next step)
    private readonly double[] qfS, qfC, hC;
    private readonly int[] fireCols;
    private int fireColCount;
    private readonly bool[] fireColMark;
    // projection
    private readonly EllipticSolver proj;
    private BoundaryMasks masks;
    // bookkeeping
    private bool initialised;
    private double spinTime;
    private double maxU;
    private double maxW;
    private bool smokeActive;
    private readonly double[] tmp2b = new double[2];
    private readonly double[] stats2 = new double[2];
    /// <summary>
    /// Last projection (tests, diagnostics): V-cycles run and max|∇·u|·Δx/|u|max right after it (predicted, or measured
    /// when <see cref="TrackDivergence"/> is set).
    /// </summary>
    public (int Iterations, double RelResidual) LastProjection = (0, double.NaN);
    /// <summary>Tests: measure the exact post-projection divergence metric every step (one extra divergence evaluation).</summary>
    public bool TrackDivergence;

    public Atmosphere(Terrain terrain, TerrainHiRes? hiRes, FuelMap fuel, TerrainFeatures features, QualityTier tier, double extent, WeatherSeries series, Rng rng, AtmosphereOptions? opts = null)
        : base(terrain, hiRes, fuel, features, tier == QualityTier.Fast ? QualityTier.Standard : tier, extent, series, rng, opts)
    {
        var g = Grid;
        int nx = g.Nx, ny = g.Ny, nz = g.Nz, plane = g.Plane, n = g.N, nU = g.NU, nV = g.NV, nW = g.NW;
        int nx1 = nx + 1;
        u = new float[nU];
        v = new float[nV];
        w = new float[nW];
        th = new float[n];
        sm = new float[n];
        phi = new double[n];
        dphi = new double[n];
        invVol = new double[n];
        for (int k = 0; k < nz; k++)
            for (int c = 0; c < plane; c++) invVol[k * plane + c] = 1 / (g.J[c] * g.Dx * g.Dx * g.Dzeta[k]);
        u2 = new float[nU];
        v2 = new float[nV];
        w2 = new float[nW];
        th2 = new float[n];
        sm2 = new float[n];
        uc = new float[n];
        vc = new float[n];
        wc = new float[n];
        Ui = new float[n];
        Vi = new float[n];
        Wi = new float[n];
        kmh = new float[n];
        kmv = new float[n];
        khh = new float[n];
        khv = new float[n];
        rhs = new double[n];
        cpScratch = new double[Math.Max(nU, Math.Max(nV, nW))];
        kwScratch = new double[Math.Max((nx + 1) * ny, nx * (ny + 1))];
        mapU = Dynamics.ColumnMap(g, nx + 1, ny, 0.5, 0, g.Ju);
        mapV = Dynamics.ColumnMap(g, nx, ny + 1, 0, 0.5, g.Jv);
        mapC = Dynamics.ColumnMap(g, nx, ny, 0, 0, g.J);
        advection = new AirAdvect(Dynamics.KernelGrid(g));
        bgU = new float[nU];
        bgV = new float[nV];
        bgW = new float[nW];
        gth = new float[n];
        dth = new float[n];
        hc = new float[n];
        nuU = new float[nU];
        nuV = new float[nV];
        nuW = new float[nW];
        cmpU = new float[nU];
        cmpV = new float[nV];
        cmpW = new float[nW];
        cbU = new float[nU];
        cbV = new float[nV];
        cbW = new float[nW];
        cpT = new float[n];
        qfS = new double[plane];
        qfC = new double[plane];
        hC = new double[plane];
        fireCols = new int[plane];
        fireColMark = new bool[plane];

        // static heights
        zAslC = new float[n];
        fS = new float[n];
        fF = new float[n];
        double alphaS = g.Dz1;
        double alphaF = Math.Max(AtmosParams.FireAlphaMin, g.Dz1);
        int nSurf = 1;
        for (int k = 0; k < nz; k++)
        {
            for (int c = 0; c < plane; c++)
            {
                double J = g.J[c];
                int o = k * plane + c;
                zAslC[o] = (float)(g.Zs[c] + g.ZetaC[k] * J);
                double z0 = g.ZetaF[k] * J;
                double z1 = g.ZetaF[k + 1] * J;
                fS[o] = (float)Surface.ExpLayerFraction(z0, z1, alphaS);
                fF[o] = (float)Surface.ExpLayerFraction(z0, z1, alphaF);
            }
            if (g.ZetaF[k] < 8 * alphaF) nSurf = k + 1;
        }
        nSurfLevels = nSurf;
        zAglU = new float[nU];
        zAslU = new float[nU];
        zAglV = new float[nV];
        zAslV = new float[nV];
        zAglW = new float[nW];
        zAslW = new float[nW];
        for (int k = 0; k < nz; k++)
        {
            for (int j = 0; j < ny; j++)
            {
                for (int iu = 0; iu <= nx; iu++)
                {
                    int f = (k * ny + j) * nx1 + iu;
                    double zs = 0.5 * (g.Zs[j * nx + Math.Max(0, iu - 1)] + g.Zs[j * nx + Math.Min(nx - 1, iu)]);
                    double agl = g.ZetaC[k] * g.Ju[j * nx1 + iu];
                    zAglU[f] = (float)agl;
                    zAslU[f] = (float)(zs + agl);
                }
            }
            for (int jv = 0; jv <= ny; jv++)
            {
                for (int i = 0; i < nx; i++)
                {
                    int f = (k * (ny + 1) + jv) * nx + i;
                    double zs = 0.5 * (g.Zs[Math.Max(0, jv - 1) * nx + i] + g.Zs[Math.Min(ny - 1, jv) * nx + i]);
                    double agl = g.ZetaC[k] * g.Jv[jv * nx + i];
                    zAglV[f] = (float)agl;
                    zAslV[f] = (float)(zs + agl);
                }
            }
        }
        for (int m = 0; m <= nz; m++)
        {
            for (int c = 0; c < plane; c++)
            {
                double agl = g.ZetaF[m] * g.J[c];
                zAglW[m * plane + c] = (float)agl;
                zAslW[m * plane + c] = (float)(g.Zs[c] + agl);
            }
        }
        // Davies coefficients δ = e^{−d/2}/5 (d in cells from the edge)
        int nD = g.NDavies;
        double Dav(double x, double y)
        {
            double d = Math.Max(0, Math.Min(x, Math.Min(nx - 1 - x, Math.Min(y, ny - 1 - y))));
            return d < nD ? FsMath.Exp(-d / 2) / AtmosParams.DaviesSteps : 0;
        }
        dvU = new float[(nx + 1) * ny];
        dvV = new float[nx * (ny + 1)];
        dvC = new float[plane];
        for (int j = 0; j < ny; j++)
            for (int iu = 0; iu <= nx; iu++) dvU[j * nx1 + iu] = (float)Dav(iu - 0.5, j);
        for (int jv = 0; jv <= ny; jv++)
            for (int i = 0; i < nx; i++) dvV[jv * nx + i] = (float)Dav(i, jv - 0.5);
        for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++) dvC[j * nx + i] = (float)Dav(i, j);
        static int[] Nonzero(float[] a)
        {
            var @out = new List<int>();
            for (int q = 0; q < a.Length; q++)
                if (a[q] > 0) @out.Add(q);
            return [.. @out];
        }
        dzU = Nonzero(dvU);
        dzV = Nonzero(dvV);
        dzC = Nonzero(dvC);
        // sponge profiles (per level)
        spongeC = new float[nz];
        spongeW = new float[nz + 1];
        double zb = g.Hp - AtmosParams.SpongeDepth;
        double Sp(double z)
        {
            if (!(z >= zb)) return 0;
            double s = FsMath.Sin((Math.PI / 2) * ((z - zb) / AtmosParams.SpongeDepth));
            return s * s;
        }
        for (int k = 0; k < nz; k++) spongeC[k] = (float)Sp(g.ZetaC[k]);
        for (int m = 0; m <= nz; m++) spongeW[m] = (float)Sp(g.ZetaF[m]);
        // θ′ horizontal-diffusion slope limiter and mean-control bins
        slopeLim = new float[n];
        bin = new ushort[n];
        int nBins = FsConv.ToInt32(Math.Ceiling((g.ZTop + g.Relief - g.ZMin) / AtmosParams.MeanThetaBandM)) + 2;
        binSum = new double[nBins];
        binCnt = new double[nBins];
        double lowest = double.PositiveInfinity;
        for (int k = 0; k < nz; k++)
        {
            for (int c = 0; c < plane; c++)
            {
                int o = k * plane + c;
                double J = g.J[c];
                double dz = J * g.Dzeta[k];
                double sl = FsMath.Hypot(g.Zsx[c], g.Zsy[c]) * (1 - g.ZetaC[k] / g.Hp);
                slopeLim[o] = (float)(sl > 0 ? Math.Min(1, (AtmosParams.ThetaDiffSlopeLimit * dz) / (sl * g.Dx)) : 1);
                bin[o] = FsConv.ToUint16(Math.Min(nBins - 1, Math.Max(0, Math.Floor((FsConv.D(zAslC[o]) - g.ZMin) / AtmosParams.MeanThetaBandM))));
                binCnt[bin[o]] += 1;
                if (k == 0) lowest = Math.Min(lowest, dz);
            }
        }
        dzMin = lowest;
        // fire-cell Exner and the z_cell + 2 m stencil (levels only; horizontal part shared)
        int nf = Nf;
        piFire = new float[nf];
        var z2 = new double[nf];
        for (int k = 0; k < nf; k++)
        {
            z2[k] = FsConv.D(terrain.Elevation[k]) + 2;
            piFire[k] = (float)Physics.Exner(Physics.PressureIsa(z2[k]));
        }
        (st2O, st2W) = VerticalStencil(z2);
        int top2 = 0;
        for (int q = 0; q < st2O.Length; q++) top2 = Math.Max(top2, st2O[q] + 1);
        st2Top = top2;
        thA = new float[n];
        // projection solver (R = 1); masks set per stamp pair
        masks = new BoundaryMasks { ActiveU = new byte[nU], ActiveV = new byte[nV], TopActive = false };
        proj = new EllipticSolver(g, 1, 1, masks);
        UpdateNightFields();
    }

    public override bool SpunUp => spinTime >= AtmosParams.SpinUpS;

    // Stamp-dependent environment

    protected override void OnStampDerived(Stamp st)
    {
        var g = Grid;
        int nz = g.Nz, plane = g.Plane;
        var sGth = new float[g.N];
        var sDth = new float[g.N];
        var sHc = new float[g.N];
        var p = st.Profile;
        for (int k = 0; k < nz; k++)
        {
            for (int c = 0; c < plane; c++)
            {
                int o = k * plane + c;
                double z = FsConv.D(zAslC[o]);
                double thE = Profile.ThetaEnv(p, z);
                sGth[o] = (float)(Physics.G / thE);
                sDth[o] = (float)Profile.DThetaEnvDz(p, z);
                double pz = Profile.PressureAt(p, z);
                double pi = Physics.Exner(pz);
                double T = thE * pi;
                double rho = (pz * 100) / (287 * T);
                sHc[o] = (float)(1 / (rho * Physics.CP * pi * g.J[c] * g.Dzeta[k]));
            }
        }
        dyn.AddOrUpdate(st, new StampDyn { Gth = sGth, Dth = sDth, Hc = sHc });
    }

    protected override void OnTimeChanged() => blendKey = null;

    protected override void OnHeatingChanged() => UpdateNightFields();

    /// <summary>Nudging coefficients w_n/τ_n per face and the cold-pool template θ′_cp per cell (§8.2 item 4, §8.4).</summary>
    private void UpdateNightFields()
    {
        var g = Grid;
        int nx = g.Nx, ny = g.Ny, nz = g.Nz, plane = g.Plane;
        int nx1 = nx + 1;
        double sn = Units.Clamp(Night.Sn, 0, 1);
        double hInv = Math.Max(1, Night.HInv);
        double dTh = Night.DTheta;
        double inv = 1 / AtmosParams.NudgeTauS;
        double Wn(double agl, double asl, int c)
        {
            double wDay = AtmosParams.NudgeDayBase + (1 - AtmosParams.NudgeDayBase) * Units.Smoothstep(AtmosParams.NudgeDayRamp0, AtmosParams.NudgeDayRamp1, agl);
            if (sn <= 0) return wDay;
            double zLow = Math.Min(g.ZP90, FsConv.D(g.ZFloor[c]) + hInv);
            double wNight = Units.Smoothstep(zLow, zLow + AtmosParams.NudgeNightDepth, asl);
            return (1 - sn) * wDay + sn * wNight;
        }
        // Compensation of the background's drag and diffusion: full by day; at night only above the decoupled valley air.
        double Cmp(double asl, int c)
        {
            if (sn <= 0) return 1;
            double d = AtmosParams.NudgeNightDepth;
            double zLow = Math.Min(g.ZP90 - d, FsConv.D(g.ZFloor[c]) + hInv);
            return 1 - sn + sn * Units.Smoothstep(zLow, zLow + d, asl);
        }
        for (int k = 0; k < nz; k++)
        {
            for (int j = 0; j < ny; j++)
            {
                for (int iu = 0; iu <= nx; iu++)
                {
                    int f = (k * ny + j) * nx1 + iu;
                    int c = j * nx + Math.Min(nx - 1, iu);
                    nuU[f] = (float)(Wn(FsConv.D(zAglU[f]), FsConv.D(zAslU[f]), c) * inv);
                    cmpU[f] = (float)Cmp(FsConv.D(zAslU[f]), c);
                }
            }
            for (int jv = 0; jv <= ny; jv++)
            {
                for (int i = 0; i < nx; i++)
                {
                    int f = (k * (ny + 1) + jv) * nx + i;
                    int c = Math.Min(ny - 1, jv) * nx + i;
                    nuV[f] = (float)(Wn(FsConv.D(zAglV[f]), FsConv.D(zAslV[f]), c) * inv);
                    cmpV[f] = (float)Cmp(FsConv.D(zAslV[f]), c);
                }
            }
        }
        for (int m = 0; m <= nz; m++)
        {
            for (int c = 0; c < plane; c++)
            {
                int f = m * plane + c;
                nuW[f] = (float)(Wn(FsConv.D(zAglW[f]), FsConv.D(zAslW[f]), c) * inv);
                cmpW[f] = (float)Cmp(FsConv.D(zAslW[f]), c);
            }
        }
        blendKey = null;
        for (int k = 0; k < nz; k++)
        {
            for (int c = 0; c < plane; c++)
            {
                int o = k * plane + c;
                double hav = FsConv.D(zAslC[o]) - FsConv.D(g.ZFloor[c]);
                cpT[o] = (float)(dTh > 0 && hav < hInv ? -dTh * (1 - Math.Max(0, hav) / hInv) : 0);
            }
        }
    }

    /// <summary>Blend the stamp pair into the current background faces and per-cell environment; refresh outflow masks.</summary>
    private void RefreshBlend()
    {
        var A = StampA;
        var B = StampB;
        var key = (A.Hour.Time, B.Hour.Time, Wgt);
        if (blendKey is { } old && old.A == key.Item1 && old.B == key.Item2 && old.Wgt == key.Item3) return;
        blendKey = key;
        double a = Wgt;
        var ba = A.Bg!;
        var bb = B.Bg!;
        static void LerpInto(float[] @out, float[] x, float[] y, double a)
        {
            for (int q = 0; q < @out.Length; q++) @out[q] = (float)(FsConv.D(x[q]) + (FsConv.D(y[q]) - FsConv.D(x[q])) * a);
        }
        LerpInto(bgU, ba.U, bb.U, a);
        LerpInto(bgV, ba.V, bb.V, a);
        LerpInto(bgW, ba.W, bb.W, a);
        MulInto(cbU, bgU, cmpU);
        MulInto(cbV, bgV, cmpV);
        MulInto(cbW, bgW, cmpW);
        dyn.TryGetValue(A, out var da);
        dyn.TryGetValue(B, out var db);
        LerpInto(gth, da!.Gth, db!.Gth, a);
        LerpInto(dth, da.Dth, db.Dth, a);
        LerpInto(hc, da.Hc, db.Hc, a);
        if (!ReferenceEquals(maskKey, A))
        {
            maskKey = A;
            UpdateMasks(ba.U, ba.V);
        }
    }

    /// <summary>p′ = 0 (active) on outflow faces u_bg·n_out &gt; 0, Neumann elsewhere (§8.5).</summary>
    private void UpdateMasks(float[] ub, float[] vb)
    {
        var g = Grid;
        int nx = g.Nx, ny = g.Ny, nz = g.Nz;
        int nx1 = nx + 1;
        var au = new byte[g.NU];
        var av = new byte[g.NV];
        for (int k = 0; k < nz; k++)
        {
            for (int j = 0; j < ny; j++)
            {
                int f0 = (k * ny + j) * nx1;
                au[f0] = (byte)(ub[f0] < 0 ? 1 : 0);
                au[f0 + nx] = (byte)(ub[f0 + nx] > 0 ? 1 : 0);
            }
            for (int i = 0; i < nx; i++)
            {
                int fs = k * (ny + 1) * nx + i;
                int fn = (k * (ny + 1) + ny) * nx + i;
                av[fs] = (byte)(vb[fs] < 0 ? 1 : 0);
                av[fn] = (byte)(vb[fn] > 0 ? 1 : 0);
            }
        }
        // Interior faces are always active in the solver; only boundary entries are read.
        masks = new BoundaryMasks { ActiveU = au, ActiveV = av, TopActive = false };
        proj.Reconfigure(1, 1, masks);
    }

    private void InitialiseState()
    {
        RefreshBlend();
        bgU.CopyTo(u, 0);
        bgV.CopyTo(v, 0);
        bgW.CopyTo(w, 0);
        cpT.CopyTo(th, 0);
        Array.Clear(sm);
        Array.Clear(phi);
        initialised = true;
        Dynamics.Collocate(Grid, u, v, w, uc, vc, wc, Ui, Vi, Wi);
    }

    // Fire heat (§8.7)

    public override void AddFireHeat(GridSpec fireGrid, float[] heatKwM2, float[] crownShare)
    {
        CheckFireGrid(fireGrid);
        FireTotals(heatKwM2);
        var g = Grid;
        var fg = Terrain.Grid;
        double scale = (1000 * AtmosParams.ChiC * fg.CellSize * fg.CellSize) / (g.Dx * g.Dx);
        var hEff = Fuel.CanopyHeightEff ?? Fuel.CanopyHeight;
        Array.Clear(qfS);
        Array.Clear(qfC);
        Array.Clear(hC);
        Array.Clear(fireColMark);
        for (int k = 0; k < Nf; k++)
        {
            double q = FsConv.D(heatKwM2[k]);
            if (!(q > 0)) continue;
            int c = g.ColOfFire[k];
            double csRaw = FsConv.D(crownShare[k]);
            double cs = csRaw > 0 ? (csRaw < 1 ? csRaw : 1) : 0; // NaN → 0
            qfS[c] += scale * q * (1 - cs);
            if (cs > 0)
            {
                double qc = scale * q * cs;
                qfC[c] += qc;
                hC[c] += qc * (float.IsFinite(hEff[k]) ? FsConv.D(hEff[k]) : AtmosParams.CrownHeightDefault);
            }
            fireColMark[c] = true;
        }
        int count = 0;
        for (int c = 0; c < fireColMark.Length; c++)
        {
            if (!fireColMark[c]) continue;
            if (qfC[c] > 0) hC[c] = hC[c] / qfC[c];
            fireCols[count++] = c;
        }
        fireColCount = count;
        if (count > 0) smokeActive = true;
    }

    // Step

    /// <summary>
    /// Δt_a = clamp(3·min(Δx/|u|max, Δz_min/|w|max), 3 s, 12 s) (§8.4), with the cell-centred maxima of the last step
    /// (physical w; Δz_min = the thinnest first layer).
    /// </summary>
    public override double MaxStableDt()
    {
        double a = maxU > 1e-6 ? Grid.Dx / maxU : double.PositiveInfinity;
        double b = maxW > 1e-6 ? dzMin / maxW : double.PositiveInfinity;
        return Units.Clamp(AtmosParams.Courant * Math.Min(a, b), AtmosParams.DtMin, AtmosParams.DtMax);
    }

    /// <summary>
    /// What set <see cref="MaxStableDt"/>: 0 = the horizontal bound Δx/|u|max, 1 = the vertical bound Δz_min/|w|max,
    /// 2 = neither: the upper clamp (also the case before any wind exists).
    /// </summary>
    public int StepLimit()
    {
        double a = maxU > 1e-6 ? Grid.Dx / maxU : double.PositiveInfinity;
        double b = maxW > 1e-6 ? dzMin / maxW : double.PositiveInfinity;
        return AtmosParams.Courant * Math.Min(a, b) >= AtmosParams.DtMax ? 2 : a <= b ? 0 : 1;
    }

    /// <summary>Cell-centred wind maximum (m/s) of the last step, horizontal.</summary>
    public double MaxWindH => maxU;

    /// <summary>Cell-centred wind maximum (m/s) of the last step, vertical.</summary>
    public double MaxWindV => maxW;

    public override void Step(double dt)
    {
        if (!(dt > 0)) return;
        var g = Grid;
        if (!initialised) InitialiseState();
        RefreshBlend();
        int nx = g.Nx, ny = g.Ny, nz = g.Nz, plane = g.Plane, n = g.N;
        int nx1 = nx + 1;

        // 1 advection (uc, vc, wc and the index rates Ui, Vi, Wi of the current state are kept up to date by every
        //   writer of u, v, w: the end of Step(), InitialiseState() and Restore()).
        // The displacements reuse kmh, kmv and khh as scratch before Smagorinsky.
        var Dx = kmh;
        var Dy = kmv;
        var Dz = khh;
        Dynamics.Displacements(g, Ui, Vi, Wi, dt, Dx, Dy, Dz);
        var exec = Exec;
        advection.Run(Dx, Dy, Dz, u, u2, nx + 1, ny, nz, 0.5, 0, 0, null, null, exec);
        advection.Run(Dx, Dy, Dz, v, v2, nx, ny + 1, nz, 0, 0.5, 0, null, null, exec);
        advection.Run(Dx, Dy, Dz, w, w2, nx, ny, nz + 1, 0, 0, 0.5, null, null, exec);
        advection.Run(Dx, Dy, Dz, th, th2, nx, ny, nz, 0, 0, 0, smokeActive ? sm : null, sm2, exec);
        (u, u2) = (u2, u);
        (v, v2) = (v2, v);
        (w, w2) = (w2, w);
        (th, th2) = (th2, th);
        if (smokeActive) (sm, sm2) = (sm2, sm);
        var u_ = u;
        var v_ = v;
        var w_ = w;
        var th_ = th;
        var sm_ = sm;
        for (int c = 0; c < plane; c++) w_[nz * plane + c] = 0;
        MassConsistent.SetGroundW(g, u_, v_, w_);

        // 2 buoyancy (first), 3 stratification with the new w.
        //   The buoyancy uses θ′ minus the positive part of the horizontal mean of (θ′ − θ′_cp) on its 50 m ASL band,
        //   by day only (domain-mean Q_h > 0).
        bool bandAnom = false;
        if (AtmosParams.BuoyancyBandAnomaly && HeatingOn)
        {
            double q = 0;
            var qc = QhCol;
            for (int c = 0; c < plane; c++) q += qc[c];
            bandAnom = q > 0;
        }
        if (bandAnom)
        {
            BandMeans();
            var bs = binSum;
            for (int b = 0; b < bs.Length; b++)
                if (bs[b] < 0) bs[b] = 0;
        }
        var bm = binSum;
        var bins = bin;
        var gthA = gth;
        for (int m = 1; m < nz; m++)
        {
            int o = m * plane;
            int ob = (m - 1) * plane;
            if (bandAnom)
            {
                for (int c = 0; c < plane; c++)
                    w_[o + c] = (float)(FsConv.D(w_[o + c]) + dt * 0.5 * (FsConv.D(gthA[ob + c]) * (FsConv.D(th_[ob + c]) - bm[bins[ob + c]]) + FsConv.D(gthA[o + c]) * (FsConv.D(th_[o + c]) - bm[bins[o + c]])));
            }
            else
            {
                for (int c = 0; c < plane; c++)
                    w_[o + c] = (float)(FsConv.D(w_[o + c]) + dt * 0.5 * (FsConv.D(gthA[ob + c]) * FsConv.D(th_[ob + c]) + FsConv.D(gthA[o + c]) * FsConv.D(th_[o + c])));
            }
        }
        var dthA = dth;
        for (int k = 0; k < nz; k++)
        {
            int o = k * plane;
            for (int c = 0; c < plane; c++) th_[o + c] = (float)(FsConv.D(th_[o + c]) - dt * 0.5 * (FsConv.D(w_[o + c]) + FsConv.D(w_[o + plane + c])) * FsConv.D(dthA[o + c]));
        }

        // 4 heat sources
        var hcA = hc;
        if (HeatingOn)
        {
            for (int k = 0; k < nSurfLevels; k++)
            {
                int o = k * plane;
                for (int c = 0; c < plane; c++)
                {
                    double q = QhCol[c];
                    if (q != 0) th_[o + c] = (float)(FsConv.D(th_[o + c]) + dt * q * FsConv.D(fS[o + c]) * FsConv.D(hcA[o + c]));
                }
            }
        }
        if (fireColCount > 0)
        {
            double smk = AtmosParams.SmokePerJ;
            for (int e = 0; e < fireColCount; e++)
            {
                int c = fireCols[e];
                double qs = qfS[c];
                double qc = qfC[c];
                double H = hC[c];
                double J = g.J[c];
                for (int k = 0; k < nz; k++)
                {
                    int o = k * plane + c;
                    double dq = qs * FsConv.D(fF[o]);
                    if (qc > 0) dq += qc * Surface.CrownLayerFraction(g.ZetaF[k] * J, g.ZetaF[k + 1] * J, H);
                    if (dq <= 0)
                    {
                        if (g.ZetaF[k] * J > AtmosParams.FireHeatTopAGL) break;
                        continue;
                    }
                    th_[o] = (float)(FsConv.D(th_[o]) + dt * dq * FsConv.D(hcA[o]));
                    sm_[o] = (float)(FsConv.D(sm_[o]) + (dt * dq * smk) / (J * g.Dzeta[k]));
                }
            }
            Array.Clear(qfS);
            Array.Clear(qfC);
            fireColCount = 0;
        }
        for (int o = 0; o < n; o++)
            if (FsConv.D(th_[o]) > AtmosParams.ThetaCap) th_[o] = (float)AtmosParams.ThetaCap;

        // 5 drag (lowest level), nudging, sponge. The drag acts on the departure from u_bg.
        var cbu = cbU;
        var cbv = cbV;
        for (int j = 0; j < ny; j++)
        {
            for (int iu = 0; iu <= nx; iu++)
            {
                int f = j * nx1 + iu;
                int il = Math.Max(0, iu - 1);
                int ir = Math.Min(nx - 1, iu);
                double cd = 0.5 * (FsConv.D(g.Cd[j * nx + il]) + FsConv.D(g.Cd[j * nx + ir]));
                double vb = 0.25 * (FsConv.D(v_[j * nx + il]) + FsConv.D(v_[(j + 1) * nx + il]) + FsConv.D(v_[j * nx + ir]) + FsConv.D(v_[(j + 1) * nx + ir]));
                double vbb = 0.25 * (FsConv.D(bgV[j * nx + il]) + FsConv.D(bgV[(j + 1) * nx + il]) + FsConv.D(bgV[j * nx + ir]) + FsConv.D(bgV[(j + 1) * nx + ir]));
                double a = (dt * cd) / (g.Dzeta[0] * g.Ju[f]);
                double uf = FsConv.D(u_[f]);
                double ub0 = FsConv.D(bgU[f]);
                double sp = Math.Sqrt(uf * uf + vb * vb);
                double spb = Math.Sqrt(ub0 * ub0 + vbb * vbb);
                u_[f] = (float)((FsConv.D(u_[f]) + a * spb * FsConv.D(cbu[f])) / (1 + a * sp));
            }
        }
        for (int jv = 0; jv <= ny; jv++)
        {
            int jl = Math.Max(0, jv - 1);
            int jr = Math.Min(ny - 1, jv);
            for (int i = 0; i < nx; i++)
            {
                int f = jv * nx + i;
                double cd = 0.5 * (FsConv.D(g.Cd[jl * nx + i]) + FsConv.D(g.Cd[jr * nx + i]));
                double ub = 0.25 * (FsConv.D(u_[jl * nx1 + i]) + FsConv.D(u_[jl * nx1 + i + 1]) + FsConv.D(u_[jr * nx1 + i]) + FsConv.D(u_[jr * nx1 + i + 1]));
                double ubb = 0.25 * (FsConv.D(bgU[jl * nx1 + i]) + FsConv.D(bgU[jl * nx1 + i + 1]) + FsConv.D(bgU[jr * nx1 + i]) + FsConv.D(bgU[jr * nx1 + i + 1]));
                double a = (dt * cd) / (g.Dzeta[0] * g.Jv[f]);
                double vf = FsConv.D(v_[f]);
                double vb0 = FsConv.D(bgV[f]);
                double sp = Math.Sqrt(vf * vf + ub * ub);
                double spb = Math.Sqrt(vb0 * vb0 + ubb * ubb);
                v_[f] = (float)((FsConv.D(v_[f]) + a * spb * FsConv.D(cbv[f])) / (1 + a * sp));
            }
        }
        Nudge(u_, bgU, nuU, dt);
        Nudge(v_, bgV, nuV, dt);
        Nudge(w_, bgW, nuW, dt);
        Sponge(dt);

        // 6 Smagorinsky diffusion (momentum diffused as the departure from u_bg, θ′ about θ_env(z_ASL))
        Dynamics.Collocate(g, u_, v_, w_, uc, vc, wc, null, null, null);
        Dynamics.Smagorinsky(g, dt, u_, v_, w_, uc, vc, wc, th_, gthA, dthA, slopeLim, kmh, kmv, khh, khv);
        SubInPlace(u_, cbu);
        SubInPlace(v_, cbv);
        SubInPlace(w_, cbW);
        Dynamics.DiffuseH(g, dt, kmh, u_, u2, nx + 1, ny, nz, 0.5, 0, 0);
        Dynamics.DiffuseH(g, dt, kmh, v_, v2, nx, ny + 1, nz, 0, 0.5, 0);
        Dynamics.DiffuseH(g, dt, kmh, w_, w2, nx, ny, nz + 1, 0, 0, 0.5);
        Dynamics.DiffuseH(g, dt, khh, th_, th2, nx, ny, nz, 0, 0, 0);
        (u, u2) = (u2, u);
        (v, v2) = (v2, v);
        (w, w2) = (w2, w);
        (th, th2) = (th2, th);
        if (smokeActive)
        {
            Dynamics.DiffuseH(g, dt, khh, sm_, sm2, nx, ny, nz, 0, 0, 0);
            (sm, sm2) = (sm2, sm);
        }
        var cs = cpScratch;
        var kw = kwScratch;
        Dynamics.DiffuseVLevels(g, dt, kmv, u, mapU, cs, kw);
        Dynamics.DiffuseVLevels(g, dt, kmv, v, mapV, cs, kw);
        Dynamics.DiffuseVW(g, dt, kmv, w, mapC.InvJ2, cs);
        Dynamics.DiffuseVLevels(g, dt, khv, th, mapC, cs, kw);
        if (smokeActive) Dynamics.DiffuseVLevels(g, dt, khv, sm, mapC, cs, kw);
        AddInPlace(u, cbu);
        AddInPlace(v, cbv);
        AddInPlace(w, cbW);

        // 7 projection
        Project();

        // 8 Davies zones (θ′ target = cold pool + the current band mean, so the zones follow the interior's mean state)
        BandMeans();
        Davies();
        // (the same band means feed the mean-θ′ control below)

        // horizontal-mean θ′ control on ASL bands, smoke decay
        MeanThetaControl(dt);
        if (smokeActive)
        {
            double f = FsMath.Exp(-dt / AtmosParams.SmokeTauS);
            var s = sm;
            for (int o = 0; o < n; o++) s[o] = (float)(FsConv.D(s[o]) * f);
        }

        // Collocated fields for sampling, index rates for the next step's advection, CFL stats (cell-centred maxima).
        var st = stats2;
        Dynamics.Collocate(g, u, v, w, uc, vc, wc, Ui, Vi, Wi, st);
        maxU = st[0];
        maxW = st[1];
        spinTime += dt;
        AccumulateHeating(dt);
    }

    private void Sponge(double dt)
    {
        var g = Grid;
        int nx = g.Nx, ny = g.Ny, nz = g.Nz, plane = g.Plane;
        int nx1 = nx + 1;
        for (int m = 0; m <= nz; m++)
        {
            double s = FsConv.D(spongeW[m]);
            if (s <= 0) continue;
            double f = 1 / (1 + dt * AtmosParams.SpongeGammaW * s);
            for (int c = 0; c < plane; c++) w[m * plane + c] = (float)(FsConv.D(w[m * plane + c]) * f);
        }
        for (int k = 0; k < nz; k++)
        {
            double s = FsConv.D(spongeC[k]);
            if (s <= 0) continue;
            double r = dt * AtmosParams.SpongeRelax * s;
            double f = 1 / (1 + r);
            for (int q = k * ny * nx1; q < (k + 1) * ny * nx1; q++) u[q] = (float)((FsConv.D(u[q]) + r * FsConv.D(bgU[q])) * f);
            for (int q = k * (ny + 1) * nx; q < (k + 1) * (ny + 1) * nx; q++) v[q] = (float)((FsConv.D(v[q]) + r * FsConv.D(bgV[q])) * f);
            for (int c = 0; c < plane; c++)
            {
                int o = k * plane + c;
                th[o] = (float)((FsConv.D(th[o]) + r * FsConv.D(cpT[o])) * f);
            }
        }
    }

    /// <summary>
    /// Step 7: projection ∇·(∇p′) = (ρ₀/Δt)∇·u* with the warm-started potential φ = −(Δt/ρ₀)p′ (defect correction on the
    /// full metric operator, V(2,2) on its 7-point part, §8.5). The tier's V-cycles always run; then, while the predicted
    /// metric exceeds projTol, up to projExtraCycles more: a V-cycle for large defects, or two fine-level zebra sweeps.
    /// </summary>
    private void Project()
    {
        var g = Grid;
        int minC = g.Tier.VCycles;
        int maxC = minC + AtmosParams.ProjExtraCycles;
        int it = 0;
        double est = double.NaN;
        proj.Exec = Exec;
        proj.Correct(phi, u, v, w);
        for (; ; )
        {
            proj.Divergence(u, v, w, rhs);
            double m = DivergenceOf(rhs);
            if (it >= minC && (est <= AtmosParams.ProjTol || it >= maxC)) break;
            if (it >= minC && m <= AtmosParams.ProjSmoothMax * AtmosParams.ProjTol)
            {
                proj.SmoothOnly(rhs, dphi, AtmosParams.ProjSmoothSweeps);
                est = AtmosParams.ProjSmoothRate * m;
            }
            else
            {
                proj.Precondition(rhs, dphi);
                est = AtmosParams.ProjRateEstimate * m;
            }
            proj.Correct(dphi, u, v, w);
            for (int q = 0; q < phi.Length; q++) phi[q] = phi[q] + dphi[q];
            it++;
            if (it >= minC && (est <= AtmosParams.ProjTol || it >= maxC)) break;
        }
        if (proj.Singular) RemoveMeanF64(phi);
        MassConsistent.SetGroundW(g, u, v, w);
        if (TrackDivergence)
        {
            proj.Divergence(u, v, w, rhs);
            est = DivergenceOf(rhs);
        }
        LastProjection = (it, est);
    }

    /// <summary>max|∇·u|·Δx/|u|max of a volume-integrated divergence field (|u|max from the last step, floor 0.5 m/s).</summary>
    private double DivergenceOf(double[] div)
    {
        var iv = invVol;
        double worst = 0;
        for (int q = 0; q < div.Length; q++)
        {
            double d = Math.Abs(div[q]) * iv[q];
            if (d > worst) worst = d;
        }
        return (worst * Grid.Dx) / Math.Max(maxU, 0.5);
    }

    private void Davies()
    {
        var g = Grid;
        int nx = g.Nx, ny = g.Ny, nz = g.Nz, plane = g.Plane;
        int nx1 = nx + 1;
        double tau = AtmosParams.NudgeTauS;
        var zu = dzU;
        var zv = dzV;
        var zc = dzC;
        for (int k = 0; k < nz; k++)
        {
            int ou = k * ny * nx1;
            for (int p = 0; p < zu.Length; p++)
            {
                int q = zu[p];
                int f = ou + q;
                double lam = FsConv.D(dvU[q]) * FsConv.D(nuU[f]) * tau;
                u[f] = (float)(FsConv.D(u[f]) - lam * (FsConv.D(u[f]) - FsConv.D(bgU[f])));
            }
            int ov = k * (ny + 1) * nx;
            for (int p = 0; p < zv.Length; p++)
            {
                int q = zv[p];
                int f = ov + q;
                double lam = FsConv.D(dvV[q]) * FsConv.D(nuV[f]) * tau;
                v[f] = (float)(FsConv.D(v[f]) - lam * (FsConv.D(v[f]) - FsConv.D(bgV[f])));
            }
            int oc = k * plane;
            for (int p = 0; p < zc.Length; p++)
            {
                int c = zc[p];
                double d = FsConv.D(dvC[c]);
                int o = oc + c;
                double target = FsConv.D(cpT[o]) + binSum[bin[o]];
                th[o] = (float)(FsConv.D(th[o]) - d * (FsConv.D(th[o]) - target));
                if (smokeActive) sm[o] = (float)(FsConv.D(sm[o]) * (1 - d));
                if (k > 0) w[o] = (float)(FsConv.D(w[o]) - d * (FsConv.D(w[o]) - FsConv.D(bgW[o])));
            }
        }
    }

    /// <summary>Band means of (θ′ − θ′_cp) on 50 m ASL bands → binSum (mean per band).</summary>
    private void BandMeans()
    {
        var sum = binSum;
        Array.Clear(sum);
        int n = th.Length;
        for (int o = 0; o < n; o++) sum[bin[o]] += FsConv.D(th[o]) - FsConv.D(cpT[o]);
        for (int b = 0; b < sum.Length; b++) sum[b] = binCnt[b] > 0 ? sum[b] / binCnt[b] : 0;
    }

    /// <summary>Relax the band means of (θ′ − θ′_cp) toward 0 with τ = meanThetaTauS (uses binSum of the last BandMeans()).</summary>
    private void MeanThetaControl(double dt)
    {
        double tau = AtmosParams.MeanThetaTauS;
        if (!(tau > 0)) return;
        double f = 1 - FsMath.Exp(-dt / tau);
        var sum = binSum;
        int n = th.Length;
        for (int o = 0; o < n; o++) th[o] = (float)(FsConv.D(th[o]) - f * sum[bin[o]]);
    }

    // Fire wind (§8.8, 3-D tiers)

    protected override (float[]? ResolvedU, float[]? ResolvedV) FireWindTier(float[] outU, float[] outV, float[] outBgU, float[] outBgV, float[] outIndU, float[] outIndV, FireWindContextExt ctx, double cf, float[]? resolvedU, float[]? resolvedV)
    {
        if (!initialised) InitialiseState();
        var du = ScratchA;
        var dv = ScratchB;
        SampleFire(uc, vc, du, dv);
        // Complex κ(z_ref), linear in time between the stamp pair like u_bg.
        double a = Wgt;
        var A = StampA;
        var B = StampB;
        var ar = A.FireKre!;
        var ai = A.FireKim!;
        var br = B.FireKre!;
        var bi = B.FireKim!;
        var mfA = FireInfluence;
        bool coupled = cf > 0;
        // Resolved head correction: at head cells the component of U_fireInd along the outward front normal is removed.
        var hm = coupled && AtmosParams.ResolvedHeadCorrection && ctx.HeadMask != null && ctx.HeadDirX != null && ctx.HeadDirY != null ? ctx.HeadMask : null;
        var hx = ctx.HeadDirX;
        var hy = ctx.HeadDirY;
        for (int k = 0; k < Nf; k++)
        {
            double re = FsConv.D(ar[k]) + (FsConv.D(br[k]) - FsConv.D(ar[k])) * a;
            double im = FsConv.D(ai[k]) + (FsConv.D(bi[k]) - FsConv.D(ai[k])) * a;
            double pu = FsConv.D(du[k]);
            double pv = FsConv.D(dv[k]);
            double dyU = re * pu - im * pv;
            double dyV = re * pv + im * pu;
            du[k] = (float)dyU;
            dv[k] = (float)dyV;
            if (coupled)
            {
                double bu = FsConv.D(outBgU[k]);
                double bv = FsConv.D(outBgV[k]);
                double mf = FsConv.D(mfA[k]);
                double f = 1 - mf + cf * mf;
                double g = cf * mf;
                double iu = g * (dyU - bu);
                double iv = g * (dyV - bv);
                double wu = bu + (dyU - bu) * f;
                double wv = bv + (dyV - bv) * f;
                if (hm != null && hm[k] == 1)
                {
                    double nX = FsConv.D(hx![k]);
                    double nY = FsConv.D(hy![k]);
                    double d = iu * nX + iv * nY;
                    iu -= d * nX;
                    iv -= d * nY;
                    wu -= d * nX;
                    wv -= d * nY;
                }
                outU[k] = (float)wu;
                outV[k] = (float)wv;
                outIndU[k] = (float)iu;
                outIndV[k] = (float)iv;
            }
            else
            {
                outU[k] = (float)dyU;
                outV[k] = (float)dyV;
                outIndU[k] = 0;
                outIndV[k] = 0;
            }
        }
        return (du, dv);
    }

    /// <summary>
    /// Resolved θ′ anomaly at z_cell + 2 m relative to the cold-pool template (θ′ − θ′_cp, trilinear; points below the
    /// lowest level centre take the lowest level), converted to a temperature difference with the local Π.
    /// </summary>
    protected override void AddAirAnomaly(float[] outT)
    {
        if (!initialised) return;
        var A = thA;
        // Only the lowest levels, which the 2 m stencil can reach, are needed.
        int top = st2Top;
        for (int o = 0; o < top; o++) A[o] = (float)(FsConv.D(th[o]) - FsConv.D(cpT[o]));
        var tmp = ScratchA;
        SampleFire1(A, tmp, st2O, st2W);
        var pi = piFire;
        for (int k = 0; k < Nf; k++) outT[k] = (float)(FsConv.D(outT[k]) + FsConv.D(tmp[k]) * FsConv.D(pi[k]));
    }

    // Sampling and view

    /// <summary>Trilinear sample of centre fields at (x, y, z_ASL); returns false above the lid.</summary>
    private bool SampleAt(double x, double y, double zAsl, float[] f1, float[] f2, float[] f3, float[] @out)
    {
        var g = Grid;
        double fx = Units.Clamp((x - g.Grid.X0) / g.Dx, 0, g.Nx - 1);
        double fy = Units.Clamp((y - g.Grid.Y0) / g.Dx, 0, g.Ny - 1);
        if (double.IsNaN(fx) || double.IsNaN(fy))
        {
            // In JavaScript a NaN position gives NaN indices: every value is NaN and the point counts as above the lid.
            @out[0] = @out[1] = @out[2] = float.NaN;
            return false;
        }
        int i0 = FsConv.ToInt32(Math.Min(Math.Floor(fx), Math.Max(0, g.Nx - 2)));
        int j0 = FsConv.ToInt32(Math.Min(Math.Floor(fy), Math.Max(0, g.Ny - 2)));
        double tx = fx - i0;
        double ty = fy - j0;
        int plane = g.Plane;
        double a = 0;
        double b = 0;
        double c3 = 0;
        bool above = true;
        for (int q = 0; q < 4; q++)
        {
            int c = (j0 + (q >> 1)) * g.Nx + i0 + (q & 1);
            double wq = ((q & 1) != 0 ? tx : 1 - tx) * ((q >> 1) != 0 ? ty : 1 - ty);
            if (wq == 0) continue;
            double agl = zAsl - g.Zs[c];
            if (agl / g.J[c] <= g.Hp) above = false;
            double kf = AtmosGrid.LevelFrac(g, c, agl);
            // a NaN height gives NaN values, as in JavaScript
            int k0 = double.IsNaN(kf) ? 0 : FsConv.ToInt32(Math.Min(Math.Floor(kf), g.Nz - 2));
            double t = kf - k0;
            int o = k0 * plane + c;
            a += wq * (FsConv.D(f1[o]) + (FsConv.D(f1[o + plane]) - FsConv.D(f1[o])) * t);
            b += wq * (FsConv.D(f2[o]) + (FsConv.D(f2[o + plane]) - FsConv.D(f2[o])) * t);
            c3 += wq * (FsConv.D(f3[o]) + (FsConv.D(f3[o + plane]) - FsConv.D(f3[o])) * t);
        }
        @out[0] = (float)a;
        @out[1] = (float)b;
        @out[2] = (float)c3;
        return !above;
    }

    public override void Sample(double x, double y, double zAGL, float[] @out)
    {
        if (!initialised) InitialiseState();
        double zAsl = GroundAt(x, y) + Math.Max(0, zAGL);
        bool inside = SampleAt(x, y, zAsl, uc, vc, wc, @out);
        if (!inside)
        {
            // Above the lid: grid-point profile at the same height, w = 0.
            var p = StampA.Profile;
            Profile.ProfileWind(p, zAsl - p.Zgp, tmp2b);
            @out[0] = (float)tmp2b[0];
            @out[1] = (float)tmp2b[1];
            @out[2] = 0;
        }
    }

    protected override void WindAt(double x, double y, double zAgl, float[] @out) => Sample(x, y, zAgl, @out);

    /// <summary>
    /// The native arrays as a terrain-following view: level l of column c is at h0 + ζ_l·J above the datum z_min, so the
    /// sampler does what <see cref="Sample"/> does. Fresh copies per call; reading them changes no state.
    /// </summary>
    public override AtmosphereView View()
    {
        if (!initialised) InitialiseState();
        var g = Grid;
        int nz = g.Nz, plane = g.Plane;
        var levels = new float[nz];
        for (int k = 0; k < nz; k++) levels[k] = (float)g.ZetaC[k];
        var terrainHeight = new float[plane];
        var surfaceU = new float[plane];
        var surfaceV = new float[plane];
        var A = StampA;
        var B = StampB;
        double a = Wgt;
        for (int c = 0; c < plane; c++)
        {
            double h0 = g.Zs[c] - g.ZMin;
            terrainHeight[c] = (float)h0;
            double J = g.J[c];
            double z1 = g.ZetaC[0] * J;
            double re = (1 - a) * Profile.KappaLookup(A.Kappa!.Re, z1) + a * Profile.KappaLookup(B.Kappa!.Re, z1);
            double im = (1 - a) * Profile.KappaLookup(A.Kappa!.Im, z1) + a * Profile.KappaLookup(B.Kappa!.Im, z1);
            double uu = FsConv.D(uc[c]);
            double vv = FsConv.D(vc[c]);
            surfaceU[c] = (float)(re * uu - im * vv);
            surfaceV[c] = (float)(re * vv + im * uu);
        }
        return new AtmosphereView
        {
            Grid = g.Grid,
            Nz = nz,
            Levels = levels,
            TerrainHeight = terrainHeight,
            Layout = AirLayout.TerrainFollowing,
            Kind = AtmosphereViewKind.Prognostic,
            TopM = g.Hp,
            BaseM = g.ZMin,
            SurfaceU = surfaceU,
            SurfaceV = surfaceV,
            U = [.. uc],
            V = [.. vc],
            W = [.. wc],
            ThetaAnomaly = [.. th],
            Smoke = [.. sm],
        };
    }

    // Diagnostics

    protected override double ThetaAt(int c, double zAsl)
    {
        var g = Grid;
        double @base = Profile.ThetaRaw(StampA.Profile, zAsl);
        if (!initialised)
        {
            double hav = zAsl - FsConv.D(g.ZFloor[c]);
            double hInv = Math.Max(1, Night.HInv);
            return hav < hInv ? @base - Night.DTheta * (1 - Math.Max(0, hav) / hInv) : @base;
        }
        double kf = AtmosGrid.LevelFrac(g, c, zAsl - g.Zs[c]);
        if (double.IsNaN(kf)) return double.NaN;
        int k0 = FsConv.ToInt32(Math.Min(Math.Floor(kf), g.Nz - 2));
        double t = kf - k0;
        int o = k0 * g.Plane + c;
        return @base + FsConv.D(th[o]) + (FsConv.D(th[o + g.Plane]) - FsConv.D(th[o])) * t;
    }

    public override AtmosDiagnostics Diagnostics()
    {
        double up = 0;
        if (initialised)
            for (int q = 0; q < wc.Length; q++)
                if (FsConv.D(wc[q]) > up) up = FsConv.D(wc[q]);
        return CommonDiagnostics(up);
    }

    /// <summary>Max |∇·u|·Δx/|u| over the domain (projection quality, §8.11).</summary>
    public double DivergenceMetric()
    {
        var g = Grid;
        proj.Divergence(u, v, w, rhs);
        double worst = 0;
        double umax = 1e-6;
        for (int q = 0; q < uc.Length; q++) umax = Math.Max(umax, FsMath.Hypot(FsConv.D(uc[q]), FsConv.D(vc[q])));
        for (int k = 0; k < g.Nz; k++)
        {
            for (int c = 0; c < g.Plane; c++)
            {
                double vol = g.J[c] * g.Dx * g.Dx * g.Dzeta[k];
                worst = Math.Max(worst, Math.Abs(rhs[k * g.Plane + c]) / vol);
            }
        }
        return (worst * g.Dx) / umax;
    }

    /// <summary>Read-only access to the state for tests and render adapters.</summary>
    public AtmosphereState State => new() { U = u, V = v, W = w, Theta = th, Smoke = sm, Uc = uc, Vc = vc, Wc = wc };

    // Checkpoint

    public override object Checkpoint() => new AtmosCheckpoint
    {
        Base = BaseCheckpoint(),
        U = [.. u],
        V = [.. v],
        W = [.. w],
        Th = [.. th],
        Sm = [.. sm],
        Phi = [.. phi],
        Initialised = initialised,
        SpinTime = spinTime,
        MaxU = maxU,
        MaxW = maxW,
        SmokeActive = smokeActive,
        QfS = [.. qfS],
        QfC = [.. qfC],
        HC = [.. hC],
        FireCols = fireCols[..fireColCount],
    };

    public override void Restore(object c)
    {
        if (c is not AtmosCheckpoint s || s.Kind != "atmosphere") throw new InvalidOperationException("Atmosphere.restore: not an Atmosphere checkpoint");
        BaseRestore(s.Base);
        s.U.CopyTo(u, 0);
        s.V.CopyTo(v, 0);
        s.W.CopyTo(w, 0);
        s.Th.CopyTo(th, 0);
        s.Sm.CopyTo(sm, 0);
        s.Phi.CopyTo(phi, 0);
        initialised = s.Initialised;
        spinTime = s.SpinTime;
        maxU = s.MaxU;
        maxW = s.MaxW;
        smokeActive = s.SmokeActive;
        s.QfS.CopyTo(qfS, 0);
        s.QfC.CopyTo(qfC, 0);
        s.HC.CopyTo(hC, 0);
        s.FireCols.CopyTo(fireCols, 0);
        fireColCount = s.FireCols.Length;
        blendKey = null;
        maskKey = null;
        Dynamics.Collocate(Grid, u, v, w, uc, vc, wc, Ui, Vi, Wi);
    }

    private static void RemoveMeanF64(double[] a)
    {
        double s = 0;
        for (int q = 0; q < a.Length; q++) s += a[q];
        double m = s / a.Length;
        for (int q = 0; q < a.Length; q++) a[q] = a[q] - m;
    }

    private static void MulInto(float[] @out, float[] a, float[] b)
    {
        for (int q = 0; q < @out.Length; q++) @out[q] = (float)(FsConv.D(a[q]) * FsConv.D(b[q]));
    }

    private static void SubInPlace(float[] a, float[] b)
    {
        for (int q = 0; q < a.Length; q++) a[q] = (float)(FsConv.D(a[q]) - FsConv.D(b[q]));
    }

    private static void AddInPlace(float[] a, float[] b)
    {
        for (int q = 0; q < a.Length; q++) a[q] = (float)(FsConv.D(a[q]) + FsConv.D(b[q]));
    }

    /// <summary>Implicit relaxation u ← (u + Δt·ν·u_bg)/(1 + Δt·ν).</summary>
    private static void Nudge(float[] f, float[] bg, float[] nu, double dt)
    {
        for (int q = 0; q < f.Length; q++)
        {
            double r = dt * FsConv.D(nu[q]);
            f[q] = (float)((FsConv.D(f[q]) + r * FsConv.D(bg[q])) / (1 + r));
        }
    }
}
