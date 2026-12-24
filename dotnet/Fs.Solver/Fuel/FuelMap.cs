// src/fuel/fuelMap.ts: builds the fuel map and reads the fuel of a cell.
// The functions are statics of FuelMapExt (a class named FuelMap would hide Core.FuelMap).
using System.Globalization;
using System.Text.RegularExpressions;
using Fs.Solver.Terrain;

namespace Fs.Solver.Fuel;

using Terrain = Fs.Solver.Core.Terrain;

public sealed class CanopyRaster
{
    public required float[] Height { get; set; }
    public required float[] Cover { get; set; }
    public required byte[] Valid { get; set; }
}

public sealed class BuildFuelArgs
{
    public required Terrain Terrain { get; set; }
    public required TerrainDerived Derived { get; set; }
    public required byte[] ClassId { get; set; }
    public HistoryRaster? History { get; set; }
    public CanopyRaster? Canopy { get; set; }
    public required double T0 { get; set; }
    public required double DroughtFactor { get; set; }
    public required double Kbdi { get; set; }
    public required int Month { get; set; }
    public Action<FuelParams>? Params { get; set; }
    public byte[]? MinorityWet { get; set; }
    public byte[]? Severity { get; set; }
    public string[]? Sources { get; set; }
}

public sealed class FuelBuildContext
{
    public required double T0 { get; set; }
    public required double DroughtFactor { get; set; }
    public required double Kbdi { get; set; }
    public required int Month { get; set; }
    /// <summary>Not carried by the codec (a delegate).</summary>
    [WireIgnore] public Action<FuelParams>? Params { get; set; }
}

public sealed class CellWriteEnv
{
    public required FuelParams P { get; set; }
    public required double T0 { get; set; }
    public required double DroughtFactor { get; set; }
    public required double Kbdi { get; set; }
    public required int Month { get; set; }
    public required FuelState State { get; set; }
}

/// <summary>The arrays <c>ensureFuelArrays</c> guarantees.</summary>
public sealed class FuelArrays
{
    public required byte[] FuelClass { get; set; }
    public required float[] Wrf { get; set; }
    public required float[] CanopyLoad { get; set; }
    public required float[] CanopyHeightEff { get; set; }
    public required ushort[] Flags { get; set; }
    public required float[] MoistureOffset { get; set; }
    public required byte[] FireCount30 { get; set; }
    public required byte[] FireCountTfi { get; set; }
}

public sealed class FuelMapExt : FuelMap
{
    public float[]? FaBlendW { get; set; }
    public byte[]? CellContext { get; set; }
    public double[]? SyntheticBurnTime { get; set; }
    public byte[]? Severity { get; set; }
    public FuelBuildContext? BuildContext { get; set; }

    public const int CtxChmValid = 1;
    public const int CtxRidge = 2;
    public const int CtxHighElev = 4;
    public const int CtxCliff = 8;
    public const int CtxInferred = 16;
    public const int CtxMinorityWet = 32;

    /// <summary>Flags that belong to the cell, not to its fuel state (kept when the writer recomputes a cell).</summary>
    const int StickyFlags = (int)FuelFlag.UserEdited | (int)FuelFlag.Road;

    public static GrassState GrassStateFromLoad(double lg) => lg >= 6 ? GrassState.Natural : lg >= 3 ? GrassState.Grazed : GrassState.EatenOut;

    /// <summary>Moisture offset (pp) a class adds at this KBDI.</summary>
    public static double ClassMoistureOffset(ResolvedFuelClass cls, double kbdi)
    {
        MoistureOffsetIfKbdiBelow? m = cls.MoistureOffsetIfKbdiBelow;
        return m != null && kbdi < m.Kbdi ? m.Pp : 0;
    }

    /// <summary>Grass curing (%) for a class, month, elevation bit and drought factor.</summary>
    public static double CuringFor(ResolvedFuelClass cls, int month, bool highElev, double df, FuelParams P)
    {
        if (cls.Family == FuelFamily.None) return 0;
        double cm = P.CuringMonthly[FsConv.ToInt32(Units.Clamp(month, 1, 12)) - 1];
        return Units.Clamp(cm - (highElev ? P.CuringHighElevDelta : 0) + cls.CuringOffset + P.CuringDfSlope * (df - P.CuringDfRef), P.CuringMin, P.CuringMax);
    }

