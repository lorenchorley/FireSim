// src/data/assets.test.ts and bundleManifest.test.ts. The test of the browser base heuristics (document, worker and
// Vite addresses) is not carried over: a .NET application gives its base.
using System.Text;
using System.Text.Json;
using Fs.Scenario.Data;

namespace Fs.Scenario.Tests.DataLoading;

[TestClass]
[DoNotParallelize]
public class AssetTests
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
        Assets.SetAssetLoader(null);
        Assets.SetAssetBase(null);
        Assets.SetNodePublicDir(null);
        BundleManifestExt.ClearBundleManifestCache();
    }

    /// What:  a bundled JSON file and a bundled image are read from the public folder.
    /// Why:   no demo site loads.
    /// ELI18: The program reads the files that come with it.
    [TestMethod]
    [TestCategory("Assets")]
    public async Task LoadAsset_BundledFiles_AreRead()
    {
        // Arrange

        // Act
        var manifest = await Assets.LoadAssetJson("demo/katoomba/manifest.json");
        var png = await Assets.LoadAsset("/demo/katoomba/canopy.png");

        // Assert
        Assert.AreEqual(("katoomba", 13), (manifest!.Value.GetProperty("id").GetString(), manifest.Value.GetProperty("zoom").GetInt32()));
        Assert.IsGreaterThan(0, manifest.Value.GetProperty("tiles").GetArrayLength());
        CollectionAssert.AreEqual("PNG"u8.ToArray(), png![1..4]);
    }

    /// What:  a missing file, a file that is not JSON and a path that leaves the folder give null.
    /// Why:   a missing file stops the loading, or any file of the computer can be read.
    /// ELI18: When there is no good file, the program says nothing is there.
    [TestMethod]
    [TestCategory("Assets")]
    [DataRow("demo/nowhere/manifest.json")]
    [DataRow("demo/katoomba/canopy.png")]
    [DataRow("../package.json")]
    public async Task LoadAssetJson_NoUsableFile_IsNull(string path)
    {
        // Arrange

        // Act
        var value = await Assets.LoadAssetJson(path);

        // Assert
        Assert.IsNull(value);
    }

    /// What:  a loader of the application replaces the file system.
    /// Why:   an application with its own storage cannot give its files.
    /// ELI18: The application can say how the files are read.
    [TestMethod]
    [TestCategory("Assets")]
    public async Task LoadAsset_CustomLoader_IsUsed()
    {
        // Arrange
        var seen = new List<string>();
        Assets.SetAssetLoader((path, _) =>
        {
            seen.Add(path);
            return Task.FromResult(path == "x.json" ? Encoding.UTF8.GetBytes("{\"ok\":true}") : null);
        });

        // Act
        var json = await Assets.LoadAssetJson("/x.json");
        var other = await Assets.LoadAsset("y.bin");

        // Assert
        Assert.IsTrue(json!.Value.GetProperty("ok").GetBoolean());
        Assert.IsNull(other);
        CollectionAssert.AreEqual(new[] { "x.json", "y.bin" }, seen);
    }

    /// What:  another public folder can be set.
    /// Why:   the application cannot choose where its data are.
    /// ELI18: The program can read its files from a different folder.
    [TestMethod]
    [TestCategory("Assets")]
    public async Task LoadAssetJson_OtherPublicFolder_ReadsThere()
    {
        // Arrange
        Assets.SetNodePublicDir(Path.Combine(Kit.Public, "demo"));

        // Act
        var manifest = await Assets.LoadAssetJson("grose/manifest.json");

        // Assert
        Assert.AreEqual("grose", manifest!.Value.GetProperty("id").GetString());
    }

    /// What:  a given base ends with a slash.
    /// Why:   asset addresses lose their last folder.
    /// ELI18: The program completes the address it was given.
    [TestMethod]
    [TestCategory("Assets")]
    [DataRow("https://app.example/firesim", "https://app.example/firesim/")]
    [DataRow(null, "/")]
    public void ResolveAssetBase_GivenOrNot_EndsWithASlash(string? given, string expected)
    {
        // Arrange
        Assets.SetAssetBase(given);

        // Act
        string resolved = Assets.ResolveAssetBase();

        // Assert
        Assert.AreEqual(expected, resolved);
    }

    /// What:  the manifest lists every demo and replay file with its real length.
    /// Why:   the storage screen shows wrong sizes and files are forgotten.
    /// ELI18: The list of files agrees with the files on the disk.
    [TestMethod]
    [TestCategory("Assets")]
    public async Task LoadBundleManifest_Repository_MatchesTheFiles()
    {
        // Arrange
        var demo = Path.Combine(Kit.Public, "demo");

        // Act
        var manifest = await BundleManifestExt.LoadBundleManifest();

        // Assert
        Assert.IsNotNull(manifest);
        foreach (var s in DemoSites.All)
        {
            var site = manifest.Sites[s.Id];
            var folder = Path.Combine(demo, s.Id);
            foreach (var (name, file) in site.Files)
            {
                if (name == "terrarium")
                {
                    var tiles = new DirectoryInfo(Path.Combine(folder, "terrarium")).GetFiles("*.png", SearchOption.AllDirectories);
                    Assert.AreEqual(((double)tiles.Sum(t => t.Length), (double?)tiles.Length), (file.Bytes, file.Count), $"{s.Id}/terrarium");
                }
                else Assert.AreEqual(new FileInfo(Path.Combine(folder, name)).Length, file.Bytes, $"{s.Id}/{name}");
            }
            Assert.AreEqual(site.Files.Values.Sum(f => f.Bytes), site.TotalBytes, s.Id);
            foreach (var file in Directory.EnumerateFiles(folder))
                Assert.IsTrue(site.Files.ContainsKey(Path.GetFileName(file)), $"{s.Id}/{Path.GetFileName(file)} missing from provenance.json");
        }
        foreach (var file in new DirectoryInfo(Path.Combine(Kit.Public, "replays")).GetFiles())
            Assert.AreEqual(file.Length, manifest.Replays.Files[file.Name].Bytes, file.Name);
        Assert.AreEqual(manifest.Sites.Values.Sum(s => s.TotalBytes) + manifest.Replays.TotalBytes, manifest.TotalBytes);
    }

    /// What:  capture dates and counts of the manifest agree with the data files.
    /// Why:   the screens show a date or a count that is not true.
    /// ELI18: The dates and numbers in the list are the same as in the files.
    [TestMethod]
    [TestCategory("Assets")]
    public async Task LoadBundleManifest_DatesAndCounts_MatchTheData()
    {
        // Arrange
        using var vegetation = JsonDocument.Parse(Kit.PublicFile("demo/katoomba/vegetation.geojson"));
        using var dem = JsonDocument.Parse(Kit.PublicFile("demo/katoomba/dem5m.json"));

        // Act
        var manifest = await BundleManifestExt.LoadBundleManifest();

        // Assert
        var png = BundleManifestExt.BundleFile(manifest, "katoomba", "dem5m.png")!;
        var context = BundleManifestExt.BundleFile(manifest, "katoomba", "context.json")!;
        StringAssert.Matches(png.CapturedOn, new System.Text.RegularExpressions.Regex(@"^\d{4}-\d{2}-\d{2}$"));
        Assert.AreEqual(((double?)2171, (double?)7368), (context.Roads, context.Homes));
        Assert.AreEqual(vegetation.RootElement.GetProperty("features").GetArrayLength(), BundleManifestExt.BundleFile(manifest, "katoomba", "vegetation.geojson")!.Features);
        Assert.AreEqual(png.CapturedOn, dem.RootElement.GetProperty("capturedOn").GetString());
        Assert.IsFalse(dem.RootElement.GetProperty("source").GetString()!.Contains("lidar", StringComparison.OrdinalIgnoreCase));
    }

    /// What:  a missing manifest is null and is read again later.
    /// Why:   one failure hides the manifest until restart, or raises an error.
    /// ELI18: With no list the program goes on. It looks again the next time.
    [TestMethod]
    [TestCategory("Assets")]
    public async Task LoadBundleManifest_MissingThenPresent_IsNotKeptAsNull()
    {
        // Arrange
        Assets.SetAssetLoader((_, _) => Task.FromResult<byte[]?>(null));

        // Act
        var missing = await BundleManifestExt.LoadBundleManifest();
        Assets.SetAssetLoader(null);
        var found = await BundleManifestExt.LoadBundleManifest();

        // Assert
        Assert.IsNull(missing);
        Assert.IsNotNull(found);
    }
}
