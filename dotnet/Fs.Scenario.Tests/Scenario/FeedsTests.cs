// src/scenario/feeds.test.ts: live context feeds (spec §11.7, doc 08b §8–9): RFS incidents, fire danger and bans, DEA hotspots.

using Fs.Solver.Core;
namespace Fs.Scenario.Tests.Scenario;

[TestClass]
[DoNotParallelize]
public sealed class FeedsTests
{
    private static List<Incident> Incidents() => Feeds.ParseMajorIncidents(ScenarioKit.Fixture("rfs-majorIncidents.json"));

    private static List<FireDangerDistrict> Districts() => Feeds.ParseFdrToban(ScenarioKit.FixtureText("rfs-fdrToban.xml"));

    /// What:  the number of incidents of the recorded feed, by alert level.
    /// Why:   incidents could be lost or given a wrong level with no error.
    /// ELI18: The list of fires must hold all 64 entries with their warning levels.
    [TestMethod]
    [TestCategory("Feeds")]
    public void ParseMajorIncidents_TheRecordedFeed_HasEveryIncidentWithItsLevel()
    {
        // Arrange
        // Act
        List<Incident> inc = Incidents();

        // Assert
        Assert.HasCount(64, inc);
        var levels = inc.GroupBy(i => i.AlertLevel).ToDictionary(g => g.Key, g => g.Count());
        Assert.AreEqual("31|12|21", $"{levels["Advice"]}|{levels["Planned Burn"]}|{levels["Not Applicable"]}");
    }

    /// What:  point and ring geometry of the incidents, their place and their update time.
    /// Why:   fire outlines could vanish from the map.
    /// ELI18: A fire has a point, and many also have an outline.
    [TestMethod]
    [TestCategory("Feeds")]
    public void ParseMajorIncidents_TheRecordedFeed_GivesPointsAndRings()
    {
        // Arrange
        // Act
        List<Incident> inc = Incidents();

        // Assert
        Assert.AreEqual(43, inc.Count(i => i.Rings is { Length: > 0 }));
        Assert.IsTrue(inc.All(i => i.Location.Lat < -27 && i.Location.Lat > -38 && i.Location.Lon > 140 && double.IsFinite(i.Updated)));
    }

    /// What:  status, size, id, time and text of one incident.
    /// Why:   the card of a fire could show wrong facts.
    /// ELI18: One known fire must show the values of the feed.
    [TestMethod]
    [TestCategory("Feeds")]
    public void ParseMajorIncidents_TheTexasGrassFire_HasItsStatusSizeAndTime()
    {
        // Arrange
        // Act
        Incident t = Incidents().First(i => i.Title == "BRUXNER HWY, TEXAS");

        // Assert
        Assert.AreEqual("Under control|0|679643", $"{t.Status}|{t.SizeHa}|{t.Id}");
        Assert.AreEqual(ScenarioKit.Utc(2026, 9, 26, 23, 1), t.Updated);
        StringAssert.Contains(t.Description, "Grass Fire");
    }

    /// What:  the feed's date text in Sydney civil time, summer and winter.
    /// Why:   every incident time would be one hour or ten hours off.
    /// ELI18: The feed writes local time. The app turns it into world time.
    [TestMethod]
    [DataRow("27/09/2026 7:01:00 AM", 2026, 9, 26, 21, 1)]
    [DataRow("01/01/2020 12:30:00 PM", 2020, 1, 1, 1, 30)]
    [DataRow("01/01/2020 12:30:00 AM", 2019, 12, 31, 13, 30)]
    [TestCategory("Feeds")]
    public void ParseRfsPubDate_ALocalDateText_IsTheUtcTime(string text, int y, int month, int d, int h, int min)
    {
        // Arrange
        // Act
        double t = Feeds.ParseRfsPubDate(text);

        // Assert
        Assert.AreEqual(ScenarioKit.Utc(y, month, d, h, min), t);
    }

    /// What:  a text that is not a date.
    /// Why:   a bad date could become a real-looking time.
    /// ELI18: Words that are not a date give "not a number".
    [TestMethod]
    [TestCategory("Feeds")]
    public void ParseRfsPubDate_ATextThatIsNotADate_IsNaN()
    {
        // Arrange
        // Act
        double t = Feeds.ParseRfsPubDate("yesterday");

        // Assert
        Assert.IsTrue(double.IsNaN(t));
    }

