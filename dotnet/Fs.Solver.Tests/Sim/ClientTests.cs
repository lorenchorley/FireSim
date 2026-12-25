// src/sim/client.test.ts: the controllers over the host they share. The transfer lists of the TypeScript have no C#
// equivalent, and SimClient has a thread of its own in place of the fallback without a Worker.
using Fs.Explain;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using static Fs.Solver.Tests.SimRuns.Scenarios;

namespace Fs.Solver.Tests.SimRuns;

[TestClass]
public sealed class ClientTests
{
    sealed class Heard
    {
        public readonly List<SimSnapshot> Snaps = [];
        public readonly List<SimStatus> Status = [];
        public readonly List<double> Rewound = [];
        public readonly List<string> Errors = [];
        public readonly List<string> Order = [];
        readonly object _gate = new();

        public Heard(ProtocolController c)
        {
            c.OnReady(_ => Add(Order, "ready"));
            c.OnSnapshot(s =>
            {
                Add(Order, $"snap:{s.Time}");
                Add(Snaps, s);
            });
            c.OnStatus(s => Add(Status, s));
            c.OnRewound(t => Add(Rewound, t));
            c.OnError(m => Add(Errors, m));
        }

        void Add<T>(List<T> list, T value)
        {
            lock (_gate) list.Add(value);
        }

        public T Read<T>(Func<T> read)
        {
            lock (_gate) return read();
        }

        public void Clear<T>(List<T> list)
        {
            lock (_gate) list.Clear();
        }

