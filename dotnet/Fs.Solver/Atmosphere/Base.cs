// src/atmosphere/base.ts: what the two atmospheres share (ambient stamps, surface heating, fire wind, diagnostics, checkpoints).
using System.Globalization;
using System.Numerics;
using Fs.Solver.Terrain;

namespace Fs.Solver.Atmosphere;

using Terrain = Fs.Solver.Core.Terrain;

public class AtmosphereOptions : AtmosGridOptions
{
    public double? Coupling { get; set; }
    public double? ScenarioStartMs { get; set; }
    public WindEdit[]? WindEdits { get; set; }
}

public sealed class FireWindContextExt : FireWindContext
{
    public double? Coupling { get; set; }
    public byte[]? HeadMask { get; set; }
    public float[]? HeadDirX { get; set; }
    public float[]? HeadDirY { get; set; }
}

public sealed class Stamp
{
    public required WeatherHour Hour { get; set; }
    public required BackgroundProfile Profile { get; set; }
    public BgWind? Bg { get; set; }
    public KappaTable? Kappa { get; set; }
    public float[]? FireBgU { get; set; }
    public float[]? FireBgV { get; set; }
    public float[]? FireKre { get; set; }
    public float[]? FireKim { get; set; }
}

public sealed class BaseCheckpointStamp
{
    public required WeatherHour Hour { get; set; }
    public double[]? Phi { get; set; }
}

public sealed class BaseCheckpoint
{
    public required BaseCheckpointStamp[] Seq { get; set; }
    public required double Time { get; set; }
    public required StableNightState Night { get; set; }
    public required double Kbdi { get; set; }
    public required double Cloud { get; set; }
    public required double SunElevation { get; set; }
    public required bool HeatingOn { get; set; }
    public required float[] QhFire { get; set; }
    public required double[] QhCol { get; set; }
    public required float[] SlopeS { get; set; }
    public required double QValley { get; set; }
    public required double HeatSinceSunrise { get; set; }
    public required bool LastSunUp { get; set; }
    public required double FirePowerW { get; set; }
    public required double BurningArea { get; set; }
    public required (double X, double Y, double Z) FireSrc { get; set; }
    public required float[] FireInfluence { get; set; }
    public required float[] SlopeFlow { get; set; }
    public required double URidgeMedian { get; set; }
    public required double Coupling { get; set; }
    public required double SimTime { get; set; }
    public required uint Rng { get; set; }
}

public abstract class AtmosBase : IAtmosphereLike
{
    public QualityTier Tier { get; }
    public AtmosGrid Grid { get; }
    protected readonly Terrain Terrain;
    protected readonly FuelMap Fuel;
    protected readonly TerrainFeatures Features;
    protected readonly TerrainDerived Derived;
    protected readonly WeatherSeries Series;
    protected readonly Rng Rng;
    protected readonly MassConsistentSolver Mc;
    protected List<ResolvedWindEdit> Edits = [];
    protected double Coupling;
    // stamps
    protected List<Stamp> Seq = [];
    protected int Seg;
    protected double Wgt;
    protected double Time = double.NaN;
    protected WeatherHour? HourNow;
    // fire-cell sampling stencil (static)
    protected readonly int Nf;
    protected readonly float[] ZRef;
    /// <summary>Horizontal bilinear stencil of every fire cell: 4 columns and weights.</summary>
    protected readonly int[] StC;
    protected readonly float[] StW;
    /// <summary>Trilinear stencil (8 flat centre indices and weights) of every fire cell's z_ref sample point.</summary>
    protected readonly int[] St8O;
    protected readonly float[] St8W;
    // surface heating
    protected StableNightState Night;
    protected double Kbdi;
    protected double Cloud;
    protected double SunElevation = -90;
    protected bool HeatingOn;
    protected readonly float[] QhFire;
    protected readonly double[] QhCol;
    protected readonly float[] Albedo;
    protected readonly float[] CosSlope;
    /// <summary>Downslope unit vector (east, north); 0 on flat cells.</summary>
    protected readonly float[] DownX;
    protected readonly float[] DownY;
    /// <summary>Slope-flow speed per cell (m/s): &gt; 0 upslope, &lt; 0 downslope.</summary>
    protected readonly float[] SlopeS;
    protected readonly int[] ValleyCols;
    protected double QValley;
    protected double HeatSinceSunrise;
    protected bool LastSunUp;
    // fire heat
    protected double FirePowerW;
    protected double BurningArea;
    protected double FireSrcZ;
    protected double FireSrcX;
    protected double FireSrcY;
    // fire-wind outputs and diagnostics
    protected readonly float[] FireInfluence;
    protected readonly float[] SlopeFlow;
    protected double URidgeMedian;
    protected readonly Dictionary<double, int[]> CrestCache = [];
    protected readonly float[] ScratchA;
    protected readonly float[] ScratchB;
    protected readonly float[] ScratchR;
    protected readonly float[] AirTScratch;
    /// <summary>Static ISA pressure ratio p(z_cell)/p(z_gp) per fire cell.</summary>
    protected readonly float[] PRatio;
    protected readonly double[] LevelZ;
    protected double SimTime;
    /// <summary>Last diagnostics: C-Haines used the 2 m values because 850 hPa lies below the grid-point surface.</summary>
    public bool CHainesSurface;

    readonly float[] _turbTmp = new float[3];
    double _sunCacheT = double.NaN;
    double _sunCacheEl = -90;
    int _medCol = -1;
    FireWindContextExt? _ctxCopy;

