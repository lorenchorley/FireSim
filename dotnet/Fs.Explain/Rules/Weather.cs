// src/explain/rules/weather.ts: the weather, diurnal and moisture detectors (spec §10.2). Domain cards use kind:domain keys.
using Fs.Solver.Fire.Models;
using Fs.Solver.Terrain;
using static Fs.Explain.Rules.Types;

namespace Fs.Explain.Rules;

public static class WeatherRules
{
    const double H = Params.Engine.Hysteresis;

    /// <summary>Where a domain card about the fire is placed (§10.1): the head when there is fire, else the domain centre.</summary>
    static (double X, double Y) DomainXY(CycleContext ctx) => ctx.HeadK >= 0 ? (ctx.HeadX, ctx.HeadY) : (ctx.Cx, ctx.Cy);

    /// <summary>
    /// The key of a wind-change or dead-man-zone card: kind:domain for the forecast's change, kind:user:&lt;id&gt; for one of the
    /// user's, so each change of the user's has its own card.
    /// </summary>
    static string ChangeKey(string kind, WindChange c) => c.User == null ? $"{kind}:domain" : $"{kind}:user:{c.User}";

    // ── wind-change ──

    static Candidate WindChangeCandidate(CycleContext ctx, WindChange c)
    {
        double newTo = Units.WrapDeg(c.ToDir + 180);
        // Exposed flank: front cells whose outward normal is within 45° of the new windTo.
        double n = 0;
        double sx = 0;
        double sy = 0;
        for (int a = 0; a < ctx.NFront; a += ctx.FStride)
        {
            if (Util.AngDist(ctx.FrontNormal[a], newTo) > Params.WindChange.FlankAngleDeg) continue;
            int k = ctx.Front[a];
            n++;
            sx += ctx.X(k);
            sy += ctx.Y(k);
        }
        // Mean cell-count → length factor over orientations: (4/π)·ln(1 + √2) ≈ 1.12 [D].
        double flankM = n * ctx.FStride * ctx.Cs * 1.122;
        var (x, y) = DomainXY(ctx);
        if (n > 0)
        {
            // Snap to the flank cell nearest the flank centroid.
            double mx = sx / n;
            double my = sy / n;
            double bd = double.PositiveInfinity;
            for (int a = 0; a < ctx.NFront; a += ctx.FStride)
            {
                if (Util.AngDist(ctx.FrontNormal[a], newTo) > Params.WindChange.FlankAngleDeg) continue;
                int k = ctx.Front[a];
                double dx = ctx.X(k) - mx;
                double dy = ctx.Y(k) - my;
                double d = dx * dx + dy * dy;
                if (d < bd)
                {
                    bd = d;
                    x = ctx.X(k);
                    y = ctx.Y(k);
                }
            }
        }
        var values = new Values
        {
            ["fromDir"] = c.FromDir,
            ["toDir"] = c.ToDir,
            ["shift"] = c.Shift,
            ["postSpeed"] = c.PostSpeed,
            ["clock"] = Text.Clock(c.Time, ctx.TimeZone),
            ["inS"] = (c.Time - ctx.NowMs) / 1000,
            ["flankM"] = flankM,
            ["changeTime"] = c.Time,
        };
        if (c.User != null) values["user"] = 1;
        // A change of the user's is Watch, not Danger: the Danger gate (vibrate, pause) is for what comes at you, not for what you just did.
        return Cand(ChangeKey("wind-change", c), x, y, 2, c.User == null ? InsightSeverity.Danger : InsightSeverity.Watch, values);
    }

    /// <summary>The next forecast change gets one card; every change of the user's that is in range gets one of its own.</summary>
    static List<Candidate> DetectWindChange(CycleContext ctx)
    {
        var result = new List<Candidate>();
        bool forecast = false;
        foreach (WindChange c in ctx.Forecast?.Changes ?? [])
        {
            double dt = (c.Time - ctx.NowMs) / 1000;
            if (dt < -Params.WindChange.HoldAfterS || dt > Params.WindChange.HorizonS) continue;
            if (c.User == null)
            {
                if (forecast) continue;
                forecast = true;
            }
            result.Add(WindChangeCandidate(ctx, c));
        }
        return result;
    }

    // ── dead-man-zone (P1) ──

    static List<Candidate> DetectDmz(CycleContext ctx)
    {
        EngineMemory mem = ctx.Mem;
        // The zone is the area the new wind would reach from now, so it is for the next change that is still ahead (not for one
        // held after its time, as its wind-change card is).
        WindChange? c = null;
        foreach (WindChange x in ctx.Forecast?.Changes ?? [])
        {
            double dt = (x.Time - ctx.NowMs) / 1000;
            if ((x.User == null ? dt >= 0 : dt > 0) && dt <= Params.Dmz.HorizonS)
            {
                c = x;
                break;
            }
        }
        if (c == null || ctx.NFront == 0)
        {
            if (c == null) mem.DmzCells = 0;
            return [];
        }
        bool due = double.IsNaN(mem.DmzT) || ctx.T - mem.DmzT >= Params.Dmz.RefreshS || mem.DmzChange != c.Time;
        if (due && ctx.ServiceDmz != null)
        {
            ctx.ServiceDmz(ctx, new DmzChange(c.Time, c.ToDir, c.PostSpeed));
            mem.DmzT = ctx.T;
            mem.DmzChange = c.Time;
        }
        if (mem.DmzCells < Params.Dmz.MinCells) return [];
        var values = new Values { ["toDir"] = c.ToDir, ["inS"] = (c.Time - ctx.NowMs) / 1000, ["areaHa"] = mem.DmzAreaHa };
        if (c.User != null) values["user"] = 1;
        return [Cand(ChangeKey("dead-man-zone", c), mem.DmzX, mem.DmzY, 2, c.User == null ? InsightSeverity.Danger : InsightSeverity.Watch, values)];
    }

