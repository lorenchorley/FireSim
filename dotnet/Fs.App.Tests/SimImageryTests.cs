// Which bundled aerial photo the map asks for. New in .NET.
using Fs.App.Screens.Sim;

namespace Fs.App.Tests;

[TestClass]
public sealed class SimImageryTests
{
    /// What:  a real run of a demo area asks for the photo of that area.
    /// Why:   every area other than the first would show without its photo.
    /// ELI18: Each area gets its own photo.
    [TestMethod]
    [TestCategory("Imagery")]
    public void Site_RealRunOfADemoArea_GivesThatArea()
    {
        // Arrange
        var sites = DemoSiteList.DEMO_SITES.Select(s => s.Id).ToArray();
        // Act
        var asked = sites.Select(id => SimImagery.Site($"{id}-mf1abc", "real")).ToArray();
        // Assert
        CollectionAssert.AreEqual(sites, asked);
    }

    /// What:  a real run of a place of one's own asks with the first demo area.
    /// Why:   a place near a demo area would show without its photo.
    /// ELI18: For your own place, the map looks for a photo that covers it.
    [TestMethod]
    [TestCategory("Imagery")]
    public void Site_RealRunOfAnOwnPlace_GivesTheFirstArea()
    {
        // Arrange
        const string id = "custom-mf1abc";
        // Act
        var asked = SimImagery.Site(id, "real");
        // Assert
        Assert.AreEqual(DemoSiteList.DEMO_SITES[0].Id, asked);
    }

    /// What:  a run of the demo builder asks for no photo.
    /// Why:   a real photo would lie on synthetic ground.
    /// ELI18: The demo ground is not real, so it has no photo.
    [TestMethod]
    [TestCategory("Imagery")]
    public void Site_DemoBuilder_GivesNoPhoto()
    {
        // Arrange
        const string id = "katoomba-mock-mf1abc";
        // Act
        var asked = SimImagery.Site(id, "mock");
        // Assert
        Assert.IsNull(asked);
    }
}
