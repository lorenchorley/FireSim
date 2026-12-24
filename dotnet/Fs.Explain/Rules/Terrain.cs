// src/explain/rules/terrain.ts: the terrain detectors (spec §10.2).
// Scores are soft ANDs (1 = threshold); count conditions use the K-th largest per-cell score of the tile (TileTopK).
using System.Runtime.CompilerServices;
using Fs.Solver.Terrain;
using static Fs.Explain.Rules.Types;

namespace Fs.Explain.Rules;

public static class TerrainRules
{
    const double H = Params.Engine.Hysteresis;

    /// <summary>Tile candidates from the context accumulator: score = K-th largest, representative = best cell.</summary>
    static List<Candidate> TileCandidates(CycleContext ctx, string kind, Func<int, int, double, Candidate?> build)
    {
        var result = new List<Candidate>();
        TileTopK acc = ctx.Acc;
        for (int a = 0; a < acc.TouchedCount; a++)
        {
            int t = acc.TouchedTile(a);
            double sc = acc.Score(t);
            if (sc < H) continue;
            Candidate? c = build(t, acc.Cell(t, 0), sc);
            if (c != null)
            {
                if (c.Key.Length == 0) c.Key = ctx.Tiles.Key(kind, t);
                result.Add(c);
            }
        }
        return result;
    }

    /// <summary>Mean of f over the stored top cells of tile t.</summary>
    static double TileMean(CycleContext ctx, int t, Func<int, double> f)
    {
        int n = ctx.Acc.Size(t);
        double s = 0;
        int m = 0;
        for (int r = 0; r < n; r++)
        {
            double v = f(ctx.Acc.Cell(t, r));
            if (!double.IsNaN(v))
            {
                s += v;
                m++;
            }
        }
        return m != 0 ? s / m : double.NaN;
    }

    // ── upslope-run ──

    static List<Candidate> DetectUpslope(CycleContext ctx)
    {
        TileTopK acc = ctx.Acc;
        acc.Reset(ctx.KFor(Params.Upslope.MinCells));
        float[] ros = ctx.S.Fire.Ros;
        for (int a = 0; a < ctx.NFront; a += ctx.FStride)
        {
            int k = ctx.Front[a];
            double up = ctx.Upslope(k);
            if (double.IsNaN(up)) continue;
            double sp = ctx.FrontSpread[a];
            double th = ctx.FrontTheta[a];
            if (th < Params.Upslope.MinSlopeDeg * H) continue;
            acc.Add(k, Util.SoftAnd(Util.AngLe(Util.AngDist(sp, up), Params.Upslope.MaxAngleDeg), Util.Ge(th, Params.Upslope.MinSlopeDeg), Util.Ge(ros[k], Params.Upslope.MinRosMs)));
        }
        return TileCandidates(ctx, "upslope-run", (t, best, score) =>
        {
            double th = TileMean(ctx, t, k => ctx.SlopeAlong(k, ctx.CellSpread[k]));
            double r = TileMean(ctx, t, k => ros[k]);
            double sub = TileMean(ctx, t, ctx.SubgridShare);
            return Cand("", ctx.X(best), ctx.Y(best), score, th >= Params.Upslope.WatchSlopeDeg ? InsightSeverity.Watch : InsightSeverity.Info,
                new Values { ["theta"] = th, ["ros"] = r, ["subgrid"] = sub });
        });
    }

    // ── downslope-backing (+ S43 narrow gully floor, S10 strong downslope wind) ──

