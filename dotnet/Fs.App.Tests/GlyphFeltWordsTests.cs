// From src/ui/screens/sim/glyphWords.felt.test.ts: the words of "What the fire feels".
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

[TestClass]
public sealed class GlyphFeltWordsTests
{
    private const string Tz = "Australia/Sydney";

    /// <summary>t = 0 is 14:00 in Sydney in January (UTC+11).</summary>
    private static double Abs(double t) => new DateTimeOffset(2026, 1, 15, 3, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() + t * 1000;

    private static readonly FeltAir Felt = new(60, 300);
    private static readonly string[] Heights = [.. WindHeights.All];
    private static readonly string[] Numbered = ["50", "100", "300", "1000", "2000"];

    private static GlyphAir Air(double airTime = 300, double shown = 300, bool diagnosed = false) => new(133, airTime, shown, diagnosed, Felt);

    private static GlyphAir NoFelt() => Air() with { Felt = null };

    private static List<string> Caption(string height, GlyphAir air, double? cellPx = null) => GlyphWords.Caption(height, air, cellPx, Tz, Abs);

    private static string Headline(string height, GlyphAir air) => GlyphWords.CaptionHeadline(height, air, Tz, Abs);

    private static GlyphStats Stats(double cellPx = 100, double? dataCellM = null) =>
        new() { Active = true, Level = 3, CellPx = cellPx, CellM = 133.33, DataCellM = dataCellM, Detail = "off" };

    private static GlyphViewInput Input(bool on = true, bool mapOn = false, string mapReason = "", GlyphStats? stats = null, GlyphAir? air = null, bool noAir = false) => new()
    {
        Height = "felt", On = on, Has3dView = true, Available = true, MapOn = mapOn, MapReason = mapReason,
        Stats = stats ?? Stats(dataCellM: 60), Air = noAir ? null : air ?? Air(), Tz = Tz, AbsTime = Abs,
    };

    /// <summary>
    /// What:  the labels of the felt height and of the other heights.
    /// Why:   the chip would carry another name than the one the caption and the legend use.
    /// ELI18: Each height has its name.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("felt", "What the fire feels")]
    [DataRow("fire", "10 m")]
    [DataRow("50", "50 m")]
    [DataRow("1000", "1 km")]
    public void HeightLabel_AHeight_IsNamed(string height, string expected)
    {
        // Arrange
        // Act
        var label = GlyphWords.HeightLabel(height);

        // Assert
        Assert.AreEqual(expected, label);
    }

    /// <summary>
    /// What:  only the exact value of a chip is read back as a height.
    /// Why:   a wrong word from a saved choice would set a height that does not exist.
    /// ELI18: The program accepts only the names that it knows.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("felt", "felt")]
    [DataRow("Felt", null)]
    public void HeightOf_AChipValue_IsReadExactly(string value, string? expected)
    {
        // Arrange
        // Act
        var height = GlyphWords.HeightOf(value);

        // Assert
        Assert.AreEqual(expected, height);
    }

    /// <summary>
    /// What:  the legend title words of the felt height.
    /// Why:   the map legend would name another wind than the one drawn.
    /// ELI18: The legend says "the fire feels".
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void LegendHeightWords_Felt_SayTheFireFeels()
    {
        // Arrange
        // Act
        var words = GlyphWords.LegendHeightWords("felt");

        // Assert
        Assert.AreEqual("the fire feels", words);
    }

    /// <summary>
    /// What:  the first line takes the cell and the time from the felt picture, not from the air.
    /// Why:   a person would read the age and the grid of another wind.
    /// ELI18: The first line says how old and how fine this wind is.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(60d, 300d, 300d, 300d, "Wind the fire feels · 60 m cells · air from 14:05.")]
    [DataRow(80d, 240d, 0d, 300d, "Wind the fire feels · 80 m cells · air from 14:04.")]
    [DataRow(60d, 300d, 300d, 540d, "Wind the fire feels · 60 m cells · air from 14:05 (4 min before the time shown).")]
    public void CaptionHeadline_Felt_NamesTheWindTheCellAndTheAge(double cell, double feltTime, double airTime, double shown, string expected)
    {
        // Arrange
        var air = Air(airTime, shown) with { Felt = new(cell, feltTime) };

        // Act
        var line = Headline("felt", air);

        // Assert
        Assert.AreEqual(expected, line);
    }

    /// <summary>
    /// What:  the caption says what the numbers are and that they are not a measurement.
    /// Why:   a person would take a model value for a reading.
    /// ELI18: The text says that the computer calculated the wind.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Caption_Felt_SaysItIsNotAMeasurement()
    {
        // Arrange
        // Act
        var lines = Caption("felt", Air());

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Wind the fire feels · 60 m cells · air from 14:05.",
            "The wind the fire model uses in each 60 m cell: slope flow, lee eddies and the fire's own effect on the wind are included. It is not a measurement.",
            "On a calm night much of it is air draining downhill.",
        }, lines);
    }

    /// <summary>
    /// What:  on the fast model the diagnosed line comes first and the once-a-minute line follows the explanation.
    /// Why:   a person would think that the fast model has a plume and updates all the time.
    /// ELI18: The quick model tells what it leaves out.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Caption_FeltOnTheFastModel_AddsItsTwoLines()
    {
        // Arrange
        // Act
        var lines = Caption("felt", Air(diagnosed: true));

        // Assert
        CollectionAssert.AreEqual(new[] { "Wind the fire feels · 60 m cells · air from 14:05.", GlyphWords.DiagnosedLine, GlyphWords.FeltLine(60), "On the fast model it is refitted once a minute.", GlyphWords.FeltNightLine }, lines);
    }

    /// <summary>
    /// What:  the calm-night sentence about air that drains downhill is said for the felt wind only.
    /// Why:   another wind, or a missing picture, would get a claim that was not checked for it.
    /// ELI18: This sentence is only for this wind.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Caption_AnotherWind_DoesNotSayTheDrainingSentence()
    {
        // Arrange
        var others = Heights.Where(h => h != "felt").Select(h => Caption(h, Air())).Append(Caption("felt", NoFelt()));

        // Act
        var said = others.Count(lines => lines.Contains(GlyphWords.FeltNightLine));

        // Assert
        Assert.AreEqual(0, said);
    }

    /// <summary>
    /// What:  the smooth-fit line follows the cell that it is given: over 60 pixels only.
    /// Why:   smooth curves would look like detail that the model does not have.
    /// ELI18: When you zoom in much, the text says that the curves are a smooth guess.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(61d, true)]
    [DataRow(60d, false)]
    public void Caption_FeltACellSize_SaysSmoothFitPastSixtyPixels(double cellPx, bool shown)
    {
        // Arrange
        // Act
        var lines = Caption("felt", Air(), cellPx);

        // Assert
        Assert.AreEqual(shown, lines.Contains(GlyphWords.SmoothFitLine));
    }

    /// <summary>
    /// What:  the 10 m caption points to the felt wind only when the picture has it.
    /// Why:   the text would send a person to a choice that shows nothing new.
    /// ELI18: The text suggests the other wind only when it exists.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(true, "On a calm night the fire can feel much less wind than this in places, and much more in others. Choose What the fire feels to see it.")]
    [DataRow(false, "On a calm night the fire can feel much less wind than this in places, and much more in others.")]
    public void Caption_TenMetres_PointsToTheFeltWindWhenThere(bool hasFelt, string expected)
    {
        // Arrange
        var air = hasFelt ? Air() : NoFelt();

        // Act
        var lines = Caption("fire", air);

        // Assert
        CollectionAssert.AreEqual(new[] { Headline("fire", air), expected }, lines);
    }

    /// <summary>
    /// What:  a numbered height has no calm-night sentence.
    /// Why:   a wind high above the ground would carry a warning about the ground.
    /// ELI18: The high winds do not talk about calm nights.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Caption_ANumberedHeight_HasNoCalmNightSentence()
    {
        // Arrange
        // Act
        var said = Numbered.Count(h => string.Join('\n', Caption(h, Air())).Contains("calm night", StringComparison.Ordinal));

        // Assert
        Assert.AreEqual(0, said);
    }

    /// <summary>
    /// What:  with no felt wind in the picture, the 10 m wind is named, and the caption says so.
    /// Why:   a person would read the 10 m wind as the wind the fire feels.
    /// ELI18: When the wind is not there, the text says which wind you see.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Caption_FeltMissing_SaysTheTenMetreWindIsShown()
    {
        // Arrange
        // Act
        var lines = Caption("felt", NoFelt());

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Wind about 10 m above open ground · model grid 133 m · air from 14:05.",
            "The wind the fire feels is not in this picture, so the 10 m wind is shown.",
            GlyphWords.GroundLine,
        }, lines);
    }

    /// <summary>
    /// What:  every caption line ends in a full stop and has no em or en dash.
    /// Why:   the plain wording rule of the application would break without anyone seeing it.
    /// ELI18: The sentences are simple and complete.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Caption_EveryHeightAndAir_IsPlainWords()
    {
        // Arrange
        GlyphAir[] airs = [Air(), Air(diagnosed: true), NoFelt(), Air() with { Felt = new(50, 0) }];
        string[] words = [GlyphWords.FeltFastLine, GlyphWords.FeltMissingLine, GlyphWords.MapColouredLine, GlyphWords.GroundLineChoose, GlyphWords.FeltLine(60)];

        // Act
        var bad = airs.SelectMany(a => Heights.SelectMany(h => Caption(h, a, 200))).Where(l => !l.EndsWith('.'))
            .Concat(airs.SelectMany(a => Heights.SelectMany(h => Caption(h, a, 200))).Concat(words).Where(l => l.Contains('—') || l.Contains('–')));

        // Assert
        Assert.AreEqual("", string.Join(" | ", bad));
    }

    /// <summary>
    /// What:  the data cell is the model cell, or for the felt wind the finer cell scaled from it.
    /// Why:   the smooth-fit line would be judged on the wrong cell.
    /// ELI18: The finer wind has smaller squares on the screen.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(false, 60d, 45d)]
    [DataRow(true, 60d, 45d * 60 / 133.33)]
    [DataRow(true, null, 45d)]
    public void DataCellPx_TheStatistics_GiveTheCellOfTheDataOnScreen(bool felt, double? dataCellM, double expected)
    {
        // Arrange
        var stats = Stats(45, dataCellM);

        // Act
        var px = GlyphWords.DataCellPx(stats, felt);

        // Assert
        Assert.AreEqual(expected, px!.Value, 1e-9);
    }

    /// <summary>
    /// What:  the reason why the map cannot be coloured is the last caption line, and only when there is a caption.
    /// Why:   the greyed chip would give no reason, or a reason would stand alone.
    /// ELI18: The text says why the colour button is off.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(true, false, true)]
    [DataRow(true, true, false)]
    [DataRow(false, false, false)]
    public void View_AMapReason_IsTheLastLineOfACaption(bool on, bool noAir, bool shown)
    {
        // Arrange
        const string reason = "Colour the map by speed. Needs a fire: mark one first.";

        // Act
        var caption = GlyphWords.View(Input(on: on, mapReason: reason, noAir: noAir)).Caption;

        // Assert
        Assert.AreEqual(shown, caption.Count > 0 && caption[^1] == reason);
    }

    /// <summary>
    /// What:  the line about the coloured ground is added only while the ground is coloured, and only with a caption.
    /// Why:   the text would speak of colours that are not on the map.
    /// ELI18: The text mentions colours only when you see them.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(true, false, true)]
    [DataRow(false, false, false)]
    [DataRow(true, true, false)]
    public void View_TheMapColoured_AddsItsLine(bool mapOn, bool noAir, bool shown)
    {
        // Arrange
        // Act
        var caption = GlyphWords.View(Input(mapOn: mapOn, noAir: noAir)).Caption;

        // Assert
        Assert.AreEqual(shown, caption.Contains("The ground is coloured by wind speed at this height; the legend shows the colours."));
    }

    /// <summary>
    /// What:  the smooth fit is judged on the 60 m cell when the felt wind is drawn, and on the model cell when it is not.
    /// Why:   the warning would come too early, or not come at all.
    /// ELI18: The program measures the squares of the wind that it draws.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(100d, true, false)]
    [DataRow(160d, true, true)]
    [DataRow(100d, false, true)]
    public void View_TheLayerStatistics_JudgeTheSmoothFitOnTheDataCell(double cellPx, bool hasFelt, bool shown)
    {
        // Arrange
        var input = Input(stats: Stats(cellPx, hasFelt ? 60 : null), air: hasFelt ? Air() : NoFelt());

        // Act
        var caption = GlyphWords.View(input).Caption;

        // Assert
        Assert.AreEqual(shown, caption.Contains(GlyphWords.SmoothFitLine));
    }
}
