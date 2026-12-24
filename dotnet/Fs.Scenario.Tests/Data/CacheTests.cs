// src/data/cache.test.ts. The IndexedDB cases are run on the file cache, its .NET replacement.
using System.Text.Json;
using Fs.Scenario.Data;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.DataLoading;

[TestClass]
[DoNotParallelize]
public class CacheTests
{
    private readonly List<string> folders = [];

    [TestCleanup]
    public void Reset()
    {
        Http.ResetHttpConfig();
        Cache.SetCacheFolder(null);
        foreach (string folder in folders)
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }

    private string Folder()
    {
        string folder = Kit.TempFolder();
        folders.Add(folder);
        return folder;
    }

    private IKV Store(string kind) => kind == "memory" ? Cache.CreateMemoryKV() : Cache.CreateFileKV(Folder());

    /// What:  a store returns what was put, lists keys by prefix, deletes and overwrites.
    /// Why:   stored tiles and packs are lost or mixed up.
    /// ELI18: The program keeps values by name. It reads back the same values.
    [TestMethod]
    [TestCategory("Cache")]
    [DataRow("memory")]
    [DataRow("file")]
    public async Task Store_PutGetKeysDel_BehaveAsADictionary(string kind)
    {
        // Arrange
        var kv = Store(kind);

        // Act
        var missing = await kv.Get<object>("missing");
        await kv.Put("b/2", new { n = 2 });
        await kv.Put("a/1", new float[] { 1.5f, 2.5f });
        await kv.Put("b/1", new byte[] { 7 });
        var document = await kv.Get<JsonElement>("b/2");
        var floats = await kv.Get<float[]>("a/1");
        var bytes = await kv.Get<byte[]>("b/1");
        floats![0] = 99;
        var again = await kv.Get<float[]>("a/1");
        var all = await kv.Keys();
        var under = await kv.Keys("b/");
        await kv.Del("b/1");
        await kv.Del("never-existed");
        var after = await kv.Keys("b/");
        await kv.Put("b/2", "overwritten");

        // Assert
        Assert.IsNull(missing);
        Assert.AreEqual(2, document.GetProperty("n").GetInt32());
        CollectionAssert.AreEqual(new byte[] { 7 }, bytes);
        CollectionAssert.AreEqual(new float[] { 1.5f, 2.5f }, again, "a stored value is a copy");
        CollectionAssert.AreEqual(new[] { "a/1", "b/1", "b/2" }, all);
        CollectionAssert.AreEqual(new[] { "b/1", "b/2" }, under);
        CollectionAssert.AreEqual(new[] { "b/2" }, after);
        Assert.AreEqual("overwritten", await kv.Get<string>("b/2"));
    }

    /// What:  a second store on the same folder reads what the first one wrote.
    /// Why:   the offline data is gone after a restart.
    /// ELI18: The values stay on the disk when the program stops.
    [TestMethod]
    [TestCategory("Cache")]
    public async Task FileStore_SecondInstance_ReadsTheSameValues()
    {
        // Arrange
        string folder = Folder();
        await Cache.CreateFileKV(folder).Put("b/2", "kept");

        // Act
        var value = await Cache.CreateFileKV(folder).Get<string>("b/2");

        // Assert
        Assert.AreEqual("kept", value);
    }

    /// What:  a folder that cannot be made gives a memory cache that works.
    /// Why:   one bad folder stops every download.
    /// ELI18: When the disk can not be used, the program keeps the values in memory.
    [TestMethod]
    [TestCategory("Cache")]
    public async Task FileStore_UnusableFolder_DegradesToMemory()
    {
        // Arrange
        string file = Path.Combine(Folder(), "taken");
        await File.WriteAllTextAsync(file, "x");
        var kv = Cache.CreateFileKV(file);

        // Act
        await kv.Put("k", "v");

        // Assert
        Assert.AreEqual("v", await kv.Get<string>("k"));
    }