    protected AtmosBase(Terrain terrain, TerrainHiRes? hiRes, FuelMap fuel, TerrainFeatures features, QualityTier tier, double extent, WeatherSeries series, Rng rng, AtmosphereOptions? opts = null)
    {
        opts ??= new AtmosphereOptions();
        Tier = tier;
        Terrain = terrain;
        Fuel = fuel;
        Features = features;
        Series = series;
        Rng = rng;
        Derived = Analysis.TerrainDerived(terrain);
        Grid = AtmosGrid.BuildAtmosGrid(terrain, hiRes, fuel, tier, extent, opts);
        Mc = new MassConsistentSolver(Grid);
        Coupling = opts.Coupling ?? 1;
        double start = opts.ScenarioStartMs ?? (series.Hours.Length > 0 ? series.Hours[0].Time : 0);
        if (opts.WindEdits != null) Edits = [.. MassConsistent.ResolveWindEdits(opts.WindEdits, start)];
        NightTemplate tpl = series.NightTemplate ?? AtmosParams.DefaultNightTemplate;
        Night = new StableNightState { DTheta = 0, DThetaAtSunrise = 0, TSunrise = null, DThetaMax = tpl.DThetaMax, HInv = tpl.HInv, Gate = 0, TBreak = null, Sn = 0 };
        AtmosGrid g = Grid;
        GridSpec fg = terrain.Grid;
        Nf = fg.Nx * fg.Ny;
        int nf = Nf;
        LevelZ = (double[])g.ZetaC.Clone();
        ZRef = new float[nf];
        StC = new int[4 * nf];
        StW = new float[4 * nf];
        double[] zRefAsl = BuildStencil();
        (St8O, St8W) = VerticalStencil(zRefAsl);
        QhFire = new float[nf];
        QhCol = new double[g.Plane];
        Albedo = new float[nf];
        CosSlope = new float[nf];
        DownX = new float[nf];
        DownY = new float[nf];
        SlopeS = new float[nf];
        for (int k = 0; k < nf; k++)
        {
            int type = fuel.Type[k];
            Albedo[k] = (float)(type < AtmosParams.Albedo.Length ? AtmosParams.Albedo[type] : AtmosParams.AlbedoDefault);
            CosSlope[k] = (float)Math.Max(AtmosParams.MinCosSlope, FsMath.Cos(FsConv.D(terrain.SlopeDeg[k]) * Units.Deg));
            double asp = FsConv.D(terrain.AspectDeg[k]);
            if (double.IsFinite(asp))
            {
                DownX[k] = (float)FsMath.Sin(asp * Units.Deg);
                DownY[k] = (float)FsMath.Cos(asp * Units.Deg);
            }
        }
        var vc = new List<int>();
        for (int c = 0; c < g.Plane; c++)
            if (g.Zs[c] - FsConv.D(g.ZFloor[c]) < AtmosParams.ValleyColumnMaxHav) vc.Add(c);
        ValleyCols = [.. vc];
        FireInfluence = new float[nf];
        SlopeFlow = new float[nf];
        ScratchA = new float[nf];
        ScratchB = new float[nf];
        ScratchR = new float[nf];
        AirTScratch = new float[nf];
        PRatio = new float[nf];
        double pgp = Physics.PressureIsa(series.SourceElevation ?? g.ZMin);
        for (int k = 0; k < nf; k++) PRatio[k] = (float)(Physics.PressureIsa(FsConv.D(terrain.Elevation[k]) + 2) / pgp);
    }

    // Configuration extras (not in IAtmosphereLike).

    /// <summary>Replace the user wind edits; cached stamps are re-solved lazily.</summary>
    public void SetWindEdits(WindEdit[] edits, double scenarioStartMs)
    {
        Edits = [.. MassConsistent.ResolveWindEdits(edits, scenarioStartMs)];
        foreach (Stamp s in Seq)
        {
            s.Bg = null;
            s.Kappa = null;
            s.FireBgU = s.FireBgV = s.FireKre = s.FireKim = null;
        }
        if (double.IsFinite(Time)) SetTime(Time);
    }

    /// <summary>Update the stable-night state without touching the surface fluxes.</summary>
    public void SetNightState(StableNightState night)
    {
        StableNightState o = Night;
        // Negligible changes keep the current nudging and cold-pool fields.
        if (Math.Abs(night.DTheta - o.DTheta) < 0.02 && Math.Abs(night.Sn - o.Sn) < 0.005 && night.HInv == o.HInv) return;
        Night = night.Copy();
        OnHeatingChanged();
    }

    /// <summary>Coupling c_f used when the FireWindContext does not carry it.</summary>
    public void SetCoupling(double c) => Coupling = c;

    public virtual bool SpunUp => false;

    // Stamps and time.

    /// <summary>Number.prototype.toFixed, only as far as equality of two results needs it (ties go to the larger magnitude).</summary>
    static string ToFixedKey(double x, int digits)
    {
        if (!double.IsFinite(x)) return x.ToString(CultureInfo.InvariantCulture);
        if (Math.Abs(x) >= 1e21) return x.ToString("R", CultureInfo.InvariantCulture);
        long bits = BitConverter.DoubleToInt64Bits(Math.Abs(x));
        int exp = (int)(bits >> 52);
        long frac = bits & 0xFFFFFFFFFFFFFL;
        BigInteger m = exp == 0 ? frac : frac | (1L << 52);
        int e = (exp == 0 ? 1 : exp) - 1075;
        BigInteger n = m * BigInteger.Pow(10, digits);
        if (e >= 0) n <<= e;
        else n = (n + (BigInteger.One << (-e - 1))) >> -e;
        return (x < 0 ? "-" : "") + n.ToString(CultureInfo.InvariantCulture);
    }

    internal static string StampKey(WeatherHour w)
        => string.Create(CultureInfo.InvariantCulture, $"{(w.Time == 0 ? 0 : w.Time):R}|{ToFixedKey(w.WindSpeed10, 4)}|{ToFixedKey(w.WindDir10, 3)}|{ToFixedKey(w.Temperature, 3)}|{w.PressureLevels?.Length ?? 0}");

    public void SetAmbient(WeatherHour a, WeatherHour b)
    {
        var hours = new List<WeatherHour> { a };
        double dt = b.Time - a.Time;
        if (dt > AtmosParams.SubStampS * 1000 && Math.Abs(Units.AngleDiffDeg(a.WindDir10, b.WindDir10)) > AtmosParams.SubStampDirDeg)
        {
            double n = Math.Ceiling(dt / (AtmosParams.SubStampS * 1000));
            for (int q = 1; q < n; q++) hours.Add(WeatherInterp.InterpolateHour(a, b, q / n));
        }
        if (b.Time > a.Time) hours.Add(b);
        var old = new Dictionary<string, Stamp>(StringComparer.Ordinal);
        foreach (Stamp s in Seq) old[StampKey(s.Hour)] = s;
        var next = new List<Stamp>(hours.Count);
        foreach (WeatherHour h in hours) next.Add(old.TryGetValue(StampKey(h), out Stamp? s) ? s : MakeStamp(h));
        Seq = next;
        Seg = 0;
        Wgt = 0;
        SetTime(double.IsFinite(Time) ? Units.Clamp(Time, a.Time, Math.Max(a.Time, b.Time)) : a.Time);
    }

