// The words and groupings of the simulation screen. From src/ui/insightGroups.test.ts, recordingWords.test.ts,
// screens/sim/markerWords.test.ts and screens/sim/placeInfo.test.ts (the bundled-places cases need the data port).
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

[TestClass]
public class InsightGroupTests
{
    private static Insight Card(string id, InsightKind kind, double time, InsightSeverity severity = InsightSeverity.Watch) =>
        Make.Card(id, time, severity, kind);

    /// <summary>
    /// What:  grouping of many cards of the same kind.
    /// Why:   the list and the map would be buried under repeats, or show a milder card than the worst one.
    /// ELI18: One card for each kind: the newest of the most serious level.
    /// </summary>
    [TestMethod]
    [TestCategory("Insights")]
    public void GroupInsights_WithRepeats_KeepsTheNewestOfTheWorstPerKind()
    {
        // Arrange
        Insight[] cards =
        [
            Card("a1", InsightKind.JunctionZone, 600), Card("b1", InsightKind.CrownFire, 900, InsightSeverity.Danger),
            Card("a2", InsightKind.JunctionZone, 1200, InsightSeverity.Danger), Card("a3", InsightKind.JunctionZone, 1800),
        ];

        // Act
        var g = InsightGroups.GroupInsights(cards);

        // Assert
        CollectionAssert.AreEqual(new[] { InsightKind.JunctionZone, InsightKind.CrownFire }, g.Select(x => x.Kind).ToList());
        Assert.AreEqual("a2", g[0].Lead.Id);
        Assert.AreEqual(3, g[0].Count);
        Assert.AreEqual(600, g[0].First);
        Assert.AreEqual(1800, g[0].Last);
    }

    /// <summary>
    /// What:  when a Danger card notifies and pauses.
    /// Why:   the phone would vibrate and pause again and again, or stay silent after a rewind.
    /// ELI18: One warning for each kind in one hour. The run pauses the first time only.
    /// </summary>
    [TestMethod]
    [TestCategory("Insights")]
    public void DangerGate_OverTime_NotifiesPerHourAndPausesOnce()
    {
        // Arrange
        var d = new DangerGate(3600);

        // Act
        var seen = new[]
        {
            d.Decide(Card("x", InsightKind.CrownFire, 100)),
            d.Decide(Card("a", InsightKind.CrownFire, 600, InsightSeverity.Danger)),
            d.Decide(Card("b", InsightKind.CrownFire, 1200, InsightSeverity.Danger)),
            d.Decide(Card("c", InsightKind.JunctionZone, 1300, InsightSeverity.Danger)),
            d.Decide(Card("e", InsightKind.CrownFire, 4300, InsightSeverity.Danger)),
        };
        d.Reset(500);
        var again = d.Decide(Card("f", InsightKind.CrownFire, 700, InsightSeverity.Danger));

        // Assert
        CollectionAssert.AreEqual(new[] { (false, false), (true, true), (false, false), (true, true), (true, false) }, seen);
        Assert.AreEqual((true, true), again);
    }

    /// <summary>
    /// What:  the badge count of unseen cards.
    /// Why:   the badge would count repeats or cards of the future.
    /// ELI18: The badge counts one for each kind that the clock has reached.
    /// </summary>
    [TestMethod]
    [TestCategory("Insights")]
    public void UnseenTracker_AtAViewTime_CountsKindsReachedByTheClock()
    {
        // Arrange
        var u = new UnseenTracker();
        u.Add(Card("a", InsightKind.CrownFire, 600, InsightSeverity.Danger));
        u.Add(Card("b", InsightKind.CrownFire, 900, InsightSeverity.Danger));
        u.Add(Card("c", InsightKind.LeeSlopeEddy, 1800));

        // Act
        var counts = (u.Count(1000), u.Count(1800), u.DangerCount(300), u.DangerCount(1800));

        // Assert
        Assert.AreEqual((1, 2, 0, 1), counts);
    }

