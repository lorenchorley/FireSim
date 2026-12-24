// From src/ui/screens/datasetsModel.test.ts: the view model of the Data sets screen on the real inventories of
// tests/fixtures/datasets. Expected numbers come from the fixtures' own totals. showTargets and the heat-map preview
// stay in JavaScript (the layer catalog), so their checks stay in the TypeScript tests.
using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using D = Fs.Solver.Core.Datasets;

namespace Fs.App.Tests;

[TestClass]
public sealed class DatasetsModelTests
{
    private const string Tz = "Australia/Sydney";

    private static DatasetsFile Load(string name) => Fixtures.Load($"{name}.json");
    private static DatasetsFile Bundled => Load("katoomba-bundled");
    private static DatasetsFile Live => Load("live-nondemo");
    private static DatasetsFile Plan => Load("live-nondemo.plan");
    private static DatasetRecord Of(DatasetsFile f, string id) => f.Datasets.First(r => r.Id == id);
    private static double Utc(int y, int m, int d, int h = 0) => (new DateTime(y, m, d, h, 0, 0, DateTimeKind.Utc) - DateTime.UnixEpoch).TotalMilliseconds;

    private static void Strings(object? v, List<string> o)
    {
        switch (v)
        {
            case null:
                return;
            case string s:
                o.Add(s);
                return;
            case IEnumerable e:
                foreach (var x in e) Strings(x, o);
                return;
        }

        var type = v.GetType();
        if (type.IsPrimitive || type.IsEnum) return;
        foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            if (p.GetIndexParameters().Length == 0 && p.Name != "EqualityContract") Strings(p.GetValue(v), o);
    }

    private static List<object?> Everything(DatasetRecord[] records, DatasetSummary? summary, double now)
    {
        var all = new List<object?>
        {
            DatasetsModel.SummaryHeader(records, summary, 1234),
            DatasetsModel.OriginMix(records, summary),
            DatasetsModel.StatusCountsLine(records),
            DatasetsModel.Freshness(records, summary, now, Tz),
            DatasetsModel.FallbackNotes(records, summary),
            DatasetsModel.ModelFacts(summary),
            DatasetsModel.ReproduceText(summary),
            DatasetsModel.AvailableFilters(records),
            DatasetsModel.MemoryGroups(summary?.WorkingMemory),
            DatasetsModel.Glossary(summary?.Model.CellSizeM),
        };
        foreach (var f in DatasetsModel.FILTERS)
            foreach (var s in DatasetsModel.SORTS) all.Add(DatasetsModel.ListModel(records, f.Id, s.Id));
        foreach (var r in records)
        {
            all.Add(DatasetsModel.SourceFacts(r));
            all.Add(DatasetsModel.TimeFacts(r, now, Tz));
            all.Add(DatasetsModel.SpaceFacts(r));
            all.Add(DatasetsModel.SizeFacts(r));
            all.Add(DatasetsModel.StatFacts(r));
            all.Add(DatasetsModel.Distribution(r));
            all.Add(DatasetsModel.Evidence(r));
            all.Add(DatasetsModel.PartFacts(r));
            all.Add(DatasetsModel.ResolutionText(r));
        }

        return all;
    }

    /// What:  no text of the screen holds "undefined", "NaN", "Infinity" or "null", for each recorded inventory.
    /// Why:   a broken value would reach a firefighter as if it were data.
    /// ELI18: The screen never shows a broken word in place of a value.
    [TestMethod]
    [TestCategory("Datasets")]
    [DataRow("katoomba-bundled")]
    [DataRow("live-nondemo")]
    [DataRow("offline-synthetic")]
    [DataRow("live-nondemo.plan")]
    public void Everything_RecordedInventory_HoldsNoBrokenValue(string name)
    {
        // Arrange
        var file = Load(name);
        var strings = new List<string>();

        // Act
        Strings(Everything(file.Datasets, file.Summary, (file.Summary?.BuiltAt ?? Utc(2026, 9, 30)) + 3 * 3.6e6), strings);

        // Assert
        Assert.IsNotEmpty(strings);
        CollectionAssert.AreEqual(Array.Empty<string>(), strings.Where(s => Regex.IsMatch(s, "(^|[^A-Za-z])(NaN|undefined|Infinity|null)([^A-Za-z]|$)")).ToArray());
    }

