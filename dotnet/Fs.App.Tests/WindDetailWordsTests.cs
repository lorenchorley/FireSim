// From src/ui/screens/sim/windDetailWords.test.ts and windDetailWords.felt.test.ts: the words of the Wind detail sheet.
using System.Text.RegularExpressions;
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

[TestClass]
public sealed partial class WindDetailWordsTests
{
    private static WindDetailState Picture(int level, DetailKind kind, params DetailLimit[] limits) => new(true, level, kind, limits, "k");

    private static IReadOnlyList<string> Lines(WindDetailState s, string height = "fire", double? cellM = 133.33, double? feltCellM = null) =>
        WindDetail.Words(s, GlyphWords.HeightLabel(height), height, cellM, feltCellM).Lines;

    private static readonly (int Level, DetailKind Kind)[] Pictures =
    [
        (0, DetailKind.None), (1, DetailKind.Arrows), (2, DetailKind.Arrows), (3, DetailKind.Curves), (4, DetailKind.Detailed), (1, DetailKind.Overview), (1, DetailKind.Volume),
    ];

    /// <summary>Every picture, at every height, with every set of limits and three cell sizes.</summary>
    private static IEnumerable<(WindDetailState State, string Height, IReadOnlyList<string> Lines)> All()
    {
        var limits = Enum.GetValues<DetailLimit>();
        foreach (var (level, kind) in Pictures)
            for (var mask = 0; mask < 1 << limits.Length; mask++)
                foreach (var height in WindHeights.All)
                    foreach (var cellM in new double?[] { null, 133.33, 266.7 })
                    {
                        var s = Picture(level, kind, [.. limits.Where((_, n) => (mask & (1 << n)) != 0)]);
                        yield return (s, height, Lines(s, height, cellM));
                    }
    }

    private static string Wrong(Func<WindDetailState, string, IReadOnlyList<string>, bool> right) =>
        string.Join(" | ", All().Where(x => !right(x.State, x.Height, x.Lines)).Take(5).Select(x => $"{x.State.Kind} {x.Height}: {string.Join(' ', x.Lines)}"));

    [GeneratedRegex("[—–!]|\\b(undefined|NaN|Infinity|null)\\b|\\[object|[A-Z]{4,}|  ")]
    private static partial Regex NotPlain();

    [GeneratedRegex("\\d+ (m|km)\\b")]
    private static partial Regex Measure();

    [GeneratedRegex("\\babout \\d+ (m|km)\\b")]
    private static partial Regex AboutMeasure();

    /// <summary>
    /// What:  the title of the sheet.
    /// Why:   the sheet would open with another name than its chip.
    /// ELI18: The sheet is called "Wind detail".
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_AnyPicture_IsTitledWindDetail()
    {
        // Arrange
        // Act
        var title = WindDetail.Words(Picture(3, DetailKind.Curves), "10 m", "fire", 133).Title;

        // Assert
        Assert.AreEqual("Wind detail", title);
    }

