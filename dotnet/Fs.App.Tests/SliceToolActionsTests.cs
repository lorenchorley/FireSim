// From src/ui/screens/sim/sliceToolActions.test.ts: the real stores and a fake map.
using Fs.App.Screens.Sim;
using M = Fs.App.Screens.Sim.SliceToolModel;

namespace Fs.App.Tests;

[TestClass]
public sealed class SliceToolActionsTests
{
    private sealed class Rig
    {
        public readonly Store<SliceUi> Ui = new(new SliceUi(null));
        public readonly Store<LayerState> Layers;
        public readonly List<CrossSection> Sent = [];
        public readonly List<CrossSection> StoredAtSend = [];
        public readonly List<string> Said = [];
        public SlicePoint? Cross = new SlicePoint(0, 0);
        public SliceUpdateInfo? Update;
        public SliceRecordingStatus? Status = new() { State = "off" };
        public int Clears;
        public readonly SliceToolActions Actions;

        public Rig(CrossSection? section = null, bool recorder = true)
        {
            Layers = new(new LayerState { CrossSection = section ?? new() });
            var grid = new GridSpec { Nx = 61, Ny = 61, CellSize = 100, X0 = -3000, Y0 = -3000, Origin = new() { Lat = -33.7, Lon = 150.3 } };
            Actions = new(new SliceToolHost
            {
                Ui = Ui,
                Layers = Layers,
                SetViewLayers = p =>
                {
                    Sent.Add(p.CrossSection!);
                    StoredAtSend.Add(Layers.Get().CrossSection);
                },
                Update = () => Update,
                Recording = () => recorder ? Status : null,
                ClearRecording = recorder ? () => Clears++ : null,
                Grid = () => grid,
                Crosshair = () => Cross,
                User = new SlicePoint(200, 200),
                HasFire = () => true,
                Announce = Said.Add,
            });
        }

        public void Resolve(double ax, double ay, double bx, double by, string source = "endpoints", string? preset = null) =>
            Update = new() { Resolved = new() { Line = new([ax, ay], [bx, by]), Source = source, Preset = preset, MinLengthM = 300 } };

        public void PlaceAt(SliceEnd end, double x, double y)
        {
            Actions.StartPlacing(end);
            Cross = new SlicePoint(x, y);
            Actions.PlaceHere();
        }
    }

    private static readonly CrossSection Hand = new() { Enabled = true, A = (-1500, 200), B = (1500, -200), Field = "up", Azimuth = 40, Centre = (12, 34) };

    /// <summary>
    /// What:  the first opening makes the tool state and leaves the map alone.
    /// Why:   opening the tool would draw a slice that nobody asked for.
    /// ELI18: To open the tool does not change the map.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Open_TheFirstTime_MakesTheStateAndSendsNothing()
    {
        // Arrange
        var rig = new Rig();

        // Act
        rig.Actions.Open();

        // Assert
        Assert.AreEqual(M.InitialSliceToolState(), rig.Ui.Get().Slice);
        Assert.IsEmpty(rig.Sent);
    }

    /// <summary>
    /// What:  a line that the Layers panel switched off shows again when the tool opens.
    /// Why:   the tool would show a line that the map does not draw.
    /// ELI18: The tool turns your saved slice on again.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Open_WithAStoredLineSwitchedOff_SwitchesItOn()
    {
        // Arrange
        var rig = new Rig(Hand with { Enabled = false });

        // Act
        rig.Actions.Open();

        // Assert
        Assert.AreEqual(Hand, rig.Layers.Get().CrossSection);
        Assert.HasCount(1, rig.Sent);
    }

