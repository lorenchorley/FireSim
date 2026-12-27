// Settings, Performance on a phone: the qualities, one press, the test of the phone and its warmth (Fs.App/PhonePicture.cs).
using System.Text.Json.Nodes;
using Fs.App.Contracts;
using Fs.Map;

namespace Fs.App.Tests;

[TestClass]
public sealed class PhoneModelTests
{
    private static PictureCost[] Costs(double full, double threeQuarters, double half) => [new(1, full, full), new(0.75, threeQuarters, threeQuarters), new(0.5, half, half)];

    /// <summary>
    /// What:  the quality that the test of the phone proposes.
    /// Why:   a slow phone would be sent to the best picture.
    /// ELI18: The test measures the time of a picture. A fast phone gets the best picture, a slow one saves work.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(14, 9, 5, PhoneQuality.Best, 100)]
    [DataRow(22, 15, 9, PhoneQuality.Balanced, 100)]
    [DataRow(30, 22, 12, PhoneQuality.Balanced, 75)]
    [DataRow(60, 40, 23, PhoneQuality.Battery, 50)]
    public void Propose_MeasuredTimes_GivesTheQuality(double full, double threeQuarters, double half, PhoneQuality quality, int sharpness)
    {
        // Arrange
        var costs = Costs(full, threeQuarters, half);

        // Act
        var proposal = PhoneModel.Propose(costs);

        // Assert
        Assert.AreEqual((quality, sharpness), (proposal.Quality, proposal.Picture.Sharpness));
    }

    /// <summary>
    /// What:  what holds when only the older settings were saved.
    /// Why:   an update would change the picture of people who never opened the new section.
    /// ELI18: The person chose something in an older version. The new version draws the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(PerformanceMode.Auto, PictureQuality.Auto, PhoneQuality.Automatic, null)]
    [DataRow(PerformanceMode.Quality, PictureQuality.Auto, PhoneQuality.Automatic, "high")]
    [DataRow(PerformanceMode.Auto, PictureQuality.Low, PhoneQuality.Automatic, "low")]
    [DataRow(PerformanceMode.Battery, PictureQuality.High, PhoneQuality.Battery, "high")]
    public void Resolve_OnlyOlderSettings_DrawsAsBefore(PerformanceMode performance, PictureQuality older, PhoneQuality quality, string? tier)
    {
        // Arrange
        var settings = new Settings { Performance = performance, PictureQuality = older };

        // Act
        var now = PhoneModel.Resolve(settings, null);

        // Assert
        Assert.AreEqual((quality, tier), (now.Quality, now.Tier));
    }

    /// <summary>
    /// What:  one changed control makes the quality "My own".
    /// Why:   Settings would show "Balanced" while the phone draws something else.
    /// ELI18: A person changes one control. The choice is now the person's own.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Change_OneControl_BecomesMyOwn()
    {
        // Arrange
        var settings = new Settings { Phone = new PhoneChoice { Quality = PhoneQuality.Balanced } };

        // Act
        var next = PhoneModel.Change(settings, PhoneModel.Resolve(settings, null), p => p with { Fps = 15 });

        // Assert
        Assert.AreEqual((PhoneQuality.Own, 15), (next.Phone.Quality!.Value, next.Phone.Own!.Fps));
    }

    /// <summary>
    /// What:  changing the control back gives the quality again.
    /// Why:   "My own" would stay although nothing differs.
    /// ELI18: The person changes a control and changes it back. The first quality holds again.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Change_BackToTheQuality_IsTheQualityAgain()
    {
        // Arrange
        var own = new Settings { Phone = new PhoneChoice { Quality = PhoneQuality.Own, Own = new PhonePicture { Fps = 15 } } };

        // Act
        var next = PhoneModel.Change(own, PhoneModel.Resolve(own, null), p => p with { Fps = 30 });

        // Assert
        Assert.AreEqual(PhoneQuality.Balanced, next.Phone.Quality);
    }

    /// <summary>
    /// What:  choosing the land ends the older picture setting.
    /// Why:   the person would choose "Simple" and the map would still draw "High" from an old setting.
    /// ELI18: An old setting and a new one speak of the same thing. The new one wins.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Change_TheLand_EndsTheOlderSetting()
    {
        // Arrange
        var settings = new Settings { PictureQuality = PictureQuality.High };

        // Act
        var next = PhoneModel.Change(settings, PhoneModel.Resolve(settings, null), p => p with { Land = PartLevel.Simple });

        // Assert
        Assert.AreEqual((PictureQuality.Auto, "medium"), (next.PictureQuality, PhoneModel.Resolve(next, null, "medium").Tier));
    }

    /// <summary>
    /// What:  the map's detail for a level of the land.
    /// Why:   "Simple" could ask a weak phone for more than it can do.
    /// ELI18: The map has three levels of detail. Each choice of the person means one of them.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(PartLevel.Off, "high", "low")]
    [DataRow(PartLevel.Simple, "high", "medium")]
    [DataRow(PartLevel.Simple, "low", "low")]
    [DataRow(PartLevel.Full, "low", "high")]
    public void TierOf_LevelOfTheLand_GivesTheDetailOfTheMap(PartLevel land, string guess, string expected)
    {
        // Arrange, Act
        var tier = PhoneModel.TierOf(land, guess);

        // Assert
        Assert.AreEqual(expected, tier);
    }