    // ── pyroconvection-risk ──

    static List<Candidate> DetectPyro(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        AtmosDiagnostics? d = s.AtmosDiag;
        UpperAirSource src = d?.UpperAirSource ?? s.Series.UpperAirSource ?? UpperAirSource.None;
        if (src != UpperAirSource.Model && src != UpperAirSource.Preset) return [];
        WeatherHour w = s.Weather;
        double f = Mcarthur.Ffdi(w.Temperature, w.RelativeHumidity, w.WindSpeed10 * 3.6, s.DroughtFactor);
        double ch = d?.CHaines is { } chD && double.IsFinite(chD) ? chD : Explain.Forecast.CHaines(w, s.Series.SourceElevation)?.Ch ?? double.NaN;
        double watch = Util.SoftAnd(Util.Ge(ch, Params.Pyro.WatchCH), Util.Ge(f, Params.Pyro.WatchFfdi));
        double danger = Util.SoftAnd(Util.Ge(ch, Params.Pyro.DangerCH), Util.Ge(f, Params.Pyro.DangerFfdi));
        string variant = "ch";
        double above = double.NaN;
        if (d != null && d.FirePowerMW > 0 && double.IsFinite(d.PlumeTopASL) && double.IsFinite(d.PlumeLclASL) && d.PlumeLclASL > 0)
        {
            above = d.PlumeTopASL - d.PlumeLclASL;
            double pl = Util.Ge(above, Params.Pyro.LclMarginM);
            if (pl > danger)
            {
                danger = pl;
                variant = "plume";
            }
        }
        if (d != null && d.Pft is { } pft && double.IsFinite(pft) && pft > 0 && d.FirePowerMW / 1000 > pft && danger < 1)
        {
            danger = 1.5; // P2: P_fire > PFT
            variant = "pft";
        }
        var (x, y) = DomainXY(ctx);
        if (danger >= H)
        {
            return [Cand("pyroconvection-risk:domain", x, y, danger, InsightSeverity.Danger, new Values { ["variant"] = variant, ["cHaines"] = ch, ["ffdi"] = f, ["plumeAboveLcl"] = above })];
        }
        if (watch >= H) return [Cand("pyroconvection-risk:domain", x, y, watch, InsightSeverity.Watch, new Values { ["variant"] = "ch", ["cHaines"] = ch, ["ffdi"] = f })];
        return [];
    }

    // ── anabatic-wind ──

    static List<Candidate> DetectAnabatic(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        if (ctx.NFront == 0 || s.SurfaceHeatFlux.Length != ctx.N) return [];
        double l = s.LmstHour;
        if (!(l >= Params.Anabatic.LmstStart && l <= Params.Anabatic.LmstEnd)) return [];
        double rU = Util.Le(ctx.URidgeMedian, Params.Anabatic.MaxURidgeMs);
        if (rU < H) return [];
        TileTopK acc = ctx.Acc;
        acc.Reset(ctx.KFor(Params.Anabatic.MinCells));
        float[] qh = s.SurfaceHeatFlux;
        float[] sf = s.SlopeFlowS;
        bool hasSf = sf.Length == ctx.N;
        float[] slope = ctx.Terrain.SlopeDeg;
        // The local wind minus the background and the fire's indraft, along the upslope direction.
        double Local(int k, double up) =>
            Util.Along((double)s.WindU[k] - s.WindBgU[k] - s.FireIndU[k], (double)s.WindV[k] - s.WindBgV[k] - s.FireIndV[k], up);
        for (int k = 0; k < ctx.N; k++)
        {
            if (!(qh[k] >= Params.Anabatic.MinQh * H) || slope[k] < Params.Anabatic.MinSlopeDeg * H) continue;
            if (s.Fire.BurnState[k] == (byte)BurnState.BurntOut) continue;
            if (ctx.TileFireDist(ctx.Tiles.OfCell(k)) > Params.Anabatic.FireDistM) continue;
            double d = ctx.DistToFire(k, 2 * Params.Anabatic.FireDistM);
            if (d > Params.Anabatic.FireDistM / H) continue;
            double up = ctx.Upslope(k);
            double comp = Local(k, up) + (hasSf ? sf[k] : 0);
            acc.Add(k, Util.SoftAnd(Util.Ge(qh[k], Params.Anabatic.MinQh), Util.Ge(slope[k], Params.Anabatic.MinSlopeDeg), Util.Ge(comp, Params.Anabatic.MinUpslopeMs),
                Util.Le(d, Params.Anabatic.FireDistM), rU));
        }
        var result = new List<Candidate>();
        for (int a = 0; a < acc.TouchedCount; a++)
        {
            int t = acc.TouchedTile(a);
            double sc = acc.Score(t);
            if (sc < H) continue;
            double cs = 0;
            double sfs = 0;
            double q = 0;
            double sl = 0;
            int n = acc.Size(t);
            for (int r = 0; r < n; r++)
            {
                int k = acc.Cell(t, r);
                double up = ctx.Upslope(k);
                double top = hasSf ? sf[k] : 0;
                cs += Local(k, up) + top;
                sfs += top;
                q += qh[k];
                sl += slope[k];
            }
            int k0 = acc.Cell(t, 0);
            result.Add(Cand(ctx.Tiles.Key("anabatic-wind", t), ctx.X(k0), ctx.Y(k0), sc, InsightSeverity.Info,
                new Values { ["upslope"] = cs / n, ["subgrid"] = cs > 0 ? sfs / cs : 0, ["qh"] = q / n, ["slope"] = sl / n }));
        }
        return result;
    }