    protected Stamp MakeStamp(WeatherHour h) => new() { Hour = h, Profile = Profile.BuildProfile(h, Series, Grid.ZMin, Grid.Relief) };

    public void SetTime(double t)
    {
        Time = t;
        List<Stamp> s = Seq;
        if (s.Count == 0) return;
        int i = 0;
        while (i < s.Count - 2 && t >= s[i + 1].Hour.Time) i++;
        Seg = i;
        Stamp a = s[i];
        Stamp b = s[Math.Min(i + 1, s.Count - 1)];
        EnsureSolved(i);
        if (b != a) EnsureSolved(i + 1);
        double span = b.Hour.Time - a.Hour.Time;
        Wgt = span > 0 ? Units.Clamp((t - a.Hour.Time) / span, 0, 1) : 0;
        HourNow = b == a ? a.Hour : WeatherInterp.InterpolateHour(a.Hour, b.Hour, Wgt);
        OnTimeChanged();
    }

    protected void EnsureSolved(int i)
    {
        Stamp st = Seq[i];
        if (st.Bg != null) return;
        double[]? warm = null;
        if (i > 0)
        {
            EnsureSolved(i - 1);
            warm = Seq[i - 1].Bg!.Phi;
        }
        st.Bg = Mc.Solve(st.Profile, Edits, warm);
        DeriveStamp(st);
    }

    /// <summary>Per-stamp derived arrays: the kappa table, U_bg10 and kappa at the fire cells.</summary>
    protected void DeriveStamp(Stamp st)
    {
        BgWind bg = st.Bg!;
        st.Kappa = Profile.KappaTable(st.Profile, LevelZ);
        int nf = Nf;
        var fu = new float[nf];
        var fv = new float[nf];
        var kr = new float[nf];
        var ki = new float[nf];
        SampleFire(bg.Uc, bg.Vc, fu, fv);
        KappaTable tab = st.Kappa;
        for (int k = 0; k < nf; k++)
        {
            double z = FsConv.D(ZRef[k]);
            double re = Profile.KappaLookup(tab.Re, z);
            double im = Profile.KappaLookup(tab.Im, z);
            kr[k] = (float)re;
            ki[k] = (float)im;
            double u = FsConv.D(fu[k]);
            double v = FsConv.D(fv[k]);
            fu[k] = (float)(re * u - im * v);
            fv[k] = (float)(re * v + im * u);
        }
        st.FireBgU = fu;
        st.FireBgV = fv;
        st.FireKre = kr;
        st.FireKim = ki;
        OnStampDerived(st);
    }

    /// <summary>Subclass hook: per-stamp arrays.</summary>
    protected virtual void OnStampDerived(Stamp st) { }
    /// <summary>Subclass hook: the interpolation weight or pair changed.</summary>
    protected virtual void OnTimeChanged() { }

    protected Stamp StampA => Seq[Seg];
    protected Stamp StampB => Seq[Math.Min(Seg + 1, Seq.Count - 1)];
    /// <summary>Current interpolated ambient (grid-point weather at the set time).</summary>
    public WeatherHour Ambient => HourNow ?? Series.Hours[0];

    // Fire-cell stencil.

    /// <summary>Horizontal stencil and z_ref of every fire cell. Returns the sample heights (m ASL).</summary>
    double[] BuildStencil()
    {
        AtmosGrid g = Grid;
        GridSpec fg = Terrain.Grid;
        int nx = g.Nx, ny = g.Ny;
        double dx = g.Dx;
        float[]? hEff = Fuel.CanopyHeightEff;
        var zAslOut = new double[Nf];
        Span<int> cs = stackalloc int[4];
        Span<double> ws = stackalloc double[4];
        for (int j = 0; j < fg.Ny; j++)
        {
            double y = fg.Y0 + j * fg.CellSize;
            for (int i = 0; i < fg.Nx; i++)
            {
                int k = j * fg.Nx + i;
                double x = fg.X0 + i * fg.CellSize;
                double fx = Units.Clamp((x - g.Grid.X0) / dx, 0, nx - 1);
                double fy = Units.Clamp((y - g.Grid.Y0) / dx, 0, ny - 1);
                int i0 = FsConv.ToInt32(Math.Min(Math.Floor(fx), Math.Max(0, nx - 2)));
                int j0 = FsConv.ToInt32(Math.Min(Math.Floor(fy), Math.Max(0, ny - 2)));
                double tx = fx - i0;
                double ty = fy - j0;
                int c00 = j0 * nx + i0;
                cs[0] = c00;
                cs[1] = nx > 1 ? c00 + 1 : c00;
                cs[2] = ny > 1 ? c00 + nx : c00;
                cs[3] = nx > 1 && ny > 1 ? c00 + nx + 1 : c00;
                ws[0] = (1 - tx) * (1 - ty);
                ws[1] = tx * (1 - ty);
                ws[2] = (1 - tx) * ty;
                ws[3] = tx * ty;
                double zsA = 0;
                double Jb = 0;
                for (int q = 0; q < 4; q++)
                {
                    zsA += ws[q] * g.Zs[cs[q]];
                    Jb += ws[q] * g.J[cs[q]];
                    StC[4 * k + q] = cs[q];
                    StW[4 * k + q] = (float)ws[q];
                }
                double hO = hEff != null ? hEff[k] : Fuel.CanopyHeight[k];
                if (!double.IsFinite(hO)) hO = 0;
                double z1 = g.ZetaC[0] * Jb;
                double zRef = Math.Max(Math.Max(AtmosParams.ZRefMin, hO + AtmosParams.ZRefCanopyAdd), g.ZetaF[1] * Jb);
                ZRef[k] = (float)zRef;
                zAslOut[k] = Math.Max(FsConv.D(Terrain.Elevation[k]) + zRef, zsA + z1);
            }
        }
        return zAslOut;
    }

    /// <summary>Trilinear stencil of one height per fire cell (m ASL): 8 flat centre indices and weights per cell.</summary>
    protected (int[] C, float[] W) VerticalStencil(double[] zAsl)
    {
        AtmosGrid g = Grid;
        int nf = Nf;
        var o8 = new int[8 * nf];
        var w8 = new float[8 * nf];
        for (int k = 0; k < nf; k++)
        {
            for (int q = 0; q < 4; q++)
            {
                int c = StC[4 * k + q];
                double w = FsConv.D(StW[4 * k + q]);
                double kf = AtmosGrid.LevelFrac(g, c, zAsl[k] - g.Zs[c]);
                int k0 = g.Nz > 1 ? FsConv.ToInt32(Math.Min(Math.Floor(kf), g.Nz - 2)) : 0;
                double t = g.Nz > 1 ? kf - k0 : 0;
                o8[8 * k + 2 * q] = k0 * g.Plane + c;
                w8[8 * k + 2 * q] = (float)(w * (1 - t));
                o8[8 * k + 2 * q + 1] = (g.Nz > 1 ? k0 + 1 : k0) * g.Plane + c;
                w8[8 * k + 2 * q + 1] = (float)(w * t);
            }
        }
        return (o8, w8);
    }

