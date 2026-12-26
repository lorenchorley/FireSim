// What a run made with a finer Desktop detail adds to the simulation screen: its history budget, the label, and the question
// "Continue on this device" must ask first. The scenario is the record. From src/ui/desktopDetailRun.ts.
namespace Fs.App;

public static class DesktopDetailRun
{
    /// <summary>The history budget of a device with no finer level (<c>defaultSnapshotBudget</c> of src/ui/session.ts).</summary>
    public static double DefaultSnapshotBudget(double? deviceMemoryGb = null) => SimSession.DefaultSnapshotBudget(deviceMemoryGb);

    /// <summary>The session's history budget for a run; null for the standard detail (the session's own applies).</summary>
    public static double? MaxBytes(ScenarioData scenario, NavigatorLike? nav)
    {
        if (DesktopDetailChoice.LevelOf(scenario.Options) is not { } level) return null;
        var page = DesktopDetail.PageClassOf(nav);
        return DesktopDetail.HistoryBudgetFor(level, DefaultSnapshotBudget(page.MemoryGb), page);
    }

    /// <summary>The words that go wherever a result of this run is shown; null for the standard detail.</summary>
    public static string? LabelOf(ScenarioData scenario) =>
        DesktopDetailChoice.LevelOf(scenario.Options) is { } level ? DesktopDetail.RunLabel(level) : null;

    /// <summary>Whether this device can take the run over by itself: null when it can, else the sentence and the one thing offered.</summary>
    public static DeviceRefusalWords? ContinueRefusal(ScenarioData scenario, NavigatorLike? nav)
    {
        if (DesktopDetailChoice.LevelOf(scenario.Options) is not { } level) return null;
        var page = DesktopDetail.PageClassOf(nav);
        return DesktopDetail.DeviceRefusal(
            level,
            scenario.Extent,
            scenario.Duration,
            scenario.Options.Tier ?? TierRequest.Auto,
            scenario.Options.MaxEmbers,
            page,
            DefaultSnapshotBudget(page.MemoryGb),
            scenario.Options.SnapshotInterval);
    }
}