    // ── katabatic-wind (+ S17 evening flip) ──

    static void RecordFrontWind(CycleContext ctx)
    {
        EngineMemory mem = ctx.Mem;
        if (ctx.NFront == 0) return;
        double u = 0;
        double v = 0;
        double n = 0;
        for (int a = 0; a < ctx.NFront; a += ctx.FStride)
        {
            u += ctx.S.WindU[ctx.Front[a]];
            v += ctx.S.WindV[ctx.Front[a]];
            n++;
        }
        List<double> h = mem.WindHist;
        h.Add(ctx.T);
        h.Add(u / n);
        h.Add(v / n);
        double keep = Params.Katabatic.S17LagS + 900;
        int drop = 0;
        while (drop < h.Count && h[drop] < ctx.T - keep) drop += 3;
        if (drop != 0) h.RemoveRange(0, Math.Min(drop, h.Count));
    }

    static List<Candidate> DetectKatabatic(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        RecordFrontWind(ctx);
        if (ctx.NFront == 0) return [];
        var result = new List<Candidate>();
        double rGate = Util.Ge(s.Night.Gate, Params.Katabatic.MinGate);
        bool sunLow = s.SunElevation < Params.Katabatic.MaxSunDeg;
        if (rGate >= H)
        {
            TileTopK acc = ctx.Acc;
            acc.Reset(Params.Katabatic.MinCells);
            float[] qh = s.SurfaceHeatFlux;
            bool hasQ = qh.Length == ctx.N;
            float[] slope = ctx.Terrain.SlopeDeg;
            for (int k = 0; k < ctx.N; k++)
            {
                if (slope[k] < Params.Katabatic.MinSlopeDeg * H) continue;
                bool cold = sunLow || (hasQ && qh[k] < 0);
                if (!cold) continue;
                if (ctx.TileFireDist(ctx.Tiles.OfCell(k)) > Params.Katabatic.FireDistM) continue;
                double d = ctx.DistToFire(k, 2 * Params.Katabatic.FireDistM);
                if (d > Params.Katabatic.FireDistM / H) continue;
                acc.Add(k, Util.SoftAnd(Util.Ge(slope[k], Params.Katabatic.MinSlopeDeg), Util.Le(d, Params.Katabatic.FireDistM), rGate));
            }
            for (int a = 0; a < acc.TouchedCount; a++)
            {
                int t = acc.TouchedTile(a);
                double sc = acc.Score(t);
                if (sc < H) continue;
                double ds = 0;
                int n = acc.Size(t);
                for (int r = 0; r < n; r++)
                {
                    int k = acc.Cell(t, r);
                    double asp = ctx.Terrain.AspectDeg[k];
                    // The near-surface wind already carries the sub-grid katabatic top-up in full (§8.6), so slopeFlowS
                    // (signed, − downslope) is not added again.
                    ds += !double.IsNaN(asp) ? Util.Along(s.WindU[k], s.WindV[k], asp) : 0;
                }
                int k0 = acc.Cell(t, 0);
                result.Add(Cand(ctx.Tiles.Key("katabatic-wind", t), ctx.X(k0), ctx.Y(k0), sc, InsightSeverity.Info, new Values { ["downslope"] = Math.Max(0, ds / n) }));
            }
        }
        // S17: within 90 min of sunset the fire-edge wind turned ≥ 90° vs 2 h earlier.
        SunTimes st = Solar.SunTimes(ctx.NowMs, ctx.Lat, ctx.Lon);
        if (double.IsFinite(st.Sunset) && Math.Abs(ctx.NowMs - st.Sunset) <= Params.Katabatic.S17SunsetWindowS * 1000 && ctx.HeadK >= 0)
        {
            List<double> h = ctx.Mem.WindHist;
            int n = h.Count / 3;
            if (n >= 2)
            {
                double uNow = h[3 * (n - 1) + 1];
                double vNow = h[3 * (n - 1) + 2];
                int best = -1;
                double bd = double.PositiveInfinity;
                for (int a = 0; a < n - 1; a++)
                {
                    double d = Math.Abs(h[3 * a] - (ctx.T - Params.Katabatic.S17LagS));
                    if (d < bd)
                    {
                        bd = d;
                        best = a;
                    }
                }
                if (best >= 0 && bd <= 600)
                {
                    double uThen = h[3 * best + 1];
                    double vThen = h[3 * best + 2];
                    if (FsMath.Hypot(uNow, vNow) >= Params.Katabatic.S17MinWindMs && FsMath.Hypot(uThen, vThen) >= Params.Katabatic.S17MinWindMs)
                    {
                        double turn = Util.AngDist(Util.AzimuthOf(uNow, vNow), Util.AzimuthOf(uThen, vThen));
                        double sc = Util.Ge(turn, Params.Katabatic.S17MinTurnDeg);
                        if (sc >= H)
                        {
                            double asp = ctx.Terrain.AspectDeg[ctx.HeadK];
                            result.Add(Cand(ctx.Key("katabatic-wind", ctx.HeadK), ctx.HeadX, ctx.HeadY, sc, InsightSeverity.Info, new Values
                            {
                                ["variant"] = "S17",
                                ["turn"] = turn,
                                ["downslope"] = !double.IsNaN(asp) ? Math.Max(0, Util.Along(uNow, vNow, asp)) : FsMath.Hypot(uNow, vNow),
                            }));
                        }
                    }
                }
            }
        }
        return MergeByKey(result);
    }

