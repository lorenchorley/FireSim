// The words of the wind arrows and flow lines. From src/ui/screens/sim/glyphWords.ts: the height, the model grid and the
// age of the air are always stated; a diagnosed wind says what it leaves out.
namespace Fs.App.Screens.Sim;

/// <summary>What the wind glyph layer says about itself (the fields of WindGlyphStats the words read).</summary>
public sealed record GlyphStats
{
    public bool Active { get; init; }
    /// <summary>"off", "eye-level", "no-wind", "budget" or null.</summary>
    public string? Idle { get; init; }
    public int Level { get; init; }
    public double CellPx { get; init; }
    public double CellM { get; init; }
    public double? DataCellM { get; init; }
    /// <summary>"off", "moving", "still", "paused" or null.</summary>
    public string? Detail { get; init; }
    public bool Reduced { get; init; }
}

public sealed record FeltAir(double CellM, double Time);

/// <summary>What the caption needs to know about the air that is drawn.</summary>
public sealed record GlyphAir(double? CellM, double? AirTime, double ShownTime, bool Diagnosed, FeltAir? Felt = null);

public sealed record GlyphViewInput
{
    /// <summary>"felt", "fire" or metres as digits.</summary>
    public required string Height { get; init; }
    public bool On { get; init; }
    public bool Has3dView { get; init; }
    public bool Available { get; init; } = true;
    public string? UnavailableReason { get; init; }
    public GlyphStats? Stats { get; init; }
    public GlyphAir? Air { get; init; }
    public bool MapOn { get; init; }
    public string MapReason { get; init; } = "";
    public required string Tz { get; init; }
    public required Func<double, double> AbsTime { get; init; }
}

/// <summary>Why the switch cannot be used (or null), the caption lines and the line about the zoom.</summary>
public sealed record GlyphView(string? Reason, IReadOnlyList<string> Caption, string Level);

public static class GlyphWords
{
    public const double SmoothFitPx = 60;
    public const string Needs3d = "Needs the 3-D view";
    public const string WindHeightLabel = "Wind height";
    public const string SwitchLabel = "Wind arrows and flow lines";
    public const string Intro = "Draws the wind on the map: arrows from far away, flow lines when you zoom in.";

    public static string IntroFor(bool on, string? reason) => on || !string.IsNullOrEmpty(reason) ? "" : Intro;

    public static string HeightLabel(string h)
    {
        if (h == "felt") return "What the fire feels";
        if (h == "fire") return "10 m";
        var m = int.Parse(h, System.Globalization.CultureInfo.InvariantCulture);
        return m >= 1000 ? FormattableString.Invariant($"{m / 1000.0} km") : FormattableString.Invariant($"{m} m");
    }

    public static readonly IReadOnlyList<(string Value, string Label)> HeightChips = [.. WindHeights.All.Select(h => (h, HeightLabel(h)))];

    public static string? HeightOf(string value) => WindHeights.All.Contains(value) ? value : null;

    public static string LegendHeightWords(string h) => h == "fire" ? "near the ground" : h == "felt" ? "the fire feels" : $"at {HeightLabel(h)}";

    public static string WindFromText(double? airTime, double shownTime, string tz, Func<double, double> absTime)
    {
        if (airTime is not { } t || !double.IsFinite(t)) return "air time not recorded";
        var text = $"air from {Format.FormatClock(absTime(t), tz)}";
        var age = Math.Max(0, shownTime - t);
        return age > AirFacts.AirStaleS ? $"{text} ({Math.Max(1, Units.JsRound(age / 60)).ToString(System.Globalization.CultureInfo.InvariantCulture)} min before the time shown)" : text;
    }

    public const string DiagnosedLine = "Diagnosed wind: terrain effects only, no plume.";
    public const string GroundLine = "On a calm night the fire can feel much less wind than this in places, and much more in others.";
    public const string GroundLineChoose = GroundLine + " Choose What the fire feels to see it.";
    public const string SmoothFitLine = "At this zoom the curves are a smooth fit through the model, not new detail.";
    public static string FeltLine(double cellM) =>
        $"The wind the fire model uses in each {Format.FormatNumber(Units.JsRound(cellM))} m cell: slope flow, lee eddies and the fire's own effect on the wind are included. It is not a measurement.";
    public const string FeltFastLine = "On the fast model it is refitted once a minute.";
    public const string FeltNightLine = "On a calm night much of it is air draining downhill.";
    public const string FeltMissingLine = "The wind the fire feels is not in this picture, so the 10 m wind is shown.";
    public const string MapColouredLine = "The ground is coloured by wind speed at this height; the legend shows the colours.";

