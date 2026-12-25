// Which bundled aerial photo the map asks for. In src/ui/app.ts, loadScenarioImagery gets the request's demo site; here
// the screen has the scenario only, so the site is read from the start of the scenario's id.
namespace Fs.App.Screens.Sim;

public static class SimImagery
{
    /// <summary>
    /// The demo site to try first, or null for no photo. The ground of the demo builder is synthetic, so no real photo fits
    /// it. For a place of one's own the first site is given: the map then tries the sites in order and keeps the one whose
    /// square holds the whole area.
    /// </summary>
    public static string? Site(string scenarioId, string scenarioSource) =>
        scenarioSource != "real"
            ? null
            : (DemoSiteList.DEMO_SITES.FirstOrDefault(s => scenarioId.StartsWith(s.Id + "-", StringComparison.Ordinal)) ?? DemoSiteList.DEMO_SITES[0]).Id;
}