    // ── thermal-belt (+ ridges don't sleep) ──

    static List<Candidate> DetectThermalBelt(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        if (ctx.NFront == 0 || !(s.SunElevation < 0)) return [];
        bool inv = s.Tier != QualityTier.Fast && s.AtmosDiag?.Inversion?.Present == true;
        double rNight = Math.Max(Util.Ge(s.Night.DTheta, Params.ThermalBelt.MinDTheta), inv ? 2 : 0);
        if (rNight < H) return [];
        double hInv = s.Night.HInv;
        float[] hav = ctx.Derived.HeightAboveValley;
        byte[] bs = s.Fire.BurnState;
        StaticMaps st = ctx.Statics;
        var floorT = new Dictionary<int, (double T, double Rh, double M)>();
        (double T, double Rh, double M) FloorOf(int t)
        {
            if (floorT.TryGetValue(t, out var f)) return f;
            int[] cells = st.FloorCellsNearTile(t);
            double tt = 0;
            double rh = 0;
            double m = 0;
            for (int a = 0; a < cells.Length; a++)
            {
                tt += s.AirT[cells[a]];
                rh += s.AirRH[cells[a]];
                m += s.Moisture[cells[a]];
            }
            int n = cells.Length;
            f = n != 0 ? (tt / n, rh / n, m / n) : (double.NaN, double.NaN, double.NaN);
            floorT[t] = f;
            return f;
        }
        TileTopK acc = ctx.Acc;
        var result = new List<Candidate>();
        acc.Reset(Params.ThermalBelt.MinCells);
        for (int k = 0; k < ctx.N; k++)
        {
            if (bs[k] != (byte)BurnState.Burning) continue;
            double h = hav[k];
            double rBand = Util.Le(Math.Abs(h - hInv), Params.ThermalBelt.BandM);
            double c = rBand;
            if (c < 1 && s.AirT.Length == ctx.N)
            {
                var (tf, rhf, _) = FloorOf(ctx.Tiles.OfCell(k));
                c = Math.Max(c, Util.SoftAnd(Util.Ge(s.AirT[k] - tf, Params.ThermalBelt.DTWarmer), Util.Ge(rhf - s.AirRH[k], Params.ThermalBelt.DRhDrier)));
            }
            if (h <= Params.ThermalBelt.FloorHavM) c = 0; // the valley floor itself is the cold pool
            acc.Add(k, Util.SoftAnd(rNight, c));
        }
        for (int a = 0; a < acc.TouchedCount; a++)
        {
            int t = acc.TouchedTile(a);
            double sc = acc.Score(t);
            if (sc < H) continue;
            double m = 0;
            double hv = 0;
            int n = acc.Size(t);
            for (int r = 0; r < n; r++)
            {
                m += s.Moisture[acc.Cell(t, r)];
                hv += hav[acc.Cell(t, r)];
            }
            int k0 = acc.Cell(t, 0);
            result.Add(Cand(ctx.Tiles.Key("thermal-belt", t), ctx.X(k0), ctx.Y(k0), sc, InsightSeverity.Info,
                new Values { ["moisture"] = m / n, ["floorMoisture"] = FloorOf(t).M, ["hav"] = hv / n }));
        }
        // Ridges don't sleep: burning ridge cells above the inversion with U_ridge ≥ 15 km/h.
        acc.Reset(Params.ThermalBelt.MinCells);
        for (int k = 0; k < ctx.N; k++)
        {
            if (bs[k] != (byte)BurnState.Burning || ctx.Features.Ridge[k] == 0) continue;
            acc.Add(k, Util.SoftAnd(rNight, Util.Ge(hav[k] - hInv, Params.ThermalBelt.BandM), Util.Ge(ctx.BgSpeed(k) * 3.6, Params.ThermalBelt.RidgeMinURidgeKmh)));
        }
        for (int a = 0; a < acc.TouchedCount; a++)
        {
            int t = acc.TouchedTile(a);
            double sc = acc.Score(t);
            if (sc < H) continue;
            int k0 = acc.Cell(t, 0);
            result.Add(Cand(ctx.Tiles.Key("thermal-belt", t), ctx.X(k0), ctx.Y(k0), sc, InsightSeverity.Info,
                new Values { ["variant"] = "ridge", ["uRidge"] = ctx.BgSpeed(k0), ["hav"] = hav[k0] }));
        }
        return MergeByKey(result);
    }