    /// <summary>
    /// What:  the badge after the Insights tab is opened, and after a rewind.
    /// Why:   seen cards would count again, or recomputed cards would be missed.
    /// ELI18: Opening the list empties the badge. After a rewind, later cards count again.
    /// </summary>
    [TestMethod]
    [TestCategory("Insights")]
    public void UnseenTracker_AfterSeenAndReset_CountsOnlyNewOnes()
    {
        // Arrange
        var u = new UnseenTracker();
        u.Add(Card("a", InsightKind.CrownFire, 600));
        u.MarkSeen();
        u.Add(Card("b", InsightKind.LeeSlopeEddy, 1800));

        // Act
        u.Reset(1000);
        var again = u.Add(Card("b", InsightKind.LeeSlopeEddy, 1800));

        // Assert
        Assert.IsTrue(again);
        Assert.AreEqual(1, u.Count());
    }
}

[TestClass]
public class RecordingWordsTests
{
    private static string Clock(double t)
    {
        var m = 11 * 60 + 20 + (int)Math.Floor(t / 60);
        return $"{m / 60 % 24:00}:{m % 60:00}";
    }

    private static SliceRecordingStatus Status(string state = "recording", int count = 5, double? from = 600, double? to = 4800, double spacing = 0, string? dropped = null, string? offFor = null) =>
        new() { State = state, Count = count, From = from, To = to, SpacingS = spacing, Dropped = dropped, OffFor = offFor };

    /// <summary>
    /// What:  the words for the time between two kept pictures.
    /// Why:   the panel would claim a precision that the recording does not have.
    /// ELI18: The gap is told in seconds, minutes or hours.
    /// </summary>
    [TestMethod]
    [TestCategory("Words")]
    [DataRow(0.0, "every picture kept")]
    [DataRow(double.NaN, "every picture kept")]
    [DataRow(1.0, "about every 5 s")]
    [DataRow(42.0, "about every 40 s")]
    [DataRow(89.0, "about every 90 s")]
    [DataRow(90.0, "about every 2 min")]
    [DataRow(5399.0, "about every 90 min")]
    [DataRow(5400.0, "about every 2 h")]
    public void SpacingWords_ForASpacing_SaysIt(double spacing, string words)
    {
        // Arrange
        // the data row

        // Act
        var said = RecordingWords.SpacingWords(spacing);

        // Assert
        Assert.AreEqual(words, said);
    }

    /// <summary>
    /// What:  the status sentence of the recording.
    /// Why:   the person would not know why nothing is recorded or why the recording starts late.
    /// ELI18: The sentence says what is recorded, and why something is missing.
    /// </summary>
    [TestMethod]
    [TestCategory("Words")]
    public void RecordingText_ForEachState_UsesThePinnedSentences()
    {
        // Arrange
        var cases = new (SliceRecordingStatus Status, double Time)[]
        {
            (Status("waiting", 0, null, null), 0),
            (Status("failed"), 0),
            (Status("off", offFor: "preset"), 0),
            (Status(), 100),
            (Status(dropped: "line"), 700),
            (Status(dropped: "cleared", count: 1, to: 600), 700),
            (Status("waiting", 0, null, null, dropped: "cleared"), 0),
        };

        // Act
        var said = cases.Select(c => RecordingWords.RecordingText(c.Status, c.Time, Clock)).ToList();

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            "Recording starts when the simulation next runs.",
            "Recording stopped. The slice is not affected.",
            "This preset follows the wind and the fire, so it is not recorded. Press Keep this line to record it.",
            "Recorded from 11:30, as far ahead as the simulation had run. This time is earlier, so it uses the history's saved air, which can be older.",
            "The line changed, so the old recording was dropped. Recording again from 11:30 to 12:40 (every picture kept).",
            "Recorded from 11:30.",
            "Recording cleared. Recording starts when the simulation next runs.",
        }, said);
    }
}

[TestClass]
public class MarkerWordsTests
{
    private static string Clock(double t)
    {
        var m = 14 * 60 + 5 + (int)Math.Round(t / 60);
        return $"{m / 60 % 24:00}:{m % 60:00}";
    }

    private static MapMarkerData Ignition(string kind = "point", string origin = "observed", double time = 0, double others = 0) =>
        new() { Kind = "ignition", X = 10, Y = 20, Others = others, Ignition = new MarkerIgnition("i1", kind, origin, time) };

    private static MapMarkerData Card(string severity = "info", string kind = "ridge-crest", double time = 0, string id = "n1") =>
        new() { Kind = "insight", X = 1, Y = 2, Insight = new MarkerInsight(id, kind, severity, "Fire reaches a ridge top", time) };