    /// <summary>Effective canopy height H_o,eff.</summary>
    public static double CanopyHeightEffFor(ResolvedFuelClass cls, bool chmValid, double chmHeight, bool underWoodland, FuelParams P)
    {
        double hType = cls.CanopyHeight;
        switch (cls.Family)
        {
            case FuelFamily.None:
                return 0;
            case FuelFamily.Heath:
                return underWoodland ? chmHeight : 0;
            case FuelFamily.Grass:
                if (!(hType > 0)) return 0;
                return chmValid ? Math.Max(chmHeight, P.HOEffTypeFactor * hType) : hType;
            default:
                return chmValid ? Math.Max(chmHeight, P.HOEffTypeFactor * hType) : hType;
        }
    }

    static float[] NaNArray(int n)
    {
        var a = new float[n];
        Array.Fill(a, JsRules.NaNf);
        return a;
    }

    /// <summary>Creates every optional per-cell array the writer fills.</summary>
    public static FuelArrays EnsureFuelArrays(FuelMapExt f)
    {
        int n = f.Type.Length;
        f.FuelClass ??= (byte[])f.Type.Clone();
        f.Wrf ??= NaNArray(n);
        f.CanopyLoad ??= NaNArray(n);
        f.CanopyHeightEff ??= NaNArray(n);
        f.Flags ??= new ushort[n];
        f.MoistureOffset ??= new float[n];
        f.FireCount30 ??= new byte[n];
        f.FireCountTfi ??= new byte[n];
        return new FuelArrays
        {
            FuelClass = f.FuelClass,
            Wrf = f.Wrf,
            CanopyLoad = f.CanopyLoad,
            CanopyHeightEff = f.CanopyHeightEff,
            Flags = f.Flags,
            MoistureOffset = f.MoistureOffset,
            FireCount30 = f.FireCount30,
            FireCountTfi = f.FireCountTfi,
        };
    }

