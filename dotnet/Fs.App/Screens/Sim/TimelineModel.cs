// The maths of the transport controls: timeline, ticks, fast-forward bar, time popover. From src/ui/screens/sim/timelineModel.ts.
using System.Globalization;
using System.Text.RegularExpressions;
using static Fs.App.Core.Units;

namespace Fs.App.Screens.Sim;

public sealed record DragState(double AnchorX, double AnchorT, double Factor, double T);

/// <summary>Spacing (s) of labelled ticks and of the small ones (null when they would be closer than 6 px).</summary>
public sealed record TickPlan(double LabelS, double? MinorS);

public sealed record TimeTick(double T, bool Major);

public sealed record CardMark(double Frac, InsightSeverity Severity);

public static partial class TimelineModel
{
    /// <summary>Shift+arrow / PageUp / PageDown jump by this much (s).</summary>
    public const double BIG_STEP_S = 600;

    private static readonly double[] TickIntervals = [60, 300, 600, 900, 1800, 3600, 7200, 10800, 21600, 43200, 86400];

    public static double Clamp(double v, double lo, double hi) => Math.Min(hi, Math.Max(lo, v));

    public static double TimeToFraction(double t, double duration) => duration > 0 ? Clamp(t / duration, 0, 1) : 0;

    public static double PxToTime(double x, double left, double width, double duration) =>
        !(width > 0) ? 0 : Clamp((x - left) / width * duration, 0, duration);

    public static double TimeToPx(double t, double width, double duration) => TimeToFraction(t, duration) * width;

    public static double SnapTime(double t, double snapS, double duration)
    {
        var c = Clamp(t, 0, duration);
        if (!(snapS > 0)) return c;
        var r = JsRound(c / snapS) * snapS;
        return Clamp(duration - r < snapS / 2 ? duration : r, 0, duration);
    }

    public static double SnapFor(double displayStepS, double factor = 1)
    {
        var baseS = Clamp(displayStepS, 1, 60);
        return factor < 1 ? Math.Min(baseS, 10) : baseS;
    }

    /// <summary>Fine control: the further the finger is from the track, the slower the thumb.</summary>
    public static double FineFactor(double dyPx)
    {
        var d = Math.Abs(dyPx);
        if (d < 44) return 1;
        if (d < 90) return 0.5;
        if (d < 150) return 0.25;
        return 0.1;
    }

    public static DragState DragStart(double x, double left, double width, double duration, double snapS)
    {
        var t = SnapTime(PxToTime(x, left, width, duration), snapS, duration);
        return new DragState(x, t, 1, t);
    }

    public static DragState DragMove(DragState st, double x, double dy, double width, double duration, double displayStepS)
    {
        var factor = FineFactor(dy);
        var (anchorX, anchorT) = (st.AnchorX, st.AnchorT);
        if (factor != st.Factor)
        {
            anchorX = x;
            anchorT = st.T;
        }

        var raw = anchorT + (x - anchorX) / (width > 0 ? width : 1) * duration * factor;
        var t = SnapTime(raw, SnapFor(displayStepS, factor), duration);
        return new DragState(anchorX, anchorT, factor, t);
    }

    public static double? KeyboardTarget(string key, bool shift, double from, double stepS, double duration)
    {
        double? t = key switch
        {
            "ArrowRight" or "ArrowUp" => from + (shift ? BIG_STEP_S : stepS),
            "ArrowLeft" or "ArrowDown" => from - (shift ? BIG_STEP_S : stepS),
            "PageUp" => from + BIG_STEP_S,
            "PageDown" => from - BIG_STEP_S,
            "Home" => 0,
            "End" => duration,
            _ => null,
        };
        return t is { } v ? Clamp(v, 0, duration) : null;
    }

    public static double RepeatStepS(double baseS, int repeat)
    {
        var mult = repeat < 8 ? 1 : repeat < 20 ? 5 : 20;
        return Math.Min(3600, baseS * mult);
    }

    public static TickPlan TickPlanOf(double durationS, double widthPx, double minLabelPx = 56)
    {
        double Per(double s) => durationS > 0 ? s / durationS * widthPx : double.PositiveInfinity;
        var li = Array.FindIndex(TickIntervals, s => Per(s) >= minLabelPx);
        if (li < 0) li = TickIntervals.Length - 1;
        var labelS = TickIntervals[li];
        double? minorS = null;
        for (var i = li - 1; i >= 0; i--)
        {
            var m = TickIntervals[i];
            if (labelS % m == 0)
            {
                minorS = Per(m) >= 6 ? m : null;
                break;
            }
        }

        return new TickPlan(labelS, minorS);
    }

