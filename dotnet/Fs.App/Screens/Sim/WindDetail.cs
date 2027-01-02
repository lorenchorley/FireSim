// The Wind detail chip and sheet: which step of wind detail the map shows and what holds it back, and the words.
// From src/ui/screens/sim/windDetailState.ts and windDetailWords.ts. The level is read from the layer's own statistics.
namespace Fs.App.Screens.Sim;

public enum DetailKind { None, Arrows, Curves, Detailed, Overview, Volume }

public enum DetailLimit { Budget, Zoom, Cells, Estimated, Still, Paused }

public sealed record WindDetailInput
{
    public bool GlyphsOn { get; init; }
    /// <summary>The Wind streaks: "off", "surface" or "volume".</summary>
    public string Streaks { get; init; } = "off";
    public string ViewMode { get; init; } = "orbit";
    public GlyphStats? Stats { get; init; }
    public AirKind Air { get; init; }
    public string Height { get; init; } = "fire";
}

/// <summary>Level: the pips filled, 0 to 4. Key changes only when something the chip or the sheet shows changes.</summary>
public sealed record WindDetailState(bool Visible, int Level, DetailKind Kind, IReadOnlyList<DetailLimit> Limits, string Key)
{
    public static readonly WindDetailState Hidden = new(false, 0, DetailKind.None, [], "hidden");
}

public sealed record WindDetailSheetWords(string Title, IReadOnlyList<string> Lines);

public static class WindDetail
{
    private sealed record Picture(int Level, DetailKind Kind);

    private static Picture? GlyphPicture(GlyphStats stats)
    {
        if (!stats.Active || stats.Level < 1) return null;
        return stats.Level <= 2 ? new(stats.Level, DetailKind.Arrows) : new(3, DetailKind.Curves);
    }

    public static WindDetailState State(WindDetailInput i)
    {
        var (stats, streaks) = (i.Stats, i.Streaks);
        if (stats is null || !(i.GlyphsOn || streaks != "off")) return WindDetailState.Hidden; // the 2-D map, or nothing wind is on
        if (i.ViewMode == "ground" && streaks == "off") return WindDetailState.Hidden; // eye level draws no arrows
        if (stats.Idle == "no-wind" && streaks == "off") return WindDetailState.Hidden; // waiting for the air

        // The detailed streaks of the closest zoom are fed by both switches (the streaks only while they are the surface ones).
        var detailed = stats.Detail != "off" && (i.GlyphsOn || streaks == "surface");
        Picture? pic;
        if (detailed) pic = new(4, DetailKind.Detailed);
        else
        {
            var glyph = i.GlyphsOn ? GlyphPicture(stats) : null;
            var moving = streaks == "surface" ? new Picture(1, DetailKind.Overview) : streaks == "volume" ? new(1, DetailKind.Volume) : null;
            pic = glyph is not null && (moving is null || glyph.Level >= moving.Level) ? glyph : moving;
        }

        var level = pic?.Level ?? 0;
        var kind = pic?.Kind ?? DetailKind.None;
        var onGlyphs = kind is DetailKind.Arrows or DetailKind.Curves or DetailKind.Detailed;

        var limits = new List<DetailLimit>();
        if (stats.Idle == "budget") limits.Add(DetailLimit.Budget);
        if (level < 4 && stats.Level < 4 && kind is DetailKind.Arrows or DetailKind.Curves or DetailKind.Overview) limits.Add(DetailLimit.Zoom);
        if (onGlyphs && (kind == DetailKind.Detailed || (GlyphWords.DataCellPx(stats, i.Height == "felt") ?? 0) > GlyphWords.SmoothFitPx)) limits.Add(DetailLimit.Cells);
        if (i.Air == AirKind.Diagnosed) limits.Add(DetailLimit.Estimated);
        if (stats.Detail == "still" || (stats.Reduced && streaks != "off")) limits.Add(DetailLimit.Still);
        if (stats.Detail == "paused") limits.Add(DetailLimit.Paused);

        var key = $"true|{level}|{kind}|{string.Join(',', limits)}|{i.Height}".ToLowerInvariant();
        return new(true, level, kind, limits, key);
    }

    public static string ChipLabel(int level) =>
        level >= 1 ? $"Wind detail: level {level} of 4. Open the explanation." : "Wind detail: not drawn yet. Open the explanation.";

