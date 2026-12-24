// From src/core/datasets.test.ts (the functions of Fs.Solver/Core/Datasets.cs, which the Data sets screen needs).
using System.Text.Json.Nodes;

namespace Fs.App.Tests;

[TestClass]
public sealed class DatasetsCoreTests
{
    internal static DatasetRecord Rec(string id, DatasetRole role, DatasetStatus status = DatasetStatus.Used, DatasetOrigin origin = DatasetOrigin.Live,
        string? attribution = null, double bytes = 1000, int requests = 1, string? what = null, DatasetVintage? vintage = null,
        double fraction = 1, DatasetOrigin? filled = null, string? filledBy = null, string? reason = null) => new()
    {
        Id = id,
        Role = role,
        Title = id,
        What = what ?? "What it is.",
        Why = "Why it is used.",
        Provider = new DatasetLink { Name = "Provider" },
        Licence = new DatasetLink { Name = "CC BY 4.0" },
        Attribution = attribution ?? $"© {id}",
        Endpoints = [],
        SourceServices = [],
        Format = "JSON",
        Kind = DatasetKind.Raster,
        Status = status,
        Origin = origin,
        FallbackReason = reason,
        Vintage = vintage ?? new DatasetVintage { RetrievedAt = Utc(2026, 9, 29), RetrievedBasis = RetrievedBasis.ThisBuild },
        Coverage = new DatasetCoverage { Fraction = fraction, FilledOrigin = filled, FilledBy = filledBy },
        Sizes = new DatasetSizes { TransferredBytes = bytes, NetworkBytes = bytes, CachedBytes = 0, Requests = requests },
        Stats = [],
        Evidence = new DatasetEvidence { Level = EvidenceLevel.Measured, Note = "n" },
        Warnings = [],
        Limitations = [],
    };

