// src/explain/explainCell.ts: the "Why here?" cell explanation (spec §10.4).
// Arrival values if the cell is burnt, else the fire module's own evaluation, then a narrative of up to 5 lines.
namespace Fs.Explain;

/// <summary>The parts of fuel/moisture's per-cell breakdown that the moisture reason uses, in points of litter moisture.</summary>
public sealed class MoistureReasonParts
{
    /// <summary>Physical anomaly A (pp): terrain, canopy, sun, wind via the fuel temperature.</summary>
    public required double Anomaly { get; set; }
    /// <summary>Rain memory (pp) and the effective hours since that rain.</summary>
    public required double RainMemory { get; set; }
    public required double HoursSinceRainEff { get; set; }
    /// <summary>Dew (pp) and user / class offset (pp).</summary>
    public required double Dew { get; set; }
    public required double Offset { get; set; }
}

public sealed class ExplainOptions
{
    /// <summary>fuel/ fuelSummary(fuel, k) (spec §4.7); a local summary is used when absent.</summary>
    public Func<FuelMap, int, string>? FuelSummary { get; set; }
    /// <summary>fuel/moisture breakdown of cell k (optional).</summary>
    public Func<int, MoistureReasonParts?>? MoistureBreakdown { get; set; }
    /// <summary>unix ms of the scenario start (for the clock).</summary>
    public double? StartMs { get; set; }
}

public readonly record struct FactorShare(string Key, double Value, double Share);

public static class ExplainCell
{
    static string HazardWord(double h) => h < 1 ? "Low" : h < 2 ? "Moderate" : h < 3 ? "High" : h < 3.5 ? "Very High" : "Extreme";

    /// <summary>Local fuel summary in the §4.7 style: "Dry forest (shrubby) · wildfire 6.8 yr ago · litter 9.9 t/ha (69 % of max) · …".</summary>
    public static string LocalFuelSummary(FuelMap fuel, int k)
    {
        var parts = new List<string> { Deps.FuelNameAt(fuel, k) };
        double tsf = fuel.TimeSinceFire[k];
        if (double.IsFinite(tsf))
        {
            var last = (FireHistoryKind)fuel.LastFireKind[k];
            string kind = last == FireHistoryKind.Wildfire ? "wildfire" : last == FireHistoryKind.PrescribedBurn ? "prescribed burn" : "fire";
            parts.Add($"{kind} {Text.Short(tsf)} yr ago");
        }
        else parts.Add("no fire record");
        FuelTypeInfo? row = Deps.TypeRow(fuel.Type[k]);
        double sl = fuel.SurfaceLoad[k];
        if (sl > 0)
        {
            double max = row?.Surface.Load ?? 0;
            parts.Add($"litter {Text.Short(sl)} t/ha{(max > 0 ? $" ({Text.Int(100 * sl / max)} % of max)" : "")}");
        }
        if (fuel.ElevatedHeight[k] > 0 && fuel.ElevatedHazard[k] > 0) parts.Add($"shrubs {Text.Short(fuel.ElevatedHeight[k])} m");
        if (fuel.BarkHazard[k] > 0) parts.Add($"bark {(row != null && row.BarkClass != BarkClass.None ? $"{Wire<BarkClass>.Name(row.BarkClass)} " : "")}({HazardWord(fuel.BarkHazard[k])})");
        return string.Join(" · ", parts);
    }

    /// <summary>Wording of the anomaly A: sunlit / shaded aspect, canopy shade, or local terrain and sun.</summary>
    static string AnomalyWords(SimStateView s, int k, double a)
    {
        double slope = s.Terrain.SlopeDeg[k];
        if (slope >= 10 && s.SunElevation > 0) return a < 0 ? $"sunlit {Text.Facing(s.Terrain.AspectDeg[k])} slope" : $"shaded {Text.Facing(s.Terrain.AspectDeg[k])} slope";
        if (s.Fuel.CanopyCover[k] >= 0.5 && a > 0) return "shaded by the canopy";
        return a < 0 ? "drier ground and air here" : "moister ground and air here";
    }

