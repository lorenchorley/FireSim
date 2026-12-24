// src/explain/engine.ts: the insight engine (spec §10, §2.4).
// Every registry detector runs each 60 s of simulated time and drives a per-key state machine
// idle → armed → shown → cooldown → idle (§10.1): armed when score ≥ 1; shown after the rule's persistence; active while
// score ≥ 0.8; a more severe candidate bypasses persistence and cool-down; at most 3 new insights per cycle; a new key
// near an active one of its kind tracks silently. Deterministic: fixed rule order, sorted keys, ties broken by key.
using System.Diagnostics;
using Fs.Explain.Rules;
using Fs.Solver.Fire.Models;
using Fs.Solver.Fuel;
using Fs.Solver.Sim;
using static Fs.Explain.Rules.Types;

namespace Fs.Explain;

public sealed class InsightEngineOptions
{
    /// <summary>unix ms of the scenario start (else learnt from ForecastInsights, else weather.time is used as "now").</summary>
    public double? StartTime { get; set; }
    /// <summary>fire/ afdrsFbi (spec §2.4) for the S13 "FBI ≥ 50" branch; null → weather branch only.</summary>
    public Func<FuelType, WeatherHour, double, double, double, AfdrsFbiResult>? AfdrsFbi { get; set; } =
        static (type, w, lon, df, kbdi) => Fbi.AfdrsFbi(type, w, lon, df, kbdi);
    /// <summary>Fuel type the FBI is evaluated for (dominant burnable type).</summary>
    public FuelType FbiFuelType { get; set; } = FuelType.DryForestShrubby;
    /// <summary>fuel/ fuelSummary (spec §4.7) for ExplainAt; default: fuel/fuelMap with a local fallback.</summary>
    public Func<FuelMap, int, string>? FuelSummary { get; set; }
    /// <summary>fuel/moisture per-cell breakdown for the "Why here?" moisture reason.</summary>
    public Func<int, MoistureReasonParts?>? MoistureBreakdown { get; set; }
    /// <summary>Rate-of-spread provider for the DMZ sweep (default: Mk5 estimate).</summary>
    public DmzRosFn? DmzRos { get; set; }
    /// <summary>Rules to run (default: the full registry, in registry order).</summary>
    public IReadOnlyList<InsightRule>? Rules { get; set; }
}

public enum KeyPhase { Idle = 0, Armed = 1, Shown = 2, Cooldown = 3 }

public sealed class KeyState
{
    public required string Key { get; set; }
    public required InsightKind Kind { get; set; }
    public KeyPhase Phase { get; set; }
    public int Cycles { get; set; }
    /// <summary>Severity rank of the last shown card (−1 none).</summary>
    public int Sev { get; set; } = -1;
    public double OffAt { get; set; } = double.NegativeInfinity;
    public double ShownAt { get; set; } = double.NegativeInfinity;
    public double Cooldown { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public KeyState Copy() => (KeyState)MemberwiseClone();
}

public sealed class EngineCheckpoint
{
    public int V { get; set; } = 1;
    public required List<KeyState> States { get; set; }
    public required EngineMemory Mem { get; set; }
    public required double StartMs { get; set; }
    public float[]? DmzLayer { get; set; }
}

public sealed class InsightEngine : IExplainEngine
{
    sealed class Ready
    {
        public required KeyState St;
        public required Candidate C;
        public required InsightRule Rule;
        public required bool Escalation;
        public required double Dist;
    }

    sealed record FcCache(WeatherSeries Series, int N, double Start, double Lon, ForecastAnalysis A);

    public readonly Terrain Terrain;
    public readonly TerrainDerived Derived;
    public readonly FuelMap Fuel;
    public readonly TerrainFeatures Features;
    public readonly StaticMaps Statics;
    readonly InsightEngineOptions opts;
    readonly CycleContext ctx;
    readonly IReadOnlyList<InsightRule> rules;
    readonly Dictionary<InsightKind, InsightRule> ruleOf = [];
    OrderedDictionary<string, KeyState> states = new(StringComparer.Ordinal);
    EngineMemory mem = Context.FreshMemory();
    double startMs;
    readonly DmzComputer dmz;
    float[]? dmzLayer;
    FcCache? fcCache;
    readonly Dictionary<int, RidgeGeo> geoCache = [];

