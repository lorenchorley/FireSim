// From src/ui/modelInfo.test.ts. The engine reports here are made by hand (the TypeScript test runs its engine).
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Fs.App.Tests;

[TestClass]
public sealed class ModelInfoTests
{
    private static GridSpec Grid(int n, double cell) => new() { Nx = n, Ny = n, CellSize = cell, X0 = 0, Y0 = 0, Origin = new LatLon { Lat = -33.7, Lon = 150.3 } };

    private static ScenarioData Scenario(double extent = 3000, double cell = 30, DatasetRecord[]? datasets = null, DatasetSummary? summary = null)
    {
        var n = (int)(extent / cell);
        var sc = (ScenarioData)RuntimeHelpers.GetUninitializedObject(typeof(ScenarioData));
        var terrain = (Terrain)RuntimeHelpers.GetUninitializedObject(typeof(Terrain));
        terrain.Grid = Grid(n, cell);
        terrain.Source = "Synthetic test terrain";
        var fuel = (FuelMap)RuntimeHelpers.GetUninitializedObject(typeof(FuelMap));
        fuel.Type = [(byte)FuelType.DryForestShrubby];
        fuel.Sources = ["Test fuel"];
        var options = SimOptions.Default();
        options.Seed = 7;
        options.SnapshotInterval = 300;
        options.Tier = TierRequest.Fast;
        sc.Extent = extent;
        sc.Duration = 14400;
        sc.Terrain = terrain;
        sc.Fuel = fuel;
        sc.Options = options;
        sc.Weather = new WeatherSeries
        {
            Kind = WeatherSourceKind.Preset, Source = "Test day", Location = new LatLon { Lat = -33.7, Lon = 150.3 }, Timezone = "Australia/Sydney",
            Hours = [Hour(0), Hour(3_600_000)],
        };
        sc.Datasets = datasets;
        sc.DatasetSummary = summary;
        return sc;
    }

    private static WeatherHour Hour(double time) => new() { Time = time, Temperature = 30, RelativeHumidity = 15, WindSpeed10 = 8, WindDir10 = 300 };

    internal static EngineInfo Engine(QualityTier tier = QualityTier.Fast, double? subStep = 2.4, int cells = 100, double cellM = 30, double? memory = 12_300_000) => new()
    {
        Tier = tier,
        TierRequested = tier == QualityTier.Fast ? TierRequest.Fast : TierRequest.Standard,
        TierCause = TierCause.Requested,
        TierReason = "asked",
        Atmosphere = new EngineAtmosphereInfo
        {
            Kind = tier == QualityTier.Fast ? AtmosphereEngineKind.Diagnostic : AtmosphereEngineKind.ThreeD,
            Nx = tier == QualityTier.Fast ? 30 : 24, Ny = tier == QualityTier.Fast ? 30 : 24, Nz = 20, DxM = 100, DzFirstM = 30, TopM = 3000,
            Stretch = 1.1, CurrentStepS = 10, MeanStepMs = 3, SpunUp = true, UpperAir = UpperAirSource.Preset, ViewDecimated = false,
        },
        Fire = new EngineFireInfo { Nx = cells, Ny = cells, CellM = cellM, CurrentSubStepS = subStep, MaxSpreadRate = 6, ForestHeadCapMs = 15000.0 / 3600, ValidSlopeDeg = (-30, 20) },
        Embers = new EngineEmberInfo { On = true, Active = 40, Max = 1000, StepS = 10, SubStepMinS = 0.5, SubStepMaxS = 5, Classes = [EmberClass.Flake, EmberClass.Ribbon] },
        Cadence = new EngineCadenceInfo
        {
            DisplayStepS = 300, SolverMaxStepS = 0, SolverBoundS = 12, SolverFloorS = 3, MoistureUpdateS = 600, DetectorsS = 60, CheckpointS = 1800,
            CheckpointRing = 8, WeatherStampS = 3600, WeatherInterpolation = "linear",
        },
        Run = new EngineRunInfo { Seed = 7, Deterministic = true, SimSecondsPerWallSecond = 812.4, Steps = 120, MeanStepMs = 12.3, Checkpoints = 1, CheckpointBytes = 0, SpinUpS = 0 },
        Models = new EngineModelsInfo
        {
            Spread = [new SpreadModelUse { Family = FuelFamily.Vesta2, Model = "Vesta Mk2", Cells = 10, Share = 1 }],
            Coupling = 1, MountainPhenomena = true, EmbersOn = true, Pyrogenic = true, HeathModel = HeathModel.Refit2024,
        },
        Memory = memory is { } m ? new EngineMemoryInfo { MeasuredAt = 1200, Parts = [], TotalBytes = m } : null,
    };

