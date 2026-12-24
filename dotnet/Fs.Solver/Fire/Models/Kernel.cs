// src/fire/models/kernel.ts: the head rate of spread and intensity of one cell, without allocation.
// The TypeScript's module-level scratch objects are one per thread here.
namespace Fs.Solver.Fire.Models;

public sealed class HeadKernelOut
{
    public double R0;
    public double Rw;
    public double P2;
    public double P3;
    public double Phase;
    public double Fme;
    public double Fa;
    public double Valid;
    public double Invalid;
    public double Cfb;
    public double RSurf;
}

public static class KernelInvalid
{
    public const int Wind = 1;
    public const int Moisture = 2;
    public const int Wrf = 4;
    public const int Curing = 8;
}

public sealed class IntensityOut
{
    public double W;
    public double Intensity;
    public double FlameHeight;
    public double CrownShare;
    public double Cfb;
}

public sealed class KernelCellCache
{
    public required CellFuelParams[] Params { get; init; }
    public required byte[] Fast { get; init; }
    public required double[] Fl { get; init; }
    public required double[] LnFl { get; init; }
    public required double[] LnHu { get; init; }
    public required double[] LnWrf { get; init; }
    public required double[] Wrf { get; init; }
    public required byte[] Wet { get; init; }
}

public static class Kernel
{
    [ThreadStatic] static Mk2Out? t_mk2;
    [ThreadStatic] static PineOut? t_pine;

    public static HeadKernelOut CreateHeadKernelOut() => new() { Valid = 1 };

    static void Zero(HeadKernelOut @out, double fa)
    {
        @out.R0 = 0;
        @out.Rw = 0;
        @out.P2 = 0;
        @out.P3 = 0;
        @out.Phase = 0;
        @out.Fme = 0;
        @out.Fa = fa;
        @out.Valid = 1;
        @out.Invalid = 0;
        @out.Cfb = 0;
        @out.RSurf = 0;
    }

    static int Mk2Invalid(double u10, double mPct, double wrf, bool wet)
    {
        int r = 0;
        if (u10 < FireModelParams.Mk2.Valid.U10Min || u10 > FireModelParams.Mk2.Valid.U10Max) r |= KernelInvalid.Wind;
        if (mPct < FireModelParams.Mk2.Valid.MMin || mPct > FireModelParams.Mk2.Valid.MMax) r |= KernelInvalid.Moisture;
        if (wrf < FireModelParams.Mk2.Valid.WrfMin || wrf > FireModelParams.Mk2.Valid.WrfMax || (wet && Common.WetC1OutOfDomain(wrf))) r |= KernelInvalid.Wrf;
        return r;
    }

    static void Mk2ToOut(HeadKernelOut @out, Mk2Out mk2, double fa, double u10, double mPct, double wrf, bool wet)
    {
        @out.R0 = mk2.R0;
        @out.Rw = mk2.Rw;
        @out.P2 = mk2.P2;
        @out.P3 = mk2.P3;
        @out.Phase = mk2.Phase;
        @out.Fme = mk2.Fme;
        @out.Fa = fa;
        int inv = Mk2Invalid(u10, mPct, wrf, wet);
        @out.Invalid = inv;
        @out.Valid = inv == 0 ? 1 : 0;
        @out.Cfb = 0;
        @out.RSurf = mk2.Rw;
    }

