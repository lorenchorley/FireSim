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
}

/// <summary>One per page: the simulation screen sets itself as <see cref="Current"/>, and clears it when it goes.</summary>
public sealed class RunReports
{
    public IRunReport? Current { get; set; }
    /// <summary>Setup's choice before a run, as the builder would build it; set by the Setup screen.</summary>
    public Func<PlannedRun?>? Planned { get; set; }
}