    /// What:  Clean drops missing and broken values and keeps real ones.
    /// Why:   every text of the screen goes through it.
    /// ELI18: A missing value becomes empty text. A real value stays.
    [TestMethod]
    [TestCategory("Datasets")]
    [DataRow(null, "")]
    [DataRow("undefined", "")]
    [DataRow(" NaN ", "")]
    [DataRow("-Infinity", "")]
    [DataRow(" 12 m ", "12 m")]
    public void Clean_Value_KeepsOnlyRealText(string? value, string expected)
    {
        // Arrange

        // Act
        var cleaned = DatasetsModel.Clean(value);

        // Assert
        Assert.AreEqual(expected, cleaned);
    }

    /// What:  the header of a live build takes its sentence from the summary's totals.
    /// Why:   sizes on the screen would no longer match what was measured.
    /// ELI18: The top line gives the same sizes as the totals of the build.
    [TestMethod]
    [TestCategory("Datasets")]
    public void SummaryHeader_LiveBuild_ReadsTheTotals()
    {
        // Arrange
        var live = Live;
        var t = live.Summary!.Totals;

        // Act
        var h = DatasetsModel.SummaryHeader(live.Datasets, live.Summary);

        // Assert
        Assert.AreEqual($"{live.Datasets.Length} data sets · {D.FormatBytes(t.NetworkBytes)} downloaded · {D.FormatBytes(t.MemoryBytes)} in memory · {D.FormatBytes(t.StoredBytes)} newly saved on this phone", h.Sentence);
    }

    /// What:  a bundled demo site says what was read from the app, not "0 B downloaded" alone.
    /// Why:   a bare zero reads as if nothing was loaded.
    /// ELI18: When nothing is downloaded, the number shows the data that came with the app.
    [TestMethod]
    [TestCategory("Datasets")]
    public void SummaryHeader_BundledSite_SaysFromTheApp()
    {
        // Arrange
        var bundled = Bundled;

        // Act
        var h = DatasetsModel.SummaryHeader(bundled.Datasets, bundled.Summary);

        // Assert
        Assert.AreEqual("from the app, nothing downloaded", h.Stats.First(s => s.Id == "downloaded").Caption);
    }

    /// What:  a download whose compressed size was not reported is shown as "up to".
    /// Why:   an upper bound would be read as a measured size.
    /// ELI18: If the phone did not give the real size, the screen says "up to".
    [TestMethod]
    [TestCategory("Datasets")]
    public void SummaryHeader_UnmeasuredDownload_SaysUpTo()
    {
        // Arrange
        var records = Live.Datasets;
        var v = records.First(r => r.Id == "vegetation-svtm");
        v.Sizes.NetworkUnmeasuredBytes = v.Sizes.NetworkBytes;

        // Act
        var h = DatasetsModel.SummaryHeader(records, null);

        // Assert
        Assert.AreEqual("up to", h.Stats.First(s => s.Id == "downloaded").Prefix);
    }

    /// What:  a plan shows the download with "≈" and the sum of the planned network bytes.
    /// Why:   an estimate would be read as a measured size.
    /// ELI18: Before a download, sizes are marked as estimates.
    [TestMethod]
    [TestCategory("Datasets")]
    public void SummaryHeader_Plan_MarksTheDownloadAsEstimate()
    {
        // Arrange
        var plan = Plan;
        var net = plan.Datasets.Sum(r => r.Plan!.NetworkBytes);

        // Act
        var d = DatasetsModel.SummaryHeader(plan.Datasets, null).Stats.First(s => s.Id == "downloaded");

        // Assert
        Assert.AreEqual($"≈ {D.FormatBytes(net)}", $"{d.Prefix} {d.Value} {d.Unit}");
    }

