// The cliffs and the application must stand on the same ground.
using System.Runtime.InteropServices;
using Fs.Cliffs;
using Fs.Scenario.Data;

namespace Fs.Cliffs.Tests;

[TestClass]
public sealed class SameTerrainTests
{
    /// <summary>
    /// What:  the terrain that Fs.Cliffs loads for a site has the grid and the bits of the one that the application loads.
    /// Why:   without it a cliff file made on the command line could be refused by the application, or sit beside its wall.
    /// ELI18: Two programs read the same map file. They must get exactly the same heights.
    /// </summary>
    [TestMethod, TestCategory("Cliffs")]
    [DataRow("barrington"), DataRow("budawangs"), DataRow("gospers"), DataRow("grose"), DataRow("kanangra"), DataRow("katoomba"), DataRow("thredbo"), DataRow("tomah"), DataRow("warrumbungles")]
    public async Task Load_BundledSite_SameBitsAsTheApplication(string site)
    {
        // Arrange
        Assets.SetNodePublicDir(Path.Combine(Scene.Root(), "public"));
        var app = await DemoRasters.LoadDemoDem(site, TestContext.CancellationToken);

        // Act
        var own = Scene.Site(site);

        // Assert
        var g = own.Grid; var a = app!.Grid;
        Assert.AreEqual((a.Nx, a.Ny, a.CellSize, a.X0, a.Y0, a.Origin.Lat, a.Origin.Lon, true),
            (g.Nx, g.Ny, g.CellSize, g.X0, g.Y0, g.Origin.Lat, g.Origin.Lon, MemoryMarshal.AsBytes(own.Heights).SequenceEqual(MemoryMarshal.AsBytes<float>(app.Elevation))));
    }

    public TestContext TestContext { get; set; } = null!;
}