    /// What:  the fields of the description text.
    /// Why:   status and size would be read from the wrong field.
    /// ELI18: The text of a fire holds named values. The app reads each one.
    [TestMethod]
    [TestCategory("Feeds")]
    public void ParseRfsDescription_TheFeedText_SplitsTheFields()
    {
        // Arrange
        // Act
        var d = Feeds.ParseRfsDescription("ALERT LEVEL: Advice <br />STATUS: Under control <br />SIZE: 67 ha <br />UPDATED: 27 Sep 2026 17:01");

        // Assert
        Assert.AreEqual("Advice|Under control|67 ha|27 Sep 2026 17:01", $"{d["ALERT LEVEL"]}|{d["STATUS"]}|{d["SIZE"]}|{d["UPDATED"]}");
    }

    /// What:  the radius filter of the incidents.
    /// Why:   far fires could be shown as near, or near fires hidden.
    /// ELI18: Only fires inside the circle stay in the list.
    [TestMethod]
    [TestCategory("Feeds")]
    public void IncidentsNear_ARadius_KeepsOnlyTheIncidentsInside()
    {
        // Arrange
        List<Incident> inc = Incidents();

        // Act
        List<Incident> near = Feeds.IncidentsNear(inc, ScenarioKit.Katoomba, 300_000);

        // Assert
        Assert.IsTrue(near.Count > 0 && near.Count < inc.Count);
        Assert.IsEmpty(Feeds.IncidentsNear(inc, ScenarioKit.Katoomba, 1));
    }

    /// What:  districts with councils, levels and fire bans from the XML.
    /// Why:   the official rating would be empty or from another district.
    /// ELI18: The file of fire ratings must give each district its values.
    [TestMethod]
    [TestCategory("Feeds")]
    public void ParseFdrToban_TheRecordedFile_HasDistrictsCouncilsAndLevels()
    {
        // Arrange
        // Act
        List<FireDangerDistrict> d = Districts();

        // Assert
        Assert.IsGreaterThanOrEqualTo(20, d.Count);
        Assert.AreEqual("Far North Coast|1|MODERATE|False", $"{d[0].Name}|{d[0].RegionNumber}|{d[0].DangerLevelToday}|{d[0].FireBanToday}");
        CollectionAssert.Contains(d[0].Councils, "Byron");
    }

    /// What:  the district of a council, or of a name hint when the council is unknown.
    /// Why:   the app would show the rating of the wrong region.
    /// ELI18: The app finds the fire district of a town area.
    [TestMethod]
    [DataRow("Blue Mountains", null, "Greater Sydney Region")]
    [DataRow(null, "greater hunter", "Greater Hunter")]
    [TestCategory("Feeds")]
    public void DistrictFor_ACouncilOrAHint_IsItsDistrict(string? council, string? hint, string want)
    {
        // Arrange
        List<FireDangerDistrict> d = Districts();

        // Act
        FireDangerDistrict? found = Feeds.DistrictFor(d, council, hint);

        // Assert
        Assert.AreEqual(want, found?.Name);
    }

    /// What:  a council that is in no district.
    /// Why:   an unknown place could take the first district's rating.
    /// ELI18: An unknown town area has no district.
    [TestMethod]
    [TestCategory("Feeds")]
    public void DistrictFor_AnUnknownCouncil_IsNull()
    {
        // Arrange
        List<FireDangerDistrict> d = Districts();

        // Act
        FireDangerDistrict? found = Feeds.DistrictFor(d, "Nowhere Shire");

        // Assert
        Assert.IsNull(found);
    }

    /// What:  the councils of the demo sites each have a district.
    /// Why:   a demo site would show no official rating.
    /// ELI18: Every town area of the examples must be found.
    [TestMethod]
    [DataRow("Oberon")]
    [DataRow("Snowy Monaro")]
    [DataRow("Lithgow")]
    [DataRow("Shoalhaven")]
    [DataRow("Mid-Coast")]
    [DataRow("Warrumbungle")]
    [TestCategory("Feeds")]
    public void DistrictFor_ADemoSiteCouncil_IsFound(string council)
    {
        // Arrange
        List<FireDangerDistrict> d = Districts();

        // Act
        FireDangerDistrict? found = Feeds.DistrictFor(d, council);

        // Assert
        Assert.IsNotNull(found);
    }