    static List<Candidate> DetectDownslope(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        TileTopK acc = ctx.Acc;
        float[] ros = s.Fire.Ros;
        var result = new List<Candidate>();
        // Main trigger.
        acc.Reset(ctx.KFor(Params.Downslope.MinCells));
        var s43 = new Dictionary<int, double>();
        for (int a = 0; a < ctx.NFront; a += ctx.FStride)
        {
            int k = ctx.Front[a];
            double aspect = ctx.Terrain.AspectDeg[k];
            if (double.IsNaN(aspect)) continue;
            double thd = ctx.FrontTheta[a];
            if (thd > Params.Downslope.MaxSlopeDeg * H) continue;
            double sp = ctx.FrontSpread[a];
            double wAlong = Util.Along(s.WindU[k], s.WindV[k], sp) * 3.6;
            double c = Util.SoftAnd(Util.AngLe(Util.AngDist(sp, aspect), Params.Downslope.MaxAngleDeg), Util.Ge(-thd, -Params.Downslope.MaxSlopeDeg), Util.Le(wAlong, Params.Downslope.MaxWindAlongKmh));
            if (c <= 0) continue;
            acc.Add(k, c);
            // S43: within 50 m of a narrow-valley floor whose opposite wall is ≥ 15°.
            if (c >= 1 && ctx.Statics.NarrowDist[k] <= Params.Downslope.S43FloorDistM)
            {
                int f = ctx.Statics.NarrowNearest[k];
                int far = Util.StepCell(ctx.Grid, f, sp, Params.Downslope.S43WallSampleM);
                if (far >= 0)
                {
                    double wall = FsMath.Atan(((double)ctx.Terrain.Elevation[far] - ctx.Terrain.Elevation[f]) / Params.Downslope.S43WallSampleM) * 180 / Math.PI;
                    if (wall >= Params.Downslope.S43OppositeWallDeg)
                    {
                        int t = ctx.Tiles.OfCell(k);
                        s43[t] = Math.Max(s43.GetValueOrDefault(t), wall);
                    }
                }
            }
        }
        result.AddRange(TileCandidates(ctx, "downslope-backing", (t, best, score) =>
        {
            double th = TileMean(ctx, t, k => ctx.SlopeAlong(k, ctx.CellSpread[k]));
            double r = TileMean(ctx, t, k => ros[k]);
            bool hasWall = s43.TryGetValue(t, out double wall);
            double sub = TileMean(ctx, t, ctx.SubgridShare);
            return hasWall
                ? Cand("", ctx.X(best), ctx.Y(best), score, InsightSeverity.Watch, new Values { ["variant"] = "S43", ["theta"] = th, ["ros"] = r, ["wall"] = wall, ["subgrid"] = sub })
                : Cand("", ctx.X(best), ctx.Y(best), score, InsightSeverity.Info, new Values { ["theta"] = th, ["ros"] = r, ["subgrid"] = sub });
        }));
        // S10: strong downslope wind on dry fuel.
        acc.Reset(ctx.KFor(Params.Downslope.S10MinCells));
        for (int a = 0; a < ctx.NFront; a += ctx.FStride)
        {
            int k = ctx.Front[a];
            double aspect = ctx.Terrain.AspectDeg[k];
            if (double.IsNaN(aspect)) continue;
            double slope = ctx.Terrain.SlopeDeg[k];
            if (slope < Params.Downslope.S10MinSlopeDeg * H) continue;
            double u = s.WindU[k];
            double v = s.WindV[k];
            double wd = Util.Along(u, v, aspect) * 3.6;
            if (wd < Params.Downslope.S10MinWindKmh * H) continue;
            double c = Util.SoftAnd(Util.Ge(wd, Params.Downslope.S10MinWindKmh), Util.Ge(slope, Params.Downslope.S10MinSlopeDeg), Util.Le(s.Moisture[k], Params.Downslope.S10MaxMoisture),
                Util.AngLe(Util.AngDist(Util.AzimuthOf(u, v), aspect), Params.Downslope.MaxAngleDeg));
            acc.Add(k, c);
        }
        result.AddRange(TileCandidates(ctx, "downslope-backing", (t, best, score) =>
            Cand("", ctx.X(best), ctx.Y(best), score, InsightSeverity.Watch, new Values
            {
                ["variant"] = "S10",
                ["theta"] = -TileMean(ctx, t, k => ctx.Terrain.SlopeDeg[k]),
                ["windDown"] = TileMean(ctx, t, k => Util.Along(s.WindU[k], s.WindV[k], ctx.Terrain.AspectDeg[k])),
                ["moisture"] = TileMean(ctx, t, k => s.Moisture[k]),
            })));
        return MergeByKey(result.Where(c => c.Score >= H));
    }