    /// What:  the shared cache is one instance, in memory until the application gives a folder.
    /// Why:   each caller has its own cache and nothing is shared.
    /// ELI18: All parts of the program use the same store.
    [TestMethod]
    [TestCategory("Cache")]
    public async Task OpenCache_BeforeAndAfterAFolder_IsOneSharedInstance()
    {
        // Arrange
        Cache.SetCacheFolder(null);
        var memory = Cache.OpenCache();
        await memory.Put("shared", "1");
        string folder = Folder();

        // Act
        var sameMemory = Cache.OpenCache();
        Cache.SetCacheFolder(folder);
        var disk = Cache.OpenCache();
        await disk.Put("k", "v");

        // Assert
        Assert.AreSame(memory, sameMemory);
        Assert.AreNotSame(memory, disk);
        Assert.AreSame(disk, Cache.OpenCache());
        Assert.AreEqual("v", await Cache.CreateFileKV(folder).Get<string>("k"));
    }

    /// What:  clearing removes the keys of a prefix only.
    /// Why:   one clearing wipes all the stored data.
    /// ELI18: The program removes one group of values and keeps the others.
    [TestMethod]
    [TestCategory("Cache")]
    public async Task ClearCache_Prefix_RemovesThoseKeysOnly()
    {
        // Arrange
        var kv = Cache.CreateMemoryKV();
        foreach (string key in new[] { "t/1", "t/2", "u/1" }) await kv.Put(key, key);

        // Act
        int removed = await Cache.ClearCache("t/", kv);

        // Assert
        Assert.AreEqual(2, removed);
        CollectionAssert.AreEqual(new[] { "u/1" }, await kv.Keys());
    }

    private static readonly LatLon centre = new() { Lat = -33.715, Lon = 150.285 };

    private static AreaPack Pack(string id, double createdAt, double extent = 6000, Dictionary<string, object>? items = null) => new()
    {
        Id = id, Name = $"Pack {id}", Centre = centre, Extent = extent, CreatedAt = createdAt,
        Items = items ?? new()
        {
            ["elevation"] = new float[] { 100, 200, 300 },
            ["terrarium/13/7515/4911"] = new byte[] { 137, 80, 78, 71 },
            ["weather"] = new { hours = new[] { new { time = 0, temperature = 30 } } },
        },
    };

    /// What:  a saved pack is listed newest first and loads with its items.
    /// Why:   a downloaded area cannot be used offline.
    /// ELI18: The user saves an area. The program lists it and reads it back.
    [TestMethod]
    [TestCategory("Cache")]
    [DataRow("memory")]
    [DataRow("file")]
    public async Task SaveAreaPack_TwoPacks_ListsNewestFirstAndLoads(string kind)
    {
        // Arrange
        var kv = Store(kind);

        // Act
        var meta = await Cache.SaveAreaPack(Pack("p1", 1000), kv);
        await Cache.SaveAreaPack(Pack("p2", 2000), kv);
        var list = await Cache.ListAreaPacks(kv);
        var loaded = await Cache.LoadAreaPack("p1", kv);
        var weather = await Cache.LoadAreaPackItem<JsonElement>("p1", "weather", kv);

        // Assert
        CollectionAssert.AreEqual(new[] { "elevation", "terrarium/13/7515/4911", "weather" }, meta.ItemNames);
        Assert.IsGreaterThanOrEqualTo(12 + 4, meta.Bytes);
        CollectionAssert.AreEqual(new[] { "p2", "p1" }, list.Select(p => p.Id).ToArray());
        Assert.AreEqual("Pack p1", loaded!.Name);
        CollectionAssert.AreEqual(new float[] { 100, 200, 300 }, (float[])loaded.Items["elevation"]);
        Assert.AreEqual(80, ((byte[])loaded.Items["terrarium/13/7515/4911"])[1]);
        Assert.AreEqual(1, ((JsonElement)loaded.Items["weather"]).GetProperty("hours").GetArrayLength());
        Assert.AreEqual(30, weather.GetProperty("hours")[0].GetProperty("temperature").GetInt32());
    }

