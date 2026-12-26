// src/sim/cadence.test.ts: the display step, the solver step, the picture at the end of a run and the joining of
// pictures that come too fast.
using Fs.Explain;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using static Fs.Solver.Tests.SimRuns.Scenarios;

namespace Fs.Solver.Tests.SimRuns;

[TestClass]
public sealed class CadenceTests
{
    sealed class Collected
    {
        public readonly List<SimSnapshot> Snaps = [];
        public readonly List<double> Rewound = [];
        public SimulationHooks Hooks => new() { Snapshot = Snaps.Add, Rewound = t => Rewound.Add(t) };
        public double[] Times => Snaps.Select(s => s.Time).ToArray();
        public SimSnapshot At(double t) => Snaps.First(s => s.Time == t);
    }

    static Simulation Sim(ScenarioData scenario, Collected? c = null, TierRequest? tier = null, Func<double>? clock = null, double? minWall = null) =>
        new(scenario, new SimulationOptions { Hooks = c?.Hooks, Tier = tier, Clock = clock, MinSnapshotWallMs = minWall, ExplainFactory = InsightEngine.Create });

    static ScenarioData Scenario(double interval, double extent = 2400) =>
        Synthetic([PointIgnition("a", -300, 0, 0, 60)], extent, snapshotInterval: interval);

    static OrderedDictionary<string, uint> Parts(SimSnapshot s)
    {
        var parts = Hash.SnapshotPartHashes(s);
        parts.Remove("insights");
        return parts;
    }

    static void AssertParts(SimSnapshot expected, SimSnapshot actual, string what)
    {
        var e = Parts(expected);
        var a = Parts(actual);
        CollectionAssert.AreEqual(e.Keys.ToArray(), a.Keys.ToArray(), what);
        foreach (var (key, value) in e) Assert.AreEqual(value, a[key], $"{what} {key}");
    }

    static string[] Ids(IEnumerable<SimSnapshot> list) => list.SelectMany(s => s.Insights.Select(i => i.Id)).ToArray();

    static double[] Every(double step, double to) => Enumerable.Range(1, (int)(to / step)).Select(i => i * step).ToArray();

    /// <summary>
    /// What:  pictures land on every multiple of the display step, for 10, 30, 60 and 120 s.
    /// Why:   the time bar shows pictures at times the user did not ask for.
    /// ELI18: You choose the time between two pictures. The program keeps it.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    [DataRow(10)]
    [DataRow(30)]
    [DataRow(60)]
    [DataRow(120)]
    public void Advance_DisplayStep_GivesPicturesOnEveryMultiple(int step)
    {
        // Arrange
        var c = new Collected();
        Simulation sim = Sim(Scenario(step), c);

        // Act
        sim.Advance(600);

        // Assert
        CollectionAssert.AreEqual(Every(step, 600), c.Times);
    }

    /// <summary>
    /// What:  the 3-D tier honours a 30 s display step with steps of 12 s at most that land on the marks.
    /// Why:   the standard tier misses the marks and no picture comes.
    /// ELI18: The detailed air model also keeps the time between two pictures.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_StandardTier_LandsOnTheDisplayStep()
    {
        // Arrange
        var c = new Collected();
        Simulation sim = Sim(Scenario(30, 1500), c, TierRequest.Standard);

        // Act
        sim.Advance(180);

        // Assert
        CollectionAssert.AreEqual(Every(30, 180), c.Times);
        Assert.IsGreaterThanOrEqualTo(18, sim.Perf().Steps);
    }