    // ── gully-chimney ──

    static List<Candidate> DetectGully(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        if (ctx.NFront == 0) return [];
        byte[] bs = s.Fire.BurnState;
        var result = new List<Candidate>();
        float[] attach = s.Aux.Attach;
        foreach (GullySegment seg in ctx.Statics.Gullies)
        {
            bool lowerBurning = false;
            for (int a = 0; a < seg.LowerThird.Length; a++)
            {
                if (bs[seg.LowerThird[a]] == (byte)BurnState.Burning)
                {
                    lowerBurning = true;
                    break;
                }
            }
            double baseDist = ctx.DistToFire(seg.Base, 2 * Params.Gully.BaseDistM);
            double rFire = lowerBurning ? 2 : Util.Le(baseDist, Params.Gully.BaseDistM);
            if (rFire < H) continue;
            double up = !double.IsNaN(seg.UpAzimuth) ? seg.UpAzimuth : Deps.At(ctx.Features.GullyAxis, seg.Base, double.NaN);
            double wTo = ctx.WindTo(seg.Base);
            double rW = Util.AngLe(Util.AngDist(wTo, up), Params.Gully.MaxWindAngleDeg);
            double rA = Util.SoftAnd(Util.Ge(Deps.At(s.SurfaceHeatFlux, seg.Base, double.NaN), Params.Gully.AnabaticQh), Util.Le(ctx.URidgeMedian, Params.Gully.AnabaticMaxURidge));
            double score = Util.SoftAnd(Util.Ge(seg.AxialMax, Params.Gully.MinAxialSlopeDeg), rFire, Math.Max(rW, rA));
            if (score < H) continue;
            double ae = 0;
            double sub = 0;
            for (int a = 0; a < seg.Cells.Length; a++)
            {
                int q = seg.Cells[a];
                ae = Math.Max(ae, Deps.At(attach, q, 0));
                if (bs[q] == (byte)BurnState.Burning) sub = Math.Max(sub, ctx.SubgridShare(q));
            }
            result.Add(Cand(ctx.Key("gully-chimney", seg.Base), ctx.X(seg.Base), ctx.Y(seg.Base), score, ae >= Params.Gully.DangerAttach ? InsightSeverity.Danger : InsightSeverity.Watch,
                new Values
                {
                    ["axial"] = seg.AxialMax,
                    ["baseDist"] = lowerBurning ? 0 : baseDist,
                    ["attach"] = ae,
                    ["variant"] = rA > rW ? "anabatic" : "wind",
                    ["subgrid"] = sub,
                }));
        }
        return MergeByKey(result);
    }

    // ── eruptive-slope ──

    /// <summary>Attachment score A of §7.6 along azimuth e at cell k (D33): S(θ_e; 22°, 6°)·max(T, 0.4)·W_align.</summary>
    public static double AttachmentScore(CycleContext ctx, int k, double e)
    {
        double th = ctx.SlopeAlong(k, e);
        double sig = 1 / (1 + FsMath.Exp(-4 * (th - Params.Eruptive.AttachCentreDeg) / Params.Eruptive.AttachWidthDeg));
        double tr = Math.Max(Deps.At(ctx.Features.Trench, k, 0), Params.Eruptive.TrenchFloor);
        double u10 = ctx.WindSpeed(k) * 3.6;
        double w = 1;
        if (u10 >= Params.Eruptive.AlignWindKmh)
        {
            double d = Util.AngDist(ctx.WindTo(k), e);
            w = d <= Params.Eruptive.AlignFullDeg ? 1 : d >= Params.Eruptive.AlignHalfDeg ? 0.5
                : 1 - 0.5 * (d - Params.Eruptive.AlignFullDeg) / (Params.Eruptive.AlignHalfDeg - Params.Eruptive.AlignFullDeg);
        }
        return sig * tr * w;
    }

