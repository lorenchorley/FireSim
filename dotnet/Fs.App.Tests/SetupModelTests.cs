// The Setup form's pure parts: src/ui/setupModel.test.ts. The cases that need the scenario builder or the data planner
// (resolveRequest, planScenarioData, buildScenario, the ledger) are not here: those are not ported yet.
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Fs.App.Tests;

[TestClass]
public sealed class SetupModelTests
{
    private static readonly double NOW = new DateTimeOffset(2026, 9, 30, 2, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private const string Share = "Mount Tomah Botanic Garden\nhttps://www.google.com/maps/place/Mount+Tomah+Botanic+Garden/@-33.5447,150.4097,17z/data=!4m6!3m5!1s0x6b1292f3c1e5d9e1:0x5017d681632a3b0!8m2!3d-33.5447!4d150.4097";

    private static SetupState Manual(string text, string name = "") =>
        SetupModel.DefaultSetup(NOW) with { Where = WhereMode.Manual, ManualText = text, ManualName = name };

    private static DatasetRecord[] Fixture(string name) =>
        JsonDocument.Parse(Repo.Read($"tests/fixtures/datasets/{name}")).RootElement.GetProperty("datasets").Deserialize<DatasetRecord[]>(WireEnums.Options)!;

    private static TierRequest? Tier(PerformanceMode m) => SetupModel.TierOf(SettingsModel.PerformanceProfileOf(m).Tier);

    /// <summary>
    /// What:  the chips, the hint and the cell say the size and the wind of the request that is built, for every choice.
    /// Why:   the screen would promise a finer grid than the model has.
    /// ELI18: The text of the buttons agrees with what the program builds.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void DetailChoices_EveryAreaDetailAndMode_AgreeWithTheRequest()
    {
        // Arrange
        var wrong = new List<string>();

        // Act
        foreach (var performance in new[] { PerformanceMode.Auto, PerformanceMode.Battery, PerformanceMode.Quality })
        foreach (var km in SetupModel.EXTENTS_KM)
        foreach (var detail in new[] { Detail.Fast, Detail.Normal, Detail.Detailed })
        {
            var s = SetupModel.DefaultSetup(NOW) with { DemoSiteId = "katoomba", Detail = detail, ExtentKm = km };
            var options = SetupModel.BuildRequest(s, performance, NOW).Options!;
            var cell = SetupModel.DetailCell(km, detail, Tier(performance));
            var label = SetupModel.DetailChoices(km, Tier(performance)).First(c => c.Value == detail).Label;
            var fast = options.Tier == TierRequest.Fast;
            var built = SetupModel.BuiltFireCell(km * 1000, options.FireCellSize, options.Tier);
            if (cell.CellM != built.CellM || cell.TwoD != fast || label.Contains("2-D", StringComparison.Ordinal) != fast
                || !label.Contains($"{built.CellM} m", StringComparison.Ordinal) || !SetupModel.DetailHint(km, detail, Tier(performance)).StartsWith($"{built.CellM} m cells", StringComparison.Ordinal))
                wrong.Add($"{detail} {km} km {performance}: {label}");
        }

        // Assert
        Assert.IsEmpty(wrong, string.Join("; ", wrong));
    }

    /// <summary>
    /// What:  Normal at 6 km says 20 m with the Detail mode and 30 m with Balanced, and 9 km cannot have 20 m.
    /// Why:   the old hint said 30 m for both.
    /// ELI18: The cell size depends on the speed choice and on the size of the area.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(6, Detail.Normal, PerformanceMode.Quality, 20, false)]
    [DataRow(6, Detail.Normal, PerformanceMode.Auto, 30, false)]
    [DataRow(9, Detail.Detailed, PerformanceMode.Auto, 30, true)]
    public void DetailCell_Choice_GivesTheBuiltCell(int km, Detail detail, PerformanceMode performance, int cellM, bool coarsened)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var c = SetupModel.DetailCell(km, detail, Tier(performance));

        // Assert
        Assert.AreEqual(((double)cellM, coarsened), (c.CellM, c.Coarsened));
    }

