// The types of the Air slices tool: its own state (src/ui/screens/sim/sliceTypes.ts) and the slice as the map describes it,
// without the big arrays (src/render/slice/types.ts).
namespace Fs.App.Screens.Sim;

/// <summary>A point of the model area, local metres (x east, y north).</summary>
public readonly record struct SlicePoint(double X, double Y)
{
    public static SlicePoint? From(double[]? p) => p is null ? null : new SlicePoint(p[0], p[1]);
    public static SlicePoint? From((double X, double Y)? p) => p is { } at ? new SlicePoint(at.X, at.Y) : null;
    public double[] ToArray() => [X, Y];
    public (double X, double Y) ToTuple() => (X, Y);
}

/// <summary>The probe in slice coordinates: metres from A, height above sea level.</summary>
public sealed record SliceProbePos(double S, double Z);

public enum SliceTab { Side, Map }

/// <summary>One end of the line: A (left in the side view) or B.</summary>
public enum SliceEnd { A, B }

/// <summary>One end placed before the other exists.</summary>
public sealed record SliceDraft(SlicePoint? A = null, SlicePoint? B = null)
{
    public SlicePoint? Of(SliceEnd end) => end == SliceEnd.A ? A : B;
    public SliceDraft With(SliceEnd end, SlicePoint p) => end == SliceEnd.A ? this with { A = p } : this with { B = p };
}

/// <summary>The tool's own state. The line is not here: it is LayerState.CrossSection, because the curtain draws it too.</summary>
public sealed record SliceToolState
{
    public SliceTab Tab { get; init; } = SliceTab.Side;
    public SliceEnd? Placing { get; init; }
    /// <summary>A point set by a map tap and not yet confirmed.</summary>
    public SlicePoint? Candidate { get; init; }
    public SliceDraft Draft { get; init; } = new();
    public SliceProbePos? Probe { get; init; }
    public bool ShowCells { get; init; }
}

/// <summary>The store that holds the tool's state: null until the tool is first opened.</summary>
public sealed record SliceUi(SliceToolState? Slice);

/// <summary>The line the scene resolved.</summary>
public sealed record SliceLineEnds(double[] A, double[] B);

public sealed record ResolvedSliceInfo
{
    public SliceLineEnds? Line { get; init; }
    /// <summary>"preset", "endpoints" or "centre".</summary>
    public string Source { get; init; } = "centre";
    public string? Preset { get; init; }
    public string? Issue { get; init; }
    public string[] Notes { get; init; } = [];
    public double MinLengthM { get; init; }
}

public sealed record SlicePresetStatus(bool Ok, string? Issue = null);

public sealed record SliceFieldStatus(bool Ok, string? Reason = null, string? Action = null);

public sealed record SliceUpdateInfo
{
    public ResolvedSliceInfo Resolved { get; init; } = new();
    public Dictionary<string, SlicePresetStatus>? Presets { get; init; }
    public string Field { get; init; } = "speed";
    public Dictionary<string, SliceFieldStatus> Fields { get; init; } = [];
    public SliceRecordingStatus? Recording { get; init; }
}
