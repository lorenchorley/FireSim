// src/explain/rules/fire.ts: the fire, ember and fuel detectors (spec §10.2). Event cards use persistence 1.
using Fs.Solver.Fire.Models;
using static Fs.Explain.Rules.Types;

namespace Fs.Explain.Rules;

public static class FireRules
{
    const double H = Params.Engine.Hysteresis;

    // ── spotting ──

    /// <summary>AFDRS spotting envelope (m) at the head: ROS m/h, U10 km/h, surface FHS (spec §6.10).</summary>
    static double HeadSpotting(CycleContext ctx)
    {
        int k = ctx.HeadK;
        if (k < 0) return double.NaN;
        return Spotting.SpottingEnvelope(ctx.HeadRos * 3600, ctx.WindSpeed(k) * 3.6, ctx.Fuel.SurfaceHazard[k]);
    }

    /// <summary>Adds the operational estimate S, or says that there is none because the fire has stopped.</summary>
    static Values WithEstimate(CycleContext ctx, Values v)
    {
        if (ctx.FireStopped) v["stopped"] = 1;
        else v["S"] = HeadSpotting(ctx);
        return v;
    }

    static List<Candidate> DetectSpotting(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        if (ctx.NFront == 0) return [];
        var result = new List<Candidate>();
        double d = s.EmberStats?.MaxIgnitableDistance10min ?? 0;
        if (d >= Params.Spotting.AheadM * H && ctx.HeadK >= 0)
        {
            result.Add(Cand(ctx.Key("spotting", ctx.HeadK), ctx.HeadX, ctx.HeadY, Util.Ge(d, Params.Spotting.AheadM), InsightSeverity.Watch,
                WithEstimate(ctx, new Values { ["d"] = d })));
        }
        // Bark variant: front cells with BH ≥ 3, U10 ≥ 30 km/h, M ≤ 7. Not in the TypeScript: none when nothing burns.
        if (ctx.NothingBurns) return MergeByKey(result);
        TileTopK acc = ctx.Acc;
        acc.Reset(ctx.KFor(Params.Spotting.MinCells));
        for (int a = 0; a < ctx.NFront; a += ctx.FStride)
        {
            int k = ctx.Front[a];
            double bh = ctx.Fuel.BarkHazard[k];
            if (bh < Params.Spotting.MinBark * H) continue;
            double u = ctx.WindSpeed(k) * 3.6;
            acc.Add(k, Util.SoftAnd(Util.Ge(bh, Params.Spotting.MinBark), Util.Ge(u, Params.Spotting.MinU10Kmh), Util.Le(s.Moisture[k], Params.Spotting.MaxMoisture)));
        }
        for (int a = 0; a < acc.TouchedCount; a++)
        {
            int t = acc.TouchedTile(a);
            double sc = acc.Score(t);
            if (sc < H) continue;
            int k = acc.Cell(t, 0);
            result.Add(Cand(ctx.Tiles.Key("spotting", t), ctx.X(k), ctx.Y(k), sc, InsightSeverity.Watch, WithEstimate(ctx, new Values
            {
                ["variant"] = "bark",
                ["bark"] = ctx.Fuel.BarkHazard[k],
                ["u10"] = ctx.WindSpeed(k),
                ["moisture"] = s.Moisture[k],
            })));
        }
        return MergeByKey(result);
    }

    // ── spot-fire ──

    static string? EmberWords(EmberClass c) => c switch
    {
        EmberClass.Flake => "a burning bark flake",
        EmberClass.Ribbon => "a burning ribbon of bark",
        EmberClass.Leaf => "a burning leaf",
        EmberClass.Twig => "a burning twig",
        EmberClass.Heavy => "a burning piece of heavy fuel",
        _ => null,
    };