    /// What:  the origin mix of a built model is the share of the cells, and derived cells count as estimated.
    /// Why:   made-up cells could be shown as real data.
    /// ELI18: The bar shows where the map values come from.
    [TestMethod]
    [TestCategory("Datasets")]
    public void OriginMix_BuiltModel_UsesTheCellShares()
    {
        // Arrange
        var bundled = Bundled;
        var cells = bundled.Summary!.Totals.CellShareByOrigin;

        // Act
        var m = DatasetsModel.OriginMix(bundled.Datasets, bundled.Summary);

        // Assert
        Assert.AreEqual("cells", m.Basis);
        CollectionAssert.AreEqual(new[] { "bundled", "synthetic" }, m.Parts.Select(p => p.Cls).ToArray());
        Assert.AreEqual(cells[DatasetOrigin.Derived], m.Parts[1].Share, 1e-6);
    }

    /// What:  a live forecast older than a day is called stale and points to the belt weather kit.
    /// Why:   old weather would be trusted in the field.
    /// ELI18: When the weather is old, the screen tells you to check it.
    [TestMethod]
    [TestCategory("Datasets")]
    [DataRow(3.0, false)]
    [DataRow(30.0, true)]
    public void Freshness_WeatherAge_FlagsStaleWeather(double hours, bool stale)
    {
        // Arrange
        var live = Live;
        var w = Of(live, "weather");

        // Act
        var f = DatasetsModel.Freshness(live.Datasets, live.Summary, w.Vintage.RetrievedAt + hours * 3.6e6, Tz);

        // Assert
        Assert.AreEqual(stale, f.WeatherStale);
    }

    /// What:  once the engine reports the fast tier, the model facts describe the fitted wind, not the 3-D air.
    /// Why:   the screen would claim air flow that was not simulated.
    /// ELI18: The screen describes what the engine really does.
    [TestMethod]
    [TestCategory("Datasets")]
    public void ModelFacts_FastTierEngine_SaysNoAirIsSimulated()
    {
        // Arrange
        var engine = new EngineInfo
        {
            Tier = QualityTier.Fast, TierRequested = TierRequest.Auto, TierCause = TierCause.AutoTune, TierReason = "Fast surface-wind model.",
            Atmosphere = new EngineAtmosphereInfo
            {
                Kind = AtmosphereEngineKind.Diagnostic, Nx = 45, Ny = 45, Nz = 20, DxM = 133.3, DzFirstM = 30, TopM = 3000, Stretch = 1.1,
                CurrentStepS = 10, MeanStepMs = 5, SpunUp = false, UpperAir = UpperAirSource.Preset, ViewDecimated = false,
            },
            Fire = null!, Embers = null!, Cadence = null!, Run = null!, Models = null!,
        };

        // Act
        var facts = DatasetsModel.ModelFacts(Bundled.Summary, engine);

        // Assert
        Assert.AreEqual("Fast: the forecast wind fitted to the terrain (no air flow simulated through time) (chosen by Auto after timing this phone)", facts.First(f => f.Key == "Detail tier").Value);
        StringAssert.Contains(facts.First(f => f.Key == "Wind grid").Note, "no air is simulated through time");
    }

    /// What:  only obtained data are named "Real data cover".
    /// Why:   made-up data would be presented as real.
    /// ELI18: The screen says "real" only for data that came from a source.
    [TestMethod]
    [TestCategory("Datasets")]
    [DataRow(DatasetOrigin.Bundled, 1.0, "Real data cover")]
    [DataRow(DatasetOrigin.Live, 0.4, "Real data cover")]
    [DataRow(DatasetOrigin.Synthetic, 0.0, "Real data cover")]
    [DataRow(DatasetOrigin.Preset, 1.0, "Covers")]
    [DataRow(DatasetOrigin.User, 1.0, "Covers")]
    [DataRow(DatasetOrigin.Derived, 1.0, "Covers")]
    public void CoverageWords_Origin_NamesOnlyObtainedDataReal(DatasetOrigin origin, double fraction, string label)
    {
        // Arrange
        var r = Of(Bundled, "terrain");
        r.Origin = origin;
        r.Coverage.Fraction = fraction;

        // Act
        var words = DatasetsModel.CoverageWords(r);

        // Assert
        Assert.AreEqual(label, words.Label);
    }