    public const string SheetTitle = "Wind detail";
    public const string NothingLine = "Nothing is drawn at this zoom.";
    public const string ZoomLine = "Zoom in for more detail.";
    public const string MostDetailedLine = "This is the most detailed level.";
    public const string OverviewLine = "These streaks do not get more detailed as you zoom in, until the closest level.";
    public const string EddiesLine =
        "Where the ground rises or trees stand, the streaks bend around them, and small eddies are added behind them. These bends and eddies are added for looks, from the shape of the ground and the trees. The streaks also move faster than the real wind so that you can see them.";
    public const string EstimatedLine = "The fast tier's wind is estimated from the forecast and the shape of the ground. It is not simulated.";
    public static string StillLine => $"Your {ThisDevice.Noun} is set to reduce motion, so the streaks stand still.";
    public static string PausedLine => $"The streaks paused to save battery. {ThisDevice.Say("Touch the screen", "Move the mouse")} to move them again.";

    private static string KindName(DetailKind k) => k switch
    {
        DetailKind.Arrows => "straight arrows",
        DetailKind.Curves => "curved flow lines",
        DetailKind.Detailed => "detailed streaks",
        DetailKind.Overview => "moving streaks over the whole area",
        DetailKind.Volume => "moving streaks through the air",
        _ => "",
    };

    public static string LevelLine(int level, DetailKind kind)
    {
        if (kind == DetailKind.None) return NothingLine;
        var name = kind == DetailKind.Arrows && level >= 2 ? $"{KindName(DetailKind.Arrows)}, closer together" : KindName(kind);
        return $"Level {level} of 4: {name}.";
    }

    private static string CellWords(double? cellM) =>
        cellM is { } c && double.IsFinite(c) && c > 0 ? FormattableString.Invariant($"cells about {Units.JsRound(c)} m wide") : "large cells";

    private static string FeltWords(double? cellM) => $"The wind the fire feels, in {CellWords(cellM ?? 60)}.";

    public static WindDetailSheetWords Words(WindDetailState s, string heightLabel, string height, double? cellM, double? feltCellM = null)
    {
        var lines = new List<string> { LevelLine(s.Level, s.Kind) };
        var marks = s.Kind is DetailKind.Arrows or DetailKind.Curves or DetailKind.Detailed;
        if (marks) lines.Add(height == "fire" ? "Wind about 10 m above open ground." : height == "felt" ? FeltWords(feltCellM) : $"Wind at about {heightLabel} above the ground.");
        if (s.Kind == DetailKind.Overview && s.Limits.Contains(DetailLimit.Zoom)) lines.Add(OverviewLine);
        if (s.Limits.Contains(DetailLimit.Zoom)) lines.Add(ZoomLine);
        else if (s.Kind == DetailKind.Detailed) lines.Add(MostDetailedLine);
        else if (s.Kind == DetailKind.None && !s.Limits.Contains(DetailLimit.Budget)) lines.Add(GlyphWords.LevelLine[0]);
        var felt = height == "felt";
        if (s.Kind == DetailKind.Detailed)
        {
            lines.Add(felt
                ? $"Direction and speed come from the air model, with the fire model's slope flow and the fire's own effect on the wind added, in {CellWords(feltCellM ?? 60)}."
                : $"Direction and speed come from the air model, which works on {CellWords(cellM)}.");
            lines.Add(EddiesLine);
        }
        else if (s.Limits.Contains(DetailLimit.Cells))
        {
            lines.Add(felt
                ? $"The wind the fire model uses is in {CellWords(feltCellM ?? 60)}. Between its points the wind is a smooth fit."
                : $"The air model works on {CellWords(cellM)}. Between its points the wind is a smooth fit.");
        }

        if (s.Limits.Contains(DetailLimit.Budget)) lines.Add(GlyphWords.BudgetLine);
        if (s.Limits.Contains(DetailLimit.Estimated)) lines.Add(EstimatedLine);
        if (s.Limits.Contains(DetailLimit.Still)) lines.Add(StillLine);
        if (s.Limits.Contains(DetailLimit.Paused)) lines.Add(PausedLine);
        return new(SheetTitle, lines);
    }
}
