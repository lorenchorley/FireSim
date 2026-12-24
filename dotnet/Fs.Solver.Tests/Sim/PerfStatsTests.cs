// src/sim/perfStats.test.ts: the engine's timing statistics with a clock given by the test.
using System.Buffers.Binary;
using System.Text.RegularExpressions;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;

namespace Fs.Solver.Tests.SimRuns;

[TestClass]
public sealed class PerfStatsTests
{
    static EnginePerfInfo Report(PerfStats s, double nowMs, double stepStartMs = double.NaN) =>
        s.Report(new PerfReportInput { NowMs = nowMs, StepStartMs = stepStartMs, SpinUpWallS = 0, BurningCells = 0 });

    static PerfModuleShare Mod(EnginePerfInfo p, PerfModuleId id) => p.Modules.First(m => m.Id == id);

    /// <summary>n steps of wallMs busy time each, gapMs apart (idle), each advancing dtS; the wall time after the last.</summary>
    static double Run(PerfStats s, double from, int n, double wallMs, double dtS, double gapMs = 0)
    {
        double t = from;
        for (int i = 0; i < n; i++)
        {
            s.EndStep(t, t + wallMs, dtS, 0);
            t += wallMs + gapMs;
        }
        return t;
    }

    /// <summary>No number of a report is NaN, infinite or -0.</summary>
    static void AssertClean(EnginePerfInfo p)
    {
        var numbers = new List<double?>
        {
            p.Speed.S10, p.Speed.S60, p.Speed.Mean, p.Speed.Best10, p.Speed.Worst10, p.Step.NowS, p.Step.MinS, p.Step.MeanS, p.Step.MaxS,
            p.Step.MedianMs, p.Step.P95Ms, p.Step.MaxMs, p.Duty.S10, p.Duty.S60, p.Quality.MaxWindH, p.Quality.MaxWindV,
            p.Quality.ProjectionCorrections, p.Quality.SpinUpWallS, p.Quality.FireSubSteps, p.Quality.BurningCells, p.Reruns.RecomputedS,
        };
        numbers.AddRange(p.History);
        foreach (PerfModuleShare m in p.Modules) numbers.AddRange([m.Ms, m.Share, m.Share10]);
        foreach (double? v in numbers)
            if (v is double d) Assert.IsTrue(double.IsFinite(d) && !(d == 0 && double.IsNegative(d)), $"{d}");
    }

    /// <summary>
    /// What:  a new instance reports null for what is not measured yet, zero counters and no NaN.
    /// Why:   the statistics screen shows 0 or NaN for a value that nobody measured.
    /// ELI18: Before the fire runs, the statistics are empty, not zero.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_FreshInstance_HasNullsAndZeroCounters()
    {
        // Arrange
        var s = new PerfStats(() => 0);

        // Act
        EnginePerfInfo p = Report(s, 0);

        // Assert
        AssertClean(p);
        foreach (double? v in new[] { p.Speed.S10, p.Speed.S60, p.Speed.Mean, p.Speed.Best10, p.Speed.Worst10, p.Duty.S10, p.Duty.S60, p.Step.NowS, p.Step.MinS, p.Step.MeanS, p.Step.MaxS, p.Step.MedianMs, p.Step.P95Ms, p.Step.MaxMs })
            Assert.IsNull(v);
        Assert.IsEmpty(p.History);
        Assert.AreEqual(0, p.Step.Over100 + p.Step.Over250);
        CollectionAssert.AreEqual(PerfStats.PerfModuleIds.ToArray(), p.Modules.Select(m => m.Id).ToArray());
        foreach (PerfModuleShare m in p.Modules) Assert.IsTrue(m.Ms is null && m.Share is null && m.Share10 is null);
        Assert.IsNull(p.Quality.LimitedBy);
        Assert.IsTrue(p.Quality.MaxWindH is null && p.Quality.MaxWindV is null && p.Quality.ProjectionCorrections is null && p.Quality.FireSubSteps is null);
        Assert.AreEqual(0, p.Reruns.Rewinds + p.Reruns.TierSwitches + p.Reruns.Restores);
        Assert.AreEqual(0, p.Reruns.RecomputedS);
        Assert.IsEmpty(p.Events);
    }

