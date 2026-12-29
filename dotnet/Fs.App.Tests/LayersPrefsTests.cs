// From src/ui/screens/sim/layersPrefs.test.ts.
using System.Text.Json;
using System.Text.Json.Nodes;
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

[TestClass]
public sealed class LayersPrefsTests
{
    private static LayerPrefs Sanitize(string json) => LayersPrefs.Sanitize(JsonDocument.Parse(json).RootElement);

    private static LayersPrefs Fresh() => new(new Prefs(new MemoryPreferenceStore()));

    private static void AssertLayers(string expected, LayerChange actual)
    {
        var node = JsonSerializer.SerializeToNode(actual, Prefs.Json)!.AsObject();
        foreach (var key in node.Where(p => p.Value is null).Select(p => p.Key).ToList()) node.Remove(key);
        Assert.IsTrue(JsonNode.DeepEquals(JsonNode.Parse(expected), node), node.ToJsonString());
    }

    private static readonly LayerCatalogData Catalog = new([], new Dictionary<string, string>(),
    [
        new() { Id = "arrival", Group = "Fire", Title = "Arrival time", Heat = new() { Overlay = "arrival" }, Ok = false },
        new() { Id = "slope", Group = "Terrain", Title = "Slope", Heat = new() { Overlay = "slope" } },
    ]);

    /// <summary>
    /// What:  only well-formed choices of a saved record survive, with numbers kept inside their limits.
    /// Why:   a damaged record would break the start of a run.
    /// ELI18: The program ignores saved choices that are wrong.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("""{"roads":false,"homes":"yes","overlay":"slope","wind":"gale"}""", """{"roads":false,"overlay":"slope"}""")]
    [DataRow("""{"canopyStyle":"coded","canopyCode":"bark","crossSection":{"enabled":true},"legend":false}""", """{"canopyStyle":"coded","canopyCode":"bark"}""")]
    [DataRow("""{"overlayOpacity":7,"isochroneMinutes":17,"verticalExaggeration":2}""", """{"overlayOpacity":1,"verticalExaggeration":2}""")]
    [DataRow("""{"overlay":"nope"}""", "{}")]
    [DataRow("""{"windGlyphs":true,"windHeight":300}""", """{"windGlyphs":true,"windHeight":300}""")]
    [DataRow("""{"windGlyphs":false,"windHeight":"fire"}""", """{"windGlyphs":false,"windHeight":"fire"}""")]
    [DataRow("""{"windHeight":"felt"}""", """{"windHeight":"felt"}""")]
    [DataRow("""{"windHeight":10,"windGlyphs":"on"}""", "{}")]
    [DataRow("""{"windHeight":"300","windGlyphs":1}""", "{}")]
    [DataRow("""{"windHeight":null,"windGlyphs":null}""", "{}")]
    [DataRow("""{"nightLook":"daylight"}""", "{}")]
    public void Sanitize_SavedLayers_KeepsOnlyWellFormedOnes(string saved, string kept)
    {
        // Arrange
        var record = "{\"v\":1,\"layers\":" + saved + "}";

        // Act
        var result = Sanitize(record);

        // Assert
        AssertLayers(kept, result.Layers);
    }

    /// <summary>
    /// What:  a record of another version is dropped as a whole.
    /// Why:   choices with another meaning would be applied.
    /// ELI18: The program does not read a record from another version.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Sanitize_AnotherVersion_IsEmpty()
    {
        // Arrange
        var record = """{"v":2,"layers":{"roads":false},"nightLook":"daylight"}""";

        // Act
        var result = Sanitize(record);

        // Assert
        Assert.IsTrue(result.Layers.IsEmpty);
        Assert.IsNull(result.NightLook);
    }

    /// <summary>
    /// What:  the night look is kept only when the renderer knows it.
    /// Why:   the view would be asked for a look that does not exist.
    /// ELI18: A wrong saved light choice is ignored.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("\"realistic\"", "realistic")]
    [DataRow("\"brighter\"", "brighter")]
    [DataRow("\"daylight\"", "daylight")]
    [DataRow("\"dusk\"", null)]
    [DataRow("3", null)]
    [DataRow("null", null)]
    public void Sanitize_ANightLook_KeepsOnlyAKnownOne(string saved, string? kept)
    {
        // Arrange
        var record = "{\"v\":1,\"layers\":{},\"nightLook\":" + saved + "}";

        // Act
        var result = Sanitize(record);

        // Assert
        Assert.AreEqual(kept, result.NightLook);
    }

