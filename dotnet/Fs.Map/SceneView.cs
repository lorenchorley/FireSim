// The C# side of the map: the operations of SceneViewApi (src/render/api.ts), sent to bridge/bridge.ts.
// Scenarios, fuel maps and snapshots cross as one binary frame (src/sim/remote/codec.ts); never one call per frame drawn.
using System.Text.Json;
using Microsoft.JSInterop;

namespace Fs.Map;

public sealed class SceneView : IAsyncDisposable
{
    private readonly IJSObjectReference _module;
    private readonly IJSObjectReference _map;
    private readonly Events _events;
    private readonly DotNetObjectReference<Events> _self;
    private Task<AirView>? _air;
    private Task<CliffView>? _cliffs;
    private bool _disposed;

    private SceneView(IJSObjectReference module, IJSObjectReference map, Events events, DotNetObjectReference<Events> self, string kind)
    {
        (_module, _map, _events, _self, Kind) = (module, map, events, self, kind);
    }

    /// <summary>"3d" or "2d": the 2-D map is also the fallback when WebGL is not there.</summary>
    public string Kind { get; }

    /// <summary>The JavaScript map, for a collocated module (taps, measuring, drawing) and the calls of bridge/panels.ts.</summary>
    public IJSObjectReference Handle => _map;

    public event Action<MapTap>? Tapped { add => _events.Tapped += value; remove => _events.Tapped -= value; }

    /// <summary>The air slice changed: its description, without the big arrays.</summary>
    public event Action<JsonElement>? SliceChanged { add => _events.Slice += value; remove => _events.Slice -= value; }

    /// <summary>Where the bundle is served from.</summary>
    public const string Module = "./_content/Fs.Map/dist/bridge.js";

    public static async Task<SceneView> Create(IJSRuntime js, object containerElement, MapOptions options)
    {
        var module = await js.InvokeAsync<IJSObjectReference>("import", Module);
        var events = new Events();
        var self = DotNetObjectReference.Create(events);
        var map = await module.InvokeAsync<IJSObjectReference>("createMap", containerElement, options, self);
        var kind = await map.InvokeAsync<string>("kind");
        return new SceneView(module, map, events, self, kind);
    }

    /// <summary>frame: { scenario, demoSiteId? }. Returns the photo's attribution, null without a photo.</summary>
    public ValueTask<string?> SetScenario(byte[] frame) => _map.InvokeAsync<string?>("setScenario", frame);
    public ValueTask RefreshFuel(byte[] frame) => _map.InvokeVoidAsync("refreshFuel", frame);
    public ValueTask Update(byte[] frame) => _map.InvokeVoidAsync("update", frame);

    /// <summary>The Air slice recorder. frame: { time, atmosphere, fire: { grid }, stats: { weather } } of one picture of the engine.</summary>
    public ValueTask RecordSlice(byte[] frame) => _map.InvokeVoidAsync("recordSlice", frame);
    public ValueTask TruncateSliceRecording(double time) => _map.InvokeVoidAsync("truncateSliceRecording", time);
    public ValueTask ClearSliceRecording() => _map.InvokeVoidAsync("clearSliceRecording");
    public ValueTask SetSliceRecordingBudget(double historyBytes) => _map.InvokeVoidAsync("setSliceRecordingBudget", historyBytes);

    /// <summary>A partial LayerState of src/render/layers.ts, for example new { overlay = "slope" }.</summary>
    public ValueTask SetLayers(object partial) => _map.InvokeVoidAsync("setLayers", partial);
    /// <summary>frame: { ignitions, spots }.</summary>
    public ValueTask SetIgnitions(byte[] frame) => _map.InvokeVoidAsync("setIgnitions", frame);
    /// <summary>frame: { insights }.</summary>
    public ValueTask SetInsights(byte[] frame) => _map.InvokeVoidAsync("setInsights", frame);
    public ValueTask SetContext(byte[] frame) => _map.InvokeVoidAsync("setContext", frame);
    /// <summary>frame: { insight }, the insight left out to clear.</summary>
    public ValueTask FocusInsight(byte[] frame, bool fly) => _map.InvokeVoidAsync("focusInsight", frame, fly);
    public ValueTask<double[]?> PickGround(double clientX, double clientY) => _map.InvokeAsync<double[]?>("pickGround", clientX, clientY);
    public ValueTask<double[]?> ProjectToScreen(double x, double y) => _map.InvokeAsync<double[]?>("projectToScreen", x, y);
    public ValueTask FlyTo(double x, double y, double? distance = null) => _map.InvokeVoidAsync("flyTo", x, y, distance);

