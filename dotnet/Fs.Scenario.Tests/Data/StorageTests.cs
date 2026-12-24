// src/data/storage.test.ts.
using Fs.Scenario.Data;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.DataLoading;

[TestClass]
[DoNotParallelize]
public class StorageTests
{
    [TestInitialize]
    public void UseTheRepositoryData()
    {
        Assets.SetNodePublicDir(Kit.Public);
        BundleManifestExt.ClearBundleManifestCache();
    }

    [TestCleanup]
    public void Reset()
    {
        Assets.SetNodePublicDir(null);
        BundleManifestExt.ClearBundleManifestCache();
    }

    private static CacheRecord<byte[]> Record(int bytes, double t) => new() { T = t, Url = "https://example.org/x", V = new byte[bytes], N = bytes };

    private static async Task<IKV> Filled()
    {
        var kv = Cache.CreateMemoryKV();
        await kv.Put("terrarium/14/15040/9800", Record(110_000, 1000));
        await kv.Put("terrarium/14/15041/9800", Record(90_000, 3000));
        await kv.Put("openmeteo/https://api.open-meteo.com/v1/forecast?latitude=-33.52&longitude=150.42&hourly=x", Record(77_000, 2000));
        await kv.Put("openmeteo/https://archive-api.open-meteo.com/v1/archive?latitude=-33.715&longitude=150.285&daily=x", Record(10_000, 2500));
        await kv.Put("arcgis//arcgis/rest/services/VIS/SVTM_NSW_Extant_PCT/MapServer/3/query/150.38,-33.55,150.46,-33.49/0", Record(900_000, 1500));
        await kv.Put("context/v1/150.380,-33.555,150.460,-33.485", new { t = 1800, url = "context", v = new { roads = Array.Empty<int>() }, n = 350_000 });
        await kv.Put("annualRainfall/-33.50,150.40", 1100);
        await Cache.SaveAreaPack(new AreaPack
        {
            Id = "home", Name = "Home", Centre = new LatLon { Lat = -33.52, Lon = 150.42 }, Extent = 9000, CreatedAt = 4000,
            Items = new() { ["dem10"] = new float[250_000], ["weather"] = new { hours = Array.Empty<int>() } },
        }, kv);
        return kv;
    }

    private static StorageGroup Group(StorageReport r, StorageKind kind) => r.Caches.Single(c => c.Kind == kind);

    /// What:  stored copies are grouped by kind and place, packs are listed, and the sums add up.
    /// Why:   the user deletes data on wrong figures.
    /// ELI18: The program shows what it stores, for which places, and how large it is.
    [TestMethod]
    [TestCategory("Storage")]
    public async Task StorageReport_FilledStore_GroupsByKindAndPlace()
    {
        // Arrange
        var kv = await Filled();

        // Act
        var r = await Storage.StorageReport(new StorageReportOptions { Kv = kv, Estimate = () => Task.FromResult<(double?, double?)>((12e6, 1e9)) });

        // Assert
        var terrain = Group(r, StorageKind.TerrainTiles);
        Assert.AreEqual((2, (double?)1000, (double?)3000), (terrain.Entries, terrain.Oldest, terrain.Newest));
        Assert.IsGreaterThan(200_000, terrain.Bytes);
        Assert.AreEqual(2, Group(r, StorageKind.Weather).Entries);
        CollectionAssert.AreEquivalent(new[] { "Mount Tomah", "Katoomba – Narrow Neck & Megalong escarpment" }, Group(r, StorageKind.Weather).Places.Select(p => p.Label).ToArray());
        Assert.AreEqual("Mount Tomah", Group(r, StorageKind.MapLayers).Places[0].Label);
        Assert.IsGreaterThanOrEqualTo(350_000, Group(r, StorageKind.Places).Bytes);
        Assert.AreEqual(1, Group(r, StorageKind.Rainfall).Entries);
        var pack = r.Packs.Single();
        Assert.AreEqual(("home", "Home", 4000.0), (pack.Id, pack.Name, pack.CreatedAt));
        Assert.AreEqual(1_000_000, pack.Items.Single(i => i.Name == "dem10").Bytes);
        Assert.IsGreaterThanOrEqualTo(1_000_000, pack.Bytes);
        Assert.AreEqual(r.Caches.Sum(c => c.Bytes), r.CacheBytes);
        Assert.AreEqual(r.CacheBytes + r.PackBytes, r.OnDeviceBytes);
        Assert.IsFalse(r.Caches.Any(c => c.Kind == StorageKind.Other), "pack entries are not stored copies");
        Assert.AreEqual(new BrowserEstimate(12e6, 1e9), r.BrowserEstimate);
        Assert.IsEmpty(r.Warnings);
    }