    /// <summary>
    /// What:  steps that take 0 ms give no division by zero.
    /// Why:   a coarse clock of a device puts Infinity on the statistics screen.
    /// ELI18: A very fast step must not break the numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_FrozenClock_DividesByNoZero()
    {
        // Arrange
        var s = new PerfStats(() => 0);
        Run(s, 5000, 40, 0, 10);

        // Act
        EnginePerfInfo p = Report(s, 5000);

        // Assert
        AssertClean(p);
        Assert.IsNull(p.Speed.Mean);
        Assert.IsNull(p.Duty.S10);
        Assert.AreEqual(0, p.Step.MedianMs);
        foreach (PerfModuleShare m in p.Modules) Assert.IsNull(m.Share);
    }

    /// <summary>
    /// What:  the speed is simulated seconds per busy second.
    /// Why:   a pause of the user would look like a slow device.
    /// ELI18: Only the time of work counts, not the time of waiting.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_IdleTimeBetweenSteps_DoesNotLowerTheSpeed()
    {
        // Arrange
        var s = new PerfStats();
        double end = Run(s, 1000, 30, 500, 50, 500);

        // Act
        EnginePerfInfo p = Report(s, end);

        // Assert
        Assert.AreEqual(100, p.Speed.S10);
        Assert.AreEqual(100, p.Speed.S60);
        Assert.AreEqual(100, p.Speed.Mean);
        foreach (double v in new[] { p.Duty.S10!.Value, p.Duty.S60!.Value })
        {
            Assert.IsGreaterThan(0.47, v);
            Assert.IsLessThan(0.56, v);
        }
    }

    /// <summary>
    /// What:  the 10 s, 60 s and run speeds each cover their own window.
    /// Why:   a slowdown of the last seconds is hidden by the mean of the run.
    /// ELI18: One number is for the last 10 seconds, one for the last minute, one for all.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_SlowerWork_EachWindowFollowsItsOwnSpan()
    {
        // Arrange
        var s = new PerfStats();
        double t = Run(s, 0, 60, 500, 50, 500);
        t = Run(s, t, 60, 500, 10, 500);
        var half = new PerfStats();
        double u = Run(half, 0, 60, 500, 50, 500);

        // Act
        EnginePerfInfo p = Report(s, t);
        EnginePerfInfo q = Report(half, Run(half, u, 30, 500, 10, 500));

        // Assert
        Assert.AreEqual(20, p.Speed.S10);
        Assert.AreEqual(20, p.Speed.S60);
        Assert.AreEqual(60, p.Speed.Mean);
        Assert.AreEqual(20, q.Speed.S10);
        Assert.AreEqual(59.3, q.Speed.S60!.Value, 0.5); // bins 31 to 90: 29 s at 100x and 30 s at 20x
        Assert.AreEqual(73.3, q.Speed.Mean!.Value, 0.5);
    }

    /// <summary>
    /// What:  no speed before 100 ms of work; after a long idle time the run mean stays.
    /// Why:   one short step gives a wild first speed.
    /// ELI18: The program waits for enough work before it shows a speed.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_LittleWorkOrLongIdle_GivesNullWindowsAndKeepsTheMean()
    {
        // Arrange
        var early = new PerfStats();
        early.EndStep(1000, 1050, 10, 10);
        var s = new PerfStats();
        double end = Run(s, 2000, 20, 200, 20);

        // Act
        EnginePerfInfo first = Report(early, 1100);
        EnginePerfInfo flat = Report(s, end);
        EnginePerfInfo idle = Report(s, end + 40_000);

        // Assert
        Assert.IsTrue(first.Speed.S10 is null && first.Speed.S60 is null && first.Speed.Mean is null);
        Assert.AreEqual(100, flat.Speed.S10);
        Assert.IsGreaterThan(0.95, flat.Duty.S10!.Value);
        Assert.IsNull(idle.Speed.S10);
        Assert.AreEqual(100, idle.Speed.S60);
        Assert.AreEqual(100, idle.Speed.Mean);
        Assert.AreEqual(0, idle.Duty.S10);
        Assert.IsLessThan(0.15, idle.Duty.S60!.Value);
    }

