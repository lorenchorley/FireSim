// What the air slice, the layers, the wind panels and the legend need from the simulation screen (the parts of SimContext,
// src/ui/screens/sim/context.ts, they use). The screen builds one per run; the map calls are IPanelMap, so tests fake them.
namespace Fs.App.Screens.Sim;

/// <summary>What of the run the panels read. The screen writes it as the session changes.</summary>
public sealed record PanelRun
{
    public SimSnapshot? Snapshot { get; init; }
    public double ViewTime { get; init; }
    public double HeadTime { get; init; }
    public bool Reviewing { get; init; }
    public IReadOnlyList<Ignition> Ignitions { get; init; } = [];
    public IReadOnlyList<ScenarioEdit> Edits { get; init; } = [];
    /// <summary>The camera mode: "orbit", "top" or "ground".</summary>
    public string ViewMode { get; init; } = "orbit";
}

/// <summary>The changes the Wind direction panel makes through the session.</summary>
public interface IPanelSession
{
    /// <summary>The wind direction (from) at a simulation time, with the changes made so far counted.</summary>
    double WindDirectionAt(double t);
    /// <summary>The change as made, or null when there is no time left.</summary>
    WindDirectionEdit? SetWindDirection(string id, double dir, double time);
    void RemoveWindDirection(string id);
    /// <summary>Takes every wind change away; how many there were.</summary>
    int BackToForecast();
    void RemoveEdit(string id);
    /// <summary>The run switches to the 3-D atmosphere (controller.setQuality("standard")).</summary>
    void Use3dAtmosphere();
}

public sealed class MapPanelContext
{
    public required ScenarioData Scenario { get; init; }
    public required string Tz { get; init; }
    public required IPanelMap Map { get; init; }
    public required Store<LayerState> Layers { get; init; }
    public required Store<PanelRun> Run { get; init; }
    public Store<SliceUi> Slice { get; } = new(new SliceUi(null));
    public required IPanelSession Session { get; init; }
    public required SettingsStore Settings { get; init; }
    public required Prefs Prefs { get; init; }
    /// <summary>The phone's position, local metres.</summary>
    public SlicePoint? User { get; init; }
    /// <summary>The layers a run starts with on a phone (Settings, Performance); null on a computer.</summary>
    public Func<StartLayers?> StartLayers { get; init; } = () => null;
    public Action<string> Announce { get; init; } = _ => { };
    public Action<string> SetViewMode { get; init; } = _ => { };
    /// <summary>Open the Data sets screen at one data set; null when the app does not offer it.</summary>
    public Action<string>? OpenDatasets { get; init; }
    /// <summary>A run with a finer Desktop detail: its label, shown where the map's own label is hidden.</summary>
    public string? ResultLabel { get; init; }

    public double AbsTime(double t) => Scenario.StartTime + t * 1000;

    /// <summary>A tap on the map while the Air slices tool is placing an end: the point waits for "Place here". False otherwise.</summary>
    public bool TapWhilePlacing(double x, double y)
    {
        if (Slice.Get().Slice is not { Placing: not null } s) return false;
        Slice.Set(u => u with { Slice = SliceToolModel.TapCandidate(s, new SlicePoint(x, y)) });
        return true;
    }

    public LayersPrefs LayerPrefs => new(Prefs);

    /// <summary>A change of the layers: the map first (the coded trees' legend comes from it), then the store.</summary>
    public async ValueTask ApplyLayers(LayerChange patch)
    {
        await Map.SetLayers(patch);
        Layers.Set(patch.Apply);
    }
}