    // ── inversion-break ──

    static List<Candidate> DetectInversion(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        StableNightState n = s.Night;
        EngineMemory mem = ctx.Mem;
        if (n.TSunrise is { } rise && rise != mem.MorningKey)
        {
            mem.MorningKey = rise;
            mem.MorningDThetaMax = n.DTheta;
        }
        if (s.SunElevation >= 0) mem.MorningDThetaMax = Math.Max(mem.MorningDThetaMax, n.DTheta);
        var (x, y) = DomainXY(ctx);
        double wet = Explain.Forecast.Rain24(s.Series, ctx.NowMs) >= Params.Inversion.WetRain24Mm ? 1 : 0;
        var result = new List<Candidate>();
        bool afterSunrise = s.SunElevation >= 0 && n.TSunrise != null && ctx.NowMs >= n.TSunrise;
        if (afterSunrise && n.TBreak is { } tBreak)
        {
            double dtb = (tBreak - ctx.NowMs) / 1000;
            double sc = Util.SoftAnd(Util.Ge(n.DTheta, Params.Inversion.MinDTheta), Util.Le(dtb, Params.Inversion.BreakWithinS));
            if (sc >= H)
            {
                result.Add(Cand("inversion-break:domain", x, y, sc, InsightSeverity.Watch, new Values { ["dTheta"] = n.DTheta, ["clock"] = Text.Clock(tBreak, ctx.TimeZone), ["wet"] = wet }));
            }
            // Breaking now: the morning pool was ≥ 3 K and is now < 1 K (3-D: the inversion is no longer diagnosed).
            bool broken = s.Tier != QualityTier.Fast && s.AtmosDiag?.Inversion is { } diagnosed ? !diagnosed.Present : n.DTheta < Params.Inversion.BrokenDTheta;
            if (mem.MorningDThetaMax >= Params.Inversion.MinDTheta && broken && dtb > -2 * 3600)
            {
                result.Add(Cand("inversion-break:domain", x, y, Util.SoftAnd(Util.Ge(mem.MorningDThetaMax, Params.Inversion.MinDTheta), Util.Le(n.DTheta, Params.Inversion.BrokenDTheta)),
                    InsightSeverity.Watch, new Values { ["variant"] = "now", ["dTheta"] = n.DTheta }));
            }
        }
        // Smoke trapped: night / early morning, cold pool ≥ 3 K, fire burning below the inversion top.
        bool beforeBreak = s.SunElevation < 0 || (s.SunElevation < Params.Inversion.SmokeMaxSunDeg && n.TBreak != null && ctx.NowMs < n.TBreak);
        if (beforeBreak && ctx.NFront > 0 && n.DTheta >= Params.Inversion.MinDTheta * H)
        {
            int below = 0;
            float[] hav = ctx.Derived.HeightAboveValley;
            for (int a = 0; a < ctx.NFront; a += ctx.FStride)
            {
                if (hav[ctx.Front[a]] <= n.HInv) below++;
            }
            if (below > 0) result.Add(Cand("inversion-break:domain", x, y, Util.Ge(n.DTheta, Params.Inversion.MinDTheta), InsightSeverity.Info, new Values { ["variant"] = "smoke", ["dTheta"] = n.DTheta }));
        }
        return MergeByKey(result);
    }

    // ── aspect-dry-fuel (+ S38 forces aligned) ──

    static bool InSector(double a, double from, double to) => from <= to ? a >= from && a <= to : a >= from || a <= to;