    /// <summary>"a burning ribbon of bark on the ridge" from the spot's provenance.</summary>
    static string SpotSource(CycleContext ctx, SpotFire sp)
    {
        string what = (sp.EmberClass is { } ec ? EmberWords(ec) : null) ?? "a burning ember";
        if (sp.SourceX is not { } sx || sp.SourceY is not { } sy) return what;
        int k = Util.CellIndexAt(ctx.Grid, sx, sy);
        if (k < 0) return what;
        var lf = (Landform)ctx.Terrain.Landform[k];
        string where =
            lf == Landform.Ridge || lf == Landform.Peak || lf == Landform.Spur || ctx.Features.Ridge[k] != 0
                ? "on the ridge"
                : lf == Landform.Gully || lf == Landform.ValleyFloor
                    ? "in the gully"
                    : ctx.Terrain.SlopeDeg[k] >= 10
                        ? "on the slope"
                        : "at the fire edge";
        return $"{what} {where}";
    }

    static List<Candidate> DetectSpotFire(CycleContext ctx)
    {
        var best = new OrderedDictionary<string, Candidate>(StringComparer.Ordinal);
        foreach (SpotFire sp in ctx.NewSpots)
        {
            if (!(sp.Distance >= Params.SpotFire.MinDistM * H)) continue;
            int t = ctx.Tiles.OfPoint(sp.X, sp.Y);
            string key = ctx.Tiles.Key("spot-fire", t);
            var c = new Candidate
            {
                Key = key,
                X = sp.X,
                Y = sp.Y,
                Score = Util.Ge(sp.Distance, Params.SpotFire.MinDistM),
                Severity = sp.Distance >= Params.SpotFire.WatchDistM ? InsightSeverity.Watch : InsightSeverity.Info,
                Values = new Values
                {
                    ["travel"] = sp.Travel,
                    ["dist"] = sp.Distance,
                    ["flightTime"] = sp.FlightTime ?? double.NaN,
                    ["height"] = sp.MaxHeightAGL ?? double.NaN,
                    ["moisture"] = sp.LandingMoisture ?? double.NaN,
                    ["src"] = SpotSource(ctx, sp),
                },
                Cooldown = Params.SpotFire.CooldownS,
            };
            if (!best.TryGetValue(key, out var o) || sp.Distance > o.Values["dist"].Number) best[key] = c;
        }
        return [.. best.Values];
    }

    // ── mass-spotting ──

    static List<Candidate> DetectMassSpotting(CycleContext ctx)
    {
        List<SpotFire> spots = ctx.S.SpotFires;
        var recent = new List<SpotFire>();
        for (int a = spots.Count - 1; a >= 0 && recent.Count < 400; a--)
        {
            SpotFire sp = spots[a];
            if (sp.Time >= ctx.T - Params.MassSpotting.WindowS && sp.Time <= ctx.T + 1) recent.Add(sp);
        }
        if (recent.Count < Params.MassSpotting.MinCount * H) return [];
        int bestN = 0;
        SpotFire? best = null;
        double r2 = Params.MassSpotting.RadiusM * Params.MassSpotting.RadiusM;
        foreach (SpotFire p in recent)
        {
            int n = 0;
            foreach (SpotFire q in recent)
            {
                double dx = p.X - q.X;
                double dy = p.Y - q.Y;
                if (dx * dx + dy * dy <= r2) n++;
            }
            if (n > bestN || (n == bestN && best != null && p.Id < best.Id))
            {
                bestN = n;
                best = p;
            }
        }
        if (best == null || bestN < Params.MassSpotting.MinCount * H) return [];
        return [Cand(ctx.Tiles.Key("mass-spotting", ctx.Tiles.OfPoint(best.X, best.Y)), best.X, best.Y, Util.Ge(bestN, Params.MassSpotting.MinCount), InsightSeverity.Danger,
            new Values { ["count"] = bestN })];
    }

    // ── junction-zone ──