    /// <summary>
    /// What:  a new display step applies from the next multiple without a rewind, and a rewind keeps it.
    /// Why:   a change of the menu runs the fire again, or a rewind brings the old step back.
    /// ELI18: A new time between pictures works from now on.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void SetOption_SnapshotInterval_AppliesFromTheNextMultipleWithoutRewind()
    {
        // Arrange
        var c = new Collected();
        Simulation sim = Sim(Scenario(300), c);
        sim.Advance(700);
        double[] before = c.Times;

        // Act
        sim.SetOption(SimOptionKey.SnapshotInterval, 60);
        int rewinds = c.Rewound.Count;
        sim.Advance(1030);
        double[] live = c.Times;
        sim.SetOption(SimOptionKey.SnapshotInterval, 300);
        sim.Advance(1900);
        double last = c.Snaps[^1].Time;
        c.Snaps.Clear();
        sim.Rewind(900);
        sim.Advance(2200);

        // Assert
        CollectionAssert.AreEqual(new double[] { 300, 600 }, before);
        Assert.AreEqual(0, rewinds);
        CollectionAssert.AreEqual(new double[] { 300, 600, 720, 780, 840, 900, 960, 1020 }, live);
        Assert.AreEqual(1800, last);
        CollectionAssert.AreEqual(new double[] { 1200, 1500, 1800, 2100 }, c.Times);
        Assert.AreEqual(300, sim.SnapshotInterval);
    }

    /// <summary>
    /// What:  the state at 600 s is the same bits for a display step of 300 s and of 60 s.
    /// Why:   what the screen shows would change the fire.
    /// ELI18: Looking more often does not change the fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_LongerDisplayStep_GivesTheSameTrajectory()
    {
        // Arrange
        var a = new Collected();
        var b = new Collected();

        // Act
        Sim(Scenario(300), a).Advance(600);
        Sim(Scenario(60), b).Advance(600);

        // Assert
        var pa = Parts(a.At(600));
        var pb = Parts(b.At(600));
        foreach (var (key, value) in pa)
            if (key != "layers" && key != "layers.landing") Assert.AreEqual(value, pb[key], key);
        float[] la = a.At(600).Layers!["landing"];
        float[] lb = b.At(600).Layers!["landing"];
        for (int k = 0; k < la.Length; k++)
            Assert.IsLessThanOrEqualTo(1e-4 * Math.Max(1e-6, Math.Abs((double)la[k])) + 1e-9, Math.Abs((double)la[k] - lb[k]));
    }

    static bool SameFire(SimSnapshot a, SimSnapshot b)
    {
        var pa = Parts(a);
        var pb = Parts(b);
        return new[] { "fire.arrivalTime", "fire.ros", "fire.intensity", "moisture", "atmosphere", "embers" }
            .All(k => pa.TryGetValue(k, out uint x) == pb.TryGetValue(k, out uint y) && x == y);
    }

    static SimSnapshot FireAt(TierRequest tier, double interval, double until)
    {
        var c = new Collected();
        Sim(Scenario(interval, 1500), c, tier).Advance(until);
        return c.At(until);
    }

    /// <summary>
    /// What:  on the fast tier, pictures every 10, 30, 60 and 120 s give the identical fire.
    /// Why:   the choice of the pictures would change the fire of the simple model.
    /// ELI18: With the simple air model, the time between pictures changes nothing.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_FastTierAnyDisplayStep_GivesTheSameFire()
    {
        // Arrange
        SimSnapshot reference = FireAt(TierRequest.Fast, 60, 600);

        foreach (double step in new double[] { 10, 30, 120 })
        {
            // Act
            SimSnapshot s = FireAt(TierRequest.Fast, step, 600);

            // Assert
            Assert.IsTrue(SameFire(reference, s), $"display step {step} s");
        }
    }

    /// <summary>
    /// What:  on the 3-D tier a whole number of minutes keeps the same fire and 30 s gives another run.
    /// Why:   the hints of the settings would become wrong without notice.
    /// ELI18: With the detailed air model, a picture every 30 s changes the time steps.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_StandardTierDisplayStep_KeepsTheFireOnlyForWholeMinutes()
    {
        // Arrange
        SimSnapshot reference = FireAt(TierRequest.Standard, 60, 600);

        // Act
        bool minutes = SameFire(reference, FireAt(TierRequest.Standard, 120, 600));
        bool half = SameFire(reference, FireAt(TierRequest.Standard, 30, 600));

        // Assert
        Assert.IsTrue(minutes, "display step 120 s");
        Assert.IsFalse(half, "display step 30 s");
    }