    /// <summary>
    /// The largest identifiable reason for the cell's moisture differing from the AFDRS value (spec §10.4). With the
    /// moisture module's breakdown the largest term (pp) wins; otherwise the reason is inferred from the view.
    /// </summary>
    public static string MoistureReason(SimStateView s, int k, double nowMs, MoistureReasonParts? parts = null)
    {
        bool night = s.SunElevation < 0;
        // Cold pool / thermal belt: the cell's air vs the free-atmosphere lapse from the grid point (§5.2).
        double dT = 0;
        if (night && s.AirT.Length == s.Moisture.Length)
        {
            double z = s.Terrain.Elevation[k];
            double zs = s.Series.SourceElevation ?? z;
            dT = s.AirT[k] - (s.Weather.Temperature - 0.0065 * (z - zs));
        }
        string coldWords = dT <= -1.5 ? "cold air pooled in the valley" : dT >= 1.5 ? "thermal belt, warmer than the valley floor" : "";
        if (parts != null)
        {
            // [H] ≈ 0.4 pp of litter moisture per K of cold-pool / belt temperature difference.
            (double Size, string Words)[] cand =
            [
                (Math.Abs(parts.Offset), $"user edit ({(parts.Offset > 0 ? "+" : "")}{Text.Short(parts.Offset)} points)"),
                (parts.RainMemory, $"rain {Text.Int(parts.HoursSinceRainEff)} h ago"),
                (parts.Dew, "dew"),
                (coldWords.Length > 0 ? 0.4 * Math.Abs(dT) : 0, coldWords),
                (Math.Abs(parts.Anomaly), AnomalyWords(s, k, parts.Anomaly)),
            ];
            (double Size, string Words) best = (0.5, "");
            foreach (var c in cand)
            {
                if (c.Size > best.Size && c.Words.Length > 0) best = c;
            }
            return best.Words.Length > 0 ? best.Words : "today's weather";
        }
        double off = s.Fuel.MoistureOffset is { } mo ? Deps.At(mo, k, 0) : 0;
        if (Math.Abs(off) >= 0.5) return $"user edit ({(off > 0 ? "+" : "")}{Text.Short(off)} points)";
        // Rain in the last 48 h.
        double lastRain = double.NaN;
        foreach (WeatherHour h in s.Series.Hours)
        {
            if (h.Time <= nowMs && h.Time > nowMs - 48 * 3.6e6 && (h.Precipitation ?? 0) >= 0.2) lastRain = h.Time;
        }
        if (double.IsFinite(lastRain)) return $"rain {Text.Int((nowMs - lastRain) / 3.6e6)} h ago";
        if (coldWords.Length > 0) return coldWords;
        if (night && Deps.At(s.AirRH, k, 0) >= 95) return "dew";
        double a = Deps.At(s.MoistureAnomaly, k, 0);
        if (!night && s.Terrain.SlopeDeg[k] >= 10 && Math.Abs(a) >= 0.5) return AnomalyWords(s, k, a);
        if (s.Fuel.CanopyCover[k] >= 0.5 && a > 0) return "shaded by the canopy";
        return "today's weather";
    }

    static readonly string[] FactorKeys = ["wind", "slope", "moisture", "fuel", "terrain"];

    /// <summary>
    /// Factor shares s_i = |ln f_i| / Σ|ln f_j| (spec §10.4), sorted descending. With <paramref name="withDirection"/> the
    /// ellipse factor R(ψ)/R_H takes part: on a flank or at the back of the fire its position is what slows it.
    /// </summary>
    public static List<FactorShare> FactorShares(SpreadFactors f, bool withDirection = false)
    {
        string[] keys = withDirection ? [.. FactorKeys, "direction"] : FactorKeys;
        var ls = new (string Key, double Value, double L)[keys.Length];
        double sum = 0;
        for (int i = 0; i < keys.Length; i++)
        {
            double v = keys[i] switch
            {
                "wind" => f.Wind,
                "slope" => f.Slope,
                "moisture" => f.Moisture,
                "fuel" => f.Fuel,
                "terrain" => f.Terrain,
                _ => f.Direction ?? 1,
            };
            ls[i] = (keys[i], v, double.IsFinite(v) && v > 0 ? Math.Abs(FsMath.Log(v)) : 0);
            sum += ls[i].L;
        }
        var result = new List<FactorShare>(ls.Length);
        foreach (var x in ls) result.Add(new FactorShare(x.Key, x.Value, sum > 0 ? x.L / sum : 0));
        // The list is in key order, so a stable sort keeps that order between equal shares.
        Js.Sort(result, (a, b) => Js.Cmp(b.Share - a.Share));
        return result;
    }

