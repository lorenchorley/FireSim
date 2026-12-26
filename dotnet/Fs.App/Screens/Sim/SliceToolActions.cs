// What the Air slices tool does to the stores and the map: the glue between SliceToolModel and them.
// From src/ui/screens/sim/sliceToolActions.ts. The map's slice and recorder are asked through functions, so tests fake them.
using M = Fs.App.Screens.Sim.SliceToolModel;

namespace Fs.App.Screens.Sim;

public sealed class SliceToolHost
{
    public required Store<SliceUi> Ui { get; init; }
    public required Store<LayerState> Layers { get; init; }
    public required Action<LayerChange> SetViewLayers { get; init; }
    /// <summary>The slice the map last computed, or null.</summary>
    public required Func<SliceUpdateInfo?> Update { get; init; }
    /// <summary>The recorder's state now, or null where there is no recorder.</summary>
    public required Func<SliceRecordingStatus?> Recording { get; init; }
    public Action? ClearRecording { get; init; }
    /// <summary>The model area's grid (the air's own when a picture exists, else the terrain's).</summary>
    public required Func<GridSpec?> Grid { get; init; }
    /// <summary>The ground point under the screen crosshair, or null over the sky.</summary>
    public required Func<SlicePoint?> Crosshair { get; init; }
    /// <summary>The phone's position, local metres.</summary>
    public SlicePoint? User { get; init; }
    public required Func<bool> HasFire { get; init; }
    public required Action<string> Announce { get; init; }
}

/// <summary>FirstLine: the line is the first one the tool made (the panel takes the keyboard focus).</summary>
public sealed record PlaceOutcome(PlaceVerdict Verdict, bool Wrote, bool FirstLine);

public sealed class SliceToolActions(SliceToolHost host)
{
    public SliceToolState State() => host.Ui.Get().Slice ?? M.InitialSliceToolState();
    public SliceUpdateInfo? Update() => host.Update();
    private CrossSection Cs() => host.Layers.Get().CrossSection;
    public LineFacts Facts() => M.LineFactsOf(Update()?.Resolved, Cs(), host.Grid());
    public SliceRecordingStatus? Recording() => host.Recording();
    public string Field() => M.EffectiveField(Update(), Cs());

    private IReadOnlyDictionary<string, SlicePresetStatus> PresetsNow(GridSpec? grid) =>
        Update()?.Presets ?? M.PresetStatuses(null, M.UserFixOf(host.User, grid), host.HasFire());

    private void WriteState(SliceToolState next) => host.Ui.Set(u => u with { Slice = next });

    private void WriteLayers(CrossSection next)
    {
        host.Layers.Set(l => l with { CrossSection = next });
        host.SetViewLayers(new LayerChange { CrossSection = next });
    }

    /// <summary>The tool state first, then the layer store, then the map: what the map calls back with finds the stores up to date.</summary>
    private void Apply(ToolStep step)
    {
        if (!ReferenceEquals(step.State, host.Ui.Get().Slice)) WriteState(step.State);
        if (step.CrossSection is { } cs) WriteLayers(cs);
        if (step.Say is { } say) host.Announce(say);
    }

    public ControlsView Controls(bool switching3d = false)
    {
        var s = State();
        var facts = Facts();
        var grid = host.Grid();
        var verdict = s.Placing is { } end ? M.PlaceVerdictOf(end, s.Candidate ?? host.Crosshair(), s, facts, grid) : null;
        return M.ControlsViewOf(new ControlsInput
        {
            State = s,
            Facts = facts,
            Presets = PresetsNow(grid),
            Fix = M.UserFixOf(host.User, grid),
            Verdict = verdict,
            Switching3d = switching3d,
            Recording = Recording(),
            Section = Cs(),
        });
    }

    /// <summary>The tool opened: its state exists, a placement is dropped, and the section shows again when the tool holds a line.</summary>
    public void Open()
    {
        var cur = host.Ui.Get().Slice;
        var next = cur is not null ? M.Reopened(cur) : M.InitialSliceToolState();
        if (!ReferenceEquals(next, cur)) WriteState(next);
        var c = Cs();
        if (!c.Enabled && M.HasStoredLine(c)) WriteLayers(c with { Enabled = true });
    }

    public void Close()
    {
        var cur = host.Ui.Get().Slice;
        if (cur is not null && !ReferenceEquals(M.Reopened(cur), cur)) WriteState(M.Reopened(cur));
    }

    public void StartPlacing(SliceEnd end) => Apply(M.StartPlacing(State(), end));
    public void CancelPlacing() => Apply(M.CancelPlacing(State()));

    public PlaceOutcome PlaceHere()
    {
        var s = State();
        var facts = Facts();
        var (step, verdict) = M.PlaceHere(s, s.Candidate ?? host.Crosshair(), Cs(), facts, host.Grid());
        Apply(step);
        return new(verdict, step.CrossSection is not null, step.CrossSection is not null && M.OwnLine(facts) is null);
    }

    public void Swap() => Apply(M.SwapEnds(State(), Cs(), Facts()));
    public void Keep() => Apply(M.KeepLine(State(), Cs(), Facts()));

    public void ClearRecording()
    {
        if (host.ClearRecording is null) return;
        host.ClearRecording();
        host.Announce(M.ClearSay);
    }

    public void TurnOff() => Apply(M.TurnOffSlice(State(), Cs(), (Recording()?.Count ?? 0) > 0));

    public void SetTab(SliceTab tab)
    {
        var s = State();
        var next = M.WithTab(s, tab);
        if (ReferenceEquals(next, s)) return;
        var say = M.TabSay(s, tab);
        WriteState(next);
        if (say is not null) host.Announce(say);
    }

    public void Preset(string id) => Apply(M.ChoosePreset(State(), Cs(), id, PresetsNow(host.Grid())[id]));

    public void SetField(string field)
    {
        if (M.FieldWrite(Cs(), field) is { } next) WriteLayers(next);
    }

    public void SetProbe(SliceProbePos? pos)
    {
        var next = M.WithProbe(State(), pos);
        if (!ReferenceEquals(next, host.Ui.Get().Slice)) WriteState(next);
    }

    public void SetShowCells(bool on)
    {
        var next = M.WithShowCells(State(), on);
        if (!ReferenceEquals(next, host.Ui.Get().Slice)) WriteState(next);
    }

    /// <summary>The line changed from outside the tool: the probe is cleared. Subscribed for the life of the simulation screen.</summary>
    public static Action WatchLineForProbe(Store<SliceUi> ui, Store<LayerState> layers) => layers.Subscribe((next, prev) =>
    {
        var cur = ui.Get().Slice;
        var s = M.ProbeAfterLineChange(cur, prev.CrossSection, next.CrossSection);
        if (!ReferenceEquals(s, cur)) ui.Set(u => u with { Slice = s });
    }, l => l.CrossSection);

    /// <summary>Back and Escape while the tool shows: a placement under way is dropped first. False when there was nothing to undo.</summary>
    public static bool BackFromAirTool(Store<SliceUi> ui)
    {
        var step = M.BackStep(ui.Get().Slice);
        if (step is null) return false;
        ui.Set(u => u with { Slice = step.State });
        return true;
    }
}