    static List<Candidate> DetectEruptive(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        TileTopK acc = ctx.Acc;
        acc.Reset(ctx.KFor(Params.Eruptive.MinCells));
        double steps = Math.Max(1, Math.Ceiling(Params.Eruptive.RunM / ctx.Cs));
        float[]? mf = s.AtmosDiag?.FireInfluence;
        for (int a = 0; a < ctx.NFront; a += ctx.FStride)
        {
            int k = ctx.Front[a];
            double up = ctx.Upslope(k);
            if (double.IsNaN(up)) continue;
            if (ctx.FrontTheta[a] < 12) continue; // A < 0.03 below 12° (cheap pre-filter)
            double sp = ctx.FrontSpread[a];
            double ang = Util.AngDist(sp, up);
            if (ang > Params.Eruptive.MaxAngleDeg / H) continue;
            double aMin = AttachmentScore(ctx, k, sp);
            for (int st = 1; st <= steps && aMin >= Params.Eruptive.MinA * H; st++)
            {
                int q = Util.StepCell(ctx.Grid, k, sp, st * ctx.Cs);
                if (q < 0) break;
                aMin = Math.Min(aMin, AttachmentScore(ctx, q, sp));
            }
            acc.Add(k, Util.SoftAnd(Util.AngLe(ang, Params.Eruptive.MaxAngleDeg), Util.Ge(aMin, Params.Eruptive.MinA)));
        }
        return TileCandidates(ctx, "eruptive-slope", (t, best, score) =>
        {
            double gMax = 1;
            double aeMax = 0;
            for (int r = 0; r < acc.Size(t); r++)
            {
                int k = acc.Cell(t, r);
                double ae = Deps.At(s.Aux.Attach, k, 0);
                double up = ctx.Upslope(k);
                double m = mf != null && mf.Length == ctx.N ? mf[k] : 0;
                double sRes = m * Math.Min(1, Math.Max(0, Util.Along(s.FireIndU[k], s.FireIndV[k], up) / Params.Eruptive.IndraftScale));
                double g = 1 + (Params.Eruptive.GMax - 1) * ae * (1 - sRes);
                if (g > gMax) gMax = g;
                if (ae > aeMax) aeMax = ae;
            }
            double th = TileMean(ctx, t, k => ctx.SlopeAlong(k, ctx.CellSpread[k]));
            double attachA = TileMean(ctx, t, k => AttachmentScore(ctx, k, ctx.CellSpread[k]));
            bool danger = aeMax >= Params.Eruptive.DangerAE && gMax >= Params.Eruptive.DangerG;
            return Cand("", ctx.X(best), ctx.Y(best), score, danger ? InsightSeverity.Danger : InsightSeverity.Watch,
                new Values { ["theta"] = th, ["A"] = attachA, ["G"] = gMax, ["attachE"] = aeMax, ["subgrid"] = (gMax - 1) / gMax });
        });
    }

    // ── ridge-crest ──

    static List<Candidate> DetectRidgeCrest(CycleContext ctx)
    {
        TileTopK acc = ctx.Acc;
        acc.Reset(1);
        StaticMaps st = ctx.Statics;
        var normals = new Dictionary<int, double>();
        var best = new Dictionary<int, (int R, double D, double U)>();
        for (int a = 0; a < ctx.NFront; a += ctx.FStride)
        {
            int k = ctx.Front[a];
            double d = st.RidgeDist[k];
            if (d > Params.RidgeCrest.DistM / H) continue;
            int r0 = st.RidgeNearest[k];
            if (r0 < 0) continue;
            int r = st.CrestCell(r0);
            double u = ctx.BgSpeed(r);
            if (u * 3.6 < Params.RidgeCrest.MinURidgeKmh * H) continue;
            double wTo = ctx.BgTo(r);
            if (!normals.TryGetValue(r, out double cn)) normals[r] = cn = st.CrestNormal(r, wTo);
            double c = Util.SoftAnd(Util.Le(d, Params.RidgeCrest.DistM), Util.Ge(u * 3.6, Params.RidgeCrest.MinURidgeKmh), Util.AngLe(Util.AngDist(wTo, cn), Params.RidgeCrest.MaxAngleDeg));
            int t = ctx.Tiles.OfCell(r);
            double prev = acc.Size(t) != 0 ? acc.Value(t, 0) : 0;
            acc.Add(r, c, t);
            if (c > prev) best[t] = (r, d, u);
        }
        return TileCandidates(ctx, "ridge-crest", (t, rc, score) =>
        {
            bool has = best.TryGetValue(t, out var b);
            return Cand("", ctx.X(rc), ctx.Y(rc), score, InsightSeverity.Watch, new Values { ["uRidge"] = has ? b.U : ctx.BgSpeed(rc), ["dist"] = has ? b.D : 0 });
        });
    }