    protected (int[] C, float[] W) VerticalStencil(float[] zAsl)
    {
        var z = new double[zAsl.Length];
        for (int k = 0; k < z.Length; k++) z[k] = FsConv.D(zAsl[k]);
        return VerticalStencil(z);
    }

    /// <summary>Sample two centre fields at every fire cell through an 8-point stencil (default: the z_ref stencil).</summary>
    protected void SampleFire(float[] fu, float[] fv, float[] outU, float[] outV, int[]? o8 = null, float[]? w8 = null)
    {
        o8 ??= St8O;
        w8 ??= St8W;
        int nf = Nf;
        for (int k = 0; k < nf; k++)
        {
            int b = 8 * k;
            double w = FsConv.D(w8[b]);
            int o = o8[b];
            double su = w * FsConv.D(fu[o]);
            double sv = w * FsConv.D(fv[o]);
            for (int q = 1; q < 8; q++)
            {
                w = FsConv.D(w8[b + q]);
                o = o8[b + q];
                su += w * FsConv.D(fu[o]);
                sv += w * FsConv.D(fv[o]);
            }
            outU[k] = (float)su;
            outV[k] = (float)sv;
        }
    }

    /// <summary>Sample one centre field at every fire cell through an 8-point stencil.</summary>
    protected void SampleFire1(float[] f, float[] @out, int[] o8, float[] w8)
    {
        int nf = Nf;
        for (int k = 0; k < nf; k++)
        {
            int b = 8 * k;
            @out[k] = (float)(
                FsConv.D(w8[b]) * FsConv.D(f[o8[b]]) +
                FsConv.D(w8[b + 1]) * FsConv.D(f[o8[b + 1]]) +
                FsConv.D(w8[b + 2]) * FsConv.D(f[o8[b + 2]]) +
                FsConv.D(w8[b + 3]) * FsConv.D(f[o8[b + 3]]) +
                FsConv.D(w8[b + 4]) * FsConv.D(f[o8[b + 4]]) +
                FsConv.D(w8[b + 5]) * FsConv.D(f[o8[b + 5]]) +
                FsConv.D(w8[b + 6]) * FsConv.D(f[o8[b + 6]]) +
                FsConv.D(w8[b + 7]) * FsConv.D(f[o8[b + 7]]));
        }
    }

    // Surface heating.

    public void SetSurfaceHeating(InsolationResult sun, WeatherHour w, double kbdi, StableNightState night)
    {
        HeatingOn = true;
        Night = night.Copy();
        Kbdi = kbdi;
        Cloud = w.CloudCover is double cc && double.IsFinite(cc) ? Units.Clamp(cc / 100, 0, 1) : 0;
        SunElevation = sun.SunElevation;
        bool up = sun.SunElevation > 0;
        if (up && !LastSunUp) HeatSinceSunrise = 0;
        LastSunUp = up;
        float[] airT = AirTScratch;
        TemplateAirT(w, airT);
        AtmosGrid g = Grid;
        int nf = Nf;
        float[] qsw = sun.Total;
        Array.Clear(QhCol);
        for (int k = 0; k < nf; k++)
        {
            double sw = FsConv.D(qsw[k]);
            double q = Surface.SensibleHeatFlux(sw > 0 ? sw : 0, FsConv.D(Albedo[k]), FsConv.D(airT[k]) + 273.15, Cloud, double.IsFinite(kbdi) ? kbdi : 0);
            QhFire[k] = (float)q;
            QhCol[g.ColOfFire[k]] += q / FsConv.D(CosSlope[k]);
        }
        for (int c = 0; c < g.Plane; c++) QhCol[c] = g.FireCount[c] > 0 ? QhCol[c] / g.FireCount[c] : 0;
        UpdateSlopeFlowSpeeds(airT);
        double qv = 0;
        for (int q = 0; q < ValleyCols.Length; q++) qv += QhCol[ValleyCols[q]];
        QValley = ValleyCols.Length != 0 ? qv / ValleyCols.Length : 0;
        OnHeatingChanged();
    }

    /// <summary>Hydraulic slope-flow speed per cell from the current Q_h; flat cells get 0.</summary>
    void UpdateSlopeFlowSpeeds(float[] airT)
    {
        TerrainFeatures f = Features;
        float[] slope = Terrain.SlopeDeg;
        double pSfc = Seq.Count > 0 ? StampA.Profile.PSfc : Physics.PressureIsa(Series.SourceElevation ?? Grid.ZMin);
        for (int k = 0; k < Nf; k++)
        {
            double qh = FsConv.D(QhFire[k]);
            double S = 0;
            if (qh != 0 && (DownX[k] != 0 || DownY[k] != 0))
            {
                double tK = FsConv.D(airT[k]) + 273.15;
                double rho = Physics.AirDensity(FsConv.D(airT[k]), pSfc * FsConv.D(PRatio[k]));
                if (qh > 0) S = Surface.AnabaticSpeed(qh, FsConv.D(f.ValleyDrop[k]), rho, tK);
                else
                {
                    double dzd = FsConv.D(f.CrestRise[k]);
                    double L = FsConv.D(f.CrestDist[k]);
                    double sinA = Math.Min(L > 0 ? dzd / L : 0, FsMath.Sin(FsConv.D(slope[k]) * Units.Deg));
                    S = -Surface.KatabaticSpeed(qh, dzd, L, sinA, rho, tK);
                }
            }
            SlopeS[k] = (float)(double.IsFinite(S) ? S : 0);
        }
    }

    /// <summary>Integrate the valley-column heating since sunrise; called by Step.</summary>
    protected void AccumulateHeating(double dt)
    {
        SimTime += dt;
        if (HeatingOn && SunElevation > 0 && QValley > 0) HeatSinceSunrise += QValley * dt;
    }

