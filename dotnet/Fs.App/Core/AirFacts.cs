// What an air view is and holds (src/core/airView.ts) and where a wind change stands (src/scenario/windDirection.ts).
// The solver's copies still throw: the screens use these until it is ported, then this file goes.
namespace Fs.App.Core;

/// <summary>Prognostic: the 3-D air. Diagnosed: the fast tier's fit of the forecast wind. Surface: the 10 m wind only. None: no view.</summary>
public enum AirKind { None, Surface, Diagnosed, Prognostic }

public static class AirFacts
{
    /// <summary>The air counts as noticeably older than the picture beyond this age (s).</summary>
    public const double AirStaleS = 90;

    public static AirKind Kind(AtmosphereView? view) => view switch
    {
        null => AirKind.None,
        { Kind: AtmosphereViewKind.Prognostic } => AirKind.Prognostic,
        { Kind: AtmosphereViewKind.Diagnosed } => AirKind.Diagnosed,
        _ => view.Nz > 0 ? AirKind.Prognostic : AirKind.Surface,
    };

    /// <summary>True when the view carries a 3-D wind for every column and level.</summary>
    public static bool HasAirWind(AtmosphereView? view)
    {
        if (view is null || view.Nz <= 0 || view.Grid is null) return false;
        var n = view.Grid.Nx * view.Grid.Ny * view.Nz;
        return n > 0 && view.U.Length >= n && view.V.Length >= n && view.W.Length >= n;
    }

    /// <summary>Simulation time (s) of the air a view holds, or null.</summary>
    public static double? Time(AtmosphereView? view) => view?.Time is { } t && double.IsFinite(t) ? t : null;
}

public enum WindChangePhase { Scheduled, Turning, Done }

public static class WindChanges
{
    /// <summary>A swing takes this long (s), from the change time.</summary>
    public const double WindTurnS = 900;

    /// <summary>A change time: rounded up to a whole minute, at most the last whole minute at or before the end minus 60 s.</summary>
    public static double DirectionTime(double seconds, double durationS)
    {
        if (!(seconds > 0)) return 0;
        var last = Math.Max(0, Math.Floor((durationS - 60) / 60) * 60);
        return Math.Min(Math.Ceiling(seconds / 60) * 60, last);
    }

    public static WindChangePhase Phase(WindDirectionEdit edit, double nowS) =>
        nowS < edit.Time ? WindChangePhase.Scheduled : nowS < edit.Time + WindTurnS ? WindChangePhase.Turning : WindChangePhase.Done;

    /// <summary>From when a change touches the run (s): when it was made or when it starts, whichever is first.</summary>
    public static double RerunFrom(WindDirectionEdit e) => Math.Min(e.MadeAt ?? e.Time, e.Time);

    /// <summary>The direction changes among the edits, in (time, list index) order.</summary>
    public static List<WindDirectionEdit> DirectionEdits(IEnumerable<ScenarioEdit> edits) => edits.OfType<WindDirectionEdit>().OrderBy(e => e.Time).ToList();
}