    static List<Candidate> DetectAspectDry(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        if (ctx.NFront == 0) return [];
        GridSpec g = ctx.Grid;
        float[] asp = ctx.Terrain.AspectDeg;
        float[] slope = ctx.Terrain.SlopeDeg;
        float[] moisture = s.Moisture;
        double lm = s.LmstHour;
        // Per-tile octant moisture sums of cells with slope ≥ 10° (lazy, per cycle) and the per (tile, opposite octant)
        // mean over the tiles within 1 km.
        byte[] octant = ctx.Statics.AspectOctant;
        Tiles tl = ctx.Tiles;
        var oct = new Dictionary<int, double[]>();
        double[] OctOf(int t)
        {
            if (oct.TryGetValue(t, out var o)) return o;
            o = new double[16];
            double cpt = tl.CellsPerTile;
            int i0 = FsConv.ToInt32(Math.Floor(tl.Tx(t) * cpt));
            int j0 = FsConv.ToInt32(Math.Floor(tl.Ty(t) * cpt));
            int i1 = FsConv.ToInt32(Math.Min(g.Nx, Math.Floor((tl.Tx(t) + 1) * cpt)));
            int j1 = FsConv.ToInt32(Math.Min(g.Ny, Math.Floor((tl.Ty(t) + 1) * cpt)));
            for (int j = j0; j < j1; j++)
            {
                for (int k = j * g.Nx + i0, e = j * g.Nx + i1; k < e; k++)
                {
                    int b = octant[k];
                    if (b == 255) continue;
                    o[2 * b] += moisture[k];
                    o[2 * b + 1] += 1;
                }
            }
            oct[t] = o;
            return o;
        }
        int rT = FsConv.ToInt32(Math.Ceiling(Params.AspectDry.OppositeRadiusM / tl.TileM));
        var oppCache = new Dictionary<int, double>();
        double OppMean(int k)
        {
            int t = tl.OfCell(k);
            int ob = FsConv.ToInt32(FsConv.Round(Units.WrapDeg((double)asp[k] + 180) / 45) % 8);
            int key = t * 8 + ob;
            if (oppCache.TryGetValue(key, out double hit)) return hit;
            int tx = tl.Tx(t);
            int ty = tl.Ty(t);
            int b0 = (ob + 7) % 8;
            int b2 = (ob + 1) % 8;
            double sm = 0;
            double n = 0;
            for (int dy = -rT; dy <= rT; dy++)
            {
                for (int dx = -rT; dx <= rT; dx++)
                {
                    int x = tx + dx;
                    int y = ty + dy;
                    if (x < 0 || y < 0 || x >= tl.Tnx || y >= tl.Tny || dx * dx + dy * dy > rT * rT) continue;
                    double[] o = OctOf(y * tl.Tnx + x);
                    sm += o[2 * b0] + o[2 * ob] + o[2 * b2];
                    n += o[2 * b0 + 1] + o[2 * ob + 1] + o[2 * b2 + 1];
                }
            }
            double v = n > 0 ? sm / n : double.NaN;
            oppCache[key] = v;
            return v;
        }
        TileTopK acc = ctx.Acc;
        acc.Reset(Params.AspectDry.MinCells);
        double step = 1.5 * ctx.Cs;
        for (int a = 0; a < ctx.NFront; a += ctx.FStride)
        {
            int f = ctx.Front[a];
            double sp = ctx.FrontSpread[a];
            int jf = f / g.Nx;
            double i = FsConv.Round(f - jf * g.Nx + FsMath.Sin(sp * Math.PI / 180) * step / ctx.Cs);
            double j = FsConv.Round(jf + FsMath.Cos(sp * Math.PI / 180) * step / ctx.Cs);
            if (!(i >= 0 && j >= 0 && i < g.Nx && j < g.Ny)) continue;
            int k = FsConv.ToInt32(j * g.Nx + i);
            if (s.Fire.BurnState[k] != (byte)BurnState.Unburnt) continue;
            double a0 = asp[k];
            if (double.IsNaN(a0) || slope[k] < Params.AspectDry.MinSlopeDeg * H) continue;
            bool sunny = InSector(a0, Params.AspectDry.NorthFrom, Params.AspectDry.NorthTo)
                || (lm >= Params.AspectDry.WestAfterLmst && InSector(a0, Params.AspectDry.WestFrom, Params.AspectDry.WestTo));
            if (!sunny) continue;
            double mo = OppMean(k);
            double dM = mo - moisture[k];
            acc.Add(k, Util.SoftAnd(Util.Ge(slope[k], Params.AspectDry.MinSlopeDeg), Util.Ge(dM, Params.AspectDry.MinDrierPp)));
        }
        var result = new List<Candidate>();
        for (int a = 0; a < acc.TouchedCount; a++)
        {
            int t = acc.TouchedTile(a);
            double sc = acc.Score(t);
            if (sc < H) continue;
            int k0 = acc.Cell(t, 0);
            double mo = OppMean(k0);
            result.Add(Cand(ctx.Tiles.Key("aspect-dry-fuel", t), ctx.X(k0), ctx.Y(k0), sc, InsightSeverity.Info,
                new Values { ["aspect"] = asp[k0], ["moisture"] = moisture[k0], ["opposite"] = mo, ["dM"] = mo - moisture[k0] }));
        }
        // S38: wind, slope and sun (or drier fuel ahead) all within 45° of the head direction (3 of 3) → watch.
        if (ctx.NHead > 0)
        {
            SolarPosition sun = Solar.SolarPosition(ctx.NowMs, ctx.Lat, ctx.Lon);
            acc.Reset(1);
            int stride = Math.Max(1, (ctx.NHead + 399) / 400);
            for (int a = 0; a < ctx.NHead; a += stride)
            {
                int k = ctx.Head[a];
                double e = ctx.CellSpread[k];
                double wS = Util.Along(s.WindU[k], s.WindV[k], e) * 3.6;
                double rWind = Util.SoftAnd(Util.Ge(wS, Params.AspectDry.S38MinWindKmh), 45 / Math.Max(1, Util.AngDist(ctx.WindTo(k), e)));
                double up = ctx.Upslope(k);
                double rSlope = Util.SoftAnd(Util.Ge(ctx.SlopeAlong(k, e), Params.Upslope.MinSlopeDeg), 45 / Math.Max(1, Util.AngDist(up, e)));
                int ahead = CellAhead(ctx, k, e);
                int behind = CellAhead(ctx, k, e + 180);
                bool sunFacing = lm >= Params.AspectDry.S38AfternoonLmst && sun.Elevation > 0 && Util.AngDist(asp[k], sun.Azimuth) <= Params.AspectDry.S38AngleDeg
                    && Util.AngDist(e, sun.Azimuth) <= 90;
                bool drierAhead = ahead >= 0 && behind >= 0 && moisture[ahead] < moisture[behind] - 0.5;
                double rSun = sunFacing || drierAhead ? 2 : 0;
                acc.Add(k, Util.SoftAnd(rWind, rSlope, rSun));
            }
            for (int a = 0; a < acc.TouchedCount; a++)
            {
                int t = acc.TouchedTile(a);
                double sc = acc.Score(t);
                if (sc < 1) continue;
                int k0 = acc.Cell(t, 0);
                double e = ctx.CellSpread[k0];
                result.Add(Cand(ctx.Tiles.Key("aspect-dry-fuel", t), ctx.X(k0), ctx.Y(k0), sc, InsightSeverity.Watch,
                    new Values { ["variant"] = "S38", ["wind"] = Util.Along(s.WindU[k0], s.WindV[k0], e), ["slope"] = ctx.SlopeAlong(k0, e) }));
            }
        }
        return MergeByKey(result);
    }