    /// <summary>
    /// Writes every fuel-state field of cell k from its class and fire records. Does not touch the moisture offset.
    /// With <c>reuseState</c>, <c>env.State</c> already holds the state of the previous cell.
    /// </summary>
    public static void WriteCell(FuelMapExt f, int k, int classId, CellHistory h, CellWriteEnv env, bool inferred, bool reuseState = false)
    {
        FuelParams P = env.P;
        ResolvedFuelClass cls = Catalogue.ResolveClass(classId);
        FuelState st = reuseState ? env.State : Accumulation.Accumulate(cls, h, env.T0, P, f.Severity != null ? f.Severity[k] : 0, env.State);
        int ctx = f.CellContext != null ? f.CellContext[k] : 0;
        bool chmValid = (ctx & CtxChmValid) != 0;
        if (f.FuelClass == null || f.Wrf == null || f.CanopyLoad == null || f.CanopyHeightEff == null || f.Flags == null || f.MoistureOffset == null
            || f.FireCount30 == null || f.FireCountTfi == null)
            EnsureFuelArrays(f);

        f.Type[k] = (byte)cls.Id;
        f.FuelClass![k] = (byte)classId;
        f.SurfaceLoad[k] = (float)st.S;
        f.NearSurfaceLoad[k] = (float)st.Ns;
        f.ElevatedLoad[k] = (float)st.El;
        f.BarkLoad[k] = (float)st.B;
        f.CanopyLoad![k] = (float)st.O;
        f.SurfaceHazard[k] = (float)st.FhsS;
        f.NearSurfaceHazard[k] = (float)st.FhsNs;
        f.ElevatedHazard[k] = (float)st.FhsEl;
        f.BarkHazard[k] = (float)st.BarkHazard;
        double w = st.PostFireW;
        f.NearSurfaceHeight[k] = (float)cls.NearSurfaceHeight;
        f.ElevatedHeight[k] = (float)(cls.ElevatedHeight * (1 + P.PostFireElHeightFactor * w));

        // Canopy: CHM values are written once by BuildFuelMap and kept; otherwise the class default.
        if (!chmValid)
        {
            f.CanopyHeight[k] = (float)cls.CanopyHeight;
            f.CanopyCover[k] = (float)cls.CanopyCover;
        }
        double hO = f.CanopyHeight[k];
        double cover = f.CanopyCover[k];
        bool underWoodland = cls.Family == FuelFamily.Heath && chmValid && hO >= P.UnderWoodlandChmMinM && cover >= P.UnderWoodlandCoverMin;
        f.CanopyHeightEff![k] = (float)CanopyHeightEffFor(cls, chmValid, hO, underWoodland, P);

        // WRF chain.
        double wrf = cls.Wrf;
        if (cls.Family == FuelFamily.Vesta2 || cls.Family == FuelFamily.Pine || cls.Family == FuelFamily.Heath)
        {
            if (w > 0) wrf = (1 - w) * wrf + w * Math.Max(P.PostFireWrfMin, wrf - P.PostFireWrfDelta);
            if ((ctx & CtxRidge) != 0 && hO < P.WrfRidgeChmMaxM && cls.MoistureFamily != MoistureFamily.WetForest) wrf -= P.WrfRidgeDelta;
            if (cls.Family == FuelFamily.Vesta2 && cover < P.WrfLowCoverThreshold) wrf -= P.WrfLowCoverDelta;
            wrf = Units.Clamp(wrf, P.WrfMin, P.WrfMax);
        }
        f.Wrf![k] = (float)wrf;
        f.Curing[k] = (float)CuringFor(cls, env.Month, (ctx & CtxHighElev) != 0, env.DroughtFactor, P);

        // History rasters.
        f.TimeSinceFire[k] = (float)st.Tsf;
        f.LastFireKind[k] = (byte)st.LastKind;
        int c30 = 0;
        double win = P.FireCountWindowYears * FuelParams.YearMs;
        for (int q = 0; q < h.N; q++) if (env.T0 - h.Tb[q] <= win) c30++;
        f.FireCount30![k] = (byte)Math.Min(255, c30);
        f.FireCountTfi![k] = (byte)CountShortIntervalsCell(h, Catalogue.TfiMinYears(cls, P.TfiThreshold, P.TfiAvoidYears));

        // Flags.
        int fl = f.Flags![k] & StickyFlags;
        if (cls.WetSubmodel) fl |= (int)FuelFlag.WetSubmodel;
        if (w > 0) fl |= (int)FuelFlag.PostFire;
        if (cls.BarkClass == BarkClass.Stringy) fl |= (int)FuelFlag.Stringybark;
        if (cls.BarkClass == BarkClass.Ribbon) fl |= (int)FuelFlag.RibbonBark;
        // A wet sub-cell strip inside a drier cell. Not when the cell itself resolved to a wet type.
        if ((ctx & CtxMinorityWet) != 0 && cls.Id != FuelType.Rainforest && cls.Id != FuelType.WetForest) fl |= (int)FuelFlag.WetGullyMinority;
        if (h.N == 0) fl |= (int)FuelFlag.NoFireRecord;
        if (inferred) fl |= (int)FuelFlag.InferredVegetation;
        if (underWoodland) fl |= (int)FuelFlag.UnderWoodland;
        if ((ctx & CtxCliff) != 0) fl |= (int)FuelFlag.Cliff;
        if (st.FhsS >= P.HeavyFuelFhsS || st.BarkHazard >= P.HeavyFuelBarkHazard) fl |= (int)FuelFlag.HeavyFuel;
        f.Flags[k] = (ushort)fl;
    }

    static int CountShortIntervalsCell(CellHistory h, double tfiYears)
    {
        if (!(tfiYears > 0)) return 0;
        double lim = tfiYears * FuelParams.YearMs;
        int c = 0;
        for (int q = 1; q < h.N; q++) if (h.Tb[q] - h.Tb[q - 1] < lim) c++;
        return Math.Min(255, c);
    }

    /// <summary>The records of cell k: a setTimeSinceFire override if present, else the compact history.</summary>
    public static CellHistory CellHistoryFor(FuelMapExt f, FuelHistoryCompact? history, int k, CellHistory @out)
    {
        double[]? sb = f.SyntheticBurnTime;
        if (sb != null && !double.IsNaN(sb[k])) return Accumulation.SyntheticCellHistory(sb[k], @out);
        return Accumulation.LoadCellHistory(history, k, @out);
    }

