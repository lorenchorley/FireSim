// The data plan and the storage rows as the screens read them (LocalData.cs). Nothing here uses the network.
using Fs.Scenario.Data;

namespace Fs.App.Tests;

[TestClass]
public sealed class LocalDataTests
{
    private static readonly double Now = new DateTimeOffset(2025, 12, 20, 3, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static async Task<IKV> StoreWithOneSavedArea()
    {
        var kv = Cache.CreateMemoryKV();
        await kv.Put("arcgis/roads", new byte[1000]);
        await Cache.SaveAreaPack(new AreaPack
        {
            Id = "tomah", Name = "Mount Tomah", Centre = new LatLon { Lat = -33.53, Lon = 150.425 }, Extent = 6000, CreatedAt = Now,
            Items = new Dictionary<string, object> { ["dem"] = new byte[500] },
        }, kv);
        return kv;
    }

    private static ScenarioRequest At(double lat, double lon, string? site) => new()
    {
        Name = "a place", Centre = new LatLon { Lat = lat, Lon = lon }, Extent = 6000, DemoSiteId = site,
        Weather = new WeatherMode.Preset("hot-nw-sw-change", Now), Duration = 3600, Online = true, Options = SimOptions.Default(),
    };

    /// <summary>
    /// What:  the data plan of a demo area, on a device without stored data.
    /// Why:   Setup would announce a download for an area that ships with the application.
    /// ELI18: The data of this area is in the program. The plan must not ask for a download.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public async Task Estimate_DemoArea_ReadsTheGroundFromTheApplication()
    {
        // Arrange
        Assets.SetNodePublicDir(Path.GetDirectoryName(Repo.Folder(Path.Combine("public", "demo"))));
        ISetupData data = new LocalData(Cache.CreateMemoryKV());
        // Act
        var plan = await data.Estimate(At(-33.715, 150.285, "katoomba"));
        // Assert
        Assert.IsTrue(plan.Any(r => r.Origin == DatasetOrigin.Bundled));
    }

    /// <summary>
    /// What:  the data plan of a place far from every demo area.
    /// Why:   Setup would say that the place works without a signal, and the run would then use made-up ground.
    /// ELI18: The program has no data for this place. The plan must show that a download is necessary.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public async Task Estimate_PlaceAwayFromTheDemoAreas_NeedsADownload()
    {
        // Arrange
        Assets.SetNodePublicDir(Path.GetDirectoryName(Repo.Folder(Path.Combine("public", "demo"))));
        ISetupData data = new LocalData(Cache.CreateMemoryKV());
        // Act
        var plan = await data.Estimate(At(-34.75, 149.72, null));
        // Assert
        Assert.IsTrue(plan.Any(r => r.Plan is { NetworkBytes: > 0 }));
    }

    /// <summary>
    /// What:  the storage rows of Setup and those of the Data sets screen, for one store.
    /// Why:   the two screens would show different sizes for the same phone.
    /// ELI18: Two screens show the stored data. The two screens must show the same numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public async Task Report_SetupAndDataSets_GiveTheSameNumbers()
    {
        // Arrange
        var data = new LocalData(await StoreWithOneSavedArea());
        // Act
        var setup = await ((ISetupData)data).Report();
        var screen = await ((IPhoneStorage)data).Report();
        // Assert
        Assert.AreEqual((screen.CacheBytes, screen.PackBytes, screen.Packs.Single().Name), (setup.CacheBytes, setup.PackBytes, setup.Packs.Single().Name));
    }

    /// <summary>
    /// What:  the saved areas after all the stored copies of one kind are cleared.
    /// Why:   "Clear" would also delete the area that the user saved for a place without a signal.
    /// ELI18: The user removes the downloaded copies. The area that the user saved must stay.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public async Task ClearCache_OneKind_KeepsTheSavedArea()
    {
        // Arrange
        ISetupData data = new LocalData(await StoreWithOneSavedArea());
        var kind = (await data.Report()).Caches.Single().Kind;
        // Act
        await data.ClearCache(kind);
        // Assert
        Assert.HasCount(1, (await data.Report()).Packs);
    }

    /// <summary>
    /// What:  a second delete of the same saved area.
    /// Why:   the screen would say "Deleted" for an area that was already gone.
    /// ELI18: The user deletes an area two times. The second time, the program must say that the area was not there.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public async Task DeleteAreaPack_SecondTime_SaysItWasGone()
    {
        // Arrange
        var data = new LocalData(await StoreWithOneSavedArea());
        await data.DeleteAreaPack("tomah");
        // Act
        var again = await data.DeleteAreaPack("tomah");
        // Assert
        Assert.IsFalse(again);
    }
}
