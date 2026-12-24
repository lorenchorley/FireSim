// The timeline, speed and layout models of the simulation screen. From src/ui/screens/sim/timelineModel.test.ts,
// speedModel.test.ts and layoutModel.test.ts.
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

[TestClass]
public class TimelineModelTests
{
    private const double D = 43200;
    private const string Tz = "Australia/Sydney";
    private static readonly double StartMs = new DateTimeOffset(2026, 10, 10, 0, 20, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    /// <summary>
    /// What:  the time under a point of the track.
    /// Why:   a drag would show a time that is not under the finger.
    /// ELI18: The left end is the start and the right end is the end.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    [DataRow(16.0, 0.0)]
    [DataRow(166.0, D / 2)]
    [DataRow(316.0, D)]
    [DataRow(-50.0, 0.0)]
    [DataRow(999.0, D)]
    public void PxToTime_OnTheTrack_MapsAndClamps(double x, double t)
    {
        // Arrange
        // track from 16 px, 300 px wide

        // Act
        var time = TimelineModel.PxToTime(x, 16, 300, D);

        // Assert
        Assert.AreEqual(t, time);
    }

    /// <summary>
    /// What:  rounding to the grid near the end.
    /// Why:   the last moment of the scenario could not be reached.
    /// ELI18: The time snaps to whole steps, and the end stays reachable.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    [DataRow(3629.0, 60.0, D, 3600.0)]
    [DataRow(3631.0, 60.0, D, 3660.0)]
    [DataRow(D - 20, 60.0, D, D)]
    [DataRow(-5.0, 60.0, D, 0.0)]
    [DataRow(1234.5, 0.0, D, 1234.5)]
    [DataRow(D - 20, 60.0, D + 10, D + 10)]
    public void SnapTime_ToAGrid_KeepsTheEndReachable(double t, double snap, double duration, double snapped)
    {
        // Arrange
        // the data row

        // Act
        var said = TimelineModel.SnapTime(t, snap, duration);

        // Assert
        Assert.AreEqual(snapped, said);
    }

    /// <summary>
    /// What:  a drag that moves away from the track.
    /// Why:   fine control would be lost, or the thumb would jump.
    /// ELI18: Far from the line, the thumb moves slower. It does not jump.
    /// </summary>
    [TestMethod]
    [TestCategory("Gestures")]
    public void DragMove_AwayFromTheTrack_SlowsWithoutAJump()
    {
        // Arrange
        var st = TimelineModel.DragStart(166, 16, 300, D, 60);
        st = TimelineModel.DragMove(st, 166, 100, 300, D, 60);
        Assert.AreEqual(D / 2, st.T);

        // Act
        st = TimelineModel.DragMove(st, 176, 100, 300, D, 60);

        // Assert
        Assert.AreEqual(0.25, st.Factor);
        Assert.AreEqual(D / 2 + 360, st.T);
    }

    /// <summary>
    /// What:  the keys of the timeline.
    /// Why:   keyboard users could not move the clock.
    /// ELI18: Arrows move one step, pages move ten minutes, Home and End go to the ends.
    /// </summary>
    [TestMethod]
    [TestCategory("Accessibility")]
    [DataRow("ArrowRight", false, 1000.0, 1060.0)]
    [DataRow("ArrowDown", false, 1000.0, 940.0)]
    [DataRow("ArrowRight", true, 1000.0, 1600.0)]
    [DataRow("PageDown", false, 1000.0, 400.0)]
    [DataRow("Home", false, 1000.0, 0.0)]
    [DataRow("End", false, 1000.0, D)]
    [DataRow("ArrowLeft", false, 30.0, 0.0)]
    [DataRow("a", false, 1000.0, null)]
    public void KeyboardTarget_ForAKey_GivesTheTime(string key, bool shift, double from, double? to)
    {
        // Arrange
        // step 60 s

        // Act
        var t = TimelineModel.KeyboardTarget(key, shift, from, 60, D);

        // Assert
        Assert.AreEqual(to, t);
    }

    /// <summary>
    /// What:  how far apart the labels are.
    /// Why:   labels would overlap on a narrow phone.
    /// ELI18: A narrow line shows fewer times.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    [DataRow(D, 300.0, 10800.0)]
    [DataRow(D, 900.0, 3600.0)]
    [DataRow(D, 2000.0, 1800.0)]
    [DataRow(3600.0, 300.0, 900.0)]
    public void TickPlanOf_ForAWidth_SpacesTheLabels(double duration, double width, double label)
    {
        // Arrange
        // the data row

        // Act
        var plan = TimelineModel.TickPlanOf(duration, width);

        // Assert
        Assert.AreEqual(label, plan.LabelS);
    }

    /// <summary>
    /// What:  where the ticks stand.
    /// Why:   labels would show odd times such as 12:20.
    /// ELI18: Ticks stand on whole hours of the local clock.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public void TimeTicks_OnASydneyMorning_StandOnLocalHours()
    {
        // Arrange
        var offset = TimelineModel.OffsetSeconds(Format.TzOffsetHours(StartMs, Tz));

        // Act
        var (ticks, plan) = TimelineModel.TimeTicks(StartMs, D, offset, 900);

        // Assert
        Assert.AreEqual(3600, plan.LabelS);
        Assert.AreEqual(new TimeTick(600, false), ticks[0]);
        Assert.AreEqual(2400, ticks.First(t => t.Major).T);
        Assert.AreEqual(12, ticks.Count(t => t.Major));
    }

    /// <summary>
    /// What:  the marks of cards on a narrow line.
    /// Why:   a mild card would cover a Danger card.
    /// ELI18: Close marks become one, and the most serious stays.
    /// </summary>
    [TestMethod]
    [TestCategory("Insights")]
    public void CardMarks_OnANarrowTrack_KeepTheMostSevereOfACluster()
    {
        // Arrange
        Insight[] cards = [Make.Card("a", 100), Make.Card("b", 130, InsightSeverity.Danger), Make.Card("c", 20000), Make.Card("d", 20100, InsightSeverity.Info)];

        // Act
        var marks = TimelineModel.CardMarks(cards, D, 300);

        // Assert
        CollectionAssert.AreEqual(new[] { InsightSeverity.Danger, InsightSeverity.Watch }, marks.Select(m => m.Severity).ToList());
    }

    /// <summary>
    /// What:  a typed time of day.
    /// Why:   a wrong input would jump somewhere, or a good one would be refused.
    /// ELI18: It reads hours and minutes, and refuses other text.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    [DataRow("14:35", 52500.0)]
    [DataRow("14:35:07", 52507.0)]
    [DataRow("7:05", 25500.0)]
    [DataRow("24:00", null)]
    [DataRow("12:60", null)]
    [DataRow("noon", null)]
    public void ParseTimeOfDay_ForAText_GivesSecondsOrNothing(string text, double? seconds)
    {
        // Arrange
        // the data row

        // Act
        var said = TimelineModel.ParseTimeOfDay(text);

        // Assert
        Assert.AreEqual(seconds, said);
    }

    /// <summary>
    /// What:  a clock time turned into the time of the scenario.
    /// Why:   "go to 12:00" would land on a wrong hour or a wrong day.
    /// ELI18: The clock time becomes a time of the run. Outside the run there is none.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    [DataRow(12.0, D, 0.0, 2400.0)]
    [DataRow(10.0, D, 0.0, null)]
    [DataRow(1.0, 86400.0, 0.0, 49200.0)]
    [DataRow(12.0, 144000.0, 108000.0, 88800.0)]
    public void ClockToSimTime_ForAnHour_PicksTheNearestOccurrence(double hour, double duration, double near, double? t)
    {
        // Arrange
        // the scenario starts 11:20 local

        // Act
        var said = TimelineModel.ClockToSimTime(hour * 3600, StartMs, Tz, duration, near);

        // Assert
        Assert.AreEqual(t, said);
    }

    /// <summary>
    /// What:  the previous and next card.
    /// Why:   the buttons would stay on the same card, or stop on minor notes.
    /// ELI18: It goes to the next important card, not the current one.
    /// </summary>
    [TestMethod]
    [TestCategory("Insights")]
    [DataRow(2000.0, -1, 1800.0)]
    [DataRow(1000.0, 1, 1800.0)]
    [DataRow(1800.0, -1, 600.0)]
    [DataRow(3000.0, 1, null)]
    public void NearestCardTime_FromAViewTime_SkipsInfoAndTheCurrentCard(double from, int dir, double? t)
    {
        // Arrange
        Insight[] cards = [Make.Card("a", 600), Make.Card("b", 1200, InsightSeverity.Info), Make.Card("c", 1800, InsightSeverity.Danger), Make.Card("d", 3000)];

        // Act
        var said = TimelineModel.NearestCardTime(cards, from, dir);

        // Assert
        Assert.AreEqual(t, said);
    }
}

[TestClass]
public class SpeedModelTests
{
    /// <summary>
    /// What:  the ends of the speed slider.
    /// Why:   the slider could not reach the slowest or fastest speed.
    /// ELI18: The left end is 0.25 times and the right end is 3600 times.
    /// </summary>
    [TestMethod]
    [TestCategory("Speed")]
    public void SliderToSpeed_AtTheEnds_SpansTheRange()
    {
        // Arrange
        var steps = SpeedModel.SLIDER_STEPS;

        // Act
        var ends = (SpeedModel.SliderToSpeed(0), SpeedModel.SliderToSpeed(steps), SpeedModel.SpeedToSlider(double.PositiveInfinity), SpeedModel.SpeedToSlider(0.01));

        // Assert
        Assert.AreEqual((0.25, 3600.0, (double)steps, 0.0), ((double, double, double, double))ends);
    }