    /// <summary>Topographic blend weight: smoothstep of the small-scale TPI times an aspect weight (0.5 if NaN).</summary>
    public static double FaBlendWeight(double tpiSmall, double aspectDeg, FuelParams? P = null)
    {
        P ??= FuelParams.Default;
        double aw = !double.IsNaN(aspectDeg) ? Units.Clamp(0.5 + 0.5 * FsMath.Cos((aspectDeg - P.FaBlendAspectPeakDeg) * Units.Deg), 0, 1) : 0.5;
        return Units.Smoothstep(0, P.FaBlendTpiEdgeM, tpiSmall) * aw;
    }

    static FuelMapExt AllocFuelMap(GridSpec grid)
    {
        int n = grid.Nx * grid.Ny;
        return new FuelMapExt
        {
            Grid = grid,
            Type = new byte[n],
            SurfaceHazard = new float[n],
            NearSurfaceHazard = new float[n],
            NearSurfaceHeight = new float[n],
            ElevatedHazard = new float[n],
            ElevatedHeight = new float[n],
            BarkHazard = new float[n],
            SurfaceLoad = new float[n],
            NearSurfaceLoad = new float[n],
            ElevatedLoad = new float[n],
            BarkLoad = new float[n],
            CanopyHeight = new float[n],
            CanopyCover = new float[n],
            Curing = new float[n],
            TimeSinceFire = new float[n],
            LastFireKind = new byte[n],
            Sources = [],
            FuelClass = new byte[n],
            Wrf = new float[n],
            CanopyLoad = new float[n],
            CanopyHeightEff = new float[n],
            Flags = new ushort[n],
            MoistureOffset = new float[n],
            FireCount30 = new byte[n],
            FireCountTfi = new byte[n],
            BreakWidth = new float[n],
            FaBlendW = new float[n],
            CellContext = new byte[n],
        };
    }

