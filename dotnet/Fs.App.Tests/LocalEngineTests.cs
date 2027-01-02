// The real builder and engine as the screens use them (LocalEngine.cs).
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Fs.App.Screens.Sim;
using Fs.Scenario.Data;

namespace Fs.App.Tests;

[TestClass]
public sealed class LocalEngineTests
{
    private static readonly double Start = new DateTimeOffset(2025, 12, 20, 3, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static ScenarioRequest Katoomba()
    {
        var options = SimOptions.Default();
        options.Tier = TierRequest.Fast;
        return new ScenarioRequest
        {
            Name = "Katoomba", Centre = new LatLon { Lat = -33.715, Lon = 150.285 }, Extent = 3000, DemoSiteId = "katoomba",
            Weather = new WeatherMode.Preset("hot-nw-sw-change", Start), Duration = 3600, Online = false, Options = options,
        };
    }

    private static Task<ScenarioData> Build()
    {
        Assets.SetNodePublicDir(Path.GetDirectoryName(Repo.Folder(Path.Combine("public", "demo"))));
        return new ScenarioBuilder().BuildScenario(Katoomba(), _ => { });
    }

    /// <summary>
    /// What:  the options that the builder receives from a request of Setup.
    /// Why:   the defaults of the screens would replace the air grid that the builder makes for the area and the detail level.
    /// ELI18: Setup chooses some options. The builder must choose the others.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public void ToBuild_OptionsOfSetup_LeavesTheAirGridToTheBuilder()
    {
        // Arrange
        var request = Katoomba();
        // Act
        var options = ScenarioBuilder.ToBuild(request).Options!;
        // Assert
        Assert.AreEqual((30.0, TierRequest.Fast, null, null, null), (options.FireCellSize, options.Tier, options.AtmosCellSize, options.AtmosLevels, options.Seed));
    }

    /// <summary>
    /// What:  ten minutes of a fire on the bundled ground of Katoomba, from the builder to the last picture.
    /// Why:   the application would show a map on which nothing burns.
    /// ELI18: The program builds a real place. It lights a fire there. The fire burns.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public async Task Run_FireOnABuiltScenario_Burns()
    {
        // Arrange
        var scenario = await Build();
        // Act
        var (_, last) = await Burn(scenario, 600);
        // Assert
        Assert.IsGreaterThan(1.2, last.Stats.BurntAreaHa); // more than the 60 m disc that was lit
    }

    /// <summary>
    /// What:  the cards after half an hour of a real fire, without those that the forecast gives before the start.
    /// Why:   an engine made without the explanations would burn, and no card about the fire would ever appear.
    /// ELI18: The fire burns for some time. The program must tell the user at least one thing about it.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public async Task Run_FireOnABuiltScenario_GivesACardAboutTheFire()
    {
        // Arrange
        var scenario = await Build();
        // Act
        var (forecast, last) = await Burn(scenario, 1800);
        // Assert
        Assert.IsNotEmpty(last.Insights.ExceptBy(forecast.Select(i => i.Id), i => i.Id));
    }

    /// <summary>
    /// What:  the layers of a run that starts while falling ash (H13) and drying leaves (H15) are switched on.
    /// Why:   the wish passes the engine and its host: one that forgets it gives a map without ash and no error.
    /// ELI18: The user wants to see the ash. The run must carry the ash to the map.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public async Task Run_LooksThatNeedFields_GivesTheirLayers()
    {
        // Arrange
        var scenario = await Build();
        // Act
        var (_, last) = await Burn(scenario, 600, new LookNeeds { Looks = ["h13", "h15"] });
        // Assert
        Assert.IsTrue(last.Layers!.ContainsKey("ash") && last.Layers.ContainsKey("leafBrown"), string.Join(",", last.Layers.Keys));
    }

    /// <summary>A fire on the plateau, run to a time: the cards of the forecast and the last picture.</summary>
    private static async Task<(Insight[] Forecast, SimSnapshot Last)> Burn(ScenarioData scenario, double until, LookNeeds? looks = null)
    {
        using var engine = new LocalEngine(looks: looks);
        var done = new TaskCompletionSource<SimSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.OnError(e => done.TrySetException(new InvalidOperationException(e)));
        engine.OnSnapshot(s =>
        {
            if (s.Time >= until) done.TrySetResult(s);
        });
        var forecast = await engine.Init(scenario);
        engine.Ignite(new Ignition { Id = "a", Kind = IgnitionKind.Point, Points = [(-500, 300)], Time = 0, Radius = 60, Origin = IgnitionOrigin.Observed });
        engine.Run(until);
        return (forecast, await done.Task.WaitAsync(TimeSpan.FromMinutes(2)));
    }

    /// <summary>
    /// What:  the working memory of a run whose engine reports the fast detail, against one that reports the standard detail.
    /// Why:   the Data sets screen would show the memory of the detail that was asked, not of the one that runs.
    /// ELI18: A simple simulation needs less memory. The screen must show the memory of the simulation that runs.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public async Task WorkingMemoryOf_FastEngine_IsLessThanStandard()
    {
        // Arrange
        var scenario = await Build();
        // Act
        var fast = SimRunReport.WorkingMemoryOf(scenario, QualityTier.Fast, "medium")!;
        var standard = SimRunReport.WorkingMemoryOf(scenario, QualityTier.Standard, "medium")!;
        // Assert
        Assert.IsLessThan(standard.WorkerBytes, fast.WorkerBytes);
    }

    /// <summary>
    /// What:  an engine that is closed while it starts a scenario.
    /// Why:   the screen would stand still until the start is over.
    /// ELI18: The user leaves the page. The page does not wait for the simulation.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public async Task Dispose_WhileTheScenarioStarts_ReturnsAtOnce()
    {
        // Arrange
        var scenario = await Build();
        var engine = new LocalEngine();
        var ready = engine.Init(scenario);
        await Task.Delay(20);
        // Act
        var watch = Stopwatch.StartNew();
        engine.Dispose();
        var took = watch.ElapsedMilliseconds;
        // Assert
        Assert.IsLessThan(50, took);
        await Assert.ThrowsAsync<InvalidOperationException>(() => ready.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    /// <summary>
    /// What:  the memory of a simulation that the user left.
    /// Why:   each new simulation would come on top of the last one, and a phone closes an application that grows.
    /// ELI18: The user leaves the simulation. A moment later the application gives the memory back.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public async Task Dispose_OfTheOnlySimulation_GivesItsMemoryBack()
    {
        // Arrange
        var givenBack = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var engine = new LocalEngine(1, new PictureMemory(() => 0, () => { }, givenBack.SetResult));

        // Act
        engine.Dispose();

        // Assert
        await givenBack.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }

    /// <summary>
    /// What:  the scenario and the engine of a simulation that was run and then left.
    /// Why:   a reference that stays, in a list or an event, would keep hundreds of MiB for the rest of the session.
    /// ELI18: The simulation is over. Nothing in the application holds it any more.
    /// </summary>
    [TestMethod]
    [TestCategory("Engine")]
    public async Task Dispose_AfterARun_LeavesNothingThatHoldsTheScenario()
    {
        // Arrange
        var scenario = await RunAndLeave();

        // Act
        for (var i = 0; i < 100 && scenario.IsAlive; i++)
        {
            await Task.Delay(50);
            GC.Collect();
        }

        // Assert
        Assert.IsFalse(scenario.IsAlive);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> RunAndLeave()
    {
        var scenario = await Build();
        await Burn(scenario, 60);
        return new WeakReference(scenario);
    }
}