    /// <summary>Flat head rate of spread of one cell. <paramref name="df"/> is the drought factor (pine only).</summary>
    public static void HeadRosKernel(CellFuelParams p, double u10kmh, double mPct, double fa, HeadKernelOut @out, double? df = null)
    {
        double u10 = u10kmh > 0 ? u10kmh : 0;
        FireModelOptions opts = FireModelOptions.GetFireModelOptions();
        switch (p.Family)
        {
            case FuelFamily.Vesta2:
            {
                double fl = p.SurfaceLoad + p.NearSurfaceLoad;
                if (!(fl >= FireModelParams.MinFineLoad.Vesta2)) { Zero(@out, fa); return; }
                double wrf = p.Wrf > 0 ? p.Wrf : 1;
                Mk2Out mk2 = t_mk2 ??= VestaMk2.CreateMk2Out();
                VestaMk2.VestaMk2Eval(u10, mPct, fa, fl, FsMath.Log(fl / 10), FsMath.Log(VestaMk2.UnderstoreyHeight(p.FhsEl, p.HEl)), wrf, FsMath.Log(wrf),
                    opts.Mk2Mixing == Mk2Mixing.Normalised, mk2, true);
                Mk2ToOut(@out, mk2, fa, u10, mPct, p.Wrf, p.MoistureFamily == MoistureFamily.WetForest);
                return;
            }
            case FuelFamily.Pine:
            {
                double fl = p.SurfaceLoad + p.NearSurfaceLoad;
                if (!(fl >= FireModelParams.MinFineLoad.Pine)) { Zero(@out, fa); return; }
                PineOut pine = t_pine ??= Pine.CreatePineOut();
                Pine.PineCore(u10, mPct, fa, p.SurfaceLoad, p.NearSurfaceLoad, p.ElevatedLoad, p.CanopyLoad, VestaMk2.UnderstoreyHeight(p.FhsEl, p.HEl), p.HEl,
                    p.HOEff > 0 ? p.HOEff : p.HO, p.Wrf, df ?? FireModelParams.Pine.DefaultDroughtFactor, opts.Mk2Mixing == Mk2Mixing.Normalised, pine);
                Mk2Out mk = pine.Mk2;
                @out.R0 = mk.R0;
                @out.Rw = pine.Ros > mk.R0 ? pine.Ros : mk.R0;
                @out.P2 = mk.P2;
                @out.P3 = mk.P3;
                @out.Phase = 0; // the Mk2 phase is reported for the vesta2 family only
                @out.Fme = mk.Fme;
                @out.Fa = fa;
                int inv = Mk2Invalid(u10, mPct, p.Wrf, true);
                @out.Invalid = inv;
                @out.Valid = inv == 0 ? 1 : 0;
                @out.Cfb = pine.Cfb;
                @out.RSurf = pine.RSurf;
                return;
            }
            case FuelFamily.Grass:
            {
                if (!(p.SurfaceLoad + p.NearSurfaceLoad >= FireModelParams.MinFineLoad.Grass)) { Zero(@out, 1); return; }
                bool fbitg = opts.EatenOutLowWind == EatenOutLowWind.Fbitg;
                double ros = Grass.GrassRos(u10, mPct, p.Curing, p.GrassState, p.GrassWaf, fbitg);
                double r0 = Grass.GrassRos(0, mPct, p.Curing, p.GrassState, p.GrassWaf, fbitg);
                @out.R0 = r0;
                @out.Rw = ros > r0 ? ros : r0;
                @out.P2 = 0;
                @out.P3 = 0;
                @out.Phase = 0;
                @out.Fme = Grass.GrassPhiM(mPct, u10) * Grass.GrassPhiC(p.Curing);
                @out.Fa = 1;
                int inv = 0;
                if (p.Curing < FireModelParams.Grass.CuringMin) inv |= KernelInvalid.Curing;
                if (mPct < FireModelParams.Grass.MMin || mPct > FireModelParams.Grass.MMax) inv |= KernelInvalid.Moisture;
                @out.Invalid = inv;
                @out.Valid = inv == 0 ? 1 : 0;
                @out.Cfb = 0;
                @out.RSurf = @out.Rw;
                return;
            }
            case FuelFamily.Heath:
            {
                if (!(p.SurfaceLoad + p.NearSurfaceLoad + p.ElevatedLoad >= FireModelParams.MinFineLoad.Heath)) { Zero(@out, 1); return; }
                bool v1 = opts.HeathModel == HeathModel.V1;
                double waf = Heath.HeathWaf(p.UnderWoodland);
                double ros = Heath.HeathRos(u10, mPct, p.HEl, waf, v1);
                double r0 = Heath.HeathRos(0, mPct, p.HEl, waf, v1);
                @out.R0 = r0;
                @out.Rw = ros > r0 ? ros : r0;
                @out.P2 = 0;
                @out.P3 = 0;
                @out.Phase = 0;
                @out.Fme = 1;
                @out.Fa = 1;
                int inv = 0;
                if (mPct < FireModelParams.Heath.MMin || mPct > FireModelParams.Heath.MMax) inv |= KernelInvalid.Moisture;
                if (u10 > FireModelParams.Heath.U10Max) inv |= KernelInvalid.Wind;
                @out.Invalid = inv;
                @out.Valid = inv == 0 ? 1 : 0;
                @out.Cfb = 0;
                @out.RSurf = @out.Rw;
                return;
            }
            default:
                Zero(@out, 0);
                return;
        }
    }

    public static IntensityOut CreateIntensityOut() => new();

