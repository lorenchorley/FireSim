// From src/ui/screens/sim/sliceToolModel.test.ts. The cases that need the map's line resolver stay in TypeScript.
using Fs.App.Screens.Sim;
using M = Fs.App.Screens.Sim.SliceToolModel;

namespace Fs.App.Tests;

[TestClass]
public sealed class SliceToolModelTests
{
    /// <summary>A 6 km model area, 100 m cells: x and y from -3000 to 3000.</summary>
    private static readonly GridSpec Grid = new() { Nx = 61, Ny = 61, CellSize = 100, X0 = -3000, Y0 = -3000, Origin = new() { Lat = -33.7, Lon = 150.3 } };

    private static readonly CrossSection Cs = new();
    private static readonly LineFacts Empty = new() { MinLengthM = 300 };

    private static LineFacts Line(double ax, double ay, double bx, double by, string source = "endpoints", string? preset = null, double min = 300, params string[] notes) =>
        new() { Line = (new(ax, ay), new(bx, by)), Source = source, Preset = preset, MinLengthM = min, Notes = notes };

    private static SliceToolState Placing(SliceEnd end) => M.InitialSliceToolState() with { Placing = end };

    private static ControlsView View(SliceToolState? state = null, LineFacts? facts = null, PlaceVerdict? verdict = null, CrossSection? section = null, UserFix fix = UserFix.Ok,
        SliceRecordingStatus? recording = null, bool switching3d = false) => M.ControlsViewOf(new ControlsInput
        {
            State = state ?? M.InitialSliceToolState(), Facts = facts ?? Empty, Presets = M.PresetStatuses(null, fix), Fix = fix, Verdict = verdict,
            Section = section ?? Cs, Recording = recording, Switching3d = switching3d,
        });

    private static string Text(SliceMark m) => m switch
    {
        SliceMark.Line l => $"line {l.From.X},{l.From.Y} {l.To.X},{l.To.Y}",
        SliceMark.End e => $"{e.Which}{(e.Pending ? "?" : "")} {e.At.X},{e.At.Y}",
        SliceMark.Probe p => $"probe {p.At.X},{p.At.Y}",
        _ => "",
    };