    static List<Candidate> DetectJunction(CycleContext ctx)
    {
        if (ctx.NFront < 4) return [];
        GridSpec g = ctx.Grid;
        int nx = g.Nx;
        byte[] bs = ctx.S.Fire.BurnState;
        CellHash hash = ctx.FrontHash;
        var range = new int[4];
        int stride = FsConv.ToInt32(Math.Max(1, Math.Ceiling(ctx.NFront / Params.Junction.MaxProbe)));
        double rMax = Params.Junction.MaxGapM / H;
        double rMaxC = rMax / g.CellSize;
        // Cheap dot-product pre-filters (no trigonometry) before the exact angles: facing within 45°/H, normals at least
        // 180° − 60°/H apart.
        double cosFace = FsMath.Cos(Params.Junction.FaceAngleDeg / H * Math.PI / 180);
        double cosOpp = FsMath.Cos((180 - Params.Junction.WatchAlphaDeg / H) * Math.PI / 180);
        float[] cnx = ctx.CellNx;
        float[] cny = ctx.CellNy;
        var best = new OrderedDictionary<int, Candidate>();
        var alphas = new Dictionary<int, List<double>>();
        bool UnburntAt(double fi, double fj)
        {
            double i = FsConv.Round(fi);
            double j = FsConv.Round(fj);
            return i >= 0 && j >= 0 && i < g.Nx && j < g.Ny && bs[FsConv.ToInt32(j * nx + i)] == (byte)BurnState.Unburnt;
        }
        for (int a = 0; a < ctx.NFront; a += stride)
        {
            int p = ctx.Front[a];
            double np = ctx.FrontNormal[a];
            if (double.IsNaN(np)) continue;
            double pnx = cnx[p];
            double pny = cny[p];
            int jp = p / nx;
            int ip = p - jp * nx;
            hash.BucketRange(ctx.X(p), ctx.Y(p), rMax, range);
            for (int bj = range[2]; bj <= range[3]; bj++)
            {
                for (int bi = range[0]; bi <= range[1]; bi++)
                {
                    int b = bj * hash.Bnx + bi;
                    // Dense fronts: the partner cells are subsampled with the same stride as the probes.
                    for (int e = hash.BucketStart(b), end = hash.BucketEnd(b); e < end; e += stride)
                    {
                        int q = hash.Item(e);
                        if (stride == 1 ? q <= p : q == p) continue;
                        int jq = q / nx;
                        int iq = q - jq * nx;
                        double dx = iq - ip;
                        double dy = jq - jp;
                        double dc2 = dx * dx + dy * dy;
                        if (dc2 < 6.25 || dc2 > rMaxC * rMaxC) continue;
                        double dc = Math.Sqrt(dc2);
                        double qnx = cnx[q];
                        double qny = cny[q];
                        if (pnx * dx + pny * dy < cosFace * dc || -(qnx * dx + qny * dy) < cosFace * dc || pnx * qnx + pny * qny > cosOpp) continue;
                        double d = dc * g.CellSize;
                        double nq = ctx.CellNormal[q];
                        double az = Util.AzimuthOf(dx, dy);
                        double f1 = Util.AngDist(np, az);
                        if (f1 > Params.Junction.FaceAngleDeg / H) continue;
                        double f2 = Util.AngDist(nq, az + 180);
                        if (f2 > Params.Junction.FaceAngleDeg / H) continue;
                        double alpha = 180 - Util.AngDist(np, nq);
                        if (alpha > Params.Junction.WatchAlphaDeg / H) continue;
                        if (!UnburntAt(ip + 0.5 * dx, jp + 0.5 * dy) || !UnburntAt(ip + 0.25 * dx, jp + 0.25 * dy) || !UnburntAt(ip + 0.75 * dx, jp + 0.75 * dy)) continue;
                        double face = Util.SoftAnd(Util.AngLe(f1, Params.Junction.FaceAngleDeg), Util.AngLe(f2, Params.Junction.FaceAngleDeg));
                        double cD = Util.SoftAnd(face, Util.Le(alpha, Params.Junction.MaxAlphaDeg), Util.Le(d, Params.Junction.MaxGapM));
                        double cW = Util.SoftAnd(face, Util.Le(alpha, Params.Junction.WatchAlphaDeg), Util.Le(d, Params.Junction.WatchGapM));
                        bool danger = cD >= 1;
                        double score = danger ? cD : Math.Max(cD, cW);
                        if (score < H) continue;
                        double mx = g.X0 + (ip + 0.5 * dx) * g.CellSize;
                        double my = g.Y0 + (jp + 0.5 * dy) * g.CellSize;
                        int t = ctx.Tiles.OfPoint(mx, my);
                        if (!alphas.TryGetValue(t, out var al)) alphas[t] = al = [];
                        al.Add(alpha);
                        bool has = best.TryGetValue(t, out var o);
                        bool oDanger = has && o!.Severity == InsightSeverity.Danger;
                        if (has && ((oDanger && !danger) || (oDanger == danger && o!.Score >= score))) continue;
                        InsightSeverity sev = danger ? InsightSeverity.Danger : InsightSeverity.Watch;
                        best[t] = Cand(ctx.Tiles.Key("junction-zone", t), mx, my, score, sev, new Values { ["alpha"] = alpha, ["gap"] = d, ["factor"] = 1 });
                    }
                }
            }
        }
        // Report the median included angle of the qualifying pairs (robust to distorted normals near the vertex).
        foreach (var (t, c) in best)
        {
            List<double> al = alphas[t];
            al.Sort();
            double alpha = al[al.Count >> 1];
            c.Values["alpha"] = alpha;
            c.Values["factor"] = Math.Min(Params.Junction.FactorCap, 1 / Math.Max(1e-6, FsMath.Sin(alpha / 2 * Math.PI / 180)));
        }
        return [.. best.Values];
    }