    static int CellAhead(CycleContext ctx, int k, double az)
    {
        GridSpec g = ctx.Grid;
        int j = k / g.Nx;
        double i = FsConv.Round(k - j * g.Nx + 2 * FsMath.Sin(az * Math.PI / 180));
        double jj = FsConv.Round(j + 2 * FsMath.Cos(az * Math.PI / 180));
        return i >= 0 && jj >= 0 && i < g.Nx && jj < g.Ny ? FsConv.ToInt32(jj * g.Nx + i) : -1;
    }

    // ── moist-gully (+ drought) ──

    static List<Candidate> DetectMoistGully(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        int[] cells = ctx.Statics.WetGullyCells;
        if (ctx.NFront == 0 || cells.Length == 0) return [];
        // Front means (moisture, availability) of the burnable front.
        double mF = 0;
        double faF = 0;
        double nF = 0;
        for (int a = 0; a < ctx.NFront; a += ctx.FStride)
        {
            mF += s.Moisture[ctx.Front[a]];
            faF += s.Availability[ctx.Front[a]];
            nF++;
        }
        mF /= nF;
        faF /= nF;
        bool drought = s.Kbdi >= Params.MoistGully.DroughtKbdi;
        TileTopK acc = ctx.Acc;
        acc.Reset(Params.MoistGully.MinCells);
        byte[] bs = s.Fire.BurnState;
        var wetT = new HashSet<int>();
        for (int a = 0; a < cells.Length; a++)
        {
            int k = cells[a];
            if (bs[k] != (byte)BurnState.Unburnt) continue;
            if (ctx.TileFireDist(ctx.Tiles.OfCell(k)) > Params.MoistGully.FireDistM) continue;
            double d = ctx.DistToFire(k, 2 * Params.MoistGully.FireDistM);
            if (d > Params.MoistGully.FireDistM / H) continue;
            double rD = Util.Le(d, Params.MoistGully.FireDistM);
            double fa = s.Availability[k];
            double cWet = Util.SoftAnd(rD, Math.Max(Util.Ge(s.Moisture[k] - mF, Params.MoistGully.WetterPp), faF > 0 ? Util.Le(fa, Params.MoistGully.FaRatio * faF) : 0));
            double cDry = drought ? Util.SoftAnd(rD, Util.Ge(fa, Params.MoistGully.DroughtFa), Util.Ge(s.Kbdi, Params.MoistGully.DroughtKbdi)) : 0;
            double c = Math.Max(cWet, cDry);
            acc.Add(k, c);
            if (cDry >= 1 && cDry >= cWet) wetT.Add(ctx.Tiles.OfCell(k));
        }
        var result = new List<Candidate>();
        for (int a = 0; a < acc.TouchedCount; a++)
        {
            int t = acc.TouchedTile(a);
            double sc = acc.Score(t);
            if (sc < H) continue;
            int k0 = acc.Cell(t, 0);
            if (wetT.Contains(t))
            {
                result.Add(Cand(ctx.Tiles.Key("moist-gully", t), ctx.X(k0), ctx.Y(k0), sc, InsightSeverity.Watch, new Values { ["variant"] = "drought", ["kbdi"] = s.Kbdi, ["fa"] = s.Availability[k0] }));
            }
            else
            {
                result.Add(Cand(ctx.Tiles.Key("moist-gully", t), ctx.X(k0), ctx.Y(k0), sc, InsightSeverity.Info, new Values { ["moisture"] = s.Moisture[k0], ["frontMoisture"] = mF }));
            }
        }
        return result;
    }

    // ── high-drought (daily) ──

    static List<Candidate> DetectHighDrought(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        string day = Physics.LocalDate(ctx.NowMs);
        if (ctx.Mem.HighDroughtDay == day) return [];
        double sc = Math.Max(Util.Ge(s.DroughtFactor, Params.Drought.Df), Util.Ge(s.Kbdi, Params.Drought.Kbdi));
        if (sc < 1) return [];
        return [Cand("high-drought:domain", ctx.Cx, ctx.Cy, sc, InsightSeverity.Watch, new Values { ["df"] = s.DroughtFactor, ["kbdi"] = s.Kbdi, ["day"] = day })];
    }

    // ── night-slowdown ──

    static double FrontMeanMoisture(CycleContext ctx)
    {
        double m = 0;
        double n = 0;
        for (int a = 0; a < ctx.NFront; a += ctx.FStride)
        {
            m += ctx.S.Moisture[ctx.Front[a]];
            n++;
        }
        return n != 0 ? m / n : double.NaN;
    }