    /// <summary>
    /// What:  the largest solver step is a timed record: it caps the steps from now on and a rewind replays it.
    /// Why:   a rewind would give another fire than the first run.
    /// ELI18: You can make the time steps smaller. The program remembers when you did it.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void SetOption_MaxStep_CapsTheStepsAndReplaysAfterRewind()
    {
        // Arrange
        var c = new Collected();
        Simulation sim = Sim(Scenario(60), c);
        var other = new Collected();

        // Act
        sim.Advance(600);
        int plain = sim.Perf().Steps;
        sim.SetOption(SimOptionKey.MaxStepS, 2);
        sim.Advance(660);
        int capped = sim.Perf().Steps;
        sim.SetOption(SimOptionKey.MaxStepS, 0);
        sim.Advance(900);
        int free = sim.Perf().Steps;
        var first = c.Snaps.ToDictionary(s => s.Time);
        c.Snaps.Clear();
        sim.Rewind(800);
        sim.Advance(900);
        Sim(Scenario(60), other).Advance(900);

        // Assert
        Assert.AreEqual(60, plain);
        Assert.AreEqual(90, capped);
        Assert.AreEqual(114, free);
        CollectionAssert.AreEqual(new double[] { 840, 900 }, c.Times);
        foreach (SimSnapshot s in c.Snaps) AssertParts(first[s.Time], s, $"t={s.Time}");
        Assert.AreNotEqual(Parts(first[900])["fire.arrivalTime"], Parts(other.At(900))["fire.arrivalTime"]);
    }

    /// <summary>
    /// What:  the solver step is never under 1 s, and a display step under the automatic step limits it.
    /// Why:   a very small value from the menu would stop the program.
    /// ELI18: The smallest time step is one second.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_VerySmallSteps_HoldsTheFloorAndTheDisplayStep()
    {
        // Arrange
        Simulation sim = Sim(Scenario(60));
        sim.SetOption(SimOptionKey.MaxStepS, 0.25);
        Simulation small = Sim(Scenario(5));

        // Act
        sim.Advance(60);
        small.Advance(60);

        // Assert
        Assert.AreEqual(60, sim.Perf().Steps);
        Assert.AreEqual(12, small.Perf().Steps);
    }

    /// <summary>
    /// What:  the picture at the end of a run is at the time reached, once, and not where one exists already.
    /// Why:   the screen shows an older time than the run reached, or the same picture twice.
    /// ELI18: When the run stops, you see exactly the time where it stopped.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void EmitRunEnd_BetweenDisplaySteps_GivesOnePictureOfTheTimeReached()
    {
        // Arrange
        var c = new Collected();
        Simulation sim = Sim(Scenario(60), c);
        sim.Advance(125);
        double[] before = c.Times;

        // Act
        bool emitted = sim.EmitRunEnd();
        double[] after = c.Times;
        double stats = c.Snaps[^1].Stats.Time;
        bool again = sim.EmitRunEnd();
        sim.Advance(180);
        bool onCadence = sim.EmitRunEnd();

        // Assert
        Assert.AreEqual(180, sim.Time);
        CollectionAssert.AreEqual(new double[] { 60, 120 }, before);
        Assert.IsTrue(emitted);
        CollectionAssert.AreEqual(new double[] { 60, 120, 130 }, after);
        Assert.AreEqual(130, stats);
        Assert.IsFalse(again);
        CollectionAssert.AreEqual(new double[] { 60, 120, 130, 180 }, c.Times);
        Assert.IsFalse(onCadence);
    }