    // ── plume-dominated ──

    static List<Candidate> DetectPlume(CycleContext ctx)
    {
        if (ctx.NHead == 0 || ctx.S.Aux.Nc.Length != ctx.N) return [];
        double k0 = Math.Max(1, Math.Ceiling(Params.Plume.MinLengthM / ctx.Cs));
        TileTopK acc = ctx.Acc;
        acc.Reset(k0);
        int t = ctx.Tiles.OfCell(ctx.HeadK);
        int nOn = 0;
        for (int a = 0; a < ctx.NHead; a++)
        {
            int k = ctx.Head[a];
            double nc = ctx.S.Aux.Nc[k];
            if (nc >= Params.Plume.MinNc) nOn++;
            acc.Add(k, Util.Ge(nc, Params.Plume.MinNc), t);
        }
        double sc = acc.Score(t);
        if (sc < H) return [];
        return [Cand(ctx.Tiles.Key("plume-dominated", t), ctx.HeadX, ctx.HeadY, sc, InsightSeverity.Watch, new Values { ["nc"] = acc.Value(t, 0), ["lengthM"] = nOn * ctx.Cs })];
    }

    // ── fire-induced-wind (P1) ──

    static List<Candidate> DetectFireWind(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        if (!(s.Coupling > 0) || ctx.NFront == 0) return [];
        double n = 0;
        double m = 0;
        double sum = 0;
        float[] tArr = s.Fire.ArrivalTime;
        double fresh = ctx.T - Params.FireWind.MinAgeS;
        for (int a = 0; a < ctx.NFront; a += ctx.FStride)
        {
            int k = ctx.Front[a];
            if (tArr[k] > fresh) continue; // U_fireInd still from before arrival (head-corrected unburnt cell)
            m++;
            double fu = s.FireIndU[k];
            double fv = s.FireIndV[k];
            double fi2 = fu * fu + fv * fv;
            if (fi2 < Params.FireWind.MinAbsMs * Params.FireWind.MinAbsMs) continue;
            double bu = s.WindBgU[k];
            double bv = s.WindBgV[k];
            if (fi2 >= Params.FireWind.RelBg * Params.FireWind.RelBg * (bu * bu + bv * bv))
            {
                n++;
                sum += Math.Sqrt(fi2);
            }
        }
        double share = n / Math.Max(1, m);
        double sc = Util.Ge(share, Params.FireWind.MinShare);
        if (sc < H || ctx.HeadK < 0) return [];
        return [Cand(ctx.Key("fire-induced-wind", ctx.HeadK), ctx.HeadX, ctx.HeadY, sc, InsightSeverity.Watch, new Values { ["fw"] = n != 0 ? sum / n : 0, ["share"] = share })];
    }

    // ── crown-fire ──

