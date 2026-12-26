// src/sim/host.spinUp.test.ts, host.status.test.ts and the part of host.fireWind.test.ts that has a meaning without
// buffer transfer.
using Fs.Explain;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using static Fs.Solver.Tests.SimRuns.Scenarios;

namespace Fs.Solver.Tests.SimRuns;

[TestClass]
public sealed class HostTests
{
    sealed class Port : IHostPort
    {
        public readonly List<FromWorker> Posted = [];
        public void Post(FromWorker msg)
        {
            lock (Posted) Posted.Add(msg);
        }
        public SimSnapshot[] Pictures
        {
            get
            {
                lock (Posted) return [.. Posted.OfType<FromWorker.Snapshot>().Select(m => m.SimSnapshot)];
            }
        }
        public FromWorker.Status LastStatus
        {
            get
            {
                lock (Posted) return Posted.OfType<FromWorker.Status>().Last();
            }
        }
    }

    /// <summary>A clock that stands still, so that each air step measures 0 ms and Auto keeps the 3-D air.</summary>
    static double Still() => 1000;

    static SimulationOptions Options() => new() { MinSnapshotWallMs = 0, ExplainFactory = InsightEngine.Create };

    static ScenarioData Scenario(TierRequest tier)
    {
        ScenarioData s = Synthetic([PointIgnition("a", -300, 0, 0, 60)], extent: 1500);
        s.Duration = 3600;
        s.Options.Tier = tier;
        return s;
    }

    /// <summary>A host that is built and left alone, or run to <paramref name="until"/>, its loop driven by hand.</summary>
    static SimSnapshot[] Build(TierRequest tier, double until = 0)
    {
        var port = new Port();
        var pending = new Queue<Action>();
        var host = new SimHost(port, new SimHostOptions { Schedule = pending.Enqueue, Clock = Still, Simulation = Options() });
        host.Handle(new ToWorker.Init { Scenario = Scenario(tier) });
        if (until > 0) host.Handle(new ToWorker.Run { Until = until });
        for (int guard = 0; pending.Count > 0 && guard < 100_000; guard++) pending.Dequeue()();
        host.Dispose();
        return port.Pictures;
    }

    /// <summary>
    /// What:  the reason for the tier in the newest picture of a run that was built and not played.
    /// Why:   the statistics would say "being timed" until Play is pressed, long after the time is known.
    /// ELI18: The app measures how fast the device is before the fire starts. The statistics must show the result.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Handle_InitWithoutPlay_PostsAPictureWithTheMeasuredAirStep()
    {
        // Arrange
        TierRequest tier = TierRequest.Auto;

        // Act
        SimSnapshot last = Build(tier)[^1];

        // Assert
        Assert.AreEqual(0, last.Time);
        Assert.AreEqual(TierCause.AutoTune, last.Engine!.TierCause);
        StringAssert.StartsWith(last.Engine.TierReason, "Detailed 3-D air: each air step takes about");
    }

    /// <summary>
    /// What:  the number of pictures of a run on the fast model, which has no spin-up, built and not played.
    /// Why:   the same picture would be made and sent twice for nothing.
    /// ELI18: The fast model needs no preparation. One picture is enough.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Handle_InitOnTheFastTier_PostsOnePicture()
    {
        // Arrange
        TierRequest tier = TierRequest.Fast;

        // Act
        SimSnapshot[] pictures = Build(tier);

        // Assert
        CollectionAssert.AreEqual(new double[] { 0 }, pictures.Select(s => s.Time).ToArray());
    }

    /// <summary>
    /// What:  the picture at 2 minutes of a run through the host, against the same run on the engine alone.
    /// Why:   the picture made after the spin-up could change the fire that comes after it.
    /// ELI18: To make a picture must not change the fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Handle_RunAfterTheSpinUpPicture_GivesTheResultOfTheEngineAlone()
    {
        // Arrange
        SimSnapshot? alone = null;
        SimulationOptions o = Options();
        o.Clock = Still;
        o.Hooks = new SimulationHooks { Snapshot = s => alone = s };
        o.MinSnapshotWallMs = null;
        var sim = new Simulation(Scenario(TierRequest.Auto), o);
        sim.SpinUp();
        sim.Advance(120);

        // Act
        SimSnapshot last = Build(TierRequest.Auto, 120)[^1];

        // Assert
        Assert.AreEqual(120, last.Time);
        Assert.AreEqual(Hash.SnapshotHash(alone!), Hash.SnapshotHash(last));
    }