    /// <summary>Wall-clock ms of the last update (performance monitor).</summary>
    public double LastUpdateMs;

    public InsightEngine(Terrain terrain, TerrainDerived derived, FuelMap fuel, TerrainFeatures features, InsightEngineOptions? opts = null)
    {
        Terrain = terrain;
        Derived = derived;
        Fuel = fuel;
        Features = features;
        this.opts = opts ?? new InsightEngineOptions();
        Statics = new StaticMaps(terrain, derived, fuel, features);
        ctx = new CycleContext(terrain, derived, fuel, features, Statics);
        rules = this.opts.Rules ?? Registry.RuleList;
        foreach (InsightRule r in rules) ruleOf[r.Kind] = r;
        startMs = this.opts.StartTime ?? double.NaN;
        dmz = new DmzComputer(terrain, fuel);
        ctx.ServiceDmz = (c, change) =>
        {
            DmzResult r = dmz.Compute(c.S, c.Front, c.NFront, change, this.opts.DmzRos);
            EngineMemory m = c.Mem;
            m.DmzCells = r.Cells;
            m.DmzAreaHa = r.AreaHa;
            m.DmzX = r.X;
            m.DmzY = r.Y;
            dmzLayer = r.Cells > 0 ? r.Layer : null;
        };
    }

    /// <summary>The engine the simulation builds (SimulationOptions.ExplainFactory).</summary>
    public static InsightEngine Create(ExplainEngineArgs a) => new(a.Terrain, a.Derived, a.Fuel, a.Features, new InsightEngineOptions
    {
        StartTime = a.StartTime,
        FbiFuelType = a.FbiFuelType,
        MoistureBreakdown = k =>
        {
            var b = a.MoistureBreakdown(k);
            return new MoistureReasonParts { Anomaly = b.Anomaly, RainMemory = b.RainMemory, HoursSinceRainEff = b.HoursSinceRainEff, Dew = b.Dew, Offset = b.Offset };
        },
    });

    /// <summary>Recompute fuel-dependent caches after fuel edits (recent burns, wet gullies, fuel breaks).</summary>
    public void RefreshFuel()
    {
        Statics.RefreshFuel();
        // §10.5: the DMZ is recomputed on edits.
        mem.DmzT = double.NaN;
    }

    /// <summary>Overlay rasters for SimSnapshot.layers (spec §2.1): 'dmz' while a change is ≤ 60 min away.</summary>
    public OrderedDictionary<string, float[]> Layers()
    {
        var result = new OrderedDictionary<string, float[]>(StringComparer.Ordinal);
        if (dmzLayer != null && mem.DmzCells > 0) result["dmz"] = dmzLayer;
        return result;
    }

    ForecastAnalysis? Analysis(WeatherSeries series, double lonDeg)
    {
        WeatherHour[] hs = series.Hours;
        if (hs.Length == 0) return null;
        double start = double.IsFinite(startMs) ? startMs : hs[0].Time;
        FcCache? c = fcCache;
        if (c != null && c.Series == series && c.N == hs.Length && c.Start == start && c.Lon == lonDeg) return c.A;
        double dur = Math.Max(0, (hs[^1].Time - start) / 1000);
        ForecastAnalysis a = Forecast.AnalyseSeries(series, start, dur, lonDeg);
        fcCache = new FcCache(series, hs.Length, start, lonDeg, a);
        return a;
    }