    /// <summary>Subclass hook after the night state or the fluxes changed.</summary>
    protected virtual void OnHeatingChanged() { }

    /// <summary>Near-surface air temperature template (deg C) at every fire cell for a weather hour.</summary>
    protected void TemplateAirT(WeatherHour w, float[] @out)
    {
        double zs = Series.SourceElevation ?? Grid.ZMin;
        double relief = Terrain.MaxElevation - Terrain.MinElevation;
        double sunEl = HeatingOn ? SunElevation : Solar.SolarPosition(w.Time, Series.Location.Lat, Series.Location.Lon).Elevation;
        double blh = w.BoundaryLayerHeight is double h0 && h0 > 0 ? h0 : AtmosParams.DefaultMixedLayer;
        double gamma = 6.5 + 3.3 * Units.Smoothstep(5, 15, sunEl) * Units.Smoothstep(0.75 * relief, 1.25 * relief, blh);
        double dTh = Night.DTheta;
        double hInv = Math.Max(1, Night.HInv);
        float[] hav = Derived.HeightAboveValley;
        float[] z = Terrain.Elevation;
        double Ts = w.Temperature;
        // The isothermal shift z to z_inv is weighted by the stable-night strength, so the pool fades out continuously.
        double sn = Math.Min(1, Math.Max(0, dTh) / Physics.StableNightParams.SnScaleK);
        for (int k = 0; k < Nf; k++)
        {
            double h = Math.Max(0, FsConv.D(hav[k]));
            if (dTh > 0 && h < hInv)
            {
                double zq = FsConv.D(z[k]) + sn * (hInv - h);
                @out[k] = (float)(Ts - (gamma * (zq - zs)) / 1000 - dTh * (1 - h / hInv));
            }
            else @out[k] = (float)(Ts - (gamma * (FsConv.D(z[k]) - zs)) / 1000);
        }
    }

    public void AirAt(GridSpec fireGrid, float[] outT, float[] outRho)
    {
        CheckFireGrid(fireGrid);
        WeatherHour w = Ambient;
        TemplateAirT(w, outT);
        AddAirAnomaly(outT);
        double c = (StampA.Profile.PSfc * 100) / Physics.RD;
        float[] pr = PRatio;
        for (int k = 0; k < Nf; k++) outRho[k] = (float)((c * FsConv.D(pr[k])) / (FsConv.D(outT[k]) + 273.15));
    }

    /// <summary>The 3-D tiers add the resolved anomaly (deg C, in place).</summary>
    protected virtual void AddAirAnomaly(float[] outT) { }

    // Wind for the fire.

    protected void CheckFireGrid(GridSpec fg)
    {
        if (fg.Nx * fg.Ny != Nf) throw new InvalidOperationException("atmosphere: fire grid does not match the terrain grid");
    }

    /// <summary>U_bg10 at every fire cell for the current time (linear combination of the stamp pair).</summary>
    protected void BlendBgFire(float[] outU, float[] outV)
    {
        Stamp A = StampA;
        Stamp B = StampB;
        double a = Wgt;
        float[] au = A.FireBgU!, av = A.FireBgV!, bu = B.FireBgU!, bv = B.FireBgV!;
        for (int k = 0; k < Nf; k++)
        {
            outU[k] = (float)(FsConv.D(au[k]) + (FsConv.D(bu[k]) - FsConv.D(au[k])) * a);
            outV[k] = (float)(FsConv.D(av[k]) + (FsConv.D(bv[k]) - FsConv.D(av[k])) * a);
        }
    }

    /// <summary>The crest cell of every fire cell for the 22.5 degree sector of a wind direction (cached).</summary>
    protected int[] CrestCells(double windFromDeg)
    {
        double sector = ((FsConv.Round(windFromDeg / 22.5) % 16) + 16) % 16;
        if (!CrestCache.TryGetValue(sector, out int[]? arr))
        {
            arr = new int[Nf];
            double dir = sector * 22.5;
            for (int k = 0; k < Nf; k++) arr[k] = Features.Crest(k, dir)?.KCrest ?? -1;
            CrestCache[sector] = arr;
        }
        return arr;
    }

    /// <summary>Tier part: write U_fire and U_fireInd given U_bg10 (in outBg, which it may modify).</summary>
    protected abstract (float[]? ResolvedU, float[]? ResolvedV) FireWindTier(float[] outU, float[] outV, float[] outBgU, float[] outBgV, float[] outIndU, float[] outIndV, FireWindContextExt ctx, double cf, float[]? resolvedU, float[]? resolvedV);

    /// <summary>A context without the extras is copied into one that has none of them set.</summary>
    FireWindContextExt Extended(FireWindContext c)
    {
        if (c is FireWindContextExt e) return e;
        FireWindContextExt x = _ctxCopy ??= new FireWindContextExt { Sep = c.Sep, FrontDist = c.FrontDist, FirePowerW = 0, PlumeTopAGL = 0, SlopeFlowOn = false, Time = 0 };
        x.Sep = c.Sep;
        x.FrontDist = c.FrontDist;
        x.FirePowerW = c.FirePowerW;
        x.PlumeTopAGL = c.PlumeTopAGL;
        x.SlopeFlowOn = c.SlopeFlowOn;
        x.Time = c.Time;
        return x;
    }