    // ── lee-slope-eddy ──

    static List<Candidate> DetectLeeEddy(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        if (ctx.NFront == 0 || s.Aux.Sep.Length != ctx.N) return [];
        TileTopK acc = ctx.Acc;
        acc.Reset(Params.LeeEddy.MinCells);
        float[] sep = s.Aux.Sep;
        byte[] bs = s.Fire.BurnState;
        var burningTile = new HashSet<int>();
        Tiles tl = ctx.Tiles;
        GridSpec g = ctx.Grid;
        double cpt = tl.CellsPerTile;
        for (int t = 0; t < tl.Count; t++)
        {
            // Burning cells are at distance 0, so tiles beyond 500 m of the fire hold no candidate.
            if (ctx.TileFireDist(t) > Params.LeeEddy.AheadM) continue;
            int i0 = FsConv.ToInt32(Math.Floor(tl.Tx(t) * cpt));
            int j0 = FsConv.ToInt32(Math.Floor(tl.Ty(t) * cpt));
            int i1 = FsConv.ToInt32(Math.Min(g.Nx, Math.Floor((tl.Tx(t) + 1) * cpt)));
            int j1 = FsConv.ToInt32(Math.Min(g.Ny, Math.Floor((tl.Ty(t) + 1) * cpt)));
            for (int j = j0; j < j1; j++)
            {
                for (int k = j * g.Nx + i0, e = j * g.Nx + i1; k < e; k++)
                {
                    double v = sep[k];
                    if (!(v >= Params.LeeEddy.MinSep * H)) continue;
                    bool burning = bs[k] == (byte)BurnState.Burning;
                    if (!burning)
                    {
                        if (bs[k] != (byte)BurnState.Unburnt) continue;
                        if (ctx.DistToFire(k, Params.LeeEddy.AheadM * 2) > Params.LeeEddy.AheadM) continue;
                    }
                    double c = Util.Ge(v, Params.LeeEddy.MinSep);
                    acc.Add(k, c, t);
                    if (burning && c >= 1) burningTile.Add(t);
                }
            }
        }
        return TileCandidates(ctx, "lee-slope-eddy", (t, best, score) =>
        {
            double ur = s.URidge[best];
            return Cand("", ctx.X(best), ctx.Y(best), score, burningTile.Contains(t) ? InsightSeverity.Watch : InsightSeverity.Info, new Values
            {
                ["sep"] = acc.Value(t, 0),
                ["uRidge"] = !double.IsNaN(ur) ? ur : ctx.URidgeMedian,
                ["slope"] = ctx.Terrain.SlopeDeg[best],
            });
        });
    }

    // ── vorticity-lateral-spread (P1) ──

    static double VlsRate(double v) => 0.4 + 2.4 * Math.Min(1, Math.Max(0, (v - 0.5) / 0.5));

