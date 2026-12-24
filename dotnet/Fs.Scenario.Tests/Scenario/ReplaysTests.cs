// src/scenario/replays.test.ts: replays (spec §11.4) and their drought (§5.7–§5.8 vectors, two KBDI passes with the demo table R).
// The comparison with the UI's list is not here: the list of the screens is not ported in this project.
using Fs.Scenario.Data;
using Fs.Scenario.Tests.DataLoading;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
[DoNotParallelize]
public sealed class ReplaysTests
{
    private static readonly string[] Ids =
    [
        "katoomba-2013-10-16", "grose-2019-12-19", "gospers-2019-12-19", "kanangra-2019-12-17", "budawangs-2019-12-30", "thredbo-2020-01-02", "warrumbungles-2013-01-12",
    ];

    [ClassInitialize]
    public static void Assets_(TestContext _) => Assets.SetNodePublicDir(Kit.Public + Path.DirectorySeparatorChar);

    /// What:  the ids, sites and texts of the catalogue.
    /// Why:   a replay with a wrong id would not load, or would have no story.
    /// ELI18: Each old fire day has a name made of its place and its date.
    [TestMethod]
    [TestCategory("Replays")]
    public void All_TheCatalogue_NamesEachReplayBySiteAndDate()
    {
        // Arrange
        // Act
        var all = Replays.All;

        // Assert
        CollectionAssert.AreEquivalent(Ids, all.Select(r => r.Id).ToArray());
        Assert.IsTrue(all.All(r => r.Id == $"{r.Site}-{r.Date}" && DemoSites.All.Any(s => s.Id == r.Site) && r.Name.Length > 5 && r.Story.Length > 20));
    }

    /// What:  public/replays holds the same bytes as the recorded fixtures.
    /// Why:   the app's offline data could drift from the data the vectors were checked on.
    /// ELI18: The files the app ships must be the same as the test files.
    [TestMethod]
    [DynamicData(nameof(Files))]
    [TestCategory("Replays")]
    public void PublicReplays_AFile_IsTheFixtureByteForByte(string id, string suffix)
    {
        // Arrange
        byte[] fixture = File.ReadAllBytes(Path.Combine(Kit.RepoRoot, "tests", "fixtures", "live", $"replay-{id}{suffix}.json"));

        // Act
        byte[] shipped = Kit.PublicFile($"replays/{id}{suffix}.json");

        // Assert
        CollectionAssert.AreEqual(fixture, shipped);
    }

    public static IEnumerable<object[]> Files() => Ids.SelectMany(id => new[] { new object[] { id, "" }, [id, "-daily365"] });

    /// What:  each replay loads offline, starts at 10:00 LMST and gives the drought of the spec's vectors.
    /// Why:   a replayed fire day would be drier or wetter than the real one.
    /// ELI18: Each old fire day starts in the morning and has the known dryness.
    [TestMethod]
    [DataRow("gospers-2019-12-19", 125.4, 10.0)]
    [DataRow("grose-2019-12-19", 118.6, 9.88)]
    [DataRow("kanangra-2019-12-17", 76.1, 8.86)]
    [DataRow("budawangs-2019-12-30", 118.9, 9.89)]
    [DataRow("thredbo-2020-01-02", 63.9, 8.45)]
    [DataRow("katoomba-2013-10-16", 74.9, 8.83)]
    [DataRow("warrumbungles-2013-01-12", 145.9, 10.0)]
    [TestCategory("Replays")]
    public async Task LoadReplay_ABundledDay_MatchesTheDroughtVectors(string id, double kbdi, double df)
    {
        // Arrange
        // Act
        LoadedReplay r = await Replays.LoadReplay(id);
        double rain = ScenarioParams.DemoAnnualRainfall(r.Info.Site)!.Value;
        DroughtResult d = WeatherSources.DroughtFromDaily(r.Daily, rain, WeatherSources.RainTodayBefore(r.Series, r.DefaultStart));

        // Assert
        Assert.AreEqual(id, r.Info.Id);
        Assert.AreEqual(WeatherSourceKind.Historical, r.Series.Kind);
        Assert.AreEqual(UpperAirSource.Synthetic, r.Series.UpperAirSource);
        Assert.HasCount(365, r.Daily);
        Assert.IsLessThan(0, string.CompareOrdinal(r.Daily[^1].Date, r.Info.Date));
        Assert.AreEqual(10, Physics.LmstHour(r.DefaultStart, r.Series.Location.Lon), 0.05);
        Assert.AreEqual(r.Info.Date, DateTimeOffset.FromUnixTimeMilliseconds((long)(r.DefaultStart + 10 * 3.6e6)).UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        Assert.IsLessThanOrEqualTo(r.DefaultStart, r.Series.Hours[0].Time);
        Assert.AreEqual(kbdi, d.Kbdi, 3);
        Assert.AreEqual(df, d.Df, 0.3);
        Assert.HasCount(20, d.RainLast20);
        Assert.AreEqual(rain, d.AnnualRainfall);
    }

    /// What:  a start moved by the user, inside, after and before the file.
    /// Why:   a run could start with no weather left, or before the data.
    /// ELI18: A moved start stays inside the weather of the file, with four hours left.
    [TestMethod]
    [TestCategory("Replays")]
    public async Task ClampReplayStart_AMovedStart_StaysInsideTheFile()
    {
        // Arrange
        LoadedReplay r = await Replays.LoadReplay("gospers-2019-12-19");
        double first = r.Series.Hours[0].Time;
        double last = r.Series.Hours[^1].Time;

        // Act
        var inside = Replays.ClampReplayStart(r.Series, r.DefaultStart + 3.6e6);
        var late = Replays.ClampReplayStart(r.Series, last);
        var early = Replays.ClampReplayStart(r.Series, first - 1e7);

        // Assert
        Assert.AreEqual((r.DefaultStart + 3.6e6, false), inside);
        Assert.AreEqual((last - 4 * 3.6e6, true), late);
        Assert.AreEqual(first, early.Start);
    }

    /// What:  the default start time of a date.
    /// Why:   replays would start at another hour of the day.
    /// ELI18: The default start is ten in the morning by the sun.
    [TestMethod]
    [TestCategory("Replays")]
    public void ReplayDefaultStart_ADateAndLongitude_IsTenLmstToTheMinute()
    {
        // Arrange
        // Act
        double t = Replays.ReplayDefaultStart("2019-12-19", 150);

        // Assert
        Assert.AreEqual(ScenarioKit.Utc(2019, 12, 19), t);
    }

    /// What:  an id that is not in the catalogue.
    /// Why:   a typo would give an empty replay with no error.
    /// ELI18: An unknown old fire day gives an error.
    [TestMethod]
    [TestCategory("Replays")]
    public async Task LoadReplay_AnUnknownId_Throws()
    {
        // Arrange
        // Act
        InvalidOperationException e = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => Replays.LoadReplay("nowhere-2020-01-01"));

        // Assert
        StringAssert.Contains(e.Message, "Unknown replay");
    }
}