    /// <summary>
    /// What:  every preset after a round trip through the slider.
    /// Why:   choosing 60 times on the slider would give 59.
    /// ELI18: Each preset comes back the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Speed")]
    public void SliderToSpeed_OfAPresetPosition_ReturnsThePreset()
    {
        // Arrange
        var presets = SpeedModel.SPEED_PRESETS;

        // Act
        var back = presets.Select(p => SpeedModel.SliderToSpeed(SpeedModel.SpeedToSlider(p))).ToList();

        // Assert
        CollectionAssert.AreEqual(presets.ToList(), back);
    }

    /// <summary>
    /// What:  a typed custom speed.
    /// Why:   an impossible speed would be accepted.
    /// ELI18: The value is read in its unit and kept inside the limits.
    /// </summary>
    [TestMethod]
    [TestCategory("Speed")]
    [DataRow(45.0, CustomUnit.X, 45.0)]
    [DataRow(2.0, CustomUnit.Minps, 120.0)]
    [DataRow(0.01, CustomUnit.X, 0.1)]
    [DataRow(1e9, CustomUnit.X, 86400.0)]
    [DataRow(0.0, CustomUnit.X, null)]
    [DataRow(double.NaN, CustomUnit.Minps, null)]
    public void ParseCustomSpeed_ForAValue_ReadsAndLimits(double value, CustomUnit unit, double? speed)
    {
        // Arrange
        // the data row

        // Act
        var said = SpeedModel.ParseCustomSpeed(value, unit);

        // Assert
        Assert.AreEqual(speed, said);
    }