    /// <summary>Intensity fuel, Byram intensity and flame height at a rate of spread (m/h).</summary>
    public static void IntensityKernel(CellFuelParams p, double rosMh, double fa, IntensityOut @out, double? df = null, double rSurfFraction = 1)
    {
        double ros = rosMh > 0 ? rosMh : 0;
        @out.Cfb = 0;
        @out.CrownShare = 0;
        switch (p.Family)
        {
            case FuelFamily.Vesta2:
            {
                double fh = Common.FlameHeightVesta(ros, p.HEl);
                double w = fa * ((p.SurfaceLoad < 10 ? p.SurfaceLoad : 10) + p.NearSurfaceLoad);
                if (fh > 1) w += fa * p.ElevatedLoad;
                double crown = 0;
                if (fh > 0.66 * p.HOEff)
                {
                    crown = 0.5 * fa * p.CanopyLoad;
                    w += crown;
                }
                @out.W = w;
                @out.Intensity = Common.Byram * w * ros;
                @out.FlameHeight = fh;
                @out.CrownShare = w > 0 ? crown / w : 0;
                return;
            }
            case FuelFamily.Pine:
            {
                double rs = ros * (rSurfFraction > 0 ? (rSurfFraction < 1 ? rSurfFraction : 1) : 0);
                double fhS = Common.FlameHeightVesta(rs, p.HEl);
                double wS = Pine.PineSurfaceFuel(p.SurfaceLoad, p.NearSurfaceLoad, p.ElevatedLoad, fa, fhS);
                double cfb = Pine.PineCfb(Common.Byram * wS * rs,
                    Pine.PineCriticalIntensity(FireModelParams.Pine.Cbh, Pine.PineFoliarMoisture(df ?? FireModelParams.Pine.DefaultDroughtFactor)));
                double crown = cfb * fa * p.CanopyLoad;
                double h = p.HOEff > 0 ? p.HOEff : p.HO;
                double w = wS + crown;
                @out.W = w;
                @out.Intensity = Common.Byram * w * ros;
                @out.FlameHeight = fhS + cfb * (h - fhS > 0 ? h - fhS : 0);
                @out.CrownShare = w > 0 ? crown / w : 0;
                @out.Cfb = cfb;
                return;
            }
            case FuelFamily.Grass:
            {
                double l = p.SurfaceLoad + p.NearSurfaceLoad;
                double w = l < 1 ? 1 : l > 6 ? 6 : l;
                @out.W = w;
                @out.Intensity = Common.Byram * w * ros;
                @out.FlameHeight = Common.FlameHeightGrass(ros, p.GrassState == GrassState.Natural);
                return;
            }
            case FuelFamily.Heath:
            {
                double w = p.SurfaceLoad + p.NearSurfaceLoad + p.ElevatedLoad;
                @out.W = w;
                @out.Intensity = Common.Byram * w * ros;
                @out.FlameHeight = Common.FlameHeightShrub(@out.Intensity);
                return;
            }
            default:
                @out.W = 0;
                @out.Intensity = 0;
                @out.FlameHeight = 0;
                return;
        }
    }

    /// <summary>The cache keeps <paramref name="params"/> itself (cell k of the fire grid).</summary>
    public static KernelCellCache BuildKernelCache(CellFuelParams[] @params)
    {
        int n = @params.Length;
        var c = new KernelCellCache
        {
            Params = @params, Fast = new byte[n], Fl = new double[n], LnFl = new double[n], LnHu = new double[n], LnWrf = new double[n],
            Wrf = new double[n], Wet = new byte[n],
        };
        for (int k = 0; k < n; k++) RefreshKernelCache(c, k, @params[k]);
        return c;
    }

    public static void RefreshKernelCache(KernelCellCache c, int k, CellFuelParams p)
    {
        c.Params[k] = p;
        double fl = p.SurfaceLoad + p.NearSurfaceLoad;
        bool ok = p.Family == FuelFamily.Vesta2 && fl >= FireModelParams.MinFineLoad.Vesta2 && p.Wrf > 0;
        c.Fast[k] = ok ? (byte)1 : (byte)0;
        c.Fl[k] = fl;
        c.LnFl[k] = ok ? FsMath.Log(fl / 10) : 0;
        c.LnHu[k] = ok ? FsMath.Log(VestaMk2.UnderstoreyHeight(p.FhsEl, p.HEl)) : 0;
        c.LnWrf[k] = ok ? FsMath.Log(p.Wrf) : 0;
        c.Wrf[k] = p.Wrf;
        c.Wet[k] = p.MoistureFamily == MoistureFamily.WetForest ? (byte)1 : (byte)0;
    }

    public static void HeadRosKernelCached(KernelCellCache c, int k, double u10kmh, double mPct, double fa, HeadKernelOut @out, double? df = null)
    {
        if (c.Fast[k] != 1) { HeadRosKernel(c.Params[k], u10kmh, mPct, fa, @out, df); return; }
        double u10 = u10kmh > 0 ? u10kmh : 0;
        double wrf = c.Wrf[k];
        Mk2Out mk2 = t_mk2 ??= VestaMk2.CreateMk2Out();
        VestaMk2.VestaMk2Eval(u10, mPct, fa, c.Fl[k], c.LnFl[k], c.LnHu[k], wrf, c.LnWrf[k], FireModelOptions.GetFireModelOptions().Mk2Mixing == Mk2Mixing.Normalised, mk2, true);
        Mk2ToOut(@out, mk2, fa, u10, mPct, wrf, c.Wet[k] == 1);
    }
}