    /// <summary>Builds the fire-grid fuel map. The result is a <see cref="FuelMapExt"/>.</summary>
    public static FuelMap BuildFuelMap(BuildFuelArgs args)
    {
        Terrain terrain = args.Terrain;
        TerrainDerived derived = args.Derived;
        double t0 = args.T0;
        FuelParams P = FuelParams.ResolveFuelParams(args.Params);
        GridSpec grid = terrain.Grid;
        int n = grid.Nx * grid.Ny;
        if (args.ClassId.Length != n) throw new ArgumentException($"buildFuelMap: classId has {args.ClassId.Length} cells, grid has {n}");
        FuelMapExt f = AllocFuelMap(grid);
        byte[] ctx = f.CellContext!;
        CanopyRaster? canopy = args.Canopy;

        // Canopy (CHM) where valid, and the terrain context bits.
        float[]? cliffFr = terrain.CliffFraction;
        for (int k = 0; k < n; k++)
        {
            int c = 0;
            if (canopy != null && canopy.Valid[k] == 1 && float.IsFinite(canopy.Height[k]) && float.IsFinite(canopy.Cover[k]))
            {
                f.CanopyHeight[k] = (float)Math.Max(0, (double)canopy.Height[k]);
                f.CanopyCover[k] = (float)Units.Clamp(canopy.Cover[k], 0, 1);
                c |= CtxChmValid;
            }
            var lf = (Landform)terrain.Landform[k];
            if (lf == Landform.Ridge || lf == Landform.Peak || lf == Landform.Spur) c |= CtxRidge;
            if (terrain.Elevation[k] > P.CuringHighElevM) c |= CtxHighElev;
            if (cliffFr != null ? cliffFr[k] >= P.CliffFlagFraction : lf == Landform.Cliff) c |= CtxCliff;
            if (args.MinorityWet != null && args.MinorityWet[k] != 0) c |= CtxMinorityWet;
            ctx[k] = (byte)c;
            f.FaBlendW![k] = (float)FaBlendWeight(derived.TpiSmall[k], terrain.AspectDeg[k], P);
        }
        if (args.Severity != null) f.Severity = args.Severity;
        f.BuildContext = new FuelBuildContext { T0 = t0, DroughtFactor = args.DroughtFactor, Kbdi = args.Kbdi, Month = args.Month, Params = args.Params };

        // Class per cell; inference where the vegetation raster has none.
        var cls = new byte[n];
        int nInfer = 0;
        var mask = new byte[n];
        for (int k = 0; k < n; k++)
        {
            int c = args.ClassId[k];
            if (c == Catalogue.ClassInfer || c >= Catalogue.FuelClassCount)
            {
                mask[k] = 1;
                nInfer++;
            }
            else cls[k] = (byte)c;
        }
        if (nInfer > 0)
        {
            CanopyInput? input = canopy == null ? null : new CanopyInput { Height = canopy.Height, Cover = canopy.Cover, Valid = canopy.Valid };
            byte[] inferred = Infer.InferFuelTypes(terrain, input, mask, args.Params);
            for (int k = 0; k < n; k++)
            {
                if (mask[k] != 0)
                {
                    cls[k] = inferred[k]; // generic class id = FuelType
                    ctx[k] = (byte)(ctx[k] | CtxInferred);
                }
            }
        }

        var env = new CellWriteEnv { P = P, T0 = t0, DroughtFactor = args.DroughtFactor, Kbdi = args.Kbdi, Month = args.Month, State = Accumulation.MakeFuelState() };
        CellHistory hist = Accumulation.MakeCellHistory();
        FuelHistoryCompact? compact = args.History?.Compact;
        byte[]? sev = f.Severity;
        // Neighbouring cells inside the same polygons share class and records: reuse the state of the previous cell.
        int prevCls = -1;
        int prevSev = -1;
        int prevA = 0;
        int prevN = -1;
        for (int k = 0; k < n; k++)
        {
            int c = cls[k];
            int a = compact != null ? (int)compact.RecStart[k] : 0;
            int nr = compact != null ? (int)compact.RecStart[k + 1] - a : 0;
            int sv = sev != null ? sev[k] : 0;
            bool same = c == prevCls && sv == prevSev && nr == prevN;
            if (same && compact != null)
            {
                uint[] ri = compact.RecIndex;
                for (int q = 0; q < nr; q++)
                {
                    if (ri[a + q] != ri[prevA + q])
                    {
                        same = false;
                        break;
                    }
                }
            }
            if (!same) Accumulation.LoadCellHistory(compact, k, hist);
            WriteCell(f, k, c, hist, env, (ctx[k] & CtxInferred) != 0, same);
            f.MoistureOffset![k] = (float)ClassMoistureOffset(Catalogue.ResolveClass(c), args.Kbdi);
            prevCls = c;
            prevSev = sv;
            prevA = a;
            prevN = nr;
        }

        // Provenance.
        var src = new List<string>();
        if (nInfer < n) src.Add(Svtm.SvtmSource);
        if (nInfer > 0)
            src.Add($"Vegetation inferred from terrain{(canopy != null ? " and canopy" : "")} for {JsRules.Text(FsConv.Round((100.0 * nInfer) / n))} % of cells (unmapped or \"Not classified\")");
        // Only claim a fire-history source when there is one.
        HistoryRaster? fireHist = args.History;
        if (!string.IsNullOrEmpty(fireHist?.Source)) src.Add(fireHist!.Source!);
        else if (fireHist != null && fireHist.Compact.Tb.Length > 0) src.Add("Fire history (source not named)");
        else src.Add("No fire history: steady-state fuel assumed");
        if (canopy != null) src.Add("Meta/WRI CHM (Tolan et al. 2024, CC BY 4.0)");
        if (args.Sources != null) src.AddRange(args.Sources);
        f.Sources = src.ToArray();
        return f;
    }

    // ── Per-cell parameters for the hot loops ──

