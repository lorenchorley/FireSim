// The words that differ from the TypeScript: the table of fireline intensity (D45) and the cliffs (docs/validity/dotnet-wording.md).
using System.Text.RegularExpressions;
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

[TestClass]
public sealed class SafetyWordsTests
{
    private static readonly IntensityTable Table = IntensityTable.NswRfs2014;

    /// <summary>What the frozen renderer sends for "intensity" (src/render/legends.ts).</summary>
    private static ExternalLegend FromTheMap() => new("Fireline intensity", "kW/m", "classes",
        [
            new(0, "#111111", "< 500 · hand tools"), new(500, "#222222", "500–2 000 · tankers, machinery"), new(2000, "#333333", "2 000–4 000 · limit of direct attack"),
            new(4000, "#444444", "4 000–10 000 · indirect attack only"), new(10000, "#555555", "10 000–30 000 · crown fire likely"), new(30000, "#666666", "> 30 000 · uncontrollable"),
        ],
        null, new ExternalNoData("#00000000", "Not burnt"), "Suppression guide classes (approximate).");

    /// <summary>
    /// What:  the limits and the words of attack are those of the NSW RFS row that the research notes quote.
    /// Why:   a limit typed wrongly would send a reader to a fire that is too intense for direct attack.
    /// ELI18: The table in the program must agree with the table of the fire service.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("50–500 kW/m", "Offensive operations usually possible", 0, "Attack usually possible")]
    [DataRow("500–2,000 kW/m", "too intense for direct attack", 1, "Too intense for direct attack")]
    [DataRow("2,000+ kW/m", "Indirect attack recommended", 2, "Indirect attack recommended")]
    [DataRow("2,000+ kW/m", "Indirect attack recommended", 3, "Indirect attack recommended")]
    public void NswRfs2014_ClassOfAttack_AgreesWithTheQuotedRow(string range, string tactic, int index, string meaning)
    {
        // Arrange
        var row = Repo.Read("docs/research/10-firefighter-education.md").Split('\n').Single(l => l.TrimStart().StartsWith('|') && l.Contains($"| {range} |") && l.Contains(tactic));
        var lowest = double.Parse(Regex.Match(range, @"^[\d,]+").Value.Replace(",", ""), System.Globalization.CultureInfo.InvariantCulture);

        // Act
        var c = Table.Classes[index];

        // Assert
        Assert.IsTrue(c.Meaning == meaning && (index == 0 || c.From >= lowest), $"{row}: {c}");
    }

    /// <summary>
    /// What:  the meaning of an intensity at each limit and just below it.
    /// Why:   the statistics would give the advice of the class next to the right one.
    /// ELI18: The words must change exactly at the limit.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(0.0, "attack usually possible")]
    [DataRow(499.9, "attack usually possible")]
    [DataRow(500.0, "too intense for direct attack")]
    [DataRow(1999.9, "too intense for direct attack")]
    [DataRow(2000.0, "indirect attack recommended")]
    [DataRow(9999.0, "indirect attack recommended")]
    [DataRow(10000.0, "crown fire likely")]
    [DataRow(30000.0, "uncontrollable")]
    [DataRow(double.NaN, "attack usually possible")]
    public void MeaningOf_AroundEachLimit_GivesTheWordsOfItsClass(double kwm, string words)
    {
        // Arrange
        var table = Table;

        // Act
        var said = table.MeaningOf(kwm);

        // Assert
        Assert.AreEqual(words, said);
    }

    /// <summary>
    /// What:  the glossary names the limits of the table.
    /// Why:   the help would give other limits than the key of the map.
    /// ELI18: The help and the key must give the same numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Glossary_Intensity_NamesTheLimitsOfTheTable()
    {
        // Arrange
        var body = HelpContent.GLOSSARY.Single(g => g.Term == "Intensity").Body;

        // Act
        var limits = Regex.Matches(body, @"([\d,]+) kW/m").Select(m => m.Groups[1].Value);

        // Assert
        Assert.AreEqual("500 2,000 10,000", string.Join(' ', limits));
    }

    /// <summary>
    /// What:  the key of the map keeps the colours and the limits of the renderer and has the words of the table.
    /// Why:   the map would still say that hand tools or tankers can work.
    /// ELI18: The map sends an old key. The screen must show the new words.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void OverlayLegend_IntensityFromTheMap_HasTheWordsOfTheTable()
    {
        // Arrange
        var sent = FromTheMap();

        // Act
        var key = (ClassesLegend)Legends.OverlayLegend("intensity", sent)!;

        // Assert
        Assert.AreEqual(
            "#111111 < 500 Attack usually possible|#222222 500 – 2,000 Too intense for direct attack|#333333 2,000 – 4,000 Indirect attack recommended|" +
            "#444444 4,000 – 10,000 Indirect attack recommended|#555555 10,000 – 30,000 Crown fire likely|#666666 > 30,000 Uncontrollable|#00000000 Not burnt ",
            string.Join('|', key.Classes.Select(c => $"{c.Colour} {c.Label} {Legends.StopWords(c)}")));
    }

    /// <summary>
    /// What:  the line under the key of the map names the table and its year.
    /// Why:   a reader could not tell where the limits of attack come from.
    /// ELI18: The key must say who made the rule.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void OverlayLegend_IntensityFromTheMap_NamesTheSource()
    {
        // Arrange
        var sent = FromTheMap();

        // Act
        var about = Legends.OverlayLegend("intensity", sent)!.About;

        // Assert
        StringAssert.Contains(about, "NSW RFS table for forest (2014)");
    }