    /// <summary>
    /// What:  choices merge: each save adds to the record and keeps the rest.
    /// Why:   the last choice would erase the others.
    /// ELI18: The program remembers all your choices together.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Remember_SeveralChoices_AreMerged()
    {
        // Arrange
        var prefs = Fresh();
        prefs.Remember(new LayerChange { Roads = false }, nightLook: "daylight");
        prefs.Remember(new LayerChange { Homes = true, CrossSection = new() { Enabled = true } });

        // Act
        prefs.Remember(plainGround: true, groups: new Dictionary<string, bool> { ["Places"] = true });
        var result = prefs.Load();

        // Assert
        AssertLayers("""{"roads":false,"homes":true}""", result.Layers);
        Assert.AreEqual(true, result.PlainGround);
        Assert.AreEqual("daylight", result.NightLook);
        Assert.IsTrue(result.Groups!["Places"]);
    }

    /// <summary>
    /// What:  Forget removes every remembered choice.
    /// Why:   Reset layers would bring the old choices back on the next run.
    /// ELI18: Reset means the program forgets.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Forget_AfterChoices_LeavesNothing()
    {
        // Arrange
        var prefs = Fresh();
        prefs.Remember(new LayerChange { Roads = false }, nightLook: "brighter");

        // Act
        prefs.Forget();
        var result = prefs.Load();

        // Assert
        Assert.IsTrue(result.Layers.IsEmpty);
        Assert.IsNull(result.NightLook);
    }

    /// <summary>
    /// What:  Forget removes the key of the layer choices from the device's storage.
    /// Why:   A "null" record would stay on the device after Reset layers, which the TypeScript application does not leave.
    /// ELI18: After a reset, the program keeps nothing about the layers.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Forget_AfterChoices_RemovesTheKeyFromTheStore()
    {
        // Arrange
        var store = new MemoryPreferenceStore();
        var prefs = new LayersPrefs(new Prefs(store));
        prefs.Remember(new LayerChange { Roads = false });

        // Act
        prefs.Forget();
        var result = store.Get(Prefs.PREFIX + LayersPrefs.Key);

        // Assert
        Assert.IsNull(result);
    }

    /// <summary>
    /// What:  battery mode has no smoke, no canopy and no sway; a low-quality renderer keeps the trees still.
    /// Why:   a weak phone would get the heavy picture.
    /// ELI18: The program draws less on a weak device.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(PerformanceMode.Battery, null, false, false, false)]
    [DataRow(PerformanceMode.Auto, "low", true, true, false)]
    [DataRow(PerformanceMode.Auto, "medium", true, true, true)]
    public void Defaults_ADevice_SetsSmokeCanopyAndSway(PerformanceMode mode, string? quality, bool smoke, bool vegetation, bool sway)
    {
        // Arrange
        // Act
        var result = LayersPrefs.Defaults(mode, quality, hasImagery: false);

        // Assert
        Assert.AreEqual((smoke, vegetation, sway, false), (result.Smoke, result.Vegetation, result.WindSway, result.Imagery));
    }

    /// <summary>
    /// What:  a remembered heat map comes back only where it can be shown, the photo only where there is one.
    /// Why:   the map would be left blank or with an overlay that has no data.
    /// ELI18: A saved choice returns only if it can work here.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("arrival", false, null, null)]
    [DataRow("slope", true, "slope", true)]
    [DataRow("none", true, "none", true)]
    public void RestorePatch_ASavedChoice_IsAppliedOnlyWhereItWorks(string overlay, bool hasImagery, string? expectedOverlay, bool? expectedImagery)
    {
        // Arrange
        var saved = Sanitize("{\"v\":1,\"layers\":{\"imagery\":true,\"overlay\":\"" + overlay + "\"}}");

        // Act
        var patch = LayersPrefs.RestorePatch(saved, Catalog, hasImagery);

        // Assert
        Assert.AreEqual(expectedOverlay, patch.Overlay);
        Assert.AreEqual(expectedImagery, patch.Imagery);
    }
}
