// The placement model of the Air slices tool: the state machine, its words, what it writes into the cross-section and the
// marks of the map. From src/ui/screens/sim/sliceToolModel.ts.
using System.Globalization;

namespace Fs.App.Screens.Sim;

/// <summary>Where the phone is against the model area: what "Me to fire" needs.</summary>
public enum UserFix { None, Outside, Ok }

/// <summary>What one user action does: the new state, the section to write (null: no change) and a sentence for the screen reader.</summary>
public sealed record ToolStep(SliceToolState State, CrossSection? CrossSection = null, string? Say = null);

/// <summary>What the tool knows about the line in force.</summary>
public sealed record LineFacts
{
    public (SlicePoint A, SlicePoint B)? Line { get; init; }
    /// <summary>"preset", "endpoints", "centre" or null; "centre" is the original curtain's chord, not the tool's line.</summary>
    public string? Source { get; init; }
    public string? Preset { get; init; }
    public string? Issue { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = [];
    public double MinLengthM { get; init; }
}

/// <summary>Why "Place here" cannot use a point: "no-ground", "outside" or "too-short"; null when it can.</summary>
public sealed record PlaceVerdict(string? Why)
{
    public static readonly PlaceVerdict Fine = new((string?)null);
    public bool Ok => Why is null;
}

public sealed record PresetView(string Id, string Label, bool Disabled, string? Reason, bool Active);

public sealed record PlaceButton(string Label, bool Disabled);

public sealed record ControlsInput
{
    public required SliceToolState State { get; init; }
    public required LineFacts Facts { get; init; }
    public required IReadOnlyDictionary<string, SlicePresetStatus> Presets { get; init; }
    public UserFix Fix { get; init; } = UserFix.Ok;
    public PlaceVerdict? Verdict { get; init; }
    public bool Switching3d { get; init; }
    public SliceRecordingStatus? Recording { get; init; }
    public required CrossSection Section { get; init; }
}

public sealed record ControlsView
{
    public SliceEnd? Placing { get; init; }
    public SliceEnd? Next { get; init; }
    public required PlaceButton Place { get; init; }
    public bool SwapDisabled { get; init; }
    public required IReadOnlyList<PresetView> Presets { get; init; }
    public string Hint { get; init; } = "";
    public bool Keep { get; init; }
    public bool Clear { get; init; }
    public bool Off { get; init; }
}

public abstract record SliceMark
{
    public sealed record End(SliceEnd Which, SlicePoint At, bool Pending) : SliceMark;
    public sealed record Line(SlicePoint From, SlicePoint To) : SliceMark;
    public sealed record Probe(SlicePoint At) : SliceMark;
}

/// <summary>A mark in screen pixels of the scene host.</summary>
public abstract record SliceAnnMark
{
    public sealed record End(SliceEnd Which, double X, double Y, bool Pending) : SliceAnnMark;
    public sealed record Line(string D) : SliceAnnMark;
    public sealed record Probe(double X, double Y) : SliceAnnMark;
}

public static class SliceToolModel
{
    public const string AirToolLabel = "Air slices";
    public const string AirPanelTitle = "Air slice";
    public static string TabLabel(SliceTab t) => t == SliceTab.Side ? "Side view" : "Map view";
    public const string TabsLabel = "Air slice view";
    public static string TabSayOf(SliceTab t) => t == SliceTab.Side ? "Side view." : "Map view: wind arrows and flow lines.";
    public const string NeedsThe3dView = "The side view needs the 3-D view.";
    public const string LoadingLine = "Loading the side view";
    public const string LoadFailedLine = "The side view could not be loaded.";
    public const string LoadFailedAgainLine = "The side view could not be loaded. Close and reopen FireSim to load it.";
    public const string RetryLabel = "Try again";

    /// <summary>The first failure offers "Try again"; a failed retry says to reopen the app and offers no button.</summary>
    public static (string Line, bool Retry) LoadFailedView(int failures) => failures >= 2 ? (LoadFailedAgainLine, false) : (LoadFailedLine, true);

    public const string Switching3dLine = "Re-computing with the 3-D atmosphere from the last checkpoint. Press Play to continue.";

