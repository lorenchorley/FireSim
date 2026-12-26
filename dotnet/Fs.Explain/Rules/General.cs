// src/explain/rules/general.ts: the general system notes (spec §10.2 second table), each with key general:<sub>:domain.
using System.Runtime.CompilerServices;
using static Fs.Explain.Rules.Types;

namespace Fs.Explain.Rules;

public static class GeneralRules
{
    const double H = Params.Engine.Hysteresis;

    static Candidate Note(string sub, double x, double y, double score, Values values, double? persistence = null)
    {
        var all = new Values { ["sub"] = sub };
        foreach (var (name, v) in values) all[name] = v;
        var c = new Candidate { Key = $"general:{sub}:domain", X = x, Y = y, Score = score, Severity = InsightSeverity.Info, Values = all };
        if (persistence != null) c.Persistence = persistence;
        return c;
    }

    /// <summary>
    /// Ridge geometry for a wind from <paramref name="windFrom"/>: share of ridge representatives whose crest-normal is
    /// within 45° of windTo, and whether the median lee slope30 exceeds the windward one. Cached per 22.5° sector.
    /// </summary>
    public static RidgeGeo RidgeGeometry(StaticMaps statics, TerrainFeatures features, Terrain terrain, double windFrom, Dictionary<int, RidgeGeo>? cache = null)
    {
        int sector = FsConv.ToInt32(FsConv.Round(Units.WrapDeg(windFrom) / 22.5) % 16);
        if (cache != null && cache.TryGetValue(sector, out var hit)) return hit;
        double to = Units.WrapDeg(sector * 22.5 + 180);
        double n = 0;
        double cross = 0;
        for (int a = 0; a < statics.RidgeReps.Length; a++)
        {
            double cn = statics.CrestNormal(statics.RidgeReps[a], to);
            if (double.IsNaN(cn)) continue;
            n++;
            if (Util.AngDist(cn, to) <= 45) cross++;
        }
        var lee = new List<double>();
        var wind = new List<double>();
        int[] cells = statics.RidgeSlopeCells;
        float[] asp = terrain.AspectDeg;
        for (int a = 0; a < cells.Length; a++)
        {
            int k = cells[a];
            double d = Util.AngDist(asp[k], to);
            if (d <= 45) lee.Add(features.Slope30[k]);
            else if (d >= 135) wind.Add(features.Slope30[k]);
        }
        var r = new RidgeGeo(n != 0 ? cross / n : 0, lee.Count > 0 && wind.Count > 0 && Util.MedianFinite(lee) > Util.MedianFinite(wind));
        if (cache != null) cache[sector] = r;
        return r;
    }

    static readonly ConditionalWeakTable<StaticMaps, Dictionary<int, RidgeGeo>> GeoCache = new();