    /// <summary>A blank CellFuelParams (for <see cref="FuelParamsInto"/>).</summary>
    public static CellFuelParams MakeCellFuelParams() => new()
    {
        Type = FuelType.NonFuel, FuelClass = 0, Family = FuelFamily.None, MoistureFamily = MoistureFamily.None,
        SurfaceLoad = 0, NearSurfaceLoad = 0, ElevatedLoad = 0, BarkLoad = 0, CanopyLoad = 0,
        FhsS = 0, FhsNs = 0, FhsEl = 0, BarkHazard = 0, HNs = 0, HEl = 0, HO = 0, HOEff = 0,
        Cover = 0, CoverFromChm = false, Lai = 0, Wrf = 1, GrassState = GrassState.Natural, GrassWaf = 1, Curing = 0,
        UnderWoodland = false, WetSubmodel = false, Spotting = false, BarkClass = BarkClass.None,
        TauF = 0, Receptivity = 0, CRef = 0, FaBlendW = 0, MoistureOffset = 0, Flags = 0, TimeSinceFire = JsRules.NaN,
    };

    static double Fin(double v, double dflt) => !double.IsNaN(v) ? v : dflt;

    /// <summary>Fills <c>out</c> with cell k's parameters. Missing optional fields fall back to the class row.</summary>
    public static CellFuelParams FuelParamsInto(FuelMap fuel, int k, CellFuelParams @out, Action<FuelParams>? @params = null)
    {
        var f = fuel as FuelMapExt;
        FuelParams P = @params != null ? FuelParams.ResolveFuelParams(@params) : FuelParams.Default;
        var type = (FuelType)fuel.Type[k];
        int classId = fuel.FuelClass != null ? fuel.FuelClass[k] : (int)type;
        ResolvedFuelClass cls = Catalogue.ResolveClass(Catalogue.ResolveClass(classId).Id == type ? classId : (int)type);
        int ctx = f?.CellContext != null ? f.CellContext[k] : 0;
        int flags = fuel.Flags != null ? fuel.Flags[k] : 0;
        @out.Type = type;
        @out.FuelClass = cls.ClassId;
        @out.Family = cls.Family;
        @out.MoistureFamily = cls.MoistureFamily;
        @out.SurfaceLoad = Fin(fuel.SurfaceLoad[k], cls.Surface.Load);
        @out.NearSurfaceLoad = Fin(fuel.NearSurfaceLoad[k], cls.NearSurface.Load);
        @out.ElevatedLoad = Fin(fuel.ElevatedLoad[k], cls.Elevated.Load);
        @out.BarkLoad = Fin(fuel.BarkLoad[k], cls.Bark.Load);
        @out.CanopyLoad = fuel.CanopyLoad != null ? Fin(fuel.CanopyLoad[k], cls.Canopy.Load) : cls.Canopy.Load;
        @out.FhsS = Fin(fuel.SurfaceHazard[k], cls.FhsMax.Surface);
        @out.FhsNs = Fin(fuel.NearSurfaceHazard[k], cls.FhsMax.NearSurface);
        @out.FhsEl = Fin(fuel.ElevatedHazard[k], cls.FhsMax.Elevated);
        @out.BarkHazard = Fin(fuel.BarkHazard[k], 0);
        @out.HNs = Fin(fuel.NearSurfaceHeight[k], cls.NearSurfaceHeight);
        @out.HEl = Fin(fuel.ElevatedHeight[k], cls.ElevatedHeight);
        @out.HO = Fin(fuel.CanopyHeight[k], cls.CanopyHeight);
        @out.Cover = Units.Clamp(Fin(fuel.CanopyCover[k], cls.CanopyCover), 0, 1);
        bool chmValid = (ctx & CtxChmValid) != 0;
        @out.CoverFromChm = chmValid && float.IsFinite(fuel.CanopyCover[k]);
        @out.UnderWoodland = (flags & (int)FuelFlag.UnderWoodland) != 0;
        double hOEff = CanopyHeightEffFor(cls, chmValid, @out.HO, @out.UnderWoodland, P);
        @out.HOEff = fuel.CanopyHeightEff != null ? Fin(fuel.CanopyHeightEff[k], hOEff) : hOEff;
        @out.Lai = chmValid && cls.CanopyCover > 0 ? cls.Lai * Units.Clamp(@out.Cover / cls.CanopyCover, 0, P.LaiCoverRatioMax) : cls.Lai;
        @out.Wrf = fuel.Wrf != null ? Fin(fuel.Wrf[k], cls.Wrf) : cls.Wrf;
        @out.GrassState = cls.GrassStateFixed ?? (cls.Family == FuelFamily.Grass ? GrassStateFromLoad(@out.SurfaceLoad + @out.NearSurfaceLoad) : GrassState.Natural);
        // GrassyWoodland 0.5 if cover < 0.3 else 0.3; Grassland 1.0; Urban 0.3.
        @out.GrassWaf = cls.Family != FuelFamily.Grass ? 1 : cls.Id == FuelType.GrassyWoodland ? (@out.Cover < 0.3 ? 0.5 : 0.3) : (cls.GrassWaf ?? 1);
        @out.Curing = Fin(fuel.Curing[k], cls.Family == FuelFamily.None ? 0 : P.CuringMax);
        @out.WetSubmodel = cls.WetSubmodel;
        @out.Spotting = cls.Spotting;
        @out.BarkClass = cls.BarkClass;
        @out.TauF = cls.FlameResidence;
        @out.Receptivity = cls.Receptivity;
        @out.CRef = cls.MoistureRefCanopy;
        @out.FaBlendW = cls.MoistureFamily == MoistureFamily.WetForest && f?.FaBlendW != null ? Fin(f.FaBlendW[k], 0) : 0;
        @out.MoistureOffset = fuel.MoistureOffset != null ? Fin(fuel.MoistureOffset[k], 0) : 0;
        @out.Flags = flags;
        @out.TimeSinceFire = fuel.TimeSinceFire[k];
        return @out;
    }

