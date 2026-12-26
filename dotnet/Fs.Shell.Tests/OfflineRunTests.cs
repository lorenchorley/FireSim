// The second case of e2e/android.spec.ts as far as it goes without a phone: build Katoomba with no network from the files
// as they lie in the package, light a fire, get a card, ask why. The screens of that case are those of dotnet/e2e.
using Fs.Scenario.Data;

namespace Fs.Shell.Tests;

[TestClass]
public sealed class OfflineRunTests
{
    /// <summary>
    /// What:  a fire on the bundled ground of Katoomba, read through the loader of the package: it burns, a card comes,
    ///        and "why here" has an answer.
    /// Why:   the phone would have no demo data, and nothing else would say so before a user.
    /// ELI18: With no network, the program builds a real place. A fire burns. The program explains it.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public async Task Build_FromTheFilesOfThePackage_BurnsAndExplains()
    {
        // Arrange
        var package = Repo.Path("public");
        Assets.SetAssetLoader(BundledFiles.Loader(name => name.StartsWith(BundledFiles.FOLDER)
            && File.Exists(System.IO.Path.Combine(package, name[BundledFiles.FOLDER.Length..]))
                ? File.OpenRead(System.IO.Path.Combine(package, name[BundledFiles.FOLDER.Length..])) : null));
        var options = SimOptions.Default();
        options.Tier = TierRequest.Fast;
        var scenario = await new ScenarioBuilder().BuildScenario(new ScenarioRequest
        {
            Name = "Katoomba", Centre = new LatLon { Lat = -33.715, Lon = 150.285 }, Extent = 3000, DemoSiteId = "katoomba",
            Weather = new WeatherMode.Preset("hot-nw-sw-change", new DateTimeOffset(2025, 12, 20, 3, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds()),
            Duration = 3600, Online = false, Options = options,
        }, _ => { });
        using var engine = new LocalEngine();
        var done = new TaskCompletionSource<SimSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.OnError(e => done.TrySetException(new InvalidOperationException(e)));
        engine.OnSnapshot(s =>
        {
            if (s.Time >= 1800) done.TrySetResult(s);
        });
        // Act
        var forecast = await engine.Init(scenario);
        engine.Ignite(new Ignition { Id = "a", Kind = IgnitionKind.Point, Points = [(-500, 300)], Time = 0, Radius = 60, Origin = IgnitionOrigin.Observed });
        engine.Run(1800);
        var last = await done.Task.WaitAsync(TimeSpan.FromMinutes(3));
        var why = await engine.Explain(-500, 300);
        // Assert
        Assert.IsGreaterThan(1.2, last.Stats.BurntAreaHa);
        Assert.IsNotEmpty(last.Insights.ExceptBy(forecast.Select(i => i.Id), i => i.Id));
        Assert.IsNotNull(why);
    }

    /// <summary>
    /// What:  a path that leaves the folder of the data is refused before the package is opened.
    /// Why:   a name from a saved file could read another file of the application.
    /// ELI18: The program reads only the data folder.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public async Task Loader_PathThatLeavesTheFolder_IsNotOpened()
    {
        // Arrange
        var opened = false;
        var loader = BundledFiles.Loader(_ =>
        {
            opened = true;
            return new MemoryStream();
        });
        // Act
        var bytes = await loader("demo/../../x", default);
        // Assert
        Assert.AreEqual((null, false), (bytes, opened));
    }
}