    static List<Candidate> DetectCrown(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        TileTopK acc = ctx.Acc;
        acc.Reset(ctx.KFor(Params.Crown.MinCells));
        float[] intensity = s.Fire.Intensity;
        float[] flame = s.Fire.FlameHeight;
        float[] cfb = s.Aux.Cfb;
        for (int a = 0; a < ctx.NFront; a += ctx.FStride)
        {
            int k = ctx.Front[a];
            double ik = intensity[k];
            if (ik < Params.Crown.IGate * H && !(Deps.At(cfb, k, 0) >= Params.Crown.Cfb * H)) continue;
            double hoe = Deps.CanopyHeightEffAt(ctx.Fuel, k);
            double gated = hoe > 0 ? Util.SoftAnd(Util.Ge(flame[k], Params.Crown.FhRatio * hoe), Util.Ge(ik, Params.Crown.IGate)) : 0;
            acc.Add(k, Math.Max(Math.Max(Util.Ge(ik, Params.Crown.ICrown), gated), Util.Ge(Deps.At(cfb, k, 0), Params.Crown.Cfb)));
        }
        var result = new List<Candidate>();
        for (int a = 0; a < acc.TouchedCount; a++)
        {
            int t = acc.TouchedTile(a);
            double sc = acc.Score(t);
            if (sc < H) continue;
            double iMax = 0;
            double fhMax = 0;
            for (int r = 0; r < acc.Size(t); r++)
            {
                int k = acc.Cell(t, r);
                iMax = Math.Max(iMax, intensity[k]);
                fhMax = Math.Max(fhMax, flame[k]);
            }
            int k0 = acc.Cell(t, 0);
            result.Add(Cand(ctx.Tiles.Key("crown-fire", t), ctx.X(k0), ctx.Y(k0), sc, InsightSeverity.Danger, new Values { ["intensity"] = iMax, ["flameHeight"] = fhMax }));
        }
        return result;
    }

    // ── heavy-fuel ──

    static List<Candidate> DetectHeavyFuel(CycleContext ctx)
    {
        FuelMap fuel = ctx.Fuel;
        TileTopK acc = ctx.Acc;
        acc.Reset(ctx.KFor(Params.HeavyFuel.MinCells));
        ushort[]? flags = fuel.Flags;
        for (int a = 0; a < ctx.NFront; a += ctx.FStride)
        {
            int k = ctx.Front[a];
            double c = Math.Max(Math.Max(Util.Ge(fuel.SurfaceHazard[k], Params.HeavyFuel.FhsS), Util.Ge(fuel.BarkHazard[k], Params.HeavyFuel.Bark)), Util.Ge(fuel.ElevatedHazard[k], Params.HeavyFuel.FhsEl));
            if (flags != null && (flags[k] & (int)FuelFlag.HeavyFuel) != 0) c = Math.Max(c, 1);
            if (c >= H) acc.Add(k, c);
        }
        var result = new List<Candidate>();
        float[] flame = ctx.S.Fire.FlameHeight;
        for (int a = 0; a < acc.TouchedCount; a++)
        {
            int t = acc.TouchedTile(a);
            double sc = acc.Score(t);
            if (sc < H) continue;
            double fh = 0;
            for (int r = 0; r < acc.Size(t); r++) fh = Math.Max(fh, flame[acc.Cell(t, r)]);
            int k0 = acc.Cell(t, 0);
            result.Add(Cand(ctx.Tiles.Key("heavy-fuel", t), ctx.X(k0), ctx.Y(k0), sc, fh >= Params.HeavyFuel.WatchFlameM ? InsightSeverity.Watch : InsightSeverity.Info,
                new Values { ["flameHeight"] = fh }));
        }
        return result;
    }

    // ── recent-burn ──

