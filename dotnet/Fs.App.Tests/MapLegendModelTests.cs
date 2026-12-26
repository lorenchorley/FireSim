// From src/ui/screens/sim/mapLegend.test.ts: which legend the map card shows. The words of each legend are the map's own.
using Fs.App.Screens.Sim;
using Fs.Map;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Fs.App.Tests;

[TestClass]
public sealed class MapLegendModelTests
{
    private static MapPanelContext Context(FakeLegendMap map, LayerState layers, string view = "orbit")
    {
        var prefs = new Prefs(new MemoryPreferenceStore());
        var scenario = Make.Scenario();
        scenario.Terrain = new Terrain // the legend of a heat map asks for the lowest and highest ground
        {
            Grid = Make.Grid, Elevation = [], SlopeDeg = [], AspectDeg = [], Dzdx = [], Dzdy = [], Tpi = [], Curvature = [], Landform = [],
            MinElevation = 0, MaxElevation = 1, Source = "test",
        };
        return new MapPanelContext
        {
            Scenario = scenario,
            Tz = "Australia/Sydney",
            Map = map,
            Layers = new Store<LayerState>(layers),
            Run = new Store<PanelRun>(new PanelRun { ViewMode = view }),
            Session = null!, // the legend does not ask the session
            Settings = new SettingsStore(prefs),
            Prefs = prefs,
        };
    }

    /// <summary>No heat map and no streaks: what a test turns on is all that can colour the map.</summary>
    private static LayerState Bare => new() { Wind = WindParticles.Off };

    private static LayerState Slice(LayerState s) => s with { CrossSection = new() { Enabled = true, Field = "along" } };

    private static async Task<string?> Title(FakeLegendMap map, LayerState layers, string view = "orbit") =>
        (await MapLegendModel.Current(Context(map, layers, view)))?.Title;

    /// <summary>
    /// What:  the card of a slice asks for the legend of the field that is drawn.
    /// Why:   the card would show the colours of another field.
    /// ELI18: The card explains the colours of the slice.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Current_ASliceWithAColouring_ShowsThatSliceLegend()
    {
        // Arrange
        var map = new FakeLegendMap { Colour = new("along", "prognostic") };

        // Act
        var title = await Title(map, Slice(Bare));

        // Assert
        Assert.AreEqual("slice along prognostic", title);
    }

    /// <summary>
    /// What:  with no field to draw yet, the card is the one of the section itself.
    /// Why:   the card would vanish before the first picture of the air.
    /// ELI18: Before the air exists, the card shows the usual colours.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Current_ASliceWithNoColouring_ShowsTheSectionLegend()
    {
        // Arrange
        var map = new FakeLegendMap();

        // Act
        var title = await Title(map, Slice(Bare));

        // Assert
        Assert.AreEqual("crossSection", title);
    }

    /// <summary>
    /// What:  the card of the wind arrows asks for the height that they show.
    /// Why:   the card would name another wind than the arrows.
    /// ELI18: The card says how high the wind is.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("fire", "windGlyphs near the ground")]
    [DataRow("100", "windGlyphs at 100 m")]
    [DataRow("1000", "windGlyphs at 1 km")]
    public async Task Current_WindArrows_NameTheirHeight(string height, string expected)
    {
        // Arrange
        var layers = Bare with { WindGlyphs = true, WindHeight = WindHeights.Value(height) };

        // Act
        var title = await Title(new FakeLegendMap(), layers);

        // Assert
        Assert.AreEqual(expected, title);
    }

    /// <summary>
    /// What:  a heat map comes first, then the coded trees, the slice, the arrows and the streaks.
    /// Why:   the card would explain colours that are under other colours.
    /// ELI18: The card explains the thing that you see on top.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(true, true, true, true, "heat slope")]
    [DataRow(false, true, true, true, "trees")]
    [DataRow(false, false, true, true, "slice along prognostic")]
    [DataRow(false, false, false, true, "windGlyphs at 100 m")]
    [DataRow(false, false, false, false, "wind surface")]
    public async Task Current_SeveralColourings_ShowTheOneOnTop(bool heat, bool trees, bool slice, bool arrows, string expected)
    {
        // Arrange
        var map = new FakeLegendMap { Trees = trees, Colour = new("along", "prognostic") };
        var layers = new LayerState { WindGlyphs = arrows, WindHeight = WindHeights.Value("100"), CanopyStyle = trees ? "coded" : "natural", Overlay = heat ? OverlayKind.Slope : OverlayKind.None };

        // Act
        var title = await Title(map, slice ? Slice(layers) : layers);

        // Assert
        Assert.AreEqual(expected, title);
    }