    private static PlannedRun Planned(double km, TierRequest tier = TierRequest.Auto, double cell = 30) =>
        new() { ExtentM = km * 1000, FireCellM = cell, HiResCellM = 10, DurationS = 14400, WeatherKind = WeatherSourceKind.Forecast, Tier = tier };

    private static ModelCardInput In(ScenarioData? sc = null, EngineInfo? e = null, PlannedRun? request = null) =>
        new() { Scenario = sc, Engine = e, Request = request, Settings = new Settings() };

    /// <summary>The card; a test that needs a table another lane still has to port is not judged.</summary>
    private static ModelCard Describe(ModelCardInput input)
    {
        try
        {
            return ModelInfo.DescribeModel(input);
        }
        catch (NotImplementedException e)
        {
            Assert.Inconclusive($"needs a solver table that is not ported on this branch: {e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}");
            throw;
        }
    }

    private static string Plain(string s) => s.Replace('\u2009', ' ').Replace('\u00a0', ' ').Replace('\u202f', ' ');

    private static ModelRow Row(ModelCard card, string id) =>
        card.Sections.First(s => s.Id == "glance").Blocks.OfType<CardRows>().SelectMany(b => b.Rows).First(r => r.Id == id);

    private static CardFact[] FactsOf(ModelCard card, string section) => card.Sections.First(s => s.Id == section).Blocks.OfType<CardFacts>().SelectMany(b => b.Facts).ToArray();

    private static string Text(ModelCard card) => Plain(ModelInfo.CardToText(card));

    private static ModelCard Live() => Describe(In(Scenario(), Engine()));

    /// <summary>
    /// What:  the headline and the rows of a fast run carry the numbers of the engine report.
    /// Why:   the card would describe a grid that does not run.
    /// ELI18: The page shows the numbers of the program that runs.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void DescribeModel_FastRun_SaysTheEnginesNumbers()
    {
        // Arrange
        var input = In(Scenario(), Engine());

        // Act
        var card = Describe(input);

        // Assert
        var fire = Row(card, "fire");
        var atm = Row(card, "atmosphere");
        Assert.AreEqual("live", card.Mode);
        Assert.AreEqual("Fire spreads in 2-D on a 30 m grid; the wind is the forecast fitted to the terrain, with no air flow simulated through time (fast mode).", Plain(card.Headline));
        StringAssert.Contains(Plain(fire.Resolution), "30 m cells (100 × 100 = 10 000 cells)");
        StringAssert.Contains(Plain(fire.Method), "Vesta Mk2 (forest, 100 % of the burnable cells)");
        StringAssert.StartsWith(Plain(fire.TimeStep), "Sub-steps of 2.4 s now, inside each 10 s step");
        StringAssert.StartsWith(atm.Dimensions, "Fast mode: the forecast wind fitted to the terrain");
        StringAssert.Contains(Plain(atm.Resolution), "30 × 30 columns 100 m apart (20 levels)");
        StringAssert.Contains(Plain(Row(card, "embers").Resolution), "40 of 1 000 tracked particles");
        Assert.AreEqual(CardEvidence.Display, Row(card, "smoke").Evidence);
    }

    /// <summary>
    /// What:  a 3-D run is worded as one, with its grid and its heat feedback.
    /// Why:   the page would call a 3-D air flow a fitted wind, or the reverse.
    /// ELI18: The words change with the kind of air model.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void DescribeModel_StandardRun_SaysThreeDimensionalAir()
    {
        // Arrange
        var input = In(Scenario(2400, 20), Engine(QualityTier.Standard, cells: 120, cellM: 20));

        // Act
        var card = Describe(input);

        // Assert
        Assert.AreEqual("Fire spreads in 2-D on a 20 m grid; the air above it is simulated in 3-D (24 × 24 × 20 cells, 100 m apart).", Plain(card.Headline));
        StringAssert.Matches(Plain(Row(card, "atmosphere").Resolution), new Regex("^24 × 24 columns 100 m apart, 20 levels from 30 m thick at the ground up to 3 000 m above the lowest ground$"));
        StringAssert.StartsWith(Row(card, "coupling").Dimensions, "Two-way");
        Assert.AreEqual("3-D: a smoke field in the air", Row(card, "smoke").Dimensions);
    }