    public void SurfaceWindForFire(GridSpec fireGrid, float[] outU, float[] outV, float[] outBgU, float[] outBgV, float[] outIndU, float[] outIndV, float[] outRidge, FireWindContext ctx)
    {
        CheckFireGrid(fireGrid);
        FireWindContextExt cx = Extended(ctx);
        int nf = Nf;
        double cf = cx.Coupling ?? Coupling;
        BlendBgFire(outBgU, outBgV);
        // Ridge wind: |U_bg10| at the crest cell; median over ridge cells.
        int[] crest = CrestCells(Ambient.WindDir10);
        float[] ridgeSp = ScratchR;
        int nr = 0;
        byte[] ridge = Features.Ridge;
        float nan = BitConverter.Int32BitsToSingle(0x7FC00000); // the NaN that JavaScript stores
        for (int k = 0; k < nf; k++)
        {
            int kc = crest[k];
            if (kc >= 0)
            {
                double a = FsConv.D(outBgU[kc]);
                double b = FsConv.D(outBgV[kc]);
                outRidge[k] = (float)Math.Sqrt(a * a + b * b);
            }
            else outRidge[k] = nan;
            if (ridge[k] != 0)
            {
                double a = FsConv.D(outBgU[k]);
                double b = FsConv.D(outBgV[k]);
                ridgeSp[nr++] = (float)Math.Sqrt(a * a + b * b);
            }
        }
        if (nr == 0)
        {
            for (int k = 0; k < nf; k++)
            {
                double a = FsConv.D(outBgU[k]);
                double b = FsConv.D(outBgV[k]);
                ridgeSp[nr++] = (float)Math.Sqrt(a * a + b * b);
            }
        }
        URidgeMedian = Median(ridgeSp, nr);
        // Fire-influence mask.
        double zPlume = double.IsFinite(cx.PlumeTopAGL) && cx.PlumeTopAGL > 0 ? cx.PlumeTopAGL : AtmosParams.PlumeTopDefault;
        double mfScale = Math.Max(2 * zPlume, AtmosParams.FireMaskMin);
        bool fireOn = cx.FirePowerW > 0 && cx.FrontDist != null;
        float[] mfA = FireInfluence;
        if (!fireOn) Array.Clear(mfA);
        else
        {
            float[] fd = cx.FrontDist!;
            double inv = 1 / mfScale;
            for (int k = 0; k < nf; k++)
            {
                double m = 1 - FsConv.D(fd[k]) * inv; // NaN or infinite distance gives 0
                mfA[k] = (float)(m > 0 ? (m < 1 ? m : 1) : 0);
            }
        }
        var (ru, rv) = FireWindTier(outU, outV, outBgU, outBgV, outIndU, outIndV, cx, cf, null, null);
        // Sub-grid slope-flow top-up, added to the fire wind and the background.
        bool slopeOn = cx.SlopeFlowOn && HeatingOn;
        double fade = slopeOn ? 1 - Units.Smoothstep(AtmosParams.SlopeFade0, AtmosParams.SlopeFade1, URidgeMedian) : 0;
        float[] S = SlopeS;
        float[] dxA = DownX;
        float[] dyA = DownY;
        float[] sf = SlopeFlow;
        const double cap = AtmosParams.SlopeFlowCap;
        const double off = AtmosParams.AnabaticOffset;
        for (int k = 0; k < nf; k++)
        {
            double sTop = 0;
            double sk = FsConv.D(S[k]);
            if (fade > 0 && sk != 0)
            {
                bool up = sk > 0;
                double sgn = up ? -1 : 1; // flow direction along the downslope vector
                double ex = sgn * FsConv.D(dxA[k]);
                double ey = sgn * FsConv.D(dyA[k]);
                double along = ru != null ? FsConv.D(ru[k]) * ex + FsConv.D(rv![k]) * ey : 0;
                sTop = Math.Min(cap, Math.Max(0, (up ? sk : -sk) - along)) * fade;
                double add = up ? Math.Max(0, sTop - off) : sTop;
                if (add > 0)
                {
                    double du = ex * add;
                    double dv = ey * add;
                    outU[k] = (float)(FsConv.D(outU[k]) + du);
                    outV[k] = (float)(FsConv.D(outV[k]) + dv);
                    outBgU[k] = (float)(FsConv.D(outBgU[k]) + du);
                    outBgV[k] = (float)(FsConv.D(outBgV[k]) + dv);
                }
            }
            sf[k] = (float)sTop;
        }
        // Lee-separation blend: U = (1 - s) U + s 0.3 U_ridge towards upslope (flat cells: no blend).
        float[] sep = cx.Sep;
        if (sep != null)
        {
            for (int k = 0; k < nf; k++)
            {
                double s = FsConv.D(sep[k]);
                if (!(s > 0)) continue;
                double ur = FsConv.D(outRidge[k]);
                if (!double.IsFinite(ur) || (dxA[k] == 0 && dyA[k] == 0)) continue;
                double e = AtmosParams.LeeEddyFraction * ur;
                outU[k] = (float)((1 - s) * FsConv.D(outU[k]) - s * FsConv.D(dxA[k]) * e);
                outV[k] = (float)((1 - s) * FsConv.D(outV[k]) - s * FsConv.D(dyA[k]) * e);
            }
        }
    }

    /// <summary>Median of the first n entries (in-place quickselect; the array is scratch).</summary>
    internal static double Median(float[] a, int n)
    {
        if (n <= 0) return 0;
        if (n % 2 != 0) return Select(a, n, (n - 1) >> 1);
        double hiV = Select(a, n, n >> 1);
        double loV = double.NegativeInfinity;
        for (int q = 0; q < n >> 1; q++)
            if (FsConv.D(a[q]) > loV) loV = FsConv.D(a[q]);
        return 0.5 * (loV + hiV);
    }

    static double Select(float[] a, int n, int kth)
    {
        int lo = 0;
        int hi = n - 1;
        while (lo < hi)
        {
            float pivot = a[(lo + hi) >> 1];
            int i = lo;
            int j = hi;
            while (i <= j)
            {
                while (a[i] < pivot) i++;
                while (a[j] > pivot) j--;
                if (i <= j)
                {
                    (a[i], a[j]) = (a[j], a[i]);
                    i++;
                    j--;
                }
            }
            if (kth <= j) hi = j;
            else if (kth >= i) lo = i;
            else return FsConv.D(a[kth]);
        }
        return FsConv.D(a[kth]);
    }

    // Fire heat bookkeeping.

    /// <summary>Accumulate the fire power, the burning area and the heat-weighted source point.</summary>
    protected void FireTotals(float[] heatKwM2)
    {
        GridSpec fg = Terrain.Grid;
        double a = fg.CellSize * fg.CellSize;
        double P = 0;
        double A = 0;
        double sx = 0;
        double sy = 0;
        double sz = 0;
        for (int k = 0; k < Nf; k++)
        {
            double q = FsConv.D(heatKwM2[k]);
            if (!(q > 0)) continue;
            int i = k % fg.Nx;
            int j = (k - i) / fg.Nx;
            double wq = q * a * 1000;
            P += wq;
            A += a;
            sx += wq * (fg.X0 + i * fg.CellSize);
            sy += wq * (fg.Y0 + j * fg.CellSize);
            sz += wq * FsConv.D(Terrain.Elevation[k]);
        }
        FirePowerW = P;
        BurningArea = A;
        if (P > 0)
        {
            FireSrcX = sx / P;
            FireSrcY = sy / P;
            FireSrcZ = sz / P;
        }
    }

    // Turbulence (similarity inputs).