    /// <summary>
    /// What:  the shortest line in the words is rounded up to 50 m.
    /// Why:   the words would promise a length that the program then refuses.
    /// ELI18: The message gives a round number that is not too small.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(300, 300)]
    [DataRow(266, 300)]
    [DataRow(301, 350)]
    [DataRow(266.6, 300)]
    [DataRow(10, 50)]
    public void RoundUp50_AnyLength_GoesUpToTheNext50(double metres, double expected)
    {
        // Arrange
        // Act
        var result = M.RoundUp50(metres);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  the shortest line is the larger of 300 m and two model cells.
    /// Why:   a line shorter than two cells gives a side view with no information.
    /// ELI18: On a coarse model the shortest line is longer.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(100, 300)]
    [DataRow(200, 400)]
    public void MinLengthFor_CellSize_GivesTheLargerLimit(double cell, double expected)
    {
        // Arrange
        var grid = Grid.Copy();
        grid.CellSize = cell;

        // Act
        var result = M.MinLengthFor(grid);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  every problem with a line has its own plain words with the number of the model.
    /// Why:   a person would see an empty message and not know what to change.
    /// ELI18: Each problem has a short sentence that a person understands.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("too-short", 266, UserFix.Ok, "Make the line longer than 300 m")]
    [DataRow("too-short", 420, UserFix.Ok, "Make the line longer than 450 m")]
    [DataRow("outside-model", 300, UserFix.Ok, "The line is outside the model area")]
    [DataRow("no-user", 300, UserFix.None, "This run has no position for you")]
    [DataRow("no-user", 300, UserFix.Outside, "You are outside the model area")]
    [DataRow("no-fire", 300, UserFix.Ok, "There is no fire to go to yet")]
    [DataRow("flat-ground", 300, UserFix.Ok, "The ground here is too flat to have an uphill direction")]
    [DataRow("calm", 300, UserFix.Ok, "The wind is calm, so it has no direction yet")]
    public void IssueWords_EachIssue_IsSaidInPlainWords(string issue, double min, UserFix fix, string expected)
    {
        // Arrange
        // Act
        var result = M.IssueWords(issue, min, fix);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  a preset that comes out too short talks of the place, not of the line.
    /// Why:   nobody can lengthen a preset, so the advice would be false.
    /// ELI18: For an automatic line the message says where the problem is.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("me", 420, "You are less than 450 m from the fire")]
    [DataRow("along", 300, "Too near the edge of the model area for a line this long")]
    [DataRow("across", 300, "Too near the edge of the model area for a line this long")]
    [DataRow("slope", 300, "Too near the edge of the model area for a line this long")]
    public void PresetIssueWords_TooShort_TalksOfThePlace(string preset, double min, string expected)
    {
        // Arrange
        // Act
        var result = M.PresetIssueWords(preset, "too-short", min);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  where the phone is, against the model area.
    /// Why:   "Me to fire" would be offered from a place that the model does not cover.
    /// ELI18: The program knows if your position is unknown, outside, or inside.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(null, UserFix.None)]
    [DataRow(5000d, UserFix.Outside)]
    [DataRow(100d, UserFix.Ok)]
    [DataRow(3000d, UserFix.Ok)]
    public void UserFixOf_APosition_IsPlacedAgainstTheModelArea(double? x, UserFix expected)
    {
        // Arrange
        SlicePoint? user = x is { } v ? new SlicePoint(v, 0) : null;

        // Act
        var result = M.UserFixOf(user, Grid);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  the line is drawn on the ground as even points, ends included.
    /// Why:   the line on the map would not follow the terrain to its ends.
    /// ELI18: The program cuts the line into equal pieces.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void AlongPoints_FourPoints_AreEvenWithBothEnds()
    {
        // Arrange
        // Act
        var points = M.AlongPoints(new(0, 0), new(0, 900), 4);

        // Assert
        CollectionAssert.AreEqual(new SlicePoint[] { new(0, 0), new(0, 300), new(0, 600), new(0, 900) }, points);
    }

    /// <summary>
    /// What:  the probe pin stays on the line.
    /// Why:   the pin would be drawn past an end of the slice.
    /// ELI18: The mark cannot leave the line.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(2.5, 1.5, 2)]
    [DataRow(99, 3, 4)]
    [DataRow(-5, 0, 0)]
    public void ProbeMapPoint_ADistance_StaysOnTheLine(double s, double x, double y)
    {
        // Arrange
        var line = (new SlicePoint(0, 0), new SlicePoint(3, 4));

        // Act
        var point = M.ProbeMapPoint(line, new(s, 100))!.Value;

        // Assert
        Assert.AreEqual(x, point.X, 1e-9);
        Assert.AreEqual(y, point.Y, 1e-9);
    }

    /// <summary>
    /// What:  before the map has a slice, the stored section says what the line will be.
    /// Why:   the buttons would show "no line" while a line is stored.
    /// ELI18: The panel reads the saved line when the picture is not ready.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("ends", "endpoints", true)]
    [DataRow("preset", "preset", false)]
    [DataRow("chord", "centre", false)]
    [DataRow("off", null, false)]
    public void LineFactsOf_NoResolvedLine_ReadsTheStoredSection(string kind, string? source, bool hasLine)
    {
        // Arrange
        var cs = kind switch
        {
            "ends" => Cs with { A = (0, 0), B = (500, 0) },
            "preset" => Cs with { Preset = "slope" },
            "chord" => Cs with { Enabled = true },
            _ => Cs,
        };

        // Act
        var facts = M.LineFactsOf(null, cs, Grid);

        // Assert
        Assert.AreEqual(source, facts.Source);
        Assert.AreEqual(hasLine, facts.Line is not null);
    }

    /// <summary>
    /// What:  the chord of the old curtain is not a line of the tool.
    /// Why:   the tool would move or swap a line that nobody placed.
    /// ELI18: The default line of the map does not count as your line.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("centre", false)]
    [DataRow("endpoints", true)]
    [DataRow("preset", true)]
    public void OwnLine_BySource_LeavesOutTheChord(string source, bool own)
    {
        // Arrange
        var facts = Line(0, 0, 1000, 0, source);

        // Act
        var result = M.OwnLine(facts);

        // Assert
        Assert.AreEqual(own, result is not null);
    }

    /// <summary>
    /// What:  starting a placement drops an old tap and says what to do.
    /// Why:   an old tapped point would be placed without a new tap.
    /// ELI18: A new placement starts with nothing selected.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void StartPlacing_AnOldCandidate_IsDroppedAndTheStepIsSaid()
    {
        // Arrange
        var state = M.InitialSliceToolState() with { Candidate = new SlicePoint(1, 1) };

        // Act
        var step = M.StartPlacing(state, SliceEnd.A);

        // Assert
        Assert.AreEqual(Placing(SliceEnd.A), step.State);
        Assert.IsNull(step.CrossSection);
        Assert.AreEqual("Placing the start (A). Move the map under the cross, then press Place A here.", step.Say);
    }

    /// <summary>
    /// What:  a tap on the map while placing sets the candidate to 0.1 m.
    /// Why:   the tapped point would be lost or stored with noise.
    /// ELI18: You tap the map and the program keeps that point.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void TapCandidate_WhilePlacing_KeepsTheRoundedPoint()
    {
        // Arrange
        var state = Placing(SliceEnd.B);

        // Act
        var result = M.TapCandidate(state, new(10.04, -20.06));

        // Assert
        Assert.AreEqual(new SlicePoint(10, -20.1), result.Candidate);
    }

    /// <summary>
    /// What:  Back with a placement under way cancels it; with nothing to undo it does not handle the press.
    /// Why:   Back would close the tool while a placement is open.
    /// ELI18: The Back button first stops the placement.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(true, true)]
    [DataRow(false, false)]
    public void BackStep_PlacingOrNot_HandlesOnlyAPlacement(bool placing, bool handled)
    {
        // Arrange
        var state = placing ? Placing(SliceEnd.A) : M.InitialSliceToolState();

        // Act
        var step = M.BackStep(state);

        // Assert
        Assert.AreEqual(handled, step is not null);
        Assert.IsNull(step?.State.Placing);
    }

    /// <summary>
    /// What:  a point is refused over the sky, outside the model area or too near the other end.
    /// Why:   a line that the model cannot compute would be stored.
    /// ELI18: The program refuses a point that cannot work and says why.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(null, null, "no-ground")]
    [DataRow(4000d, 0d, "outside")]
    [DataRow(0d, 800d, "too-short")]
    [DataRow(0d, 701d, "too-short")]
    [DataRow(0d, 700d, null)]
    public void PlaceVerdictOf_APoint_IsJudgedAgainstGroundAreaAndLength(double? x, double? y, string? why)
    {
        // Arrange
        SlicePoint? point = x is { } px ? new SlicePoint(px, y!.Value) : null;
        var facts = Line(0, 0, 0, 1000);

        // Act
        var verdict = M.PlaceVerdictOf(SliceEnd.A, point, Placing(SliceEnd.A), facts, Grid);

        // Assert
        Assert.AreEqual(why, verdict.Why);
    }

    /// <summary>
    /// What:  a tap outside the model area has its own words, the crosshair keeps the cross words.
    /// Why:   the advice "move the cross" is wrong for a tapped point.
    /// ELI18: The message agrees with how you chose the point.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("no-ground", false, "Move the cross over the map")]
    [DataRow("outside", false, "Move the cross over the map")]
    [DataRow("outside", true, "That spot is outside the model area")]
    [DataRow("too-short", false, "Make the line longer than 300 m")]
    public void PlaceWords_ARefusal_AgreesWithHowThePointWasChosen(string why, bool tap, string expected)
    {
        // Arrange
        // Act
        var result = M.PlaceWords(why, 300, tap);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  the first end waits in the draft and nothing is written.
    /// Why:   a section with one end would be stored.
    /// ELI18: One point is not a line yet.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void PlaceHere_FirstEnd_StaysInTheDraft()
    {
        // Arrange
        var state = Placing(SliceEnd.A);

        // Act
        var (step, _) = M.PlaceHere(state, new SlicePoint(100, 200), Cs, Empty, Grid);

        // Assert
        Assert.IsNull(step.CrossSection);
        Assert.AreEqual(M.InitialSliceToolState() with { Draft = new(A: new SlicePoint(100, 200)) }, step.State);
        Assert.AreEqual("Start (A) placed. Now set the end (B).", step.Say);
    }

    /// <summary>
    /// What:  the second end writes both ends together, with the section on and Speed first.
    /// Why:   the side view would not get the line.
    /// ELI18: The second point makes the line.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void PlaceHere_SecondEnd_WritesTheWholeLine()
    {
        // Arrange
        var state = Placing(SliceEnd.B) with { Draft = new(A: new SlicePoint(100, 200)), Probe = new(5, 5) };

        // Act
        var (step, _) = M.PlaceHere(state, new SlicePoint(1100, 200), Cs, Empty, Grid);

        // Assert
        Assert.AreEqual(Cs with { Enabled = true, A = (100, 200), B = (1100, 200), Field = "speed" }, step.CrossSection);
        Assert.AreEqual(M.InitialSliceToolState(), step.State);
        Assert.AreEqual("Line placed. The side view shows it.", step.Say);
    }

    /// <summary>
    /// What:  moving one end keeps the other end, drops the preset and keeps the field.
    /// Why:   the line would jump or lose the chosen colouring.
    /// ELI18: You move one end; the other end does not move.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void PlaceHere_MovingAnEndOfAPreset_WritesBothEndsWithoutThePreset()
    {
        // Arrange
        var facts = Line(-1000, 0, 1000, 0, "preset", "along");
        var section = Cs with { Preset = "along", Field = "along", Azimuth = 123 };

        // Act
        var (step, _) = M.PlaceHere(Placing(SliceEnd.B), new SlicePoint(1500, 1500), section, facts, Grid);

        // Assert
        Assert.AreEqual(Cs with { Enabled = true, A = (-1000, 0), B = (1500, 1500), Field = "along", Azimuth = 123 }, step.CrossSection);
        Assert.AreEqual("End (B) moved. The side view follows the new line.", step.Say);
    }

    /// <summary>
    /// What:  a refused point changes nothing.
    /// Why:   a bad point would clear the placement or write a line.
    /// ELI18: A refused point has no effect.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void PlaceHere_ARefusedPoint_ChangesNothing()
    {
        // Arrange
        var state = Placing(SliceEnd.A) with { Candidate = new SlicePoint(1, 1) };

        // Act
        var (step, verdict) = M.PlaceHere(state, new SlicePoint(9000, 0), Cs, Empty, Grid);

        // Assert
        Assert.AreEqual("outside", verdict.Why);
        Assert.AreSame(state, step.State);
        Assert.IsNull(step.CrossSection);
        Assert.IsNull(step.Say);
    }

    /// <summary>
    /// What:  Swap exchanges A and B and drops the preset and the probe.
    /// Why:   the side view would keep the old left and right.
    /// ELI18: Swap turns the line around.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void SwapEnds_ALine_IsTurnedAround()
    {
        // Arrange
        var state = M.InitialSliceToolState() with { Probe = new(10, 10) };

        // Act
        var step = M.SwapEnds(state, Cs with { Preset = "along", Field = "up" }, Line(-1000, 0, 1000, 0, "preset", "along"));

        // Assert
        Assert.AreEqual(Cs with { Enabled = true, A = (1000, 0), B = (-1000, 0), Field = "up" }, step.CrossSection);
        Assert.IsNull(step.State.Probe);
        Assert.AreEqual("A and B swapped.", step.Say);
    }

    /// <summary>
    /// What:  Keep this line turns a live preset into the fixed line it is now, in the same order.
    /// Why:   a preset moves with the fire and cannot be recorded.
    /// ELI18: The program freezes the automatic line.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void KeepLine_ALivePreset_BecomesAFixedLine()
    {
        // Arrange
        var facts = Line(-1000, 250.5, 1000, -250.5, "preset", "along");

        // Act
        var step = M.KeepLine(M.InitialSliceToolState(), Cs with { Preset = "along", Field = "up" }, facts);

        // Assert
        Assert.AreEqual(Cs with { Enabled = true, A = (-1000, 250.5), B = (1000, -250.5), Field = "up" }, step.CrossSection);
        Assert.AreEqual("Line kept. Recording starts when the simulation next runs.", step.Say);
    }

    /// <summary>
    /// What:  Keep this line does nothing for a fixed line, the chord, a preset with no line, or no line.
    /// Why:   the press would write over the stored line.
    /// ELI18: The button works only for an automatic line.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("endpoints")]
    [DataRow("centre")]
    [DataRow("noline")]
    [DataRow("none")]
    public void KeepLine_NotALivePreset_DoesNothing(string kind)
    {
        // Arrange
        var facts = kind switch
        {
            "noline" => Empty with { Source = "preset", Preset = "along", Issue = "calm" },
            "none" => Empty,
            _ => Line(0, 0, 0, 1000, kind),
        };

        // Act
        var step = M.KeepLine(M.InitialSliceToolState(), Cs, facts);

        // Assert
        Assert.IsNull(step.CrossSection);
        Assert.IsNull(step.Say);
    }

    /// <summary>
    /// What:  Turn off writes the section off with no line, keeps the compass and the field, and clears the tool state.
    /// Why:   the slice would come back when the tool opens again.
    /// ELI18: The slice goes away and stays away.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void TurnOffSlice_AHandLine_LeavesNoLineAndKeepsTheSettings()
    {
        // Arrange
        var hand = Cs with { Enabled = true, A = (-1000, 250.5), B = (1000, -250.5), Field = "up", Azimuth = 40, Centre = (12, 34) };
        var busy = new SliceToolState { Tab = SliceTab.Map, ShowCells = true, Placing = SliceEnd.B, Candidate = new(5, 5), Draft = new(new(1, 1), new(2, 2)), Probe = new(10, 10) };

        // Act
        var step = M.TurnOffSlice(busy, hand, recorded: false);

        // Assert
        Assert.AreEqual(new CrossSection { Azimuth = 40, Centre = (12, 34), Field = "up" }, step.CrossSection);
        Assert.AreEqual(new SliceToolState { Tab = SliceTab.Map, ShowCells = true }, step.State);
    }

    /// <summary>
    /// What:  the announcement says that the recording was cleared when there was one.
    /// Why:   a person would lose a recording with no word of it.
    /// ELI18: The program tells you when your recording is gone.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(false, "Slice turned off.")]
    [DataRow(true, "Slice turned off. The recording was cleared.")]
    public void TurnOffSlice_WithOrWithoutARecording_SaysSo(bool recorded, string say)
    {
        // Arrange
        // Act
        var step = M.TurnOffSlice(M.InitialSliceToolState(), Cs, recorded);

        // Assert
        Assert.AreEqual(say, step.Say);
    }

    /// <summary>
    /// What:  the Turn off button is offered only when there is a slice to turn off and no placement is under way.
    /// Why:   the button would be missing for a stored line, or move the sheet during a placement.
    /// ELI18: The button shows only when there is something to remove.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("preset", true)]
    [DataRow("chord-on", true)]
    [DataRow("stored-off", true)]
    [DataRow("nothing", false)]
    [DataRow("one-end", false)]
    [DataRow("placing", false)]
    public void ControlsViewOf_TheSection_OffersTurnOffOnlyWithALine(string kind, bool off)
    {
        // Arrange
        var section = kind switch
        {
            "preset" => Cs with { Enabled = true, Preset = "along" },
            "chord-on" => Cs with { Enabled = true },
            "stored-off" => Cs with { A = (0, 0), B = (0, 900) },
            "one-end" => Cs with { A = (0, 0) },
            "placing" => Cs with { Enabled = true },
            _ => Cs,
        };
        var state = kind == "placing" ? Placing(SliceEnd.A) : null;

        // Act
        var view = View(state, section: section, verdict: kind == "placing" ? PlaceVerdict.Fine : null);

        // Assert
        Assert.AreEqual(off, view.Off);
    }

    /// <summary>
    /// What:  a change of tab drops a placement and keeps everything else.
    /// Why:   the Map view would hide the cross of a placement that is still open.
    /// ELI18: When you change view, the placement stops.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void WithTab_WhilePlacing_DropsOnlyThePlacement()
    {
        // Arrange
        var state = new SliceToolState { Placing = SliceEnd.A, Candidate = new(3, 4), Draft = new(A: new SlicePoint(1, 1)), Probe = new(5, 6), ShowCells = true };

        // Act
        var result = M.WithTab(state, SliceTab.Map);

        // Assert
        Assert.AreEqual(state with { Tab = SliceTab.Map, Placing = null, Candidate = null }, result);
    }

    /// <summary>
    /// What:  a change of tab is said, with the dropped placement; the same tab says nothing.
    /// Why:   a screen reader user would not know that the view changed.
    /// ELI18: The program speaks the name of the new view.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(SliceTab.Map, false, "Map view: wind arrows and flow lines.")]
    [DataRow(SliceTab.Map, true, "Map view: wind arrows and flow lines. Placing cancelled.")]
    [DataRow(SliceTab.Side, false, null)]
    public void TabSay_AChosenTab_IsAnnouncedWhenItChanges(SliceTab tab, bool placing, string? say)
    {
        // Arrange
        var state = placing ? Placing(SliceEnd.B) : M.InitialSliceToolState();

        // Act
        var result = M.TabSay(state, tab);

        // Assert
        Assert.AreEqual(say, result);
    }

    /// <summary>
    /// What:  Left and Right wrap round, Home and End go to the ends, other keys are not tab keys.
    /// Why:   keyboard users could not move between the tabs.
    /// ELI18: The arrow keys change the tab.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("ArrowRight", 0, 1)]
    [DataRow("ArrowRight", 1, 0)]
    [DataRow("ArrowLeft", 1, 0)]
    [DataRow("ArrowLeft", 0, 1)]
    [DataRow("Home", 1, 0)]
    [DataRow("End", 0, 1)]
    [DataRow("ArrowDown", 0, null)]
    [DataRow("Escape", 0, null)]
    public void TabKeyTarget_AKey_MovesAsTheSheetTabsDo(string key, int index, int? expected)
    {
        // Arrange
        // Act
        var result = M.TabKeyTarget(key, index, 2);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  "Me to fire" needs a position inside the model and a fire; the position is asked first.
    /// Why:   the preset would be offered and then fail.
    /// ELI18: This preset needs you and a fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(UserFix.Ok, true, null)]
    [DataRow(UserFix.None, true, "no-user")]
    [DataRow(UserFix.Outside, true, "no-user")]
    [DataRow(UserFix.Ok, false, "no-fire")]
    [DataRow(UserFix.None, false, "no-user")]
    public void PresetStatuses_PositionAndFire_DecideMeToFire(UserFix fix, bool fire, string? issue)
    {
        // Arrange
        // Act
        var statuses = M.PresetStatuses(null, fix, fire);

        // Assert
        Assert.AreEqual(new SlicePresetStatus(issue is null, issue), statuses["me"]);
        Assert.IsTrue(statuses["along"].Ok && statuses["across"].Ok && statuses["slope"].Ok);
    }

    /// <summary>
    /// What:  the four preset buttons in order, with a reason on each disabled one and the one in force marked.
    /// Why:   a person would see a dead button with no reason.
    /// ELI18: Each button says why you cannot use it.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void PresetViews_WithDisabledOnes_GivesNamesReasonsAndTheActiveOne()
    {
        // Arrange
        var statuses = new Dictionary<string, SlicePresetStatus>
        {
            ["along"] = new(false, "calm"), ["across"] = new(true), ["slope"] = new(true), ["me"] = new(false, "no-user"),
        };

        // Act
        var views = M.PresetViews(statuses, "slope", UserFix.None, 300);

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            new PresetView("along", "Along the wind", true, "The wind is calm, so it has no direction yet", false),
            new PresetView("across", "Across the wind", false, null, false),
            new PresetView("slope", "Up the slope", false, null, true),
            new PresetView("me", "Me to fire", true, "This run has no position for you", false),
        }, views);
    }

    /// <summary>
    /// What:  a preset writes the live line with no ends, the section on, and clears the rest.
    /// Why:   old ends would win over the preset.
    /// ELI18: An automatic line replaces your two points.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("along", "Slice along the wind, through the fire.")]
    [DataRow("across", "Slice across the wind, through the fire.")]
    [DataRow("slope", "Slice up the slope, through the fire.")]
    [DataRow("me", "Slice from you to the fire.")]
    public void ChoosePreset_AnAvailableOne_WritesTheLivePreset(string id, string say)
    {
        // Arrange
        var state = Placing(SliceEnd.A) with { Draft = new(A: new SlicePoint(5, 5)), Probe = new(1, 1) };

        // Act
        var step = M.ChoosePreset(state, Cs with { A = (0, 0), B = (0, 500), Azimuth = 77 }, id, new(true));

        // Assert
        Assert.AreEqual(new CrossSection { Enabled = true, Preset = id, Field = "speed", Azimuth = 77 }, step.CrossSection);
        Assert.AreEqual(M.InitialSliceToolState(), step.State);
        Assert.AreEqual(say, step.Say);
    }

    /// <summary>
    /// What:  a chip writes the field only when it changes.
    /// Why:   each press would recompute the slice.
    /// ELI18: The same choice does nothing.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("speed", "speed", false)]
    [DataRow(null, "speed", true)]
    [DataRow("speed", "theta", true)]
    public void FieldWrite_AField_WritesOnlyAChange(string? stored, string chosen, bool writes)
    {
        // Arrange
        // Act
        var result = M.FieldWrite(Cs with { Field = stored }, chosen);

        // Assert
        Assert.AreEqual(writes, result is not null);
    }

    /// <summary>
    /// What:  the line under the buttons says the next step, the problem or the note.
    /// Why:   a person would not know what to do next.
    /// ELI18: The small text tells you what to do.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("idle", "")]
    [DataRow("a-set", "Start (A) is set. Now set the end (B).")]
    [DataRow("b-set", "End (B) is set. Now set the start (A).")]
    [DataRow("placing", "Move the map until the cross is over the end (B), then press Place B here. You can also tap the map.")]
    [DataRow("tapped", "The mark shows where A will go. Press Place A here, or tap the map to move it.")]
    [DataRow("sky", "Move the cross over the map")]
    [DataRow("calm", "The wind is calm, so it has no direction yet")]
    [DataRow("preset-short", "You are less than 300 m from the fire")]
    [DataRow("hand-short", "Make the line longer than 300 m")]
    [DataRow("notes", "Shown to the edge of the model area. No fire yet: centred on the map")]
    [DataRow("switching", "Re-computing with the 3-D atmosphere from the last checkpoint. Press Play to continue.")]
    public void ControlsViewOf_EachSituation_SaysItsLine(string kind, string expected)
    {
        // Arrange
        var idle = M.InitialSliceToolState();
        SliceToolState state = kind switch
        {
            "a-set" => idle with { Draft = new(A: new SlicePoint(0, 0)) },
            "b-set" => idle with { Draft = new(B: new SlicePoint(0, 0)) },
            "placing" => Placing(SliceEnd.B),
            "tapped" => Placing(SliceEnd.A) with { Candidate = new SlicePoint(1, 1) },
            "sky" => Placing(SliceEnd.A),
            _ => idle,
        };
        var facts = kind switch
        {
            "calm" => Empty with { Source = "preset", Preset = "along", Issue = "calm" },
            "preset-short" => Empty with { Source = "preset", Preset = "me", Issue = "too-short" },
            "hand-short" => Empty with { Source = "endpoints", Issue = "too-short", MinLengthM = 266 },
            "notes" => Line(0, 0, 0, 1000, "preset", null, 300, "clipped", "no-fire-centred-on-map"),
            _ => Empty,
        };
        var verdict = kind switch { "placing" or "tapped" => PlaceVerdict.Fine, "sky" => new PlaceVerdict("no-ground"), _ => null };

        // Act
        var view = View(state, facts, verdict, switching3d: kind == "switching");

        // Assert
        Assert.AreEqual(expected, view.Hint);
    }

    /// <summary>
    /// What:  Keep this line is offered only for a live preset with a line, and not while placing.
    /// Why:   the button would act on a line that is already fixed.
    /// ELI18: The button shows only for an automatic line.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("preset", false, true)]
    [DataRow("endpoints", false, false)]
    [DataRow("centre", false, false)]
    [DataRow("preset", true, false)]
    public void ControlsViewOf_TheLine_OffersKeepOnlyForALivePreset(string source, bool placing, bool keep)
    {
        // Arrange
        var facts = Line(0, 0, 0, 1000, source, source == "preset" ? "along" : null);

        // Act
        var view = View(placing ? Placing(SliceEnd.A) : null, facts);

        // Assert
        Assert.AreEqual(keep, view.Keep);
    }

    /// <summary>
    /// What:  Clear recording is offered only while the recorder holds a picture, and not while placing.
    /// Why:   the button would show with nothing to clear.
    /// ELI18: The button shows only when something is recorded.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(null, false, false)]
    [DataRow(0, false, false)]
    [DataRow(1, false, true)]
    [DataRow(5, true, false)]
    public void ControlsViewOf_TheRecording_OffersClearOnlyWithPictures(int? count, bool placing, bool clear)
    {
        // Arrange
        var recording = count is { } n ? new SliceRecordingStatus { State = "off", Count = n } : null;

        // Act
        var view = View(placing ? Placing(SliceEnd.B) : null, Line(0, 0, 0, 1000), recording: recording);

        // Assert
        Assert.AreEqual(clear, view.Clear);
    }

    /// <summary>
    /// What:  the marks on the map for the line, the draft, the chord, the candidate and the probe.
    /// Why:   the map would show ends that are not the person's.
    /// ELI18: The map shows your points and your line.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("nothing", "")]
    [DataRow("draft", "A 10,20")]
    [DataRow("line-over-draft", "line 0,0 0,1000|A 0,0|B 0,1000")]
    [DataRow("chord-draft", "line 0,-2000 0,2000|A 10,20")]
    [DataRow("chord", "line 0,-2000 0,2000|A 0,-2000|B 0,2000")]
    [DataRow("candidate", "B? 300,400")]
    [DataRow("stale-candidate", "")]
    [DataRow("probe", "line 0,0 0,1000|A 0,0|B 0,1000|probe 0,250")]
    [DataRow("probe-no-line", "")]
    public void SliceMarks_EachSituation_ShowsItsMarks(string kind, string expected)
    {
        // Arrange
        var idle = M.InitialSliceToolState();
        var draft = idle with { Draft = new(A: new SlicePoint(10, 20)) };
        var probe = idle with { Probe = new(250, 800) };
        var (state, facts) = kind switch
        {
            "draft" => (draft, Empty),
            "line-over-draft" => (draft, Line(0, 0, 0, 1000)),
            "chord-draft" => (draft, Line(0, -2000, 0, 2000, "centre")),
            "chord" => (idle, Line(0, -2000, 0, 2000, "centre")),
            "candidate" => (Placing(SliceEnd.B) with { Candidate = new SlicePoint(300, 400) }, Empty),
            "stale-candidate" => (idle with { Candidate = new SlicePoint(1, 1) }, Empty),
            "probe" => (probe, Line(0, 0, 0, 1000)),
            "probe-no-line" => (probe, Empty),
            _ => (idle, Empty),
        };

        // Act
        var marks = M.SliceMarks(state, facts);

        // Assert
        Assert.AreEqual(expected, string.Join('|', marks.Select(Text)));
    }

    /// <summary>
    /// What:  a first failure to load the side view offers Try again; the second says to reopen.
    /// Why:   a person would press a button that cannot work.
    /// ELI18: After two failures you must close and open the program.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(1, "The side view could not be loaded.", true)]
    [DataRow(2, "The side view could not be loaded. Close and reopen FireSim to load it.", false)]
    public void LoadFailedView_ACountOfFailures_OffersRetryOnce(int failures, string line, bool retry)
    {
        // Arrange
        // Act
        var result = M.LoadFailedView(failures);

        // Assert
        Assert.AreEqual((line, retry), result);
    }
}