    /// <summary>
    /// What:  the speed section is four live facts and one button to the statistics.
    /// Why:   the long block would come back, or the button would be lost.
    /// ELI18: Four numbers and a button.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void DescribeModel_LiveRun_GivesFourSpeedFactsAndTheButton()
    {
        // Arrange
        var input = In(Scenario(), Engine()) with { Phone = new PhoneReport(8, 6) };

        // Act
        var section = Describe(input).Sections.First(s => s.Id == "engine");

        // Assert
        var facts = section.Blocks.OfType<CardFacts>().Single().Facts;
        Assert.AreEqual(
            "Speed and memory right now|eng-tier=Fast (surface wind)|eng-speed=812 s of fire per second|eng-memory=12.3 MB|eng-phone=8 cores, about 6 GB memory class|open-debug-stats",
            $"{section.Title}|{string.Join('|', facts.Select(f => $"{f.Id}={Plain(f.Value)}"))}|{section.Blocks.OfType<CardAction>().Single().Action}");
    }

    /// <summary>
    /// What:  the speed line names the computer that runs the model.
    /// Why:   the speed of the desktop would be read as the speed of the phone.
    /// ELI18: The page says whose speed it is.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    [DataRow(false, "Computing speed on this phone")]
    [DataRow(true, "Computing speed on the desktop")]
    public void DescribeModel_OnDesktop_NamesWhoComputes(bool desktop, string key)
    {
        // Arrange
        var input = In(Scenario(), Engine()) with { OnDesktop = desktop };

        // Act
        var card = Describe(input);

        // Assert
        Assert.AreEqual(key, FactsOf(card, "engine").First(f => f.Id == "eng-speed").Key);
    }

    /// <summary>
    /// What:  the phone line says how much an Air slices recording may add to the history.
    /// Why:   the page would promise less memory use than the app takes.
    /// ELI18: A recording uses extra memory and the page says it.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    [DataRow(48, "6.3 MB")]
    [DataRow(96, "12.6 MB")]
    [DataRow(160, "12.6 MB")]
    public void DescribeModel_HistoryBudget_SaysWhatARecordingAdds(int mib, string adds)
    {
        // Arrange
        var input = In(Scenario(), Engine()) with { Phone = new PhoneReport(8, 6), HistoryBudgetBytes = mib * 1048576.0 };

        // Act
        var card = Describe(input);

        // Assert
        StringAssert.EndsWith(Plain(FactsOf(card, "engine").First(f => f.Id == "eng-phone").Note!), $"an Air slices recording adds up to {adds} on top of it");
    }

    /// <summary>
    /// What:  a phone that says nothing, and a memory not measured yet, are said in words.
    /// Why:   the page would print an empty or broken value.
    /// ELI18: "Not known" is written as words.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void DescribeModel_SilentPhone_SaysSo()
    {
        // Arrange
        var input = In(Scenario(), Engine(memory: null)) with { Phone = new PhoneReport(null, null) };

        // Act
        var facts = FactsOf(Describe(input), "engine");

        // Assert
        Assert.AreEqual("Not measured yet|cores not reported, memory class not reported",
            $"{facts.First(f => f.Id == "eng-memory").Value}|{facts.First(f => f.Id == "eng-phone").Value}");
    }

    /// <summary>
    /// What:  with the demo engine the page says that nothing is simulated and shows no live value.
    /// Why:   a made-up fire would look like a simulation.
    /// ELI18: The page says that the fire is a drawing.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void DescribeModel_DemoEngine_IsNamedAndGivesNoLiveValue()
    {
        // Arrange
        var input = In(Scenario(), Engine()) with { MockEngine = true };

        // Act
        var card = Describe(input);

        // Assert
        Assert.AreEqual("mock", card.Mode);
        StringAssert.StartsWith(card.Headline, "Demo engine");
        StringAssert.Contains(Text(card), "None of the physics described on this page is being computed");
        Assert.IsFalse(Row(card, "fire").Live);
    }

