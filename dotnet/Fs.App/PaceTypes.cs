// The pace signal: does the simulation keep up with the playback speed asked for? From src/ui/paceTypes.ts.
namespace Fs.App;

public enum PaceLevel { Ok, Behind, Waiting }

/// <summary>What the tracker publishes as <c>SessionState.Pace</c>. A new object is news (no value equality).</summary>
public sealed class PaceInfo
{
    public required PaceLevel Level { get; init; }
    /// <summary>The playback speed asked for (simulated s per wall s), always finite.</summary>
    public required double Wanted { get; init; }
    /// <summary>Clock movement per wall second over the last 10 s of play; null until 10 s have been played.</summary>
    public double? Achieved { get; init; }
    public required double WaitingShare { get; init; }
    public double? Capacity { get; init; }
    public double? Duty { get; init; }
    public required double AheadS { get; init; }
    public required double BufferS { get; init; }
    /// <summary>The frame clock (ms) when the level last changed.</summary>
    public required double SinceMs { get; init; }
}