    /// <summary>A fraction of the head-fire rate in plain words: "2 %", "35 %" (never "×0.0").</summary>
    static string PctOf(double f) => $"{Js.Str(Math.Max(1, FsConv.Round(100 * f)))} %";

    static string JoinAnd(List<string> xs) => xs.Count <= 1 ? (xs.Count == 1 ? xs[0] : "") : $"{string.Join(", ", xs.GetRange(0, xs.Count - 1))}, and {xs[^1]}";

    /// <summary>Build the CellExplanation (spec §10.4).</summary>
    public static CellExplanation Explain(double x, double y, SimStateView s, ExplainOptions? opts = null)
    {
        opts ??= new ExplainOptions();
        Terrain terrain = s.Terrain;
        GridSpec g = terrain.Grid;
        // Clamp into the grid (a non-finite coordinate maps to the grid origin cell rather than NaN indices).
        double ri = FsConv.Round((x - g.X0) / g.CellSize);
        double rj = FsConv.Round((y - g.Y0) / g.CellSize);
        int i = FsConv.ToInt32(Math.Min(g.Nx - 1, Math.Max(0, double.IsNaN(ri) ? 0 : ri)));
        int j = FsConv.ToInt32(Math.Min(g.Ny - 1, Math.Max(0, double.IsNaN(rj) ? 0 : rj)));
        int k = j * g.Nx + i;
        double? startMs = opts.StartMs;
        WeatherHour[] hours = s.Series.Hours;
        double t = s.Time > 1e11 ? (s.Time - (startMs ?? (hours.Length > 0 ? hours[0].Time : s.Time))) / 1000 : s.Time;
        double nowMs = s.Time > 1e11 ? s.Time : startMs is { } start ? start + s.Time * 1000 : s.Weather.Time;
        FireField fire = s.Fire;
        double arr = fire.ArrivalTime[k];
        bool burnt = double.IsFinite(arr) && arr <= t + 1e-6;
        bool nonFuel = fire.BurnState[k] == (byte)BurnState.NonFlammable;

        double ros;
        double intensity;
        double flameHeight;
        SpreadDriver driver;
        SpreadFactors factors;
        bool validated;
        double dir;
        if (burnt)
        {
            ros = fire.Ros[k];
            intensity = fire.Intensity[k];
            flameHeight = fire.FlameHeight[k];
            driver = (SpreadDriver)fire.Driver[k];
            factors = s.FactorsAt(k);
            dir = fire.SpreadDir[k];
            validated = true; // set from the §6.12 criteria below
        }
        else
        {
            CellEvaluation ev = s.EvaluateCell(k);
            ros = ev.Ros;
            intensity = ev.Intensity;
            flameHeight = ev.FlameHeight;
            driver = ev.Driver;
            factors = ev.Factors;
            dir = ev.HeadDir;
            validated = ev.Validated;
        }
        double u = s.WindU[k];
        double v = s.WindV[k];
        var (speed, windFrom) = Units.UvToWind(u, v);
        double fw = FsMath.Hypot(s.FireIndU[k], s.FireIndV[k]);
        double th = double.IsFinite(dir) ? FsMath.Atan(terrain.Dzdx[k] * FsMath.Sin(dir * Math.PI / 180) + terrain.Dzdy[k] * FsMath.Cos(dir * Math.PI / 180)) * (180 / Math.PI) : 0;
        double m = s.Moisture[k];
        FuelFamily fam = Deps.FamilyAt(s.Fuel, k);
        // Validity (spec §6.12) for burnt cells, from the criteria visible here; unburnt cells use the fire module's own flag.
        var reasons = new List<string>();
        if (th > 20) reasons.Add("slope over 20°");
        if (th < -30) reasons.Add("downhill slope over 30°");
        if (fam == FuelFamily.Vesta2 && speed * 3.6 < 5) reasons.Add("light wind");
        if (speed * 3.6 > 70) reasons.Add("very strong wind");
        if (fam == FuelFamily.Vesta2 && (m < 4 || m > 20)) reasons.Add("moisture outside 4–20 %");
        if (Deps.At(s.Aux.Attach, k, 0) > 0.3) reasons.Add("eruptive regime");
        if (factors.Slope >= 16) reasons.Add("slope factor at its cap");
        if ((fam == FuelFamily.Vesta2 || fam == FuelFamily.Pine) && ros >= 15 / 3.6 - 1e-6) reasons.Add("at the 15 km/h forest cap");
        if (factors.Terrain > 1.3) reasons.Add("mountain effects over ×1.3");
        if (burnt) validated = reasons.Count == 0;

        string fuelSummary = (opts.FuelSummary ?? LocalFuelSummary)(s.Fuel, k);
        var narrative = new List<string>();
        if (nonFuel || fam == FuelFamily.None)
        {
            narrative.Add($"{Deps.FuelNameAt(s.Fuel, k)}: nothing here can carry the fire, although embers can fly over it.");
        }
        else
        {
            // Position on the fire.
            double d = factors.Direction ?? 1;
            string pos = !burnt ? "head" : d >= 0.8 ? "head" : d >= 0.2 ? "flank" : "back";
            var top = new List<FactorShare>();
            foreach (FactorShare f in FactorShares(factors, pos != "head"))
            {
                if (top.Count < 3 && f.Share >= 0.05 && Math.Abs(FsMath.Log(Math.Max(1e-9, f.Value))) >= 0.05) top.Add(f);
            }
            // Flat-ground rate of this fuel and litter without wind (m/s): the "still air" reference of the wind line.
            double still = factors.Base * factors.Fuel * factors.Moisture;
            bool windTop = top.Count > 0 && top[0].Key == "wind";
            var c = new PhraseCtx(pos, th, speed, windFrom, fw, m, s, k, still, windTop);
            var why = new List<string>();
            foreach (FactorShare f in top) why.Add(Phrase(f.Key, f.Value, c));
            string lead = LeadText(driver, th, burnt, pos, ros);
            string summary = why.Count > 0 ? $"{lead} because: {JoinAnd(why)}." : $"{lead}.";
            if (th > Params.Notes.SteepDeg) summary += $" {Text.SteepNote}";
            narrative.Add(summary);
            MoistureReasonParts? parts = opts.MoistureBreakdown?.Invoke(k);
            foreach (FactorShare f in top) narrative.Add(Line(f.Key, f.Value, c, fuelSummary, nowMs, parts));
        }
        // Validity + wind decomposition.
        double ua = s.Weather.WindSpeed10 * 3.6;
        double ut = FsMath.Hypot(s.WindBgU[k], s.WindBgV[k]) * 3.6 - ua;
        double us = Math.Abs((double)Deps.At(s.SlopeFlowS, k, 0)) * 3.6; // signed along the fall line (− downslope); a speed here
        double uf = fw * 3.6;
        string Sg(double q) => q < -0.5 ? $"− {Text.Int(-q)}" : $"+ {Text.Int(Math.Max(0, q))}";
        string valid = validated
            ? "Model check: inside the tested range."
            : $"Model check: outside the tested range here ({(reasons.Count > 0 ? string.Join(", ", reasons) : "model limits")}), so treat the numbers as a rough guide.";
        narrative.Add($"{valid} Wind here: ambient {Text.Int(ua)} {Sg(ut)} terrain {Sg(us)} slope flow {Sg(uf)} fire km/h.");

        return new CellExplanation
        {
            X = g.X0 + i * g.CellSize,
            Y = g.Y0 + j * g.CellSize,
            Elevation = terrain.Elevation[k],
            SlopeDeg = terrain.SlopeDeg[k],
            AspectDeg = terrain.AspectDeg[k],
            Landform = (Landform)terrain.Landform[k],
            FuelType = (FuelType)s.Fuel.Type[k],
            FuelSummary = fuelSummary,
            DeadFuelMoisture = m,
            TimeSinceFire = s.Fuel.TimeSinceFire[k],
            WindSpeed10 = speed,
            WindDir10 = windFrom,
            ArrivalTime = arr,
            Ros = ros,
            Intensity = intensity,
            FlameHeight = flameHeight,
            Driver = driver,
            Factors = factors,
            Narrative = [.. narrative.Take(5)],
        };
    }