    /// <summary>Physical wind (u, v) at a height AGL at (x, y); per tier.</summary>
    protected abstract void WindAt(double x, double y, double zAgl, float[] @out);

    public void SampleTurb(double x, double y, double zAGL, float[] @out)
    {
        AtmosGrid g = Grid;
        WeatherHour w = Ambient;
        bool day = SunNow() > AtmosParams.DaySunDeg;
        double zi = day ? (w.BoundaryLayerHeight is double h && h > 0 ? h : AtmosParams.DefaultMixedLayer) : AtmosParams.NightZi;
        int c = ColumnAt(x, y);
        double qh = HeatingOn ? QhCol[c] : 0;
        double tK = w.Temperature + 273.15;
        const double rho = AtmosParams.RhoRef;
        double wStar = qh > 0 ? FsMath.Cbrt(((Physics.G / tK) * (qh / (rho * Physics.CP))) * zi) : 0;
        double z0 = FsConv.D(g.Z0[c]);
        double d = FsConv.D(g.Disp[c]);
        double zr = Math.Max(AtmosParams.ZRefMin, d + 10 * z0);
        WindAt(x, y, zr, _turbTmp);
        double U = FsMath.Hypot(FsConv.D(_turbTmp[0]), FsConv.D(_turbTmp[1]));
        double uStar = (Physics.KappaVk * U) / FsMath.Log(Math.Max(1.01, (zr - d) / z0));
        @out[0] = (float)zi;
        @out[1] = (float)wStar;
        @out[2] = (float)uStar;
    }

    /// <summary>Sun elevation (deg): the last heating's, or from the ambient time when heating was never set.</summary>
    protected double SunNow()
    {
        if (HeatingOn) return SunElevation;
        double t = Ambient.Time;
        if (t != _sunCacheT)
        {
            _sunCacheT = t;
            _sunCacheEl = Solar.SolarPosition(t, Series.Location.Lat, Series.Location.Lon).Elevation;
        }
        return _sunCacheEl;
    }

    /// <summary>Nearest atmosphere column of a local point.</summary>
    protected int ColumnAt(double x, double y)
    {
        AtmosGrid g = Grid;
        double i = Units.Clamp(FsConv.Round((x - g.Grid.X0) / g.Dx), 0, g.Nx - 1);
        double j = Units.Clamp(FsConv.Round((y - g.Grid.Y0) / g.Dx), 0, g.Ny - 1);
        return FsConv.ToInt32(j * g.Nx + i);
    }

    /// <summary>Fire-grid terrain elevation at a point (bilinear).</summary>
    protected double GroundAt(double x, double y) => Core.Grid.SampleBilinear(Terrain.Grid, Terrain.Elevation, x, y);

    // Diagnostics, common part.

    /// <summary>Potential temperature at z ASL in column c (per tier).</summary>
    protected abstract double ThetaAt(int c, double zAsl);

    protected PlumeResult? Plume()
    {
        if (!(FirePowerW > 0)) return null;
        BackgroundProfile p = StampA.Profile;
        double tK = Ambient.Temperature + 273.15;
        double rho = Physics.AirDensity(Ambient.Temperature, Profile.PressureAt(p, FireSrcZ));
        return global::Fs.Solver.Atmosphere.Plume.PlumeColumn(p, FirePowerW, BurningArea, FireSrcZ, rho, tK);
    }

    protected AtmosDiagnostics CommonDiagnostics(double maxUpdraft)
    {
        Stamp A = StampA;
        BackgroundProfile p = A.Profile;
        WeatherHour w = Ambient;
        UpperAirSource upper = p.Source;
        // C-Haines from the pressure levels (model or preset only); 2 m values where 850 hPa lies below the surface.
        double? ch = null;
        CHainesSurface = false;
        if (!p.Synthetic && (upper == UpperAirSource.Model || upper == UpperAirSource.Preset))
        {
            PressureLevelData[] lv = w.PressureLevels ?? [];
            PressureLevelData? l850 = Array.Find(lv, l => l.HPa == 850);
            PressureLevelData? l700 = Array.Find(lv, l => l.HPa == 700);
            if (l700 != null)
            {
                bool below = l850 == null || !double.IsFinite(l850.Height) || l850.Height < p.Zgp;
                CHainesSurface = below;
                double t850 = below ? w.Temperature : l850!.Temperature;
                double td850 = below
                    ? (w.DewPoint ?? Physics.DewPointC(w.Temperature, w.RelativeHumidity))
                    : (l850!.DewPoint ?? Physics.DewPointC(l850.Temperature, l850.RelativeHumidity));
                double v = global::Fs.Solver.Atmosphere.Plume.CHaines(t850, l700.Temperature, td850).Ch;
                ch = double.IsFinite(v) ? v : null;
            }
        }
        // Inversion over valley columns.
        double dThetaMax = 0;
        double topASL = double.NaN;
        for (int q = 0; q < ValleyCols.Length; q++)
        {
            int c = ValleyCols[q];
            double zf = FsConv.D(Grid.ZFloor[c]);
            double d = ThetaAt(c, zf + 300) - ThetaAt(c, zf + 10);
            if (d > dThetaMax)
            {
                dThetaMax = d;
                topASL = zf + Night.HInv;
            }
        }
        bool present = dThetaMax >= AtmosParams.InversionPresentK;
        // Break time: heat deficit against the heating since sunrise, extrapolated with the current flux.
        double? breakEta = null;
        if (present && SunElevation > 0 && QValley > 0)
        {
            double deficit = 0;
            int nc = 0;
            for (int q = 0; q < ValleyCols.Length; q++)
            {
                int c = ValleyCols[q];
                double zf = FsConv.D(Grid.ZFloor[c]);
                double top = zf + Math.Max(Night.HInv, AtmosParams.BreakMinDepth);
                double thTop = ThetaAt(c, top);
                double s = 0;
                for (double z = zf + 5; z < top; z += 10) s += Math.Max(0, thTop - ThetaAt(c, z)) * 10;
                deficit += Physics.CP * AtmosParams.RhoRef * s;
                nc++;
            }
            deficit /= Math.Max(1, nc);
            breakEta = Math.Max(0, (deficit - HeatSinceSunrise) / QValley);
        }
        // Mixed layer (parcel method on the median-elevation column).
        int cMed = MedianColumn();
        double zs = Grid.Zs[cMed];
        double th0 = ThetaAt(cMed, zs + Grid.ZetaC[0] * Grid.J[cMed]);
        double mlTop = 0;
        for (double z = 20; z < Grid.Hp; z += 20)
        {
            if (ThetaAt(cMed, zs + z) > th0 + AtmosParams.MixedLayerParcelK) break;
            mlTop = z;
        }
        PlumeResult? pl = Plume();
        // Briggs cross-check height when the 1-D plume is not available.
        double plumeTop = double.NaN;
        double lcl = double.NaN;
        if (pl != null)
        {
            plumeTop = pl.TopASL;
            lcl = pl.LclASL;
            if (!double.IsFinite(plumeTop))
            {
                double U = FsMath.Hypot(w.WindSpeed10, 0);
                var b = global::Fs.Solver.Atmosphere.Plume.BriggsRise(AtmosParams.ChiC * FirePowerW, U, p.NSquared, AtmosParams.RhoRef, w.Temperature + 273.15);
                plumeTop = FireSrcZ + b.Rise;
            }
        }
        double? pft = null;
        bool pftEnabled = AtmosParams.PftEnabled;
        if (pftEnabled && pl != null && !p.Synthetic && (upper == UpperAirSource.Model || upper == UpperAirSource.Preset))
        {
            var r = global::Fs.Solver.Atmosphere.Plume.PyroFirepowerThreshold(p, pl, FireSrcZ);
            pft = r is { } x && double.IsFinite(x.Pft) ? x.Pft : null;
        }
        return new AtmosDiagnostics
        {
            SpunUp = SpunUp,
            Synthetic = p.Synthetic,
            UpperAirSource = upper,
            Inversion = new Inversion { Present = present, DTheta = dThetaMax, TopASL = present ? topASL : double.NaN, MixedLayerTopAGL = mlTop, BreakEta = breakEta },
            CHaines = ch,
            Pft = pft,
            FrH = p.Froude,
            NSquared = p.NSquared,
            PlumeTopASL = plumeTop,
            PlumeLclASL = lcl,
            FirePowerMW = FirePowerW / 1e6,
            MaxUpdraft = maxUpdraft,
            URidgeMedian = URidgeMedian,
            FireInfluence = FireInfluence,
            HeatFlux = QhFire,
            SlopeFlow = SlopeFlow,
            Kappa = KappaNow(AtmosParams.ZRefMin),
        };
    }

