// The words and sums of the Wind direction panel: the "When" choices, the status lines, the list of changes, the
// announcements and the dial size. From src/ui/screens/sim/windPanelModel.ts (with parseTimeOfDay and clockToSimTime of
// timelineModel.ts).
using System.Globalization;

namespace Fs.App.Screens.Sim;

/// <summary>The scenario the panel works in: start (unix ms), time zone, length (s) and the middle of the map (local metres).</summary>
public sealed record WindEnv(double StartMs, string Tz, double DurationS, (double X, double Y)? Centre = null);

public enum WhenChoice { Now, In10, In30, In60, At }

/// <summary>Clock: what the time field holds, used when the choice is "At a time".</summary>
public sealed record WhenState(WhenChoice Choice, string Clock);

public enum WhenProblem { Late, Outside, BadClock, NotInScenario, Past }

public sealed record When(bool Ok, double Time = 0, WhenProblem Problem = default)
{
    public static When At(double time) => new(true, time);
    public static When Fail(WhenProblem problem) => new(false, 0, problem);
}

public sealed record WindView(When When, bool Holds, string Label, string Message, IReadOnlyList<string> Lines, string Plan, bool CanApply);

public sealed record WindListItem(string Id, string Text, string RemoveLabel);

public static class WindPanelModel
{
    private const double DayClockOverS = 20 * 3600;

    public static string Clock(WindEnv env, double t)
    {
        var ms = env.StartMs + t * 1000;
        return env.DurationS > DayClockOverS ? Format.FormatDayClock(ms, env.Tz) : Format.FormatClock(ms, env.Tz);
    }

    public static readonly IReadOnlyList<(WhenChoice Value, string Label)> WhenOptions =
    [
        (WhenChoice.Now, "Now"), (WhenChoice.In10, "In 10 min"), (WhenChoice.In30, "In 30 min"), (WhenChoice.In60, "In 1 h"), (WhenChoice.At, "At a time"),
    ];

    private static double PresetS(WhenChoice c) => c switch { WhenChoice.In10 => 600, WhenChoice.In30 => 1800, WhenChoice.In60 => 3600, _ => 0 };

    private static double NowTime(double viewTime, WindEnv env) => WindChanges.DirectionTime(viewTime, env.DurationS);

    /// <summary>"14:35" to seconds of the day, or null.</summary>
    public static int? ParseTimeOfDay(string? value)
    {
        var m = System.Text.RegularExpressions.Regex.Match((value ?? "").Trim(), @"^([0-9]{1,2}):([0-9]{2})(?::([0-9]{2}))?$");
        if (!m.Success) return null;
        var h = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var min = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        var s = m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
        return h > 23 || min > 59 || s > 59 ? null : h * 3600 + min * 60 + s;
    }

    private static List<double> ClockTimes(int secondsOfDay, double startMs, string tz, double durationS)
    {
        var date = DateOnly.ParseExact(Format.ZonedDate(startMs, tz), "yyyy'-'MM'-'dd", CultureInfo.InvariantCulture);
        var hh = secondsOfDay / 3600;
        var mm = secondsOfDay % 3600 / 60;
        var ss = secondsOfDay % 60;
        var times = new List<double>();
        for (var day = 0; day <= Math.Ceiling(durationS / 86400) + 1; day++)
        {
            var on = date.AddDays(day).ToString("yyyy'-'MM'-'dd", CultureInfo.InvariantCulture);
            times.Add((Format.ZonedTime(on, hh, mm, tz) + ss * 1000 - startMs) / 1000);
        }

        return times;
    }

    /// <summary>The first simulation time at or after fromS at which the wall clock reads secondsOfDay; null when none.</summary>
    public static double? NextClockTime(int secondsOfDay, double startMs, string tz, double durationS, double fromS)
    {
        var inRange = ClockTimes(secondsOfDay, startMs, tz, durationS).Where(t => t >= fromS - 1e-6 && t <= durationS + 1e-6).ToList();
        return inRange.Count > 0 ? inRange.Min() : null;
    }

    /// <summary>Does the clock time come at all in the scenario? (clockToSimTime, with its half second of tolerance)</summary>
    private static bool ComesInScenario(int secondsOfDay, double startMs, string tz, double durationS) =>
        ClockTimes(secondsOfDay, startMs, tz, durationS).Any(t => t >= -0.5 && t <= durationS + 0.5);

