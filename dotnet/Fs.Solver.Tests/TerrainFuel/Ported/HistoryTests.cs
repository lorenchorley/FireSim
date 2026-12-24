// src/fuel/history.test.ts carried over.
using System.Text.Json;
using System.Text.RegularExpressions;
using Fs.Solver.Core;
using Fs.Solver.Fuel;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Check;
using static Fs.Solver.Tests.TerrainFuel.FuelFixtures;

[TestClass]
public sealed class HistoryTests
{
    static readonly double Now = Ms("2026-09-27T00:00:00Z");
    static readonly GridSpec G = Grid.MakeGridSpec(Synthetic.Origin, 3000, 30);

    static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);

    static readonly double[][][] Outline = [[[150, -33], [150.01, -33], [150.01, -33.01], [150, -33]]];
    static readonly double[][] ShortRing = [[150, -33], [150.001, -33], [150, -33]];

    static object Feature(object properties, object? coordinates = null, string type = "Polygon", bool noGeometry = false) => new
    {
        type = "Feature",
        properties,
        geometry = noGeometry ? null : new { type, coordinates = coordinates ?? Outline },
    };

    static JsonElement Collection(params object[] features) => Json(new { type = "FeatureCollection", features });

    static List<FireHistoryRecord> Demo(string site) => History.ParseFireHistory(DemoFiles.GeoJson(site, "fire-history"));

    static (double, double)[][] Square(double x0, double y0, double x1, double y1)
    {
        var proj = new LocalProjection(G.Origin);
        return
        [
            [.. new[] { (x0, y0), (x1, y0), (x1, y1), (x0, y1), (x0, y0) }.Select(p =>
            {
                LatLon ll = proj.ToLatLon(p.Item1, p.Item2);
                return (ll.Lon, ll.Lat);
            })],
        ];
    }

    static FireHistoryRecord Dated(FireHistoryKind kind, string start, string end, (double, double)[][] rings, string name = "f") => new()
    {
        Kind = kind, Label = name, Name = name, Rings = rings, StartTime = History.AestTime(start, 0), EndTime = History.AestTime(end, 12),
        DatesKnown = true, StartDate = start, EndDate = end, Season = 0,
    };

    /// <summary>
    /// What:  the local date of the two time conventions of the park service.
    /// Why:   one day of error moves a fire to another season.
    /// ELI18: A time near midnight gives the day that was meant.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow("2019-10-25T13:00:00Z", "2019-10-26")]
    [DataRow("2013-01-12T00:00:00Z", "2013-01-12")]
    [DataRow("2026-04-30T00:00:00Z", "2026-04-30")]
    public void LocalDate_NpwsTime_GivesTheIntendedDay(string utc, string date)
    {
        // Arrange
        double ms = Ms(utc);

        // Act
        string local = Physics.LocalDate(ms);

        // Assert
        Assert.AreEqual(date, local);
    }

    /// <summary>
    /// What:  eastern standard times, day sums and the middle of a season.
    /// Why:   all fire dates go through them.
    /// ELI18: Dates are turned into moments, and days can be added.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void AestHelpers_Dates_GiveTheExpectedMoments()
    {
        // Arrange
        const string leap = "2020-02-28";

        // Act
        double noon = History.AestTime("2026-05-04", 12), midnight = History.AestTime("2019-10-26", 0), mid = History.SeasonMid(1964);
        string plain = History.AddDays("2013-01-12", 3), over = History.AddDays(leap, 2);

        // Assert
        Assert.AreEqual(Ms("2026-05-04T02:00:00Z"), noon);
        Assert.AreEqual(Ms("2019-10-25T14:00:00Z"), midnight);
        Assert.AreEqual(Ms("1965-01-01T02:00:00Z"), mid);
        Assert.AreEqual("2013-01-15", plain);
        Assert.AreEqual("2020-03-01", over);
    }

    /// <summary>
    /// What:  kind, season, dates and label of three kinds of record.
    /// Why:   the records are the fire history of every site.
    /// ELI18: The fire list is read with its dates and names.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ParseFireHistory_ThreeRecords_DecodesEachField()
    {
        // Arrange
        JsonElement geojson = Collection(
            Feature(new { FireType = 1, FireYear = 196465, Label = "1964-65 Wildfire", StartDate = -160704000000L, EndDate = (long?)null, FireName = "Warragamba", AreaHa = 21.1 }),
            Feature(new { FireType = 2, FireYear = 2004, Label = (string?)null, StartDate = (long?)null, EndDate = (long?)null }),
            Feature(new { FireType = 7, FireYear = 199900, StartDate = Ms("2000-01-10T13:00:00Z"), EndDate = Ms("2000-01-12T13:00:00Z"), Intensity = 9999 }));

        // Act
        List<FireHistoryRecord> records = History.ParseFireHistory(geojson);

        // Assert
        Assert.HasCount(3, records);
        FireHistoryRecord a = records[0], b = records[1], c = records[2];
        Assert.AreEqual(FireHistoryKind.Wildfire, a.Kind);
        Assert.AreEqual(1964, a.Season);
        Assert.IsTrue(a.DatesKnown);
        Assert.AreEqual(Physics.LocalDate(-160704000000), a.StartDate);
        Assert.AreEqual(History.AddDays(a.StartDate!, 3), a.EndDate);
        Assert.AreEqual(History.AestTime(a.EndDate!, 12), a.EndTime);
        Assert.AreEqual(History.AestTime(a.StartDate!, 0), a.StartTime);
        Assert.AreEqual("Warragamba", a.Name);
        Close(a.AreaHa!.Value, 21.1, 6);
        Assert.AreEqual(FireHistoryKind.PrescribedBurn, b.Kind);
        Assert.AreEqual(2004, b.Season);
        Assert.IsFalse(b.DatesKnown);
        Assert.AreEqual(History.SeasonMid(2004), b.StartTime);
        Assert.AreEqual(History.SeasonMid(2004), b.EndTime);
        Assert.AreEqual("2004-05 Prescribed Burn", b.Label);
        Assert.AreEqual(FireHistoryKind.Unknown, c.Kind);
        Assert.AreEqual(1999, c.Season);
        Assert.AreEqual("2000-01-11", c.StartDate);
        Assert.AreEqual("2000-01-13", c.EndDate);
        Assert.AreEqual("1999-00 Fire", c.Label);
    }

    /// <summary>
    /// What:  multi-part polygons, a feature with no geometry and rings that are too short.
    /// Why:   real exports have all of them.
    /// ELI18: Broken shapes are left out; good parts are kept.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ParseFireHistoryWithMeta_PartsAndBadRings_SplitsAndSkips()
    {
        // Arrange
        double[][][] bad = [[[150, -33], [150.01, -33], [150, -33]]];
        JsonElement geojson = Collection(
            Feature(new { FireType = 1, FireYear = 201920, VerDate = 1788739200000L }, new[] { Outline, Outline, bad }, "MultiPolygon"),
            Feature(new { FireType = 1, FireYear = 201920 }, noGeometry: true),
            Feature(new { FireType = 1, FireYear = 201920 }, new[] { Outline[0], ShortRing }));

        // Act
        ParsedFireHistory parsed = History.ParseFireHistoryWithMeta(geojson);
        List<FireHistoryRecord> none = History.ParseFireHistory(Json((object?)null!));

        // Assert
        Assert.HasCount(3, parsed.Records);
        Assert.HasCount(1, parsed.Records[2].Rings);
        Assert.AreEqual(1, parsed.Skipped);
        Assert.AreEqual(1788739200000, parsed.VerDate);
        Assert.HasCount(0, none);
    }

    /// <summary>
    /// What:  the start and end dates of three known fires of the demo files.
    /// Why:   the replays depend on these days.
    /// ELI18: Famous fires start on the right day.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow("gospers", "Gospers Mountain", "2019-10-26", "2020-02-10")]
    [DataRow("warrumbungles", "Wambelong WNP", "2013-01-12", "2013-01-15")]
    [DataRow("katoomba", "Ngula Bulgarabang HR", "2026-04-30", "2026-05-04")]
    public void ParseFireHistory_DemoFire_HasTheLocalDates(string site, string name, string start, string end)
    {
        // Arrange
        List<FireHistoryRecord> records = Demo(site);

        // Act
        FireHistoryRecord r = records.First(x => x.Name == name);

        // Assert
        Assert.AreEqual(start, r.StartDate);
        Assert.AreEqual(end, r.EndDate);
    }

    /// <summary>
    /// What:  an end date before the start, and an end date without a start date.
    /// Why:   the published data has both faults.
    /// ELI18: Wrong dates are repaired, so the fire still counts.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ParseFireHistory_DateAnomalies_AreRepaired()
    {
        // Arrange
        List<FireHistoryRecord> records = Demo("katoomba");

        // Act
        FireHistoryRecord lyre = records.First(x => x.Name == "Lyrebird Dell Stage 2");
        FireHistoryRecord undated = records.First(x => x.Season == 2001 && x.DatesKnown == false && x.EndDate == "2001-09-26");

        // Assert
        Assert.AreEqual("2005-03-16", lyre.StartDate);
        Assert.AreEqual("2005-03-16", lyre.EndDate);
        Greater(lyre.EndTime!.Value, lyre.StartTime);
        Assert.AreEqual(InclusionStatus.Active, History.InclusionAt(lyre, Ms("2005-03-16T03:00:00Z")));
        Assert.AreEqual(History.AestTime("2001-09-26", 12), undated.EndTime);
        Assert.AreEqual(InclusionStatus.Included, History.InclusionAt(undated, Now));
        Assert.AreEqual(InclusionStatus.UndatedCurrentSeason, History.InclusionAt(undated, Ms("2001-12-01T00:00:00Z")));
    }

    /// <summary>
    /// What:  the fire of each replay is active and left out of the fuel.
    /// Why:   the replay must start on the fuel from before that fire.
    /// ELI18: The fire that we replay has not burnt yet.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow("gospers", "2019-12-19", "Gospers Mountain")]
    [DataRow("grose", "2019-12-19", "Gospers Mountain")]
    [DataRow("kanangra", "2019-12-17", "Green Wattle Creek")]
    [DataRow("budawangs", "2019-12-30", "Currowan 2")]
    [DataRow("thredbo", "2020-01-02", "Pilot Lookout")]
    [DataRow("warrumbungles", "2013-01-12", "Wambelong WNP")]
    public void SelectFires_ReplayDate_ExcludesTheActiveFire(string site, string replay, string name)
    {
        // Arrange
        List<FireHistoryRecord> records = Demo(site);

        // Act
        IncludedFires sel = History.SelectFires(records, Ms(replay + "T03:00:00Z"));

        // Assert
        Assert.IsTrue(sel.ActiveFires.Any(r => r.Name == name));
        Assert.IsFalse(sel.Included.Any(r => r.Name == name));
        Assert.IsTrue(sel.Warnings.Any(w => w.Contains(name)));
        foreach (FireHistoryRecord r in sel.Included)
            if (!string.IsNullOrEmpty(r.StartDate)) Assert.IsTrue(string.CompareOrdinal(r.StartDate, replay) <= 0, r.Label);
    }

    /// <summary>
    /// What:  the Katoomba selection of today.
    /// Why:   the recent burn must be in the fuel.
    /// ELI18: The burn of last autumn is 0.4 years old, and the list is in time order.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void SelectFires_KatoombaToday_IncludesTheRecentBurn()
    {
        // Arrange
        List<FireHistoryRecord> records = Demo("katoomba");

        // Act
        IncludedFires sel = History.SelectFires(records, Now);

        // Assert
        FireHistoryRecord r = sel.Included.First(x => x.Name == "Ngula Bulgarabang HR");
        Close((Now - r.EndTime!.Value) / FuelParams.YearMs, 0.4, 2);
        Assert.HasCount(0, sel.ActiveFires);
        for (int q = 1; q < sel.Included.Count; q++) AtLeast(sel.Included[q].EndTime!.Value, sel.Included[q - 1].EndTime!.Value);
    }

    /// <summary>
    /// What:  records without dates in the current, a future and a past season.
    /// Why:   an undated fire of this season may still be burning.
    /// ELI18: A fire with no date counts only if its season is over.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void InclusionAt_UndatedRecord_DependsOnTheSeason()
    {
        // Arrange
        static FireHistoryRecord Rec(int season) => new()
        {
            Kind = FireHistoryKind.Wildfire, Label = $"{season} fire", StartTime = History.SeasonMid(season), EndTime = History.SeasonMid(season),
            Rings = [], Season = season, DatesKnown = false,
        };

        // Act
        InclusionStatus current = History.InclusionAt(Rec(2026), Now), future = History.InclusionAt(Rec(2027), Now), past = History.InclusionAt(Rec(2025), Now);
        IncludedFires sel = History.SelectFires([Rec(2026), Rec(2025)], Now);

        // Assert
        Assert.AreEqual(InclusionStatus.UndatedCurrentSeason, current);
        Assert.AreEqual(InclusionStatus.Future, future);
        Assert.AreEqual(InclusionStatus.Included, past);
        Assert.HasCount(1, sel.Included);
        StringAssert.Contains(sel.Warnings[0], "Undated fire in the current season");
    }

    /// <summary>
    /// What:  a dated fire before, during and after its dates.
    /// Why:   it is active through the day after its end.
    /// ELI18: A fire is first to come, then burning, then past.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow("2026-04-28", "future")]
    [DataRow("2026-04-30", "active")]
    [DataRow("2026-05-05", "active")]
    [DataRow("2026-05-06", "included")]
    public void InclusionAt_DatedRecord_FollowsItsDates(string date, string status)
    {
        // Arrange
        FireHistoryRecord r = Dated(FireHistoryKind.PrescribedBurn, "2026-04-30", "2026-05-04", []);

        // Act
        InclusionStatus actual = History.InclusionAt(r, Ms(date + "T03:00:00Z"));

        // Assert
        Assert.AreEqual(status, actual.ToString().ToLowerInvariant());
    }

    /// <summary>
    /// What:  time since fire, last kind, counts and the record list per cell.
    /// Why:   the fuel of each cell is computed from these.
    /// ELI18: Each cell remembers its fires in time order.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void RasteriseFireHistory_OverlappingFires_BuildsTheCellHistory()
    {
        // Arrange
        var big = Square(-1000, -1000, 1000, 1000);
        var small = Square(-200, -200, 200, 200);
        FireHistoryRecord[] records =
        [
            Dated(FireHistoryKind.PrescribedBurn, "2024-05-01", "2024-05-03", small, "pb2024"),
            Dated(FireHistoryKind.Wildfire, "2000-01-01", "2000-01-10", big, "wf2000"),
            Dated(FireHistoryKind.Wildfire, "2019-12-01", "2020-01-20", big, "wf2019"),
            Dated(FireHistoryKind.Wildfire, "2026-09-26", "2026-09-30", small, "active"),
        ];
        int kc = Grid.CellAt(G, 0, 0), ke = Grid.CellAt(G, 600, 0), ko = Grid.CellAt(G, 1400, 1400);

        // Act
        HistoryRaster h = History.RasteriseFireHistory(G, records, Now);

        // Assert
        CollectionAssert.AreEqual(new[] { "wf2000", "wf2019", "pb2024" }, h.Included.Select(r => r.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "active" }, h.ActiveFires.Select(r => r.Name).ToArray());
        Close(h.TimeSinceFire[kc], (Now - History.AestTime("2024-05-03", 12)) / FuelParams.YearMs, 5);
        Assert.AreEqual((int)FireHistoryKind.PrescribedBurn, h.LastFireKind[kc]);
        Close(h.TimeSinceFire[ke], (Now - History.AestTime("2020-01-20", 12)) / FuelParams.YearMs, 5);
        Assert.AreEqual((int)FireHistoryKind.Wildfire, h.LastFireKind[ke]);
        Assert.IsTrue(float.IsNaN(h.TimeSinceFire[ko]));
        Assert.AreEqual(3, h.FireCount30[kc]);
        Assert.AreEqual(2, h.FireCount30[ke]);
        Assert.AreEqual(1, h.FireCountTfi[kc]);
        Assert.AreEqual(0, h.FireCountTfi[ke]);
        FuelHistoryCompact c = h.Compact;
        Assert.AreEqual(G.Nx * G.Ny + 1, c.RecStart.Length);
        Assert.AreEqual(3u, c.RecStart[kc + 1] - c.RecStart[kc]);
        double[] times = [.. c.RecIndex[(int)c.RecStart[kc]..(int)c.RecStart[kc + 1]].Select(r => c.Tb[r])];
        CollectionAssert.AreEqual(times.Order().ToArray(), times);
        Assert.AreEqual(2, History.CountShortIntervals(c, kc, 30));
    }

    /// <summary>
    /// What:  the number of cells of a 1 km square burn.
    /// Why:   a shifted or doubled fill changes the burnt area.
    /// ELI18: A square of one kilometre covers the expected number of cells.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void RasteriseFireHistory_OneKilometreSquare_CoversItsArea()
    {
        // Arrange
        FireHistoryRecord burn = Dated(FireHistoryKind.Wildfire, "2019-12-01", "2020-01-20", Square(-500, -500, 500, 500));

        // Act
        HistoryRaster h = History.RasteriseFireHistory(G, [burn], Now);

        // Assert
        AtMost(Math.Abs(h.TimeSinceFire.Count(v => !float.IsNaN(v)) - 1111), 67);
    }

    /// <summary>
    /// What:  the time to rasterise the history of the Grose site.
    /// Why:   the user waits for it at the start of a scenario.
    /// ELI18: A long fire list is painted quickly.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void RasteriseFireHistory_GroseHistory_TakesLessThan200Ms()
    {
        // Arrange
        var terrain = DemoFiles.FireTerrain("grose");
        List<FireHistoryRecord> records = Demo("grose");
        History.RasteriseFireHistory(terrain.Grid, records, Now);

        // Act
        long t = System.Diagnostics.Stopwatch.GetTimestamp();
        HistoryRaster h = History.RasteriseFireHistory(terrain.Grid, records, Now);
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds;

        // Assert
        Less(ms, 200);
        Greater(h.Compact.RecIndex.Length, 200000);
    }

    /// <summary>
    /// What:  two identical rows of the fire list.
    /// Why:   the published data repeats rows, which would count a fire twice.
    /// ELI18: The same fire written twice counts once.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void RasteriseFireHistory_DuplicateRows_CountsOneFire()
    {
        // Arrange
        var square = Square(-300, -300, 300, 300);
        FireHistoryRecord[] records =
        [
            Dated(FireHistoryKind.PrescribedBurn, "2016-05-06", "2016-06-06", square, "a"),
            Dated(FireHistoryKind.PrescribedBurn, "2016-05-06", "2016-06-06", square, "b"),
        ];
        int k = Grid.CellAt(G, 0, 0);

        // Act
        HistoryRaster h = History.RasteriseFireHistory(G, records, Now);

        // Assert
        Assert.AreEqual(1u, h.Compact.RecStart[k + 1] - h.Compact.RecStart[k]);
        Assert.AreEqual(1, h.FireCount30[k]);
    }

    /// <summary>
    /// What:  an empty fire list.
    /// Why:   the user must know that the fuel is assumed.
    /// ELI18: With no fire list, the map warns and has no fire ages.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void RasteriseFireHistory_NoRecord_Warns()
    {
        // Arrange
        FireHistoryRecord[] none = [];

        // Act
        HistoryRaster h = History.RasteriseFireHistory(G, none, Now);

        // Assert
        Assert.IsTrue(Regex.IsMatch(string.Join(" ", h.Warnings), "No fire record"));
        Assert.IsTrue(h.TimeSinceFire.All(float.IsNaN));
    }

    /// <summary>
    /// What:  the cells of the recent Katoomba burn on the real terrain.
    /// Why:   it checks projection, fill and dates together.
    /// ELI18: The small burn is found in the right cells with the right age.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void RasteriseFireHistory_Katoomba_ReadsTheRecentBurn()
    {
        // Arrange
        var terrain = DemoFiles.FireTerrain("katoomba");
        ParsedFireHistory parsed = History.ParseFireHistoryWithMeta(DemoFiles.GeoJson("katoomba", "fire-history"));

        // Act
        HistoryRaster h = History.RasteriseFireHistory(terrain.Grid, parsed.Records, Now, new RasteriseHistoryOptions { VerDate = parsed.VerDate });

        // Assert
        Assert.AreEqual("NPWS Fire History current to 2026-09-07", h.Source);
        int index = h.Included.FindIndex(r => r.Name == "Ngula Bulgarabang HR");
        int cells = 0;
        for (int k = 0; k < terrain.Elevation.Length; k++)
        {
            uint a = h.Compact.RecStart[k], b = h.Compact.RecStart[k + 1];
            if (b <= a || h.Compact.RecIndex[b - 1] != index) continue;
            cells++;
            Close(h.TimeSinceFire[k], 0.4, 2);
            Assert.AreEqual((int)FireHistoryKind.PrescribedBurn, h.LastFireKind[k]);
        }
        Greater(cells, 100);
        Less(cells, 250);
    }
}