    public static string CaptionHeadline(string height, GlyphAir air, string tz, Func<double, double> absTime)
    {
        if (height == "felt" && air.Felt is { } felt)
            return $"{string.Join(" · ", "Wind the fire feels", $"{Format.FormatNumber(Units.JsRound(felt.CellM))} m cells", WindFromText(felt.Time, air.ShownTime, tz, absTime))}.";
        var ground = air.Diagnosed ? "Wind about 10 m above open ground, as the model fits it to the terrain" : "Wind about 10 m above open ground";
        var what = height is "fire" or "felt" ? ground : $"Wind at {HeightLabel(height)} above the ground";
        var grid = air.CellM is { } c && double.IsFinite(c) && c > 0 ? $"model grid {Format.FormatNumber(Units.JsRound(c))} m" : null;
        return $"{string.Join(" · ", new[] { what, grid, WindFromText(air.AirTime, air.ShownTime, tz, absTime) }.Where(x => x is not null))}.";
    }

    public static List<string> Caption(string height, GlyphAir air, double? cellPx, string tz, Func<double, double> absTime)
    {
        var lines = new List<string> { CaptionHeadline(height, air, tz, absTime) };
        var felt = height == "felt" && air.Felt is not null;
        if (air.Diagnosed) lines.Add(DiagnosedLine);
        if (felt)
        {
            lines.Add(FeltLine(air.Felt!.CellM));
            if (air.Diagnosed) lines.Add(FeltFastLine);
            lines.Add(FeltNightLine);
        }
        else if (height == "felt") lines.AddRange([FeltMissingLine, GroundLine]);
        else if (height == "fire") lines.Add(air.Felt is not null ? GroundLineChoose : GroundLine);
        if (cellPx is { } px && double.IsFinite(px) && px > SmoothFitPx) lines.Add(SmoothFitLine);
        return lines;
    }

    public static readonly IReadOnlyList<string> LevelLine =
    [
        "Zoom in to see the wind arrows.",
        "Showing straight arrows. Zoom in for more.",
        "Showing straight arrows, closer together. Zoom in for flow lines.",
        "Showing curved flow lines.",
        "Showing moving streaks with small eddies. This is the most detailed level.",
    ];

    public const string LongLinesLine = "Showing long flow lines.";
    public const string StillStreaksLine = "Showing streaks with small eddies, standing still. This is the most detailed level.";
    public const string PausedStreaksLine = "Showing streaks with small eddies, paused to save battery. This is the most detailed level.";
    public const string EyeLevelLine = "Not drawn at eye level. Go back to the map view.";
    public const string NoWindLine = "Waiting for the wind picture.";
    public static string BudgetLine => $"Not drawn here: this view already uses all the {ThisDevice.Noun} can draw. Zoom out or switch a layer off.";

    public static string GlyphLevelLine(GlyphStats? stats)
    {
        if (stats is null) return "";
        switch (stats.Idle)
        {
            case "eye-level": return EyeLevelLine;
            case "no-wind": return NoWindLine;
            case "budget": return BudgetLine;
            case "off": return "";
        }

        if (stats is { Level: 4, Detail: "still" }) return StillStreaksLine;
        if (stats is { Level: 4, Detail: "paused" }) return PausedStreaksLine;
        if (stats is { Level: 4, Detail: "off" }) return LongLinesLine;
        return stats.Level >= 0 && stats.Level < LevelLine.Count ? LevelLine[stats.Level] : "";
    }

    public static GlyphView View(GlyphViewInput i)
    {
        var reason = !i.Has3dView ? Needs3d : i.Available ? null : i.UnavailableReason ?? "Not available here";
        if (!i.On || !i.Has3dView) return new(reason, [], "");
        var caption = i.Air is { } air && reason is null
            ? Caption(i.Height, air, DataCellPx(i.Stats, i.Height == "felt" && air.Felt is not null), i.Tz, i.AbsTime)
            : [];
        if (caption.Count > 0 && i.MapOn) caption.Add(MapColouredLine);
        if (caption.Count > 0 && i.MapReason.Length > 0) caption.Add(i.MapReason);
        return new(reason, caption, GlyphLevelLine(i.Stats));
    }

    /// <summary>The screen pixels one cell of the data covers: the model's cell, or for What the fire feels its finer cell.</summary>
    public static double? DataCellPx(GlyphStats? s, bool felt)
    {
        if (s is null) return null;
        if (felt && s.DataCellM is { } d && d != 0 && s.CellM > 0) return s.CellPx * d / s.CellM;
        return s.CellPx;
    }
}