    /// What:  a deleted pack leaves no key behind, and a second delete says it did not exist.
    /// Why:   deleted areas keep their space on the disk.
    /// ELI18: The user removes an area. All its values go.
    [TestMethod]
    [TestCategory("Cache")]
    public async Task DeleteAreaPack_Existing_RemovesEveryKey()
    {
        // Arrange
        var kv = Cache.CreateMemoryKV();
        await Cache.SaveAreaPack(Pack("p1", 1000), kv);
        await Cache.SaveAreaPack(Pack("p2", 2000), kv);

        // Act
        bool first = await Cache.DeleteAreaPack("p1", kv);
        bool second = await Cache.DeleteAreaPack("p1", kv);

        // Assert
        Assert.AreEqual((true, false), (first, second));
        Assert.IsNull(await Cache.LoadAreaPack("p1", kv));
        Assert.IsFalse((await kv.Keys()).Any(k => k.Contains("/p1/") || k.EndsWith("/p1")));
        CollectionAssert.AreEqual(new[] { "p2" }, (await Cache.ListAreaPacks(kv)).Select(p => p.Id).ToArray());
    }

    /// What:  to save a pack again replaces all its items.
    /// Why:   old items of an area stay and are read.
    /// ELI18: A new save of the same area removes the old content.
    [TestMethod]
    [TestCategory("Cache")]
    public async Task SaveAreaPack_SameId_ReplacesTheItems()
    {
        // Arrange
        var kv = Cache.CreateMemoryKV();
        await Cache.SaveAreaPack(Pack("p", 1), kv);

        // Act
        await Cache.SaveAreaPack(Pack("p", 2, items: new() { ["only"] = new { x = 1 } }), kv);

        // Assert
        CollectionAssert.AreEqual(new[] { "only" }, (await Cache.LoadAreaPack("p", kv))!.Items.Keys.ToArray());
        CollectionAssert.AreEqual(new[] { "pack/item/p/only" }, await kv.Keys("pack/item/p/"));
    }

    private sealed class Node
    {
        public string Name { get; set; } = "n";
        public Node? Self { get; set; }
        public float[] Data { get; set; } = new float[1000];
    }

    /// What:  items with shared or cyclic references are saved and counted once.
    /// Why:   the size estimate overflows the stack.
    /// ELI18: An item can point to itself. The program still saves it.
    [TestMethod]
    [TestCategory("Cache")]
    public async Task SaveAreaPack_CyclicItem_IsSizedOnce()
    {
        // Arrange
        var node = new Node();
        node.Self = node;
        var items = new Dictionary<string, object> { ["graph"] = node, ["again"] = new { a = node.Data, b = node.Data } };

        // Act
        var meta = await Cache.SaveAreaPack(Pack("cyc", 1, items: items), Cache.CreateMemoryKV());

        // Assert
        Assert.IsGreaterThanOrEqualTo(4000, meta.Bytes);
        Assert.IsLessThan(9000, meta.Bytes);
    }

    /// What:  an id with a slash is refused.
    /// Why:   one pack can write into the keys of another.
    /// ELI18: Some names are not allowed for a saved area.
    [TestMethod]
    [TestCategory("Cache")]
    public async Task SaveAreaPack_IdWithSlash_IsRefused()
    {
        // Arrange
        var kv = Cache.CreateMemoryKV();

        // Act
        var error = await Kit.Throws<ArgumentException>(() => Cache.SaveAreaPack(Pack("a/b", 1), kv));

        // Assert
        StringAssert.Contains(error.Message, "Invalid area pack id");
    }

