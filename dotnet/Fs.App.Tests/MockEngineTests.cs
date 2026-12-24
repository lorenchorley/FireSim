// Port of src/ui/mocks.test.ts to the demo engine. The ground is the synthetic escarpment, not the bundled Katoomba elevation.
namespace Fs.App.Tests;

[TestClass]
public sealed class MockEngineTests
{
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 1, 15, 0, 0, 0, TimeSpan.Zero));

    private static async Task<ScenarioData> Katoomba()
    {
        var start = Format.ZonedTime("2026-01-15", 11);
        var request = new ScenarioRequest
        {
            Name = "Katoomba",
            Centre = new LatLon { Lat = -33.715, Lon = 150.285 },
            Extent = 6000,
            DemoSiteId = "katoomba",
            Weather = new WeatherMode.Preset("hot-nw-sw-change", start),
            Duration = 6 * 3600,
        };
        return await new MockScenarioBuilder(Clock) { Pace = 0 }.BuildScenario(request, _ => { });
    }

    private static async Task<(MockSimController Sim, SimSnapshot Last, IReadOnlyList<Insight> Forecast, List<Insight> Cards)> RunSixHours()
    {
        var sim = new MockSimController();
        var cards = new List<Insight>();
        SimSnapshot? last = null;
        var done = new TaskCompletionSource();
        sim.OnSnapshot(s =>
        {
            last = s;
            cards.AddRange(s.Insights);
            if (s.Time >= 6 * 3600) done.TrySetResult();
        });
        var forecast = await sim.Init(await Katoomba());
        sim.Ignite(new Ignition { Id = "i1", Kind = IgnitionKind.Point, Points = [(-800, -600)], Time = 0, Origin = IgnitionOrigin.Observed, Radius = 60 });
        sim.Run(6 * 3600);
        await done.Task.WaitAsync(TimeSpan.FromSeconds(60));
        return (sim, last!, forecast, cards);
    }

    /// <summary>
    /// What:  the demo fire spreads about twice as fast for each 10 degrees of upslope.
    /// Why:   the demo would teach the wrong slope effect.
    /// ELI18: A fire goes faster up a hill. On 10 degrees it goes about two times faster.
    /// </summary>
    [TestMethod]
    [TestCategory("Demo engine")]
    [DataRow(0.0, 1.0, 0.01)]
    [DataRow(10.0, 2.0, 0.05)]
    [DataRow(-10.0, 0.67, 0.05)]
    public void SlopeFactor_Angle_FollowsTheDoublingRule(double degrees, double expected, double tolerance)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var factor = MockFire.SlopeFactor(degrees);

        // Assert
        Assert.AreEqual(expected, factor, tolerance);
    }

    /// <summary>
    /// What:  a bundled site's id leads the scenario id.
    /// Why:   statistics and saved runs could not tell the demo sites apart.
    /// ELI18: The name of a run starts with the name of the demo place.
    /// </summary>
    [TestMethod]
    [TestCategory("Demo engine")]
    [DataRow("katoomba", "katoomba-mock-100")]
    [DataRow(null, "mock-100")]
    public void ScenarioId_Site_LeadsTheId(string? site, string expected)
    {
        // Arrange and nothing else: the input is the row.

        // Act
        var id = MockScenarioBuilder.ScenarioId(site, 36 * 36);

        // Assert
        Assert.AreEqual(expected, id);
    }

    /// <summary>
    /// What:  a six-hour demo run burns more than 20 hectares.
    /// Why:   the screens would be tested on a fire that does not spread.
    /// ELI18: The demo fire must grow.
    /// </summary>
    [TestMethod]
    [TestCategory("Demo engine")]
    public async Task Run_SixHours_BurnsAnArea()
    {
        // Arrange
        // The demo day needs nothing more than the helper below sets up.

        // Act
        var (sim, last, _, _) = await RunSixHours();
        sim.Dispose();

        // Assert
        Assert.IsGreaterThan(20, last.Stats.BurntAreaHa);
    }

    /// <summary>
    /// What:  the preset day forecasts its wind change at the start of a run.
    /// Why:   the screens could not show the change card before the run.
    /// ELI18: The program warns about the change of wind before the fire starts.
    /// </summary>
    [TestMethod]
    [TestCategory("Demo engine")]
    public async Task Init_PresetWithAChange_ForecastsTheWindChange()
    {
        // Arrange
        using var sim = new MockSimController();
        var scenario = await Katoomba();

        // Act
        var forecast = await sim.Init(scenario);

        // Assert
        Assert.AreEqual(InsightKind.WindChange, forecast.FirstOrDefault()?.Kind);
    }

    /// <summary>
    /// What:  a run raises at least one danger card.
    /// Why:   the pause-on-danger path of the screens would never run.
    /// ELI18: The demo run shows a red warning card.
    /// </summary>
    [TestMethod]
    [TestCategory("Demo engine")]
    public async Task Run_SixHours_RaisesADangerCard()
    {
        // Arrange
        // The demo day needs nothing more than the helper below sets up.

        // Act
        var (sim, _, _, cards) = await RunSixHours();
        sim.Dispose();

        // Assert
        Assert.IsTrue(cards.Any(c => c.Severity == InsightSeverity.Danger));
    }

    /// <summary>
    /// What:  the explanation of a burnt point has a narrative and a finite arrival time.
    /// Why:   the "why" panel would be empty in the demo.
    /// ELI18: When you ask about a burnt place, the program says why it burned.
    /// </summary>
    [TestMethod]
    [TestCategory("Demo engine")]
    public async Task Explain_BurntPoint_TellsWhy()
    {
        // Arrange
        var (sim, _, _, _) = await RunSixHours();

        // Act
        var explanation = await sim.Explain(-800, -600);
        sim.Dispose();

        // Assert
        Assert.IsTrue(double.IsFinite(explanation.ArrivalTime) && explanation.Narrative.Length > 2);
    }
}