    /// <summary>CellFuelParams of cell k (allocates one object).</summary>
    public static CellFuelParams FuelParamsAt(FuelMap fuel, int k) => FuelParamsInto(fuel, k, MakeCellFuelParams());

    // ── "Why here?" summary ──

    static string ShortClass(string name)
    {
        name = Regex.Replace(name, "Dry Sclerophyll Forests?", "DSF", RegexOptions.CultureInvariant);
        name = Regex.Replace(name, "Wet Sclerophyll Forests?", "WSF", RegexOptions.CultureInvariant);
        return Regex.Replace(name, "Dry Sclerophyll Woodlands?", "DS woodland", RegexOptions.CultureInvariant);
    }

    static string Fixed1(double v) => JsRules.ToFixed(v, 1);
    static string Rounded(double v) => JsRules.Text(FsConv.Round(v));

    static string BarkName(BarkClass b) => b switch
    {
        BarkClass.Smooth => "smooth",
        BarkClass.Stringy => "stringy",
        BarkClass.Ribbon => "ribbon",
        BarkClass.Mixed => "mixed",
        _ => "none",
    };

    /// <summary>One-line fuel description for "Why here?".</summary>
    public static string FuelSummary(FuelMap fuel, int k)
    {
        CellFuelParams p = FuelParamsAt(fuel, k);
        ResolvedFuelClass cls = Catalogue.ResolveClass(p.FuelClass);
        var parts = new List<string>();
        string head = (uint)(int)p.Type < (uint)Catalogue.FuelTypes.Count ? Catalogue.FuelTypes[(int)p.Type].Name : "Unknown fuel";
        parts.Add(p.FuelClass >= 13 && !string.Equals(cls.ClassName, head, StringComparison.Ordinal) ? $"{head} — {ShortClass(cls.ClassName)}" : head);
        if (p.Family == FuelFamily.None) return parts[0];
        double tsf = p.TimeSinceFire;
        if (!double.IsNaN(tsf))
        {
            string kind = fuel.LastFireKind[k] == 1 ? "wildfire" : fuel.LastFireKind[k] == 2 ? "burnt (prescribed)" : "fire";
            string ago = tsf < 1 ? $"{JsRules.Text(Math.Max(1, FsConv.Round(tsf * 12)))} months" : $"{Fixed1(tsf)} yr";
            parts.Add($"{kind} {ago} ago");
        }
        else parts.Add("no recorded fire (fuel at steady state)");
        if (p.Family == FuelFamily.Heath)
        {
            double tot = p.SurfaceLoad + p.NearSurfaceLoad + p.ElevatedLoad;
            parts.Add($"shrub fuel {Fixed1(tot)} t/ha ({Rounded((100 * tot) / Math.Max(1e-6, cls.TotalFineLoad))} % of max) · {Fixed1(p.HEl)} m tall");
        }
        else if (p.Family == FuelFamily.Grass)
        {
            double lg = p.SurfaceLoad + p.NearSurfaceLoad;
            string state = p.GrassState == GrassState.EatenOut ? "eaten out" : p.GrassState == GrassState.Grazed ? "grazed" : "natural";
            parts.Add($"grass {Fixed1(lg)} t/ha ({state}) · {Rounded(p.Curing)} % cured");
        }
        else
        {
            double ss = cls.Surface.Load;
            parts.Add($"litter {Fixed1(p.SurfaceLoad)} t/ha ({Rounded((100 * p.SurfaceLoad) / Math.Max(1e-6, ss))} % of max)");
            parts.Add($"shrubs {Fixed1(p.HEl)} m");
            OfhagRating? r = Hazard.RatingFromFhs(HazardLayer.Bark, p.BarkHazard);
            string rating = r is { } value ? Wire<OfhagRating>.Name(value) : "None";
            parts.Add($"bark {BarkName(p.BarkClass)} ({rating})");
        }
        if ((p.Flags & (int)FuelFlag.PostFire) != 0) parts.Add("post-fire regrowth");
        if ((p.Flags & (int)FuelFlag.InferredVegetation) != 0) parts.Add("vegetation inferred");
        return string.Join(" · ", parts);
    }