    /// What:  the bundled data come from the manifest.
    /// Why:   the size of the data shipped with the program is wrong or absent.
    /// ELI18: The program reads the list of the files that come with it.
    [TestMethod]
    [TestCategory("Storage")]
    public async Task StorageReport_WithManifest_ListsTheBundledSites()
    {
        // Arrange
        var manifest = await BundleManifestExt.LoadBundleManifest();

        // Act
        var r = await Storage.StorageReport(new StorageReportOptions { Kv = Cache.CreateMemoryKV(), Manifest = manifest });

        // Assert
        Assert.IsTrue(r.Bundled.Available);
        Assert.HasCount(DemoSites.All.Count, r.Bundled.Sites);
        Assert.AreEqual(manifest!.TotalBytes, r.Bundled.TotalBytes);
        StringAssert.Matches(r.Bundled.Sites.Single(s => s.Id == "katoomba").CapturedOn, new System.Text.RegularExpressions.Regex(@"^2026-09-2\d$"));
    }

    /// What:  without a manifest the report says so.
    /// Why:   zero bundled bytes look like a real figure.
    /// ELI18: The list of files is absent. The program tells the user.
    [TestMethod]
    [TestCategory("Storage")]
    public async Task StorageReport_NoManifest_SaysItIsMissing()
    {
        // Arrange
        var options = new StorageReportOptions { Kv = Cache.CreateMemoryKV(), NoManifest = true };

        // Act
        var r = await Storage.StorageReport(options);

        // Assert
        Assert.IsFalse(r.Bundled.Available);
        StringAssert.Contains(string.Join(' ', r.Notes), "manifest is missing");
    }

    private sealed class Wrapped(IKV inner) : IKV
    {
        public Func<string, Task<List<string>>>? KeysOf { get; init; }
        public Task<List<KVSize>?>? FixedSizes { get; init; }
        public bool Broken { get; init; }
        public Task<T?> Get<T>(string key) => Broken ? Task.FromException<T?>(new IOException("x")) : inner.Get<T>(key);
        public Task Put(string key, object value) => inner.Put(key, value);
        public Task Del(string key) => inner.Del(key);
        public Task<List<string>> Keys(string prefix = "") => Broken ? Task.FromException<List<string>>(new IOException("no store")) : KeysOf?.Invoke(prefix) ?? inner.Keys(prefix);
        public Task<List<KVSize>?> Sizes(string prefix = "") => FixedSizes ?? Task.FromResult<List<KVSize>?>(null);
    }

    /// What:  more than 500 MB of stored data gives a warning.
    /// Why:   the disk fills without any message.
    /// ELI18: When the program stores a lot, it warns the user.
    [TestMethod]
    [TestCategory("Storage")]
    public async Task StorageReport_Above500MB_Warns()
    {
        // Arrange
        var kv = new Wrapped(Cache.CreateMemoryKV())
        {
            KeysOf = _ => Task.FromResult(new List<string> { "terrarium/14/1/1" }),
            FixedSizes = Task.FromResult<List<KVSize>?>([new KVSize("terrarium/14/1/1", Storage.StorageWarnBytes + 1)]),
        };

        // Act
        var r = await Storage.StorageReport(new StorageReportOptions { Kv = kv, NoManifest = true });

        // Assert
        StringAssert.Contains(r.Warnings[0], "Stored data use 500.0 MB");
    }

    /// What:  a store that cannot list sizes is read entry by entry.
    /// Why:   such a store shows as empty.
    /// ELI18: The program measures each value itself.
    [TestMethod]
    [TestCategory("Storage")]
    public async Task StorageReport_StoreWithoutSizes_StillCounts()
    {
        // Arrange
        var kv = new Wrapped(await Filled());

        // Act
        var r = await Storage.StorageReport(new StorageReportOptions { Kv = kv, NoManifest = true });

        // Assert
        Assert.AreEqual(2, Group(r, StorageKind.TerrainTiles).Entries);
    }