    /// <summary>
    /// What:  the words for the fires the person marked.
    /// Why:   a back-burn or a spot fire would read as an ordinary fire.
    /// ELI18: The row says what was marked and when it was lit.
    /// </summary>
    [TestMethod]
    [TestCategory("Words")]
    [DataRow("point", "observed", 0.0, "Ignition point", "Fire you marked, lit at 14:05 (+0:00)")]
    [DataRow("line", "observed", 600.0, "Ignition line", "Fire you marked, lit at 14:15 (+0:10). The pin is at its first point")]
    [DataRow("point", "backburn", 3600.0, "Ignition point", "Back-burn you marked, lit at 15:05 (+1:00)")]
    [DataRow("point", "spot", 1620.0, "Spot fire", "Spot fire you marked, lit at 14:32 (+0:27)")]
    public void Row_ForAMarkedFire_NamesItAndItsTime(string kind, string origin, double time, string name, string detail)
    {
        // Arrange
        var marker = Ignition(kind, origin, time);

        // Act
        var row = MarkerWords.Row(marker, Clock);

        // Assert
        Assert.AreEqual(name, row.Name);
        Assert.AreEqual(detail, row.Detail);
    }

    /// <summary>
    /// What:  the words of a simulated spot fire.
    /// Why:   the distance ahead of the front would be lost or read "0 m ahead".
    /// ELI18: The row says when an ember started the fire, and how far ahead.
    /// </summary>
    [TestMethod]
    [TestCategory("Words")]
    [DataRow(450.0, "Started by an ember at 15:17 (+1:12), 450 m ahead of the front")]
    [DataRow(0.0, "Started by an ember at 15:17 (+1:12)")]
    public void Row_ForASpotFire_SaysHowFarAhead(double distance, string detail)
    {
        // Arrange
        var marker = new MapMarkerData { Kind = "spot", Spot = new MarkerSpot(4320, distance) };

        // Act
        var row = MarkerWords.Row(marker, Clock);

        // Assert
        Assert.AreEqual(detail, row.Detail);
    }

    /// <summary>
    /// What:  the name and picture of a card icon.
    /// Why:   a Danger icon would read like an ordinary note.
    /// ELI18: The name starts with how serious it is.
    /// </summary>
    [TestMethod]
    [TestCategory("Words")]
    [DataRow("danger", "upslope-run", "Danger: Uphill run")]
    [DataRow("watch", "mass-spotting", "Watch out: Ember shower")]
    [DataRow("info", "ridge-crest", "Insight: Ridge top")]
    [DataRow("info", "from-the-future", "Insight: Fire behaviour")]
    public void Row_ForACard_NamesSeverityAndKind(string severity, string kind, string name)
    {
        // Arrange
        var marker = Card(severity, kind);

        // Act
        var row = MarkerWords.Row(marker, Clock);

        // Assert
        Assert.AreEqual(name, row.Name);
        Assert.AreEqual(severity, row.Pic.Icon);
    }

    /// <summary>
    /// What:  the line about other icons under the finger.
    /// Why:   the person would not know that more icons hide under this one.
    /// ELI18: It says how many more icons are here.
    /// </summary>
    [TestMethod]
    [TestCategory("Words")]
    [DataRow(0.0, null)]
    [DataRow(double.NaN, null)]
    [DataRow(1.0, "+1 more icon here, zoom in to tell them apart")]
    [DataRow(11.0, "+11 more icons here, zoom in to tell them apart")]
    public void StackedLine_ForACount_SaysIt(double others, string? line)
    {
        // Arrange
        // the data row

        // Act
        var said = MarkerWords.StackedLine(others);

        // Assert
        Assert.AreEqual(line, said);
    }

    /// <summary>
    /// What:  whether an icon is still on the map at the view time.
    /// Why:   the panel would keep talking about a fire that has not happened yet.
    /// ELI18: An icon of a later time is not there.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    [DataRow(599.0, true)]
    [DataRow(598.0, false)]
    public void MarkerShownAt_AroundItsTime_AllowsOneSecondEarly(double viewTime, bool shown)
    {
        // Arrange
        var marker = Ignition(time: 600);

        // Act
        var there = MarkerWords.MarkerShownAt(marker, viewTime);

        // Assert
        Assert.AreEqual(shown, there);
    }