    /// <summary>
    /// What:  the best and worst speeds are over windows of 10 s of work, one after another.
    /// Why:   one fast step would be shown as the best speed.
    /// ELI18: The best speed is the best over 10 seconds of work.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_WindowsOfTenBusySeconds_GiveBestAndWorst()
    {
        // Arrange
        var s = new PerfStats();
        double? none = Report(s, 0).Speed.Best10;
        double t = Run(s, 0, 20, 500, 100);
        PerfSpeed one = Report(s, t).Speed;
        t = Run(s, t, 20, 500, 10);
        t = Run(s, t, 20, 500, 400);
        t = Run(s, t, 19, 500, 1);

        // Act
        EnginePerfInfo p = Report(s, t);

        // Assert
        Assert.IsNull(none);
        Assert.AreEqual(200, one.Best10);
        Assert.AreEqual(200, one.Worst10);
        Assert.AreEqual(800, p.Speed.Best10);
        Assert.AreEqual(20, p.Speed.Worst10);
    }

    /// <summary>
    /// What:  one history sample per 30 s of work, 20 at most, the oldest first.
    /// Why:   the speed graph is in the wrong order or grows without end.
    /// ELI18: The graph keeps the last 20 points.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_LongRun_KeepsTwentyHistorySamplesOldestFirst()
    {
        // Arrange
        var s = new PerfStats();
        double t = 0;
        int none = Report(s, t).History.Length;
        for (int k = 1; k <= 7; k++) t = Run(s, t, 30, 1000, 10 * k);
        double?[] seven = Report(s, t).History;
        for (int k = 8; k <= 25; k++) t = Run(s, t, 30, 1000, 10 * k);

        // Act
        double?[] h = Report(s, t).History;

        // Assert
        Assert.AreEqual(0, none);
        CollectionAssert.AreEqual(new double?[] { 10, 20, 30, 40, 50, 60, 70 }, seven);
        CollectionAssert.AreEqual(Enumerable.Range(0, 20).Select(i => (double?)(10 * (i + 6))).ToArray(), h);
    }

    /// <summary>
    /// What:  the step now, smallest, mean and largest, and the median, 95th percentile and maximum of the last 128 steps.
    /// Why:   a wrong index of the ring shows numbers of steps long gone.
    /// ELI18: The statistics of the step length use the last 128 steps.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_ManySteps_GivesStepStatisticsOfTheRing()
    {
        // Arrange
        var s = new PerfStats();
        var walls = new List<double>();
        double t = 0;
        for (int i = 0; i < 300; i++)
        {
            double w = (i * 37) % 200 + 5;
            walls.Add(w);
            s.EndStep(t, t + w, i % 3 == 0 ? 12 : 6, 0);
            t += w;
        }

        // Act
        EnginePerfInfo p = Report(s, t);

        // Assert
        Assert.AreEqual(6, p.Step.NowS);
        Assert.AreEqual(6, p.Step.MinS);
        Assert.AreEqual(12, p.Step.MaxS);
        Assert.AreEqual(8, p.Step.MeanS);
        double[] last = walls.TakeLast(128).Order().ToArray();
        Assert.AreEqual((last[63] + last[64]) / 2, p.Step.MedianMs);
        Assert.AreEqual(last[(int)Math.Ceiling(0.95 * 128) - 1], p.Step.P95Ms);
        Assert.AreEqual(last[127], p.Step.MaxMs);
        Assert.AreEqual(walls.Count(w => w > 100), p.Step.Over100);
        Assert.AreEqual(0, p.Step.Over250);
    }

    /// <summary>
    /// What:  steps longer than 100 ms and than 250 ms are counted; exactly 100 is not over.
    /// Why:   the count of long steps is off by the boundary.
    /// ELI18: The program counts the slow steps.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_StepsAtTheLimits_CountsOnlyThoseOver()
    {
        // Arrange
        var s = new PerfStats();
        s.EndStep(0, 50, 10, 0);
        s.EndStep(50, 150, 10, 0);
        s.EndStep(150, 400, 10, 0);
        s.EndStep(400, 701, 10, 0);

        // Act
        EnginePerfInfo p = Report(s, 701);

        // Assert
        Assert.AreEqual(2, p.Step.Over100);
        Assert.AreEqual(1, p.Step.Over250);
        Assert.AreEqual(175, p.Step.MedianMs);
        Assert.AreEqual(301, p.Step.MaxMs);
    }