    /// <summary>Run the detectors (every 60 s of simulated time; calls in between return nothing).</summary>
    public Insight[] Update(SimStateView s)
    {
        long t0 = Stopwatch.GetTimestamp();
        double tSim = s.Time > 1e11 ? (s.Time - (double.IsFinite(startMs) ? startMs : s.Series.Hours.Length > 0 ? s.Series.Hours[0].Time : s.Time)) / 1000 : s.Time;
        if (!double.IsNaN(mem.LastRunT) && tSim - mem.LastRunT < Params.Engine.CadenceS - 1e-6 && tSim >= mem.LastRunT) return [];
        double lon = Terrain.Grid.Origin.Lon;
        // A Wind direction change replaces the forecast's later wind changes: they do not come, so no card and no Danger
        // zone is made for them. The user's own changes that may be counted are cards of their own, from when they were made.
        ForecastAnalysis? fc = Analysis(s.Series, lon);
        double? from = s.WindOverrideFromMs;
        List<WindChange> own = UserChanges(s.WindUserChanges);
        ForecastAnalysis? seen = fc != null && (from != null || own.Count > 0)
            ? new ForecastAnalysis { Changes = MergeChanges(from is { } f ? fc.Changes.FindAll(c => c.Time < f) : fc.Changes, own), Peaks = fc.Peaks }
            : fc;
        ctx.Prepare(s, mem, startMs, seen);
        var fbiFn = opts.AfdrsFbi;
        ctx.AfdrsFbi = fbiFn != null ? w => fbiFn(opts.FbiFuelType, w, lon, s.DroughtFactor, s.Kbdi).Fbi : null;
        // New spot fires since the last cycle.
        var newSpots = new List<SpotFire>();
        double maxId = mem.SpotMaxId;
        foreach (SpotFire sp in s.SpotFires)
        {
            if (sp.Id > mem.SpotMaxId) newSpots.Add(sp);
            if (sp.Id > maxId) maxId = sp.Id;
        }
        ctx.NewSpots = newSpots;

        // Detect.
        var cands = new Dictionary<string, (Candidate C, InsightRule Rule)>(StringComparer.Ordinal);
        foreach (InsightRule rule in rules)
        {
            foreach (Candidate c in rule.Detect(s, ctx))
            {
                if (!cands.TryGetValue(c.Key, out var o) || SevRank(c.Severity) > SevRank(o.C.Severity) || (c.Severity == o.C.Severity && c.Score > o.C.Score))
                    cands[c.Key] = (c, rule);
            }
        }

        // State machine.
        double t = ctx.T;
        var keySet = new HashSet<string>(states.Keys, StringComparer.Ordinal);
        foreach (string k in cands.Keys) keySet.Add(k);
        var keys = new List<string>(keySet);
        keys.Sort(StringComparer.Ordinal);
        var ready = new List<Ready>();
        foreach (string key in keys)
        {
            bool got = cands.TryGetValue(key, out var hit);
            states.TryGetValue(key, out KeyState? st);
            InsightRule? rule = got ? hit.Rule : st != null ? ruleOf.GetValueOrDefault(st.Kind) : null;
            if (rule == null) continue;
            if (st == null)
            {
                st = new KeyState { Key = key, Kind = rule.Kind, Cooldown = rule.Cooldown };
                states.Add(key, st);
            }
            double score = got ? hit.C.Score : 0;
            int sev = got ? SevRank(hit.C.Severity) : -1;
            double persistence = (got ? hit.C.Persistence : null) ?? rule.Persistence;
            if (got)
            {
                st.Cooldown = hit.C.Cooldown ?? rule.Cooldown;
                st.X = hit.C.X;
                st.Y = hit.C.Y;
            }
            bool escalation = false;
            if (st.Phase == KeyPhase.Cooldown)
            {
                if (t - st.OffAt >= st.Cooldown) st.Phase = KeyPhase.Idle;
                else if (score >= 1 && sev > st.Sev) escalation = true;
            }
            if (st.Phase == KeyPhase.Shown)
            {
                if (score >= Params.Engine.Hysteresis)
                {
                    if (score >= 1 && sev > st.Sev) escalation = true;
                }
                else
                {
                    st.Phase = KeyPhase.Cooldown;
                    st.OffAt = t;
                }
            }
            else if (st.Phase == KeyPhase.Armed)
            {
                if (score >= 1) st.Cycles++;
                else
                {
                    st.Phase = KeyPhase.Idle;
                    st.Cycles = 0;
                }
                if (score >= 1 && st.Sev >= 0 && sev > st.Sev) escalation = true;
            }
            else if (st.Phase == KeyPhase.Idle)
            {
                if (score >= 1)
                {
                    st.Phase = KeyPhase.Armed;
                    st.Cycles = 1;
                }
            }
            if (got && (escalation || (st.Phase == KeyPhase.Armed && st.Cycles >= persistence)))
                ready.Add(new Ready { St = st, C = hit.C, Rule = rule, Escalation = escalation, Dist = ctx.DistToHead(hit.C.X, hit.C.Y) });
            if (st.Phase == KeyPhase.Idle && !got) states.Remove(key);
        }

        // Kind-level de-duplication, ranking and the per-cycle cap.
        var selected = new List<Ready>();
        var kept = new List<Ready>();
        // Active (shown or cooling) keys per kind, for the de-dup radius test.
        var active = new Dictionary<InsightKind, List<KeyState>>();
        if (ready.Count > 0)
        {
            foreach (KeyState o in states.Values)
            {
                if (!(o.Phase == KeyPhase.Shown || (o.Phase == KeyPhase.Cooldown && t - o.OffAt < o.Cooldown))) continue;
                if (!active.TryGetValue(o.Kind, out var l)) active[o.Kind] = l = [];
                l.Add(o);
            }
        }
        foreach (Ready r in ready)
        {
            if (!r.Escalation && Suppressed(r, active.GetValueOrDefault(r.St.Kind)))
            {
                // Track silently as shown so it neither spams nor re-arms while the nearby card is active.
                Show(r, t);
                if (active.TryGetValue(r.St.Kind, out var l)) l.Add(r.St);
                continue;
            }
            kept.Add(r);
        }
        kept.Sort(static (a, b) =>
        {
            int sev = SevRank(b.C.Severity) - SevRank(a.C.Severity);
            if (sev != 0) return sev;
            int c = Js.Cmp(b.C.Score - a.C.Score);
            if (c != 0) return c;
            c = Js.Cmp(a.Dist - b.Dist);
            return c != 0 ? c : string.CompareOrdinal(a.St.Key, b.St.Key);
        });
        foreach (Ready r in kept)
        {
            if (selected.Count >= Params.Engine.MaxNewPerCycle) break;
            // Same-cycle duplicates: a lower-ranked key near an already selected one of its kind tracks silently.
            if (!r.Escalation && r.Rule.DedupRadiusM > 0)
            {
                bool near = selected.Exists(o => o.St.Kind == r.St.Kind && SevRank(o.C.Severity) >= SevRank(r.C.Severity)
                    && FsMath.Hypot(o.C.X - r.C.X, o.C.Y - r.C.Y) <= r.Rule.DedupRadiusM);
                if (near)
                {
                    Show(r, t);
                    continue;
                }
            }
            selected.Add(r);
        }
        var result = new Insight[selected.Count];
        for (int i = 0; i < selected.Count; i++)
        {
            Ready r = selected[i];
            Show(r, t);
            r.Rule.OnShown?.Invoke(r.C, mem);
            result[i] = Render(r.Rule, r.C, t);
        }
        mem.PrevRunT = mem.LastRunT;
        mem.LastRunT = t;
        mem.SpotMaxId = maxId;
        mem.SpotSeen = s.SpotFires.Count;
        LastUpdateMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        return result;
    }