    /// <summary>
    /// What:  a run cut into pieces gives the same later pictures and every insight once, in the same order.
    /// Why:   the fire would depend on when the user pressed pause.
    /// ELI18: Stopping and starting does not change the fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_RunInPieces_GivesTheSamePicturesAndInsights()
    {
        // Arrange
        var straight = new Collected();
        Sim(Scenario(60), straight).Advance(900);
        var chunked = new Collected();
        Simulation sim = Sim(Scenario(60), chunked);

        // Act
        foreach (double until in new double[] { 95, 121, 333, 337, 512, 900 })
        {
            sim.Advance(until);
            sim.EmitRunEnd();
        }

        // Assert
        SimSnapshot[] cadence = chunked.Snaps.Where(s => s.Time % 60 == 0).ToArray();
        CollectionAssert.AreEqual(straight.Times, cadence.Select(s => s.Time).ToArray());
        foreach (SimSnapshot s in cadence) AssertParts(straight.At(s.Time), s, $"t={s.Time}");
        Assert.IsTrue(chunked.Snaps.Any(s => s.Time % 60 != 0));
        CollectionAssert.AreEqual(Ids(straight.Snaps), Ids(chunked.Snaps));
    }

    /// <summary>
    /// What:  reading the ember overlays for extra pictures leaves the final state the same bits.
    /// Why:   each look at the embers would change them.
    /// ELI18: Reading the ember map does not change it.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Snapshot_ExtraPictures_DoNotChangeTheState()
    {
        // Arrange
        Simulation a = Sim(Scenario(60));
        a.Advance(900);
        Simulation b = new(Scenario(60), new SimulationOptions { Hooks = new SimulationHooks { Snapshot = _ => { } }, ExplainFactory = InsightEngine.Create });

        // Act
        foreach (double until in new double[] { 130, 250, 470, 610, 900 })
        {
            b.Advance(until);
            b.EmitRunEnd();
        }

        // Assert
        AssertParts(a.Snapshot(), b.Snapshot(), "final");
    }

    /// <summary>
    /// What:  no picture during the silent replay after a rewind, and pictures again after it.
    /// Why:   the screen receives again pictures that it has, or waits for ever.
    /// ELI18: After going back, the program repeats quietly up to the point it had.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Rewind_ThenAdvance_IsSilentUntilTheReplayEnds()
    {
        // Arrange
        var c = new Collected();
        Simulation sim = Sim(Scenario(300), c);
        sim.Advance(1500);
        c.Snaps.Clear();

        // Act
        sim.Rewind(1000);
        sim.Advance(1000);
        int during = c.Snaps.Count;
        double reached = sim.Time;
        sim.Advance(1500);

        // Assert
        Assert.IsGreaterThanOrEqualTo(1000, reached);
        Assert.AreEqual(0, during);
        CollectionAssert.AreEqual(new double[] { 1200, 1500 }, c.Times);
    }

    /// <summary>
    /// What:  pictures that come too fast are left out, but not the first of each 300 s, the run end or an insight.
    /// Why:   a fast device floods the screen, or an insight is lost with a picture left out.
    /// ELI18: The program sends fewer pictures, and keeps the important parts.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_PicturesFasterThanTheLimit_JoinsThemAndLosesNothing()
    {
        // Arrange
        double wall = 0;
        var full = new Collected();
        Sim(Scenario(10), full).Advance(900);
        var c = new Collected();
        Simulation sim = Sim(Scenario(10), c, clock: () => wall += 1, minWall: 40);

        // Act
        sim.Advance(895);
        sim.EmitRunEnd();

        // Assert
        Assert.IsLessThan(full.Snaps.Count / 2, c.Snaps.Count);
        foreach (double t in new double[] { 10, 300, 600 }) CollectionAssert.Contains(c.Times, t);
        Assert.AreEqual(sim.Time, c.Times[^1]);
        foreach (SimSnapshot s in c.Snaps)
            if (full.Snaps.FirstOrDefault(q => q.Time == s.Time) is { } reference) AssertParts(reference, s, $"t={s.Time}");
        Assert.AreEqual(Ids(c.Snaps).Length, Ids(c.Snaps).Distinct().Count());
        CollectionAssert.AreEqual(Ids(full.Snaps), Ids(c.Snaps));
    }

    static async Task WaitFor(Func<bool> done)
    {
        for (int i = 0; i < 12_000 && !done(); i++) await Task.Delay(5);
        Assert.IsTrue(done(), "timeout");
    }