    /// <summary>
    /// What:  closing drops a placement and keeps the draft and the switches.
    /// Why:   the first end would be lost when you close the tool.
    /// ELI18: The tool remembers your first point.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Close_WhilePlacing_KeepsTheDraft()
    {
        // Arrange
        var rig = new Rig();
        rig.Actions.Open();
        rig.PlaceAt(SliceEnd.A, 0, 0);
        rig.Actions.SetShowCells(true);
        rig.Actions.StartPlacing(SliceEnd.B);

        // Act
        rig.Actions.Close();

        // Assert
        Assert.AreEqual(new SliceToolState { ShowCells = true, Draft = new(A: new SlicePoint(0, 0)) }, rig.Ui.Get().Slice);
    }

    /// <summary>
    /// What:  two placements write the line once, to the store before the map.
    /// Why:   the map would call back and read an old section.
    /// ELI18: The line is saved, then the map gets it.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void PlaceHere_BothEnds_WritesTheStoreThenTheMapOnce()
    {
        // Arrange
        var rig = new Rig();
        rig.PlaceAt(SliceEnd.A, -500, 0);
        rig.Actions.StartPlacing(SliceEnd.B);
        rig.Cross = new SlicePoint(1500, 0);

        // Act
        var outcome = rig.Actions.PlaceHere();

        // Assert
        Assert.AreEqual(new PlaceOutcome(PlaceVerdict.Fine, true, true), outcome);
        Assert.HasCount(1, rig.Sent);
        Assert.AreEqual(rig.Sent[0], rig.StoredAtSend[0]);
        Assert.AreEqual("Line placed. The side view shows it.", rig.Said[^1]);
    }

    /// <summary>
    /// What:  a tapped point wins over the crosshair.
    /// Why:   the tap would have no effect.
    /// ELI18: Your tap decides the point.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void PlaceHere_AfterATap_UsesTheCandidate()
    {
        // Arrange
        var rig = new Rig();
        rig.Actions.StartPlacing(SliceEnd.A);
        rig.Ui.Set(u => u with { Slice = u.Slice! with { Candidate = new SlicePoint(700, 800) } });
        rig.Cross = new SlicePoint(-2000, -2000);

        // Act
        rig.Actions.PlaceHere();

        // Assert
        Assert.AreEqual(new SlicePoint(700, 800), rig.Ui.Get().Slice!.Draft.A);
    }

    /// <summary>
    /// What:  over the sky or outside the model nothing is placed and the placement stays open.
    /// Why:   the placement would end with no point.
    /// ELI18: A bad point does not stop the placement.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(null, "no-ground")]
    [DataRow(9000d, "outside")]
    public void PlaceHere_NoUsablePoint_KeepsPlacing(double? x, string why)
    {
        // Arrange
        var rig = new Rig();
        rig.Actions.StartPlacing(SliceEnd.A);
        rig.Cross = x is { } v ? new SlicePoint(v, 0) : null;

        // Act
        var outcome = rig.Actions.PlaceHere();

        // Assert
        Assert.AreEqual(why, outcome.Verdict.Why);
        Assert.AreEqual(SliceEnd.A, rig.Ui.Get().Slice!.Placing);
        Assert.HasCount(1, rig.Said); // only the "Placing the start" line
    }

    /// <summary>
    /// What:  Back cancels a placement once, then does not handle the press.
    /// Why:   Back would never close the tool.
    /// ELI18: The second Back press goes to the screen.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void BackFromAirTool_PressedTwice_HandlesOnlyTheFirst()
    {
        // Arrange
        var rig = new Rig();
        rig.Actions.StartPlacing(SliceEnd.B);

        // Act
        var first = SliceToolActions.BackFromAirTool(rig.Ui);
        var second = SliceToolActions.BackFromAirTool(rig.Ui);

        // Assert
        Assert.IsTrue(first);
        Assert.IsFalse(second);
    }

