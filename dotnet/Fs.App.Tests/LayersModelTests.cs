// From src/ui/screens/sim/layersModel.test.ts, on rows made here: the real catalog lives in the map bundle and is tested there.
using System.Runtime.CompilerServices;
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

[TestClass]
public sealed class LayersModelTests
{
    private static LayerRow Row(string id, string group = "Fire", string? scene = null, string? overlay = null, bool ok = true, bool okNoFire = true, string? reason = null) =>
        new() { Id = id, Group = group, Title = id, Scene = scene, Heat = overlay is null ? null : new() { Overlay = overlay, Unit = "m" }, Ok = ok, OkNoFire = okNoFire, Reason = reason };

    /// <summary>A data set record with only what the lookup reads.</summary>
    private static DatasetRecord Data(string id, string? layerId = null)
    {
        var d = (DatasetRecord)RuntimeHelpers.GetUninitializedObject(typeof(DatasetRecord));
        d.Id = id;
        d.Layer = layerId is null ? null : new() { LayerId = layerId };
        return d;
    }

    /// <summary>
    /// What:  each row goes to one place: map type, switch row, tile or heat group.
    /// Why:   a layer would be missing from the panel or shown twice.
    /// ELI18: Each layer has one place.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Plan_EveryKindOfRow_GoesToItsPlace()
    {
        // Arrange
        LayerRow[] catalog =
        [
            Row("photo", scene: "imagery"), Row("arrows", scene: "windGlyphs"), Row("slice", scene: "crossSection"), Row("roads", scene: "roads"),
            Row("slope", "Terrain", overlay: "slope"), Row("arrival", overlay: "arrival"),
        ];

        // Act
        var plan = LayersModel.Plan(catalog, ["Fire", "Terrain", "Empty"]);

        // Assert
        Assert.AreEqual("photo", plan.MapType!.Id);
        CollectionAssert.AreEqual(new[] { "arrows", "slice" }, plan.Switches.Select(r => r.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "roads" }, plan.Tiles.Select(r => r.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "Fire:arrival", "Terrain:slope" }, plan.Heat.Select(g => $"{g.Group}:{string.Join(',', g.Rows.Select(r => r.Id))}").ToArray());
    }

    /// <summary>
    /// What:  a heat map is a radio choice that can be switched off.
    /// Why:   a person could not remove a heat map.
    /// ELI18: Press the same map again to remove it.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("none", "slope", "slope")]
    [DataRow("slope", "aspect", "aspect")]
    [DataRow("slope", "slope", "none")]
    public void HeatPatch_APress_SwitchesOrTurnsOff(string current, string pressed, string expected)
    {
        // Arrange
        // Act
        var patch = LayersModel.HeatPatch(current, pressed);

        // Assert
        Assert.AreEqual(expected, patch.Overlay);
    }

    /// <summary>
    /// What:  a tile flips its own layer only, and the streaks come back near the ground.
    /// Why:   one tile would change another layer.
    /// ELI18: Each tile switches one thing.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("roads", "surface")]
    [DataRow("wind", "off")]
    [DataRow("wind", "surface")]
    public void ScenePatch_ATile_FlipsItsOwnLayer(string key, string wind)
    {
        // Arrange
        var state = new LayerState { Wind = LayerWords.Parse(wind, WindParticles.Off) };
        var expected = key == "roads" ? new LayerChange { Roads = false } : new LayerChange { Wind = wind == "off" ? "surface" : "off" };

        // Act
        var patch = LayersModel.ScenePatch(state, key);

        // Assert
        Assert.AreEqual(expected, patch);
    }