    /// <summary>"orbit", "top" or "ground".</summary>
    public ValueTask SetViewMode(string mode) => _map.InvokeVoidAsync("setViewMode", mode);
    public ValueTask SetUserLocation(double x, double y, double? heading = null) => _map.InvokeVoidAsync("setUserLocation", x, y, heading);
    public ValueTask SetViewInsets(ViewInsets insets) => _map.InvokeVoidAsync("setViewInsets", insets);
    public ValueTask ZoomBy(double factor) => _map.InvokeVoidAsync("zoomBy", factor);
    public ValueTask<double> Heading() => _map.InvokeAsync<double>("heading");
    public ValueTask SetHeading(double deg) => _map.InvokeVoidAsync("setHeading", deg);
    public ValueTask<CameraState> CameraState() => _map.InvokeAsync<CameraState>("cameraState");
    public ValueTask<bool> Gliding() => _map.InvokeAsync<bool>("gliding");
    public ValueTask SetBrushPreview(BrushPreview? brush) => _map.InvokeVoidAsync("setBrushPreview", brush);
    public ValueTask SetInteractionEnabled(bool enabled) => _map.InvokeVoidAsync("setInteractionEnabled", enabled);
    public ValueTask<JsonElement?> CanopyLegend() => _map.InvokeAsync<JsonElement?>("canopyLegend");
    public ValueTask SetPlainGround(bool on) => _map.InvokeVoidAsync("setPlainGround", on);
    public ValueTask<bool?> PlainGround() => _map.InvokeAsync<bool?>("plainGround");
    public ValueTask<bool> HasImagery() => _map.InvokeAsync<bool>("hasImagery");

    /// <summary>"realistic", "brighter" or "daylight".</summary>
    public ValueTask SetNightLook(string look) => _map.InvokeVoidAsync("setNightLook", look);
    public ValueTask<string?> NightLook() => _map.InvokeAsync<string?>("nightLook");
    public ValueTask<string?> RenderQuality() => _map.InvokeAsync<string?>("renderQuality");
    public ValueTask<JsonElement?> QualityInfo() => _map.InvokeAsync<JsonElement?>("qualityInfo");
    public ValueTask<JsonElement?> FrameStats() => _map.InvokeAsync<JsonElement?>("frameStats");
    public ValueTask<JsonElement?> TerrainStats() => _map.InvokeAsync<JsonElement?>("terrainStats");
    public ValueTask<JsonElement?> WindGlyphStats() => _map.InvokeAsync<JsonElement?>("windGlyphStats");
    public ValueTask<JsonElement?> OverlayStats() => _map.InvokeAsync<JsonElement?>("overlayStats");
    public ValueTask<MapMarker?> PickMarker(double clientX, double clientY) => _map.InvokeAsync<MapMarker?>("pickMarker", clientX, clientY);
    public ValueTask<MapStats> Stats() => _map.InvokeAsync<MapStats>("stats");
    public ValueTask ViewSection(bool animate = true) => _map.InvokeVoidAsync("viewSection", animate);
    public ValueTask SetCovered(bool covered) => _map.InvokeVoidAsync("setCovered", covered);
    public ValueTask Resize() => _map.InvokeVoidAsync("resize");