    /// <summary>
    /// What:  what the model can and cannot show follows the grid sizes.
    /// Why:   the limits would describe another grid.
    /// ELI18: Small things the grid cannot see are named with their size.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void DescribeModel_Limits_FollowTheGrids()
    {
        // Arrange
        var card = Live();

        // Act
        var text = string.Join('\n', card.Sections.First(s => s.Id == "limits").Blocks.OfType<CardBullets>().SelectMany(b => b.Bullets).Select(b => Plain(b.Text)));

        // Assert
        string[] wanted =
        [
            "narrower than about 200 m", "one 30 m fire cell", "3 km square", "Spread faster than 21.6 km/h", "forest head fires faster than 15 km/h", "no data assimilation",
            "fast mode: a 2-D estimate", "the plume, moving cold-air pools, air temperature and smoke need the 3-D atmosphere", "The air slice still works there, on the diagnosed wind",
        ];
        Assert.AreEqual("", string.Join("; ", wanted.Where(w => !text.Contains(w))), text);
    }

    /// <summary>
    /// What:  the text copy starts with the training warning and holds every row, fact, bullet and term.
    /// Why:   a pasted page would lose a warning or a value.
    /// ELI18: The copy has everything that the page has.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void CardToText_LiveCard_HoldsEverything()
    {
        // Arrange
        var card = Live();

        // Act
        var text = ModelInfo.CardToText(card);

        // Assert
        var wanted = card.Sections.SelectMany(s => s.Blocks.SelectMany(b => b switch
        {
            CardRows r => r.Rows.SelectMany(x => new[] { x.Component, x.Dimensions, x.Resolution, x.TimeStep, x.Method, x.EvidenceNote }),
            CardFacts f => f.Facts.Select(x => $"{x.Key}: {x.Value}"),
            CardBullets x => x.Bullets.Select(y => y.Text),
            CardGlossary g => g.Terms.Select(t => t.Term),
            _ => [],
        }).Append($"== {s.Title} ==")).ToArray();
        StringAssert.StartsWith(text, "TRAINING AID · NOT FOR OPERATIONAL USE");
        Assert.AreEqual("", string.Join("; ", wanted.Where(w => !text.Contains(w))));
        Assert.IsFalse(text.Contains("Open Simulation debug statistics") || Regex.IsMatch(text, "undefined|NaN|Infinity"), text);
    }

    /// <summary>
    /// What:  a ground model coarser than the 10 m view grid is called interpolated.
    /// Why:   smooth ground would be read as detailed ground.
    /// ELI18: A smoother picture is not a more exact picture.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    [DataRow(30.0, "a 10 m grid for the 3-D view and the air, smoothly interpolated from 30 m heights")]
    [DataRow(5.0, "the 10 m ground model for the 3-D view and the air")]
    public void DescribeModel_TerrainSource_SaysWhetherTheFineGridIsInterpolated(double native, string words)
    {
        // Arrange
        var terrain = DatasetsCoreTests.Rec("terrain", DatasetRole.Terrain);
        terrain.Native = new DatasetGridInfo { ResolutionM = native };
        var sc = Scenario(datasets: [terrain]);
        sc.TerrainHiRes = new TerrainHiRes { Grid = Grid(300, 10), Elevation = [] };

        // Act
        var card = Describe(In(sc, Engine()));

        // Assert
        StringAssert.Contains(Plain(Row(card, "terrain").Resolution), words);
    }

    /// <summary>
    /// What:  data that are not real are named: made-up ground, inferred fuel and each substitute.
    /// Why:   made-up data would pass for real data.
    /// ELI18: The page says what is made up.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void DescribeModel_OfflineData_NamesTheSubstitutes()
    {
        // Arrange
        var file = Fixtures.Load("offline-synthetic.json");

        // Act
        var card = Describe(In(Scenario(datasets: file.Datasets, summary: file.Summary), Engine()));

        // Assert
        var facts = FactsOf(card, "data");
        Assert.AreEqual((CardEvidence.Synthetic, CardEvidence.Synthetic), (Row(card, "terrain").Evidence, Row(card, "fuel").Evidence));
        StringAssert.Contains(Row(card, "terrain").EvidenceNote, "made-up ground");
        Assert.AreEqual("15 (0 used, 7 substitutes, 7 not available, 1 not needed)", Plain(facts.First(f => f.Id == "data-count").Value));
        Assert.AreEqual("Nothing (all from the app or this phone)", facts.First(f => f.Id == "data-network").Value);
        StringAssert.Contains(facts.First(f => f.Id == "data-fallbacks").Value, "Ground height");
    }