    /// <summary>Kappa magnitude interpolated in time between the stamp pair.</summary>
    protected double KappaNow(double z)
    {
        if (Seq.Count == 0) return 1;
        KappaTable? a = StampA.Kappa;
        KappaTable? b = StampB.Kappa;
        if (a == null || b == null) return 1;
        return Profile.KappaLookup(a.Mag, z) * (1 - Wgt) + Profile.KappaLookup(b.Mag, z) * Wgt;
    }

    int MedianColumn()
    {
        if (_medCol >= 0) return _medCol;
        AtmosGrid g = Grid;
        int[] idx = [.. Enumerable.Range(0, g.Plane).OrderBy(c => g.Zs[c])]; // a stable sort, as in the TypeScript
        _medCol = idx[idx.Length >> 1];
        return _medCol;
    }

    // Checkpoint helpers.

    protected BaseCheckpoint BaseCheckpoint()
    {
        var seq = new BaseCheckpointStamp[Seq.Count];
        for (int i = 0; i < seq.Length; i++) seq[i] = new BaseCheckpointStamp { Hour = Seq[i].Hour, Phi = (double[]?)Seq[i].Bg?.Phi.Clone() };
        return new BaseCheckpoint
        {
            Seq = seq,
            Time = Time,
            Night = Night.Copy(),
            Kbdi = Kbdi,
            Cloud = Cloud,
            SunElevation = SunElevation,
            HeatingOn = HeatingOn,
            QhFire = (float[])QhFire.Clone(),
            QhCol = (double[])QhCol.Clone(),
            SlopeS = (float[])SlopeS.Clone(),
            QValley = QValley,
            HeatSinceSunrise = HeatSinceSunrise,
            LastSunUp = LastSunUp,
            FirePowerW = FirePowerW,
            BurningArea = BurningArea,
            FireSrc = (FireSrcX, FireSrcY, FireSrcZ),
            FireInfluence = (float[])FireInfluence.Clone(),
            SlopeFlow = (float[])SlopeFlow.Clone(),
            URidgeMedian = URidgeMedian,
            Coupling = Coupling,
            SimTime = SimTime,
            Rng = Rng.State,
        };
    }

    protected void BaseRestore(BaseCheckpoint c)
    {
        var seq = new List<Stamp>(c.Seq.Length);
        foreach (BaseCheckpointStamp s in c.Seq)
        {
            Stamp st = MakeStamp(s.Hour);
            if (s.Phi != null)
            {
                st.Bg = Mc.FromPotential(st.Profile, Edits, s.Phi);
                DeriveStamp(st);
            }
            seq.Add(st);
        }
        Seq = seq;
        Night = c.Night.Copy();
        Kbdi = c.Kbdi;
        Cloud = c.Cloud;
        SunElevation = c.SunElevation;
        HeatingOn = c.HeatingOn;
        c.QhFire.CopyTo(QhFire, 0);
        c.QhCol.CopyTo(QhCol, 0);
        c.SlopeS.CopyTo(SlopeS, 0);
        QValley = c.QValley;
        HeatSinceSunrise = c.HeatSinceSunrise;
        LastSunUp = c.LastSunUp;
        FirePowerW = c.FirePowerW;
        BurningArea = c.BurningArea;
        (FireSrcX, FireSrcY, FireSrcZ) = c.FireSrc;
        c.FireInfluence.CopyTo(FireInfluence, 0);
        c.SlopeFlow.CopyTo(SlopeFlow, 0);
        URidgeMedian = c.URidgeMedian;
        Coupling = c.Coupling;
        SimTime = c.SimTime;
        Rng.State = c.Rng;
        Time = double.NaN;
        if (double.IsFinite(c.Time)) SetTime(c.Time);
        OnHeatingChanged();
    }

    public abstract void AddFireHeat(GridSpec fireGrid, float[] heatKwM2, float[] crownShare);
    public abstract void Step(double dt);
    public abstract double MaxStableDt();
    public abstract void Sample(double x, double y, double zAGL, float[] @out);
    public abstract AtmosphereView View();
    public abstract AtmosDiagnostics Diagnostics();
    public abstract object Checkpoint();
    public abstract void Restore(object c);
}