    /// What:  the packs that cover a square are found, smallest first.
    /// Why:   offline, the program says there is no data when there is.
    /// ELI18: The program finds the saved areas that contain the place.
    [TestMethod]
    [TestCategory("Cache")]
    public async Task FindAreaPacks_Square_GivesCoveringPacksSmallestFirst()
    {
        // Arrange
        var kv = Cache.CreateMemoryKV();
        await Cache.SaveAreaPack(Pack("big", 1, 20000), kv);
        await Cache.SaveAreaPack(Pack("small", 2, 6000), kv);
        // 2 km east, a 4 km square reaches outside the 6 km pack.
        var east = new LatLon { Lat = centre.Lat, Lon = centre.Lon + 2000 / (111195 * Math.Cos((centre.Lat * Math.PI) / 180)) };

        // Act
        var here = await Cache.FindAreaPacks(centre, 4000, kv);
        var there = await Cache.FindAreaPacks(east, 4000, kv);

        // Assert
        CollectionAssert.AreEqual(new[] { "small", "big" }, here.Select(p => p.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "big" }, there.Select(p => p.Id).ToArray());
    }

    /// What:  a square fits in a pack of the same size, not one metre larger.
    /// Why:   an area is called covered when its edge has no data.
    /// ELI18: The program checks that the place is fully inside the saved area.
    [TestMethod]
    [TestCategory("Cache")]
    [DataRow(6000.0, true)]
    [DataRow(6001.0, false)]
    public void AreaPackCovers_SameCentre_NeedsTheSizeToFit(double extent, bool covered)
    {
        // Arrange

        // Act
        bool covers = Cache.AreaPackCovers(centre, 6000, centre, extent);

        // Assert
        Assert.AreEqual(covered, covers);
    }

    private static readonly byte[] tile = [137, 80, 78, 71, 1, 2, 3];

    private static FakeHandler Use(FakeHandler handler)
    {
        Http.SetHttpConfig(c => { c.Handler = handler; c.RetryDelayMs = 1; });
        return handler;
    }

    /// What:  a stored tile is used without the network.
    /// Why:   every run downloads all the tiles again.
    /// ELI18: The program asks the server once and then reads from the store.
    [TestMethod]
    [TestCategory("Cache")]
    public async Task CachedFetchBinary_SecondCall_DoesNotTouchTheNetwork()
    {
        // Arrange
        var kv = Cache.CreateMemoryKV();
        var handler = Use(FakeHandler.Script(Reply.Bytes(tile)));

        // Act
        var first = await Cache.CachedFetchBinary("https://example.org/t.png", "tile/1", new CachedFetchOptions { Kv = kv });
        var second = await Cache.CachedFetchBinary("https://example.org/t.png", "tile/1", new CachedFetchOptions { Kv = kv });

        // Assert
        CollectionAssert.AreEqual(tile, first);
        CollectionAssert.AreEqual(tile, second);
        Assert.HasCount(1, handler.Calls);
    }

    /// What:  a copy older than the age limit is fetched again.
    /// Why:   old data is served for ever.
    /// ELI18: A copy that is too old is replaced.
    [TestMethod]
    [TestCategory("Cache")]
    public async Task CachedFetch_CopyTooOld_Refetches()
    {
        // Arrange
        var kv = Cache.CreateMemoryKV();
        Use(FakeHandler.Script(Reply.Bytes(tile)));
        await Cache.CachedFetchBinary("https://example.org/t.png", "tile/2", new CachedFetchOptions { Kv = kv });

        // Act
        var again = await Cache.CachedFetch<byte[]>("https://example.org/t.png", "tile/2", (_, _) => Task.FromResult(new byte[1]),
            new CachedFetchOptions { Kv = kv, MaxAgeMs = -1 });

        // Assert
        Assert.AreEqual((CacheOrigin.Network, 1), (again.From, again.Data.Length));
    }

