// src/scenario/windDirection.ts: the user's wind direction changes, as a transform of the forecast. Here because the simulation uses it.
namespace Fs.Solver.Scenario;

using Fs.Solver.Atmosphere;

public enum WindChangePhase
{
    [Wire("scheduled")] Scheduled,
    [Wire("turning")] Turning,
    [Wire("done")] Done,
}

public sealed class WindSwing
{
    public required double T0 { get; set; }
    public required double From { get; set; }
    public required double To { get; set; }
}

/// <summary>Where the TypeScript takes <c>{ time }</c> or <c>{ dir, time }</c> picks of an edit, pass the edit itself.</summary>
public static class WindDirection
{
    public const double WindTurnS = 900;
    public const double WindTurnStepDeg = 15;

    public static double WindDirectionTime(double seconds, double durationS)
    {
        if (!(seconds > 0)) return 0;
        double last = Math.Max(0, Math.Floor((durationS - 60) / 60) * 60);
        return Math.Min(Math.Ceiling(seconds / 60) * 60, last);
    }

    public static double TurnFraction(double elapsedS) => elapsedS > 0 ? Units.Smoothstep(0, WindTurnS, elapsedS) : 0;

    public static double TurnDirection(double from, double to, double f) => Units.WrapDeg(from + Units.AngleDiffDeg(to, from) * f);

    public static WindChangePhase WindChangePhase(WindDirectionEdit edit, double nowS)
    {
        if (nowS < edit.Time) return Scenario.WindChangePhase.Scheduled;
        return nowS < edit.Time + WindTurnS ? Scenario.WindChangePhase.Turning : Scenario.WindChangePhase.Done;
    }

    public static double WindRerunFrom(WindDirectionEdit e) => Math.Min(e.MadeAt ?? e.Time, e.Time);

    public static WindDirectionEdit[] WindDirectionEdits(IEnumerable<ScenarioEdit> list)
    {
        WindDirectionEdit[] a = list.OfType<WindDirectionEdit>().ToArray();
        SortByTime(a);
        return a;
    }

    /// <summary>
    /// The sort of V8 below 64 elements with the comparator a.time - b.time: a first run, then binary insertion. A NaN
    /// time compares as equal to every time there, so the order of a list with one is not that of a C# sort.
    /// </summary>
    static void SortByTime(WindDirectionEdit[] a)
    {
        if (a.Length < 2) return;
        static bool Before(WindDirectionEdit x, WindDirectionEdit y) => x.Time - y.Time < 0;
        bool down = Before(a[1], a[0]);
        int run = 2;
        while (run < a.Length && Before(a[run], a[run - 1]) == down) run++;
        if (down) Array.Reverse(a, 0, run);
        for (int start = run; start < a.Length; start++)
        {
            WindDirectionEdit pivot = a[start];
            int left = 0, right = start;
            while (left < right)
            {
                int mid = left + ((right - left) >> 1);
                if (Before(pivot, a[mid])) right = mid;
                else left = mid + 1;
            }
            Array.Copy(a, left, a, left + 1, start - left);
            a[left] = pivot;
        }
    }

    public static double? WindOverrideFrom(IReadOnlyList<WindDirectionEdit> edits)
    {
        double? from = null;
        foreach (WindDirectionEdit e in edits)
            if (double.IsFinite(e.Time) && double.IsFinite(e.Dir) && (from is null || e.Time < from)) from = e.Time;
        return from;
    }

    public static IReadOnlyList<T> ForecastSwingsKept<T>(IReadOnlyList<T> changes, Func<T, double> time, double startMs, IReadOnlyList<WindDirectionEdit> edits)
    {
        double? from = WindOverrideFrom(edits);
        if (from is null) return changes;
        double limit = startMs + from.Value * 1000;
        return changes.Where(c => time(c) < limit).ToArray();
    }

    public static (T? Next, bool Replaced) ForecastSwingNotice<T>(IReadOnlyList<T> changes, Func<T, double> time, double startMs, IReadOnlyList<WindDirectionEdit> edits, double nowMs) where T : class
    {
        IReadOnlyList<T> kept = ForecastSwingsKept(changes, time, startMs, edits);
        T? next = kept.FirstOrDefault(c => time(c) > nowMs);
        return (next, next is null && !ReferenceEquals(kept, changes) && changes.Any(c => time(c) > nowMs));
    }

    /// <summary>The forecast stamp at <paramref name="tMs"/>: the stamp itself, or the interpolation of its bracket (the nearest stamp held outside).</summary>
    static WeatherHour StampAt(IReadOnlyList<WeatherHour> hours, double tMs)
    {
        int n = hours.Count;
        if (tMs <= hours[0].Time) return At(hours[0], tMs);
        if (tMs >= hours[n - 1].Time) return At(hours[n - 1], tMs);
        int lo = 0, hi = n - 1;
        while (hi - lo > 1)
        {
            int m = (lo + hi) >> 1;
            if (hours[m].Time <= tMs) lo = m;
            else hi = m;
        }
        WeatherHour a = hours[lo], b = hours[hi];
        return a.Time == tMs ? a : At(WeatherInterp.InterpolateHour(a, b, (tMs - a.Time) / (b.Time - a.Time)), tMs);
    }