    /// <summary>
    /// Pos: where the cell is on the fire. Still: flat-ground, still-air rate of this fuel and litter (m/s).
    /// WindTop: the wind is the top-ranked factor.
    /// </summary>
    readonly record struct PhraseCtx(string Pos, double Th, double U, double WindFrom, double Fw, double M, SimStateView S, int K, double Still, bool WindTop);

    /// <summary>A rate of spread (m/s) as a kind of fire a beginner can picture.</summary>
    static string FireKind(double ms)
    {
        double kmh = ms * 3.6;
        if (kmh < 0.2) return "a creeping fire";
        if (kmh < 1) return "a slow fire";
        if (kmh < 4) return "a running fire";
        return "a fast-running fire";
    }

    /// <summary>
    /// The wind factor in plain words. It multiplies a near-zero still-air rate, so a bare "×52" reads as absurd to a
    /// beginner; say what it does to the fire instead. Light winds keep the multiplier.
    /// </summary>
    static string WindEffect(double f, PhraseCtx c)
    {
        double still = c.Still;
        if (!(still > 0) || !double.IsFinite(f)) return $"→ {Text.Times(f)}";
        if (f < 1.5)
        {
            string fast = Text.Rate(still * f);
            if (fast.StartsWith("about ", StringComparison.Ordinal)) fast = fast[6..];
            return $"is light: it only nudges the spread (about {Text.Times(f)}, {Text.Rate(still)} → {fast} on flat ground)";
        }
        string a = FireKind(still);
        string b = FireKind(still * f);
        string move = a == b ? $"speeds {a} up from {Text.Rate(still)} in still air to {Text.Rate(still * f)}" : $"turns {a} ({Text.Rate(still)} in still air) into {b} ({Text.Rate(still * f)})";
        return $"{move}{(c.Pos != "head" ? " at the head fire" : "")}{(c.WindTop && f >= 3 && c.Pos == "head" ? " — the main reason it is fast here" : "")}";
    }