    /// <summary>
    /// What:  level 1, straight arrows, at the 10 m height.
    /// Why:   a person would not know which wind the arrows show.
    /// ELI18: The text says what you see and how high it is.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_StraightArrowsAtTenMetres_SaysTheStepAndTheHeight()
    {
        // Arrange
        // Act
        var lines = Lines(Picture(1, DetailKind.Arrows, DetailLimit.Zoom));

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Level 1 of 4: straight arrows.",
            "Wind about 10 m above open ground.",
            "Zoom in for more detail.",
        }, lines.ToArray());
    }

    /// <summary>
    /// What:  level 2, arrows closer together, at a height above the ground.
    /// Why:   a high wind would read as the wind at the ground.
    /// ELI18: The text says the wind is up in the air.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_CloserArrowsAtAHeight_SaysTheHeightAboveTheGround()
    {
        // Arrange
        // Act
        var lines = Lines(Picture(2, DetailKind.Arrows, DetailLimit.Zoom), "100");

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Level 2 of 4: straight arrows, closer together.",
            "Wind at about 100 m above the ground.",
            "Zoom in for more detail.",
        }, lines.ToArray());
    }

    /// <summary>
    /// What:  level 3 says the model's cell once it is wide on the screen.
    /// Why:   smooth curves would look like detail that the model does not have.
    /// ELI18: The text says that the curves are a smooth guess between points.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_CurvesOverWideCells_SaysTheSmoothFit()
    {
        // Arrange
        // Act
        var lines = Lines(Picture(3, DetailKind.Curves, DetailLimit.Zoom, DetailLimit.Cells), "300");

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Level 3 of 4: curved flow lines.",
            "Wind at about 300 m above the ground.",
            "Zoom in for more detail.",
            "The air model works on cells about 133 m wide. Between its points the wind is a smooth fit.",
        }, lines.ToArray());
    }

    /// <summary>
    /// What:  level 4 says what comes from the model and what is added for looks.
    /// Why:   a person would take the small eddies for calculated wind.
    /// ELI18: The small swirls are decoration, and the text says so.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_TheDetailedStreaks_SayWhatIsAddedForLooks()
    {
        // Arrange
        // Act
        var lines = Lines(Picture(4, DetailKind.Detailed, DetailLimit.Cells));

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Level 4 of 4: detailed streaks.",
            "Wind about 10 m above open ground.",
            "This is the most detailed level.",
            "Direction and speed come from the air model, which works on cells about 133 m wide.",
            "Where the ground rises or trees stand, the streaks bend around them, and small eddies are added behind them. These bends and eddies are added for looks, from the shape of the ground and the trees. The streaks also move faster than the real wind so that you can see them.",
        }, lines.ToArray());
    }

    /// <summary>
    /// What:  standing streaks over an estimated wind.
    /// Why:   a person would take the estimate for a simulation, or the still picture for a fault.
    /// ELI18: The text says why the lines do not move and that the wind is a guess.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_StillStreaksOnAnEstimatedWind_SayBoth()
    {
        // Arrange
        // Act
        var lines = Lines(Picture(4, DetailKind.Detailed, DetailLimit.Cells, DetailLimit.Estimated, DetailLimit.Still), "1000", 266.7);

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Level 4 of 4: detailed streaks.",
            "Wind at about 1 km above the ground.",
            "This is the most detailed level.",
            "Direction and speed come from the air model, which works on cells about 267 m wide.",
            WindDetail.EddiesLine,
            "The fast tier's wind is estimated from the forecast and the shape of the ground. It is not simulated.",
            "Your phone is set to reduce motion, so the streaks stand still.",
        }, lines.ToArray());
    }

    /// <summary>
    /// What:  the pause line comes last and says what to do.
    /// Why:   stopped streaks would look like a fault with no way out.
    /// ELI18: Touch the screen and the lines move again.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_PausedStreaks_SayHowToMoveThemAgain()
    {
        // Arrange
        // Act
        var lines = Lines(Picture(4, DetailKind.Detailed, DetailLimit.Cells, DetailLimit.Paused));

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Level 4 of 4: detailed streaks.",
            "Wind about 10 m above open ground.",
            "This is the most detailed level.",
            "Direction and speed come from the air model, which works on cells about 133 m wide.",
            WindDetail.EddiesLine,
            "The streaks paused to save battery. Touch the screen to move them again.",
        }, lines.ToArray());
    }

    /// <summary>
    /// What:  streaks over the whole area with motion reduced.
    /// Why:   the old streaks would stand still with no reason given.
    /// ELI18: The phone asks for less motion, and the text says so.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_StillOverviewStreaks_SayWhyTheyDoNotMove()
    {
        // Arrange
        // Act
        var lines = Lines(Picture(1, DetailKind.Overview, DetailLimit.Zoom, DetailLimit.Still));

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Level 1 of 4: moving streaks over the whole area.",
            WindDetail.OverviewLine,
            WindDetail.ZoomLine,
            "Your phone is set to reduce motion, so the streaks stand still.",
        }, lines.ToArray());
    }

    /// <summary>
    /// What:  streaks over the whole area do not get finer with the zoom.
    /// Why:   a person would zoom and wait for detail that does not come.
    /// ELI18: These lines stay the same until you are very close.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_OverviewStreaks_SayTheyDoNotFollowTheZoom()
    {
        // Arrange
        // Act
        var lines = Lines(Picture(1, DetailKind.Overview, DetailLimit.Zoom));

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Level 1 of 4: moving streaks over the whole area.",
            "These streaks do not get more detailed as you zoom in, until the closest level.",
            "Zoom in for more detail.",
        }, lines.ToArray());
    }

    /// <summary>
    /// What:  the streaks through the air say no more about the zoom.
    /// Why:   an advice to zoom would promise detail that does not exist.
    /// ELI18: The text only names what you see.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_StreaksThroughTheAir_OnlyNameThePicture()
    {
        // Arrange
        // Act
        var lines = Lines(Picture(1, DetailKind.Volume));

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Level 1 of 4: moving streaks through the air.",
        }, lines.ToArray());
    }

    /// <summary>
    /// What:  level 0 says that nothing is drawn and how to get arrows.
    /// Why:   the sheet would be empty for a person who sees no arrows.
    /// ELI18: Zoom in to see the arrows.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_NothingDrawn_SaysToZoomIn()
    {
        // Arrange
        // Act
        var lines = Lines(Picture(0, DetailKind.None));

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Nothing is drawn at this zoom.",
            "Zoom in to see the wind arrows.",
        }, lines.ToArray());
    }

    /// <summary>
    /// What:  a full view gives its own reason in the place of the zoom advice.
    /// Why:   a person would zoom in although the view is full.
    /// ELI18: The phone cannot draw more, and the text says what to do.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_AFullView_SaysWhatToDo()
    {
        // Arrange
        // Act
        var lines = Lines(Picture(0, DetailKind.None, DetailLimit.Budget));

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Nothing is drawn at this zoom.",
            "Not drawn here: this view already uses all the phone can draw. Zoom out or switch a layer off.",
        }, lines.ToArray());
    }

    /// <summary>
    /// What:  the streaks that are drawn and the reason why the arrows are not.
    /// Why:   one of the two would be hidden.
    /// ELI18: The text says what you see and why the arrows are not there.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_StreaksWhileTheArrowsDoNotFit_GivePictureAndReason()
    {
        // Arrange
        // Act
        var lines = Lines(Picture(1, DetailKind.Overview, DetailLimit.Budget, DetailLimit.Zoom));

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Level 1 of 4: moving streaks over the whole area.",
            WindDetail.OverviewLine,
            WindDetail.ZoomLine,
            GlyphWords.BudgetLine,
        }, lines.ToArray());
    }

    /// <summary>
    /// What:  an estimated wind says after the cells that it is not simulated.
    /// Why:   an estimate would read as a simulation.
    /// ELI18: The text says the wind is a guess from the forecast and the ground.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_AnEstimatedWindOfUnknownCell_SaysLargeCells()
    {
        // Arrange
        // Act
        var lines = Lines(Picture(3, DetailKind.Curves, DetailLimit.Zoom, DetailLimit.Cells, DetailLimit.Estimated), "fire", null);

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Level 3 of 4: curved flow lines.",
            "Wind about 10 m above open ground.",
            "Zoom in for more detail.",
            "The air model works on large cells. Between its points the wind is a smooth fit.",
            WindDetail.EstimatedLine,
        }, lines.ToArray());
    }

    /// <summary>
    /// What:  the cell is said in whole metres, and as "large cells" when it is not known.
    /// Why:   the sheet would show "NaN m" or a false size.
    /// ELI18: The text gives a round size, or says the squares are large.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(133.33, "cells about 133 m wide")]
    [DataRow(99.6, "cells about 100 m wide")]
    [DataRow(null, "large cells")]
    [DataRow(0d, "large cells")]
    [DataRow(-5d, "large cells")]
    [DataRow(double.NaN, "large cells")]
    [DataRow(double.PositiveInfinity, "large cells")]
    public void Words_ACellSize_IsRoundedOrSaidAsLarge(double? cellM, string expected)
    {
        // Arrange
        var s = Picture(4, DetailKind.Detailed, DetailLimit.Cells);

        // Act
        var line = Lines(s, "fire", cellM)[3];

        // Assert
        Assert.AreEqual($"Direction and speed come from the air model, which works on {expected}.", line);
    }

    /// <summary>
    /// What:  the felt wind is said in its own cells, and the fit is the fire model's.
    /// Why:   the air model would be named for a wind that it did not give.
    /// ELI18: This wind comes from the fire model, on small squares.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_CurvesOfTheFeltWind_SayItsCells()
    {
        // Arrange
        // Act
        var lines = Lines(Picture(3, DetailKind.Curves, DetailLimit.Zoom, DetailLimit.Cells), "felt", 133.33, 60);

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Level 3 of 4: curved flow lines.",
            "The wind the fire feels, in cells about 60 m wide.",
            WindDetail.ZoomLine,
            "The wind the fire model uses is in cells about 60 m wide. Between its points the wind is a smooth fit.",
        }, lines.ToArray());
    }

    /// <summary>
    /// What:  level 4 of the felt wind names the air model and the fire model's additions.
    /// Why:   a person would not know that the fire changes this wind.
    /// ELI18: The fire and the slopes change this wind, and the text says so.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_TheDetailedFeltWind_SaysWhatTheFireModelAdds()
    {
        // Arrange
        // Act
        var lines = Lines(Picture(4, DetailKind.Detailed, DetailLimit.Cells), "felt", 133.33, 60);

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Level 4 of 4: detailed streaks.",
            "The wind the fire feels, in cells about 60 m wide.",
            WindDetail.MostDetailedLine,
            "Direction and speed come from the air model, with the fire model's slope flow and the fire's own effect on the wind added, in cells about 60 m wide.",
            WindDetail.EddiesLine,
        }, lines.ToArray());
    }

    /// <summary>
    /// What:  the felt cell comes from the layer, and is 60 m when the layer has not said.
    /// Why:   a wrong size would be given for another terrain.
    /// ELI18: The size of the small squares comes from the map.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(80d, "80")]
    [DataRow(null, "60")]
    public void Words_TheFeltCell_ComesFromTheLayerElseSixty(double? feltCellM, string expected)
    {
        // Arrange
        var s = Picture(1, DetailKind.Arrows, DetailLimit.Zoom);

        // Act
        var line = Lines(s, "felt", 133.33, feltCellM)[1];

        // Assert
        Assert.AreEqual($"The wind the fire feels, in cells about {expected} m wide.", line);
    }

    /// <summary>
    /// What:  no line, in any picture, has a dash, a shout or a missing value, and each line is a sentence.
    /// Why:   a broken sentence in a rare picture would go unseen.
    /// ELI18: All the sentences are clean and complete.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_EveryPictureHeightAndLimit_ArePlainSentences()
    {
        // Arrange
        // Act
        var bad = Wrong((_, _, lines) => lines.Count > 0 && lines.All(l => !NotPlain().IsMatch(l) && char.IsUpper(l[0]) && l.EndsWith('.')));

        // Assert
        Assert.AreEqual("", bad);
    }

    /// <summary>
    /// What:  a height or a cell size is always said with "about".
    /// Why:   a model value would read as an exact measurement.
    /// ELI18: The numbers are not exact, and the text says "about".
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_EveryNumber_IsSaidAsAbout()
    {
        // Arrange
        // Act
        var bad = Wrong((_, _, lines) => lines.All(l => !Measure().IsMatch(l) || AboutMeasure().IsMatch(l)));

        // Assert
        Assert.AreEqual("", bad);
    }

    /// <summary>
    /// What:  the first line says the step reached, or that nothing is drawn, and no line is said twice.
    /// Why:   the sheet would repeat itself or start with a detail.
    /// ELI18: The first sentence says how much you see.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_EveryPicture_StartsWithTheStepAndRepeatsNothing()
    {
        // Arrange
        // Act
        var bad = Wrong((s, _, lines) => lines[0] == WindDetail.LevelLine(s.Level, s.Kind) && lines.Distinct().Count() == lines.Count);

        // Assert
        Assert.AreEqual("", bad);
    }

    /// <summary>
    /// What:  the eddies are said to be added for looks in the detailed picture, and are not spoken of in any other.
    /// Why:   a person would take decoration for a calculation.
    /// ELI18: Only the finest picture has swirls, and it says they are for looks.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_EveryPicture_SpeaksOfEddiesOnlyForTheDetailedStreaks()
    {
        // Arrange
        // Act
        var bad = Wrong((s, _, lines) => s.Kind == DetailKind.Detailed ? lines.Contains(WindDetail.EddiesLine) : !string.Join(' ', lines).Contains("eddies") && !string.Join(' ', lines).Contains("bend"));

        // Assert
        Assert.AreEqual("", bad);
    }

    /// <summary>
    /// What:  each limit that is on has its line, and a limit that is off has none.
    /// Why:   a reason would be missing, or a false reason given.
    /// ELI18: Each problem has one sentence.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_ALimit_HasItsLineExactlyWhenOn()
    {
        // Arrange
        (DetailLimit Limit, string Line)[] said = [(DetailLimit.Budget, GlyphWords.BudgetLine), (DetailLimit.Estimated, WindDetail.EstimatedLine), (DetailLimit.Still, WindDetail.StillLine), (DetailLimit.Paused, WindDetail.PausedLine), (DetailLimit.Zoom, WindDetail.ZoomLine)];

        // Act
        var bad = Wrong((s, _, lines) => said.All(x => lines.Contains(x.Line) == s.Limits.Contains(x.Limit)));

        // Assert
        Assert.AreEqual("", bad);
    }

    /// <summary>
    /// What:  the most detailed level is said for the detailed streaks only, when there is no more to zoom.
    /// Why:   the sheet would promise or deny more detail wrongly.
    /// ELI18: Only the finest picture says it is the finest.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_EveryPicture_SaysMostDetailedOnlyForTheDetailedStreaks()
    {
        // Arrange
        // Act
        var bad = Wrong((s, _, lines) => lines.Contains(WindDetail.MostDetailedLine) == (s.Kind == DetailKind.Detailed && !s.Limits.Contains(DetailLimit.Zoom)));

        // Assert
        Assert.AreEqual("", bad);
    }

    /// <summary>
    /// What:  the height is said as the chip says it, for arrows, curves and detailed streaks only.
    /// Why:   the sheet would name another height than the chip.
    /// ELI18: The sheet and the button use the same words.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Words_EveryPictureWithMarks_SaysTheHeightOfTheChip()
    {
        // Arrange
        static string Where(string height) => height switch
        {
            "fire" => "Wind about 10 m above open ground.",
            "felt" => "The wind the fire feels, in cells about 60 m wide.",
            _ => $"Wind at about {GlyphWords.HeightLabel(height)} above the ground.",
        };

        // Act
        var bad = Wrong((s, height, lines) =>
        {
            var found = lines.FirstOrDefault(l => l.StartsWith("Wind about ", StringComparison.Ordinal) || l.StartsWith("Wind at about ", StringComparison.Ordinal) || l.StartsWith("The wind the fire feels", StringComparison.Ordinal));
            return found == (s.Kind is DetailKind.Arrows or DetailKind.Curves or DetailKind.Detailed ? Where(height) : null);
        });

        // Assert
        Assert.AreEqual("", bad);
    }

    /// <summary>
    /// What:  the felt wind has its own cell for the smooth-fit limit: 100 px of the model cell is 45 px of a 60 m cell.
    /// Why:   the limit would be said for the wrong wind.
    /// ELI18: The finer wind has smaller squares on the screen.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("felt", 100d, 3, "off", false)]
    [DataRow("fire", 100d, 3, "off", true)]
    [DataRow("felt", 160d, 3, "off", true)]
    [DataRow("felt", 100d, 4, "moving", true)]
    public void State_ACellOnScreen_GivesTheCellsLimitByTheWindDrawn(string height, double cellPx, int level, string detail, bool limited)
    {
        // Arrange
        var stats = new GlyphStats { Active = true, Level = level, CellPx = cellPx, CellM = 133.33, DataCellM = 60, Detail = detail };

        // Act
        var s = WindDetail.State(new WindDetailInput { GlyphsOn = true, Stats = stats, Air = AirKind.Prognostic, Height = height });

        // Assert
        Assert.AreEqual(limited, s.Limits.Contains(DetailLimit.Cells));
    }
}