    public static When ResolveWhen(WhenState state, double viewTime, WindEnv env)
    {
        var d = env.DurationS;
        var last = WindChanges.DirectionTime(d, d);
        var now = NowTime(viewTime, env);
        if (now < viewTime - 1e-6) return When.Fail(WhenProblem.Late);
        if (state.Choice != WhenChoice.At)
        {
            var offset = PresetS(state.Choice);
            if (viewTime + offset > d - 60 + 1e-6) return When.Fail(WhenProblem.Outside);
            return When.At(WindChanges.DirectionTime(viewTime + offset, d));
        }

        if (ParseTimeOfDay(state.Clock) is not { } sod) return When.Fail(WhenProblem.BadClock);
        if (NextClockTime(sod, env.StartMs, env.Tz, d, now) is not { } t)
            return When.Fail(ComesInScenario(sod, env.StartMs, env.Tz, d) ? WhenProblem.Past : WhenProblem.NotInScenario);
        return t > last + 1e-6 ? When.Fail(WhenProblem.Outside) : When.At(WindChanges.DirectionTime(t, d));
    }

    public static string DefaultClock(double viewTime, WindEnv env)
    {
        var t = WindChanges.DirectionTime(NowTime(viewTime, env) + 600, env.DurationS);
        return Format.FormatClock(env.StartMs + t * 1000, env.Tz);
    }

    public static string ProblemText(WhenProblem problem, WhenChoice choice, double viewTime, WindEnv env) => problem switch
    {
        WhenProblem.Late => "There is no time left in this scenario for a wind change.",
        WhenProblem.Outside => choice == WhenChoice.At
            ? $"The last time you can choose is {Clock(env, WindChanges.DirectionTime(env.DurationS, env.DurationS))}."
            : "The scenario ends before that time.",
        WhenProblem.BadClock => "Enter a time such as 14:35.",
        WhenProblem.NotInScenario => $"That time is not in this scenario ({Clock(env, 0)} to {Clock(env, env.DurationS)}).",
        _ => $"That time has passed. Choose a time after {Clock(env, NowTime(viewTime, env))}.",
    };

    public static readonly string WindHint = FormattableString.Invariant(
        $"Choose where the wind comes from. It turns over {WindChanges.WindTurnS / 60} minutes and then holds that direction, so the forecast's later wind changes no longer apply. Wind speed stays as forecast.");

    public const string DialLabel = "Wind comes from. Drag the arrow, or use the arrow keys.";
    public const string WhenLabel = "When";
    public const string TimeFieldLabel = "Local time";
    public const string TimeFieldSpoken = "Time the wind starts to turn";
    public const string ListTitle = "Your wind changes";
    public const string BackToForecastLabel = "Back to the forecast";
    public const string BackToForecastHint =
        "Back to the forecast takes away every wind change you made, as if you had never made them. The simulation is computed again from when you made the first one.";

    private const double DialStepDeg = 5;

    public static bool HoldsDirection(double dir, double inForce) => Math.Abs(Units.AngleDiffDeg(dir, inForce)) <= DialStepDeg / 2 + 1e-9;

    public static string ApplyLabel(double dir, bool holds = false) => holds ? $"Hold wind from {Units.CompassName(dir)}" : $"Turn wind to {Units.CompassName(dir)}";

    public static string ReviewingText(double viewTime, WindEnv env) => $"You are viewing {Clock(env, viewTime)}. Applying re-runs the simulation from then.";

    public static WindView View(WhenState when, double viewTime, WindEnv env, double dir, Func<double, double> directionAt)
    {
        var resolved = ResolveWhen(when, viewTime, env);
        string Before(double t) => $"Before the change: from {Format.FormatDirFrom(directionAt(t))}.";
        var holds = HoldsDirection(dir, directionAt(resolved.Ok ? resolved.Time : NowTime(viewTime, env)));
        var label = ApplyLabel(dir, holds);
        if (resolved.Ok)
        {
            var start = Clock(env, resolved.Time);
            var by = Clock(env, resolved.Time + WindChanges.WindTurnS);
            return new(resolved, holds, label, "",
            [
                Before(resolved.Time),
                holds ? $"Holds {Format.FormatDirFrom(dir)} from {start}. The forecast's later wind changes no longer apply."
                      : $"Starts turning at {start} and reaches {Format.FormatDirFrom(dir)} by {by}.",
            ], holds ? $"Holds {Format.FormatDirFrom(dir)} from {start}." : $"Starts turning at {start}, done by {by}.", true);
        }

        var text = ProblemText(resolved.Problem, when.Choice, viewTime, env);
        if (resolved.Problem == WhenProblem.Late) return new(resolved, holds, label, "", [text], "", false);
        return new(resolved, holds, label, text, [Before(NowTime(viewTime, env))], "", false);
    }