    /// What:  the filters count the records of each kind.
    /// Why:   a data set could be hidden from every filter.
    /// ELI18: Each filter button shows how many data sets it keeps.
    [TestMethod]
    [TestCategory("Datasets")]
    public void AvailableFilters_LiveBuild_CountsThePlaces()
    {
        // Arrange
        var live = Live;

        // Act
        var filters = DatasetsModel.AvailableFilters(live.Datasets);

        // Assert
        Assert.AreEqual(5, filters.First(f => f.Id == "places").Count);
    }

    /// What:  the sort by origin puts live data first and unused data last.
    /// Why:   the order would no longer match its name.
    /// ELI18: Sorting by origin starts with the newest downloads.
    [TestMethod]
    [TestCategory("Datasets")]
    public void SortRecords_ByOrigin_PutsLiveFirstAndUnusedLast()
    {
        // Arrange
        var live = Live;

        // Act
        var sorted = DatasetsModel.SortRecords(live.Datasets, "origin");

        // Assert
        Assert.AreEqual(DatasetOrigin.Live, sorted[0].Origin);
        Assert.AreEqual(DatasetOrigin.None, sorted[^1].Origin);
    }

    /// What:  a row of a data set that was not used says so.
    /// Why:   an unused data set would look like part of the model.
    /// ELI18: A data set that the model did not use is marked.
    [TestMethod]
    [TestCategory("Datasets")]
    public void RowModel_UnusedData_SaysNotUsed()
    {
        // Arrange
        var img = Of(Live, "imagery");

        // Act
        var row = DatasetsModel.RowModel(img, 1);

        // Assert
        Assert.AreEqual("Not used", row.Status!.Label);
    }

    /// What:  a planned row shows the download with "≈".
    /// Why:   an estimate would look measured.
    /// ELI18: A planned size has the sign for "about".
    [TestMethod]
    [TestCategory("Datasets")]
    public void RowModel_Planned_MarksTheSizeAsEstimate()
    {
        // Arrange
        var terrain = Of(Plan, "terrain");

        // Act
        var row = DatasetsModel.RowModel(terrain, 1);

        // Assert
        Assert.AreEqual($"≈ {D.FormatBytes(terrain.Plan!.NetworkBytes)}", row.Size);
    }

    /// What:  the size bars of a bundled record are obtained, unpacked and in memory.
    /// Why:   a bar could vanish or be mislabelled with no error.
    /// ELI18: The size part of the page compares three sizes.
    [TestMethod]
    [TestCategory("Datasets")]
    public void SizeFacts_BundledTerrain_ComparesThreeSizes()
    {
        // Arrange
        var terrain = Of(Bundled, "terrain");

        // Act
        var s = DatasetsModel.SizeFacts(terrain);

        // Assert
        CollectionAssert.AreEqual(new[] { "Obtained", "Unpacked", "In memory" }, s.Bars.Select(b => b.Label).ToArray());
    }

    /// What:  a weather series is dated by the days it covers, never "Captured".
    /// Why:   the day the copy was made would read as the day of the weather.
    /// ELI18: For weather, the screen shows the days it is about.
    [TestMethod]
    [TestCategory("Datasets")]
    public void TimeFacts_Weather_NamesTheDaysCovered()
    {
        // Arrange
        var w = Of(Live, "weather");

        // Act
        var facts = DatasetsModel.TimeFacts(w, w.Vintage.RetrievedAt, Tz);

        // Assert
        Assert.IsFalse(facts.Any(f => f.Key == "Captured"));
        Assert.IsTrue(facts.Any(f => f.Key == "Days covered"));
    }

    /// What:  the corners of the extent are written with the hemisphere letters.
    /// Why:   a sign error would put the area in the wrong place.
    /// ELI18: The page shows the corners of the area.
    [TestMethod]
    [TestCategory("Datasets")]
    public void SpaceFacts_Extent_WritesTheNorthWestCorner()
    {
        // Arrange
        var terrain = Of(Bundled, "terrain");
        var e = terrain.Extent!;

        // Act
        var corner = DatasetsModel.SpaceFacts(terrain).First(f => f.Key == "North-west corner").Value;

        // Assert
        Assert.AreEqual($"{Math.Abs(e.North).ToString("F4", System.Globalization.CultureInfo.InvariantCulture)}° S, {e.West.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)}° E", corner);
    }