    /// <summary>
    /// What:  what is lowered while the phone is warm.
    /// Why:   a hot phone slows down by itself, and then the simulation gets slow too.
    /// ELI18: The phone gets warm. The picture becomes simpler, so that the phone has less work.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(PhoneWarmth.NotKnown, 60, 100)]
    [DataRow(PhoneWarmth.Cool, 60, 100)]
    [DataRow(PhoneWarmth.Warm, 30, 75)]
    [DataRow(PhoneWarmth.Hot, 15, 50)]
    public void WhenWarm_BestPicture_IsLowered(PhoneWarmth warmth, int fps, int sharpness)
    {
        // Arrange
        var best = PhoneModel.PictureOf(PhoneQuality.Best);

        // Act
        var drawn = PhoneModel.WhenWarm(best, warmth);

        // Assert
        Assert.AreEqual((fps, sharpness), (drawn.Fps, drawn.Sharpness));
    }

    /// <summary>
    /// What:  a level is offered only when something is built for it.
    /// Why:   a person would choose "Full" and see no change.
    /// ELI18: Some looks are not made yet. Their choice does not show.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(false, "Off Simple")]
    [DataRow(true, "Off Simple Full")]
    public void Levels_FullLookOfTheSmoke_IsOfferedOnceItIsBuilt(bool built, string expected)
    {
        // Arrange
        PhoneLook[] list = [new("p1", PhonePart.Smoke, PartLevel.Full, built)];

        // Act
        var levels = PhoneLooks.Levels(PhonePart.Smoke, list);

        // Assert
        Assert.AreEqual(expected, string.Join(' ', levels));
    }

    /// <summary>
    /// What:  the looks that a level switches on.
    /// Why:   "Simple" would draw the costly look, or "Full" would draw none.
    /// ELI18: Each look belongs to a level. The map gets the looks of the chosen level.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(PartLevel.Off, "")]
    [DataRow(PartLevel.Simple, "p1")]
    [DataRow(PartLevel.Full, "p1 p2")]
    public void For_LevelOfTheFire_GivesItsLooks(PartLevel level, string expected)
    {
        // Arrange
        PhoneLook[] list = [new("p1", PhonePart.Fire, PartLevel.Simple, true), new("p2", PhonePart.Fire, PartLevel.Full, true), new("p3", PhonePart.Fire, PartLevel.Simple, false)];

        // Act
        var looks = PhoneLooks.For(new PhonePicture { Fire = level }, list);

        // Assert
        Assert.AreEqual(expected, string.Join(' ', looks));
    }

    /// <summary>
    /// What:  the copied result names the version, the chip, the times and the proposal.
    /// Why:   a result that somebody sends could not be used.
    /// ELI18: The person copies the result. The text must say what was measured and where.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void AsText_ATest_SaysWhatWasMeasured()
    {
        // Arrange
        var test = new PhoneTest { Chip = "Chip 1", Version = "9.9", Costs = Costs(20, 14, 9) };

        // Act
        var text = test.AsText();

        // Assert
        Assert.AreEqual("""
            FireSim, test of the picture
            Version: 9.9
            Graphics chip: Chip 1
            Sharpness All dots: 20.0 ms for one picture, 19 of 20 in 20.0 ms or less
            Sharpness Middle: 14.0 ms for one picture, 19 of 20 in 14.0 ms or less
            Sharpness Low: 9.0 ms for one picture, 19 of 20 in 9.0 ms or less
            Proposal: Balanced
            """.ReplaceLineEndings("\n"), text);
    }

    /// <summary>
    /// What:  the size of the picture in dots, for each sharpness and detail of the land.
    /// Why:   Settings would name a size that the map does not draw.
    /// ELI18: A picture is made of dots. The text says how many dots it has.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow("high", 100, "824 × 1830")]
    [DataRow("medium", 100, "721 × 1601")]
    [DataRow("low", 50, "257 × 571")]
    public void DotsOf_SharpnessAndDetail_GivesTheSizeOfThePicture(string tier, int sharpness, string expected)
    {
        // Arrange
        var screen = new ScreenFacts(412, 915, 2.6);

        // Act
        var dots = PhoneModel.DotsOf(screen, tier, sharpness);

        // Assert
        Assert.AreEqual(expected, dots);
    }

    /// <summary>
    /// What:  only well-formed parts of a saved choice survive.
    /// Why:   a damaged value would stop the start, or ask the map for 7 pictures per second.
    /// ELI18: The program ignores saved values that have a wrong form.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow("""{"quality":"own","own":{"fps":60,"smoke":"off"}}""", """{"quality":"own","own":{"fps":60,"smoke":"off"}}""")]
    [DataRow("""{"quality":"none","own":{"fps":7,"sharpness":"50","smoke":2},"lowerWhenWarm":"no"}""", """{"own":{}}""")]
    public void Sanitise_SavedChoice_KeepsOnlyWellFormedParts(string saved, string expected)
    {
        // Arrange
        var input = (JsonObject)JsonNode.Parse(saved)!;

        // Act
        var kept = PhoneModel.Sanitise(input);

        // Assert
        Assert.AreEqual(expected, kept.ToJsonString());
    }
}