    public static string SetLabel(SliceEnd e) => e == SliceEnd.A ? "Set start (A)" : "Set end (B)";
    public static string PlaceLabel(SliceEnd e) => e == SliceEnd.A ? "Place A here" : "Place B here";
    public const string SwapLabel = "Swap";
    public const string CancelLabel = "Cancel";
    public const string PresetsLabel = "Presets";
    public const string KeepLabel = "Keep this line";
    public const string ClearRecordingLabel = "Clear recording";
    public const string KeepSay = "Line kept. Recording starts when the simulation next runs.";
    public const string ClearSay = "Recording cleared. Recording starts when the simulation next runs.";
    public const string OffLabel = "Turn off the slice";
    public const string OffNote = "This also clears the recording.";
    public const string OffSay = "Slice turned off.";
    public const string OffClearedSay = "Slice turned off. The recording was cleared.";
    public const string PlacingCancelledSay = "Placing cancelled.";
    private static string EndWord(SliceEnd e) => e == SliceEnd.A ? "the start (A)" : "the end (B)";

    public static readonly IReadOnlyList<string> PresetIds = ["along", "across", "slope", "me"];

    public static readonly IReadOnlyDictionary<string, string> PresetLabel = new Dictionary<string, string>
    {
        ["along"] = "Along the wind",
        ["across"] = "Across the wind",
        ["slope"] = "Up the slope",
        ["me"] = "Me to fire",
    };

    private static readonly IReadOnlyDictionary<string, string> PresetSay = new Dictionary<string, string>
    {
        ["along"] = "Slice along the wind, through the fire.",
        ["across"] = "Slice across the wind, through the fire.",
        ["slope"] = "Slice up the slope, through the fire.",
        ["me"] = "Slice from you to the fire.",
    };

    public static readonly IReadOnlyDictionary<string, string> NoteWords = new Dictionary<string, string>
    {
        ["clipped"] = "Shown to the edge of the model area",
        ["no-fire-centred-on-map"] = "No fire yet: centred on the map",
    };

    public const double SliceMinLengthM = 300;
    public const double SliceMinLengthCells = 2;

    /// <summary>The shortest line the words promise: the model's minimum rounded up to 50 m.</summary>
    public static double RoundUp50(double m) => Math.Max(50, Math.Ceiling(m / 50 - 1e-9) * 50);

    public static double MinLengthFor(GridSpec? grid) => Math.Max(SliceMinLengthM, SliceMinLengthCells * (grid?.CellSize ?? 0));

    public static UserFix UserFixOf(SlicePoint? user, GridSpec? grid)
    {
        if (user is not { } p) return UserFix.None;
        return grid is not null && !InModelArea(p, grid) ? UserFix.Outside : UserFix.Ok;
    }

    private static string N(double v) => v.ToString(CultureInfo.InvariantCulture);

    public static string IssueWords(string issue, double minLengthM, UserFix fix = UserFix.Ok) => issue switch
    {
        "too-short" => $"Make the line longer than {N(RoundUp50(minLengthM))} m",
        "outside-model" => "The line is outside the model area",
        "no-user" => fix == UserFix.Outside ? "You are outside the model area" : "This run has no position for you",
        "no-fire" => "There is no fire to go to yet",
        "flat-ground" => "The ground here is too flat to have an uphill direction",
        "calm" => "The wind is calm, so it has no direction yet",
        _ => "",
    };

    /// <summary>The words of IssueWords, except "too short": a preset comes out short because of where the phone or the fire is.</summary>
    public static string PresetIssueWords(string id, string issue, double minLengthM, UserFix fix = UserFix.Ok)
    {
        if (issue == "too-short") return id == "me" ? $"You are less than {N(RoundUp50(minLengthM))} m from the fire" : "Too near the edge of the model area for a line this long";
        return IssueWords(issue, minLengthM, fix);
    }

    public static bool InModelArea(SlicePoint p, GridSpec grid)
    {
        var x1 = grid.X0 + (grid.Nx - 1) * grid.CellSize;
        var y1 = grid.Y0 + (grid.Ny - 1) * grid.CellSize;
        return p.X >= grid.X0 && p.X <= x1 && p.Y >= grid.Y0 && p.Y <= y1;
    }

