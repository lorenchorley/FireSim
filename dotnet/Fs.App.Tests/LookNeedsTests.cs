// What the looks of the map ask of the simulation (Fs.App/LookNeeds.cs).
using Fs.Solver.Derived;

namespace Fs.App.Tests;

[TestClass]
public sealed class LookNeedsTests
{
    /// <summary>
    /// What:  the fields that each set of looks asks for: ash for H13, dry leaves for H15, both for both.
    /// Why:   a switch that asks for the wrong field, or for none, shows nothing on the map and gives no error.
    /// ELI18: The user switches on the ash. The simulation must compute the ash, and only the ash.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    [DataRow("g4,h13", true, false)]
    [DataRow("h15,g15", false, true)]
    [DataRow("h13,h15", true, true)]
    public void For_LooksThatNeedAField_AsksForIt(string looks, bool ash, bool leaves)
    {
        // Arrange
        string[] on = looks.Split(',');
        // Act
        DerivedOptions asked = LookNeeds.For(on)!;
        // Assert
        Assert.AreEqual((ash, leaves), (asked.Ash, asked.LeafDrying));
    }

    /// <summary>
    /// What:  all other looks together ask for no field.
    /// Why:   every run would then pay for a calculation that nobody sees.
    /// ELI18: The user has other looks on. The simulation must do no extra work.
    /// </summary>
    [TestMethod]
    [TestCategory("Looks")]
    public void For_OtherLooks_AsksForNothing()
    {
        // Arrange
        string[] others = [.. Fs.Map.MapLooks.All.Select(l => l.Id).Where(id => id is not ("h13" or "h15"))];
        // Act
        DerivedOptions? asked = LookNeeds.For(others);
        // Assert
        Assert.IsNull(asked);
    }
}