    /// <summary>
    /// What:  a forecast card before its time.
    /// Why:   tapping a forecast icon would drop the panel at once.
    /// ELI18: Forecast cards are on the map from the start.
    /// </summary>
    [TestMethod]
    [TestCategory("Timeline")]
    public void MarkerShownAt_ForAForecastCard_IsAlwaysThere()
    {
        // Arrange
        var marker = Card(time: 18000, id: "f7");

        // Act
        var there = MarkerWords.MarkerShownAt(marker, 0, [Make.Card("f7", 18000)]);

        // Assert
        Assert.IsTrue(there);
    }

    /// <summary>
    /// What:  which point a tap asks about.
    /// Why:   another tool would act on an icon instead of the ground under the finger.
    /// ELI18: Only "Why here?" takes the icon. The other tools take the ground.
    /// </summary>
    [TestMethod]
    [TestCategory("Gestures")]
    [DataRow(ToolId.Why, 10.0)]
    [DataRow(ToolId.Fire, 100.0)]
    [DataRow(ToolId.Fuel, 100.0)]
    public void TapTargetOf_WithAnIconUnderTheFinger_TakesItForWhyOnly(ToolId tool, double x)
    {
        // Arrange
        var marker = Ignition();

        // Act
        var hit = MarkerWords.TapTargetOf(tool, marker, (100, 200));

        // Assert
        Assert.AreEqual(x, hit!.Point.X);
    }

    /// <summary>
    /// What:  a tap that misses the ground with no icon.
    /// Why:   the tool would act on a point that does not exist.
    /// ELI18: Nothing under the finger, nothing happens.
    /// </summary>
    [TestMethod]
    [TestCategory("Gestures")]
    public void TapTargetOf_WithNoGroundForAnotherTool_IsNothing()
    {
        // Arrange
        var marker = Ignition();

        // Act
        var hit = MarkerWords.TapTargetOf(ToolId.Fire, marker, null);

        // Assert
        Assert.IsNull(hit);
    }
}

[TestClass]
public class PlaceInfoTests
{
    private static readonly LatLon Origin = new() { Lat = -33.7, Lon = 150.3 };

    private static ContextLayers Town() => new()
    {
        Roads =
        [
            new RoadLine { Cls = RoadClass.Local, Surface = 1, Name = "Test Street", Xy = [-1000, 0, 1000, 0], LengthM = 2000 },
            new RoadLine { Cls = RoadClass.Track, Surface = 2, Name = "Jamison Fire Trail", Xy = [500, 0, 500, 1500], LengthM = 1500 },
            new RoadLine { Cls = RoadClass.Path, Surface = 0, Xy = [-800, -800, -800, 800], LengthM = 1600 },
        ],
        FireTrails = [new FireTrailLine { Xy = [500, 50, 500, 1500], LengthM = 1450 }],
        Zones = [new ZonePolygon { Code = "R2", Kind = ZoneKind.Residential, Name = "Low Density Residential", Rings = [[0, -200, 200, -200, 200, -50, 0, -50], [50, -150, 100, -150, 100, -100, 50, -100]] }],
        Homes = [100, -120, 150, -80, 300, 0, 0, 800, 2000, 2000],
        Places = [new PlaceLabel { Name = "Testville", Kind = PlaceKind.Suburb, X = 100, Y = -100 }, new PlaceLabel { Name = "Far Town", Kind = PlaceKind.Town, X = 5000, Y = 5000 }],
        Sources = [],
        Origin = default,
        Fetched = "2026-09-29",
        ProjectionOrigin = Origin,
    };

    /// <summary>
    /// What:  the nearest road.
    /// Why:   the panel would name the wrong street or the wrong direction.
    /// ELI18: The road nearest to the point, with its distance and direction.
    /// </summary>
    [TestMethod]
    [TestCategory("Places")]
    public void NearestRoad_InTheTown_GivesNameDistanceAndDirection()
    {
        // Arrange
        var town = Town();

        // Act
        var road = PlaceInfo.NearestRoad(town.Roads, 200, 300)!;

        // Assert
        Assert.AreEqual("Test Street", road.Name);
        Assert.AreEqual(300, road.DistanceM, 1e-6);
        Assert.AreEqual("S", road.Dir);
        Assert.AreEqual("sealed", road.SurfaceWords);
    }