    /// <summary>Deep copy of a fuel map, including the fields of <see cref="FuelMapExt"/>.</summary>
    public static T CloneFuelMap<T>(T f) where T : FuelMap
    {
        var o = (T)f.Copy();
        GridSpec grid = f.Grid.Copy();
        grid.Origin = f.Grid.Origin.Copy();
        o.Grid = grid;
        o.Sources = (string[])f.Sources.Clone();
        o.Type = Slice(f.Type)!;
        o.SurfaceHazard = Slice(f.SurfaceHazard)!;
        o.NearSurfaceHazard = Slice(f.NearSurfaceHazard)!;
        o.NearSurfaceHeight = Slice(f.NearSurfaceHeight)!;
        o.ElevatedHazard = Slice(f.ElevatedHazard)!;
        o.ElevatedHeight = Slice(f.ElevatedHeight)!;
        o.BarkHazard = Slice(f.BarkHazard)!;
        o.SurfaceLoad = Slice(f.SurfaceLoad)!;
        o.NearSurfaceLoad = Slice(f.NearSurfaceLoad)!;
        o.ElevatedLoad = Slice(f.ElevatedLoad)!;
        o.BarkLoad = Slice(f.BarkLoad)!;
        o.CanopyHeight = Slice(f.CanopyHeight)!;
        o.CanopyCover = Slice(f.CanopyCover)!;
        o.Curing = Slice(f.Curing)!;
        o.TimeSinceFire = Slice(f.TimeSinceFire)!;
        o.LastFireKind = Slice(f.LastFireKind)!;
        o.FuelClass = Slice(f.FuelClass);
        o.Wrf = Slice(f.Wrf);
        o.CanopyLoad = Slice(f.CanopyLoad);
        o.CanopyHeightEff = Slice(f.CanopyHeightEff);
        o.Flags = Slice(f.Flags);
        o.MoistureOffset = Slice(f.MoistureOffset);
        o.FireCount30 = Slice(f.FireCount30);
        o.FireCountTfi = Slice(f.FireCountTfi);
        o.BreakWidth = Slice(f.BreakWidth);
        if (o is FuelMapExt x && f is FuelMapExt from)
        {
            x.FaBlendW = Slice(from.FaBlendW);
            x.CellContext = Slice(from.CellContext);
            x.SyntheticBurnTime = Slice(from.SyntheticBurnTime);
            x.Severity = Slice(from.Severity);
            FuelBuildContext? bc = from.BuildContext;
            if (bc != null)
                x.BuildContext = new FuelBuildContext { T0 = bc.T0, DroughtFactor = bc.DroughtFactor, Kbdi = bc.Kbdi, Month = bc.Month, Params = bc.Params };
        }
        return o;
    }

    static TElement[]? Slice<TElement>(TElement[]? a) => a == null ? null : (TElement[])a.Clone();
}
