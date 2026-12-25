// src/atmosphere/diagnosticWind.ts: the fast tier, a mass-consistent wind without 3-D dynamics.
namespace Fs.Solver.Atmosphere;

using Terrain = Fs.Solver.Core.Terrain;

public sealed class DiagnosticWindCheckpoint
{
    public string Kind { get; set; } = "diagnosticWind";
    public required BaseCheckpoint Base { get; set; }
    public required double[] Psi { get; set; }
    public required float[] Up { get; set; }
    public required float[] Vp { get; set; }
    public required double LastPyro { get; set; }
    /// <summary>Plume-smoothed heat flux of the pyrogenic source (kW/m2, fire grid) and the time of its last update.</summary>
    public float[]? PyroSrc { get; set; }
    public double? PyroSrcT { get; set; }
}

public sealed class DiagnosticWind : AtmosBase
{
    readonly PyrogenicPotential _pyro;
    double _lastPyro = double.NegativeInfinity;
    readonly float[] _pyroSrc;
    double _pyroSrcT = double.NegativeInfinity;
    readonly double[] _tmp3 = new double[2];

    public DiagnosticWind(Terrain terrain, TerrainHiRes? hiRes, FuelMap fuel, TerrainFeatures features, QualityTier tier, double extent, WeatherSeries series, Rng rng, AtmosphereOptions? opts = null)
        : base(terrain, hiRes, fuel, features, tier, extent, series, rng, opts)
    {
        _pyro = new PyrogenicPotential(terrain.Grid);
        _pyroSrc = new float[terrain.Grid.Nx * terrain.Grid.Ny];
    }

    public override bool SpunUp => false;

    /// <summary>Night decoupling weight of a cell: 0 inside the cold pool of its valley, 1 at ridge level.</summary>
    double WNight(int k)
    {
        const double d = AtmosParams.NudgeNightDepth;
        double z = FsConv.D(Terrain.Elevation[k]);
        double zLow = Math.Min(Grid.ZP90 - d, z - FsConv.D(Derived.HeightAboveValley[k]) + Night.HInv);
        return Units.Smoothstep(zLow, zLow + d, z);
    }

    protected override (float[]? ResolvedU, float[]? ResolvedV) FireWindTier(float[] outU, float[] outV, float[] outBgU, float[] outBgV, float[] outIndU, float[] outIndV, FireWindContextExt ctx, double cf, float[]? resolvedU, float[]? resolvedV)
    {
        double sn = Night.Sn;
        float[] up = _pyro.Up;
        float[] vp = _pyro.Vp;
        double cp = cf; // c_p = c_f
        bool pyroOn = cp > 0 && FirePowerW > 0;
        byte[]? headMask = ctx.HeadMask;
        float[]? headDirX = ctx.HeadDirX, headDirY = ctx.HeadDirY;
        bool headGiven = headMask != null && headDirX != null && headDirY != null;
        bool headAlongOnly = AtmosParams.PyroHeadAlongOnly;
        bool alongOnly = headAlongOnly && headGiven;
        for (int k = 0; k < Nf; k++)
        {
            double bu = FsConv.D(outBgU[k]);
            double bv = FsConv.D(outBgV[k]);
            if (sn > 0)
            {
                double f = 1 - AtmosParams.NightDecouple * sn * (1 - WNight(k));
                bu *= f;
                bv *= f;
                outBgU[k] = (float)bu;
                outBgV[k] = (float)bv;
            }
            double iu = 0;
            double iv = 0;
            if (pyroOn)
            {
                iu = FsConv.D(up[k]);
                iv = FsConv.D(vp[k]);
                // Head correction: remove the component opposing the head (fallback: the wind direction).
                double ex, ey;
                bool isHead;
                if (headGiven)
                {
                    isHead = headMask![k] == 1;
                    ex = FsConv.D(headDirX![k]);
                    ey = FsConv.D(headDirY![k]);
                }
                else
                {
                    double sp = Math.Sqrt(bu * bu + bv * bv);
                    isHead = sp > AtmosParams.PyroHeadMinWind;
                    ex = sp > 0 ? bu / sp : 0;
                    ey = sp > 0 ? bv / sp : 0;
                }
                if (isHead)
                {
                    double d = iu * ex + iv * ey;
                    if (alongOnly)
                    {
                        // Head mask given: keep only the aiding component.
                        double a = d > 0 ? d : 0;
                        iu = a * ex;
                        iv = a * ey;
                    }
                    else if (d < 0)
                    {
                        iu -= d * ex;
                        iv -= d * ey;
                    }
                }
                iu *= cp;
                iv *= cp;
            }
            outIndU[k] = (float)iu;
            outIndV[k] = (float)iv;
            outU[k] = (float)(bu + iu);
            outV[k] = (float)(bv + iv);
        }
        return (null, null);
    }