    /// <summary>
    /// What:  the three chips of a small area are worded with their cell sizes and the 2-D wind.
    /// Why:   the buttons would not say what they change.
    /// ELI18: Each button says its cell size.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void DetailChoices_ThreeKilometres_NameTheCells()
    {
        // Arrange and nothing else.

        // Act
        var labels = SetupModel.DetailChoices(3, TierRequest.Auto).Select(c => c.Label).ToArray();

        // Assert
        CollectionAssert.AreEqual(new[] { "Fast · 30 m 2-D", "Normal · 30 m", "Detailed · 20 m" }, labels);
    }

    /// <summary>
    /// What:  the wind hint promises the 3-D wind only when it is certain.
    /// Why:   the person would be told of a 3-D wind that a slow phone does not give.
    /// ELI18: The text about wind is honest about the doubt.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(Detail.Normal, PerformanceMode.Auto, "a 3-D wind, or a simple 2-D surface wind if this phone is far too slow for it (decided when the run starts)")]
    [DataRow(Detail.Normal, PerformanceMode.Battery, "simple 2-D surface wind")]
    [DataRow(Detail.Fast, PerformanceMode.Auto, "simple 2-D surface wind")]
    [DataRow(Detail.Normal, PerformanceMode.Quality, "3-D wind")]
    public void WindHint_DetailAndMode_NamesTheWind(Detail detail, PerformanceMode performance, string hint)
    {
        // Arrange
        var cell = SetupModel.DetailCell(6, detail, Tier(performance));

        // Act
        var actual = SetupModel.WindHint(cell);

        // Assert
        Assert.AreEqual(hint, actual);
    }

    /// <summary>
    /// What:  the line under the detail chips names the cell size, the grid, the cell count, the wind and why 20 m was refused.
    /// Why:   the person would not know what grid the model gets.
    /// ELI18: The line under the buttons describes the grid.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(6, Detail.Normal, PerformanceMode.Battery, "30 m cells, 200 × 200 = 40,000 cells, simple 2-D surface wind. Finer cells show gullies and cliffs better but run slower.")]
    [DataRow(9, Detail.Detailed, PerformanceMode.Quality, "30 m cells, 300 × 300 = 90,000 cells, 3-D wind. 20 m needs an area of 6 km or less. Finer cells show gullies and cliffs better but run slower.")]
    public void DetailNote_Choice_DescribesTheGrid(int km, Detail detail, PerformanceMode performance, string expected)
    {
        // Arrange
        var cell = SetupModel.DetailCell(km, detail, Tier(performance));

        // Act
        var note = SetupModel.DetailNote(cell);

        // Assert
        Assert.AreEqual(expected, note);
    }

    /// <summary>
    /// What:  the duration chips are the usual ones plus a saved whole hour that is not one of them.
    /// Why:   a saved duration would have no chip and look unchosen.
    /// ELI18: A saved time stays as a button.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(6, new[] { 1, 2, 3, 6, 9, 12 })]
    [DataRow(4, new[] { 1, 2, 3, 4, 6, 9, 12 })]
    [DataRow(0, new[] { 1, 2, 3, 6, 9, 12 })]
    public void DurationChoices_Current_AreOffered(int current, int[] expected)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var actual = SetupModel.DurationChoices(current).ToArray();

