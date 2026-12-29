// The partial change of the layers (LayerChange.cs): the words and shapes of the TypeScript's saved record and of the map.
using System.Text.Json;
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

[TestClass]
public sealed class LayerChangeTests
{
    private static readonly LayerState Changed = new()
    {
        Overlay = OverlayKind.TimeSinceFire, OverlayOpacity = 0.4, IsochroneMinutes = 60, Wind = WindParticles.Volume, WindGlyphs = true,
        WindHeight = 300.0, Homes = true, CanopyStyle = "coded", CrossSection = new() { Enabled = true, A = (1, 2), B = (3, 4), Field = "up" },
    };

    /// <summary>
    /// What:  every overlay that the screens offer has a value in the shared layer state.
    /// Why:   a choice with no value is ignored without a word, so the heat map does not come on.
    /// ELI18: Each map in the list can be chosen.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Apply_EveryOfferedOverlay_IsHeldByTheState()
    {
        // Arrange
        var ids = Legends.OVERLAY_OPTIONS.Select(o => o.Id).ToList();

        // Act
        var words = ids.Select(id => new LayerChange { Overlay = id }.Apply(new LayerState()).OverlayWord).ToList();

        // Assert
        CollectionAssert.AreEqual(ids, words);
    }

    /// <summary>
    /// What:  a word that names no overlay or streak kind changes nothing.
    /// Why:   a damaged saved record would stop the start of a run.
    /// ELI18: A wrong word is ignored.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    [DataRow("nothing")]
    [DataRow("5")]
    [DataRow("")]
    public void Apply_AnUnknownWord_ChangesNothing(string word)
    {
        // Arrange
        var state = Changed;

        // Act
        var after = new LayerChange { Overlay = word, Wind = word }.Apply(state);

        // Assert
        Assert.AreEqual(state, after);
    }

    /// <summary>
    /// What:  every key of a state, applied to the starting state, gives that state back.
    /// Why:   Reset layers and the start of a run would lose a choice.
    /// ELI18: A copy of the choices is complete.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Of_AChangedState_AppliesBackToTheSameState()
    {
        // Arrange
        var change = LayerChange.Of(Changed);

        // Act
        var after = change.Apply(new LayerState());

        // Assert
        Assert.AreEqual(Changed, after);
    }

    /// <summary>
    /// What:  a change is written with the names and shapes of the TypeScript, and read back the same.
    /// Why:   the map would not understand the new cross-section or wind height.
    /// ELI18: The map gets the words that it knows.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Serialize_ACrossSectionAndAHeight_WritesTheTypeScriptShapes()
    {
        // Arrange
        var change = new LayerChange { WindHeight = "300", CrossSection = Changed.CrossSection };

        // Act
        var json = JsonSerializer.Serialize(change, Prefs.Json);
        var back = JsonSerializer.Deserialize<LayerChange>(json, Prefs.Json);

        // Assert
        Assert.AreEqual("""{"windHeight":300,"crossSection":{"enabled":true,"azimuth":0,"centre":[0,0],"a":[1,2],"b":[3,4],"preset":null,"field":"up"}}""", json);
        Assert.AreEqual(change, back);
    }

    /// <summary>
    /// What:  a cross-section with no placed line says that both ends are none.
    /// Why:   the map merges a change into the section it holds: a line that was dropped would stay on the map.
    /// ELI18: When you turn the compass, the old line goes away.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void ToWire_ASectionWithNoLine_SaysBothEndsAreNone()
    {
        // Arrange
        var section = new CrossSection { Enabled = true, Azimuth = 90 };

        // Act
        var json = JsonSerializer.Serialize(section.ToWire());

        // Assert
        Assert.AreEqual("""{"enabled":true,"azimuth":90,"centre":[0,0],"a":null,"b":null,"preset":null}""", json);
    }

    /// <summary>
    /// What:  only the keys that would change the state are kept from a change.
    /// Why:   the map would redraw layers that did not change at each start.
    /// ELI18: A choice that is already on is not sent again.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public void Differing_AChangeWithOneNewValue_KeepsOnlyThatValue()
    {
        // Arrange
        var change = LayerChange.Of(Changed) with { CrossSection = null, Smoke = false };

        // Act
        var left = LayersRestore.Differing(change, Changed);

        // Assert
        Assert.AreEqual(new LayerChange { Smoke = false }, left);
    }
}