    public override void AddFireHeat(GridSpec fireGrid, float[] heatKwM2, float[] crownShare)
    {
        CheckFireGrid(fireGrid);
        FireTotals(heatKwM2);
        // Pyrogenic potential every 60 s of simulated time, from the heat flux smoothed over the plume response time.
        float[] src = _pyroSrc;
        double dtPrev = SimTime - _pyroSrcT; // the step whose heat this is
        double w = dtPrev > 0 ? 1 - FsMath.Exp(-dtPrev / AtmosParams.PyroSourceTauS) : 0;
        if (w > 0)
            for (int k = 0; k < src.Length; k++) src[k] = (float)(FsConv.D(src[k]) + (FsConv.D(heatKwM2[k]) - FsConv.D(src[k])) * w);
        _pyroSrcT = SimTime;
        if (SimTime - _lastPyro >= AtmosParams.PyroIntervalS)
        {
            _pyro.Solve(src);
            _lastPyro = SimTime;
        }
    }

    public override void Step(double dt) => AccumulateHeating(dt);

    public override double MaxStableDt() => 10;

    protected override void WindAt(double x, double y, double zAgl, float[] @out) => SampleBg(x, y, zAgl, @out);

    /// <summary>Background wind (u, v, w) at a point (fire-terrain AGL), trilinear between columns and levels.</summary>
    void SampleBg(double x, double y, double zAgl, float[] @out)
    {
        AtmosGrid g = Grid;
        BgWind A = StampA.Bg!;
        BgWind B = StampB.Bg!;
        double a = Wgt;
        double zAsl = GroundAt(x, y) + Math.Max(0, zAgl);
        double fx = Units.Clamp((x - g.Grid.X0) / g.Dx, 0, g.Nx - 1);
        double fy = Units.Clamp((y - g.Grid.Y0) / g.Dx, 0, g.Ny - 1);
        int i0 = FsConv.ToInt32(Math.Min(Math.Floor(fx), Math.Max(0, g.Nx - 2)));
        int j0 = FsConv.ToInt32(Math.Min(Math.Floor(fy), Math.Max(0, g.Ny - 2)));
        double tx = fx - i0;
        double ty = fy - j0;
        double su = 0;
        double sv = 0;
        double sw = 0;
        int plane = g.Plane;
        double[] zc = g.ZetaC;
        for (int q = 0; q < 4; q++)
        {
            int c = (j0 + (q >> 1)) * g.Nx + i0 + (q & 1);
            double wq = ((q & 1) != 0 ? tx : 1 - tx) * ((q >> 1) != 0 ? ty : 1 - ty);
            if (wq == 0) continue;
            double zeta = (zAsl - g.Zs[c]) / g.J[c];
            if (zeta > g.Hp)
            {
                // Above the model top: grid-point profile, w = 0.
                Profile.ProfileWind(StampA.Profile, zAsl - StampA.Profile.Zgp, _tmp3);
                su += wq * _tmp3[0];
                sv += wq * _tmp3[1];
                continue;
            }
            double kf = 0;
            if (zeta >= zc[g.Nz - 1]) kf = g.Nz - 1;
            else if (zeta > zc[0])
            {
                int lo = 0;
                while (lo < g.Nz - 2 && zc[lo + 1] <= zeta) lo++;
                kf = lo + (zeta - zc[lo]) / (zc[lo + 1] - zc[lo]);
            }
            int k0 = FsConv.ToInt32(Math.Min(Math.Floor(kf), g.Nz - 2));
            double t = kf - k0;
            int o = k0 * plane + c;
            double LerpF(float[] f) => FsConv.D(f[o]) + (FsConv.D(f[o + plane]) - FsConv.D(f[o])) * t;
            su += wq * ((1 - a) * LerpF(A.Uc) + a * LerpF(B.Uc));
            sv += wq * ((1 - a) * LerpF(A.Vc) + a * LerpF(B.Vc));
            sw += wq * ((1 - a) * LerpF(A.Wc) + a * LerpF(B.Wc));
        }
        @out[0] = (float)su;
        @out[1] = (float)sv;
        @out[2] = (float)sw;
    }

    public override void Sample(double x, double y, double zAGL, float[] @out) => SampleBg(x, y, zAGL, @out);