    /// <summary>
    /// What:  a speed shown in the chosen unit.
    /// Why:   the field would show trailing zeros or "Infinity".
    /// ELI18: The field shows a short number, or nothing.
    /// </summary>
    [TestMethod]
    [TestCategory("Speed")]
    [DataRow(90.0, CustomUnit.X, "90")]
    [DataRow(90.0, CustomUnit.Minps, "1.5")]
    [DataRow(0.25, CustomUnit.X, "0.25")]
    [DataRow(double.PositiveInfinity, CustomUnit.X, "")]
    public void CustomFieldValue_ForASpeed_WritesItShort(double speed, CustomUnit unit, string text)
    {
        // Arrange
        // the data row

        // Act
        var said = SpeedModel.CustomFieldValue(speed, unit);

        // Assert
        Assert.AreEqual(text, said);
    }
}

[TestClass]
public class LayoutModelTests
{
    /// <summary>
    /// What:  the menus that float over the map.
    /// Why:   two menus would be open at once, or a menu would stay after a map tap.
    /// ELI18: One menu at a time. Anything else closes it.
    /// </summary>
    [TestMethod]
    [TestCategory("Layout")]
    [DataRow(null, MenuEventType.Toggle, MenuId.Tools, MenuId.Tools)]
    [DataRow(MenuId.Tools, MenuEventType.Toggle, MenuId.View, MenuId.View)]
    [DataRow(MenuId.View, MenuEventType.Toggle, MenuId.View, null)]
    [DataRow(MenuId.Tools, MenuEventType.MapTap, null, null)]
    [DataRow(MenuId.Tools, MenuEventType.Escape, null, null)]
    public void ReduceMenu_OnAnEvent_KeepsAtMostOneOpen(MenuId? cur, MenuEventType type, MenuId? id, MenuId? next)
    {
        // Arrange
        // the data row

        // Act
        var said = LayoutModel.ReduceMenu(cur, type, id);

        // Assert
        Assert.AreEqual(next, said);
    }

    /// <summary>
    /// What:  how a menu fits its room.
    /// Why:   the menu would go off the screen.
    /// ELI18: It uses more columns, or it scrolls.
    /// </summary>
    [TestMethod]
    [TestCategory("Layout")]
    [DataRow(400.0, 300.0, 1, 6, false)]
    [DataRow(160.0, 600.0, 2, 3, false)]
    [DataRow(100.0, 600.0, 3, 2, false)]
    [DataRow(160.0, 260.0, 1, 6, true)]
    public void FitMenu_InARoom_UsesColumnsThenScroll(double h, double w, int cols, int rows, bool scroll)
    {
        // Arrange
        // six entries

        // Act
        var fit = LayoutModel.FitMenu(6, h, w);

        // Assert
        Assert.AreEqual(new MenuFit(cols, rows, scroll), fit);
    }