    private static double R1(double v) => Core.Units.JsRound(v * 10) / 10.0;

    /// <summary>A placed point is kept to 0.1 m.</summary>
    private static SlicePoint Tidy(SlicePoint p) => new(R1(p.X), R1(p.Y));

    public static List<SlicePoint> AlongPoints(SlicePoint from, SlicePoint to, double n)
    {
        var k = (int)Math.Max(2, Math.Floor(n));
        var result = new List<SlicePoint>(k);
        for (var i = 0; i < k; i++)
        {
            var t = i / (double)(k - 1);
            result.Add(new(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t));
        }

        return result;
    }

    /// <summary>The map point of the probe, kept inside the line; null for a line without length.</summary>
    public static SlicePoint? ProbeMapPoint((SlicePoint A, SlicePoint B) line, SliceProbePos pos)
    {
        var dx = line.B.X - line.A.X;
        var dy = line.B.Y - line.A.Y;
        var len = Math.Sqrt(dx * dx + dy * dy);
        if (!(len > 0)) return null;
        var s = Math.Max(0, Math.Min(len, pos.S));
        return new(line.A.X + dx / len * s, line.A.Y + dy / len * s);
    }

    public static SliceToolState InitialSliceToolState() => new();

    /// <summary>The tool opens again: a placement that was under way is dropped.</summary>
    public static SliceToolState Reopened(SliceToolState s) => s.Placing is not null || s.Candidate is not null ? s with { Placing = null, Candidate = null } : s;

    private static ToolStep NoStep(SliceToolState s) => new(s);

    public static LineFacts LineFactsOf(ResolvedSliceInfo? resolved, CrossSection cs, GridSpec? grid)
    {
        if (resolved is not null)
        {
            return new()
            {
                Line = resolved.Line is { } l ? (SlicePoint.From(l.A)!.Value, SlicePoint.From(l.B)!.Value) : null,
                Source = resolved.Source,
                Preset = resolved.Preset,
                Issue = resolved.Issue,
                Notes = resolved.Notes,
                MinLengthM = resolved.MinLengthM,
            };
        }

        // No slice yet: what is stored says what the line will be.
        var min = MinLengthFor(grid);
        if (cs.Preset is not null) return new() { Source = "preset", Preset = cs.Preset, MinLengthM = min };
        if (cs is { A: not null, B: not null }) return new() { Line = (SlicePoint.From(cs.A)!.Value, SlicePoint.From(cs.B)!.Value), Source = "endpoints", MinLengthM = min };
        return new() { Source = cs.Enabled ? "centre" : null, MinLengthM = min };
    }

    /// <summary>The line the tool owns (hand-placed or a preset's), or null.</summary>
    public static (SlicePoint A, SlicePoint B)? OwnLine(LineFacts facts) => facts.Line is not null && facts.Source != "centre" ? facts.Line : null;

    public static bool HasStoredLine(CrossSection cs) => cs.Preset is not null || cs is { A: not null, B: not null };

    /// <summary>Which presets can be tapped. The scene's answer is authoritative; before it only what the tool can see is known.</summary>
    public static IReadOnlyDictionary<string, SlicePresetStatus> PresetStatuses(IReadOnlyDictionary<string, SlicePresetStatus>? presets, UserFix fix, bool fire = true)
    {
        if (presets is not null) return presets;
        var result = PresetIds.ToDictionary(id => id, _ => new SlicePresetStatus(true));
        if (fix != UserFix.Ok) result["me"] = new(false, "no-user");
        else if (!fire) result["me"] = new(false, "no-fire");
        return result;
    }

    public static List<PresetView> PresetViews(IReadOnlyDictionary<string, SlicePresetStatus> statuses, string? active, UserFix fix, double minLengthM) =>
        PresetIds.Select(id =>
        {
            var st = statuses[id];
            return new PresetView(id, PresetLabel[id], !st.Ok, st.Ok ? null : PresetIssueWords(id, st.Issue!, minLengthM, fix), active == id);
        }).ToList();

    private static SliceToolState Cleared(SliceToolState s) => s with { Placing = null, Candidate = null, Draft = new(), Probe = null };

