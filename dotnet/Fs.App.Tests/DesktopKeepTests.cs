// One demo site's files kept in memory. Carried over from src/ui/desktopKeep.test.ts (its worker-script tests have no
// counterpart: a .NET program has no worker script).
using System.Text;
using Fs.Scenario.Data;

namespace Fs.App.Tests;

[TestClass]
public sealed class DesktopKeepTests
{
    private static byte[] Bytes(int n, byte fill = 7) => Enumerable.Repeat(fill, n).ToArray();

    private static Dictionary<string, byte[]> Site(string site, int tile = 5000, int other = 1000)
    {
        var m = new Dictionary<string, byte[]> { [$"demo/{site}/manifest.json"] = Encoding.UTF8.GetBytes($"{{\"id\":\"{site}\",\"zoom\":13,\"tiles\":[[7514,4910],[7514,4911]]}}") };
        foreach (var f in DesktopKeep.SITE_FILES.Where(f => f != "manifest.json")) m[$"demo/{site}/{f}"] = Bytes(other);
        m[$"demo/{site}/terrarium/13/7514/4910.png"] = Bytes(tile, 1);
        m[$"demo/{site}/terrarium/13/7514/4911.png"] = Bytes(tile, 2);
        m[DesktopKeep.BUNDLE_FILE] = Bytes(16000);
        return m;
    }

    private static AssetLoader LoaderOf(Dictionary<string, byte[]> files, List<string>? asked = null) => (path, _) =>
    {
        lock (files) asked?.Add(path);
        return Task.FromResult(files.GetValueOrDefault(path));
    };

    /// <summary>
    /// What:  the manifest is read first, then the fixed files, the tiles it names and the bundle ledger.
    /// Why:   a build after the host died would miss a file.
    /// ELI18: The app keeps all the files of one demo site.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task KeepSiteFiles_Site_ReadsAllOfIt()
    {
        // Arrange
        var files = Site("katoomba");
        var asked = new List<string>();
        // Act
        var kept = await DesktopKeep.KeepSiteFiles("katoomba", LoaderOf(files, asked));
        // Assert
        Assert.AreEqual("demo/katoomba/manifest.json", asked[0]);
        CollectionAssert.AreEqual(files.Keys.Order().ToList(), kept.Files.Keys.Order().ToList());
        Assert.AreEqual(files.Values.Sum(b => (long)b.Length), kept.Bytes);
        Assert.IsTrue(kept.Complete && kept.Site == "katoomba");
    }

    /// <summary>
    /// What:  a file the site does not have is left out and the rest is kept.
    /// Why:   one missing file would lose all of them.
    /// ELI18: A missing file does not stop the others.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task KeepSiteFiles_MissingFile_KeepsTheRest()
    {
        // Arrange
        var files = Site("thredbo");
        files.Remove("demo/thredbo/fire-history.geojson");
        // Act
        var kept = await DesktopKeep.KeepSiteFiles("thredbo", LoaderOf(files));
        // Assert
        Assert.IsTrue(!kept.Files.ContainsKey("demo/thredbo/fire-history.geojson") && kept.Files.ContainsKey("demo/thredbo/dem5m.png") && kept.Complete);
    }

    /// <summary>
    /// What:  the reading stops at the limit of 8 MiB and says it is not complete.
    /// Why:   the app would fill its memory, or think it has all the files.
    /// ELI18: The app keeps a limited quantity of data.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task KeepSiteFiles_OverTheLimit_StopsAndSaysSo()
    {
        // Arrange
        var files = Site("grose", tile: 40_000);
        // Act
        var kept = await DesktopKeep.KeepSiteFiles("grose", LoaderOf(files), 50_000);
        // Assert
        Assert.IsTrue(kept.Bytes <= 50_000 && !kept.Complete);
        Assert.AreEqual(8L * 1024 * 1024, DesktopKeep.KEEP_LIMIT_BYTES);
    }