    public override AtmosphereView View()
    {
        AtmosGrid g = Grid;
        Stamp A = StampA;
        Stamp B = StampB;
        double a = Wgt;
        var su = new float[g.Plane];
        var sv = new float[g.Plane];
        var th = new float[g.Plane];
        for (int c = 0; c < g.Plane; c++)
        {
            double z1 = g.ZetaC[0] * g.J[c];
            double ar = Profile.KappaLookup(A.Kappa!.Re, z1);
            double ai = Profile.KappaLookup(A.Kappa.Im, z1);
            double br = Profile.KappaLookup(B.Kappa!.Re, z1);
            double bi = Profile.KappaLookup(B.Kappa.Im, z1);
            double ua = FsConv.D(A.Bg!.Uc[c]);
            double va = FsConv.D(A.Bg.Vc[c]);
            double ub = FsConv.D(B.Bg!.Uc[c]);
            double vb = FsConv.D(B.Bg.Vc[c]);
            su[c] = (float)((1 - a) * (ar * ua - ai * va) + a * (br * ub - bi * vb));
            sv[c] = (float)((1 - a) * (ar * va + ai * ua) + a * (br * vb + bi * ub));
            th[c] = (float)(g.Zs[c] - g.ZMin);
        }
        // The diagnosed volume: the stamp pair's background blended in time, on the native levels.
        int n = g.Plane * g.Nz;
        var u = new float[n];
        var v = new float[n];
        var w = new float[n];
        float[] au = A.Bg!.Uc, av = A.Bg.Vc, aw = A.Bg.Wc;
        float[] bu = B.Bg!.Uc, bv = B.Bg.Vc, bw = B.Bg.Wc;
        for (int k = 0; k < n; k++)
        {
            u[k] = (float)((1 - a) * FsConv.D(au[k]) + a * FsConv.D(bu[k]));
            v[k] = (float)((1 - a) * FsConv.D(av[k]) + a * FsConv.D(bv[k]));
            w[k] = (float)((1 - a) * FsConv.D(aw[k]) + a * FsConv.D(bw[k]));
        }
        var levels = new float[g.Nz];
        for (int k = 0; k < g.Nz; k++) levels[k] = (float)g.ZetaC[k];
        float[] empty = [];
        return new AtmosphereView
        {
            Grid = g.Grid,
            Nz = g.Nz,
            Levels = levels,
            TerrainHeight = th,
            Layout = AirLayout.TerrainFollowing,
            Kind = AtmosphereViewKind.Diagnosed,
            TopM = g.Hp,
            BaseM = g.ZMin,
            SurfaceU = su,
            SurfaceV = sv,
            U = u,
            V = v,
            W = w,
            ThetaAnomaly = empty,
            Smoke = empty,
        };
    }

    /// <summary>The raw environment plus the cold-pool template (no resolved perturbation in the fast tier).</summary>
    protected override double ThetaAt(int c, double zAsl)
    {
        AtmosGrid g = Grid;
        double th = Profile.ThetaRaw(StampA.Profile, zAsl);
        double hav = zAsl - FsConv.D(g.ZFloor[c]);
        double hInv = Math.Max(1, Night.HInv);
        return hav < hInv ? th - Night.DTheta * (1 - Math.Max(0, hav) / hInv) : th;
    }

    public override AtmosDiagnostics Diagnostics()
    {
        PlumeResult? pl = Plume();
        return CommonDiagnostics(pl != null ? pl.MaxW : 0);
    }

    public override object Checkpoint() => new DiagnosticWindCheckpoint
    {
        Base = BaseCheckpoint(),
        Psi = (double[])_pyro.Psi.Clone(),
        Up = (float[])_pyro.Up.Clone(),
        Vp = (float[])_pyro.Vp.Clone(),
        LastPyro = _lastPyro,
        PyroSrc = (float[])_pyroSrc.Clone(),
        PyroSrcT = _pyroSrcT,
    };

    public override void Restore(object c)
    {
        if (c is not DiagnosticWindCheckpoint { Kind: "diagnosticWind" } x) throw new InvalidOperationException("DiagnosticWind.restore: not a DiagnosticWind checkpoint");
        BaseRestore(x.Base);
        x.Psi.CopyTo(_pyro.Psi, 0);
        x.Up.CopyTo(_pyro.Up, 0);
        x.Vp.CopyTo(_pyro.Vp, 0);
        _lastPyro = x.LastPyro;
        if (x.PyroSrc != null && x.PyroSrc.Length == _pyroSrc.Length) x.PyroSrc.CopyTo(_pyroSrc, 0);
        else Array.Clear(_pyroSrc);
        _pyroSrcT = x.PyroSrcT ?? double.NegativeInfinity;
    }
}