    /// What:  JSON asks the network first and uses the stored copy when offline.
    /// Why:   the weather is old when online, or missing when offline.
    /// ELI18: With a network the program takes new data. Without one it takes the last copy.
    [TestMethod]
    [TestCategory("Cache")]
    public async Task CachedFetchJson_Offline_FallsBackToTheCopy()
    {
        // Arrange
        var kv = Cache.CreateMemoryKV();
        bool online = true;
        int version = 1;
        Use(FakeHandler.Of(_ => online ? Reply.Json(new { version = version++ })() : throw new HttpRequestException("fetch failed")));
        Task<JsonElement> Read() => Cache.CachedFetchJson<JsonElement>("https://example.org/w.json", "w", new CachedFetchOptions { Kv = kv });

        // Act
        var first = await Read();
        var second = await Read();
        online = false;
        var stale = await Cache.CachedFetch<JsonElement>("https://example.org/w.json", "w", Http.FetchJson<JsonElement>,
            new CachedFetchOptions { Kv = kv }, CachePolicy.NetworkFirst);

        // Assert
        Assert.AreEqual((1, 2), (first.GetProperty("version").GetInt32(), second.GetProperty("version").GetInt32()));
        Assert.AreEqual((CacheOrigin.Stale, 2), (stale.From, stale.Data.GetProperty("version").GetInt32()));
    }

    /// What:  offline with nothing stored throws the network error.
    /// Why:   empty data is used as if it were real.
    /// ELI18: With no network and no copy, the program says it failed.
    [TestMethod]
    [TestCategory("Cache")]
    public async Task CachedFetchBinary_OfflineWithoutCopy_ThrowsHttpError()
    {
        // Arrange
        Use(FakeHandler.Script(new HttpRequestException("fetch failed")));

        // Act
        var error = await Kit.Throws<HttpError>(() => Cache.CachedFetchBinary("https://example.org/x", "none", new CachedFetchOptions { Kv = Cache.CreateMemoryKV() }));

        // Assert
        Assert.IsTrue(error.Offline);
    }

    /// What:  an abort is not hidden by a stored copy.
    /// Why:   a cancelled work goes on with old data.
    /// ELI18: When the user stops the work, the program stops.
    [TestMethod]
    [TestCategory("Cache")]
    public async Task CachedFetchJson_Aborted_ThrowsDespiteACopy()
    {
        // Arrange
        var kv = Cache.CreateMemoryKV();
        await kv.Put("k", new CacheRecord<JsonElement> { T = 0, Url = "u", V = JsonSerializer.SerializeToElement(new { cached = true }) });

        // Act
        var error = await Kit.Throws<HttpError>(() => Cache.CachedFetchJson<JsonElement>("https://example.org/x", "k",
            new CachedFetchOptions { Kv = kv, Signal = new CancellationToken(true) }));

        // Assert
        Assert.AreEqual(HttpErrorKind.Aborted, error.Kind);
    }

    private sealed class FullStore : IKV
    {
        private readonly IKV inner = Cache.CreateMemoryKV();
        public Task<T?> Get<T>(string key) => inner.Get<T>(key);
        public Task Put(string key, object value) => Task.FromException(new IOException("disk full"));
        public Task Del(string key) => inner.Del(key);
        public Task<List<string>> Keys(string prefix = "") => inner.Keys(prefix);
        public Task<List<KVSize>?> Sizes(string prefix = "") => inner.Sizes(prefix);
    }

    /// What:  a write that fails does not fail the request.
    /// Why:   a full disk stops the loading of data that arrived well.
    /// ELI18: The program can not store the data but still uses it.
    [TestMethod]
    [TestCategory("Cache")]
    public async Task CachedFetchBinary_WriteFails_StillGivesTheData()
    {
        // Arrange
        Use(FakeHandler.Script(Reply.Bytes(tile)));

        // Act
        var bytes = await Cache.CachedFetchBinary("https://example.org/t.png", "x", new CachedFetchOptions { Kv = new FullStore() });

        // Assert
        Assert.AreEqual(tile.Length, bytes.Length);
    }
}
