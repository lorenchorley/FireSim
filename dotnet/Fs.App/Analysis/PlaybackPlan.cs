// Which stored pictures of a run are used at which playback speed. New in .NET. The clock itself is Fs.Map/bridge/air/runPlayer.ts.
namespace Fs.App.Analysis;

public static class PlaybackPlan
{
    /// <summary>
    /// The least time between two stored pictures on the screen (s). A picture costs reading, sending and drawing; at high speed
    /// some are left out, and the map goes smoothly from one used picture to the next.
    /// </summary>
    public const double LeastGapS = 0.25;

    /// <summary>The last picture at or before a time (the first one when the time is before the run). The times rise.</summary>
    public static int At(IReadOnlyList<double> times, double time)
    {
        if (times.Count == 0) throw new ArgumentException("The run holds no picture.", nameof(times));
        var i = 0;
        while (i + 1 < times.Count && times[i + 1] <= time) i++;
        return i;
    }

    /// <summary>The picture to use after the one of time <paramref name="after"/>, or null at the end. The last picture is always used.</summary>
    public static int? Next(IReadOnlyList<double> times, double after, double speed)
    {
        var i = 0;
        while (i < times.Count && times[i] <= after) i++;
        if (i == times.Count) return null;
        while (i + 1 < times.Count && (times[i] - after) / speed < LeastGapS) i++;
        return i;
    }
}