    /// What:  a broken store gives an empty report with a note, not an error.
    /// Why:   the settings screen fails.
    /// ELI18: The store is broken. The program says so and goes on.
    [TestMethod]
    [TestCategory("Storage")]
    public async Task StorageReport_BrokenStore_ReportsNothingWithANote()
    {
        // Arrange
        var kv = new Wrapped(Cache.CreateMemoryKV()) { Broken = true };

        // Act
        var r = await Storage.StorageReport(new StorageReportOptions { Kv = kv, NoManifest = true });

        // Assert
        Assert.AreEqual(0, r.OnDeviceBytes);
        StringAssert.Contains(string.Join(' ', r.Notes), "could not be read");
    }

    /// What:  clearing one kind removes its copies only and never a pack.
    /// Why:   an area saved for offline use is deleted.
    /// ELI18: The user removes the weather copies. The saved areas stay.
    [TestMethod]
    [TestCategory("Storage")]
    public async Task ClearCacheKind_Weather_KeepsTheRest()
    {
        // Arrange
        var kv = await Filled();

        // Act
        var (removed, bytes) = await Storage.ClearCacheKind(StorageKind.Weather, kv);

        // Assert
        Assert.AreEqual(2, removed);
        Assert.IsGreaterThan(87_000, bytes);
        Assert.IsEmpty(await kv.Keys("openmeteo/"));
        Assert.HasCount(2, await kv.Keys("terrarium/"));
        Assert.IsNotEmpty(await kv.Keys("pack/"));
    }

    /// What:  to remove a pack keeps the stored copies.
    /// Why:   one removal wipes everything.
    /// ELI18: The user removes a saved area. Other data stay.
    [TestMethod]
    [TestCategory("Storage")]
    public async Task RemoveAreaPack_Existing_KeepsStoredCopies()
    {
        // Arrange
        var kv = await Filled();

        // Act
        bool removed = await Storage.RemoveAreaPack("home", kv);

        // Assert
        Assert.IsTrue(removed);
        Assert.IsEmpty(await kv.Keys("pack/"));
        Assert.HasCount(2, await kv.Keys("terrarium/"));
    }

    /// What:  the place of a key is read from a query, a box or a pair.
    /// Why:   stored data are filed under no place or the wrong one.
    /// ELI18: The program finds the place in the name of a stored value.
    [TestMethod]
    [TestCategory("Storage")]
    [DataRow("openmeteo/https://x/v1/forecast?latitude=-33.52&longitude=150.42&a=1", -33.52, 150.42)]
    [DataRow("context/v1/150.380,-33.555,150.460,-33.485", -33.52, 150.42)]
    [DataRow("annualRainfall/-33.50,150.40", -33.5, 150.4)]
    public void PlaceOfKey_KeyWithAPlace_ReadsIt(string key, double lat, double lon)
    {
        // Arrange

        // Act
        var place = Storage.PlaceOfKey(key);

        // Assert
        Assert.AreEqual((lat, lon), (place!.Lat, place.Lon));
    }

    /// What:  a tile key has no place.
    /// Why:   tile numbers are read as coordinates.
    /// ELI18: Some names contain no place.
    [TestMethod]
    [TestCategory("Storage")]
    public void PlaceOfKey_TileKey_IsNull()
    {
        // Arrange

        // Act
        var place = Storage.PlaceOfKey("terrarium/14/1/2");

        // Assert
        Assert.IsNull(place);
    }

    /// What:  a place near a demo site takes its name, else its coordinates.
    /// Why:   the list of places is unreadable or misleading.
    /// ELI18: The program names a place when it knows it.
    [TestMethod]
    [TestCategory("Storage")]
    [DataRow(-33.72, 150.29, "Katoomba – Narrow Neck & Megalong escarpment")]
    [DataRow(-33.52, 150.42, "Mount Tomah")]
    [DataRow(-34.2, 151.0, "-34.20, 151.00")]
    public void PlaceLabel_Position_NamesTheSiteWithin10Km(double lat, double lon, string expected)
    {
        // Arrange

        // Act
        string label = Storage.PlaceLabel(new LatLon { Lat = lat, Lon = lon });

        // Assert
        Assert.AreEqual(expected, label);
    }
}