    static string LeadText(SpreadDriver driver, double th, bool burnt, string pos, double ros)
    {
        if (!burnt) return $"If the fire reaches here it would spread {Text.Rate(ros)}";
        return driver switch
        {
            SpreadDriver.Slope or SpreadDriver.WindAndSlope => th >= 0 ? "Running uphill here" : "Running downhill here",
            SpreadDriver.Wind => "Running with the wind here",
            SpreadDriver.Backing => pos == "flank" ? "Burning slowly along the flank here" : "Backing slowly here",
            SpreadDriver.DryFuel => "Burning fast in dry fuel here",
            SpreadDriver.Fuel => "Burning the way it does here mostly",
            SpreadDriver.Eruptive => "Surging up this steep slope",
            SpreadDriver.LateralVorticity => "Running sideways along this lee slope",
            SpreadDriver.Junction => "Racing where two fire lines meet",
            SpreadDriver.Spotting => "Started by embers and spreading here",
            SpreadDriver.FireInducedWind => "Pulled along by the fire's own wind here",
            _ => pos == "head" ? "Spreading here" : $"Spreading on the {pos} here",
        };
    }

    static string Phrase(string key, double f, PhraseCtx c)
    {
        switch (key)
        {
            case "direction":
                return c.Pos == "back"
                    ? $"being the back of the fire, creeping against the wind (about {PctOf(f)} of the head-fire speed)"
                    : $"being a flank of the fire (about {PctOf(f)} of the head-fire speed)";
            case "slope":
                // The slope factor is the head fire's (spec §7.3); on a flank or at the back the local edge can run the
                // other way, so do not pair it with the local slope angle.
                if (c.Pos != "head") return $"the slope the head fire runs {(f >= 1 ? "up" : "down")} (about {Text.Times(f)})";
                return $"slope {Text.Int(Math.Abs(c.Th))}° {(c.Th >= 0 ? "upslope" : "downslope")} (about {Text.Times(f)})";
            case "wind":
            {
                double ax = c.S.Features.GullyAxis[c.K];
                double to = (c.WindFrom + 180) % 360;
                string along = double.IsFinite(ax) && Math.Abs((to - ax + 540) % 360 - 180) <= 30 ? " aligned with the gully" : "";
                string drawn = c.Fw * 3.6 >= 1 ? $" ({Text.Int(c.Fw * 3.6)} km/h drawn in by the fire)" : "";
                return $"wind {Text.Int(c.U * 3.6)} km/h{along}{drawn}";
            }
            case "moisture":
                return c.M <= 8 ? $"dry litter ({Text.Int(c.M)} %)" : c.M >= 15 ? $"damp litter ({Text.Int(c.M)} %)" : $"litter at {Text.Int(c.M)} %";
            case "fuel":
            {
                double tsf = c.S.Fuel.TimeSinceFire[c.K];
                if (f >= 1) return $"heavy fuel (about {Text.Times(f)})";
                return tsf <= 5 ? $"light fuel after a recent burn (about {Text.Times(f)})" : $"light fuel (about {Text.Times(f)})";
            }
            default:
            {
                // f < 1 is never a terrain phenomenon (G, VLS and junctions only speed the fire up): it is the build-up of
                // a young fire or the model's head-speed cap (forest 15 km/h, §7.4 D4).
                double b = c.S.FactorsAt(c.K).Build ?? Deps.At(c.S.Aux.Build, c.K, 1);
                if (f < 1) return b < 0.95 ? $"the fire still building up to full speed (about {Text.Times(f)})" : $"the model's top-speed limit (about {Text.Times(f)}; the real fire could be faster)";
                return $"the steep-country effects (about {Text.Times(f)}, model indicative)";
            }
        }
    }