    /// <summary>
    /// What:  a worker that never waits reads a duty of 1, the step under way included.
    /// Why:   a busy device looks half idle.
    /// ELI18: A program that always works is 100 percent busy.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_BackToBackSteps_GivesADutyOfOne()
    {
        // Arrange
        var s = new PerfStats();
        double end = Run(s, 0, 60, 200, 10);

        // Act
        EnginePerfInfo p = Report(s, end + 150, end);

        // Assert
        Assert.AreEqual(1, p.Duty.S10);
        Assert.AreEqual(1, p.Duty.S60);
    }

    /// <summary>
    /// What:  the duty is the share of wall time at work, counts the step under way and falls when the worker waits.
    /// Why:   the duty stays at the last value while nothing runs.
    /// ELI18: The program counts its work time against all the time.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_WaitingWorker_GivesItsShareOfWork()
    {
        // Arrange
        var s = new PerfStats();
        double t = Run(s, 0, 40, 100, 10, 400);
        var half = new PerfStats();
        double u = Run(half, 0, 30, 200, 10, 300);

        // Act
        EnginePerfInfo p = Report(s, t);
        double later = Report(s, t + 5000).Duty.S10!.Value;
        double underWay = Report(half, u + 150, u).Duty.S10!.Value;
        double waiting = Report(half, u + 150).Duty.S10!.Value;

        // Assert
        Assert.IsGreaterThan(0.17, p.Duty.S10!.Value);
        Assert.IsLessThan(0.23, p.Duty.S10!.Value);
        Assert.IsLessThan(0.12, later);
        Assert.IsGreaterThan(waiting, underWay);
    }

    /// <summary>
    /// What:  the laps of a step go to their modules, what no lap covers goes to "other", and the shares sum to 1.
    /// Why:   the statistics blame the wrong part of the engine.
    /// ELI18: Each part of the work has a name. The parts together are the whole.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_Laps_GivesModuleSharesThatSumToOne()
    {
        // Arrange
        var s = new PerfStats();
        for (int i = 0; i < 4; i++)
        {
            s.AddLap("atmosphere", 60);
            s.AddLap("fireStep", 12);
            s.AddLap("firePrepare", 8);
            s.AddLap("surfaceWind", 6);
            s.AddLap("fireHeat", 4);
            s.AddLap("records", 2);
            s.AddLap("mystery lap", 3);
            s.EndStep(i * 200, i * 200 + 100, 10, 0);
        }

        // Act
        EnginePerfInfo p = Report(s, 800);

        // Assert
        void Is(PerfModuleId id, double ms, double share)
        {
            PerfModuleShare m = Mod(p, id);
            Assert.AreEqual(ms, m.Ms);
            Assert.AreEqual(share, m.Share);
            Assert.AreEqual(share, m.Share10);
        }
        Is(PerfModuleId.Air, 60, 0.6);
        Is(PerfModuleId.Fire, 20, 0.2);
        Is(PerfModuleId.Coupling, 10, 0.1);
        Assert.AreEqual(10, Mod(p, PerfModuleId.Other).Ms);
        Assert.AreEqual(0.1, Mod(p, PerfModuleId.Other).Share);
        Assert.AreEqual(0, Mod(p, PerfModuleId.Embers).Ms);
        Assert.AreEqual(1, p.Modules.Sum(m => m.Share!.Value), 1e-9);
        AssertClean(p);
    }

    /// <summary>
    /// What:  the share of the last 10 s differs from the share since the tier started when the work changed.
    /// Why:   the current cost of a part is hidden by the past.
    /// ELI18: The program shows what costs time now.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_ChangedWork_GivesARecentShareOfItsOwn()
    {
        // Arrange
        var s = new PerfStats();
        double t = 0;
        for (int i = 0; i < 40; i++)
        {
            s.AddLap(i < 30 ? "atmosphere" : "embers", 100);
            s.EndStep(t, t + 100, 10, 0);
            t += 1000;
        }

        // Act
        EnginePerfInfo p = Report(s, t);

        // Assert
        Assert.AreEqual(0.75, Mod(p, PerfModuleId.Air).Share);
        Assert.AreEqual(0.25, Mod(p, PerfModuleId.Embers).Share);
        Assert.AreEqual(0, Mod(p, PerfModuleId.Air).Share10);
        Assert.AreEqual(1, Mod(p, PerfModuleId.Embers).Share10);
    }

