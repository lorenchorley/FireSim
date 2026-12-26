// The glue between the run and the air, layers and wind panels (SimPanels.cs). The TypeScript application has no such
// seam: the panels use SimContext itself.
using Fs.App.Screens.Sim;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Fs.App.Tests;

[TestClass]
public class SimPanelsTests
{
    private readonly ManualFrames _frames = new();
    private readonly FakeView _view = new();
    private readonly Store<UiState> _ui = new(new UiState());
    private readonly Store<LayerState> _layers = new(new LayerState());
    private readonly FakeHost _host = new();
    private int _redraws;

    private async Task<(FakeEngine E, SimSession S)> Start()
    {
        var e = new FakeEngine { Duration = 7200 };
        var s = new SimSession(Make.Scenario(), e, _view, _frames, new SimSessionOptions { MaxBytes = 1e9 });
        await s.Start();
        return (e, s);
    }

    private SimPanels Panels(SimSession session, IPanelMap? map = null)
    {
        var prefs = new Prefs(new MemoryPreferenceStore());
        var sim = new SimContext
        {
            Scenario = session.Scenario,
            Session = session,
            View = null!, // the map is the IPanelMap given to the panels
            Frames = null!,
            Layers = _layers,
            Settings = new SettingsStore(prefs),
            Ui = _ui,
            Host = _host,
            Popovers = new Popovers(_ => Task.CompletedTask),
            PickCrosshair = () => Task.FromResult<(double X, double Y)?>(null),
            Focus = _ => Task.CompletedTask,
        };
        return new SimPanels(sim, map ?? new FakeMap(), prefs, () => _redraws++);
    }

    private void OpenAir() => _ui.Set(u => u with { PanelOpen = true, Tool = ToolId.Air });

    private static void Place(SimPanels panels) => panels.Context.Slice.Set(_ => new SliceUi(new SliceToolState { Placing = SliceEnd.A }));

    /// <summary>
    /// What:  the wind direction the dial reads, with no change made.
    /// Why:   the dial would open at a direction that the wind does not have.
    /// ELI18: With no change, the direction is the direction of the forecast.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task WindDirectionAt_WithNoChange_IsTheForecastDirection()
    {
        // Arrange
        var (_, s) = await Start();
        var session = new SimPanelSession(s);

        // Act
        var dir = session.WindDirectionAt(600);

        // Assert
        Assert.AreEqual(315, dir);
    }

    /// <summary>
    /// What:  the wind direction after the person changed it.
    /// Why:   the panel would say the old direction after Apply.
    /// ELI18: After a change, the direction is the new one.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task WindDirectionAt_AfterAChange_IsTheNewDirection()
    {
        // Arrange
        var (_, s) = await Start();
        var session = new SimPanelSession(s);
        session.SetWindDirection("w1", 90, 0);

        // Act
        var dir = session.WindDirectionAt(7000);

        // Assert
        Assert.AreEqual(90, dir);
    }

    /// <summary>
    /// What:  a change of the wind direction.
    /// Why:   Apply would do nothing to the run.
    /// ELI18: The engine receives the change.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task SetWindDirection_BeforeTheEnd_GivesTheChangeToTheEngine()
    {
        // Arrange
        var (e, s) = await Start();
        var session = new SimPanelSession(s);

        // Act
        session.SetWindDirection("w1", 90, 0);

        // Assert
        Assert.AreEqual("w1", e.Calls.Where(c => c.Name == "edit").Select(c => ((ScenarioEdit)c.Args[0]).Id).Single());
    }

    /// <summary>
    /// What:  the removal of one change of the wind.
    /// Why:   the change would stay in the run after its Remove button.
    /// ELI18: Remove takes the change out of the engine.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task RemoveWindDirection_OfAChange_TakesItOutOfTheEngine()
    {
        // Arrange
        var (e, s) = await Start();
        var session = new SimPanelSession(s);
        session.SetWindDirection("w1", 90, 0);

        // Act
        session.RemoveWindDirection("w1");

        // Assert
        Assert.AreEqual("w1", e.Calls.Where(c => c.Name == "removeEdit").Select(c => (string)c.Args[0]).Single());
    }

    /// <summary>
    /// What:  "Back to forecast" with two changes.
    /// Why:   the screen reader would hear a wrong count, or changes would stay.
    /// ELI18: All wind changes go away. The answer is their number.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task BackToForecast_WithTwoChanges_IsTwo()
    {
        // Arrange
        var (_, s) = await Start();
        var session = new SimPanelSession(s);
        session.SetWindDirection("w1", 90, 0);
        session.SetWindDirection("w2", 180, 3600);

        // Act
        var removed = session.BackToForecast();

        // Assert
        Assert.AreEqual(2, removed);
    }

