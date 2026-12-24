// The part of src/scenario/windDirection.ts the demo engine needs, for a series without profiles or pressure levels.
// The real port belongs to Fs.Scenario (lane D2); this goes when the screens reference it.
namespace Fs.App.Mock;

internal static class MockWindDirection
{
    public const double WindTurnS = 900;
    private const double WindTurnStepDeg = 15;

    public static double Time(double seconds, double durationS)
    {
        if (!(seconds > 0)) return 0;
        var last = Math.Max(0, Math.Floor((durationS - 60) / 60) * 60);
        return Math.Min(Math.Ceiling(seconds / 60) * 60, last);
    }

    public static double RerunFrom(WindDirectionEdit e) => Math.Min(e.MadeAt ?? e.Time, e.Time);

    public static List<WindDirectionEdit> Edits(IEnumerable<ScenarioEdit> edits) => edits.OfType<WindDirectionEdit>().OrderBy(e => e.Time).ToList();

    public static IReadOnlyList<WindChange> ForecastSwingsKept(IReadOnlyList<WindChange> changes, double startMs, IReadOnlyList<WindDirectionEdit> edits)
    {
        var from = edits.Where(e => double.IsFinite(e.Time) && double.IsFinite(e.Dir)).Select(e => (double?)e.Time).Min();
        return from is null ? changes : changes.Where(c => c.Time < startMs + from.Value * 1000).ToList();
    }

    public sealed record Swing(string Id, double T0, double From, double To);

    private static double TurnDirection(double from, double to, double f) => Units.WrapDeg(from + Units.AngleDiffDeg(to, from) * f);

    private static double? SwingsAt(IReadOnlyList<Swing> swings, double tMs)
    {
        Swing? s = null;
        foreach (var x in swings)
        {
            if (x.T0 <= tMs) s = x;
            else break;
        }

        if (s is null) return null;
        var elapsed = (tMs - s.T0) / 1000;
        var f = elapsed > 0 ? Units.Smoothstep(0, WindTurnS, elapsed) : 0;
        return f <= 0 ? s.From : f >= 1 ? s.To : TurnDirection(s.From, s.To, f);
    }

    public static List<Swing> PlanSwings(WeatherSeries series, double startMs, IReadOnlyList<WindDirectionEdit> edits)
    {
        var swings = new List<Swing>();
        foreach (var e in edits.Where(e => double.IsFinite(e.Time) && double.IsFinite(e.Dir)).OrderBy(e => e.Time))
        {
            var t0 = startMs + e.Time * 1000;
            var to = Units.WrapDeg(e.Dir);
            var from = SwingsAt(swings, t0) ?? (series.Hours.Length > 0 ? Units.WrapDeg(WeatherSeriesHelpers.WeatherAt(series, t0).WindDir10) : to);
            swings.Add(new Swing(e.Id, t0, from, to));
        }

        return swings;
    }

    public static WeatherSeries Apply(WeatherSeries series, double startMs, IReadOnlyList<WindDirectionEdit> edits)
    {
        if (edits.Count == 0 || series.Hours.Length == 0) return series;
        var swings = PlanSwings(series, startMs, edits);
        if (swings.Count == 0) return series;
        var times = new HashSet<double>();
        foreach (var s in swings)
        {
            var m = Math.Max(1, (int)Math.Ceiling(Math.Abs(Units.AngleDiffDeg(s.To, s.From)) * 1.5 / WindTurnStepDeg));
            for (var k = 0; k <= m; k++) times.Add(s.T0 + Units.JsRound(k * WindTurnS * 1000 / m));
        }

        var have = series.Hours.Select(h => h.Time).ToHashSet();
        var added = times.Where(t => !have.Contains(t)).Select(t => Stamped(series, t));
        var first = swings[0].T0;
        var hours = series.Hours.Concat(added).OrderBy(h => h.Time)
            .Select(h => h.Time < first || SwingsAt(swings, h.Time) is not { } d ? h : Turned(h, d))
            .ToArray();
        var turned = series.Copy();
        turned.Hours = hours;
        return turned;
    }

    private static WeatherHour Stamped(WeatherSeries series, double t)
    {
        var h = WeatherSeriesHelpers.WeatherAt(series, t).Copy();
        h.Time = t;
        return h;
    }

    private static WeatherHour Turned(WeatherHour hour, double dir)
    {
        var h = hour.Copy();
        h.WindDir10 = dir;
        return h;
    }
}