    /// <summary>
    /// What:  every lap of a step has a module, and the nested airAt lap is not one of them.
    /// Why:   a new lap counts as "other" and nobody sees it.
    /// ELI18: Each part of a step is in a group.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    [DataRow("records", PerfModuleId.Other)]
    [DataRow("stamps", PerfModuleId.Other)]
    [DataRow("weatherNight", PerfModuleId.Other)]
    [DataRow("solarMoisture", PerfModuleId.Moisture)]
    [DataRow("fireMasks", PerfModuleId.Fire)]
    [DataRow("surfaceWind", PerfModuleId.Coupling)]
    [DataRow("firePrepare", PerfModuleId.Fire)]
    [DataRow("fireStep", PerfModuleId.Fire)]
    [DataRow("fireHeat", PerfModuleId.Coupling)]
    [DataRow("atmosphere", PerfModuleId.Air)]
    [DataRow("embers", PerfModuleId.Embers)]
    [DataRow("fireMinute", PerfModuleId.Fire)]
    [DataRow("diagnostics", PerfModuleId.Detectors)]
    [DataRow("explain", PerfModuleId.Detectors)]
    [DataRow("snapshot", PerfModuleId.Picture)]
    [DataRow("checkpoint", PerfModuleId.Checkpoints)]
    public void LapModuleIndex_LapOfAStep_HasItsModule(string lap, PerfModuleId module)
    {
        // Arrange
        bool listed = PerfStats.PerfLapModule.ContainsKey(lap);

        // Act
        PerfModuleId got = PerfStats.PerfModuleIds[PerfStats.LapModuleIndex(lap)];

        // Assert
        Assert.IsTrue(listed);
        Assert.AreEqual(module, got);
        Assert.IsFalse(PerfStats.PerfLapModule.ContainsKey("airAt"));
        Assert.AreEqual(PerfModuleId.Other, PerfStats.PerfModuleIds[PerfStats.LapModuleIndex("no such lap")]);
    }

    /// <summary>
    /// What:  the shares of the air steps by what limited them, the largest winds, the corrections and the fire sub-steps.
    /// Why:   the statistics give a wrong reason for a short step.
    /// ELI18: The program says why the steps are short.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_AirStepsAndSubSteps_GivesTheStepQuality()
    {
        // Arrange
        var s = new PerfStats();
        double t = 0;
        int[] limits = [AirLimit.CflH, AirLimit.CflH, AirLimit.CflV, AirLimit.Cap];
        for (int i = 0; i < 4; i++)
        {
            s.NoteAirStep(limits[i], 8 + i, 0.5 * (i + 1), 1 + (i % 2));
            s.NoteFireSubSteps(i == 3 ? 0 : 4);
            s.EndStep(t, t + 100, 10, 0);
            t += 100;
        }

        // Act
        PerfStepQuality q = Report(s, t).Quality;
        PerfStepQuality withSpin = s.Report(new PerfReportInput { NowMs = t, StepStartMs = double.NaN, SpinUpWallS = 3.456, BurningCells = 1234.4 }).Quality;

        // Assert
        Assert.AreEqual(0.5, q.LimitedBy!.CflH);
        Assert.AreEqual(0.25, q.LimitedBy.CflV);
        Assert.AreEqual(0.25, q.LimitedBy.Cap);
        Assert.AreEqual(0, q.LimitedBy.User);
        Assert.AreEqual(11, q.MaxWindH);
        Assert.AreEqual(2, q.MaxWindV);
        Assert.AreEqual(1.5, q.ProjectionCorrections);
        Assert.AreEqual(3, q.FireSubSteps);
        Assert.AreEqual(3.46, withSpin.SpinUpWallS);
        Assert.AreEqual(1234, withSpin.BurningCells);
    }