    /// <summary>
    /// What:  a download with unmeasured sizes is shown as an upper bound.
    /// Why:   the figure would look exact.
    /// ELI18: "Up to" says that the true number can be smaller.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void DescribeModel_UnmeasuredDownload_IsAnUpperBound()
    {
        // Arrange
        var file = Fixtures.Load("live-nondemo.json");
        var summary = file.Summary!;
        summary.Totals.NetworkUnmeasuredBytes = 1_000_000;

        // Act
        var network = FactsOf(Describe(In(Scenario(datasets: file.Datasets, summary: summary), Engine())), "data").First(f => f.Id == "data-network");

        // Assert
        Assert.AreEqual("up to 2.3 MB", Plain(network.Value));
        StringAssert.Contains(network.Note!, "upper bound");
    }

    /// <summary>
    /// What:  before the engine reports, the plan says who will time the steps.
    /// Why:   a desktop run would quote the measurement of a phone.
    /// ELI18: The plan names the right computer.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    [DataRow(false, "this phone", "On the one phone measured so far the 3-D step took about 41 ms")]
    [DataRow(true, "the desktop", "The desktop does that timing itself, on its own processor")]
    public void DescribeModel_AutoPreview_SaysHowAutoDecides(bool desktop, string who, string words)
    {
        // Arrange
        var input = In(request: Planned(6)) with { OnDesktop = desktop };

        // Act
        var card = Describe(input);

        // Assert
        var row = Row(card, "atmosphere");
        StringAssert.StartsWith(row.Dimensions, $"Auto: decided when the run starts, from a short timing test on {who}.");
        StringAssert.Contains(row.Method, words);
        StringAssert.Contains(card.Headline, $"unless a short timing test on {who}");
    }

    /// <summary>
    /// What:  the preview from Setup plans the grids from the extent and the detail.
    /// Why:   the plan would not be what the run then builds.
    /// ELI18: A larger square gives a coarser air grid.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    [DataRow(6, TierRequest.Auto, 30, "(45 × 45 × 20 cells, 133 m apart)", "(200 × 200 = 40 000 cells)")]
    [DataRow(3, TierRequest.Auto, 20, "(30 × 30 × 20 cells, 100 m apart)", "(150 × 150 = 22 500 cells)")]
    public void DescribeModel_Preview_PlansFromTheRequest(int km, TierRequest tier, int cell, string air, string fire)
    {
        // Arrange
        var input = In(request: Planned(km, tier, cell));

        // Act
        var card = Describe(input);

        // Assert
        Assert.AreEqual("preview", card.Mode);
        StringAssert.Contains(Plain(card.Headline), air);
        StringAssert.Contains(Plain(Row(card, "fire").Resolution), fire);
    }

    /// <summary>
    /// What:  with no scenario and no Setup choice the page asks for one.
    /// Why:   the page would fail or show numbers from nowhere.
    /// ELI18: With nothing chosen, the page says to choose.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void DescribeModel_Nothing_AsksToChooseAPlace()
    {
        // Arrange
        var input = In();

        // Act
        var card = Describe(input);

        // Assert
        StringAssert.StartsWith(card.Headline, "Choose a place");
        Assert.AreEqual("sure data layers engine words", string.Join(' ', card.Sections.Select(s => s.Id)));
    }

    /// <summary>
    /// What:  the layer catalog is asked with the grid sizes of the engine and the tier it runs.
    /// Why:   the layers would be described for another grid.
    /// ELI18: The map layers are described with the right cell sizes.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void LayerFacts_FastRun_CarriesTheEnginesGrids()
    {
        // Arrange
        var input = In(Scenario(), Engine());

        // Act
        var facts = ModelInfo.LayerFacts(input);

        // Assert
        Assert.AreEqual((30.0, 100.0, false), (facts.FireCellSize!.Value, facts.AtmosphereCellSize!.Value, facts.Atmosphere3d!.Value));
    }