    /// <summary>
    /// What:  a manifest that is not JSON gives no tiles; the other files are kept.
    /// Why:   a damaged file would stop the keeping.
    /// ELI18: A bad file does not stop the app.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task KeepSiteFiles_BadManifest_KeepsNoTiles()
    {
        // Arrange
        var files = Site("tomah");
        files["demo/tomah/manifest.json"] = Bytes(10, 120);
        // Act
        var kept = await DesktopKeep.KeepSiteFiles("tomah", LoaderOf(files));
        // Assert
        Assert.IsFalse(kept.Files.Keys.Any(k => k.Contains("/terrarium/", StringComparison.Ordinal)));
    }

    /// <summary>
    /// What:  a loader that fails keeps nothing and does not throw.
    /// Why:   a help for a rare case would stop the app.
    /// ELI18: If the files cannot be read, the app goes on.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task KeepSiteFiles_FailingLoader_KeepsNothing()
    {
        // Arrange
        AssetLoader gone = (_, _) => Task.FromException<byte[]?>(new IOException("gone"));
        // Act
        var kept = await DesktopKeep.KeepSiteFiles("tomah", gone);
        // Assert
        Assert.IsEmpty(kept.Files);
    }

    /// <summary>
    /// What:  a cancelled reading stops and is not complete.
    /// Why:   files of a site no longer chosen would go on being read.
    /// ELI18: When you change the site, the app stops reading the old one.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public async Task KeepSiteFiles_Cancelled_KeepsNothing()
    {
        // Arrange
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        // Act
        var kept = await DesktopKeep.KeepSiteFiles("gospers", LoaderOf(Site("gospers")), DesktopKeep.KEEP_LIMIT_BYTES, stop.Token);
        // Assert
        Assert.IsTrue(kept.Files.Count == 0 && !kept.Complete);
    }

    /// <summary>
    /// What:  tile paths come only from a manifest that names a zoom and whole tile numbers.
    /// Why:   the app would ask for files that do not exist.
    /// ELI18: The app reads the list of map pieces only when it is correct.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("{\"zoom\":13,\"tiles\":[[1,2],[3,4]]}", "demo/a/terrarium/13/1/2.png|demo/a/terrarium/13/3/4.png")]
    [DataRow("{\"zoom\":13,\"tiles\":[[1,\"x\"],\"no\",[2.5,3]]}", "")]
    [DataRow("null", "")]
    [DataRow("{\"tiles\":[[1,2]]}", "")]
    public void TilePaths_Manifest_NamesItsTiles(string manifest, string expected)
    {
        // Arrange
        using var doc = System.Text.Json.JsonDocument.Parse(manifest);
        // Act
        var paths = DesktopKeep.TilePaths("a", doc.RootElement);
        // Assert
        Assert.AreEqual(expected, string.Join('|', paths));
    }

    /// <summary>
    /// What:  a kept file is served without the network, also with a leading slash; another goes to the network.
    /// Why:   the kept files would not be used after the host died.
    /// ELI18: The app uses the copy first.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    [DataRow("demo/katoomba/canopy.png", 1000, 0)]
    [DataRow("/demo/katoomba/canopy.png", 1000, 0)]
    [DataRow("demo/thredbo/canopy.png", 3, 1)]
    public async Task KeptLoader_Path_ReadsTheKeptFileFirst(string path, int length, int asks)
    {
        // Arrange
        var kept = await DesktopKeep.KeepSiteFiles("katoomba", LoaderOf(Site("katoomba")));
        var asked = new List<string>();
        var load = DesktopKeep.KeptLoader(kept, (p, _) =>
        {
            asked.Add(p);
            return Task.FromResult<byte[]?>(Bytes(3));
        });
        // Act
        var bytes = await load(path, default);
        // Assert
        Assert.AreEqual(length, bytes!.Length);
        Assert.HasCount(asks, asked);
    }

    /// <summary>
    /// What:  with nothing kept the loader is the fallback itself.
    /// Why:   every read would go through one more layer.
    /// ELI18: With no copy, the app reads as usual.
    /// </summary>
    [TestMethod]
    [TestCategory("Desktop")]
    public void KeptLoader_NothingKept_IsTheFallback()
    {
        // Arrange
        AssetLoader fallback = (_, _) => Task.FromResult<byte[]?>(null);
        // Act
        var load = DesktopKeep.KeptLoader(null, fallback);
        // Assert
        Assert.AreSame(fallback, load);
    }
}