    public static ToolStep ChoosePreset(SliceToolState s, CrossSection cs, string id, SlicePresetStatus status)
    {
        if (!status.Ok) return NoStep(s);
        return new(Cleared(s), cs with { Enabled = true, A = null, B = null, Preset = id, Field = cs.Field ?? "speed" }, PresetSay[id]);
    }

    public static ToolStep StartPlacing(SliceToolState s, SliceEnd end) =>
        new(s with { Placing = end, Candidate = null }, null, $"Placing {EndWord(end)}. Move the map under the cross, then press {PlaceLabel(end)}.");

    public static ToolStep CancelPlacing(SliceToolState s) =>
        new(s.Placing is not null || s.Candidate is not null ? s with { Placing = null, Candidate = null } : s, null, s.Placing is not null ? PlacingCancelledSay : null);

    public static SliceToolState WithTab(SliceToolState s, SliceTab tab) => s.Tab == tab ? s : s with { Tab = tab, Placing = null, Candidate = null };

    public static string? TabSay(SliceToolState s, SliceTab tab) =>
        s.Tab == tab ? null : string.Join(' ', new[] { TabSayOf(tab), s.Placing is not null ? PlacingCancelledSay : null }.Where(x => x is not null));

    public static readonly IReadOnlyList<SliceTab> TabOrder = [SliceTab.Side, SliceTab.Map];

    public static int? TabKeyTarget(string key, int index, int count) => key switch
    {
        "ArrowRight" => (index + 1) % count,
        "ArrowLeft" => (index + count - 1) % count,
        "Home" => 0,
        "End" => count - 1,
        _ => null,
    };

    /// <summary>A tap on the map while placing: the point waits until "Place here".</summary>
    public static SliceToolState TapCandidate(SliceToolState s, SlicePoint p) => s.Placing is not null ? s with { Candidate = Tidy(p) } : s;

    public static ToolStep? BackStep(SliceToolState? s) => s?.Placing is not null ? CancelPlacing(s) : null;

    private static SliceEnd Other(SliceEnd end) => end == SliceEnd.A ? SliceEnd.B : SliceEnd.A;

    private static SlicePoint? OtherEnd(SliceEnd end, SliceToolState s, LineFacts facts)
    {
        var other = Other(end);
        return OwnLine(facts) is { } own ? other == SliceEnd.A ? own.A : own.B : s.Draft.Of(other);
    }

    public static PlaceVerdict PlaceVerdictOf(SliceEnd end, SlicePoint? point, SliceToolState s, LineFacts facts, GridSpec? grid)
    {
        if (point is not { } raw) return new("no-ground");
        var p = Tidy(raw); // judged as it will be stored
        if (grid is not null && !InModelArea(p, grid)) return new("outside");
        if (OtherEnd(end, s, facts) is { } other)
        {
            var dx = p.X - other.X;
            var dy = p.Y - other.Y;
            if (Math.Sqrt(dx * dx + dy * dy) + 1e-6 < facts.MinLengthM) return new("too-short");
        }

        return PlaceVerdict.Fine;
    }

    /// <summary>fromTap: the point came from a tap on the map and not from the crosshair.</summary>
    public static string PlaceWords(string why, double minLengthM, bool fromTap = false)
    {
        if (why == "too-short") return IssueWords("too-short", minLengthM);
        if (why == "outside" && fromTap) return "That spot is outside the model area";
        return "Move the cross over the map";
    }

    public static (ToolStep Step, PlaceVerdict Verdict) PlaceHere(SliceToolState s, SlicePoint? point, CrossSection cs, LineFacts facts, GridSpec? grid)
    {
        if (s.Placing is not { } end) return (NoStep(s), new("no-ground"));
        var verdict = PlaceVerdictOf(end, point, s, facts, grid);
        if (!verdict.Ok || point is null) return (NoStep(s), verdict);
        var p = Tidy(point.Value);
        var own = OwnLine(facts);
        var name = end == SliceEnd.A ? "Start (A)" : "End (B)";
        ToolStep Done(SlicePoint a, SlicePoint b) => new(
            Cleared(s),
            cs with { Enabled = true, A = a.ToArray(), B = b.ToArray(), Preset = null, Field = cs.Field ?? "speed" },
            own is not null ? $"{name} moved. The side view follows the new line." : "Line placed. The side view shows it.");
        if (own is { } line) return (end == SliceEnd.A ? Done(p, line.B) : Done(line.A, p), verdict);
        var draft = s.Draft.With(end, p);
        if (draft is { A: { } da, B: { } db }) return (Done(da, db), verdict);
        return (new(s with { Placing = null, Candidate = null, Draft = draft }, null, $"{name} placed. Now set {EndWord(Other(end))}."), verdict);
    }