    static List<Candidate> DetectVls(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        FireAux aux = s.Aux;
        if (aux.Vls.Length != ctx.N) return [];
        TileTopK acc = ctx.Acc;
        var result = new List<Candidate>();
        // Active zones.
        if (aux.VlsActive.Length == ctx.N)
        {
            acc.Reset(Params.Vls.MinCells);
            for (int k = 0; k < ctx.N; k++)
            {
                if (aux.VlsActive[k] != 0) acc.Add(k, 2 * Math.Min(1, aux.Vls[k] / Params.Vls.MinVls));
            }
            result.AddRange(TileCandidates(ctx, "vorticity-lateral-spread", (t, best, score) =>
            {
                double v = acc.Value(t, 0);
                double ur = s.URidge[best];
                return Cand("", ctx.X(best), ctx.Y(best), score, InsightSeverity.Danger, new Values { ["vls"] = v, ["rl"] = VlsRate(v), ["uRidge"] = !double.IsNaN(ur) ? ur : ctx.URidgeMedian });
            }));
        }
        // Pre-warning: VLS ≥ 0.5 terrain within 1 km downwind of the head, U_ridge ≥ 5 m/s there.
        if (ctx.NHead > 0)
        {
            acc.Reset(Params.Vls.MinCells);
            double steps = Math.Ceiling(Params.Vls.LookM / ctx.Cs);
            int stride = Math.Max(1, (ctx.NHead + 47) / 48);
            GridSpec g = ctx.Grid;
            int mark = ctx.NextStamp();
            int[] stamp = ctx.Stamp;
            for (int a = 0; a < ctx.NHead; a += stride)
            {
                int h = ctx.Head[a];
                double wTo = ctx.WindTo(h);
                if (double.IsNaN(wTo)) continue;
                double ux = FsMath.Sin(wTo * Math.PI / 180);
                double uy = FsMath.Cos(wTo * Math.PI / 180);
                int jh = h / g.Nx;
                int ih = h - jh * g.Nx;
                for (int st = 1; st <= steps; st++)
                {
                    for (double lat = -Params.Vls.LateralCells; lat <= Params.Vls.LateralCells; lat++)
                    {
                        double i = FsConv.Round(ih + ux * st + uy * lat);
                        double j = FsConv.Round(jh + uy * st - ux * lat);
                        if (i < 0 || j < 0 || i >= g.Nx || j >= g.Ny) continue;
                        int k = FsConv.ToInt32(j * g.Nx + i);
                        if (stamp[k] == mark) continue;
                        stamp[k] = mark;
                        if (s.Fire.BurnState[k] != (byte)BurnState.Unburnt) continue;
                        double v = aux.Vls[k];
                        double ur = s.URidge[k];
                        if (!(v >= Params.Vls.MinVls * H) || !(ur >= Params.Vls.MinURidge * H)) continue;
                        acc.Add(k, Util.SoftAnd(Util.Ge(v, Params.Vls.MinVls), Util.Ge(ur, Params.Vls.MinURidge)));
                    }
                }
            }
            result.AddRange(TileCandidates(ctx, "vorticity-lateral-spread", (t, best, score) =>
            {
                double v = acc.Value(t, 0);
                return Cand("", ctx.X(best), ctx.Y(best), score, InsightSeverity.Watch, new Values { ["variant"] = "pre", ["vls"] = v, ["rl"] = VlsRate(v), ["uRidge"] = s.URidge[best] });
            }));
        }
        return MergeByKey(result);
    }

    // ── saddle-channelling ──

    static List<Candidate> DetectSaddle(CycleContext ctx)
    {
        if (ctx.NHead == 0) return [];
        TileTopK acc = ctx.Acc;
        acc.Reset(1);
        int[] sd = ctx.Statics.SaddleReps;
        var info = new Dictionary<int, (double D, double U)>();
        for (int a = 0; a < sd.Length; a++)
        {
            int k = sd[a];
            if (ctx.TileFireDist(ctx.Tiles.OfCell(k)) > Params.Saddle.DistM / H) continue;
            double u = ctx.BgSpeed(k);
            if (u * 3.6 < Params.Saddle.MinURidgeKmh * H) continue;
            int h = ctx.HeadHash.Nearest(ctx.X(k), ctx.Y(k), Params.Saddle.DistM / H);
            if (h < 0) continue;
            double d = ctx.HeadHash.LastDist;
            double dir = ctx.CellSpread[h];
            double c = Util.SoftAnd(Util.Le(d, Params.Saddle.DistM), Util.AngLe(Util.AngDist(dir, Util.CellAzimuth(ctx.Grid, h, k)), Params.Saddle.MaxAngleDeg), Util.Ge(u * 3.6, Params.Saddle.MinURidgeKmh));
            int t = ctx.Tiles.OfCell(k);
            double prev = acc.Size(t) != 0 ? acc.Value(t, 0) : 0;
            acc.Add(k, c, t);
            if (c > prev) info[t] = (d, u);
        }
        return TileCandidates(ctx, "saddle-channelling", (t, best, score) =>
        {
            var i = info[t];
            return Cand("", ctx.X(best), ctx.Y(best), score, InsightSeverity.Watch, new Values { ["dist"] = i.D, ["uRidge"] = i.U });
        });
    }

