// src/scenario/windDirection.ts: the user's wind direction changes. Here because the simulation uses it.
namespace Fs.Solver.Scenario;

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

    public static double WindDirectionTime(double seconds, double durationS) => throw new NotImplementedException();
    public static double TurnFraction(double elapsedS) => throw new NotImplementedException();
    public static double TurnDirection(double from, double to, double f) => throw new NotImplementedException();
    public static WindChangePhase WindChangePhase(WindDirectionEdit edit, double nowS) => throw new NotImplementedException();
    public static double WindRerunFrom(WindDirectionEdit e) => throw new NotImplementedException();
    public static WindDirectionEdit[] WindDirectionEdits(IEnumerable<ScenarioEdit> list) => throw new NotImplementedException();
    public static double? WindOverrideFrom(IReadOnlyList<WindDirectionEdit> edits) => throw new NotImplementedException();
    public static IReadOnlyList<T> ForecastSwingsKept<T>(IReadOnlyList<T> changes, Func<T, double> time, double startMs, IReadOnlyList<WindDirectionEdit> edits) => throw new NotImplementedException();
    public static (T? Next, bool Replaced) ForecastSwingNotice<T>(IReadOnlyList<T> changes, Func<T, double> time, double startMs, IReadOnlyList<WindDirectionEdit> edits, double nowMs) where T : class
        => throw new NotImplementedException();
    public static WindSwing[] PlanSwings(WeatherSeries series, double startMs, IReadOnlyList<WindDirectionEdit> edits) => throw new NotImplementedException();
    public static SimWindChange[] UserWindChanges(WeatherSeries series, double startMs, IReadOnlyList<WindDirectionEdit> edits, Func<double, double> speedAt) => throw new NotImplementedException();
    public static double? WindDirectionAt(WeatherSeries series, double startMs, IReadOnlyList<WindDirectionEdit> edits, double tMs) => throw new NotImplementedException();
    public static WeatherSeries ApplyWindDirection(WeatherSeries series, double startMs, IReadOnlyList<WindDirectionEdit> edits) => throw new NotImplementedException();
}