    /// <summary>Switches these looks on and all others off. Returns those that are on: an unknown look, or one that is not built, is left out.</summary>
    public ValueTask<string[]> SetLooks(IEnumerable<string> ids) => _map.InvokeAsync<string[]>("setLooks", (object)MapLooks.Clean(ids));
    /// <summary>Null until the first look is switched on.</summary>
    public ValueTask<LookStats?> LookStats() => _map.InvokeAsync<LookStats?>("lookStats");
    /// <summary>The cost of each look alone and of all together. Takes some seconds, and the picture changes meanwhile.</summary>
    public ValueTask<LookCost[]> MeasureLooks(int frames = 40) => _map.InvokeAsync<LookCost[]>("measureLooks", TimeSpan.FromMinutes(5), frames);
    /// <summary>The cost of these sets of looks, one answer for each, at one level of detail (0 is the finest). Each set takes about maxMs at most, once it is ready.
    /// Empty when the graphics chip cannot draw looks, or after <see cref="StopMeasuring"/>.</summary>
    public ValueTask<LookCost[]> MeasureLooks(IReadOnlyList<string[]> sets, int detail, int maxMs, int frames = 40) =>
        _map.InvokeAsync<LookCost[]>("measureLooks", TimeSpan.FromMinutes(15), frames, sets, detail, maxMs);
    /// <summary>The time of one frame at each sharpness, ms long each. Needs a map that was made with a <see cref="MapPicture"/>.</summary>
    public ValueTask<PictureCost[]> TestPicture(double[] sharpness, int ms) => _map.InvokeAsync<PictureCost[]>("testPicture", TimeSpan.FromMinutes(5), sharpness, ms);
    /// <summary>Ends a measurement now.</summary>
    public ValueTask StopMeasuring() => _map.InvokeVoidAsync("stopMeasuring");
    /// <summary>How the map draws from now on.</summary>
    public ValueTask SetPicture(MapPicture picture) => _map.InvokeVoidAsync("setPicture", picture);
    /// <summary>The name of the graphics chip, null on the 2-D map or when the browser hides it.</summary>
    public ValueTask<string?> GraphicsChip() => _map.InvokeAsync<string?>("graphicsChip");

    /// <summary>The map was slow and drew with less: "detail", "sharpness", or "tooSlow" when nothing is left to lower.</summary>
    public event Action<string>? PictureLowered { add => _events.Lowered += value; remove => _events.Lowered -= value; }

    /// <summary>How many sets of looks are measured, and of how many.</summary>
    public event Action<int, int>? Measured { add => _events.Measured += value; remove => _events.Measured -= value; }

    /// <summary>A small north-up picture of one heat map of the current scenario, drawn into an element (datasetViz).</summary>
    public ValueTask<bool> HeatPreview(object hostElement, string overlay, string title) => _map.InvokeAsync<bool>("heatPreview", hostElement, overlay, title);

    /// <summary>The weather chart (src/ui/screens/sim/weatherChart.ts). frame: its ChartInput.</summary>
    public async Task<IJSObjectReference> WeatherChart(object canvasElement, byte[] frame) => await _module.InvokeAsync<IJSObjectReference>("weatherChart", canvasElement, frame);

    /// <summary>The air views, the difference of two runs and the playback of a stored run, made on first use.</summary>
    public Task<AirView> Air() => _air ??= AirView.Create(_map);

    /// <summary>The cliff surface from a photo, made on first use.</summary>
    public Task<CliffView> Cliffs() => _cliffs ??= CliffView.Create(_map);

    /// <summary>The section averaged along the fire front. frame: a SectionFrame of bridge/air/sectionDraw.ts.</summary>
    public ValueTask FrontSection(object canvasElement, byte[] frame) => _module.InvokeVoidAsync("frontSection", canvasElement, frame);

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (_air is not null) await (await _air).DisposeAsync();
            if (_cliffs is not null) await (await _cliffs).DisposeAsync();
            // The page does these in order. The references are given back whatever becomes of the first call: a page that still
            // holds one keeps the whole map, its ground and its last picture.
            await Task.WhenAll(_map.InvokeVoidAsync("dispose").AsTask(), _map.DisposeAsync().AsTask(), _module.DisposeAsync().AsTask());
        }
        catch (Exception e) when (e is JSDisconnectedException or OperationCanceledException)
        {
            // The page is gone, and the map with it; or it is busy and does the calls later.
        }

        _self.Dispose();
    }

    /// <summary>What the bridge calls back.</summary>
    public sealed class Events
    {
        public event Action<MapTap>? Tapped;
        public event Action<JsonElement>? Slice;
        public event Action<string>? Lowered;
        public event Action<int, int>? Measured;

        [JSInvokable]
        public void OnTap(double clientX, double clientY, double[]? ground) => Tapped?.Invoke(new MapTap(clientX, clientY, ground));

        [JSInvokable]
        public void OnSlice(JsonElement update) => Slice?.Invoke(update);

        [JSInvokable]
        public void OnPictureLowered(string what) => Lowered?.Invoke(what);

        [JSInvokable]
        public void OnMeasured(int done, int of) => Measured?.Invoke(done, of);
    }
}