    /// <summary>
    /// What:  a new tier starts the speed, step and module numbers again, and keeps the run counters and the events.
    /// Why:   the numbers of the old tier are mixed with the new one.
    /// ELI18: When the air model changes, the program counts from zero again.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void StartTier_AfterWork_KeepsOnlyRunCountersAndEvents()
    {
        // Arrange
        var s = new PerfStats(() => 1000);
        Run(s, 0, 100, 200, 10);
        s.NoteAirStep(AirLimit.CflH, 9, 1, 2);
        s.NoteRewind();
        s.NoteRestore();
        s.NoteTierSwitch();
        s.NoteRecomputed(120.4);
        s.Event(PerfEventKind.Tier, 5, "first");

        // Act
        s.StartTier();
        EnginePerfInfo p = Report(s, 40_000);
        s.Event(PerfEventKind.Tier, 6, "second");

        // Assert
        Assert.IsTrue(p.Speed.S10 is null && p.Speed.Mean is null && p.Speed.Best10 is null);
        Assert.IsEmpty(p.History);
        Assert.IsNull(p.Step.MedianMs);
        Assert.AreEqual(0, p.Step.Over100);
        Assert.IsNull(p.Quality.LimitedBy);
        Assert.IsNull(Mod(p, PerfModuleId.Air).Share);
        Assert.AreEqual(1, p.Reruns.Rewinds);
        Assert.AreEqual(120, p.Reruns.RecomputedS);
        Assert.AreEqual(1, p.Reruns.TierSwitches);
        Assert.AreEqual(1, p.Reruns.Restores);
        CollectionAssert.AreEqual(new[] { 1 }, p.Events.Select(e => e.Seq).ToArray());
        CollectionAssert.AreEqual(new[] { 2 }, Report(s, 40_000).Events.Select(e => e.Seq).ToArray());
    }

