// What the panels of the simulation screen share. From src/ui/screens/sim/context.ts, plus the session's view of the map.
using Microsoft.JSInterop;

namespace Fs.App.Screens.Sim;

public sealed class SimContext
{
    public required ScenarioData Scenario { get; init; }
    /// <summary>A copy of an earlier run of this screen, kept for the comparison of two runs.</summary>
    public KeptRun? Kept { get; set; }
    public required SimSession Session { get; init; }
    public required Fs.Map.SceneView View { get; init; }
    public required IFrameEncoder Frames { get; init; }
    public required Store<LayerState> Layers { get; init; }
    public required SettingsStore Settings { get; init; }
    public required Store<UiState> Ui { get; init; }
    public required IAppHost Host { get; init; }
    public required Popovers Popovers { get; init; }
    public string Tz { get; init; } = Format.DEFAULT_TZ;

    /// <summary>The point under the crosshair, or null when it is not over the terrain.</summary>
    /// <summary>Where the person stands (scenario metres), when it is on this ground.</summary>
    public (double X, double Y)? User { get; init; }
    public required Func<Task<(double X, double Y)?>> PickCrosshair { get; init; }

    /// <summary>Hands the focus to an element of the screen (a CSS selector).</summary>
    public required Func<string, Task> Focus { get; init; }

    /// <summary>The layers a run starts with on a phone (Settings, Performance); null on a computer.</summary>
    public Func<StartLayers?> StartLayers { get; init; } = () => null;

    /// <summary>Epoch ms of a simulation time.</summary>
    public double AbsTime(double t) => Scenario.StartTime + t * 1000;

    public string Clock(double t, bool seconds = false) => Format.FormatClock(AbsTime(t), Tz, seconds);

    public void Announce(string message) => Host.Announce(message);

    /// <summary>Change the display options and tell the map what changed.</summary>
    public void SetLayers(Func<LayerState, LayerState> patch)
    {
        var prev = Layers.Get();
        var next = patch(prev);
        var changed = Screens.Sim.Layers.Wire(next, prev);
        Layers.Set(_ => next);
        if (changed.Count > 0) _ = View.SetLayers(changed);
    }
}

/// <summary>The session's view of the map: frames go to JavaScript, one snapshot in flight at a time.</summary>
public sealed class SessionView(Fs.Map.SceneView view, IFrameEncoder frames, Func<LayerState> layers) : ISessionView, ISliceRecording
{
    private SimSnapshot? _latest;
    private bool _sending;

    public bool Closed { get; set; }

    /// <summary>Called after the map has drawn a snapshot.</summary>
    public Action? Drawn { get; set; }

    public void Update(SimSnapshot snapshot)
    {
        _latest = snapshot;
        if (!_sending) _ = Pump();
    }

    private async Task Pump()
    {
        _sending = true;
        try
        {
            // A slow page gets the newest snapshot, not a queue.
            while (_latest is { } next && !Closed)
            {
                _latest = null;
                await view.Update(frames.Encode(next));
                Drawn?.Invoke();
            }
        }
        catch (JSDisconnectedException)
        {
        }
        finally
        {
            _sending = false;
        }
    }

    public ISliceRecording SliceRecording => this;

    public void SetHistoryBudget(double maxBytes)
    {
        if (!Closed) _ = view.SetSliceRecordingBudget(maxBytes);
    }

    /// <summary>
    /// The recorder of the map sees every picture of the engine, also those that the screen skips. Only a line that is held is
    /// recorded, so only then does a picture cross to the page, with no more than the recorder reads.
    /// </summary>
    public void Record(SimSnapshot snapshot)
    {
        if (Closed || layers().CrossSection is not { Enabled: true, Preset: null, A: not null, B: not null }) return;
        _ = view.RecordSlice(frames.Encode(new
        {
            time = snapshot.Time,
            atmosphere = snapshot.Atmosphere,
            fire = new { grid = snapshot.Fire.Grid },
            stats = new { weather = snapshot.Stats.Weather },
        }));
    }

    public void TruncateAfter(double t)
    {
        if (!Closed) _ = view.TruncateSliceRecording(t);
    }

    public void Clear()
    {
        if (!Closed) _ = view.ClearSliceRecording();
    }

    public void SetInsights(IReadOnlyList<Insight> insights)
    {
        if (!Closed) _ = view.SetInsights(frames.Encode(new { insights }));
    }

    public void SetIgnitions(IReadOnlyList<Ignition> ignitions, IReadOnlyList<SpotFire> spots)
    {
        if (!Closed) _ = view.SetIgnitions(frames.Encode(new { ignitions, spots }));
    }
}