    /// <summary>
    /// What:  the nearest fire trail and its name.
    /// Why:   the trail would be measured to the wrong line, or have no name although a track runs along it.
    /// ELI18: The trail takes the name of the track that runs along it.
    /// </summary>
    [TestMethod]
    [TestCategory("Places")]
    public void NearestFireTrail_AlongANamedTrack_TakesItsName()
    {
        // Arrange
        var town = Town();

        // Act
        var trail = PlaceInfo.NearestFireTrail(town.FireTrails, town.Roads, 160, 1000)!;

        // Assert
        Assert.AreEqual(340, trail.DistanceM, 1e-6);
        Assert.AreEqual("E", trail.Dir);
        Assert.AreEqual("Jamison Fire Trail", trail.Name);
    }

    /// <summary>
    /// What:  the zone under the point, with a hole in the polygon.
    /// Why:   a point in the hole would be called residential.
    /// ELI18: A hole in a zone is outside the zone.
    /// </summary>
    [TestMethod]
    [TestCategory("Places")]
    [DataRow(20.0, -180.0, "R2")]
    [DataRow(75.0, -125.0, null)]
    [DataRow(500.0, 500.0, null)]
    public void ZoneAt_APoint_ReturnsTheZoneOrNone(double x, double y, string? code)
    {
        // Arrange
        var town = Town();

        // Act
        var zone = PlaceInfo.ZoneAt(town.Zones, x, y);

        // Assert
        Assert.AreEqual(code, zone?.Code);
    }

    /// <summary>
    /// What:  the count of homes near the point.
    /// Why:   the panel would say a wrong number of homes at risk.
    /// ELI18: It counts homes within 500 m and within 1 km.
    /// </summary>
    [TestMethod]
    [TestCategory("Places")]
    public void HomesNear_TheOrigin_CountsWithinBothRadii()
    {
        // Arrange
        var town = Town();

        // Act
        var homes = PlaceInfo.HomesNear(town.Homes, 0, 0);

        // Assert
        Assert.AreEqual((3, 4), homes.Within);
        Assert.AreEqual(Math.Sqrt(100 * 100 + 120 * 120), homes.Nearest!.Value.DistanceM, 1e-6);
        Assert.AreEqual("SE", homes.Nearest!.Value.Dir);
    }

    /// <summary>
    /// What:  the rows in plain words.
    /// Why:   the panel would read wrong where the point is on a road.
    /// ELI18: The rows say where you are in short phrases.
    /// </summary>
    [TestMethod]
    [TestCategory("Places")]
    public void Rows_OnTheStreet_ReadInPlainWords()
    {
        // Arrange
        var info = PlaceInfo.Of(200, 5, Town(), null);

        // Act
        var rows = PlaceInfo.Rows(info).ToDictionary(r => r.Id, r => r.Value);

        // Assert
        Assert.AreEqual("Test Street (local street, sealed) · right here", rows["road"]);
        Assert.AreEqual("Outside the residential and built-up zones", rows["zone"]);
        Assert.AreEqual("3 within 500 m · 4 within 1 km", rows["homes"]);
    }

    /// <summary>
    /// What:  a place without places data.
    /// Why:   the panel would show empty or invented rows.
    /// ELI18: It says that the data is not there.
    /// </summary>
    [TestMethod]
    [TestCategory("Places")]
    public void Rows_WithoutPlacesData_SayNotAvailable()
    {
        // Arrange
        var info = PlaceInfo.Of(0, 0, null, null);

        // Act
        var rows = PlaceInfo.Rows(info);

        // Assert
        Assert.HasCount(1, rows);
        Assert.AreEqual("Not available for this place", rows[0].Value);
    }

    /// <summary>
    /// What:  the eight compass points.
    /// Why:   directions would be told one step off.
    /// ELI18: A bearing becomes N, NE, E and so on.
    /// </summary>
    [TestMethod]
    [TestCategory("Places")]
    [DataRow(0.0, "N")]
    [DataRow(44.0, "NE")]
    [DataRow(225.0, "SW")]
    [DataRow(359.0, "N")]
    public void Compass8_ForABearing_NamesThePoint(double deg, string name)
    {
        // Arrange
        // the data row

        // Act
        var said = PlaceInfo.Compass8(deg);

        // Assert
        Assert.AreEqual(name, said);
    }
}