    static List<Candidate> DetectNightSlowdown(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        EngineMemory mem = ctx.Mem;
        double key = s.Night.TSunrise ?? 0;
        if (s.SunElevation >= 0)
        {
            if (mem.DayKey != key)
            {
                mem.DayKey = key;
                mem.DayMaxRos = 0;
            }
            mem.DayMaxRos = Math.Max(mem.DayMaxRos, ctx.HeadRos);
            mem.SunsetKey = double.NaN;
            return [];
        }
        if (ctx.NFront == 0) return [];
        if (mem.SunsetKey != key)
        {
            mem.SunsetKey = key;
            mem.SunsetM = FrontMeanMoisture(ctx);
        }
        if (!(mem.DayMaxRos > 0) || ctx.HeadK < 0) return [];
        double m = FrontMeanMoisture(ctx);
        double ratio = ctx.HeadRos / mem.DayMaxRos;
        double rise = m - mem.SunsetM;
        double sc = Util.SoftAnd(Util.Le(ratio, Params.NightSlow.RosRatio), Util.Ge(rise, Params.NightSlow.MoistureRisePp));
        if (sc < H) return [];
        return [Cand(ctx.Key("night-slowdown", ctx.HeadK), ctx.HeadX, ctx.HeadY, sc, InsightSeverity.Info, new Values
        {
            ["moisture"] = m,
            ["ratio"] = ratio,
            ["rise"] = rise,
            ["ros"] = ctx.HeadRos,
            ["belt"] = s.Night.DTheta >= Params.ThermalBelt.MinDTheta ? 1 : 0,
        })];
    }

    // ── afternoon-peak (+ S13), once per day ──

    static List<Candidate> DetectAfternoon(CycleContext ctx)
    {
        SimStateView s = ctx.S;
        string day = Physics.LocalDate(ctx.NowMs);
        double x = ctx.Cx;
        double y = ctx.Cy;
        var result = new List<Candidate>();
        double l = Physics.LmstHour(ctx.NowMs, ctx.Lon);
        if (ctx.Mem.AfternoonDay != day && l >= Params.Afternoon.LmstStart && l <= Params.Afternoon.LmstEnd)
        {
            AfternoonPeak? peak = ctx.Forecast?.Peaks.Find(p => p.Date == day);
            if (peak != null && Math.Abs(ctx.NowMs - peak.Time) <= Params.Afternoon.WindowH * 3.6e6)
            {
                result.Add(Cand("afternoon-peak:domain", x, y, 2, InsightSeverity.Info, new Values { ["ma"] = peak.Ma, ["clock"] = Text.Clock(peak.Time, ctx.TimeZone), ["day"] = day }));
            }
        }
        if (ctx.Mem.S13Day != day)
        {
            WeatherHour w = s.Weather;
            double d = Units.WrapDeg(w.WindDir10);
            bool hot = InSector(d, Params.Afternoon.S13DirFrom, Params.Afternoon.S13DirTo) && w.WindSpeed10 * 3.6 >= Params.Afternoon.S13MinKmh
                && w.RelativeHumidity <= Params.Afternoon.S13MaxRh && w.Temperature >= Params.Afternoon.S13MinT;
            double fbi = ctx.AfdrsFbi != null ? ctx.AfdrsFbi(w) : double.NaN;
            if (hot || fbi >= Params.Afternoon.S13Fbi)
            {
                result.Add(Cand("afternoon-peak:domain", x, y, 2, InsightSeverity.Watch,
                    new Values { ["variant"] = "S13", ["dir"] = w.WindDir10, ["u10"] = w.WindSpeed10, ["t"] = w.Temperature, ["rh"] = w.RelativeHumidity, ["fbi"] = fbi, ["day"] = day }));
            }
        }
        return MergeByKey(result);
    }

    static string Day(Candidate c) => c.Values.TryGetValue("day", out var v) ? v.Text ?? Js.Str(v.Number) : "undefined";

    public static readonly InsightRule[] Rules =
    [
        MakeRule(InsightKind.WindChange, DetectWindChange, persistence: 1, dedupRadiusM: 0),
        MakeRule(InsightKind.DeadManZone, DetectDmz, priority: "P1", persistence: 1, dedupRadiusM: 0),
        MakeRule(InsightKind.PyroconvectionRisk, DetectPyro, dedupRadiusM: 0),
        MakeRule(InsightKind.AnabaticWind, DetectAnabatic),
        MakeRule(InsightKind.KatabaticWind, DetectKatabatic),
        MakeRule(InsightKind.ThermalBelt, DetectThermalBelt),
        MakeRule(InsightKind.InversionBreak, DetectInversion, dedupRadiusM: 0),
        MakeRule(InsightKind.AspectDryFuel, DetectAspectDry),
        MakeRule(InsightKind.MoistGully, DetectMoistGully),
        MakeRule(InsightKind.HighDrought, DetectHighDrought, persistence: 1, dedupRadiusM: 0, onShown: (c, mem) => mem.HighDroughtDay = Day(c)),
        MakeRule(InsightKind.NightSlowdown, DetectNightSlowdown, dedupRadiusM: 3000),
        MakeRule(InsightKind.AfternoonPeak, DetectAfternoon, persistence: 1, dedupRadiusM: 0, onShown: (c, mem) =>
        {
            if (c.Values.TryGetValue("variant", out var v) && v.Text == "S13") mem.S13Day = Day(c);
            else mem.AfternoonDay = Day(c);
        }),
    ];
}