    internal static double Utc(int y, int m, int d, int h = 0, int min = 0) => new DateTimeOffset(y, m, d, h, min, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static SummaryInput Input() => new()
    {
        ScenarioId = "s",
        ScenarioName = "S, \"quoted\"",
        Seed = 3,
        BuiltAt = Utc(2026, 9, 30, 1),
        BuildDurationMs = 1234,
        Model = new DatasetModelSummary { Nx = 200, Ny = 200, Cells = 40000, CellSizeM = 30, ExtentM = 6000, DurationS = 14400, StartTime = 0 },
        Warnings = ["a", "a", "b"],
        Reproduce = new DatasetReproduce
        {
            ScenarioId = "s", Seed = 3, Centre = new DatasetCentre { Lat = -33.5, Lon = 150.4 }, Bbox = (150.37, -33.55, 150.43, -33.49),
            ExtentM = 6000, CellSizeM = 30, StartTime = 0, DurationS = 14400, WeatherMode = "now", Online = true,
        },
    };

    /// <summary>
    /// What:  a day is the New South Wales day.
    /// Why:   a copy made early on 5 October would be shown as 4 October.
    /// ELI18: Dates use the time of the place, not of London.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    [DataRow(2026, 10, 4, 19, 47, "Australia/Sydney", "2026-10-05")]
    [DataRow(2026, 9, 29, 3, 0, "Australia/Sydney", "2026-09-29")]
    [DataRow(2026, 6, 30, 14, 30, "Australia/Sydney", "2026-07-01")]
    [DataRow(2026, 10, 4, 19, 47, "UTC", "2026-10-04")]
    public void LocalDay_Instant_GivesTheDayOfThePlace(int y, int m, int d, int h, int min, string zone, string day)
    {
        // Arrange
        var ms = Utc(y, m, d, h, min);

        // Act
        var result = Datasets.LocalDay(ms, zone);

        // Assert
        Assert.AreEqual(day, result);
    }

    /// <summary>
    /// What:  a time that is not there gives an empty day.
    /// Why:   the screen would print 1970 or an error.
    /// ELI18: No time gives no date.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    [DataRow(0.0)]
    [DataRow(null)]
    [DataRow(double.NaN)]
    public void LocalDay_NoTime_IsEmpty(double? ms)
    {
        // Arrange
        // (the row is the input)

        // Act
        var result = Datasets.LocalDay(ms);

        // Assert
        Assert.AreEqual("", result);
    }

    /// <summary>
    /// What:  bytes are counted in thousands, with one decimal.
    /// Why:   the sizes would differ from the Android storage screen and from the web application.
    /// ELI18: 1 KB is 1000 bytes.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    [DataRow(0.0, "0 B")]
    [DataRow(999.0, "999 B")]
    [DataRow(1000.0, "1.0 KB")]
    [DataRow(1449.0, "1.4 KB")]
    [DataRow(999_949.0, "999.9 KB")]
    [DataRow(999_999.0, "1.0 MB")]
    [DataRow(1_411_059.0, "1.4 MB")]
    [DataRow(3.2e9, "3.2 GB")]
    [DataRow(double.NaN, "0 B")]
    [DataRow(-5.0, "0 B")]
    [DataRow(double.PositiveInfinity, "0 B")]
    [DataRow(null, "0 B")]
    public void FormatBytes_Value_IsBaseTen(double? bytes, string text)
    {
        // Arrange
        // (the row is the input)

        // Act
        var result = Datasets.FormatBytes(bytes);

        // Assert
        Assert.AreEqual(text, result);
    }

    /// <summary>
    /// What:  counts, shares, durations and ages read as in the web application.
    /// Why:   a wrong form changes every line of the Data sets screen.
    /// ELI18: Numbers look the same in both programs.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    [DataRow("count", 7368.0, "7\u2009368")]
    [DataRow("count", double.NaN, "0")]
    [DataRow("percent", 0.0, "0 %")]
    [DataRow("percent", 0.0004, "<0.1 %")]
    [DataRow("percent", 0.034, "3.4 %")]
    [DataRow("percent", 0.834, "83 %")]
    [DataRow("duration", 230.0, "230 ms")]
    [DataRow("duration", 1400.0, "1.4 s")]
    [DataRow("duration", 125_000.0, "2 min 5 s")]
    [DataRow("age", 0.4, "24 min old")]
    [DataRow("age", 7.0, "7 h old")]
    [DataRow("age", 72.0, "3 days old")]
    public void Format_Value_ReadsAsInTheWebApplication(string what, double value, string text)
    {
        // Arrange
        Func<double, string> format = what switch
        {
            "count" => v => Datasets.FormatCount(v),
            "percent" => v => Datasets.FormatPercent(v),
            "duration" => v => Datasets.FormatDuration(v),
            _ => Datasets.FormatAge,
        };

        // Act
        var result = format(value);

        // Assert
        Assert.AreEqual(text, result);
    }

    private static DatasetRecord[] Four() =>
    [
        Rec("roads", DatasetRole.Context, bytes: 5),
        Rec("terrain", DatasetRole.Terrain),
        Rec("weather", DatasetRole.Weather, status: DatasetStatus.Fallback, reason: "offline"),
        Rec("zz-new", DatasetRole.Context),
    ];

    /// <summary>
    /// What:  records sort by role, then the known id order; other keys put their own first.
    /// Why:   the list of the screen would be in a random order.
    /// ELI18: The data sets always come in the same order.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    [DataRow(DatasetSortKey.Order, "terrain weather roads zz-new")]
    [DataRow(DatasetSortKey.Status, "weather terrain roads zz-new")]
    [DataRow(DatasetSortKey.Size, "terrain weather zz-new roads")]
    public void SortDatasets_Key_GivesTheOrder(DatasetSortKey by, string ids)
    {
        // Arrange
        var records = Four();

        // Act
        var sorted = Datasets.SortDatasets(records, by);

        // Assert
        Assert.AreEqual(ids, string.Join(' ', sorted.Select(r => r.Id)));
    }

    /// <summary>
    /// What:  records group by role, with the title and the bytes of each group.
    /// Why:   the group headings would be wrong.
    /// ELI18: The list has one heading for each kind of data.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    public void GroupByRole_Records_GroupsWithTotals()
    {
        // Arrange
        var records = Four();

        // Act
        var groups = Datasets.GroupByRole(records);

        // Assert
        Assert.AreEqual("Terrain Weather Context|1005|Roads, homes and places",
            $"{string.Join(' ', groups.Select(g => g.Role))}|{groups[2].TransferredBytes}|{groups[2].Title}");
    }

    /// <summary>
    /// What:  a record replaces the one with the same id and the summary counts again.
    /// Why:   a data set read later would be counted twice.
    /// ELI18: A new line replaces the old line.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    public void UpsertDataset_SameId_ReplacesAndRetotals()
    {
        // Arrange
        var records = Four();
        var summary = Datasets.SummariseDatasets(records, Input());

        // Act
        var next = Datasets.UpsertDataset(records, Rec("roads", DatasetRole.Context, bytes: 50, requests: 2));
        var again = Datasets.Resummarise(summary, next);

        // Assert
        Assert.AreEqual((4, summary.Totals.TransferredBytes + 45), (next.Length, again.Totals.TransferredBytes));
    }

    private static DatasetSummary FiveSummary() => Datasets.SummariseDatasets(
    [
        Rec("terrain", DatasetRole.Terrain, origin: DatasetOrigin.Bundled, bytes: 100, requests: 2),
        Rec("vegetation-svtm", DatasetRole.Vegetation, status: DatasetStatus.Partial, origin: DatasetOrigin.Bundled, fraction: 0.8, filledBy: "inferred", filled: DatasetOrigin.Derived),
        Rec("canopy-height", DatasetRole.Canopy, status: DatasetStatus.Fallback, origin: DatasetOrigin.None, reason: "none here", fraction: 0, filled: DatasetOrigin.Derived),
        Rec("fire-history", DatasetRole.FireHistory),
        Rec("weather", DatasetRole.Weather, origin: DatasetOrigin.Cache, vintage: new DatasetVintage { RetrievedAt = 1, RetrievedBasis = RetrievedBasis.StoredCopy, Stale = true, AgeHoursAtBuild = 9, StaleAfterHours = 6 }),
    ], Input());

    /// <summary>
    /// What:  the summary counts the records, their statuses and their bytes, and keeps each warning once.
    /// Why:   the totals of the screen would be wrong.
    /// ELI18: The sum is correct.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    public void SummariseDatasets_Records_CountsThem()
    {
        // Arrange
        // (five records)

        // Act
        var s = FiveSummary();

        // Assert
        Assert.AreEqual("5 3 1 1 4100 a b",
            $"{s.Totals.Count} {s.Totals.ByStatus[DatasetStatus.Used]} {s.Totals.ByStatus[DatasetStatus.Partial]} {s.Totals.ByStatus[DatasetStatus.Fallback]} {s.Totals.TransferredBytes} {string.Join(' ', s.Warnings)}");
    }

    /// <summary>
    /// What:  the share of the map cells by origin counts what real data did not cover under its filler.
    /// Why:   made-up cells would be shown as real data.
    /// ELI18: The program says which part of the map is real.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    public void SummariseDatasets_PartialCoverage_SharesCellsByOrigin()
    {
        // Arrange
        // (five records)

        // Act
        var share = FiveSummary().Totals.CellShareByOrigin;

        // Assert
        Assert.AreEqual((1.0, 0.45, 0.3), (Math.Round(share.Values.Sum(), 6), share[DatasetOrigin.Bundled], share[DatasetOrigin.Derived]));
    }

    /// <summary>
    /// What:  substitutes and stale data are listed with their reason.
    /// Why:   the reader would not know that a data set is not what it says.
    /// ELI18: Old or replaced data is named.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    public void SummariseDatasets_SubstituteAndStale_AreFallbacks()
    {
        // Arrange
        // (five records)

        // Act
        var fallbacks = FiveSummary().Fallbacks;

        // Assert
        Assert.AreEqual("vegetation-svtm canopy-height weather|Stored data 9 h old at build time (stale after 6 h).",
            $"{string.Join(' ', fallbacks.Select(f => f.Id))}|{fallbacks[2].Reason}");
    }

    /// <summary>
    /// What:  weather is stale after 6 h for a forecast and 24 h for a past day; presets never are.
    /// Why:   old weather would look current.
    /// ELI18: The program warns about old weather.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    [DataRow(WeatherStaleKind.Forecast, DatasetOrigin.Cache, true)]
    [DataRow(WeatherStaleKind.Past, DatasetOrigin.Cache, false)]
    [DataRow(WeatherStaleKind.Forecast, DatasetOrigin.Preset, false)]
    public void WeatherStaleness_SevenHoursOld_DependsOnKindAndOrigin(WeatherStaleKind kind, DatasetOrigin origin, bool stale)
    {
        // Arrange
        var now = Utc(2026, 9, 30, 12);
        var record = Rec("weather", DatasetRole.Weather, origin: origin, vintage: new DatasetVintage { RetrievedAt = now - 7 * 3.6e6, RetrievedBasis = RetrievedBasis.StoredCopy });

        // Act
        var result = Datasets.WeatherStaleness(record, now, kind);

        // Assert
        Assert.AreEqual(stale, result.Stale);
    }

    private static DatasetRecord[] Credited() =>
    [
        Rec("terrain", DatasetRole.Terrain, attribution: "© A"),
        Rec("roads", DatasetRole.Context, attribution: "© A"),
        Rec("weather", DatasetRole.Weather, origin: DatasetOrigin.Preset, attribution: "FireSim"),
        Rec("bundled-site", DatasetRole.Bundle, origin: DatasetOrigin.Bundled, attribution: "FireSim"),
        Rec("imagery", DatasetRole.Imagery, origin: DatasetOrigin.Bundled, attribution: "© NSW",
            vintage: new DatasetVintage { RetrievedAt = 1, RetrievedBasis = RetrievedBasis.BundleCapture, CaptureSummary = "a mosaic of several capture dates" }),
    ];

    /// <summary>
    /// What:  credit lines name only real data, each once.
    /// Why:   the map would credit a provider that gave nothing, or miss one.
    /// ELI18: The program names the owners of the data it used.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    [DataRow(null, "© A|© NSW")]
    [DataRow("imagery", "© NSW")]
    public void CreditLines_Records_NamesRealDataOnce(string? only, string lines)
    {
        // Arrange
        var records = Credited();

        // Act
        var result = Datasets.CreditLines(records, only is null ? null : [only]);

        // Assert
        Assert.AreEqual(lines, string.Join('|', result));
    }

    /// <summary>
    /// What:  the photo credit carries its capture text.
    /// Why:   the photo would look newer than it is.
    /// ELI18: The credit tells when the photo was taken.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    public void ImageryCredit_UsedPhoto_AddsTheCaptureText()
    {
        // Arrange
        var records = Credited();

        // Act
        var credit = Datasets.ImageryCredit(records);

        // Assert
        Assert.AreEqual("Aerial photo © NSW; a mosaic of several capture dates", credit);
    }

    private sealed class Inner
    {
        public double[] A { get; } = new double[10];
    }

    private sealed class Root
    {
        public float[] X { get; } = new float[100];
        public float[]? Y { get; set; }
        public Inner[] Z { get; set; } = [];
        public Dictionary<string, int[]> M { get; } = new() { ["k"] = new int[5] };
        public string S { get; } = "text";
        public int N { get; } = 5;
        public Root? Self { get; set; }
    }

    private static (Root Root, Inner Inner) Graph()
    {
        var inner = new Inner();
        var root = new Root { Z = [inner, inner] };
        root.Y = root.X;
        root.Self = root;
        return (root, inner);
    }

    /// <summary>
    /// What:  each array is counted once, under the first key of the root that reaches it.
    /// Why:   the memory figure of a run would count shared arrays twice.
    /// ELI18: The program counts each block of memory one time.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    public void TypedArrayFootprint_SharedAndCyclic_CountsEachArrayOnce()
    {
        // Arrange
        var (root, _) = Graph();

        // Act
        var r = Datasets.TypedArrayFootprint(root);

        // Assert
        Assert.AreEqual("500 3 x=400 z=80 m=20", $"{r.Bytes} {r.Buffers} {string.Join(' ', r.ByKey.Select(p => $"{p.Key}={p.Value}"))}");
    }

    /// <summary>
    /// What:  the arrays of a skipped object are not counted.
    /// Why:   the scenario would be counted in the memory of the engine as well.
    /// ELI18: A part that is set aside does not count.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    public void TypedArrayFootprint_Skip_LeavesTheObjectOut()
    {
        // Arrange
        var (root, inner) = Graph();

        // Act
        var r = Datasets.TypedArrayFootprint(root, new TypedArrayFootprintOptions { Skip = [inner] });

        // Assert
        Assert.AreEqual(420, r.Bytes);
    }

    private static DatasetRecord[] Two()
    {
        var terrain = Rec("terrain", DatasetRole.Terrain);
        terrain.Stats = [new DatasetStat { Label = "Relief, \"high\"", Value = "827 m", Raw = 827, Unit = "m" }];
        terrain.Warnings = ["w1"];
        terrain.Limitations = ["l1"];
        var weather = Rec("weather", DatasetRole.Weather, status: DatasetStatus.Fallback, origin: DatasetOrigin.Preset, reason: "offline, no stored forecast");
        weather.Endpoints = [new DatasetEndpoint { Host = "api.open-meteo.com", Path = "/v1/forecast" }];
        return [terrain, weather];
    }

    /// <summary>
    /// What:  a sound record set has no issues.
    /// Why:   the checker would report good data as broken.
    /// ELI18: Good data gives an empty list.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    public void DatasetIssues_SoundRecords_IsEmpty()
    {
        // Arrange
        var records = Two();

        // Act
        var issues = Datasets.DatasetIssues(records);

        // Assert
        Assert.AreEqual("", string.Join('\n', issues));
    }

    /// <summary>
    /// What:  each fault of a broken record is named.
    /// Why:   a broken record would reach the screen unnoticed.
    /// ELI18: The checker finds bad data.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    public void DatasetIssues_BrokenRecords_NamesEachFault()
    {
        // Arrange
        var x = Rec("x", DatasetRole.Terrain, status: DatasetStatus.Fallback, what: "NaN metres", bytes: 1.5, requests: -1);
        x.Endpoints = [new DatasetEndpoint { Host = "h", Path = "/q?key=1" }];

        // Act
        var issues = string.Join('\n', Datasets.DatasetIssues([x, Rec("x", DatasetRole.Terrain)]));

        // Assert
        string[] wanted = ["duplicate id", "sizes.transferredBytes", "sizes.requests", "fallback without a reason", "endpoint with a query", "contains 'NaN'"];
        Assert.AreEqual("", string.Join(", ", wanted.Where(w => !issues.Contains(w))), issues);
    }

    /// <summary>
    /// What:  the JSON of the records of a real build is the same, character for character, as the TypeScript one.
    /// Why:   a copied inventory would differ between the two programs: keys, numbers or escapes.
    /// ELI18: Both programs write the same file.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    [DataRow("katoomba-bundled.json")]
    [DataRow("live-nondemo.json")]
    [DataRow("offline-synthetic.json")]
    public void DatasetsToJson_Fixture_GivesTheSameTextAsTypeScript(string name)
    {
        // Arrange
        var file = Fixtures.Load(name);

        // Act
        var text = Datasets.DatasetsToJson(file.Datasets, file.Summary);

        // Assert
        var expected = Fixtures.Text(name).TrimEnd('\n');
        var at = Enumerable.Range(0, Math.Min(expected.Length, text.Length)).FirstOrDefault(i => expected[i] != text[i], -1);
        Assert.IsTrue(text == expected, at < 0 ? $"lengths {expected.Length} and {text.Length}" : $"at {at}: {expected.Substring(Math.Max(0, at - 60), 120)} / {text.Substring(Math.Max(0, at - 60), 120)}");
    }

    /// <summary>
    /// What:  absent and non-finite values are written as JSON writes them, with sorted keys.
    /// Why:   the export would hold "NaN", which no reader accepts.
    /// ELI18: The file is always valid.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    public void StableStringify_NonFiniteAndUnsorted_GivesValidSortedJson()
    {
        // Arrange
        var value = new Dictionary<string, object?> { ["b"] = 1, ["a"] = new object?[] { double.NaN, null, new float[] { 1 } } };

        // Act
        var text = Datasets.StableStringify(value, 0);

        // Assert
        Assert.AreEqual("{\"a\":[null,null,[1]],\"b\":1}", text);
    }

    /// <summary>
    /// What:  a number is written as JavaScript writes it.
    /// Why:   a seed, a size or a cell length would read differently in the two programs.
    /// ELI18: The same number gives the same letters.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    [DataRow(0.0, "0")]
    [DataRow(-0.0, "0")]
    [DataRow(30.0, "30")]
    [DataRow(0.01044, "0.01044")]
    [DataRow(-33.674531, "-33.674531")]
    [DataRow(1e15, "1000000000000000")]
    [DataRow(1e21, "1e+21")]
    [DataRow(1e-6, "0.000001")]
    [DataRow(1.5e-7, "1.5e-7")]
    [DataRow(123456.789, "123456.789")]
    public void JsNumber_Value_ReadsAsJavaScript(double value, string text)
    {
        // Arrange
        // (the row is the input)

        // Act
        var result = Datasets.JsNumber(value);

        // Assert
        Assert.AreEqual(text, result);
    }

    /// <summary>
    /// What:  the CSV has one quoted row per data set, or one per stat, with CRLF line ends.
    /// Why:   a spreadsheet would read the columns wrongly.
    /// ELI18: The table file opens correctly.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    public void DatasetsToCsv_Records_IsRfc4180()
    {
        // Arrange
        var records = Two();

        // Act
        var csv = Datasets.DatasetsToCsv(records);
        var stats = Datasets.DatasetsToCsv(records, stats: true);

        // Assert
        var lines = csv.Split("\r\n");
        Assert.IsTrue(lines.Length == 4 && lines[0].Split(',').Length == 30 && csv.Contains("api.open-meteo.com/v1/forecast")
            && stats.Contains("\"Relief, \"\"high\"\"\"") && !(csv + stats).Contains("NaN"), csv + stats);
    }

    /// <summary>
    /// What:  the plain text names every data set, its status, size and reasons.
    /// Why:   a shared report would leave out a substitute.
    /// ELI18: The text report tells the whole story.
    /// </summary>
    [TestMethod]
    [TestCategory("Datasets")]
    public void DatasetsToText_Records_NamesStatusSizeAndReasons()
    {
        // Arrange
        var records = Two();

        // Act
        var text = Datasets.DatasetsToText(records, Datasets.SummariseDatasets(records, Input()));

        // Assert
        string[] wanted = ["FireSim data sets: S, \"quoted\"", "Not real data, or only partly:", "Why a substitute: offline, no stored forecast", "Size: 1.0 KB in all", "! w1"];
        Assert.AreEqual("", string.Join(", ", wanted.Where(w => !text.Contains(w))), text);
    }
}
