// What the desktop engine adds to the Setup screen, behind the seam of that screen (ISetupDesktop). With no desktop host there
// is no row, no level and nothing to wait for. From the calls of src/ui/screens/setup.ts to desktopSlot.ts and desktopDetailChoice.ts.
using Fs.App.Screens;
using Microsoft.AspNetCore.Components;

namespace Fs.App;

public sealed class DesktopSetup(DesktopSlot slot, DesktopDetailChoice detail) : ISetupDesktop
{
    public DesktopDetailLevel? ChosenDetail => detail.ChosenDetail();

    public string? ChosenDetailRefusal(double extentKm) => detail.ChosenDetailRefusal(extentKm);

    public ScenarioRequest ApplyDetail(ScenarioRequest request, DesktopDetailLevel level)
    {
        var made = DesktopDetailChoice.ApplyDetail(request, level);
        // A desktop engine takes the tier of Settings as it is; this program's own engine leaves out a tier that is too slow for the level.
        if (detail.Own) made.Options!.Tier = OwnDetail.TierFor(detail.State.Get().Level, request.Extent / 1000, made.Options.Tier);
        return made;
    }

    public Task<bool> BeforeBuild(string? demoSiteId) => slot.Get().Host?.BeforeBuild(demoSiteId) ?? Task.FromResult(true);

    public RenderFragment EngineRow(Func<Task> build, Func<string?> demoSiteId, Func<RunPlan> plan) => builder =>
    {
        builder.OpenComponent<EngineRow>(0);
        builder.AddComponentParameter(1, nameof(Screens.EngineRow.Build), build);
        builder.AddComponentParameter(2, nameof(Screens.EngineRow.SiteOf), demoSiteId);
        builder.CloseComponent();
        if (!detail.Own) return;
        builder.OpenComponent<OwnDetailRow>(3);
        builder.AddComponentParameter(4, nameof(OwnDetailRow.Build), build);
        builder.AddComponentParameter(5, nameof(OwnDetailRow.Plan), plan);
        builder.CloseComponent();
    };

    public Action Subscribe(Action changed) => detail.State.Subscribe((_, _) => changed(), s => s.Level, s => s.Touched);
}
