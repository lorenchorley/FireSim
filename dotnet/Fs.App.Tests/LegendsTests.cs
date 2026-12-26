// The legends against the TypeScript ones: golden/legends.json is written from src/ui/legends.ts (golden/legends.gen.mjs).
using System.Text.Json.Nodes;

namespace Fs.App.Tests;

[TestClass]
public sealed class LegendsTests
{
    private static readonly JsonObject Golden = JsonNode.Parse(Repo.Read("Fs.App.Tests/golden/legends.json"))!.AsObject();

    /// <summary>The words of the TypeScript where those of the application differ (SafetyWords): for the comparison only.</summary>
    private static readonly SafetyWords TypeScript = new(
        new IntensityTable("Energy released per metre of fire edge — what it means for suppression.", null,
        [
            new(0, "#bfe3a1", "Hand tools can hold it"),
            new(500, "#f7e36b", "Tankers and machinery"),
            new(2000, "#f6a13a", "Limit of direct attack"),
            new(4000, "#e4572e", "Indirect attack only"),
            new(10000, "#a51d2d", "Crown fire likely"),
            new(30000, "#4d0b2e", "Uncontrollable"),
        ]),
        "Gullies act like chimneys that fire races up, ridge tops and spurs are exposed to the wind, and cliffs and flat ground slow a fire down.");

    private static JsonObject Stop(LegendStop s)
    {
        var o = new JsonObject { ["colour"] = s.Colour, ["label"] = s.Label };
        if (s.Words is not null) o["words"] = s.Words;
        if (s.Note is not null) o["note"] = s.Note;
        return o;
    }

    private static JsonArray Stops(IEnumerable<LegendStop> stops) => new([.. stops.Select(Stop)]);

    private static JsonObject? Node(Legend? legend)
    {
        if (legend is null) return null;
        var o = new JsonObject { ["kind"] = legend is RampLegend ? "ramp" : "classes", ["title"] = legend.Title, ["unit"] = legend.Unit, ["about"] = legend.About };
        if (legend is RampLegend r)
        {
            o["stops"] = Stops(r.Stops);
            if (r.Gradient is not null) o["gradient"] = r.Gradient;
            if (r.Extra is not null) o["extra"] = Stops(r.Extra);
        }
        else o["classes"] = Stops(((ClassesLegend)legend).Classes);
        return o;
    }

    private static ExternalLegend External(JsonNode e) => new(
        (string)e["title"]!, (string)e["units"]!, (string)e["kind"]!,
        [.. e["entries"]!.AsArray().Select(x => new ExternalLegendEntry((double)x!["value"]!, (string)x["colour"]!, (string)x["label"]!, (string?)x["words"]))],
        (string?)e["gradient"],
        e["noData"] is { } nd ? new((string)nd["colour"]!, (string)nd["label"]!) : null,
        (string?)e["note"]);

    private static void AssertSame(JsonNode? expected, JsonNode? actual) =>
        Assert.IsTrue(JsonNode.DeepEquals(expected, actual), $"expected {expected?.ToJsonString()}\nbut got  {actual?.ToJsonString()}");

    /// <summary>
    /// What:  every legend has the same title, unit, text, colours and words as in the TypeScript application, once SafetyWords has its words.
    /// Why:   a wrong colour or word in a legend makes a person read the fire map wrongly.
    /// ELI18: The colour keys are the same in the old and the new program.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void LegendFor_EveryOverlay_EqualsTheTypeScriptLegend()
    {
        // Arrange
        var golden = Golden["legends"]!.AsObject();

        // Act
        var actual = golden.Select(p => (p.Key, Legend: Node(Legends.LegendFor(p.Key, TypeScript)))).ToList();

        // Assert
        Assert.IsGreaterThan(25, actual.Count);
        foreach (var (key, legend) in actual) AssertSame(golden[key], legend);
    }

    /// <summary>
    /// What:  the choice list of heat maps is the TypeScript one.
    /// Why:   a map would be offered under another name or group.
    /// ELI18: The list of maps is the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void OverlayOptions_All_EqualTheTypeScriptList()
    {
        // Arrange
        var expected = Golden["options"]!.AsArray().Select(o => new OverlayOption((string)o!["id"]!, (string)o["label"]!, (string)o["group"]!)).ToArray();

        // Act
        var actual = Legends.OVERLAY_OPTIONS.ToArray();

        // Assert
        CollectionAssert.AreEqual(expected, actual);
    }

    /// <summary>
    /// What:  the maps that the engine makes are the TypeScript ones.
    /// Why:   a map would be shown before the engine sends its values.
    /// ELI18: The same maps come from the simulation.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void SnapshotLayerOverlays_All_EqualTheTypeScriptOnes()
    {
        // Arrange
        var expected = Golden["snapshot"]!.AsArray().Select(x => (string)x!).ToArray();

        // Act
        var actual = Legends.SNAPSHOT_LAYER_OVERLAYS.ToArray();

        // Assert
        CollectionAssert.AreEquivalent(expected, actual);
    }

    /// <summary>
    /// What:  each fuel type has the TypeScript colour.
    /// Why:   the fuel key and the fuel map would use different colours.
    /// ELI18: Each fuel keeps its colour.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void FuelColour_EveryFuel_EqualsTheTypeScriptColour()
    {
        // Arrange
        var expected = Golden["fuel"]!.AsArray().Select(x => (string)x!).ToArray();

        // Act
        var actual = Enumerable.Range(0, 13).Select(i => Legends.FuelColour((FuelType)i)).ToArray();

        // Assert
        CollectionAssert.AreEqual(expected, actual);
    }

    /// <summary>
    /// What:  each cause of spread has the TypeScript colour.
    /// Why:   the "why it spread" key and the map would use different colours.
    /// ELI18: Each cause keeps its colour.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void DriverColour_EveryCause_EqualsTheTypeScriptColour()
    {
        // Arrange
        var expected = Golden["driver"]!.AsArray().Select(x => (string)x!).ToArray();

        // Act
        var actual = Enumerable.Range(0, 12).Select(i => Legends.DriverColour((SpreadDriver)i)).ToArray();

        // Assert
        CollectionAssert.AreEqual(expected, actual);
    }

    /// <summary>
    /// What:  the colour bar of a ramp is written as the TypeScript writes it.
    /// Why:   the bar of a legend would be empty or wrong.
    /// ELI18: The colour bar is the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void RampGradient_TheArrivalStops_EqualsTheTypeScriptText()
    {
        // Arrange
        var arrival = (RampLegend)Legends.LegendFor("arrival")!;

        // Act
        var gradient = Legends.RampGradient(arrival.Stops);

        // Assert
        Assert.AreEqual((string)Golden["gradient"]!, gradient);
    }

    /// <summary>
    /// What:  a legend from the map is turned into the screens' legend as the TypeScript does it.
    /// Why:   the meaning notes or the "no data" swatch would be lost.
    /// ELI18: The map's key is shown in the same way.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void FromExternalLegend_EachKind_EqualsTheTypeScriptConversion()
    {
        // Arrange
        var cases = Golden["external"]!.AsArray();

        // Act
        var actual = cases.Select(c => Node(Legends.FromExternalLegend(External(c!["ext"]!), Legends.LegendFor((string)c["overlay"]!, TypeScript)))).ToList();

        // Assert
        Assert.HasCount(6, actual);
        for (var i = 0; i < actual.Count; i++) AssertSame(cases[i]!["legend"], actual[i]);
    }
}