    public static ToolStep SwapEnds(SliceToolState s, CrossSection cs, LineFacts facts)
    {
        if (facts.Line is not { } line) return NoStep(s);
        return new(Cleared(s), cs with { Enabled = true, A = line.B.ToArray(), B = line.A.ToArray(), Preset = null, Field = cs.Field ?? "speed" }, "A and B swapped.");
    }

    /// <summary>"Keep this line": a live preset becomes the fixed line it is now, so it can be recorded.</summary>
    public static ToolStep KeepLine(SliceToolState s, CrossSection cs, LineFacts facts)
    {
        if (facts.Line is not { } line || facts.Source != "preset" || facts.Preset is null) return NoStep(s);
        return new(Cleared(s), cs with { Enabled = true, A = line.A.ToArray(), B = line.B.ToArray(), Preset = null, Field = cs.Field ?? "speed" }, KeepSay);
    }

    /// <summary>The section goes off and its line with it; the chip and the compass memory stay.</summary>
    public static ToolStep TurnOffSlice(SliceToolState s, CrossSection cs, bool recorded) =>
        new(Cleared(s), cs with { Enabled = false, A = null, B = null, Preset = null }, recorded ? OffClearedSay : OffSay);

    public static CrossSection? FieldWrite(CrossSection cs, string field) => cs.Field == field ? null : cs with { Field = field };

    public static SliceToolState WithProbe(SliceToolState s, SliceProbePos? probe) => s.Probe == probe ? s : s with { Probe = probe };

    /// <summary>Is it the same line? (src/render/sliceFields.ts sameLine)</summary>
    public static bool SameLine(CrossSection a, CrossSection b) =>
        a.Azimuth == b.Azimuth && CrossSection.SamePoint(a.Centre, b.Centre) && CrossSection.SamePoint(a.A, b.A) && CrossSection.SamePoint(a.B, b.B) && a.Preset == b.Preset;

    /// <summary>The line changed: the probe was on the old line, so it goes.</summary>
    public static SliceToolState? ProbeAfterLineChange(SliceToolState? s, CrossSection prev, CrossSection next) =>
        s?.Probe is not null && !SameLine(prev, next) ? s with { Probe = null } : s;

    public static SliceToolState WithShowCells(SliceToolState s, bool on) => s.ShowCells == on ? s : s with { ShowCells = on };

    public static ControlsView ControlsViewOf(ControlsInput i)
    {
        var (s, facts) = (i.State, i.Facts);
        var end = s.Placing;
        SliceEnd? next = OwnLine(facts) is not null ? null
            : s.Draft is { A: not null, B: null } ? SliceEnd.B
            : s.Draft is { B: not null, A: null } ? SliceEnd.A
            : null;
        return new()
        {
            Placing = end,
            Next = next,
            Place = new(PlaceLabel(end ?? SliceEnd.A), i.Verdict is { Ok: false }),
            SwapDisabled = facts.Line is null,
            Presets = PresetViews(i.Presets, facts.Preset, i.Fix, facts.MinLengthM),
            Hint = HintLine(i, next),
            Keep = end is null && facts.Source == "preset" && facts.Preset is not null && facts.Line is not null,
            Clear = end is null && (i.Recording?.Count ?? 0) > 0,
            Off = end is null && (i.Section.Enabled || HasStoredLine(i.Section)),
        };
    }