    /// <summary>
    /// What:  the removal of any other edit.
    /// Why:   the "Remove" of a wind reading would do nothing.
    /// ELI18: Remove takes the edit out of the engine.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task RemoveEdit_Always_TakesItOutOfTheEngine()
    {
        // Arrange
        var (e, s) = await Start();
        var session = new SimPanelSession(s);

        // Act
        session.RemoveEdit("reading-1");

        // Assert
        Assert.AreEqual("reading-1", e.Calls.Where(c => c.Name == "removeEdit").Select(c => (string)c.Args[0]).Single());
    }

    /// <summary>
    /// What:  the button that asks for the 3-D atmosphere.
    /// Why:   the button would say that it switches, and nothing would change.
    /// ELI18: The engine gets the request for the standard quality.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Use3dAtmosphere_Always_AsksTheEngineForTheStandardQuality()
    {
        // Arrange
        var (e, s) = await Start();
        var session = new SimPanelSession(s);

        // Act
        session.Use3dAtmosphere();

        // Assert
        Assert.AreEqual(QualityTier.Standard, e.Calls.Where(c => c.Name == "setQuality").Select(c => (QualityTier)c.Args[0]).Single());
    }

    /// <summary>
    /// What:  the run values that the panels read, when the feed starts.
    /// Why:   a panel opened before the first change would read an empty run.
    /// ELI18: The panels get the values at once.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Start_OfTheFeed_CopiesTheRunAtOnce()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        var run = new Store<PanelRun>(new PanelRun());

        // Act
        PanelRunFeed.Start(s, _ui, run);