    // ── valley-channelling ──

    /// <summary>Ridge-top wind direction FROM: vector mean of the background wind over the ridge representatives.</summary>
    static double RidgeWindFrom(CycleContext ctx)
    {
        int[] r = ctx.Statics.RidgeReps;
        double u = 0;
        double v = 0;
        for (int a = 0; a < r.Length; a++)
        {
            u += ctx.S.WindBgU[r[a]];
            v += ctx.S.WindBgV[r[a]];
        }
        if (r.Length == 0 || u * u + v * v < 1e-6) return ctx.AmbientFrom;
        return Units.UvToWind(u, v).Dir;
    }

    static List<Candidate> DetectValley(CycleContext ctx)
    {
        if (ctx.NFront == 0) return [];
        TileTopK acc = ctx.Acc;
        acc.Reset(Params.Valley.MinCells);
        double rdir = RidgeWindFrom(ctx);
        int[] cells = ctx.Statics.ValleyFloorCells;
        SimStateView s = ctx.S;
        for (int a = 0; a < cells.Length; a++)
        {
            int k = cells[a];
            if (ctx.TileFireDist(ctx.Tiles.OfCell(k)) > Params.Valley.FireDistM) continue;
            double d = ctx.DistToFire(k, Params.Valley.FireDistM * 1.5);
            if (d > Params.Valley.FireDistM / H) continue;
            double u = s.WindU[k];
            double v = s.WindV[k];
            double sp = Math.Sqrt(u * u + v * v);
            double dir = Util.AzimuthOf(-u, -v);
            double c = Util.SoftAnd(Util.Le(d, Params.Valley.FireDistM), Util.Ge(Util.AngDist(dir, rdir), Params.Valley.MinDiffDeg),
                Util.Ge(ctx.Derived.LocalRelief[k], Params.Valley.MinReliefM), Util.Ge(sp, Params.Valley.MinFloorWindMs));
            acc.Add(k, c);
        }
        return TileCandidates(ctx, "valley-channelling", (_, best, score) =>
        {
            var (sp, dir) = Units.UvToWind(s.WindU[best], s.WindV[best]);
            return Cand("", ctx.X(best), ctx.Y(best), score, InsightSeverity.Info, new Values
            {
                ["floorDir"] = dir,
                ["floorSpeed"] = sp,
                ["ridgeDir"] = rdir,
                ["diff"] = Util.AngDist(dir, rdir),
                ["relief"] = ctx.Derived.LocalRelief[best],
            });
        });
    }

    // ── ridge-speed-up (P1) ──

    static readonly ConditionalWeakTable<StaticMaps, Dictionary<int, double>> SpeedUpCache = new();

    /// <summary>Speed-up (fraction) of the background wind at crest cell r: 3-D tiers from the field, fast tier analytic.</summary>
    public static double CrestSpeedUp(CycleContext ctx, int r)
    {
        double uC = ctx.BgSpeed(r);
        double to = ctx.BgTo(r);
        if (double.IsNaN(to)) return 0;
        double from = Units.WrapDeg(to + 180);
        if (ctx.S.Tier != QualityTier.Fast)
        {
            int q = -1;
            for (double d = Params.RidgeSpeedUp.UpwindM; d >= ctx.Cs && q < 0; d -= ctx.Cs) q = Util.StepCell(ctx.Grid, r, from, d);
            if (q < 0) return 0;
            double uU = ctx.BgSpeed(q);
            return uU > 0.1 ? uC / uU - 1 : 0;
        }
        // Fast tier: analytic ΔS = min(2H/L, 1) (Jackson & Hunt), H = crest − lowest point within 2 km upwind,
        // L = horizontal distance from the crest to where the terrain has dropped by H/2. Terrain-only: cached per
        // crest cell and 10° wind sector.
        int sector = FsConv.ToInt32(FsConv.Round(from / 10) % 36);
        int key = r * 36 + sector;
        if (SpeedUpCache.TryGetValue(ctx.Statics, out var m) && m.TryGetValue(key, out double hit)) return hit;
        double v = AnalyticSpeedUp(ctx, r, sector * 10);
        SpeedUpCache.GetOrCreateValue(ctx.Statics)[key] = v;
        return v;
    }