    static List<Candidate> DetectRecentBurn(CycleContext ctx)
    {
        if (ctx.NHead == 0) return [];
        StaticMaps st = ctx.Statics;
        TileTopK acc = ctx.Acc;
        acc.Reset(1);
        var dist = new Dictionary<int, double>();
        byte[] bs = ctx.S.Fire.BurnState;
        for (int a = 0; a < ctx.NHead; a++)
        {
            int k = ctx.Head[a];
            double d = st.RecentDist[k];
            if (d > Params.RecentBurn.DistM / H) continue;
            int r = st.RecentNearest[k];
            if (r < 0 || bs[r] == (byte)BurnState.NonFlammable) continue;
            int t = ctx.Tiles.OfCell(r);
            double c = Util.Le(d, Params.RecentBurn.DistM);
            double prev = acc.Size(t) != 0 ? acc.Value(t, 0) : 0;
            acc.Add(r, c, t);
            if (c > prev) dist[t] = d;
        }
        var result = new List<Candidate>();
        for (int a = 0; a < acc.TouchedCount; a++)
        {
            int t = acc.TouchedTile(a);
            double sc = acc.Score(t);
            if (sc < H) continue;
            int r = acc.Cell(t, 0);
            double years = ctx.Fuel.TimeSinceFire[r];
            LayerParams? ss = Deps.TypeRow(ctx.Fuel.Type[r])?.Surface;
            double pct = ss != null && ss.Load > 0 ? 100 * (double)ctx.Fuel.SurfaceLoad[r] / ss.Load : ss != null ? 100 * (1 - FsMath.Exp(-ss.K * years)) : double.NaN;
            double extreme = ctx.HeadK >= 0 && ctx.S.Fire.Phase[ctx.HeadK] == 3 ? 1 : 0;
            result.Add(Cand(ctx.Tiles.Key("recent-burn", t), ctx.X(r), ctx.Y(r), sc, InsightSeverity.Info,
                new Values { ["years"] = years, ["pct"] = Math.Min(100, pct), ["dist"] = dist.GetValueOrDefault(t), ["extreme"] = extreme }));
        }
        return result;
    }

    // ── fuel-break-breached ──

    /// <summary>Wilson (1988) breach probability P = z/(1 + z), z = exp(1.36 + 0.00036·I − b·W) [V §7.4].</summary>
    public static double WilsonBreach(double intensityKwm, double widthM, bool trees)
    {
        double z = FsMath.Exp(1.36 + 0.00036 * intensityKwm - (trees ? Params.Breach.BTrees : Params.Breach.BOpen) * widthM);
        return z / (1 + z);
    }

    static List<Candidate> DetectBreach(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        var result = new List<Candidate>();
        float[] tArr = s.Fire.ArrivalTime;
        double t0 = !double.IsNaN(ctx.Mem.LastRunT) ? ctx.Mem.LastRunT : double.NegativeInfinity;
        float[]? bw = ctx.Fuel.BreakWidth;
        GridSpec g = ctx.Grid;
        if (bw != null)
        {
            foreach (int b in ctx.Statics.BreakCells)
            {
                double ta = tArr[b];
                if (!(ta > t0 && ta <= ctx.T)) continue;
                // Upwind intensity: the maximum intensity of burnt neighbours that arrived earlier.
                double intensity = s.Fire.Intensity[b];
                int j = b / g.Nx;
                int i = b - j * g.Nx;
                bool trees = ctx.Fuel.CanopyCover[b] >= Params.Breach.CanopyCover;
                int r = FsConv.ToInt32(Math.Max(1, FsConv.Round(Params.Breach.CanopyRadiusM / g.CellSize)));
                for (int dj = -r; dj <= r; dj++)
                {
                    for (int di = -r; di <= r; di++)
                    {
                        int ii = i + di;
                        int jj = j + dj;
                        if (ii < 0 || jj < 0 || ii >= g.Nx || jj >= g.Ny) continue;
                        int q = jj * g.Nx + ii;
                        if (tArr[q] < ta) intensity = Math.Max(intensity, s.Fire.Intensity[q]);
                        if (FsMath.Hypot(di, dj) * g.CellSize <= Params.Breach.CanopyRadiusM && ctx.Fuel.CanopyCover[q] >= Params.Breach.CanopyCover) trees = true;
                    }
                }
                double w = bw[b];
                result.Add(Cand(ctx.Key("fuel-break-breached", b), ctx.X(b), ctx.Y(b), 2, InsightSeverity.Watch,
                    new Values { ["width"] = w, ["intensity"] = intensity, ["p"] = WilsonBreach(intensity, w, trees) }));
            }
        }
        // Spot variant: an ember carried across a ≥ 10 m non-fuel break.
        foreach (SpotFire sp in ctx.NewSpots)
        {
            if (sp.SourceX is not { } sx || sp.SourceY is not { } sy) continue;
            double len = FsMath.Hypot(sp.X - sx, sp.Y - sy);
            double step = g.CellSize / 2;
            double n = Math.Ceiling(len / step);
            double run = 0;
            double best = 0;
            for (int a = 1; a < n; a++)
            {
                double f = a / n;
                int k = Util.CellIndexAt(g, sx + f * (sp.X - sx), sy + f * (sp.Y - sy));
                if (k < 0) continue;
                var ty = (FuelType)ctx.Fuel.Type[k];
                bool isBreak = ty == FuelType.NonFuel || ty == FuelType.Water;
                double sub = bw != null ? bw[k] : 0;
                if (isBreak)
                {
                    run += step;
                    best = Math.Max(best, run);
                }
                else
                {
                    run = 0;
                    if (sub > best) best = sub;
                }
            }
            if (best >= Params.Breach.MinSpotBreakM)
            {
                result.Add(Cand(ctx.Tiles.Key("fuel-break-breached", ctx.Tiles.OfPoint(sp.X, sp.Y)), sp.X, sp.Y, 2, InsightSeverity.Watch,
                    new Values { ["variant"] = "spot", ["width"] = best, ["travel"] = sp.Travel }));
            }
        }
        return MergeByKey(result);
    }

