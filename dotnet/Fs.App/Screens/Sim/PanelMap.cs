// The calls of the panels on the map: SceneView and bridge/panels.ts.
using System.Text.Json;
using Fs.Map;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Fs.App.Screens.Sim;

/// <summary>What the map can do. A field that is null: the view does not offer it (the 2-D map).</summary>
public sealed record PanelFacts
{
    public bool Has3d { get; init; }
    public bool HasGlyphs { get; init; }
    public bool? HasImagery { get; init; }
    public bool? PlainGround { get; init; }
    public string? NightLook { get; init; }
    public string? RenderQuality { get; init; }
    public bool CanViewSection { get; init; }
}

/// <summary>Units: "kmh" or "ms". Side: the Side view tab is shown.</summary>
public sealed record AirSliceOptions
{
    public double StartMs { get; init; }
    public string Tz { get; init; } = "";
    public string Units { get; init; } = "kmh";
    public string Field { get; init; } = "speed";
    public bool ShowCells { get; init; }
    public SliceProbePos? Probe { get; init; }
    public double Exaggeration { get; init; } = 1;
    public bool Side { get; init; } = true;
}

public sealed record SliceField(string Id, string Label);

public sealed record SliceWords
{
    public IReadOnlyList<SliceField> Fields { get; init; } = [];
    public string Use3dLabel { get; init; } = "";
    public string SwitchingNote { get; init; } = "";
    public string SwitchingAnnouncement { get; init; } = "";
    public string DiagnosedSection { get; init; } = "";
    public string DiagnosedStreaks { get; init; } = "";
}

public sealed record SectionState
{
    public string Field { get; init; } = "speed";
    public Dictionary<string, SliceFieldStatus> Fields { get; init; } = [];
    public bool Diagnosed { get; init; }
    public double Azimuth { get; init; }
    public double[] Centre { get; init; } = [0, 0];
}

public sealed record SectionColour(string Field, string Kind);

public sealed record PlacesLegendEntry(string Label, string Colour, string? Outline, string Swatch, double? Opacity);

public interface IPanelMap
{
    ValueTask<PanelFacts> Facts();
    ValueTask SetLayers(LayerChange patch);
    ValueTask SetPlainGround(bool on);
    ValueTask SetNightLook(string look);
    ValueTask ViewSection();
    ValueTask<SliceUpdateInfo?> Slice();
    /// <summary>The side view inside body, around the controls element; events come to target. See bridge/panels.ts mountAirSlice.</summary>
    ValueTask<IJSObjectReference> MountAirSlice<T>(ElementReference root, ElementReference body, ElementReference controls, AirSliceOptions options, DotNetObjectReference<T> target)
        where T : class;
    /// <summary>The marks of the slice over the map, on the screen anchor is in: "set" (marks), "dispose".</summary>
    ValueTask<IJSObjectReference> SliceMarkLayer(ElementReference anchor);
    /// <summary>Calls target's OnGlyphStats when the arrows' statistics change, while element (ofScreen: its screen) is in view; "dispose" stops it.</summary>
    ValueTask<IJSObjectReference> WatchGlyphStats<T>(ElementReference element, int ms, DotNetObjectReference<T> target, bool ofScreen = false) where T : class;
    /// <summary>The map computed a new slice.</summary>
    event Action? SliceChanged;
    ValueTask<SliceRecordingStatus?> Recording();
    ValueTask ClearRecording();
    ValueTask<bool> HasFire();
    ValueTask<SliceWords> SliceWords();
    ValueTask<SectionState> SectionState(CrossSection section);
    ValueTask<SectionColour?> SectionColour(string? chosen);
    ValueTask<LayerCatalogData> Catalog(CatalogFacts facts);
    ValueTask<IReadOnlyList<PlacesLegendEntry>> PlacesLegend(string layerId);
    ValueTask<ExternalLegend?> OverlayLegend(string overlay, LegendRequest request);
    /// <summary>name: "crossSection", "slice" (field, kind), "wind" (mode) or "windGlyphs" (height words). Null on the 2-D map.</summary>
    ValueTask<ExternalLegend?> SceneLegend(string name, string? a = null, string? b = null);
    /// <summary>The 3-D view's own legend of the coded trees, or null.</summary>
    ValueTask<ExternalLegend?> CanopyLegend();
    /// <summary>What colours the coded trees: the view's legend when it has one, else the code's table.</summary>
    ValueTask<ExternalLegend> TreeLegend(string code);
    ValueTask<double[]?[]> Project(IReadOnlyList<SlicePoint> points);
    /// <summary>The ground under the screen crosshair (the middle of the visible map), or null over the sky.</summary>
    ValueTask<SlicePoint?> Crosshair();
}

