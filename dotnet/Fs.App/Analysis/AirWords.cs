// The sentences and numbers of the air views, the comparison and the playback. New in .NET.
namespace Fs.App.Analysis;

public static class AirWords
{
    /// <summary>Why no particles can be shown, or null.</summary>
    public static string? NoParticles(bool map3d, string airKind, bool wind) => (map3d, wind) switch
    {
        (false, _) => "Moving air needs the 3-D map.",
        (true, true) => null,
        _ when airKind == "surface" => "This run has calculated the wind at the ground only. Moving air needs a run with the air above the ground.",
        _ => "This run has calculated no air above the ground, so there is nothing to show.",
    };

    public static string NoSection(SimSnapshot? snapshot) => snapshot switch
    {
        null => "No picture yet.",
        { Atmosphere: var air } when AirSampler.Of(air) is null => "This run has calculated no air above the ground, so there is no section.",
        _ => "No part of the fire is spreading now, so there is no front to follow.",
    };

    public static string Speed(double ms) => $"{Format.FormatNumber(Math.Abs(ms), 1)} m/s";

    /// <summary>One line per fact of the section: what, how much, where.</summary>
    public static IReadOnlyList<(string What, string Value)> Section(FrontSection s) =>
    [
        ("Strongest rising air", s.Rising.SpeedMs > 0.05 ? $"{Speed(s.Rising.SpeedMs)}, {Where(s.Rising)}" : "None"),
        ("Strongest sinking air", s.Sinking.SpeedMs < -0.05 ? $"{Speed(s.Sinking.SpeedMs)}, {Where(s.Sinking)}" : "None"),
        ("Air at the ground ahead", Drawn(s.DrawnInAhead)),
        ("Air at the ground behind", Drawn(s.DrawnInBehind)),
    ];

    /// <summary>Below 0.1 m/s nothing is said about a direction.</summary>
    private static string Drawn(double v) => !double.IsFinite(v) ? "Outside the calculated air" : v switch
    {
        >= 0.1 => $"Drawn towards the fire, by {Speed(v)} compared with the main wind",
        <= -0.1 => $"Away from the fire, by {Speed(v)} compared with the main wind",
        _ => "No clear change",
    };

    private static string Where(AirExtreme e)
    {
        var side = e.DistanceM switch { > 0 => $"{Format.FormatNumber(e.DistanceM)} m ahead of the front", < 0 => $"{Format.FormatNumber(-e.DistanceM)} m behind the front", _ => "above the front" };
        return $"{side}, {Format.FormatNumber(e.HeightM)} m up";
    }

    /// <summary>A round scale for a map of differences (seconds): the smallest step that holds nine tenths of the values.</summary>
    public static double ArrivalScale(RunDifference d) =>
        RoundUp(Finite(d.ArrivalS), [60, 120, 300, 600, 900, 1800, 3600, 7200, 14400, 28800]);

    public static double WindScale(WindDifference w) => RoundUp(Finite(w.SpeedMs), [0.5, 1, 2, 5, 10, 20]);

    private static List<double> Finite(float[] values) => [.. values.Where(float.IsFinite).Select(v => (double)Math.Abs(v)).Order()];

    private static double RoundUp(List<double> sorted, double[] steps)
    {
        var most = sorted.Count == 0 ? 0 : sorted[(int)(0.9 * (sorted.Count - 1))];
        return steps.FirstOrDefault(s => s >= most, steps[^1]);
    }

    /// <summary>"4 min later", "30 s earlier", "no difference".</summary>
    public static string Later(double seconds) => Math.Abs(seconds) < 0.5 ? "No difference" : $"{Span(seconds)} {(seconds > 0 ? "later" : "earlier")}";

    public static string Span(double seconds) => Math.Abs(seconds) < 60 ? $"{Format.FormatNumber(Math.Abs(seconds))} s" : Format.FormatDuration(Math.Abs(seconds));

    /// <summary>The short table: a head (null for no head) and rows of name, run A, run B, difference (run B minus run A).</summary>
    public static IReadOnlyList<(string What, string A, string B, string Change)> Table(RunDifference d)
    {
        var rows = new List<(string, string, string, string)>
        {
            ("Burnt ground", Format.FormatArea(d.AreaAHa), Format.FormatArea(d.AreaBHa), Change(d.AreaAHa, d.AreaBHa)),
            ("Burnt in this run only", Format.FormatArea(d.OnlyAHa), Format.FormatArea(d.OnlyBHa), ""),
        };
        if (d.Wind is { } w) rows.Add(("Mean wind at 10 m", Format.FormatWind(w.MeanA), Format.FormatWind(w.MeanB), ""));
        return rows;
    }

    /// <summary>The sentences under the table.</summary>
    public static IReadOnlyList<string> Sentences(RunDifference d)
    {
        var lines = new List<string>();
        if (double.IsFinite(d.Shared)) lines.Add($"{Format.FormatPercent(d.Shared * 100)} of all burnt ground burnt in both runs.");
        lines.Add(d.Arrival is not { } a
            ? "No ground burnt in both runs, so there is no difference in time."
            : $"Where both burnt, the fire came {(Math.Abs(a.MedianS) < 0.5 ? "at the same time" : $"{Later(a.MedianS)}")} in run B (middle value). For eight tenths of this ground the difference is between {Later(a.LowS).ToLowerInvariant()} and {Later(a.HighS).ToLowerInvariant()}.");
        lines.Add(d.Wind is { } w
            ? $"The two winds differ by {Speed(w.MeanVector)} on average{(double.IsFinite(w.NearFireVector) ? $", and by {Speed(w.NearFireVector)} within 1 km of the fire" : "")}. This also counts a change of direction."
            : $"No difference in wind: {char.ToLowerInvariant(d.NoWindBecause![0])}{d.NoWindBecause[1..]}");
        return lines;
    }

    private static string Change(double a, double b) => a > 0 ? $"{(b >= a ? "+" : "−")}{Format.FormatPercent(Math.Abs(b - a) / a * 100)}" : "";
}