    /// <summary>Clock-aligned ticks: multiples of the plan's spacing in local time.</summary>
    public static (List<TimeTick> Ticks, TickPlan Plan) TimeTicks(double startMs, double durationS, double utcOffsetS, double widthPx, double minLabelPx = 56)
    {
        var plan = TickPlanOf(durationS, widthPx, minLabelPx);
        var step = plan.MinorS ?? plan.LabelS;
        var local0 = JsRound(startMs / 1000) + utcOffsetS;
        var ticks = new List<TimeTick>();
        for (var k = Math.Ceiling(local0 / step); ; k++)
        {
            var t = k * step - local0;
            if (t > durationS + 1e-6) break;
            if (t < -1e-6) continue;
            ticks.Add(new TimeTick(Math.Max(0, t), k * step % plan.LabelS == 0));
        }

        return (ticks, plan);
    }

    public static (bool Start, bool End) EdgeLabels(IReadOnlyList<double> majorXs, double widthPx, double minGapPx = 56) =>
        (!majorXs.Any(x => x < minGapPx), !majorXs.Any(x => x > widthPx - minGapPx));

    /// <summary>At most one mark per bucket of the track; the more severe wins.</summary>
    public static List<CardMark> CardMarks(IEnumerable<Insight> cards, double durationS, double widthPx, double bucketPx = 5)
    {
        var per = new Dictionary<double, CardMark>();
        var order = new List<double>();
        foreach (var c in cards)
        {
            if (c.Severity is not (InsightSeverity.Danger or InsightSeverity.Watch)) continue;
            var frac = TimeToFraction(c.Time, durationS);
            var bucket = Math.Floor(frac * Math.Max(1, widthPx) / bucketPx);
            if (!per.TryGetValue(bucket, out var cur))
            {
                per[bucket] = new CardMark(frac, c.Severity);
                order.Add(bucket);
            }
            else if (cur.Severity == InsightSeverity.Watch && c.Severity == InsightSeverity.Danger) per[bucket] = cur with { Severity = InsightSeverity.Danger };
        }

        return order.Select(b => per[b]).OrderBy(m => m.Frac).ToList();
    }

    public static double OffsetSeconds(double offsetHours) => JsRound(offsetHours * 3600);

    public static double SeekReached(double from, double target, double progress) => from + (target - from) * Clamp(progress, 0, 1);

    public static int SeekPercent(double progress) => (int)JsRound(Clamp(progress, 0, 1) * 100);

    [GeneratedRegex(@"^(\d{1,2}):(\d{2})(?::(\d{2}))?\z")]
    private static partial Regex TimeOfDay();

    /// <summary>"14:35" or "14:35:07" as seconds after local midnight, or null.</summary>
    public static double? ParseTimeOfDay(string v)
    {
        var m = TimeOfDay().Match(v.Trim());
        if (!m.Success) return null;
        var hh = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var mm = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        var ss = m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
        if (hh > 23 || mm > 59 || ss > 59) return null;
        return hh * 3600 + mm * 60 + ss;
    }

    /// <summary>The simulation time at which the local clock reads <paramref name="secondsOfDay"/>, closest to <paramref name="nearS"/>.</summary>
    public static double? ClockToSimTime(double secondsOfDay, double startMs, string tz, double durationS, double nearS = 0)
    {
        var day0 = DateOnly.ParseExact(Format.ZonedDate(startMs, tz), "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var hh = (int)Math.Floor(secondsOfDay / 3600);
        var mm = (int)Math.Floor(secondsOfDay % 3600 / 60);
        var ss = secondsOfDay % 60;
        double? best = null;
        for (var day = 0; day <= Math.Ceiling(durationS / 86400) + 1; day++)
        {
            var date = day0.AddDays(day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var t = (Format.ZonedTime(date, hh, mm, tz) + ss * 1000 - startMs) / 1000;
            if (t < -0.5 || t > durationS + 0.5) continue;
            if (best is null || Math.Abs(t - nearS) < Math.Abs(best.Value - nearS)) best = Clamp(t, 0, durationS);
        }

        return best;
    }

    public static double? NearestCardTime(IEnumerable<Insight> cards, double from, int dir)
    {
        double? best = null;
        foreach (var c in cards)
        {
            if (c.Severity == InsightSeverity.Info) continue;
            if (dir < 0 ? c.Time < from - 1 : c.Time > from + 1)
            {
                if (best is null || (dir < 0 ? c.Time > best : c.Time < best)) best = c.Time;
            }
        }

        return best;
    }

    public static bool ClockShowsSeconds(double displayStepS, double speed) => displayStepS < 60 || speed <= 30;
}