    /// <summary>
    /// What:  a press on a tab of the bottom sheet.
    /// Why:   the sheet would not open, or could not be closed from its tab.
    /// ELI18: A tab opens the sheet. The same tab closes it.
    /// </summary>
    [TestMethod]
    [TestCategory("Layout")]
    [DataRow(SheetDetent.Closed, SheetTab.Insights, SheetTab.Weather, SheetDetent.Peek)]
    [DataRow(SheetDetent.Half, SheetTab.Weather, SheetTab.Stats, SheetDetent.Half)]
    [DataRow(SheetDetent.Half, SheetTab.Stats, SheetTab.Stats, SheetDetent.Closed)]
    public void PressTab_OnATab_OpensSwitchesOrCloses(SheetDetent sheet, SheetTab tab, SheetTab press, SheetDetent next)
    {
        // Arrange
        var cur = (sheet, tab);

        // Act
        var said = LayoutModel.PressTab(cur, press);

        // Assert
        Assert.AreEqual((next, press), said);
    }

    /// <summary>
    /// What:  the heights of the sheet in different rooms.
    /// Why:   the sheet would cover the top bar or be shorter than its closed row.
    /// ELI18: Each step is taller than the one before and fits the room.
    /// </summary>
    [TestMethod]
    [TestCategory("Layout")]
    [DataRow(190.0)]
    [DataRow(452.0)]
    [DataRow(900.0)]
    public void DetentHeights_InARoom_GrowAndFit(double avail)
    {
        // Arrange
        // the data row

        // Act
        var h = LayoutModel.DetentHeights(avail);

        // Assert
        Assert.AreEqual(LayoutModel.DOCK_H, h[SheetDetent.Closed]);
        Assert.IsTrue(h[SheetDetent.Peek] >= h[SheetDetent.Closed] && h[SheetDetent.Half] >= h[SheetDetent.Peek] && h[SheetDetent.Full] >= h[SheetDetent.Half]);
        Assert.IsTrue(h[SheetDetent.Full] <= Math.Max(LayoutModel.DOCK_H, avail));
    }

    /// <summary>
    /// What:  what one Back press closes.
    /// Why:   Back would leave the run while a menu is still open.
    /// ELI18: Back closes the top layer first.
    /// </summary>
    [TestMethod]
    [TestCategory("Navigation")]
    [DataRow("speed", MenuId.Tools, true, false, SheetDetent.Half, ChromeLayer.Popover)]
    [DataRow(null, MenuId.View, true, false, SheetDetent.Half, ChromeLayer.Menu)]
    [DataRow(null, null, false, true, SheetDetent.Half, ChromeLayer.Panel)]
    [DataRow(null, null, false, false, SheetDetent.Peek, ChromeLayer.Sheet)]
    [DataRow(null, null, false, false, SheetDetent.Closed, null)]
    public void BackLayer_WithLayersOpen_NamesTheTopOne(string? popover, MenuId? menu, bool panel, bool pending, SheetDetent sheet, ChromeLayer? layer)
    {
        // Arrange
        var state = new ChromeState(popover, menu, panel, pending, sheet);

        // Act
        var said = LayoutModel.BackLayer(state);

        // Assert
        Assert.AreEqual(layer, said);
    }

    /// <summary>
    /// What:  which key presses stay with the control.
    /// Why:   typing a space in a field would play or pause the run.
    /// ELI18: A text field keeps all keys. Escape on a switch goes to the screen.
    /// </summary>
    [TestMethod]
    [TestCategory("Accessibility")]
    [DataRow("Escape", "INPUT", "radio", false)]
    [DataRow("Escape", "INPUT", "RANGE", false)]
    [DataRow("Escape", "INPUT", "text", true)]
    [DataRow("Escape", "SELECT", null, true)]
    [DataRow("Escape", "BUTTON", null, false)]
    [DataRow(" ", "INPUT", "checkbox", true)]
    [DataRow(" ", "BUTTON", null, false)]
    public void ControlOwnsKey_OnAControl_DecidesWhoGetsTheKey(string key, string tag, string? type, bool owns)
    {
        // Arrange
        // the data row

        // Act
        var said = LayoutModel.ControlOwnsKey(key, tag, type);

        // Assert
        Assert.AreEqual(owns, said);
    }
}