    /// What:  a categorical distribution lists the largest class first.
    /// Why:   the chart would hide the main class.
    /// ELI18: The biggest share is at the top.
    [TestMethod]
    [TestCategory("Datasets")]
    public void Distribution_Categories_AreLargestFirst()
    {
        // Arrange
        var veg = Of(Bundled, "vegetation-svtm");

        // Act
        var d = DatasetsModel.Distribution(veg)!;

        // Assert
        CollectionAssert.AreEqual(d.Bars.Select(b => b.Share).OrderByDescending(x => x).ToArray(), d.Bars.Select(b => b.Share).ToArray());
    }

    /// What:  the memory groups add up to the total.
    /// Why:   parts of the memory would be lost from the card.
    /// ELI18: The three memory parts give the full sum.
    [TestMethod]
    [TestCategory("Datasets")]
    public void MemoryGroups_LiveBuild_AddsUp()
    {
        // Arrange
        var wm = Live.Summary!.WorkingMemory!;

        // Act
        var m = DatasetsModel.MemoryGroups(wm);

        // Assert
        Assert.AreEqual(wm.MainBytes + wm.WorkerBytes + wm.GpuBytes, m.Groups.Sum(g => g.Bytes));
    }

    /// What:  the storage headline, the dates and the quota words of one report.
    /// Why:   the user would delete or keep data on wrong numbers.
    /// ELI18: The screen shows how much the phone keeps.
    [TestMethod]
    [TestCategory("Datasets")]
    public void Storage_Report_WritesTheHeadline()
    {
        // Arrange
        var rep = new PhoneStorage(
            12_080_000,
            new BundledReport(true, 30_600_000, 204_000, [new BundledSiteReport("katoomba", "Katoomba", 4_400_000, "2026-09-29")]),
            [new CacheReport("weather", "Weather downloads", "x", 80_000, 2, Utc(2026, 9, 28), Utc(2026, 9, 30), [new PlaceBytes("Bilpin", 80_000)])],
            80_000,
            [new PackReport("p1", "Home", 12_000_000, Utc(2026, 9, 29), 1, 6000, -33.52, 150.42)],
            12_000_000,
            (3_300_000, 1_000_000_000), [], ["n"]);

        // Act
        var s = DatasetsModel.Storage(rep, Tz);

        // Assert
        Assert.AreEqual($"{D.FormatBytes(30_600_000)} bundled with the app · {D.FormatBytes(80_000)} of stored copies · 1 saved area ({D.FormatBytes(12_000_000)})", s.Headline);
    }

    /// What:  dates and partial dates are written as words; a range is not a date.
    /// Why:   a wrong or broken date would look real.
    /// ELI18: The screen writes dates in a form that people read.
    [TestMethod]
    [TestCategory("Datasets")]
    [DataRow("2026-09-07", "7 Sep 2026")]
    [DataRow("2026-09", "Sep 2026")]
    [DataRow("2016", "2016")]
    [DataRow("2019/2020", "")]
    [DataRow(null, "")]
    public void FormatIsoDay_Text_WritesTheDate(string? iso, string expected)
    {
        // Arrange

        // Act
        var day = DatasetsModel.FormatIsoDay(iso);

        // Assert
        Assert.AreEqual(expected, day);
    }

    /// What:  ages in words from seconds to days.
    /// Why:   old data would not look old.
    /// ELI18: The screen says how long ago a copy was made.
    [TestMethod]
    [TestCategory("Datasets")]
    [DataRow(20e3, "just now")]
    [DataRow(25 * 6e4, "25 min ago")]
    [DataRow(3 * 3.6e6, "3 h ago")]
    [DataRow(4 * 8.64e7, "4 days ago")]
    public void FormatAgo_Elapsed_SaysHowLong(double later, string expected)
    {
        // Arrange
        var then = Utc(2026, 9, 30, 6);

        // Act
        var words = DatasetsModel.FormatAgo(then, then + later);

        // Assert
        Assert.AreEqual(expected, words);
    }
}