/// <summary>IPanelMap over the Three.js view. crosshair: the screen's own pick (it knows where its crosshair is).</summary>
public sealed class ScenePanelMap : IPanelMap, IDisposable
{
    private readonly SceneView _view;
    private readonly Func<ValueTask<SlicePoint?>> _crosshair;

    public ScenePanelMap(SceneView view, Func<ValueTask<SlicePoint?>> crosshair)
    {
        _view = view;
        _crosshair = crosshair;
        _view.SliceChanged += OnSlice;
    }

    public SceneView View => _view;

    public event Action? SliceChanged;

    private void OnSlice(JsonElement _) => SliceChanged?.Invoke();

    public void Dispose() => _view.SliceChanged -= OnSlice;

    private IJSObjectReference Map => _view.Handle;

    public ValueTask<PanelFacts> Facts() => Map.InvokeAsync<PanelFacts>("panelFacts");
    public ValueTask SetLayers(LayerChange patch) => _view.SetLayers(Json(patch));
    public ValueTask SetPlainGround(bool on) => _view.SetPlainGround(on);
    public ValueTask SetNightLook(string look) => _view.SetNightLook(look);
    public ValueTask ViewSection() => _view.ViewSection();
    public ValueTask<SliceUpdateInfo?> Slice() => Map.InvokeAsync<SliceUpdateInfo?>("sliceInfo");
    public ValueTask<IJSObjectReference> MountAirSlice<T>(ElementReference root, ElementReference body, ElementReference controls, AirSliceOptions options, DotNetObjectReference<T> target)
        where T : class => Map.InvokeAsync<IJSObjectReference>("mountAirSlice", root, body, controls, options, target);
    public ValueTask<IJSObjectReference> SliceMarkLayer(ElementReference anchor) => Map.InvokeAsync<IJSObjectReference>("sliceMarkLayer", anchor);
    public ValueTask<IJSObjectReference> WatchGlyphStats<T>(ElementReference element, int ms, DotNetObjectReference<T> target, bool ofScreen = false) where T : class =>
        Map.InvokeAsync<IJSObjectReference>("watchGlyphStats", element, ms, target, ofScreen);
    public ValueTask<SliceRecordingStatus?> Recording() => Map.InvokeAsync<SliceRecordingStatus?>("recordingStatus");
    public ValueTask ClearRecording() => Map.InvokeVoidAsync("clearRecording");
    public ValueTask<bool> HasFire() => Map.InvokeAsync<bool>("hasFire");
    public ValueTask<SliceWords> SliceWords() => Map.InvokeAsync<SliceWords>("sliceWords");
    public ValueTask<SectionState> SectionState(CrossSection section) => Map.InvokeAsync<SectionState>("sectionState", section.ToWire());
    public ValueTask<SectionColour?> SectionColour(string? chosen) => Map.InvokeAsync<SectionColour?>("sectionColour", chosen);
    public ValueTask<LayerCatalogData> Catalog(CatalogFacts facts) => Map.InvokeAsync<LayerCatalogData>("layerCatalog", facts);
    public ValueTask<IReadOnlyList<PlacesLegendEntry>> PlacesLegend(string layerId) => Map.InvokeAsync<IReadOnlyList<PlacesLegendEntry>>("placesLegend", layerId);
    public ValueTask<ExternalLegend?> OverlayLegend(string overlay, LegendRequest request) => Map.InvokeAsync<ExternalLegend?>("overlayLegend", overlay, request);
    public ValueTask<ExternalLegend?> SceneLegend(string name, string? a = null, string? b = null) => Map.InvokeAsync<ExternalLegend?>("sceneLegend", name, a, b);
    public async ValueTask<ExternalLegend?> CanopyLegend() =>
        await _view.CanopyLegend() is { ValueKind: JsonValueKind.Object } e ? e.Deserialize<ExternalLegend>(JsonSerializerOptions.Web) : null;
    public ValueTask<ExternalLegend> TreeLegend(string code) => Map.InvokeAsync<ExternalLegend>("treeLegend", code);
    public ValueTask<double[]?[]> Project(IReadOnlyList<SlicePoint> points) => Map.InvokeAsync<double[]?[]>("project", (object)points.Select(p => p.ToArray()).ToArray());
    public ValueTask<SlicePoint?> Crosshair() => _crosshair();

    /// <summary>The patch as JSON with the nulls left out: the map merges what it is given.</summary>
    private static JsonElement Json(LayerChange patch) => JsonSerializer.SerializeToElement(patch, Prefs.Json);
}