    /// <summary>
    /// What:  the renderer cuts the classes at the limits of the table.
    /// Why:   a colour would mean another intensity on the map than in the key.
    /// ELI18: The map and the table must change colour at the same numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void NswRfs2014_Limits_AreThoseOfTheRenderer()
    {
        // Arrange
        var source = Repo.Read("src/render/legends.ts");
        var part = source[source.IndexOf("case 'intensity':", StringComparison.Ordinal)..];

        // Act
        var limits = Regex.Matches(part[..part.IndexOf("noData", StringComparison.Ordinal)], @"value: (\d+)").Select(m => m.Groups[1].Value);

        // Assert
        Assert.AreEqual(string.Join(' ', Table.Classes.Select(c => $"{c.From}")), string.Join(' ', limits));
    }

    /// <summary>
    /// What:  the row "Fire intensity" of the map's list of layers gets the new words, and no other row changes.
    /// Why:   the (i) button would still say that hand tools or tankers can work.
    /// ELI18: The list of layers must have the new words too.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Apply_LayerRows_ReplacesTheWordsOfIntensityOnly()
    {
        // Arrange
        LayerRow Row(string id) => new() { Id = id, Group = "Fire", Title = id, What = "old what", Why = "old why" };
        var data = new LayerCatalogData(["Fire"], new Dictionary<string, string>(), [Row("ros"), Row("intensity")]);

        // Act
        var rows = SafetyWords.Apply(data).Rows;

        // Assert
        Assert.AreEqual($"old what old why|{SafetyWords.IntensityLayerWhat} {SafetyWords.IntensityLayerWhy}", string.Join('|', rows.Select(r => $"{r.What} {r.Why}")));
    }

    /// <summary>
    /// What:  the same for the list of layers of the model card.
    /// Why:   "How this simulation works" would keep the old words.
    /// ELI18: The page about the model must have the new words too.
    /// </summary>
    [TestMethod]
    [TestCategory("ModelCard")]
    public void Apply_ModelCardLayers_ReplacesTheWordsOfIntensityOnly()
    {
        // Arrange
        ModelLayerLine Line(string id) => new(id, id, "heat", "2-D", "30 m", "old what");
        var data = new ModelLayerCatalog([], [new ModelLayerGroup("Fire", "", [Line("ros"), Line("intensity")])]);

        // Act
        var lines = SafetyWords.Apply(data).Groups[0].Layers;

        // Assert
        Assert.AreEqual($"old what|{SafetyWords.IntensityLayerWhat}", string.Join('|', lines.Select(l => l.What)));
    }

    /// <summary>
    /// What:  the frozen list of layers still calls the row "intensity".
    /// Why:   under another name the row would keep its old words, and the two tests above would not see it.
    /// ELI18: We look for the row by its name. The name must exist.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Apply_TheRowOfTheRenderer_IsStillCalledIntensity()
    {
        // Arrange
        var source = Repo.Read("src/render/layerCatalog.ts");

        // Act
        var found = Regex.Count(source, @"\bid: 'intensity',");

        // Assert
        Assert.AreEqual(1, found);
    }

    /// <summary>
    /// What:  no source file of the application has the old words for a class of intensity.
    /// Why:   a second copy of the list could come back and disagree with the table.
    /// ELI18: The old words must be gone from the whole program.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Sources_OldWordsOfTheClasses_AreGone()
    {
        // Arrange
        var old = new Regex("hand tools|tankers and machinery|limit of direct attack|indirect attack only", RegexOptions.IgnoreCase);
        var app = Repo.Folder("Fs.App");
        string[] folders = [app, Path.Combine(app, "..", "Fs.Explain"), Path.Combine(app, "..", "Fs.Host"), Path.Combine(app, "..", "Fs.Web")];

        // Act
        var found = folders.SelectMany(f => Directory.EnumerateFiles(f, "*", SearchOption.AllDirectories))
            .Where(f => Path.GetExtension(f) is ".cs" or ".razor" && !Regex.IsMatch(f, @"[\\/](obj|bin)[\\/]") && old.IsMatch(File.ReadAllText(f)))
            .Select(Path.GetFileName);

        // Assert
        Assert.AreEqual("", string.Join(' ', found));
    }

    /// <summary>
    /// What:  the key of the landforms says that a cliff stops the simulated fire and not always a real one.
    /// Why:   ground above a cliff would look safe because the model leaves it unburnt.
    /// ELI18: A real fire can pass a cliff. The key must say that.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void OverlayLegend_LandformFromTheMap_SaysWhatACliffDoes()
    {
        // Arrange
        var sent = new ExternalLegend("Landform", "", "categorical", [new(10, "#3b3b3b", "Cliff")], Note: "cliffs and flat ground slow a fire down.");

        // Act
        var about = Legends.OverlayLegend("landform", sent)!.About;

        // Assert
        StringAssert.Contains(about, "a cliff stops fire on the ground, but a real fire can get past one");
    }

    /// <summary>
    /// What:  the help on cliffs says the rule of the engine: a cliff is a wall for fire on the ground.
    /// Why:   the rule could change in the engine and the help would teach the old one.
    /// ELI18: The help and the engine must have the same rule.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Glossary_Cliffs_SaysTheRuleOfTheEngine()
    {
        // Arrange
        var body = HelpContent.GLOSSARY.Single(g => g.Term == "Cliffs and rock").Body;

        // Act
        var wall = new Fs.Solver.Fire.Spread.SpreadParams().CliffNonFlammable;

        // Assert
        Assert.IsTrue(wall && body.EndsWith(SafetyWords.CliffHelp) && body.Contains("is not a sign of safety"), body);
    }
}