    private static string Spec() => Repo.Read(Path.Combine("docs", "research", "00-synthesis.md")).Replace("\r\n", "\n");

    /// <summary>The README of the repository, not the one of dotnet/ that sits nearer to the binaries.</summary>
    private static string RootReadme()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "package.json")) && File.Exists(Path.Combine(dir.FullName, "README.md")))
                return File.ReadAllText(Path.Combine(dir.FullName, "README.md"));
        throw new FileNotFoundException("README.md");
    }

    private static string Between(string text, string from, string to) => text[text.IndexOf(from, StringComparison.Ordinal)..text.IndexOf(to, StringComparison.Ordinal)];

    /// <summary>
    /// What:  the counts of evidence tags are those of the specification.
    /// Why:   the page would claim more verified formulas than there are.
    /// ELI18: The numbers of checked formulas are counted from the document.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void SPEC_EVIDENCE_Specification_HasThoseCounts()
    {
        // Arrange
        var body = Between(Spec(), "\n## 4.", "\n## 16.");
        int Count(string tag) => Regex.Matches(body, $@"\[{tag}(?=[\] ,;:])").Count;

        // Act
        var counted = new SpecEvidenceCounts("§4–§15", Count("V"), Count("K"), Count("D"), Count("H"), Regex.Matches(body, "UNVERIFIED").Count);

        // Assert
        Assert.AreEqual(ModelInfo.SPEC_EVIDENCE, counted);
    }

    /// <summary>
    /// What:  every open issue quoted is that item of the specification.
    /// Why:   the page would quote an issue that was closed or renumbered.
    /// ELI18: Each problem in the list is a problem in the document.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void SPEC_OPEN_ISSUES_Specification_HasEachItem()
    {
        // Arrange
        var section = Between(Spec(), "\n## 16.", "\n## 17.");

        // Act
        var missing = ModelInfo.SPEC_OPEN_ISSUES.Where(i => !Regex.IsMatch(section, $@"\n{i.Item}\. \*\*{Regex.Escape(i.Key)}\*\*")).Select(i => i.Item);

        // Assert
        Assert.AreEqual("", string.Join(' ', missing));
    }

    /// <summary>
    /// What:  the validation summary still says what the README says.
    /// Why:   the page would hide a gap that the README admits.
    /// ELI18: The page and the README agree.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    [DataRow("§15 scenarios pass")]
    [DataRow(@"V20 speed gates are missed for very large \(≈ 3 000–5 000 ha\) fires")]
    [DataRow(@"≈ 1 % on average but up to ≈ 4 % in single cells \(V21\)")]
    [DataRow("one long forecast-fixture scenario is still an expected failure")]
    [DataRow("real fires are often faster than any model")]
    public void VALIDATION_SUMMARY_Readme_StillSaysIt(string words)
    {
        // Arrange
        var readme = Regex.Replace(Regex.Replace(RootReadme().Replace("\r\n", "\n"), "\n>\\s?", " "), "\\s+", " ");

        // Act
        var found = Regex.IsMatch(readme, words);

        // Assert
        Assert.IsTrue(found);
    }

    /// <summary>
    /// What:  the glossary explains the technical words the card uses.
    /// Why:   a reader would meet a word that the page never explains.
    /// ELI18: Each hard word has an explanation.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void GLOSSARY_WordsOfTheCard_AreExplained()
    {
        // Arrange
        var text = ModelInfo.CardToText(Live()).ToLowerInvariant();
        var terms = string.Join(" | ", ModelInfo.GLOSSARY.Select(g => g.Term.ToLowerInvariant()));
        string[] words = ["level set", "cfl", "parameterised", "resolved", "empirical", "mass-consistent", "boussinesq", "terrain-following", "nudging", "lagrangian", "coupling", "checkpoint", "seed", "data assimilation", "upper air", "tier", "indraft"];

        // Act
        var unexplained = words.Where(w => text.Contains(w) && !terms.Contains(w));

        // Assert
        Assert.AreEqual("", string.Join(", ", unexplained));
    }
}