    // ── rolling-debris (P1) ──

    sealed class Debris
    {
        public int K;
        public int Count;
        public double Theta;
        public double Drop;
    }

    static List<Candidate> DetectDebris(CycleContext ctx)
    {
        List<DebrisPath> deb = ctx.S.Aux.Debris;
        if (deb == null || deb.Count == 0) return [];
        GridSpec g = ctx.Grid;
        float[] z = ctx.Terrain.Elevation;
        byte[] bs = ctx.S.Fire.BurnState;
        var perTile = new OrderedDictionary<int, Debris>();
        foreach (DebrisPath d in deb)
        {
            if (!(d.T >= ctx.T - Params.Debris.WindowS && d.T <= ctx.T + 1) || d.Path.Length < 4) continue;
            int k0 = Util.CellIndexAt(g, d.Path[0], d.Path[1]);
            int k1 = Util.CellIndexAt(g, d.Path[^2], d.Path[^1]);
            if (k0 < 0 || k1 < 0 || bs[k1] != (byte)BurnState.Unburnt || !(z[k1] < z[k0])) continue;
            int t = ctx.Tiles.OfCell(k1);
            double drop = (double)z[k0] - z[k1];
            if (perTile.TryGetValue(t, out var o))
            {
                o.Count++;
                if (drop > o.Drop)
                {
                    o.K = k1;
                    o.Drop = drop;
                    o.Theta = ctx.Terrain.SlopeDeg[k0];
                }
            }
            else perTile[t] = new Debris { K = k1, Count = 1, Theta = ctx.Terrain.SlopeDeg[k0], Drop = drop };
        }
        var result = new List<Candidate>();
        foreach (var (t, o) in perTile)
        {
            result.Add(Cand(ctx.Tiles.Key("rolling-debris", t), ctx.X(o.K), ctx.Y(o.K), 2, InsightSeverity.Watch, new Values { ["theta"] = o.Theta, ["drop"] = o.Drop, ["count"] = o.Count }));
        }
        return result;
    }

    public static readonly InsightRule[] Rules =
    [
        MakeRule(InsightKind.Spotting, DetectSpotting),
        MakeRule(InsightKind.SpotFire, DetectSpotFire, persistence: 1, cooldown: Params.SpotFire.CooldownS, dedupRadiusM: 0),
        MakeRule(InsightKind.MassSpotting, DetectMassSpotting, persistence: 1),
        MakeRule(InsightKind.JunctionZone, DetectJunction),
        MakeRule(InsightKind.PlumeDominated, DetectPlume, persistence: Params.Plume.Persistence, dedupRadiusM: 2000),
        MakeRule(InsightKind.FireInducedWind, DetectFireWind, priority: "P1", persistence: Params.FireWind.Persistence, dedupRadiusM: 2000),
        MakeRule(InsightKind.CrownFire, DetectCrown),
        MakeRule(InsightKind.HeavyFuel, DetectHeavyFuel),
        MakeRule(InsightKind.RecentBurn, DetectRecentBurn),
        MakeRule(InsightKind.FuelBreakBreached, DetectBreach, persistence: 1, dedupRadiusM: 0),
        MakeRule(InsightKind.RollingDebris, DetectDebris, priority: "P1", persistence: 1),
    ];
}