    static List<Candidate> DetectGeneral(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        var result = new List<Candidate>();
        double hx = ctx.HeadK >= 0 ? ctx.HeadX : ctx.Cx;
        double hy = ctx.HeadK >= 0 ? ctx.HeadY : ctx.Cy;
        if (ctx.NFront > 0)
        {
            // steep: validated = false on ≥ 10 % of front cells because θ > 20°.
            double steep = 0;
            double seen = 0;
            int sk = -1;
            for (int a = 0; a < ctx.NFront; a += ctx.FStride)
            {
                seen++;
                if (ctx.FrontTheta[a] > Params.General.SteepSlopeDeg)
                {
                    steep++;
                    if (sk < 0) sk = ctx.Front[a];
                }
            }
            double share = steep / Math.Max(1, seen);
            double scS = Util.Ge(share, Params.General.SteepShare);
            if (scS >= H && steep * ctx.FStride >= 3) result.Add(Note("steep", ctx.X(sk), ctx.Y(sk), scS, new Values { ["share"] = share }));

            // wind-driven and light-wind at the head.
            if (ctx.NHead > 0)
            {
                // Medians over at most 2048 strided head cells.
                int stride = Math.Max(1, (ctx.NHead + 2047) / 2048);
                var ncBuf = new float[2048];
                var uBuf = new float[2048];
                var medBuf = new float[2048];
                int n = 0;
                double v2 = 0;
                double slow = 0;
                bool hasNc = s.Aux.Nc.Length == ctx.N;
                for (int a = 0; a < ctx.NHead; a += stride)
                {
                    int k = ctx.Head[a];
                    double sp = ctx.WindSpeed(k) * 3.6;
                    ncBuf[n] = hasNc ? s.Aux.Nc[k] : 0;
                    uBuf[n] = (float)sp;
                    n++;
                    if (Deps.FamilyAt(ctx.Fuel, k) == FuelFamily.Vesta2)
                    {
                        v2++;
                        if (sp < Params.General.LightWindMaxKmh) slow++;
                    }
                }
                double mNc = Util.MedianFinite(ncBuf.AsSpan(0, n), medBuf);
                double mU = Util.MedianFinite(uBuf.AsSpan(0, n), medBuf);
                double scW = Util.SoftAnd(Util.Le(mNc, Params.General.WindDrivenMaxNc), Util.Ge(mU, Params.General.WindDrivenMinKmh));
                if (scW >= H) result.Add(Note("wind-driven", hx, hy, scW, new Values { ["nc"] = mNc, ["u10"] = mU / 3.6 }));
                if (v2 > 0)
                {
                    double scL = Util.SoftAnd(Util.Ge(slow / v2, Params.General.LightWindShare), Util.Le(mU, Params.General.LightWindMaxKmh));
                    if (scL >= H) result.Add(Note("light-wind", hx, hy, scL, new Values { ["u10"] = mU / 3.6 }, Params.General.LightWindPersistence));
                }
            }

            // narrow-gully: burning drainage cells narrower than 2Δx_a with θ ≥ 25°.
            double gridM = s.Atmosphere?.Grid.CellSize ?? Params.General.AtmosCellDefaultM;
            StaticMaps st = ctx.Statics;
            byte[] bs = s.Fire.BurnState;
            int best = -1;
            double bw = double.PositiveInfinity;
            double bsc = 0;
            for (int a = 0; a < ctx.NFront; a += ctx.FStride)
            {
                int k = ctx.Front[a];
                if (ctx.Features.Drainage[k] == 0 || bs[k] != (byte)BurnState.Burning) continue;
                double slope = ctx.Terrain.SlopeDeg[k];
                if (slope < Params.General.NarrowGullySlopeDeg * H) continue;
                double w = st.TrenchWidth(k);
                double sc = Util.SoftAnd(Util.Le(w, 2 * gridM), Util.Ge(slope, Params.General.NarrowGullySlopeDeg));
                if (sc > bsc)
                {
                    bsc = sc;
                    best = k;
                    bw = w;
                }
            }
            if (bsc >= H) result.Add(Note("narrow-gully", ctx.X(best), ctx.Y(best), bsc, new Values { ["width"] = bw, ["gridM"] = gridM }));
        }

        // embers-exit: embers leaving the domain > 5 % of ignition-capable embers (10 min).
        EmberStats es = s.EmberStats;
        if (es != null && es.BeyondEdgeHistogram != null)
        {
            double exit = 0;
            double far = 0;
            for (int b = 0; b < es.BeyondEdgeHistogram.Length; b++)
            {
                double v = es.BeyondEdgeHistogram[b];
                exit += v;
                if (v > 0) far = b + 1;
            }
            double share = exit / Math.Max(1, exit + es.Landings10min);
            double sc = Util.Ge(share, Params.General.EmbersExitShare);
            if (sc >= H && exit >= 3) result.Add(Note("embers-exit", hx, hy, sc, new Values { ["share"] = share, ["dKm"] = far }));
        }

        // mountain-wave (P1).
        {
            double windFrom = ctx.AmbientFrom;
            Dictionary<int, RidgeGeo> cache = GeoCache.GetOrCreateValue(ctx.Statics);
            RidgeGeo geo = RidgeGeometry(ctx.Statics, ctx.Features, ctx.Terrain, windFrom, cache);
            AtmosDiagnostics? d = s.AtmosDiag;
            double fr = d?.FrH ?? double.NaN;
            double waveFr = fr >= Params.General.MountainWaveFrLo && fr <= Params.General.MountainWaveFrHi && geo.LeeSteeper ? 2 : 0;
            double waveNight = Util.SoftAnd(Util.Ge(s.Night.Sn, Params.General.MountainWaveSn), Util.Ge(ctx.URidgeMedian, Params.General.MountainWaveURidge));
            double sc = Util.SoftAnd(Util.Ge(geo.Cross, Params.General.MountainWaveCrossShare), Math.Max(waveFr, waveNight));
            if (sc >= H)
            {
                double synthetic = d?.UpperAirSource == UpperAirSource.Synthetic || d?.UpperAirSource == UpperAirSource.None ? 1 : 0;
                result.Add(Note("mountain-wave", ctx.Cx, ctx.Cy, sc, new Values { ["frH"] = fr, ["cross"] = geo.Cross, ["synthetic"] = synthetic }));
            }
        }

        // foehn (P1): 850/700 hPa wind from 250–320° at ≥ 15 m/s on the lee side of the divide.
        if (ctx.Statics.LeeOfDivide)
        {
            if (Explain.Forecast.FoehnAloft(s.Weather) is { } fa) result.Add(Note("foehn", ctx.Cx, ctx.Cy, 2, new Values { ["dirAloft"] = fa.Dir, ["uAloft"] = fa.Speed }));
        }
        return result;
    }

    public static readonly InsightRule[] Rules = [MakeRule(InsightKind.General, DetectGeneral, dedupRadiusM: 0)];
}