    static void Show(Ready r, double t)
    {
        r.St.Phase = KeyPhase.Shown;
        r.St.Sev = SevRank(r.C.Severity);
        r.St.ShownAt = t;
        r.St.Cycles = 0;
    }

    /// <summary>A new key of a kind with an active (shown / cooling) key within the rule's de-dup radius, as severe or more.</summary>
    static bool Suppressed(Ready r, List<KeyState>? active)
    {
        double rad = r.Rule.DedupRadiusM;
        if (!(rad > 0) || active == null) return false;
        int sev = SevRank(r.C.Severity);
        foreach (KeyState o in active)
        {
            if (o == r.St || o.Sev < sev) continue;
            if (FsMath.Hypot(o.X - r.C.X, o.Y - r.C.Y) <= rad) return true;
        }
        return false;
    }

    static Insight Render(InsightRule rule, Candidate c, double t) =>
        Forecast.ToInsight($"{c.Key}@{Js.Str(FsConv.Round(t))}", rule.Kind, c.Severity, t, c.X, c.Y, c.Key, rule.Render(c));

    /// <summary>"Why here?" explanation of the cell at (x, y) (spec §10.4).</summary>
    public CellExplanation ExplainAt(double x, double y, SimStateView s)
    {
        var o = new ExplainOptions { FuelSummary = opts.FuelSummary ?? DefaultFuelSummary, MoistureBreakdown = opts.MoistureBreakdown };
        if (double.IsFinite(startMs)) o.StartMs = startMs;
        return ExplainCell.Explain(x, y, s, o);
    }