    private static string HintLine(ControlsInput i, SliceEnd? next)
    {
        var (s, facts) = (i.State, i.Facts);
        if (i.Switching3d) return Switching3dLine;
        if (s.Placing is { } placing)
        {
            if (i.Verdict is { Why: { } why }) return PlaceWords(why, facts.MinLengthM, s.Candidate is not null);
            var place = PlaceLabel(placing);
            if (s.Candidate is not null) return $"The mark shows where {placing} will go. Press {place}, or tap the map to move it.";
            return $"Move the map until the cross is over {EndWord(placing)}, then press {place}. You can also tap the map.";
        }

        if (facts.Issue is { } issue) return facts.Preset is { } preset ? PresetIssueWords(preset, issue, facts.MinLengthM, i.Fix) : IssueWords(issue, facts.MinLengthM, i.Fix);
        if (facts.Notes.Count > 0) return string.Join(". ", facts.Notes.Select(n => NoteWords[n]));
        if (next is { } nx) return $"{(nx == SliceEnd.B ? "Start (A)" : "End (B)")} is set. Now set {EndWord(nx)}.";
        return "";
    }

    /// <summary>What the map shows while the tool is open.</summary>
    public static List<SliceMark> SliceMarks(SliceToolState? s, LineFacts facts)
    {
        var marks = new List<SliceMark>();
        if (s is null) return marks;
        var line = facts.Line;
        // Over the original curtain's chord a draft end is the person's own and is shown instead of the chord's ends.
        var draftOverChord = line is not null && OwnLine(facts) is null && (s.Draft.A is not null || s.Draft.B is not null);
        if (line is { } l && !draftOverChord)
        {
            marks.Add(new SliceMark.Line(l.A, l.B));
            marks.Add(new SliceMark.End(SliceEnd.A, l.A, false));
            marks.Add(new SliceMark.End(SliceEnd.B, l.B, false));
        }
        else
        {
            if (line is { } chord) marks.Add(new SliceMark.Line(chord.A, chord.B));
            if (s.Draft.A is { } a) marks.Add(new SliceMark.End(SliceEnd.A, a, false));
            if (s.Draft.B is { } b) marks.Add(new SliceMark.End(SliceEnd.B, b, false));
        }

        if (s.Placing is { } placing && s.Candidate is { } c) marks.Add(new SliceMark.End(placing, c, true));
        if (s.Probe is { } probe && line is { } on && ProbeMapPoint(on, probe) is { } at) marks.Add(new SliceMark.Probe(at));
        return marks;
    }

    public const int LineProjectionPoints = 16;

    /// <summary>Every ground point the marks need on screen, in the order SliceAnnotationMarks takes their projections.</summary>
    public static List<SlicePoint> PointsToProject(IEnumerable<SliceMark> marks) => marks.SelectMany(m => m switch
    {
        SliceMark.Line l => AlongPoints(l.From, l.To, LineProjectionPoints),
        SliceMark.End e => [e.At],
        SliceMark.Probe p => [p.At],
        _ => new List<SlicePoint>(),
    }).ToList();

    /// <summary>project: the screen pixel of a ground point, or null off the screen.</summary>
    public static List<SliceAnnMark> SliceAnnotationMarks(IReadOnlyList<SliceMark> marks, Func<SlicePoint, (double X, double Y)?> project)
    {
        static double Half(double v) => Core.Units.JsRound(v * 2) / 2.0;
        var result = new List<SliceAnnMark>();
        foreach (var m in marks)
        {
            if (m is SliceMark.Line line)
            {
                var d = new System.Text.StringBuilder();
                var pen = false;
                foreach (var q in AlongPoints(line.From, line.To, LineProjectionPoints).Select(project))
                {
                    if (q is not { } at) pen = false;
                    else
                    {
                        d.Append(pen ? 'L' : 'M').Append(N(Half(at.X))).Append(',').Append(N(Half(at.Y))).Append(' ');
                        pen = true;
                    }
                }

                if (d.Length > 0) result.Add(new SliceAnnMark.Line(d.ToString().TrimEnd()));
                continue;
            }

            var point = m is SliceMark.End end ? end.At : ((SliceMark.Probe)m).At;
            if (project(point) is not { } p) continue;
            result.Add(m is SliceMark.End e ? new SliceAnnMark.End(e.Which, Half(p.X), Half(p.Y), e.Pending) : new SliceAnnMark.Probe(Half(p.X), Half(p.Y)));
        }

        return result;
    }

    public static string EffectiveField(SliceUpdateInfo? update, CrossSection cs) => update?.Field ?? cs.Field ?? "speed";
}