    /// <summary>
    /// What:  Keep this line writes both ends of the preset line, clears the probe and says so.
    /// Why:   the line would still move and never be recorded.
    /// ELI18: The automatic line becomes your line.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Keep_ALivePreset_WritesTheFixedLine()
    {
        // Arrange
        var rig = new Rig(new() { Enabled = true, Preset = "along", Field = "speed" });
        rig.Resolve(-1500, 200, 1500, -200, "preset", "along");
        rig.Actions.SetProbe(new(400, 900));

        // Act
        rig.Actions.Keep();

        // Assert
        Assert.AreEqual(new CrossSection { Enabled = true, A = (-1500, 200), B = (1500, -200), Field = "speed" }, rig.Layers.Get().CrossSection);
        Assert.IsNull(rig.Ui.Get().Slice!.Probe);
        Assert.AreEqual(M.KeepSay, rig.Said[^1]);
    }

    /// <summary>
    /// What:  Clear recording is offered from the recorder's own state.
    /// Why:   the button would follow an old picture.
    /// ELI18: The program asks the recorder, not the old picture.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(0, false)]
    [DataRow(8, true)]
    public void Controls_TheRecorderState_DecidesTheClearButton(int count, bool clear)
    {
        // Arrange
        var rig = new Rig();
        rig.Resolve(0, 0, 0, 1000);
        rig.Status = new() { State = "off", Count = count };

        // Act
        var view = rig.Actions.Controls();

        // Assert
        Assert.AreEqual(clear, view.Clear);
    }

    /// <summary>
    /// What:  Clear recording calls the recorder once, says so and does not touch the line.
    /// Why:   the line would be lost with the recording.
    /// ELI18: Only the recording goes away.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void ClearRecording_WithARecorder_ClearsOnceAndKeepsTheLine()
    {
        // Arrange
        var rig = new Rig(Hand);

        // Act
        rig.Actions.ClearRecording();

        // Assert
        Assert.AreEqual(1, rig.Clears);
        CollectionAssert.AreEqual(new[] { M.ClearSay }, rig.Said);
        Assert.IsEmpty(rig.Sent);
    }

    /// <summary>
    /// What:  without a recorder (the 2-D map) Clear recording does nothing.
    /// Why:   the program would say that it cleared something.
    /// ELI18: No recorder, no message.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void ClearRecording_WithoutARecorder_SaysNothing()
    {
        // Arrange
        var rig = new Rig(recorder: false);

        // Act
        rig.Actions.ClearRecording();

        // Assert
        Assert.IsEmpty(rig.Said);
    }

    /// <summary>
    /// What:  Turn off writes the store, then the map, once each, and clears the tool state.
    /// Why:   the slice would stay on the map.
    /// ELI18: The slice goes away everywhere.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void TurnOff_AHandLine_WritesTheOffStateOnce()
    {
        // Arrange
        var rig = new Rig(Hand);
        rig.Actions.Open();
        rig.Actions.SetProbe(new(400, 900));

        // Act
        rig.Actions.TurnOff();

        // Assert
        var off = new CrossSection { Azimuth = 40, Centre = (12, 34), Field = "up" };
        Assert.AreEqual(off, rig.Layers.Get().CrossSection);
        CollectionAssert.AreEqual(new[] { off }, rig.Sent);
        Assert.AreEqual(M.InitialSliceToolState(), rig.Ui.Get().Slice);
        CollectionAssert.AreEqual(new[] { M.OffSay }, rig.Said);
    }

    /// <summary>
    /// What:  a change of the line from outside the tool clears the probe.
    /// Why:   the probe would read a point of the old line.
    /// ELI18: A new line has no probe.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void WatchLineForProbe_TheLineChanges_ClearsTheProbe()
    {
        // Arrange
        var rig = new Rig(Hand);
        SliceToolActions.WatchLineForProbe(rig.Ui, rig.Layers);
        rig.Actions.SetProbe(new(400, 900));

        // Act
        rig.Layers.Set(l => l with { CrossSection = l.CrossSection with { A = (0, 0) } });

        // Assert
        Assert.IsNull(rig.Ui.Get().Slice!.Probe);
    }
}