    /// <summary>Forecast cards over [start, start + duration + 3 h] (spec §10.3). Also records the scenario start.</summary>
    public Insight[] ForecastInsights(WeatherSeries series, double start, double duration, double lonDeg)
    {
        if (!double.IsFinite(startMs)) startMs = start;
        GridSpec g = Terrain.Grid;
        ForecastAnalysis a = Forecast.AnalyseSeries(series, start, duration, lonDeg);
        fcCache = new FcCache(series, series.Hours.Length, start, lonDeg, a);
        var fbi = opts.AfdrsFbi;
        List<Insight> result = Forecast.BuildForecastInsights(
            series, start, duration, lonDeg,
            new ForecastTerrain
            {
                X = g.X0 + (g.Nx - 1) * g.CellSize / 2,
                Y = g.Y0 + (g.Ny - 1) * g.CellSize / 2,
                Relief = Statics.Relief,
                LeeOfDivide = Statics.LeeOfDivide,
                RidgeGeometry = from => GeneralRules.RidgeGeometry(Statics, Features, Terrain, from, geoCache),
            },
            a,
            fbi != null ? w => fbi(opts.FbiFuelType, w, lonDeg, series.DroughtFactor ?? Params.Forecast.DefaultDf, series.Kbdi ?? 0).Fbi : null);
        // The daily high-drought card of t0 is the forecast one.
        if (result.Exists(i => i.Kind == InsightKind.HighDrought)) mem.HighDroughtDay = Physics.LocalDate(start);
        return [.. result];
    }

    public object Checkpoint() => new EngineCheckpoint
    {
        States = [.. states.Values.Select(s => s.Copy())],
        Mem = mem.Copy(),
        StartMs = startMs,
        DmzLayer = (float[]?)dmzLayer?.Clone(),
    };

    public void Restore(object c)
    {
        if (c is not EngineCheckpoint { V: 1 } cp) throw new InvalidOperationException("InsightEngine.restore: unknown checkpoint");
        states = new OrderedDictionary<string, KeyState>(StringComparer.Ordinal);
        foreach (KeyState s in cp.States) states[s.Key] = s.Copy();
        mem = cp.Mem.Copy();
        startMs = cp.StartMs;
        dmzLayer = (float[]?)cp.DmzLayer?.Clone();
        // The fuel map may have been rewound with the sim (edits): rebuild the fuel-dependent caches.
        Statics.RefreshFuel();
    }

    /// <summary>fuel/ fuelSummary (spec §4.7), falling back to the local summary on a partial fuel map.</summary>
    static string DefaultFuelSummary(FuelMap fuel, int k)
    {
        try
        {
            string t = FuelMapExt.FuelSummary(fuel, k);
            if (!string.IsNullOrEmpty(t) && !t.Contains("NaN", StringComparison.Ordinal) && !t.Contains("undefined", StringComparison.Ordinal)) return t;
        }
        catch (Exception e) when (e is not NotImplementedException)
        {
            // fall through
        }
        return ExplainCell.LocalFuelSummary(fuel, k);
    }

    /// <summary>The user's Wind direction changes that count as a "wind change" (a turn of 45° or more, 15 km/h or more after it).</summary>
    static List<WindChange> UserChanges(IReadOnlyList<SimWindChange>? list)
    {
        var result = new List<WindChange>();
        foreach (SimWindChange c in list ?? [])
        {
            double shift = Util.AngDist(c.ToDir, c.FromDir);
            if (shift < Params.WindChange.MinShiftDeg || c.PostSpeed * 3.6 < Params.WindChange.MinPostKmh) continue;
            result.Add(new WindChange { Time = c.Time, Hour = c.Time, FromDir = c.FromDir, ToDir = c.ToDir, Shift = shift, PreSpeed = c.PreSpeed, PostSpeed = c.PostSpeed, User = c.Id });
        }
        return result;
    }

    /// <summary>Both sorted by time (the forecast's first at equal times).</summary>
    static List<WindChange> MergeChanges(List<WindChange> forecast, List<WindChange> own)
    {
        List<WindChange> all = [.. forecast, .. own];
        if (own.Count > 0) Js.Sort(all, static (a, b) => Js.Cmp(a.Time - b.Time));
        return all;
    }
}
