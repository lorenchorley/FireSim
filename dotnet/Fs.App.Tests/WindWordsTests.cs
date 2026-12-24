// From src/ui/screens/sim/glyphWords.test.ts, windMapSwitch.test.ts and windDetailState.test.ts.
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

[TestClass]
public sealed class WindWordsTests
{
    private const string Tz = "Australia/Sydney";

    /// <summary>t = 0 is 14:00 in Sydney in January (UTC+11).</summary>
    private static double Abs(double t) => new DateTimeOffset(2026, 1, 15, 3, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() + t * 1000;

    private static GlyphAir Air(double? cellM = 133, double? airTime = 300, double shown = 300, bool diagnosed = false) => new(cellM, airTime, shown, diagnosed);

    private static GlyphStats Stats(int level = 3, string? idle = null, double cellPx = 45, string detail = "off") =>
        new() { Active = idle is null && level > 0, Idle = idle, Level = level, CellPx = cellPx, CellM = 133, Detail = detail };

    private static GlyphViewInput Input(bool on = true, bool has3d = true, bool available = true, GlyphStats? stats = null, bool noAir = false) => new()
    {
        Height = "100", On = on, Has3dView = has3d, Available = available, UnavailableReason = available ? null : "x",
        Stats = stats ?? Stats(), Air = noAir ? null : Air(), Tz = Tz, AbsTime = Abs,
    };

    private static string Detail(bool glyphs = true, string streaks = "off", string view = "orbit", GlyphStats? stats = null, AirKind air = AirKind.Prognostic)
    {
        var s = WindDetail.State(new WindDetailInput { GlyphsOn = glyphs, Streaks = streaks, ViewMode = view, Stats = stats, Air = air, Height = "fire" });
        return s.Visible ? $"{s.Level} {s.Kind} [{string.Join(',', s.Limits)}]" : "hidden";
    }

    /// <summary>
    /// What:  the seven wind-height chips, in order, with their words.
    /// Why:   a chip would name another height than the one it sets.
    /// ELI18: Each button says its height.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void HeightChips_All_AreNamedInOrder()
    {
        // Arrange
        // Act
        var chips = GlyphWords.HeightChips;

        // Assert
        CollectionAssert.AreEqual(new[] { "What the fire feels", "10 m", "50 m", "100 m", "300 m", "1 km", "2 km" }, chips.Select(c => c.Label).ToArray());
        CollectionAssert.AreEqual(new[] { "felt", "fire", "50", "100", "300", "1000", "2000" }, chips.Select(c => c.Value).ToArray());
    }

    /// <summary>
    /// What:  the first line of the caption gives the height, the model grid and the age of the air.
    /// Why:   a person would read old or coarse wind as fresh and fine.
    /// ELI18: The text says how old and how rough the wind is.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("100", 133d, 300d, 300d, false, "Wind at 100 m above the ground · model grid 133 m · air from 14:05.")]
    [DataRow("1000", 133d, 300d, 300d, false, "Wind at 1 km above the ground · model grid 133 m · air from 14:05.")]
    [DataRow("fire", 133d, 300d, 300d, true, "Wind about 10 m above open ground, as the model fits it to the terrain · model grid 133 m · air from 14:05.")]
    [DataRow("fire", 133d, 300d, 300d, false, "Wind about 10 m above open ground · model grid 133 m · air from 14:05.")]
    [DataRow("100", 133d, 300d, 540d, false, "Wind at 100 m above the ground · model grid 133 m · air from 14:05 (4 min before the time shown).")]
    [DataRow("100", 133d, null, 300d, false, "Wind at 100 m above the ground · model grid 133 m · air time not recorded.")]
    [DataRow("100", null, 300d, 300d, false, "Wind at 100 m above the ground · air from 14:05.")]
    [DataRow("100", 0d, 300d, 300d, false, "Wind at 100 m above the ground · air from 14:05.")]
    public void CaptionHeadline_AnAirPicture_SaysHeightGridAndAge(string height, double? cellM, double? airTime, double shown, bool diagnosed, string expected)
    {
        // Arrange
        var air = Air(cellM, airTime, shown, diagnosed);

        // Act
        var result = GlyphWords.CaptionHeadline(height, air, Tz, Abs);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  the air is called old only past the limit, and never of a negative age.
    /// Why:   every picture would carry an age warning, or none would.
    /// ELI18: The age shows only when the wind is old.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(300 + AirFacts.AirStaleS, "air from 14:05")]
    [DataRow(301 + AirFacts.AirStaleS, "air from 14:05 (2 min before the time shown)")]
    [DataRow(100d, "air from 14:05")]
    public void WindFromText_AnAge_IsSaidPastTheLimit(double shown, string expected)
    {
        // Arrange
        // Act
        var result = GlyphWords.WindFromText(300, shown, Tz, Abs);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  a diagnosed wind says what it leaves out, at every height.
    /// Why:   a person would think that the plume is in the wind.
    /// ELI18: The simple wind says that it has no smoke column.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("felt")]
    [DataRow("fire")]
    [DataRow("50")]
    [DataRow("2000")]
    public void Caption_ADiagnosedWind_SaysWhatItLeavesOut(string height)
    {
        // Arrange
        // Act
        var lines = GlyphWords.Caption(height, Air(diagnosed: true), null, Tz, Abs);

        // Assert
        CollectionAssert.Contains(lines, GlyphWords.DiagnosedLine);
    }

    /// <summary>
    /// What:  the smooth-fit line appears only when one cell covers more than 60 px.
    /// Why:   fine curves would look like fine data.
    /// ELI18: When you zoom a lot, the text says the curves add nothing.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(null, false)]
    [DataRow(45d, false)]
    [DataRow(60d, false)]
    [DataRow(60.5, true)]
    public void Caption_ACellSize_SaysSmoothFitPastSixtyPixels(double? cellPx, bool shown)
    {
        // Arrange
        // Act
        var lines = GlyphWords.Caption("100", Air(), cellPx, Tz, Abs);

        // Assert
        Assert.AreEqual(shown, lines.Contains(GlyphWords.SmoothFitLine));
    }

    /// <summary>
    /// What:  the line about the zoom says what is drawn or why nothing is.
    /// Why:   an empty map would look like calm air.
    /// ELI18: The text says why you see no arrows.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(0, null, "off", "Zoom in to see the wind arrows.")]
    [DataRow(1, null, "off", "Showing straight arrows. Zoom in for more.")]
    [DataRow(2, null, "off", "Showing straight arrows, closer together. Zoom in for flow lines.")]
    [DataRow(3, null, "moving", "Showing curved flow lines.")]
    [DataRow(4, null, "moving", "Showing moving streaks with small eddies. This is the most detailed level.")]
    [DataRow(4, null, "still", "Showing streaks with small eddies, standing still. This is the most detailed level.")]
    [DataRow(4, null, "paused", "Showing streaks with small eddies, paused to save battery. This is the most detailed level.")]
    [DataRow(4, null, "off", "Showing long flow lines.")]
    [DataRow(3, "eye-level", "off", "Not drawn at eye level. Go back to the map view.")]
    [DataRow(3, "no-wind", "off", "Waiting for the wind picture.")]
    [DataRow(4, "budget", "off", "Not drawn here: this view already uses all the phone can draw. Zoom out or switch a layer off.")]
    [DataRow(3, "off", "off", "")]
    public void GlyphLevelLine_TheStatistics_SayWhatIsDrawn(int level, string? idle, string detail, string expected)
    {
        // Arrange
        var stats = Stats(level, idle, detail: detail);

        // Act
        var result = GlyphWords.GlyphLevelLine(stats);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  the line under the switch shows only while it is off and usable.
    /// Why:   the words would stay over the caption.
    /// ELI18: The help text goes away when you use the switch.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(false, null, true)]
    [DataRow(true, null, false)]
    [DataRow(false, "Needs the 3-D view", false)]
    public void IntroFor_TheSwitchState_ShowsOnlyWhenOffAndUsable(bool on, string? reason, bool shown)
    {
        // Arrange
        // Act
        var result = GlyphWords.IntroFor(on, reason);

        // Assert
        Assert.AreEqual(shown ? GlyphWords.Intro : "", result);
    }

    /// <summary>
    /// What:  the 2-D map and a layer that is off show only the reason.
    /// Why:   a caption would describe wind that is not drawn.
    /// ELI18: No picture, no description.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(true, false, true, "Needs the 3-D view")]
    [DataRow(false, true, true, null)]
    [DataRow(false, true, false, "x")]
    public void View_NotDrawn_SaysOnlyTheReason(bool on, bool has3d, bool available, string? reason)
    {
        // Arrange
        // Act
        var view = GlyphWords.View(Input(on, has3d, available));

        // Assert
        Assert.AreEqual(reason, view.Reason);
        Assert.IsEmpty(view.Caption);
        Assert.AreEqual("", view.Level);
    }

    /// <summary>
    /// What:  "Colour the map by speed" writes the heat map and nothing else.
    /// Why:   the chip would change other layers.
    /// ELI18: The button only colours the map.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(true, "windSpeed")]
    [DataRow(false, "none")]
    public void Patch_TheChip_WritesOnlyTheOverlay(bool on, string overlay)
    {
        // Arrange
        // Act
        var patch = WindMapWords.Patch(on);

        // Assert
        Assert.AreEqual(new LayerChange { Overlay = overlay }, patch);
    }

    /// <summary>
    /// What:  the chip is greyed with the row's reason, and stays usable while it is on.
    /// Why:   a person could not switch the map off again.
    /// ELI18: A button that is on can always go off.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("none", false, "Needs a fire: mark one first", false, true, "Needs a fire: mark one first")]
    [DataRow("windSpeed", false, "Needs a fire: mark one first", true, false, "Needs a fire: mark one first")]
    [DataRow("none", true, null, false, false, "")]
    [DataRow("none", false, null, false, true, "Not available here")]
    public void ChipState_TheRowAvailability_DecidesTheChip(string overlay, bool ok, string? reason, bool pressed, bool disabled, string shown)
    {
        // Arrange
        // Act
        var state = WindMapWords.ChipState(overlay, ok, reason);

        // Assert
        Assert.AreEqual(new WindMapChipState(pressed, disabled, shown), state);
    }

    /// <summary>
    /// What:  the map follows the arrows' height, and the 10 m wind without them or without the fire's wind.
    /// Why:   the map and the arrows would show different heights.
    /// ELI18: The colours and the arrows use the same height.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(true, "300", "300")]
    [DataRow(false, "300", "fire")]
    [DataRow(true, "felt", "fire")]
    public void HeightNow_NoFireWind_FollowsTheArrowsElseTenMetres(bool glyphs, string height, string expected)
    {
        // Arrange
        var layers = new LayerState { WindGlyphs = glyphs, WindHeight = WindHeights.Value(height) };

        // Act
        var result = WindMapWords.HeightNow(layers, null);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  the chip is hidden when no wind mark is on, in the 2-D map, at eye level or while waiting.
    /// Why:   the chip would show with nothing to explain.
    /// ELI18: The chip shows only when wind is drawn.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("no-stats")]
    [DataRow("all-off")]
    [DataRow("eye-level")]
    [DataRow("waiting")]
    public void State_NothingToExplain_IsHidden(string kind)
    {
        // Arrange
        // Act
        var result = kind switch
        {
            "no-stats" => Detail(streaks: "surface", stats: null),
            "all-off" => Detail(glyphs: false, stats: Stats()),
            "eye-level" => Detail(view: "ground", stats: Stats(idle: "eye-level")),
            _ => Detail(stats: Stats(0, "no-wind")),
        };

        // Assert
        Assert.AreEqual("hidden", result);
    }

    /// <summary>
    /// What:  the step, the picture and its limits for each mix of arrows, streaks and zoom.
    /// Why:   the pips and the explanation would not match the map.
    /// ELI18: The dots show how much detail you see and why.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(true, "off", 1, null, 8d, "off", "1 Arrows [Zoom]")]
    [DataRow(true, "off", 3, null, 60d, "off", "3 Curves [Zoom]")]
    [DataRow(true, "off", 3, null, 61d, "off", "3 Curves [Zoom,Cells]")]
    [DataRow(true, "off", 4, null, 150d, "moving", "4 Detailed [Cells]")]
    [DataRow(true, "off", 4, null, 150d, "still", "4 Detailed [Cells,Still]")]
    [DataRow(true, "off", 4, null, 150d, "off", "3 Curves [Cells]")]
    [DataRow(false, "surface", 2, "off", 20d, "off", "1 Overview [Zoom]")]
    [DataRow(false, "volume", 2, "off", 20d, "off", "1 Volume []")]
    [DataRow(true, "surface", 2, null, 20d, "off", "2 Arrows [Zoom]")]
    [DataRow(true, "off", 3, "budget", 45d, "off", "0 None [Budget]")]
    [DataRow(true, "surface", 3, "budget", 45d, "off", "1 Overview [Budget,Zoom]")]
    [DataRow(true, "off", 0, null, 2d, "off", "0 None []")]
    public void State_AMixOfMarks_GivesStepPictureAndLimits(bool glyphs, string streaks, int level, string? idle, double cellPx, string detail, string expected)
    {
        // Arrange
        var stats = Stats(level, idle, cellPx, detail);

        // Act
        var result = Detail(glyphs, streaks, stats: stats);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  an estimated wind (the fast tier) says so at every step.
    /// Why:   an estimate would look like a simulation.
    /// ELI18: The simple wind says that it is a guess.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void State_ADiagnosedWind_SaysEstimated()
    {
        // Arrange
        // Act
        var result = Detail(stats: Stats(), air: AirKind.Diagnosed);

        // Assert
        Assert.AreEqual("3 Curves [Zoom,Estimated]", result);
    }
}