    /// What:  the short text of the official rating.
    /// Why:   the chip on the screen would be empty or shouted in capitals.
    /// ELI18: The app writes today's rating in one short line.
    [TestMethod]
    [TestCategory("Feeds")]
    public void OfficialRatingChip_ADistrict_SaysTodaysRating()
    {
        // Arrange
        FireDangerDistrict? d = Feeds.DistrictFor(Districts(), "Blue Mountains");

        // Act
        string? chip = Feeds.OfficialRatingChip(d);

        // Assert
        StringAssert.Matches(chip, new System.Text.RegularExpressions.Regex("^Official rating today: [A-Z][a-z]+"));
    }

    /// What:  the parsed hotspots of the recorded response.
    /// Why:   satellite fire points would be lost or misplaced.
    /// ELI18: Each dot from the satellite has a time, a power and a place.
    [TestMethod]
    [TestCategory("Feeds")]
    public void ParseHotspots_TheRecordedResponse_HasEveryPointWithItsFacts()
    {
        // Arrange
        // Act
        List<Hotspot> h = Feeds.ParseHotspots(ScenarioKit.Fixture("dea-hotspots-sample.json"));

        // Assert
        Assert.HasCount(200, h);
        Assert.AreEqual("HIMAWARI-9|49.6|100|-33.127|151.499", $"{h[0].Satellite}|{h[0].Power}|{h[0].Confidence}|{h[0].Location.Lat}|{h[0].Location.Lon}");
        Assert.AreEqual(ScenarioKit.Utc(2026, 9, 25, 2, 18) + 31_000, h[0].Time);
        Assert.AreEqual(55.6, h[0].HoursSince!.Value, 0.05);
    }

    /// What:  the request address of the hotspot service (doc 08b §9 gotcha).
    /// Why:   a wrong axis order returns no points and looks like no fire.
    /// ELI18: The box must be written longitude first, with the map system name.
    [TestMethod]
    [TestCategory("Feeds")]
    public void HotspotsUrl_ABox_IsInLonLatOrderWithTheCrsSuffix()
    {
        // Arrange
        // Act
        string u = Feeds.HotspotsUrl([149.5, -34.2, 151.0, -33.2]);

        // Assert
        StringAssert.Contains(u, "typeName=public:hotspots_three_days");
        StringAssert.Contains(u, "bbox=149.5000,-34.2000,151.0000,-33.2000,EPSG:4326");
        StringAssert.Contains(u, "outputFormat=application/json");
    }

    /// What:  the three feeds loaded together for a demo site.
    /// Why:   one feed could be silently left out.
    /// ELI18: The app gets the fires, the rating and the satellite points.
    [TestMethod]
    [TestCategory("Feeds")]
    public async Task LoadLiveContext_WithTheThreeFeeds_PicksTheSiteDistrict()
    {
        // Arrange
        using var net = new ScenarioKit.Network(
            ScenarioKit.Of("rfs-majorIncidents.json", "majorIncidents.json"),
            ScenarioKit.Of("rfs-fdrToban.xml", "fdrToban.xml"),
            ScenarioKit.Of("dea-hotspots-sample.json", "hotspots.dea.ga.gov.au"));

        // Act
        LiveContext ctx = await Feeds.LoadLiveContext(new LiveContextRequest { Centre = ScenarioKit.Katoomba, DemoSiteId = "katoomba", RadiusM = 300_000 });

        // Assert
        Assert.IsEmpty(ctx.Warnings);
        Assert.AreEqual("Greater Sydney Region", ctx.District?.Name);
        StringAssert.Contains(ctx.OfficialRating, "Official rating today");
        Assert.IsNotEmpty(ctx.Incidents);
        Assert.HasCount(200, ctx.Hotspots);
        Assert.IsTrue(net.Calls.Any(u => u.StartsWith("https://www.rfs.nsw.gov.au/feeds/majorIncidents.json", StringComparison.Ordinal)));
    }

    /// What:  no network at all.
    /// Why:   the start screen would fail when there is no signal.
    /// ELI18: With no internet the lists are empty and the app says why.
    [TestMethod]
    [TestCategory("Feeds")]
    public async Task LoadLiveContext_Offline_IsEmptyWithAWarningPerFeed()
    {
        // Arrange
        using var net = new ScenarioKit.Network();

        // Act
        LiveContext ctx = await Feeds.LoadLiveContext(new LiveContextRequest { Centre = ScenarioKit.Katoomba });

        // Assert
        Assert.IsEmpty(ctx.Incidents);
        Assert.IsEmpty(ctx.Hotspots);
        Assert.IsNull(ctx.OfficialRating);
        Assert.HasCount(3, ctx.Warnings);
    }
}
