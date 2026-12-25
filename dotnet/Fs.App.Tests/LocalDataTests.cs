// The seams of Setup and of the Data sets screen on the real store of this device (LocalData).
using Fs.App.Contracts;
using Fs.Scenario.Data;
using Fs.Solver.Core;

namespace Fs.App.Tests;

[TestClass]
[DoNotParallelize] // the store is shared by the whole program
public sealed class LocalDataTests
{
    [TestInitialize]
    public void OwnStore() => Cache.SetDefaultCache(Cache.CreateMemoryKV());

    [TestCleanup]
    public void NoStore() => Cache.SetDefaultCache(null);

    /// <summary>
    /// What:  "Clear" with a kind that the report names removes the copies of that kind and leaves the others.
    /// Why:   the names go to the screen and back as text: a wrong one would clear nothing, or the wrong copies.
    /// ELI18: The person clears one kind of copy. Only that kind goes away.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task ClearCache_KindOfTheReport_RemovesOnlyThatKind()
    {
        // Arrange
        await Cache.OpenCache().Put("terrarium/14/15000/9800", new byte[100]);
        await Cache.OpenCache().Put("canopy/a", new byte[40]);
        ISetupData data = new LocalData();
        var tiles = (await data.Report()).Caches.Single(g => g.Title == "Terrain tiles");

        // Act
        await data.ClearCache(tiles.Kind);

        // Assert
        CollectionAssert.AreEqual(new[] { "Tree canopy" }, (await data.Report()).Caches.Select(g => g.Title).ToArray());
    }

    /// <summary>
    /// What:  the Data sets screen and Setup get the same number of stored bytes.
    /// Why:   two screens would tell the person two different sizes.
    /// ELI18: Two screens show the size of the copies. The size is the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Report_StoredCopies_IsTheSameForBothScreens()
    {
        // Arrange
        await Cache.OpenCache().Put("arcgis/a", new byte[1234]);
        var data = new LocalData();

        // Act
        var datasets = await ((IPhoneStorage)data).Report();
        var setup = await ((ISetupData)data).Report();

        // Assert
        Assert.AreEqual((setup.CacheBytes, setup.OnDeviceBytes), (datasets.CacheBytes, datasets.OnDeviceBytes));
        Assert.IsGreaterThan(0, datasets.CacheBytes);
    }

    /// <summary>
    /// What:  a demo area without the network gives a data plan with the bundled ground in it.
    /// Why:   without the plan Setup says "The data plan is not available right now." for every area.
    /// ELI18: The person chooses an area. The program lists the data that it will read.
    /// </summary>
    [TestMethod]
    [TestCategory("Screens")]
    public async Task Estimate_DemoAreaOffline_ListsTheTerrain()
    {
        // Arrange
        var request = new ScenarioRequest
        {
            Name = "Grose", Centre = new LatLon { Lat = -33.62, Lon = 150.33 }, Extent = 3000, DemoSiteId = "grose",
            Weather = new WeatherMode.Preset("hot-nw-sw-change", Format.ZonedTime("2026-01-15", 11)), Duration = 3600, Online = false,
        };

        // Act
        var plan = await new LocalData().Estimate(request);

        // Assert
        Assert.Contains(r => r.Role == DatasetRole.Terrain, plan);
    }
}
