// What the Model card and the Statistics screen read of a run (the closures src/ui/app.ts handed to them). The
// simulation screen gives it; without one the screens show what they show before a run.
namespace Fs.App;

public interface IRunReport
{
    /// <summary>The newest picture of the run; null before the first.</summary>
    SimSnapshot? Snapshot { get; }
    /// <summary>The run computes on a desktop.</summary>
    bool OnDesktop => false;
    /// <summary>The time-scrubber history's memory cap on this device, bytes.</summary>
    double? HistoryBudgetBytes => null;
    /// <summary>The session's playback state.</summary>
    PlaybackFacts? Playback => null;
    /// <summary>The engine is computing: the speed test waits.</summary>
    bool Computing => false;
    StoreFacts? Store => null;
    DesktopFacts? Desktop => null;
    /// <summary>A finer Desktop detail of the run.</summary>
    RunDetail? Detail => null;
    /// <summary>What asked for the picture quality when the view was built.</summary>
    string? QualityAsk => null;
    SliceRecordingFacts? SliceRecording => null;
    /// <summary>What the 3-D view says about itself; null where it cannot (the 2-D map, no run).</summary>
    Task<ViewFacts?> ViewFacts() => Task.FromResult<ViewFacts?>(null);

    // For the Data sets screen.
    /// <summary>The map layers a record can be shown on (bridge datasetTargets).</summary>
    Task<ShowTarget[]> DatasetTargets(string? layerId, string? overlay, string status, bool hasImagery) => Task.FromResult(Array.Empty<ShowTarget>());
    /// <summary>The small heat-map picture of one overlay, drawn into `host` (bridge heatPreview).</summary>
    Task<bool> HeatPreview(Microsoft.AspNetCore.Components.ElementReference host, string overlay, string title) => Task.FromResult(false);
    /// <summary>The working memory with the engine's own tier; null leaves the one of the build.</summary>
    WorkingMemory? CurrentWorkingMemory() => null;
}

public sealed record ViewFacts(FrameStatsInfo? Frames, QualityInfo? Quality, TerrainDrawStats? Terrain, bool TerrainKnown, WindGlyphStats? WindGlyphs);

/// <summary>One per page: the simulation screen sets itself as <see cref="Current"/>, and clears it when it goes.</summary>
public sealed class RunReports
{
    public IRunReport? Current { get; set; }
    /// <summary>Setup's choice before a run, as the builder would build it; set by the Setup screen.</summary>
    public Func<PlannedRun?>? Planned { get; set; }
}
