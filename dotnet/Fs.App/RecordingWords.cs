// The words of the Air slice recording: how far back it reaches and how close its pictures are. From src/ui/recordingWords.ts.
using static Fs.App.Core.Units;

namespace Fs.App;

/// <summary>SliceRecordingStatus of src/render/slice/types.ts. State is "off", "waiting", "recording" or "failed".</summary>
public sealed record SliceRecordingStatus
{
    public required string State { get; init; }
    public double? From { get; init; }
    public double? To { get; init; }
    public double SpacingS { get; init; }
    public int Count { get; init; }
    public double Bytes { get; init; }
    public double BudgetBytes { get; init; }
    /// <summary>"preset" or "chord".</summary>
    public string? OffFor { get; init; }
    /// <summary>"line", "cleared" or "model".</summary>
    public string? Dropped { get; init; }
}

public static class RecordingWords
{
    public static readonly IReadOnlyDictionary<string, string> DROP_WORDS = new Dictionary<string, string>
    {
        ["line"] = "The line changed, so the old recording was dropped.",
        ["cleared"] = "Recording cleared.",
        ["model"] = "The air model changed, so the earlier recording was dropped.",
    };

    public static readonly IReadOnlyDictionary<string, string> NOT_RECORDED_WORDS = new Dictionary<string, string>
    {
        ["preset"] = "This preset follows the wind and the fire, so it is not recorded. Press Keep this line to record it.",
        ["chord"] = "The Layers line is not recorded. Place a line with Set start (A) and Set end (B) to record it.",
    };

    public const string RECORDING_WAITING_WORDS = "Recording starts when the simulation next runs.";
    public const string RECORDING_AHEAD_WORDS = "as far ahead as the simulation had run";
    public const string RECORDING_FAILED_WORDS = "Recording stopped. The slice is not affected.";
    public const string RECORDING_EARLIER_WORDS = "This time is earlier, so it uses the history's saved air, which can be older.";
    public const string RECORDING_NO_CELLS_WORDS = "The recording does not keep the model's own cells, so the smooth picture is shown.";

    public static string SpacingWords(double spacingS)
    {
        if (!(spacingS > 0) || !double.IsFinite(spacingS)) return "every picture kept";
        if (spacingS < 90) return $"about every {Math.Max(5, JsRound(spacingS / 5) * 5)} s";
        if (spacingS < 5400) return $"about every {JsRound(spacingS / 60)} min";
        return $"about every {JsRound(spacingS / 3600)} h";
    }

    /// <summary>"11:30 to 12:40 (every picture kept)"; null with nothing recorded.</summary>
    public static string? SpanWords(SliceRecordingStatus st, Func<double, string> clock)
    {
        if (st.From is not { } f || !double.IsFinite(f)) return null;
        var from = clock(f);
        var to = st.To is { } t && double.IsFinite(t) ? clock(t) : from;
        return to == from ? from : $"{from} to {to} ({SpacingWords(st.SpacingS)})";
    }

    /// <summary>The status line under the side view, or null when there is nothing to say.</summary>
    public static string? RecordingText(SliceRecordingStatus? st, double? shownTime, Func<double, string> clock)
    {
        if (st is null) return null;
        if (st.State == "failed") return RECORDING_FAILED_WORDS;
        if (st.State == "off") return st.OffFor is null ? null : NOT_RECORDED_WORDS[st.OffFor];
        var span = st.Count > 0 ? SpanWords(st, clock) : null;
        var waiting = st.State == "waiting" || span is null;
        // "Recording cleared." goes once a picture is held again; the other two reasons stay as long as it is the same recording.
        var dropped = st.Dropped == "cleared" && !waiting ? null : st.Dropped;
        var why = dropped is null ? "" : $"{DROP_WORDS[dropped]} ";
        if (waiting) return $"{why}{RECORDING_WAITING_WORDS}";
        var head = dropped is null ? "Recorded from" : "Recording again from";
        var earlier = shownTime is { } s && st.From is { } from && s < from;
        return earlier
            ? $"{why}{head} {clock(st.From!.Value)}, {RECORDING_AHEAD_WORDS}. {RECORDING_EARLIER_WORDS}"
            : $"{why}{head} {span}.";
    }
}