    /// <summary>One line per change, in time order: where it is now is part of the words.</summary>
    public static List<WindListItem> WindList(IEnumerable<WindDirectionEdit> edits, double viewTime, WindEnv env) => [.. edits.Select(e =>
    {
        var from = $"Wind from {Units.CompassName(e.Dir)}";
        var text = WindChanges.Phase(e, viewTime) switch
        {
            WindChangePhase.Scheduled => $"{from} · starts {Clock(env, e.Time)} ({Format.FormatRelative(e.Time - viewTime)})",
            WindChangePhase.Turning => $"{from} · turning, done by {Clock(env, e.Time + WindChanges.WindTurnS)}",
            _ => $"{from} · done at {Clock(env, e.Time + WindChanges.WindTurnS)}",
        };
        return new WindListItem(e.Id, text, $"Remove the wind change to {Units.CompassName(e.Dir)} at {Clock(env, e.Time)}");
    })];

    public const string ReadingsTitle = "Wind readings";
    public const string ReadingsNote = "A reading keeps its own direction when you turn the wind.";
    private const double NearMiddleM = 250;

    public static string ReadingPlace(double x, double y, (double X, double Y)? centre)
    {
        if (centre is not { } c) return "on the map";
        var dx = x - c.X;
        var dy = y - c.Y;
        var d = Math.Sqrt(dx * dx + dy * dy);
        if (!(d > NearMiddleM)) return "near the middle";
        return $"{Format.FormatDistance(d)} {Units.CompassName(Units.WrapDeg(Math.Atan2(dx, dy) * 180 / Math.PI))} of the middle";
    }

    public static List<WindListItem> Readings(IEnumerable<WindEdit> edits, double viewTime, WindEnv env) => [.. edits.Select(e =>
    {
        var where = ReadingPlace(e.X, e.Y, env.Centre);
        var starts = e.Time > viewTime + 1 ? $", starts {Clock(env, e.Time)}" : "";
        var source = e.Id.StartsWith("belt-kit", StringComparison.Ordinal) ? " (from the belt kit)" : "";
        return new WindListItem(e.Id,
            $"Wind reading {where}: from {Units.CompassName(e.Dir)}, within {Format.FormatDistance(e.Radius)}{starts}{source}",
            $"Remove the wind reading {where}, from {Units.CompassName(e.Dir)}");
    })];

    public static List<WindEdit> ReadingEdits(IEnumerable<ScenarioEdit> edits) => [.. edits.OfType<WindEdit>()];

    public static string ApplyAnnouncement(double dir, double time, WindEnv env, bool holds = false) => holds
        ? $"Wind direction change set. The wind is held from {Units.CompassName(dir)}, starting at {Clock(env, time)}."
        : $"Wind direction change set. The wind turns to come from {Units.CompassName(dir)}, starting at {Clock(env, time)} and done by {Clock(env, time + WindChanges.WindTurnS)}.";

    public static string RemoveAnnouncement(WindDirectionEdit edit, double headTime, WindEnv env)
    {
        var from = WindChanges.RerunFrom(edit);
        return $"Wind change removed.{(headTime > from ? $" The simulation re-runs from {Clock(env, from)} without it." : "")}";
    }

    public static string BackToForecastAnnouncement(int removed, double from, double headTime, WindEnv env)
    {
        var rerun = headTime > from ? $" The simulation re-runs from {Clock(env, from)} without {(removed == 1 ? "it" : "them")}." : "";
        return $"Back to the forecast. {removed} wind {(removed == 1 ? "change" : "changes")} removed.{rerun}";
    }

    public const string RemoveReadingAnnouncement = "Wind reading removed.";

    public static double DialStart(double dirNow) => Units.WrapDeg(Units.JsRound(dirNow / 5) * 5);

    public static int DialSize(double innerHeight) => innerHeight >= 800 ? 184 : innerHeight >= 700 ? 148 : innerHeight >= 560 ? 140 : 120;
}