    /// <summary>
    /// What:  at eye level the arrows are not drawn, so they have no card. The other views have it.
    /// Why:   a card would explain arrows that are not on the screen.
    /// ELI18: When you stand on the ground, there are no arrows and no card.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("ground", false, null)]
    [DataRow("ground", true, "wind surface")]
    [DataRow("orbit", false, "windGlyphs at 100 m")]
    [DataRow("top", false, "windGlyphs at 100 m")]
    public async Task Current_WindArrows_HaveNoCardAtEyeLevel(string view, bool streaks, string? expected)
    {
        // Arrange
        var layers = Bare with { WindGlyphs = true, WindHeight = WindHeights.Value("100"), Wind = streaks ? WindParticles.Surface : WindParticles.Off };

        // Act
        var title = await Title(new FakeLegendMap(), layers, view);

        // Assert
        Assert.AreEqual(expected, title);
    }

    /// <summary>
    /// What:  nothing on the map that has colours gives no card.
    /// Why:   an empty card would cover a part of the map.
    /// ELI18: With nothing to explain, there is no card.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Current_NothingColoured_IsNone()
    {
        // Arrange
        // Act
        var title = await Title(new FakeLegendMap(), Bare);

        // Assert
        Assert.IsNull(title);
    }

    /// <summary>
    /// What:  a map with no legend for the arrows keeps the legend of the streaks.
    /// Why:   the card of the streaks would be lost with an older map module.
    /// ELI18: If the map cannot explain the arrows, it explains the streaks.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Current_AMapWithNoArrowLegend_ShowsTheStreaks()
    {
        // Arrange
        var map = new FakeLegendMap { Glyphs = false };

        // Act
        var title = await Title(map, new LayerState { WindGlyphs = true });

        // Assert
        Assert.AreEqual("wind surface", title);
    }

    /// <summary>
    /// What:  the 2-D map, which has no legend of its own for wind, shows no card.
    /// Why:   the card would explain colours that the 2-D map does not draw.
    /// ELI18: The flat map has no wind colours, so it has no wind card.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Current_The2DMap_HasNoWindCard()
    {
        // Arrange
        var map = new FakeLegendMap { ThreeD = false };

        // Act
        var title = await Title(map, new LayerState { WindGlyphs = true });

        // Assert
        Assert.IsNull(title);
    }

    private sealed class FakeLegendMap : IPanelMap
    {

        public bool ThreeD = true, Glyphs = true, Trees;
        public SectionColour? Colour;

        private static ExternalLegend Named(string title) => new(title, "km/h", "continuous", []);

        public ValueTask<SectionColour?> SectionColour(string? chosen) => new(Colour);
        public ValueTask<ExternalLegend?> CanopyLegend() => new(Trees ? Named("trees") : null);
        public ValueTask<ExternalLegend?> OverlayLegend(string overlay, LegendRequest request) => new(Named($"heat {overlay}"));
        public ValueTask<ExternalLegend?> SceneLegend(string name, string? a = null, string? b = null) =>
            new(!ThreeD || (name == "windGlyphs" && !Glyphs) ? null : Named(string.Join(' ', new[] { name, a, b }.Where(x => x is not null))));

        public event Action? SliceChanged { add { } remove { } }

        public ValueTask<PanelFacts> Facts() => throw new NotSupportedException();
        public ValueTask SetLayers(LayerChange patch) => throw new NotSupportedException();
        public ValueTask SetPlainGround(bool on) => throw new NotSupportedException();
        public ValueTask SetNightLook(string look) => throw new NotSupportedException();
        public ValueTask ViewSection() => throw new NotSupportedException();
        public ValueTask<SliceUpdateInfo?> Slice() => throw new NotSupportedException();
        public ValueTask<IJSObjectReference> MountAirSlice<T>(ElementReference root, ElementReference body, ElementReference controls, AirSliceOptions options, DotNetObjectReference<T> target)
            where T : class => throw new NotSupportedException();
        public ValueTask<IJSObjectReference> SliceMarkLayer(ElementReference anchor) => throw new NotSupportedException();
        public ValueTask<IJSObjectReference> WatchGlyphStats<T>(ElementReference element, int ms, DotNetObjectReference<T> target, bool ofScreen = false)
            where T : class => throw new NotSupportedException();
        public ValueTask<SliceRecordingStatus?> Recording() => throw new NotSupportedException();
        public ValueTask ClearRecording() => throw new NotSupportedException();
        public ValueTask<bool> HasFire() => throw new NotSupportedException();
        public ValueTask<SliceWords> SliceWords() => throw new NotSupportedException();
        public ValueTask<SectionState> SectionState(CrossSection section) => throw new NotSupportedException();
        public ValueTask<LayerCatalogData> Catalog(CatalogFacts facts) => throw new NotSupportedException();
        public ValueTask<IReadOnlyList<PlacesLegendEntry>> PlacesLegend(string layerId) => throw new NotSupportedException();
        public ValueTask<ExternalLegend> TreeLegend(string code) => throw new NotSupportedException();
        public ValueTask<double[]?[]> Project(IReadOnlyList<SlicePoint> points) => throw new NotSupportedException();
        public ValueTask<SlicePoint?> Crosshair() => throw new NotSupportedException();
    }
}