    static string Line(string key, double f, PhraseCtx c, string fuelSummary, double nowMs, MoistureReasonParts? parts)
    {
        SimStateView s = c.S;
        int k = c.K;
        switch (key)
        {
            case "direction":
                return c.Pos == "back"
                    ? $"Position: the back of the fire, burning into the wind → about {PctOf(f)} of the head-fire rate. The wind and slope numbers are what drive the head fire."
                    : $"Position: a flank of the fire, burning across the wind → about {PctOf(f)} of the head-fire rate. A wind change can turn this flank into a head fire.";
            case "slope":
                if (c.Pos != "head")
                    return $"Slope: the head fire runs {(f >= 1 ? "uphill" : "downhill")} → about {Text.Times(f)} (doubles every 10° uphill); this edge itself burns {Text.Int(Math.Abs(c.Th))}° {(c.Th >= 0 ? "uphill" : "downhill")}.";
                return $"Slope: {Text.Int(Math.Abs(c.Th))}° {(c.Th >= 0 ? "uphill" : "downhill")} along the spread → about {Text.Times(f)} (doubles every 10° uphill).";
            case "wind":
            {
                string drawn = c.Fw * 3.6 >= 1 ? $"; about {Text.Int(c.Fw * 3.6)} km/h of it is air drawn in by the fire" : "";
                string from = Text.CompassWord(c.WindFrom);
                return $"Wind: {Text.Int(c.U * 3.6)} km/h from the {(from.Length > 0 ? from : "variable directions")} {WindEffect(f, c)}{drawn}.";
            }
            case "moisture":
                return $"Litter moisture {Text.Int(c.M)} % ({Text.Int(s.MoistureAfdrs[k])} % by the AFDRS equations; {MoistureReason(s, k, nowMs, parts)}) → {Text.Times(f)}.";
            case "fuel":
            {
                string name = Deps.TypeRow(s.Fuel.Type[k])?.Name ?? "fuel";
                return $"{fuelSummary} → {Text.Times(f)} relative to typical {name.ToLowerInvariant()}.";
            }
            default:
            {
                FireAux aux = s.Aux;
                if (Deps.At(aux.Attach, k, 0) > 0.3) return $"Terrain: flames attaching to this steep slope (eruptive regime) → {Text.Times(f)} (model indicative).";
                if (k < aux.VlsActive.Length && aux.VlsActive[k] != 0) return $"Terrain: sideways run in the lee-slope eddy → {Text.Times(f)} (model indicative).";
                if (Deps.At(aux.Junction, k, 1) > 1.05) return $"Terrain: two fire lines closing in → {Text.Times(f)} (model indicative).";
                double b = s.FactorsAt(k).Build ?? Deps.At(aux.Build, k, 1);
                if (b < 0.95) return $"Build-up: the fire is still growing to its full speed (about {Text.Int(100 * b)} %) → {Text.Times(f)} (model indicative).";
                if (f < 1) return $"Speed limit: the fire models are not tested beyond about 15 km/h in forest, so the head rate is capped here → {Text.Times(f)}; the real fire could be faster.";
                return $"Terrain and fire dynamics → {Text.Times(f)} (model indicative).";
            }
        }
    }
}