    /// <summary>
    /// What:  events are given once, with a number that grows, at most eight at a time, their text cut at 120.
    /// Why:   the screen repeats an event or receives a text without limit.
    /// ELI18: Each message of the engine comes one time.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Event_ManyEvents_AreDrainedOnceAtMostEight()
    {
        // Arrange
        double wall = 1_700_000_000_000;
        var s = new PerfStats(() => wall += 1000);
        for (int i = 1; i <= 3; i++) s.Event(PerfEventKind.Rewind, i * 10, $"event {i}");

        // Act
        PerfEvent[] a = Report(s, 0).Events;
        int again = Report(s, 0).Events.Length;
        for (int i = 4; i <= 15; i++) s.Event(PerfEventKind.Tier, i, $"event {i}");
        PerfEvent[] b = Report(s, 0).Events;
        s.Event(PerfEventKind.Restore, double.NaN, new string('x', 500));
        PerfEvent c = Report(s, 0).Events[0];

        // Assert
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, a.Select(e => e.Seq).ToArray());
        Assert.AreEqual(PerfEventKind.Rewind, a[0].Kind);
        Assert.AreEqual(10, a[0].SimS);
        Assert.AreEqual(1_700_000_001_000, a[0].WallMs);
        Assert.AreEqual("event 1", a[0].Text);
        Assert.AreEqual(0, again);
        Assert.HasCount(PerfStats.MaxPerfEvents, b);
        CollectionAssert.AreEqual(new[] { 8, 9, 10, 11, 12, 13, 14, 15 }, b.Select(e => e.Seq).ToArray());
        Assert.AreEqual(16, c.Seq);
        Assert.AreEqual(0, c.SimS);
        Assert.IsLessThanOrEqualTo(120, c.Text.Length);
    }

    /// <summary>
    /// What:  five steps over 250 ms close together make one event; a later burst makes another.
    /// Why:   every slow step makes a message, or none does.
    /// ELI18: The program says "the steps are slow" one time for each slow period.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void EndStep_BurstsOfLongSteps_MakeOneEventEach()
    {
        // Arrange
        var s = new PerfStats(() => 0);
        double t = 0;
        for (int i = 0; i < 4; i++)
        {
            s.EndStep(t, t + 300, 10, 100);
            t += 400;
        }
        int before = Report(s, t).Events.Length;

        // Act
        s.EndStep(t, t + 450, 10, 500);
        t += 500;
        s.EndStep(t, t + 300, 10, 510);
        t += 400;
        PerfEvent[] first = Report(s, t).Events;
        t += 30_000;
        for (int i = 0; i < 5; i++)
        {
            s.EndStep(t, t + 260, 10, 900);
            t += 300;
        }
        int later = Report(s, t).Events.Length;

        // Assert
        Assert.AreEqual(0, before);
        Assert.HasCount(1, first);
        Assert.AreEqual(PerfEventKind.LongSteps, first[0].Kind);
        Assert.AreEqual(500, first[0].SimS);
        Assert.IsTrue(Regex.IsMatch(first[0].Text, "5 steps.*250 ms.*450 ms"), first[0].Text);
        Assert.AreEqual(1, later);
        Assert.AreEqual(11, Report(s, t).Step.Over250);
    }

    static int JsonLength(object value) => (int)BinaryPrimitives.ReadUInt32LittleEndian(Codec.EncodeValue(value));

    /// <summary>Everything filled in after a long busy run, with the largest events the engine writes.</summary>
    static (PerfStats Stats, EnginePerfInfo Report) WorstCase()
    {
        var s = new PerfStats(() => 1_760_000_000_123);
        double t = 123_456_789;
        for (int i = 0; i < 7000; i++)
        {
            s.AddLap("atmosphere", 41.123456 + (i % 7));
            s.AddLap("fireStep", 7.31);
            s.AddLap("surfaceWind", 3.3);
            s.AddLap("embers", 2.2);
            s.AddLap("solarMoisture", 1.1);
            s.AddLap("diagnostics", 0.9);
            s.AddLap("snapshot", 4.4);
            s.AddLap("checkpoint", 0.7);
            s.NoteAirStep(i % 4, 31.37 + i / 1000.0, 7.77, 2 + (i % 3) / 3.0);
            s.NoteFireSubSteps(i % 5);
            s.EndStep(t, t + 61.73 + (i % 9) * 11.1, 11.43, i * 11.43);
            t += 1000 + ((i * 7) % 300);
        }
        for (int i = 0; i < 12; i++)
            s.Event(PerfEventKind.Restore, 123456 + i, "Rewound to 12 h 40 min: restored the checkpoint at 12 h 30 min and ran forward again.".PadRight(i % 2 != 0 ? 90 : 120, '.'));
        return (s, s.Report(new PerfReportInput { NowMs = t, StepStartMs = t - 30, SpinUpWallS = 12.34, BurningCells = 123456 }));
    }

    /// <summary>
    /// What:  the full report stays under 2 KB as text.
    /// Why:   every picture carries it over the link.
    /// ELI18: The statistics must stay small.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_WorstCase_StaysUnderTwoKilobytes()
    {
        // Arrange
        var (_, p) = WorstCase();

        // Act
        int bytes = JsonLength(p);

        // Assert
        AssertClean(p);
        Assert.HasCount(20, p.History);
        Assert.IsGreaterThanOrEqualTo(3, p.Events.Length);
        Assert.IsLessThan(2048, bytes);
    }

    /// <summary>
    /// What:  events that do not fit one report wait for the next, in order, and none of the eight kept is lost.
    /// Why:   an event is dropped because the report was full.
    /// ELI18: A message that does not fit comes in the next report.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Report_MoreEventsThanFit_SendsTheRestLater()
    {
        // Arrange
        var (s, first) = WorstCase();

        // Act
        PerfEvent[] second = s.Report(new PerfReportInput { NowMs = 1, StepStartMs = double.NaN, SpinUpWallS = 0, BurningCells = 0 }).Events;
        PerfEvent[] third = s.Report(new PerfReportInput { NowMs = 1, StepStartMs = double.NaN, SpinUpWallS = 0, BurningCells = 0 }).Events;

        // Assert
        CollectionAssert.AreEqual(new[] { 5, 6, 7, 8, 9, 10, 11, 12 }, first.Events.Concat(second).Concat(third).Select(e => e.Seq).ToArray());
        Assert.IsLessThan(8, first.Events.Length);
        foreach (PerfEvent[] part in new[] { first.Events, second, third }) Assert.IsLessThan(900, JsonLength(part));
    }

    /// <summary>
    /// What:  the statistics hold less than 16 KB.
    /// Why:   the statistics of a long run would use the memory of the device.
    /// ELI18: The statistics stay small.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void RetainedBytes_FreshInstance_IsUnderSixteenKilobytes()
    {
        // Arrange
        var s = new PerfStats();

        // Act
        double bytes = s.RetainedBytes();

        // Assert
        Assert.IsLessThan(16 * 1024, bytes);
    }
}