    /// <summary>A run to 900 s, then a stale larger target, an ignition at 300 s (a replay) and an immediate pause.</summary>
    static (SimHost Host, Port Port) PausedReplay(Func<double> clock)
    {
        var port = new Port();
        var pending = new Queue<Action>();
        var host = new SimHost(port, new SimHostOptions { Schedule = pending.Enqueue, Clock = clock, Simulation = Options() });
        void Settle()
        {
            for (int guard = 0; pending.Count > 0 && guard < 100_000; guard++) pending.Dequeue()();
        }
        ScenarioData s = Synthetic([PointIgnition("a", -300, 0, 0, 60)], extent: 1500);
        s.Duration = 7200;
        host.Handle(new ToWorker.Init { Scenario = s });
        host.Handle(new ToWorker.Run { Until = 900 });
        Settle();
        Assert.IsGreaterThanOrEqualTo(900, host.Simulation!.Time);
        host.Handle(new ToWorker.Run { Until = 7200 });
        host.Handle(new ToWorker.Pause());
        Settle();
        host.Handle(new ToWorker.Ignite { Ignition = PointIgnition("b", 200, 100, 300) });
        host.Handle(new ToWorker.Pause());
        Settle();
        return (host, port);
    }

    /// <summary>
    /// What:  a replay that ends inside the time between two reports still gives a last report "not running".
    /// Why:   the screen shows "computing" for ever.
    /// ELI18: When the work ends, the program says that it ended.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Handle_ReplayEndingInsideTheThrottleWindow_ReportsNotRunning()
    {
        // Arrange
        double wall = 0;

        // Act
        (SimHost host, Port port) = PausedReplay(() => wall += 1);

        // Assert
        Assert.IsGreaterThanOrEqualTo(host.Simulation!.LogicalNow - 1e-6, host.Simulation.Time);
        Assert.IsFalse(port.LastStatus.Running);
        host.Dispose();
    }

    /// <summary>
    /// What:  a paused replay stops at the time the user had reached, not at the target of an earlier run.
    /// Why:   an edit in the past makes a paused fire run on by itself.
    /// ELI18: The user paused. A change in the past must not start the fire again.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Handle_PausedReplayWithAStaleTarget_StopsAtTheLogicalNow()
    {
        // Arrange
        Func<double> frozen = () => 1000;

        // Act
        (SimHost host, Port port) = PausedReplay(frozen);

        // Assert
        Simulation sim = host.Simulation!;
        Assert.AreEqual(300, sim.LogicalNow);
        Assert.IsGreaterThanOrEqualTo(300 - 1e-6, sim.Time);
        Assert.IsLessThan(400, sim.Time);
        Assert.IsFalse(port.LastStatus.Running);
        host.Dispose();
    }

    /// <summary>
    /// What:  each picture has wind arrays of its own, and a later run does not write into those of an earlier one.
    /// Why:   the history of the screen changes under its feet: nothing crosses a thread boundary by copy here.
    /// ELI18: An old picture must not change.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Handle_Runs_PostPicturesThatLaterStepsDoNotChange()
    {
        // Arrange
        var port = new Port();
        var pending = new Queue<Action>();
        var host = new SimHost(port, new SimHostOptions { Schedule = pending.Enqueue, Simulation = Options() });
        void Pump(double until)
        {
            host.Handle(new ToWorker.Run { Until = until });
            for (int guard = 0; pending.Count > 0 && guard < 100_000; guard++) pending.Dequeue()();
            Assert.IsGreaterThanOrEqualTo(until - 1e-6, host.Simulation!.Time);
        }
        host.Handle(new ToWorker.Init { Scenario = Synthetic([PointIgnition("a", -300, 0, 0, 60)], extent: 1500) });
        Pump(180);
        SimSnapshot[] sent = port.Pictures;
        short[] before = [.. sent[1].FireWind!.U];

        // Act
        Pump(300);

        // Assert
        Assert.IsGreaterThanOrEqualTo(3, sent.Length);
        Assert.AreNotSame(sent[1].FireWind!.U, sent[2].FireWind!.U);
        CollectionAssert.AreEqual(before, sent[1].FireWind!.U);
        host.Dispose();
    }
}
