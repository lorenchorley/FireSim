// The other ways to look at the map: what is offered and what the key says (Fs.App/Screens/Sim/ViewKey.cs).
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

[TestClass]
public sealed class ViewKeyTests
{
    /// <summary>
    /// What:  a computer with the 3-D map is offered every view that is built.
    /// Why:   the heat camera could be drawn, but nobody could open it.
    /// ELI18: The View menu lists the special views. Each finished view must be in it.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void Offered_OnAComputerWithThe3dMap_HasTheBuiltViews()
    {
        // Arrange
        var expected = new[] { ViewKey.Heat, ViewKey.Lens, ViewKey.Lines, ViewKey.Helicopter };

        // Act
        var ids = ViewKey.Offered(computer: true, "3d").Select(v => v.Id).ToArray();

        // Assert
        CollectionAssert.AreEquivalent(expected, ids);
    }

    /// <summary>
    /// What:  a phone and the flat map are offered no view.
    /// Why:   the menu would have a row that does nothing.
    /// ELI18: Only a computer with the 3-D map can draw these views. Other maps do not list them.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(false, "3d")]
    [DataRow(true, "2d")]
    public void Offered_WhereTheMapCannotDrawThem_IsEmpty(bool computer, string mapKind)
    {
        // Arrange: the row says which map it is.

        // Act
        var views = ViewKey.Offered(computer, mapKind);

        // Assert
        Assert.IsEmpty(views);
    }

    /// <summary>
    /// What:  the key names the same distance in time as the lines on the map.
    /// Why:   a person would read a wrong speed of the fire from the lines. linesLook.ts has the same table in its test.
    /// ELI18: The map draws a line every few minutes. The key must say the same number of minutes.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(0, 1)]
    [DataRow(360, 1)]
    [DataRow(1440, 5)]
    [DataRow(3600, 10)]
    [DataRow(3601, 15)]
    [DataRow(36000, 120)]
    public void LineStep_AtATimeOfTheRun_IsTheStepOfTheMap(double time, int minutes)
    {
        // Arrange: the row says the time.

        // Act
        var step = ViewKey.LineStep(time);

        // Assert
        Assert.AreEqual(minutes, step);
    }

    /// <summary>
    /// What:  the key knows each layer whose colours stop the views.
    /// Why:   the key would show a scale of heat while the map shows other colours (rule 3).
    /// ELI18: Some layers use colours to show numbers. While one is on, the key says that the view is not shown.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void ColoursShown_ForEachColouredLayer_IsTrue()
    {
        // Arrange
        LayerState[] layers =
        [
            new() { Overlay = OverlayKind.Intensity }, new() { CrossSection = new() { Enabled = true } }, new() { CanopyStyle = "coded" }, new() { Zones = true },
        ];

        // Act
        var shown = layers.Select(ViewKey.ColoursShown).ToArray();

        // Assert
        CollectionAssert.AreEqual(new[] { true, true, true, true }, shown);
    }

    /// <summary>
    /// What:  a coloured layer hides the heat camera but not the helicopter.
    /// Why:   the key would say that the flight is not shown while the camera flies.
    /// ELI18: The heat camera has its own colours, so a coloured layer stops it. The helicopter only moves the camera, so it goes on.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow(ViewKey.Heat, true)]
    [DataRow(ViewKey.Helicopter, false)]
    public void Hidden_WithAColouredLayer_IsTrueOnlyForViewsWithColours(string id, bool hidden)
    {
        // Arrange
        var layers = new LayerState { Zones = true };

        // Act
        var now = ViewKey.Hidden(id, layers);

        // Assert
        Assert.AreEqual(hidden, now);
    }

    /// <summary>
    /// What:  the layers of a new run do not stop the views.
    /// Why:   the key would always say that the view is not shown, and the test above would still pass.
    /// ELI18: A new run shows no coloured layer. The views must work.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void ColoursShown_ForTheLayersOfANewRun_IsFalse()
    {
        // Arrange
        var layers = new LayerState();

        // Act
        var shown = ViewKey.ColoursShown(layers);

        // Assert
        Assert.IsFalse(shown);
    }
}