        // Assert
        CollectionAssert.AreEqual(expected, actual);
    }

    /// <summary>
    /// What:  the planned rows of the recorded live Bilpin plan have their badges, sizes, providers and notes.
    /// Why:   the person would not see what is downloaded, estimated or missing before the build.
    /// ELI18: The list of data says where each item comes from.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("terrain", "origin", "live", "Live")]
    [DataRow("canopy-height", "origin", "synthetic", "Estimated instead")]
    [DataRow("imagery", "badge", null, "Not available here")]
    [DataRow("fuel-derived", "badge", null, "Worked out")]
    public void PlanRowOf_LiveBilpinPlan_HasItsBadge(string id, string kind, string? origin, string label)
    {
        // Arrange
        var record = Fixture("live-nondemo.plan.json").First(r => r.Id == id);

        // Act
        var badge = SetupModel.PlanRowOf(record, true).Badge;

        // Assert
        Assert.AreEqual((kind, origin), (badge.Kind, badge.Origin));
        if (origin != "synthetic") Assert.AreEqual(label, badge.Label);
    }

    /// <summary>
    /// What:  the ground height row gives its network size with "≈", its short provider, and a substitute row has a note.
    /// Why:   sizes and reasons would be missing from the plan.
    /// ELI18: The row shows how much is downloaded.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void PlanRowOf_LiveBilpinPlan_HasSizeProviderAndNote()
    {
        // Arrange
        var records = Fixture("live-nondemo.plan.json");
        var terrain = records.First(r => r.Id == "terrain");

        // Act
        var row = SetupModel.PlanRowOf(terrain, true);
        var canopy = SetupModel.PlanRowOf(records.First(r => r.Id == "canopy-height"), true);

        // Assert
        Assert.AreEqual(($"≈ {SetupModel.FormatBytes(terrain.Plan!.NetworkBytes)}", "Mapzen Terrain Tiles on AWS Open Data"), (row.Size, row.Provider));
        Assert.IsFalse(string.IsNullOrEmpty(canopy.Note));
    }

    /// <summary>
    /// What:  the totals of the Bilpin plan give the download, "Works offline: no" and one warning naming what needs signal.
    /// Why:   a person with no coverage would not be warned.
    /// ELI18: The total says how much to download and what does not work without a signal.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void PlanSummary_LiveBilpinPlan_GivesTotalsAndWarnings()
    {
        // Arrange
        var records = Fixture("live-nondemo.plan.json");
        var net = records.Sum(r => r.Plan?.NetworkBytes ?? 0);

        // Act
        var sum = SetupModel.PlanSummary(records, true);
        var warnings = string.Join(" ", sum.Warnings);

        // Assert
        Assert.IsGreaterThan(0, net);
        Assert.AreEqual(($"≈ {SetupModel.FormatBytes(net)} to download", "Works offline: no", false), (sum.Download, sum.Offline, sum.OfflineOk));
        Assert.Contains("Needs a signal for ground height", warnings);
        Assert.Contains("roads, homes and place names", warnings);
        Assert.DoesNotContain("fire trails", warnings);
    }

    /// <summary>
    /// What:  a provider name is shown without its part in parentheses.
    /// Why:   long names would push the sizes off the row.
    /// ELI18: The short name of the source is shown.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("NSW Spatial Services (Department of Customer Service)", "NSW Spatial Services")]
    [DataRow("Open-Meteo", "Open-Meteo")]
    public void ShortProvider_Name_DropsTheParenthesis(string name, string expected)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var actual = SetupModel.ShortProvider(name);

        // Assert
        Assert.AreEqual(expected, actual);
    }

    /// <summary>
    /// What:  every built record of the recorded inventory has a build step, its bundled badge and its measured size.
    /// Why:   the last list of the Building screen would be wrong or incomplete.
    /// ELI18: After the build, each item shows where it came from and its size.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void BuiltRowOf_BundledInventory_HasStepBadgeAndSize()
    {
        // Arrange
        var records = Fixture("katoomba-bundled.json");
        var steps = Labels.BUILD_STEPS.Select(s => s.Step).ToHashSet();
        var wrong = new List<string>();

        // Act
        foreach (var r in records)
        {
            var b = SetupModel.BuiltRowOf(r);
            if (!steps.Contains(Labels.DatasetStep(r.Id, JsonNamingPolicy.CamelCase.ConvertName(r.Role.ToString())))) wrong.Add($"{r.Id}: step");
            if (r.Sizes.TransferredBytes <= 0) continue;
            if (r.Origin == DatasetOrigin.Bundled && b.Badge is not { Kind: "origin", Origin: "bundled", Label: "Bundled" }) wrong.Add($"{r.Id}: {b.Badge.Label}");
            if (!b.Size.EndsWith(SetupModel.FormatBytes(r.Sizes.TransferredBytes), StringComparison.Ordinal)) wrong.Add($"{r.Id}: {b.Size}");
        }

        // Assert
        Assert.IsEmpty(wrong, string.Join("; ", wrong));
    }

    /// <summary>
    /// What:  a record that came from the network is shown as live.
    /// Why:   downloaded data would look stored on the phone.
    /// ELI18: Data from the internet says "Live".
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void BuiltRowOf_LiveTerrain_IsLive()
    {
        // Arrange
        var terrain = Fixture("live-nondemo.json").First(r => r.Id == "terrain");

        // Act
        var row = SetupModel.BuiltRowOf(terrain);

        // Assert
        Assert.AreEqual("live", row.Badge.Origin);
    }

    /// <summary>
    /// What:  the centre and the scenario name come from the pasted place: its name, else "Your location".
    /// Why:   the scenario would be named after nothing, or after a link.
    /// ELI18: The place of the box gives the point and the name.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("Mount Tomah Botanic Garden", "Mount Tomah Botanic Garden")]
    [DataRow("", "Your location")]
    public void ResolveCentre_PastedPlace_GivesPointAndName(string name, string expected)
    {
        // Arrange
        var s = Manual("-33.54470, 150.40970", name);

        // Act
        var c = SetupModel.ResolveCentre(s);

        // Assert
        Assert.AreEqual((-33.5447, 150.4097, expected), (c.Centre!.Lat, c.Centre.Lon, c.Name));
        Assert.AreEqual(expected, SetupModel.BuildRequest(s, PerformanceMode.Auto, NOW).Name);
    }

    /// <summary>
    /// What:  every way of typing coordinates, and a link left in the box, gives a centre.
    /// Why:   a valid entry would be refused at Build.
    /// ELI18: All the usual ways to write a point work.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("-33.7, 150.3")]
    [DataRow("-33.7,150.3")]
    [DataRow("S 33.7 E 150.3")]
    [DataRow("33.7° S, 150.3° E")]
    [DataRow("33°42'0\"S 150°18'0\"E")]
    [DataRow("geo:-33.7,150.3")]
    [DataRow(Share)]
    public void ResolveCentre_WrittenPlace_GivesACentre(string text)
    {
        // Arrange
        var s = Manual(text);

        // Act
        var c = SetupModel.ResolveCentre(s);

        // Assert
        Assert.IsNotNull(c.Centre, c.Error);
    }

    /// <summary>
    /// What:  with no usable place the form says what to do, or why the pasted text was not taken.
    /// Why:   the Build button would be off with no reason.
    /// ELI18: The screen says what is missing.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("", "^Paste a Google Maps link or enter coordinates such as -33\\.715, 150\\.285\\.$")]
    [DataRow("hello", "coordinates")]
    [DataRow("95, 150", "Latitude must be between")]
    public void ValidateSetup_NoUsablePlace_SaysWhy(string text, string pattern)
    {
        // Arrange
        var s = Manual(text);

        // Act
        var errors = SetupModel.ValidateSetup(s, NOW);

        // Assert
        Assert.MatchesRegex(new Regex(pattern), errors[0]);
    }

    /// <summary>
    /// What:  typed coordinates pass the check.
    /// Why:   a good place would be refused.
    /// ELI18: Good numbers give no error.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void ValidateSetup_Coordinates_HasNoError()
    {
        // Arrange
        var s = Manual("-33.7, 150.3");

        // Act
        var errors = SetupModel.ValidateSetup(s, NOW);

        // Assert
        Assert.IsEmpty(errors);
    }

    /// <summary>
    /// What:  the remembered setup holds coordinates only, and no link, place id or name.
    /// Why:   what the person pasted would stay in the storage of the phone.
    /// ELI18: The program saves the point, not the link.
    /// </summary>
    [TestMethod]
    [TestCategory("Privacy")]
    public void Persistable_PastedLink_KeepsCoordinatesOnly()
    {
        // Arrange
        var s = Manual(Share, "Mount Tomah Botanic Garden");

        // Act
        var saved = SetupModel.Persistable(s);
        var json = saved.ToJsonString();

        // Assert
        Assert.AreEqual(("-33.54470, 150.40970", ""), (saved["manualText"]!.GetValue<string>(), saved["manualName"]!.GetValue<string>()));
        Assert.DoesNotMatchRegex(new Regex("google|goo\\.gl|0x6b1292f3|Botanic|https?:", RegexOptions.IgnoreCase), json);
    }

    /// <summary>
    /// What:  coordinates typed by hand are saved and restored as typed.
    /// Why:   the box would come back rewritten or empty.
    /// ELI18: Your own numbers come back as you wrote them.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void RestoreSetup_TypedCoordinates_ComeBackAsTyped()
    {
        // Arrange
        var saved = SetupModel.Persistable(SetupModel.DefaultSetup(NOW) with { ManualText = "-33.70, 149.86" });

        // Act
        var restored = SetupModel.RestoreSetup((JsonObject)JsonNode.Parse(saved.ToJsonString())!, NOW);

        // Assert
        Assert.AreEqual("-33.70, 149.86", restored.ManualText);
    }

    /// <summary>
    /// What:  an older save with a link is cleaned, junk and a short link are dropped, and the name never comes back.
    /// Why:   old saves would keep links, or a broken save would crash the screen.
    /// ELI18: Old saved data is made clean when it is read.
    /// </summary>
    [TestMethod]
    [TestCategory("Privacy")]
    [DataRow("{\"manualText\":\"Mount Tomah\\nhttps://www.google.com/maps/@-33.5447,150.4097,17z\",\"manualName\":\"x\"}", "-33.54470, 150.40970")]
    [DataRow("{\"manualText\":\"https://maps.app.goo.gl/AbCdEf123\"}", "")]
    [DataRow("{\"manualText\":\"hello\"}", "")]
    [DataRow("{\"manualText\":42}", "")]
    [DataRow(null, "")]
    public void RestoreSetup_OldOrBrokenSave_IsCleaned(string? json, string manualText)
    {
        // Arrange
        var saved = json is null ? null : (JsonObject)JsonNode.Parse(json)!;

        // Act
        var restored = SetupModel.RestoreSetup(saved, NOW);

        // Assert
        Assert.AreEqual((manualText, ""), (restored.ManualText, restored.ManualName));
    }

    /// <summary>
    /// What:  "the box" with nothing usable in it comes back as the demo site.
    /// Why:   the screen would open with nothing chosen.
    /// ELI18: An empty box goes back to a stored area.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("https://maps.app.goo.gl/AbCdEf123", WhereMode.Demo)]
    [DataRow("", WhereMode.Demo)]
    [DataRow("hello", WhereMode.Demo)]
    [DataRow("-33.70, 149.86", WhereMode.Manual)]
    public void RestoreSetup_ManualChoice_NeedsAUsablePlace(string text, WhereMode where)
    {
        // Arrange
        var saved = new JsonObject { ["where"] = "manual", ["manualText"] = text };

        // Act
        var restored = SetupModel.RestoreSetup(saved, NOW);

        // Assert
        Assert.AreEqual(where, restored.Where);
    }

    private static SetupState Historic(string site) =>
        SetupModel.WithWeather(SetupModel.WithSite(SetupModel.DefaultSetup(NOW), site), WeatherChoice.Replay);

    /// <summary>
    /// What:  with historic weather, choosing any area gives a day of that area or a refusal, never a day of another area; both orders of choosing.
    /// Why:   0.8.0 and 0.9.0 kept the first day of the list, so every area opened Katoomba.
    /// ELI18: You choose a place. The program opens that place, or it tells you that it cannot.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void WithSite_HistoricWeather_NeverKeepsTheDayOfAnotherArea()
    {
        // Arrange
        var wrong = new List<string>();
        var historic = SetupModel.DefaultSetup(NOW) with { Weather = WeatherChoice.Replay };

        // Act
        foreach (var site in Fs.Scenario.Data.DemoSites.All)
        foreach (var s in new[] { SetupModel.WithSite(historic, site.Id), Historic(site.Id) })
        {
            var hasDay = Content.REPLAYS.Any(r => r.SiteId == site.Id);
            var day = Content.REPLAYS.First(r => r.Id == s.ReplayId);
            var refused = SetupModel.ValidateSetup(s, NOW).Contains(SetupModel.NO_DAY_HERE);
            if (s.DemoSiteId != site.Id || refused == hasDay || (hasDay && day.SiteId != site.Id)) wrong.Add($"{site.Id}: {s.DemoSiteId}, {day.Id}, refused {refused}");
        }

        // Assert
        Assert.IsEmpty(wrong, string.Join("; ", wrong));
    }

    /// <summary>
    /// What:  historic weather with the person's own coordinates is refused.
    /// Why:   the run would open the area of the historic day, and the person would believe that it is their own place.
    /// ELI18: Old weather exists only for some places. Your own place is not one of them, so the program says no.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void ValidateSetup_HistoricWeatherAtOwnPlace_IsRefused()
    {
        // Arrange
        var s = SetupModel.WithWeather(Manual("-31.95, 141.45"), WeatherChoice.Replay);

        // Act
        var errors = SetupModel.ValidateSetup(s, NOW);

        // Assert
        Assert.Contains(SetupModel.NO_DAY_HERE, errors);
    }

    /// <summary>
    /// What:  choosing a historic day moves the place to the area of that fire, from own coordinates too.
    /// Why:   the day and the place would disagree, and the form could not be built.
    /// ELI18: You choose an old fire. The program goes to the place of that fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void WithReplay_FromOwnPlace_MovesToTheAreaOfTheFire()
    {
        // Arrange
        var day = Content.REPLAYS.First(r => r.SiteId == "thredbo");
        var own = SetupModel.WithWeather(Manual("-31.95, 141.45"), WeatherChoice.Replay);

        // Act
        var s = SetupModel.WithReplay(own, day);

        // Assert
        Assert.AreEqual("thredbo", SetupModel.ResolveCentre(s).DemoSiteId);
        Assert.IsEmpty(SetupModel.ValidateSetup(s, NOW));
    }

    /// <summary>
    /// What:  going back from own coordinates to a demo area gives a day of that area.
    /// Why:   the form would show an area with the day of another one, and refuse to build it.
    /// ELI18: You delete your own place. The program goes back to the stored place and takes a day of that place.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void DayOfPlace_BackFromOwnPlace_TakesADayOfTheArea()
    {
        // Arrange
        var own = SetupModel.WithWeather(SetupModel.WithSite(SetupModel.DefaultSetup(NOW), "kanangra") with { Where = WhereMode.Manual }, WeatherChoice.Replay);

        // Act
        var s = SetupModel.DayOfPlace(own with { Where = WhereMode.Demo });

        // Assert
        Assert.AreEqual("kanangra", Content.REPLAYS.First(r => r.Id == s.ReplayId).SiteId);
    }

    /// <summary>
    /// What:  a saved form that holds an area with the day of another area comes back with a day of its own area.
    /// Why:   a person who comes from 0.9.0 would still open Katoomba.
    /// ELI18: An old saved choice can be wrong. The program repairs it when it starts.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void RestoreSetup_SavedDayOfAnotherArea_FollowsTheAreaSaved()
    {
        // Arrange
        var saved = (JsonObject)JsonNode.Parse("""{"where":"demo","demoSiteId":"kanangra","weather":"replay","replayId":"katoomba-2013-10-16"}""")!;

        // Act
        var s = SetupModel.RestoreSetup(saved, NOW);

        // Assert
        Assert.AreEqual("kanangra", Content.REPLAYS.First(r => r.Id == s.ReplayId).SiteId);
    }
}