        public async Task Until(Func<bool> met)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!Read(met))
            {
                Assert.IsLessThan(60_000, clock.ElapsedMilliseconds, "timeout");
                await Task.Delay(5);
            }
        }
    }

    static SimulationOptions Options(double? minSnapshotWallMs = null) => new() { ExplainFactory = InsightEngine.Create, MinSnapshotWallMs = minSnapshotWallMs };

    static ScenarioData Fire(double snapshotInterval = 60) => Synthetic([PointIgnition("a", -300, 0, 0, 60)], extent: 2400, snapshotInterval: snapshotInterval);

    /// <summary>
    /// What:  init gives ready and the picture of time 0, run streams pictures and status, explain answers, and a rewind
    ///        sends again only the pictures after its target.
    /// Why:   the screen waits for a message that never comes, or shows a picture twice.
    /// ELI18: The screen talks to the engine with messages. Each request gets its answer.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task LocalSimController_RunThenRewind_StreamsEachPictureOnce()
    {
        // Arrange
        // While the gate is shut the engine answers messages but makes no step: the order below does not depend on the machine.
        using var steps = new ManualResetEventSlim(true);
        using var c = new LocalSimController(new SimHostOptions
        {
            ChunkMs = 15,
            Simulation = Options(0),
            Schedule = step => ThreadPool.QueueUserWorkItem(_ => { steps.Wait(60_000); step(); }),
        });
        var heard = new Heard(c);
        await c.Init(Fire(300));
        await heard.Until(() => heard.Snaps.Count >= 1);
        CollectionAssert.AreEqual(new[] { "ready", "snap:0" }, heard.Read(() => heard.Order.Take(2).ToArray()));

        // Act
        c.Run(1500);
        await heard.Until(() => heard.Snaps.Any(s => s.Time == 1500) && heard.Status.Count > 0 && !heard.Status[^1].Running);
        double[] firstTimes = heard.Read(() => heard.Snaps.Select(s => s.Time).ToArray());
        CellExplanation ex = await c.Explain(-250, 0);
        string[] skip = ["stats.msPerSimMinute", "insights"];
        var first = heard.Read(() => heard.Snaps.ToDictionary(s => s.Time, s => (Hash: Hash.SnapshotHash(s, skip), s.Insights)));
        bool ran = heard.Read(() => heard.Status.Any(s => s.Running));
        heard.Clear(heard.Snaps);
        steps.Reset();
        c.Rewind(1000);
        await heard.Until(() => heard.Rewound.Count > 0);
        double[] rewound = heard.Read(() => heard.Rewound.ToArray());
        // The run is asked for before the silent replay ends: a replay that ends first gives a picture of its own (next test).
        heard.Clear(heard.Status);
        c.Run(1500);
        await heard.Until(() => heard.Status.Any(s => s.Running));
        steps.Set();
        await heard.Until(() => heard.Snaps.Any(s => s.Time == 1500));
        SimSnapshot[] again = heard.Read(() => heard.Snaps.ToArray());
        // An ignition in the past rewinds by itself.
        heard.Clear(heard.Rewound);
        Ignition late = PointIgnition("late", 600, 600, 900);
        late.Origin = IgnitionOrigin.Spot;
        c.Ignite(late);
        await heard.Until(() => heard.Rewound.Count > 0);

        // Assert
        CollectionAssert.AreEqual(new double[] { 0, 300, 600, 900, 1200, 1500 }, firstTimes);
        Assert.IsTrue(ran);
        Assert.IsNotEmpty(ex.Narrative);
        CollectionAssert.AreEqual(new double[] { 1000 }, rewound);
        CollectionAssert.AreEqual(new double[] { 1200, 1500 }, again.Select(s => s.Time).ToArray());
        foreach (SimSnapshot s in again)
        {
            Assert.AreEqual(first[s.Time].Hash, Hash.SnapshotHash(s, skip));
            CollectionAssert.AreEqual(first[s.Time].Insights.Where(i => i.Time > 1000).Select(i => i.Id).ToArray(), s.Insights.Select(i => i.Id).ToArray());
        }
        CollectionAssert.AreEqual(new double[] { 900 }, heard.Read(() => heard.Rewound.ToArray()));
        Assert.IsEmpty(heard.Errors);
    }

    /// <summary>
    /// What:  a rewind to a time between two pictures, with no run after it, ends with one picture of exactly that time.
    /// Why:   the screen that jumps back stays on an older picture than the time it shows.
    /// ELI18: You move the time back and you do not press Play. The engine sends one picture of the time that you chose.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task LocalSimController_RewindWithoutRun_EndsWithThePictureOfThatTime()
    {
        // Arrange
        using var c = new LocalSimController(new SimHostOptions { ChunkMs = 15, Simulation = Options(0) });
        var heard = new Heard(c);
        await c.Init(Fire(300));
        c.Run(600);
        await heard.Until(() => heard.Snaps.Any(s => s.Time == 600) && heard.Status.Count > 0 && !heard.Status[^1].Running);
        heard.Clear(heard.Snaps);

        // Act
        c.Rewind(400);
        await heard.Until(() => heard.Snaps.Count > 0);

        // Assert
        CollectionAssert.AreEqual(new double[] { 400 }, heard.Read(() => heard.Snaps.Select(s => s.Time).ToArray()));
        Assert.IsEmpty(heard.Errors);
    }

    /// <summary>
    /// What:  pause stops a run between two pieces, and a new run goes on.
    /// Why:   the pause button does nothing until the run ends.
    /// ELI18: The user stops the fire and starts it again.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task LocalSimController_Pause_StopsTheRunUntilTheNextRun()
    {
        // Arrange
        using var c = new LocalSimController(new SimHostOptions { ChunkMs = 5, Simulation = Options() });
        var heard = new Heard(c);
        await c.Init(Synthetic([PointIgnition("a", -300, 0)], extent: 2400));

        // Act
        c.Run(3600);
        await heard.Until(() => heard.Snaps.Any(s => s.Time >= 300));
        c.Pause();
        await heard.Until(() => heard.Status.Count > 0 && !heard.Status[^1].Running);
        double stopped = heard.Read(() => heard.Status[^1].Time);
        await Task.Delay(50);
        double later = heard.Read(() => heard.Status[^1].Time);
        c.Run(stopped + 600);
        await heard.Until(() => heard.Status[^1].Time >= stopped + 600 && !heard.Status[^1].Running);

        // Assert
        Assert.IsLessThan(3600, stopped);
        Assert.AreEqual(stopped, later);
    }

    /// <summary>
    /// What:  the default controller runs the host on its own thread and keeps the controller contract.
    /// Why:   the program's screen freezes during a run, or gets no picture.
    /// ELI18: The engine works apart from the screen.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task SimClient_Run_SendsPicturesFromItsOwnThread()
    {
        // Arrange
        using var c = new SimClient(new SimHostOptions { Simulation = Options() });
        var heard = new Heard(c);
        await c.Init(Synthetic([PointIgnition("a", -300, 0)], extent: 2400));

        // Act
        c.Run(600);
        await heard.Until(() => heard.Snaps.Any(s => s.Time == 600));
        c.SetQuality(QualityTier.Fast);
        c.SetOption(SimOptionKey.Coupling, 0.5);

        // Assert
        Assert.IsTrue(c.InWorker);
        Assert.IsGreaterThan(0, heard.Read(() => heard.Snaps[^1].Stats.BurntAreaHa));
    }

    /// <summary>
    /// What:  a scenario that cannot be built is said as one error event, and init fails with it.
    /// Why:   the screen waits for ever on a bad scenario.
    /// ELI18: If the data is wrong, the program says so.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task SimClient_BadScenario_ReportsOneErrorAndFailsInit()
    {
        // Arrange
        using var c = new SimClient(new SimHostOptions { Simulation = Options() });
        var heard = new Heard(c);
        ScenarioData bad = Synthetic();
        bad.Fuel = Synthetic(extent: 1500).Fuel;

        // Act
        InvalidOperationException error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => c.Init(bad));

        // Assert
        StringAssert.Contains(error.Message, "grid");
        Assert.HasCount(1, heard.Read(() => heard.Errors.ToArray()));
    }

    /// <summary>
    /// What:  the scenario is sent without the places context, and the caller's scenario keeps it.
    /// Why:   the link carries hundreds of kilobytes that the engine never reads, or the map loses its roads.
    /// ELI18: The engine does not need the names of places. The screen keeps them.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void WithoutContext_ScenarioWithPlaces_DropsThemFromACopyOnly()
    {
        // Arrange
        ScenarioData scenario = Synthetic(extent: 1500);
        ContextLayers context = Places.EmptyContext(new LatLon { Lat = -33.7, Lon = 150.3 });
        scenario.Context = context;
        ScenarioData bare = Synthetic(extent: 1500);

        // Act
        ScenarioData sent = LocalSimController.WithoutContext(scenario);
        ScenarioData unchanged = LocalSimController.WithoutContext(bare);

        // Assert
        Assert.IsNull(sent.Context);
        Assert.AreSame(scenario.Terrain, sent.Terrain);
        Assert.AreSame(scenario.Fuel, sent.Fuel);
        Assert.AreSame(scenario.Options, sent.Options);
        Assert.AreSame(context, scenario.Context);
        Assert.AreSame(bare, unchanged);
    }
}