    static double AnalyticSpeedUp(CycleContext ctx, int r, double from)
    {
        float[] z = ctx.Terrain.Elevation;
        double zc = z[r];
        double zMin = zc;
        double n = Math.Ceiling(2 * Params.RidgeSpeedUp.UpwindM / ctx.Cs);
        for (int st = 1; st <= n; st++)
        {
            int q = Util.StepCell(ctx.Grid, r, from, st * ctx.Cs);
            if (q < 0) break;
            zMin = Math.Min(zMin, z[q]);
        }
        double hh = zc - zMin;
        if (!(hh > 5)) return 0;
        double l = n * ctx.Cs;
        for (int st = 1; st <= n; st++)
        {
            int q = Util.StepCell(ctx.Grid, r, from, st * ctx.Cs);
            if (q < 0) break;
            if (z[q] <= zc - hh / 2)
            {
                l = st * ctx.Cs;
                break;
            }
        }
        return Math.Min(2 * hh / l, 1);
    }

    static List<Candidate> DetectRidgeSpeedUp(CycleContext ctx)
    {
        if (ctx.NFront == 0) return [];
        TileTopK acc = ctx.Acc;
        acc.Reset(1);
        int[] reps = ctx.Statics.RidgeReps;
        var su = new Dictionary<int, double>();
        for (int a = 0; a < reps.Length; a++)
        {
            int r = reps[a];
            if (ctx.TileFireDist(ctx.Tiles.OfCell(r)) > Params.RidgeSpeedUp.FireDistM) continue;
            if (ctx.S.Fire.BurnState[r] != (byte)BurnState.Unburnt) continue;
            double d = ctx.DistToFire(r, 2 * Params.RidgeSpeedUp.FireDistM);
            if (d > Params.RidgeSpeedUp.FireDistM / H) continue;
            double uC = ctx.BgSpeed(r);
            if (uC < Params.RidgeSpeedUp.MinCrestWindMs * H) continue;
            double x = CrestSpeedUp(ctx, r);
            su[r] = x;
            acc.Add(r, Util.SoftAnd(Util.Le(d, Params.RidgeSpeedUp.FireDistM), Util.Ge(x, Params.RidgeSpeedUp.MinSpeedUp), Util.Ge(uC, Params.RidgeSpeedUp.MinCrestWindMs)));
        }
        return TileCandidates(ctx, "ridge-speed-up", (_, best, score) =>
            Cand("", ctx.X(best), ctx.Y(best), score, InsightSeverity.Info, new Values { ["speedUp"] = su.GetValueOrDefault(best), ["uCrest"] = ctx.BgSpeed(best) }));
    }

    public static readonly InsightRule[] Rules =
    [
        MakeRule(InsightKind.UpslopeRun, DetectUpslope),
        MakeRule(InsightKind.DownslopeBacking, DetectDownslope),
        MakeRule(InsightKind.GullyChimney, DetectGully),
        MakeRule(InsightKind.EruptiveSlope, DetectEruptive),
        MakeRule(InsightKind.RidgeCrest, DetectRidgeCrest),
        MakeRule(InsightKind.LeeSlopeEddy, DetectLeeEddy),
        MakeRule(InsightKind.VorticityLateralSpread, DetectVls, priority: "P1"),
        MakeRule(InsightKind.SaddleChannelling, DetectSaddle),
        MakeRule(InsightKind.ValleyChannelling, DetectValley),
        MakeRule(InsightKind.RidgeSpeedUp, DetectRidgeSpeedUp, priority: "P1"),
    ];
}