    /// <summary>
    /// What:  the map type is photo, terrain colours or plain, and photo only where there is one.
    /// Why:   the panel would show a type that is not on screen.
    /// ELI18: The chosen map type agrees with the picture.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(true, false, true, "photo")]
    [DataRow(true, false, false, "terrain")]
    [DataRow(false, true, true, "plain")]
    [DataRow(false, false, true, "terrain")]
    public void MapTypeOf_TheView_NamesTheType(bool imagery, bool plain, bool hasImagery, string expected)
    {
        // Arrange
        // Act
        var result = LayersModel.MapTypeOf(imagery, plain, hasImagery);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  the night lighting row is absent without the feature and reads an unknown look as Realistic.
    /// Why:   the 2-D map would offer a control that does nothing.
    /// ELI18: No night lighting, no row.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(null, null)]
    [DataRow("brighter", "brighter")]
    [DataRow("dusk", "realistic")]
    public void NightRow_TheViewLook_DecidesTheRow(string? look, string? value)
    {
        // Arrange
        // Act
        var row = LayersModel.NightRow(look);

        // Assert
        Assert.AreEqual(value, row?.Value);
    }

    /// <summary>
    /// What:  the first two groups open, the fire group opens with a fire, the group on show opens, the user decides.
    /// Why:   the chosen map would be hidden in a closed group.
    /// ELI18: The panel opens the groups that you need.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(false, "none", null, "A,B")]
    [DataRow(true, "none", null, "A,B,Fire")]
    [DataRow(false, "homes", null, "A,B,Places")]
    [DataRow(false, "none", "A=closed", "B")]
    public void DefaultOpenGroups_TheSituation_OpensTheRightOnes(bool fire, string overlay, string? saved, string expected)
    {
        // Arrange
        HeatGroup[] groups =
        [
            new("A", [Row("a", "A", overlay: "a")]),
            new("B", [Row("b", "B", overlay: "b")]),
            new("Fire", [Row("arrival", overlay: "arrival", ok: fire, okNoFire: false)]),
            new("Places", [Row("homes", "Places", overlay: "homes")]),
        ];
        var choice = saved is null ? null : new Dictionary<string, bool> { ["A"] = false };

        // Act
        var open = LayersModel.DefaultOpenGroups(groups, fire, overlay, choice);

        // Assert
        Assert.AreEqual(expected, string.Join(',', groups.Select(g => g.Group).Where(open.Contains)));
    }

    /// <summary>
    /// What:  the second line of a heat row says the unit in words, or why the map cannot be shown.
    /// Why:   a person would see a bare unit or a dead row.
    /// ELI18: Each map says what its colours mean.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow(true, null, "In metres")]
    [DataRow(false, "Needs a fire: mark one first", "Needs a fire: mark one first")]
    public void HeatSubline_ARow_SaysUnitOrReason(bool ok, string? reason, string expected)
    {
        // Arrange
        var row = Row("x", overlay: "slope", ok: ok, reason: reason);

        // Act
        var result = LayersModel.HeatSubline(row);

        // Assert
        Assert.AreEqual(expected, result);
    }

    /// <summary>
    /// What:  the (i) text has its six rows in order.
    /// Why:   the source or the fineness of the data would be lost.
    /// ELI18: The help shows what, why, from where and how fine.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void InfoRows_ARow_HasTheSixRowsInOrder()
    {
        // Arrange
        var row = Row("roads", ok: false, reason: "No road data for this place") with { Dimension = "2.5-D terrain", DimensionHelp = "lines" };

        // Act
        var rows = LayersModel.InfoRows(row);

        // Assert
        CollectionAssert.AreEqual(new[] { "What it shows", "Why it matters", "Where the data come from", "How fine", "How it is drawn", "Available here" }, rows.Select(r => r.Key).ToArray());
        Assert.AreEqual("2.5-D terrain: lines", rows[4].Value);
        Assert.AreEqual("No road data for this place", rows[5].Value);
    }

    /// <summary>
    /// What:  the builder's own link wins over the family list, and only existing data sets are linked.
    /// Why:   the (i) text would point to the wrong source.
    /// ELI18: The panel links the layer to its own data.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("roads", "roads")]
    [DataRow("slope", "terrain")]
    [DataRow("windGlyphs", "weather")]
    [DataRow("arrival", "")]
    public void DatasetsForLayer_ALayer_FindsItsData(string layer, string expected)
    {
        // Arrange
        DatasetRecord[] datasets = [Data("roads", "roads"), Data("terrain"), Data("weather")];

        // Act
        var result = LayersModel.DatasetsForLayer(Row(layer), datasets);

        // Assert
        Assert.AreEqual(expected, string.Join(',', result.Select(d => d.Id)));
    }
}