        // Assert
        Assert.AreEqual(600, run.Get().HeadTime);
    }

    /// <summary>
    /// What:  a jump on the timeline.
    /// Why:   the legend and the arrows would stay at the old time.
    /// ELI18: When the clock moves, the panels get the new time.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Start_WhenTheClockMoves_CopiesTheViewTime()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        var run = new Store<PanelRun>(new PanelRun());
        PanelRunFeed.Start(s, _ui, run);

        // Act
        s.Seek(120);

        // Assert
        Assert.AreEqual(120, run.Get().ViewTime);
    }

    /// <summary>
    /// What:  a change of the camera mode.
    /// Why:   the arrows' chip would stay at eye level, where no arrows are drawn.
    /// ELI18: The panels know the camera mode.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Start_WhenTheCameraModeChanges_CopiesIt()
    {
        // Arrange
        var (_, s) = await Start();
        var run = new Store<PanelRun>(new PanelRun());
        PanelRunFeed.Start(s, _ui, run);

        // Act
        _ui.Set(u => u with { ViewMode = "ground" });

        // Assert
        Assert.AreEqual("ground", run.Get().ViewMode);
    }

    /// <summary>
    /// What:  the list of edits when only the clock moves.
    /// Why:   the wind panel would draw its list again at every step, and a button under the finger would move.
    /// ELI18: The list stays the same object while the edits do not change.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Start_WhenOnlyTheClockMoves_KeepsTheSameEditList()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        var run = new Store<PanelRun>(new PanelRun());
        PanelRunFeed.Start(s, _ui, run);
        var before = run.Get().Edits;

        // Act
        s.Seek(120);

        // Assert
        Assert.AreSame(before, run.Get().Edits);
    }

    /// <summary>
    /// What:  the feed after it is stopped.
    /// Why:   a screen that was left would still receive every step of the run.
    /// ELI18: After stop, the values do not change.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Start_AfterTheStop_CopiesNothing()
    {
        // Arrange
        var (e, s) = await Start();
        e.History(600);
        s.Seek(300);
        var run = new Store<PanelRun>(new PanelRun());
        var stop = PanelRunFeed.Start(s, _ui, run);

        // Act
        stop();
        s.Seek(120);

        // Assert
        Assert.AreEqual(300, run.Get().ViewTime);
    }

    /// <summary>
    /// What:  the crosshair while an end of the line is placed.
    /// Why:   "Place here" would use a point that the person cannot see.
    /// ELI18: The crosshair shows while you put an end of the line.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task WantsCrosshair_WhilePlacingWithTheAirPanelOpen_IsTrue()
    {
        // Arrange
        var (_, s) = await Start();
        using var panels = Panels(s);
        OpenAir();

        // Act
        Place(panels);

        // Assert
        Assert.IsTrue(panels.WantsCrosshair);
    }

    /// <summary>
    /// What:  the crosshair when the air panel does not show.
    /// Why:   a crosshair would stay over the map after the tool is closed.
    /// ELI18: With the panel closed, or another tool, there is no crosshair.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(false, ToolId.Air)]
    [DataRow(true, ToolId.Layers)]
    public async Task WantsCrosshair_WithoutTheAirPanel_IsFalse(bool open, ToolId tool)
    {
        // Arrange
        var (_, s) = await Start();
        using var panels = Panels(s);
        _ui.Set(u => u with { PanelOpen = open, Tool = tool });

        // Act
        Place(panels);

        // Assert
        Assert.IsFalse(panels.WantsCrosshair);
    }

    /// <summary>
    /// What:  the start of a placement.
    /// Why:   the screen would not draw its crosshair until something else changed.
    /// ELI18: The screen is told to draw again.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task WantsCrosshair_WhenAPlacementStarts_AsksForARedraw()
    {
        // Arrange
        var (_, s) = await Start();
        using var panels = Panels(s);

        // Act
        Place(panels);

        // Assert
        Assert.AreEqual(1, _redraws);
    }

    /// <summary>
    /// What:  Back while an end of the line is placed.
    /// Why:   Back would close the whole tool and lose the line that is drawn.
    /// ELI18: The first Back stops only the placement.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Back_WhilePlacing_DropsThePlacement()
    {
        // Arrange
        var (_, s) = await Start();
        using var panels = Panels(s);
        OpenAir();
        Place(panels);

        // Act
        var used = panels.Back();

        // Assert
        Assert.IsTrue(used);
    }

    /// <summary>
    /// What:  Back with another tool open while a placement was left under way.
    /// Why:   the first press of Back would seem to do nothing.
    /// ELI18: Back belongs to the air tool only while the air tool shows.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Back_WithAnotherTool_LeavesThePressToTheScreen()
    {
        // Arrange
        var (_, s) = await Start();
        using var panels = Panels(s);
        _ui.Set(u => u with { PanelOpen = true, Tool = ToolId.Layers });
        Place(panels);

        // Act
        var used = panels.Back();

        // Assert
        Assert.IsFalse(used);
    }

    /// <summary>
    /// What:  a panel that asks for a camera mode.
    /// Why:   the view menu would show a mode that the camera does not have.
    /// ELI18: The screen learns the new camera mode.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Context_SetViewMode_ChangesTheModeOfTheScreen()
    {
        // Arrange
        var (_, s) = await Start();
        using var panels = Panels(s);
        _ui.Set(u => u with { ViewMode = "ground" });

        // Act
        panels.Context.SetViewMode("orbit");

        // Assert
        Assert.AreEqual("orbit", _ui.Get().ViewMode);
    }

    /// <summary>
    /// What:  a panel that opens a data set.
    /// Why:   the link from a layer to its data set would do nothing.
    /// ELI18: The app opens the data set that the panel names.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Context_OpenDatasets_AsksTheAppForThatDataSet()
    {
        // Arrange
        var (_, s) = await Start();
        using var panels = Panels(s);

        // Act
        panels.Context.OpenDatasets!("imagery");

        // Assert
        Assert.AreEqual("imagery", _host.Dataset);
    }

    private sealed class FakeHost : IAppHost
    {
        public string? Dataset;

        public AppParams Params => null!;
        public Services Services => null!;
        public ScenarioData? Scenario => null;

        public void OpenSettings() { }
        public void OpenDatasets(string? datasetId = null) => Dataset = datasetId;
        public void OpenModelCard() { }
        public void OpenDebugStats() { }
        public Task ShowNotice(bool review) => Task.CompletedTask;
        public Task BuildAndRun(ScenarioRequest request, GeoFix? gps = null) => Task.CompletedTask;
        public void ShowSetup() { }
        public void ShowLayer(ShowLayerTarget target) { }
        public void Announce(string message) { }
    }

    /// <summary>A map that these tests never ask: the glue only hands it to the panels.</summary>
    private sealed class FakeMap : IPanelMap
    {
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
        public ValueTask<SectionColour?> SectionColour(string? chosen) => throw new NotSupportedException();
        public ValueTask<LayerCatalogData> Catalog(CatalogFacts facts) => throw new NotSupportedException();
        public ValueTask<IReadOnlyList<PlacesLegendEntry>> PlacesLegend(string layerId) => throw new NotSupportedException();
        public ValueTask<ExternalLegend?> OverlayLegend(string overlay, LegendRequest request) => throw new NotSupportedException();
        public ValueTask<ExternalLegend?> SceneLegend(string name, string? a = null, string? b = null) => throw new NotSupportedException();
        public ValueTask<ExternalLegend?> CanopyLegend() => throw new NotSupportedException();
        public ValueTask<ExternalLegend> TreeLegend(string code) => throw new NotSupportedException();
        public ValueTask<double[]?[]> Project(IReadOnlyList<SlicePoint> points) => throw new NotSupportedException();
        public ValueTask<SlicePoint?> Crosshair() => throw new NotSupportedException();
    }
}