    sealed class Port : IHostPort
    {
        readonly List<FromWorker> _posted = [];
        public void Post(FromWorker msg)
        {
            lock (_posted) _posted.Add(msg);
        }
        public FromWorker[] Posted
        {
            get
            {
                lock (_posted) return [.. _posted];
            }
        }
        public double[] Times => Posted.OfType<FromWorker.Snapshot>().Select(m => m.SimSnapshot.Time).ToArray();
        public FromWorker.Status[] Statuses => Posted.OfType<FromWorker.Status>().ToArray();
    }

    /// <summary>
    /// What:  a finished run posts a picture of the exact time reached, and its status reports carry its target.
    /// Why:   the screen cannot tell the reports of its run from older ones.
    /// ELI18: Each message about progress says which run it is about.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task Handle_RunToATimeBetweenSteps_PostsThatTimeAndTheTarget()
    {
        // Arrange
        var port = new Port();
        var host = new SimHost(port, new SimHostOptions { Simulation = new SimulationOptions { MinSnapshotWallMs = 0, ExplainFactory = InsightEngine.Create } });
        host.Handle(new ToWorker.Init { Scenario = Scenario(60, 1500) });

        // Act
        host.Handle(new ToWorker.Run { Until = 125 });
        await WaitFor(() => port.Statuses is [.., { Running: false }] && port.Posted.Length > 3);
        double[] times = port.Times;
        FromWorker.Status[] statuses = port.Statuses;
        host.Dispose();

        // Assert
        CollectionAssert.AreEqual(new double[] { 0, 60, 120, 130 }, times);
        Assert.IsGreaterThan(1, statuses.Length);
        Assert.IsTrue(statuses.All(m => m.Until == 125));
        Assert.IsTrue(statuses[0].Running);
        Assert.IsFalse(statuses[^1].Running);
    }

    /// <summary>
    /// What:  a pause posts a picture of the time the run stopped at.
    /// Why:   after a pause the screen shows an older fire than the one in memory.
    /// ELI18: When you press pause, you see the fire as it is now.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task Handle_Pause_PostsAPictureOfTheTimeReached()
    {
        // Arrange
        var port = new Port();
        var host = new SimHost(port, new SimHostOptions { Simulation = new SimulationOptions { MinSnapshotWallMs = 0, ExplainFactory = InsightEngine.Create } });
        host.Handle(new ToWorker.Init { Scenario = Scenario(60, 1500) });

        // Act
        host.Handle(new ToWorker.Run { Until = 3000 });
        await Task.Delay(15);
        int before = port.Posted.Length;
        host.Handle(new ToWorker.Pause());
        await WaitFor(() => port.Posted.Length > before && port.Statuses is [.., { Running: false }]);
        double last = port.Times[^1];
        double reached = host.Simulation!.Time;
        host.Dispose();

        // Assert
        Assert.AreEqual(reached, last);
    }

    /// <summary>
    /// What:  the in-process controller ends a run to a time between steps with a picture of that time.
    /// Why:   the screen waits for a picture that never comes.
    /// ELI18: The screen gets the last picture of each run.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public async Task Run_LocalController_EndsWithThePictureOfTheTarget()
    {
        // Arrange
        var controller = new LocalSimController(new SimHostOptions { ChunkMs = 10, Simulation = new SimulationOptions { MinSnapshotWallMs = 0, ExplainFactory = InsightEngine.Create } });
        var times = new List<double>();
        controller.OnSnapshot(s =>
        {
            lock (times) times.Add(s.Time);
        });
        await controller.Init(Scenario(60, 1500));
        double[] Seen()
        {
            lock (times) return [.. times];
        }

        // Act
        controller.Run(200);
        await WaitFor(() => Seen().Contains(200));
        double[] got = Seen();
        controller.Dispose();

        // Assert
        CollectionAssert.AreEqual(new double[] { 0, 60, 120, 180, 200 }, got);
    }
}
