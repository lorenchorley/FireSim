// What joins the air, layers and wind panels and the legends to a run: the session calls they make, what of the run they
// read, and the screen's Back and crosshair. In the TypeScript application they use SimContext itself (simScreen.ts).
using Microsoft.JSInterop;

namespace Fs.App.Screens.Sim;

public sealed class SimPanelSession(SimSession session) : IPanelSession
{
    public double WindDirectionAt(double t) =>
        WeatherSeriesHelpers.WeatherAt(session.WindWeather(), session.Scenario.StartTime + t * 1000).WindDir10;

    public WindDirectionEdit? SetWindDirection(string id, double dir, double time) => session.SetWindDirection(id, dir, time);
    public void RemoveWindDirection(string id) => session.RemoveWindDirection(id);
    public int BackToForecast() => session.BackToForecast();
    public void RemoveEdit(string id) => session.RemoveEdit(id);
    public void Use3dAtmosphere() => session.Controller.SetQuality(QualityTier.Standard);
}

public static class PanelRunFeed
{
    /// <summary>Keeps run equal to the session's state and the camera mode until the returned action is called.</summary>
    public static Action Start(SimSession session, Store<UiState> ui, Store<PanelRun> run)
    {
        IReadOnlyList<EditAt>? from = null;
        IReadOnlyList<ScenarioEdit> edits = [];

        void Copy()
        {
            var s = session.State.Get();
            // The same list while the edits are the same: a new one would redraw the panels at every step of the clock.
            if (!ReferenceEquals(s.Edits, from)) (from, edits) = (s.Edits, s.Edits.Select(e => e.Edit).ToList());
            var mode = ui.Get().ViewMode;
            run.Set(r => r with
            {
                Snapshot = s.Snapshot, ViewTime = s.ViewTime, HeadTime = s.HeadTime, Reviewing = s.Reviewing,
                Ignitions = s.Ignitions, Edits = edits, ViewMode = mode,
            });
        }

        Copy();
        var offState = session.State.Subscribe((_, _) => Copy(), s => s.Snapshot, s => s.ViewTime, s => s.HeadTime, s => s.Reviewing, s => s.Ignitions, s => s.Edits);
        var offUi = ui.Subscribe((_, _) => Copy(), u => u.ViewMode);
        return () =>
        {
            offState();
            offUi();
        };
    }
}

/// <summary>The panels of one run. The screen builds it once, shows the components with Context, and disposes it.</summary>
public sealed class SimPanels : IDisposable
{
    private readonly Store<UiState> _ui;
    private readonly IPanelMap _map;
    private readonly List<Action> _off = [];
    private bool _gone;

    /// <param name="redraw">Called when the screen must draw again: a line end starts or stops being placed.</param>
    public SimPanels(SimContext sim, IPanelMap map, Prefs prefs, Action redraw)
    {
        _ui = sim.Ui;
        _map = map;
        var run = new Store<PanelRun>(new PanelRun());
        _off.Add(PanelRunFeed.Start(sim.Session, sim.Ui, run));
        Context = new MapPanelContext
        {
            Scenario = sim.Scenario,
            Tz = sim.Tz,
            Map = map,
            Layers = sim.Layers,
            Run = run,
            Session = new SimPanelSession(sim.Session),
            Settings = sim.Settings,
            Prefs = prefs,
            User = SlicePoint.From(sim.User),
            StartLayers = sim.StartLayers,
            Announce = sim.Announce,
            SetViewMode = mode => sim.Ui.Set(u => u with { ViewMode = mode }),
            OpenDatasets = id => sim.Host.OpenDatasets(id),
            ResultLabel = DesktopDetailRun.LabelOf(sim.Scenario),
        };
        _off.Add(Context.Slice.Subscribe((_, _) => redraw(), s => s.Slice?.Placing));
        // A probe is cleared when the line changes from outside the tool: the compass, "Show me".
        _off.Add(SliceToolActions.WatchLineForProbe(Context.Slice, sim.Layers));
    }

    /// <summary>The panels over the real map; the screen picks the ground under its own crosshair.</summary>
    public static SimPanels For(SimContext sim, Prefs prefs, Action redraw) =>
        new(sim, new ScenePanelMap(sim.View, async () => SlicePoint.From(await sim.PickCrosshair())), prefs, redraw);

    public MapPanelContext Context { get; }

    private bool AirOpen => _ui.Get() is { PanelOpen: true, Tool: ToolId.Air };

    /// <summary>The screen shows its crosshair while the Air slices tool places an end.</summary>
    public bool WantsCrosshair => AirOpen && Context.Slice.Get().Slice?.Placing is not null;

    /// <summary>Back and Escape with the Air slices tool open: a placement under way is dropped first. False: nothing to undo.</summary>
    public bool Back() => AirOpen && SliceToolActions.BackFromAirTool(Context.Slice);

    /// <summary>The device's defaults plus the remembered layer choices, once, when the map is ready.</summary>
    public async Task Restore()
    {
        try
        {
            await LayersRestore.Restore(Context);
        }
        catch (Exception e) when (_gone || e is JSDisconnectedException)
        {
            // The screen is left: there is no map to set.
        }
    }

    public void Dispose()
    {
        _gone = true;
        foreach (var off in _off) off();
        (_map as IDisposable)?.Dispose();
    }
}
