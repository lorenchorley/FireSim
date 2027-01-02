// What the browser specs reach on a run through window.__firesim (src/ui/app.ts hands them the session and the view).
// Here the session is in .NET: its records go to the page with each published state, and its calls come back to these
// methods. Only with ?debug=1 or ?mock=1.
using Microsoft.JSInterop;

namespace Fs.App.Screens.Sim;

public sealed class SpecHook(SimSession session, Action<ShowLayerTarget> showLayer)
{
    /// <summary>The parts of the run's state that the screen's small published state leaves out, whole, for one frame.</summary>
    public object Records()
    {
        var s = session.State.Get();
        return new
        {
            insights = s.Insights,
            ignitions = s.Ignitions,
            edits = s.Edits.Select(e => new { edit = e.Edit, time = e.Time }).ToList(),
            options = s.Options,
            visibleInsights = session.VisibleInsights(),
            mapInsights = session.MapInsights(),
            windWeather = session.WindWeather(),
        };
    }

    [JSInvokable] public void Play() => session.Play();
    [JSInvokable] public void Pause() => session.Pause();
    [JSInvokable] public void Scrub(double t) => session.Scrub(t);

    [JSInvokable]
    public void SetQuality(string tier) => session.Controller.SetQuality(Enum.Parse<QualityTier>(tier, ignoreCase: true));

    [JSInvokable]
    public void EditWind(string id, double x, double y, double radius, double speed, double dir, double time) =>
        session.Edit(new WindEdit { Id = id, X = x, Y = y, Radius = radius, Speed = speed, Dir = dir, Time = time });

    [JSInvokable] public void SetWindDirection(string id, double dir) => session.SetWindDirection(id, dir);
    [JSInvokable] public void RemoveWindDirection(string id) => session.RemoveWindDirection(id);

    [JSInvokable] public void ShowLayer(string? overlay, string? sceneKey) => showLayer(new ShowLayerTarget(overlay, sceneKey));
}