    static WeatherHour At(WeatherHour h, double tMs)
    {
        WeatherHour c = h.Copy();
        c.Time = tMs;
        return c;
    }

    /// <summary>The value of the last swing that has started by <paramref name="tMs"/>, or null before the first one.</summary>
    static double? SwingsAt(IReadOnlyList<WindSwing> swings, double tMs)
    {
        WindSwing? s = null;
        foreach (WindSwing x in swings)
        {
            if (x.T0 <= tMs) s = x;
            else break;
        }
        if (s is null) return null;
        double f = TurnFraction((tMs - s.T0) / 1000);
        return f <= 0 ? s.From : f >= 1 ? s.To : TurnDirection(s.From, s.To, f);
    }

    /// <summary>The changes a plan uses, in (time, list index) order.</summary>
    static WindDirectionEdit[] PlanOrder(IReadOnlyList<WindDirectionEdit> edits) =>
        edits.Where(e => double.IsFinite(e.Time) && double.IsFinite(e.Dir)).OrderBy(e => e.Time).ToArray();

    public static WindSwing[] PlanSwings(WeatherSeries series, double startMs, IReadOnlyList<WindDirectionEdit> edits)
    {
        var swings = new List<WindSwing>();
        foreach (WindDirectionEdit e in PlanOrder(edits))
        {
            double t0 = startMs + e.Time * 1000;
            double to = Units.WrapDeg(e.Dir);
            double from = SwingsAt(swings, t0) ?? (series.Hours.Length > 0 ? Units.WrapDeg(StampAt(series.Hours, t0).WindDir10) : to);
            swings.Add(new WindSwing { T0 = t0, From = from, To = to });
        }
        return swings.ToArray();
    }

    public static SimWindChange[] UserWindChanges(WeatherSeries series, double startMs, IReadOnlyList<WindDirectionEdit> edits, Func<double, double> speedAt)
    {
        WindDirectionEdit[] order = PlanOrder(edits);
        WindSwing[] swings = PlanSwings(series, startMs, edits);
        var @out = new SimWindChange[swings.Length];
        for (int i = 0; i < swings.Length; i++)
        {
            WindSwing s = swings[i];
            @out[i] = new SimWindChange
            {
                Id = order[i].Id,
                Time = s.T0,
                FromDir = s.From,
                ToDir = s.To,
                PreSpeed = speedAt(s.T0),
                PostSpeed = speedAt(s.T0 + WindTurnS * 1000),
            };
        }
        return @out;
    }

    public static double? WindDirectionAt(WeatherSeries series, double startMs, IReadOnlyList<WindDirectionEdit> edits, double tMs) =>
        SwingsAt(PlanSwings(series, startMs, edits), tMs);

    public static WeatherSeries ApplyWindDirection(WeatherSeries series, double startMs, IReadOnlyList<WindDirectionEdit> edits)
    {
        if (edits.Count == 0 || series.Hours.Length == 0) return series;
        WindSwing[] swings = PlanSwings(series, startMs, edits);
        if (swings.Length == 0) return series;
        var times = new List<double>();
        var seen = new HashSet<double>();
        foreach (WindSwing s in swings)
        {
            double m = Math.Max(1, Math.Ceiling(Math.Abs(Units.AngleDiffDeg(s.To, s.From)) * 1.5 / WindTurnStepDeg));
            for (int k = 0; k <= m; k++)
            {
                double t = s.T0 + FsConv.Round(k * WindTurnS * 1000 / m);
                if (seen.Add(t)) times.Add(t);
            }
        }
        var have = new HashSet<double>(series.Hours.Select(h => h.Time));
        IEnumerable<WeatherHour> added = times.Where(t => !have.Contains(t)).Select(t => StampAt(series.Hours, t));
        WeatherHour[] merged = series.Hours.Concat(added).OrderBy(h => h.Time).ToArray();
        double first = swings[0].T0;
        var hours = new WeatherHour[merged.Length];
        for (int i = 0; i < merged.Length; i++)
        {
            WeatherHour h = merged[i];
            hours[i] = h;
            if (h.Time < first) continue;
            double? d = SwingsAt(swings, h.Time);
            if (d is null) continue;
            double turn = Units.AngleDiffDeg(d.Value, h.WindDir10);
            WeatherHour @out = h.Copy();
            @out.WindDir10 = d.Value;
            if (h.WindProfile is { } profile)
                @out.WindProfile = profile.Select(p =>
                {
                    WindAtHeight c = p.Copy();
                    c.Dir = Units.WrapDeg(p.Dir + turn);
                    return c;
                }).ToArray();
            if (h.PressureLevels is { } levels)
                @out.PressureLevels = levels.Select(l =>
                {
                    PressureLevelData c = l.Copy();
                    c.WindDir = Units.WrapDeg(l.WindDir + turn);
                    return c;
                }).ToArray();
            hours[i] = @out;
        }
        WeatherSeries turned = series.Copy();
        turned.Hours = hours;
        return turned;
    }
}
