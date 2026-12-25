// src/sim/windDirection.sim.test.ts: a change of the wind direction in the engine. A synthetic flat 3 km area with a
// westerly of 10 m/s and a fire west of the centre; the change turns the wind to come from the south at 600 s. The fire
// follows it; nothing before it moves; any way of saying the same change gives the same run; the speed and the rest of
// the weather stay those of the forecast; and the cards of a change of the user's.
using Fs.Explain;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using static Fs.Solver.Tests.SimRuns.Run;
using static Fs.Solver.Tests.SimRuns.Scenarios;

namespace Fs.Solver.Tests.SimRuns;

[TestClass]
[DoNotParallelize]
public sealed class WindDirectionSimTests
{
    const double T = 600;

    static WindDirectionEdit Turn(string id, double dir, double time, double? madeAt = null) => new() { Id = id, Dir = dir, Time = time, MadeAt = madeAt };

    static WindDirectionEdit South => Turn("w1", 180, T);

    static ScenarioData Flat(ScenarioEdit[]? edits = null, double extent = 3000, double duration = 3600, double windKmh = 36, double snapshotInterval = 60,
        TierRequest tier = TierRequest.Fast, Ignition[]? ignitions = null)
    {
        ScenarioData sc = Synthetic(ignitions ?? [PointIgnition("a", -600, 0, 0, 60)], extent, snapshotInterval, windKmh: windKmh, windFromDeg: 270, slopeDeg: 0,
            duration: duration, tier: tier);
        if (edits != null) sc.Edits = edits;
        return sc;
    }

    static ScenarioData Standard(params ScenarioEdit[] edits) => Flat(edits, extent: 1500, duration: 1800, tier: TierRequest.Standard);

    static SimulationOptions StandardTier() => new() { Tier = TierRequest.Standard };

    static readonly Lazy<Run> Base = new(() => To(Flat(), 1800));
    static readonly Lazy<Run> Turned = new(() => To(Flat([South]), 1800));

    static double Head(Run r, double t) => r.Stats(t).HeadDir;

    static double Dir(Run r, double t) => r.Stats(t).Weather.WindDir10;

    static double CentreDir(Run r, bool background)
    {
        SimStateView v = r.Sim.StateView();
        int k = Grid.CellAt(v.Terrain.Grid, 0, 0);
        return background ? Units.UvToWind(v.WindBgU[k], v.WindBgV[k]).Dir : Units.UvToWind(v.WindU[k], v.WindV[k]).Dir;
    }

    static double Off(double a, double b) => Math.Abs(Units.AngleDiffDeg(a, b));

    static void AssertHashesRepeat(Run r, IReadOnlyDictionary<double, uint> first, string label)
    {
        foreach (var (t, s) in r.Snaps) Assert.AreEqual(first[t], Hash.SnapshotHash(s), $"{label} t={t}");
    }

    static Dictionary<double, uint> Hashes(Run r) => r.Snaps.ToDictionary(s => s.Key, s => Hash.SnapshotHash(s.Value));

    /// <summary>
    /// What:  after the change the head of the fire turns from east to north and the burnt area is another one.
    /// Why:   the change moves the wind arrow and the fire ignores it.
    /// ELI18: When the wind turns, the fire turns.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Advance_WindTurnedSouth_TurnsTheHeadOfTheFire()
    {
        // Arrange
        Run b = Base.Value;

        // Act
        Run turned = Turned.Value;

        // Assert
        foreach (double t in new double[] { 300, 540, 600 }) Assert.AreEqual(Head(b, t), Head(turned, t), $"t={t}");
        Assert.IsLessThan(15, Off(Head(b, 1800), 106));
        Assert.IsLessThan(15, Off(Head(turned, 600), 106));
        Assert.IsLessThan(20, Off(Head(turned, 1800), 0));
        Assert.IsGreaterThan(20, Head(turned, 900));
        Assert.IsLessThan(100, Head(turned, 900));
        double a0 = b.Stats(1800).BurntAreaHa;
        Assert.IsGreaterThan(0.2, Math.Abs(turned.Stats(1800).BurntAreaHa - a0) / a0);
    }

    /// <summary>
    /// What:  the statistics carry the new direction, and the speed, temperature, humidity and danger of the forecast
    ///        are bit for bit those of the run without the change.
    /// Why:   a change of direction quietly changes the rest of the weather.
    /// ELI18: Only the direction of the wind changes.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Advance_WindTurnedSouth_KeepsTheRestOfTheForecast()
    {
        // Arrange
        Run b = Base.Value;

        // Act
        Run turned = Turned.Value;

        // Assert
        Assert.AreEqual(270, Dir(turned, 600), 1e-6);
        Assert.AreEqual(246.67, Dir(turned, 900), 0.05);
        Assert.AreEqual(203.33, Dir(turned, 1200), 0.05);
        Assert.AreEqual(180, Dir(turned, 1500), 1e-6);
        foreach (double t in Every(60, 1800))
        {
            WeatherHour x = b.Stats(t).Weather;
            WeatherHour y = turned.Stats(t).Weather;
            Assert.AreEqual(x.WindSpeed10, y.WindSpeed10, $"speed t={t}");
            Assert.AreEqual(x.Temperature, y.Temperature, $"temperature t={t}");
            Assert.AreEqual(x.RelativeHumidity, y.RelativeHumidity, $"humidity t={t}");
            Assert.AreEqual(b.Stats(t).Ffdi, turned.Stats(t).Ffdi, $"ffdi t={t}");
        }
    }

    /// <summary>
    /// What:  every snapshot up to the change is that of the run without it, and the next one is not.
    /// Why:   the change leaks into the past.
    /// ELI18: Before the wind turns, both fires are the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Advance_WindTurnedSouth_LeavesEverythingBeforeItBitForBit()
    {
        // Arrange
        Run b = Base.Value;

        // Act
        Run turned = Turned.Value;

        // Assert
        AssertSame(b, turned, Every(60, T), "before the change");
        Assert.IsGreaterThan(0, Parts(b.Snaps[660], turned.Snaps[660]).Length);
    }

    /// <summary>
    /// What:  a second run, a display step of 300 s, no statistics and a wild clock give the same snapshots.
    /// Why:   the picture depends on how fast the computer is or how often the screen asks.
    /// ELI18: The same fire must come out the same, however you watch it.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Advance_WindTurnedSouth_DoesNotDependOnStepStatisticsOrClock()
    {
        // Arrange
        Run turned = Turned.Value;
        int n = 0;
        double Wild() => n += 1 + ((n * 7919) % 13) * 17;

        // Act
        Run again = To(Flat([South]), 1800);
        Run five = To(Flat([South], snapshotInterval: 300), 1800);
        Run quiet = To(Flat([South]), 1800, new SimulationOptions { PerfStats = false });
        Run jitter = To(Flat([South]), 1800, new SimulationOptions { Clock = Wild });

        // Assert
        AssertSame(turned, again, Every(60, 1800), "second run");
        AssertSame(turned, five, Every(300, 1800, 300), "display step 300", Windowed);
        AssertSame(turned, quiet, Every(60, 1800), "no statistics");
        AssertSame(turned, jitter, Every(60, 1800), "wild clock");
    }

    /// <summary>
    /// What:  a change made after the run has passed its time rewinds to it and then equals a run that had it from the start.
    /// Why:   a change in the past gives a mix of the old and the new wind.
    /// ELI18: Change the wind in the past. The fire is made again from there.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Edit_ChangeInThePast_EqualsTheRunThatHadItFromTheStart()
    {
        // Arrange
        Run turned = Turned.Value;
        Run late = To(Flat(), 2400);
        Assert.IsEmpty(late.Rewound);
        late.Snaps.Clear();

        // Act
        late.Sim.Edit(South, T);
        double[] rewound = [.. late.Rewound];
        late.Sim.Advance(1800);

        // Assert
        CollectionAssert.AreEqual(new[] { T }, rewound);
        AssertSame(late, turned, Every(660, 1800), "edit in the past");
    }

    /// <summary>
    /// What:  a rewind to a checkpoint that holds the change, and one to before it, run again bit for bit.
    /// Why:   a checkpoint forgets that the wind had turned.
    /// ELI18: Go back in time. The wind is as it was then.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Rewind_AcrossTheChange_RunsAgainBitForBit()
    {
        // Arrange
        Run r = To(Flat([South]), 2400);
        Dictionary<double, uint> first = Hashes(r);

        // Act and Assert: 1900 is the checkpoint at 1800, which has applied the change; 900 the one at 0, which has not.
        foreach (double target in new double[] { 1900, 900 })
        {
            r.Snaps.Clear();
            r.Sim.Rewind(target);
            r.Sim.Advance(2400);
            Assert.IsGreaterThan(5, r.Snaps.Count, $"rewind {target}");
            AssertHashesRepeat(r, first, $"rewind {target}");
        }
    }

    /// <summary>
    /// What:  a change at the checkpoint boundary of 1800 s, added during the run, equals the run that had it.
    /// Why:   a change that falls on a checkpoint is applied twice or not at all.
    /// ELI18: A change exactly on a save point works like any other.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Edit_AtACheckpointBoundary_EqualsItsFreshRun()
    {
        // Arrange
        WindDirectionEdit at1800 = Turn("w2", 180, 1800);
        Run added = To(Flat(), 2400);

        // Act
        added.Sim.Edit(at1800, 1800);
        added.Snaps.Clear();
        added.Sim.Advance(2400);
        Run fresh = To(Flat([at1800]), 2400);

        // Assert
        AssertSame(added, fresh, Every(1860, 2400), "change at 1800");
        Assert.AreEqual(203.33, Dir(fresh, 2400), 0.05);
    }

    /// <summary>
    /// What:  a change at time 0 gives the same run whether the scenario holds it or it is added before the first step,
    ///        and it is not the run without it.
    /// Why:   a change at the start is lost in one of the two ways of giving it.
    /// ELI18: The wind can turn right at the start.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Edit_AtTimeZero_EqualsTheScenarioThatHoldsIt()
    {
        // Arrange
        Run held = To(Flat([Turn("z", 180, 0)]), 1200);
        Run edited = Start(Flat());

        // Act
        edited.Sim.Edit(Turn("z", 180, 0), 0);
        edited.Sim.Advance(1200);
        Run none = To(Flat(), 1200);

        // Assert
        AssertSame(held, edited, Every(60, 1200), "change at time 0");
        Assert.AreEqual(180, Dir(held, 1200), 1e-6);
        Assert.IsGreaterThan(0, Parts(none.Snaps[120], held.Snaps[120]).Length);
    }

    /// <summary>
    /// What:  a change at 541 s starts at the next whole minute.
    /// Why:   the result depends on the time step the engine happens to take.
    /// ELI18: A change starts on a full minute.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Advance_ChangeNotOnAWholeMinute_StartsOnTheNextOne()
    {
        // Arrange
        Run whole = To(Flat([Turn("w1", 180, 600)]), 1200);

        // Act
        Run odd = To(Flat([Turn("w1", 180, 541)]), 1200);

        // Assert
        AssertSame(odd, whole, Every(60, 1200), "rounded up to 600");
    }

    /// <summary>
    /// What:  removing a change that has been applied rewinds to its time and equals a run that never had it.
    /// Why:   the fire keeps the wind of a change the person took away.
    /// ELI18: Remove the change. The fire is as if you never made it.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void RemoveEdit_AppliedChange_EqualsTheRunWithoutIt()
    {
        // Arrange
        Run b = Base.Value;
        Run r = To(Flat([South]), 1800);
        r.Snaps.Clear();
        r.Rewound.Clear();

        // Act
        r.Sim.RemoveEdit("w1");
        double[] rewound = [.. r.Rewound];
        double now = r.Sim.LogicalNow;
        r.Sim.Advance(1800);

        // Assert
        CollectionAssert.AreEqual(new[] { T }, rewound);
        Assert.AreEqual(1800, now);
        CollectionAssert.AreEqual(Every(660, 1800), r.Snaps.Keys.ToArray());
        AssertSame(r, b, Every(660, 1800), "removed");
        Assert.AreEqual(270, Dir(r, 1800), 1e-6);
    }

    /// <summary>
    /// What:  removing a change that has not started only drops it: no rewind, and the run equals one without it.
    /// Why:   removing a future change costs a long re-run.
    /// ELI18: A change that did not start yet just goes away.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void RemoveEdit_ChangeNotStarted_DropsItWithoutARewind()
    {
        // Arrange
        Run b = Base.Value;
        Run r = To(Flat(), 600);
        r.Sim.Edit(Turn("later", 90, 1800), 1800);
        r.Rewound.Clear();

        // Act
        r.Sim.RemoveEdit("later");
        r.Sim.Advance(1800);

        // Assert
        Assert.IsEmpty(r.Rewound);
        AssertSame(r, b, Every(660, 1800), "dropped before it started");
    }

    /// <summary>
    /// What:  removing a change that a later checkpoint already holds restores the checkpoint from before the change.
    /// Why:   the fire is restored from a save that still has the removed wind in it.
    /// ELI18: The engine goes back far enough to forget the change.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void RemoveEdit_ChangeHeldByALaterCheckpoint_RestoresTheOneBefore()
    {
        // Arrange
        Run r = To(Flat([Turn("a", 180, 1200)]), 2400);
        r.Snaps.Clear();
        r.Rewound.Clear();

        // Act
        r.Sim.RemoveEdit("a");
        double[] rewound = [.. r.Rewound];
        r.Sim.Advance(2400);
        Run never = To(Flat(), 2400);

        // Assert
        CollectionAssert.AreEqual(new double[] { 1200 }, rewound);
        AssertSame(r, never, Every(1260, 2400), "removed after a checkpoint");
    }

    /// <summary>
    /// What:  removing an unknown id leaves the applied change in place.
    /// Why:   a wrong id silently removes another change.
    /// ELI18: Removing something that is not there does nothing.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void RemoveEdit_UnknownId_ChangesNothing()
    {
        // Arrange
        Run r = To(Flat([South]), 1200);

        // Act
        r.Sim.RemoveEdit("nobody");
        r.Sim.Advance(1800);

        // Assert
        Assert.AreEqual(180, Dir(r, 1800), 1e-6);
    }

    /// <summary>
    /// What:  with two changes the second cuts the first, and the direction ends where the second says.
    /// Why:   two changes add up or the first one wins.
    /// ELI18: The last change decides the wind.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Advance_TwoChanges_EndWhereTheLastOneSays()
    {
        // Arrange
        ScenarioData sc = Flat([Turn("a", 180, 600), Turn("b", 90, 900)]);

        // Act
        Run r = To(sc, 1800);

        // Assert
        Assert.AreEqual(246.67, Dir(r, 900), 0.05);
        Assert.AreEqual(90, Dir(r, 1800), 1e-6);
        Assert.IsLessThan(30, Off(Head(r, 1800), 270));
    }

    static ScenarioData Swung(ScenarioEdit[] edits, double extent = 3000, double windKmh = 36, Ignition[]? ignitions = null)
    {
        // The forecast swings from 270 to 200 degrees at 40 km/h from its 4 h stamp: the card comes 3 h ahead, from 3600 s on.
        ScenarioData sc = Flat(edits, extent: extent, duration: 7200, windKmh: windKmh, ignitions: ignitions);
        foreach (WeatherHour h in sc.Weather.Hours)
        {
            if (h.Time < sc.StartTime + 3.2 * 3.6e6) continue;
            h.WindDir10 = 200;
            h.WindSpeed10 = 40 / 3.6;
        }
        return sc;
    }

    static string[] KeysAfter(Run r, double after) => [.. r.Snaps.Values.Where(s => s.Time > after).SelectMany(s => s.Insights.Select(i => i.Key ?? ""))];

    /// <summary>
    /// What:  a swing of the forecast that a change replaces raises none of the forecast's cards; without the change it does.
    /// Why:   the app warns about a wind shift that the person has replaced.
    /// ELI18: If you set your own wind, the forecast wind warning stops.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Advance_ForecastSwingReplacedByAChange_RaisesNoForecastCard()
    {
        // Arrange
        ScenarioData plain = Swung([]);
        ScenarioData replacedByUser = Swung([South]);

        // Act
        Run none = To(plain, 3900);
        Run replaced = To(replacedByUser, 3900);

        // Assert
        Assert.Contains("wind-change:domain", KeysAfter(none, 3000));
        Assert.IsEmpty(KeysAfter(replaced, 600).Where(k => k.EndsWith(":domain", StringComparison.Ordinal)
            && (k.StartsWith("wind-change", StringComparison.Ordinal) || k.StartsWith("dead-man-zone", StringComparison.Ordinal))).ToArray());
        Assert.Contains("wind-change:user:w1", KeysAfter(replaced, 600));
    }

    /// <summary>
    /// What:  a local wind reading keeps its own direction through a turn of the whole wind, and once removed its place
    ///        follows the whole wind.
    /// Why:   a change of the whole wind wipes a measurement, or the measurement never goes away.
    /// ELI18: A wind reading at one place stays until you remove it.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Advance_LocalReadingUnderATurningWind_KeepsItsDirectionUntilRemoved()
    {
        // Arrange
        var reading = new WindEdit { Id = "belt-kit-1", X = 0, Y = 0, Radius = 1000, Speed = 10, Dir = 84, Time = 0 };
        ScenarioData sc = Flat([reading, South], ignitions: []);
        Run r = To(sc, 1500);
        double DirAt(double x, double y)
        {
            SimStateView v = r.Sim.StateView();
            int k = Grid.CellAt(v.Terrain.Grid, x, y);
            return Units.UvToWind(v.WindU[k], v.WindV[k]).Dir;
        }
        Assert.AreEqual(180, Dir(r, 1500), 1e-6);
        Assert.IsLessThan(5, Off(DirAt(-1300, 1300), 180));
        Assert.IsLessThan(20, Off(DirAt(0, 0), 84));

        // Act
        r.Sim.RemoveEdit("belt-kit-1");
        r.Sim.Advance(1560);

        // Assert
        Assert.IsLessThan(5, Off(DirAt(0, 0), 180));
    }

    /// <summary>
    /// What:  the controller that runs the engine in the process gives the results of the bare engine for a change and for
    ///        its removal.
    /// Why:   the app's way to the engine changes the fire.
    /// ELI18: Talking to the engine with messages gives the same fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public async Task LocalSimController_ChangeAndRemoval_GiveTheResultsOfTheBareEngine()
    {
        // Arrange
        Run b = Base.Value;
        Run turned = Turned.Value;
        using var c = new LocalSimController(new SimHostOptions
        {
            ChunkMs = 30,
            Simulation = new SimulationOptions { ExplainFactory = InsightEngine.Create, MinSnapshotWallMs = 0 },
        });
        var gate = new Lock();
        var heard = new Run { Sim = b.Sim };
        c.OnSnapshot(s =>
        {
            lock (gate) heard.Snaps[s.Time] = s;
        });
        c.OnRewound(t =>
        {
            lock (gate) heard.Rewound.Add(t);
        });
        async Task Until(Func<bool> met)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                lock (gate)
                    if (met()) return;
                Assert.IsLessThan(120_000, clock.ElapsedMilliseconds, "timeout");
                await Task.Delay(5);
            }
        }
        await c.Init(Flat());

        // Act
        c.Edit(South, T);
        c.Run(1800);
        await Until(() => heard.Snaps.ContainsKey(1800));
        lock (gate) AssertSame(heard, turned, Every(60, 1800), "in-process change");
        lock (gate) heard.Snaps.Clear();
        c.RemoveEdit("w1");
        await Until(() => heard.Rewound.Contains(T));
        c.Run(1800);
        await Until(() => heard.Snaps.ContainsKey(1800));

        // Assert
        lock (gate) AssertSame(heard, b, Every(660, 1800), "in-process removal");
    }

    /// <summary>
    /// What:  on the 3-D air of the standard tier the change repeats bit for bit, moves nothing before it, and the
    ///        background wind of the air follows it.
    /// Why:   the detailed air keeps the old wind or gives another run each time.
    /// ELI18: The detailed air model turns with the wind too.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Advance_ChangeOnTheStandardTier_IsFollowedByThe3DBackground()
    {
        // Arrange
        WindDirectionEdit early = Turn("w1", 180, 300);

        // Act
        Run a = To(Standard(early), 1500, StandardTier());
        Run again = To(Standard(early), 1500, StandardTier());
        Run none = To(Standard(), 1500, StandardTier());

        // Assert
        AssertSame(a, again, Every(60, 1500), "standard, second run");
        AssertSame(a, none, Every(60, 300), "standard, before the change");
        Assert.IsGreaterThan(0, Parts(a.Snaps[360], none.Snaps[360]).Length);
        Assert.AreEqual(180, Dir(a, 1500), 1e-6);
        Assert.IsLessThan(10, Off(CentreDir(a, background: true), 180));
        Assert.IsLessThan(5, Off(CentreDir(none, background: true), 270));
    }

    /// <summary>
    /// What:  the 3-D surface wind stays within 25 degrees of the ambient wind while it turns, and within 5 degrees half
    ///        an hour after the change.
    /// Why:   the air lags the new wind for an hour and the fire runs the old way.
    /// ELI18: The air near the ground catches up with the new wind quickly.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    public void Advance_ChangeOnTheStandardTier_LagsTheAmbientWindOnlyALittle()
    {
        // Arrange
        ScenarioData big = Flat([Turn("w1", 180, 300)], tier: TierRequest.Standard, ignitions: []);
        Run r = Start(big, StandardTier());
        r.Sim.SpinUp();
        var worst = new List<double>();
        double last = 0;

        // Act
        foreach (double t in new double[] { 600, 900, 1200, 1500, 1800, 2100 })
        {
            r.Sim.Advance(t);
            last = CentreDir(r, background: false);
            worst.Add(Off(last, Dir(r, t)));
        }

        // Assert
        Assert.IsLessThan(25, worst.Max());
        Assert.IsLessThan(5, worst[^1]);
        Assert.IsLessThan(5, Off(last, 180));
    }

    /// <summary>
    /// What:  switching to the standard tier after the change keeps the new wind.
    /// Why:   the new air model starts from the forecast and forgets the change.
    /// ELI18: A better air model knows about your wind change.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void SetQuality_AfterTheChange_KeepsTheNewWind()
    {
        // Arrange
        Run r = To(Flat([Turn("w1", 180, 300)], extent: 1500, duration: 1800), 900);
        Assert.AreEqual(QualityTier.Fast, r.Sim.Tier);

        // Act
        r.Sim.SetQuality(QualityTier.Standard);
        r.Sim.Advance(1500);

        // Assert
        Assert.AreEqual(QualityTier.Standard, r.Sim.Tier);
        Assert.AreEqual(180, Dir(r, 1500), 1e-6);
        Assert.IsLessThan(10, Off(CentreDir(r, background: true), 180));
    }

    /// <summary>
    /// What:  a rewind across the change on the standard tier runs again bit for bit.
    /// Why:   the pair of wind stamps of the air is not restored with the checkpoint.
    /// ELI18: Go back and run again with the detailed air. Nothing differs.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Rewind_AcrossTheChangeOnTheStandardTier_RunsAgainBitForBit()
    {
        // Arrange
        Run a = To(Standard(Turn("w1", 180, 300)), 1200, StandardTier());
        Dictionary<double, uint> first = Hashes(a);
        a.Snaps.Clear();

        // Act
        a.Sim.Rewind(240);
        a.Sim.Advance(1200);

        // Assert
        Assert.IsGreaterThan(0, a.Snaps.Count);
        AssertHashesRepeat(a, first, "standard");
    }

    // The cards of a change of the user's. MadeAt is the view time at which the person pressed Apply: from then on the
    // engine counts the change, though the record only applies at its start. The physics never sees MadeAt.

    sealed record Card(string Key, InsightSeverity Severity, string Body, double Time);

    static Card[] Cards(Run r, double from = 0, double to = double.PositiveInfinity) =>
        [.. r.Snaps.Values.Where(s => s.Time > from && s.Time <= to).SelectMany(s => s.Insights
            .Where(i => i.Kind is InsightKind.WindChange or InsightKind.DeadManZone)
            .Select(i => new Card(i.Key ?? "", i.Severity, i.Body, i.Time)))];

    static float[]? Zone(Run r, double t) => r.Snaps.TryGetValue(t, out SimSnapshot? s) && s.Layers != null && s.Layers.TryGetValue("dmz", out float[]? z) ? z : null;

    /// <summary>What the engine said, snapshot by snapshot.</summary>
    static string Said(Run r, double[] times) =>
        string.Join('\n', times.Select(t => r.Snaps.TryGetValue(t, out SimSnapshot? s) ? string.Join(';', s.Insights.Select(i => $"{i.Id}|{i.Severity}|{i.Body}")) : ""));

    static ScenarioData Long(params ScenarioEdit[] edits) => Flat(edits, duration: 7200);

    /// <summary>
    /// What:  a swing that a change made earlier replaces raises no card and no zone from the moment the change is made,
    ///        and MadeAt changes nothing in the physics.
    /// Why:   the warning of a replaced swing stays up until the change starts.
    /// ELI18: From the moment you set the wind, the old warning is gone.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Advance_ChangeMadeBeforeTheForecastCard_RaisesNoCardAtAll()
    {
        // Arrange
        Run control = To(Swung([Turn("h", 240, 6000)]), 3900);

        // Act
        Run gap = To(Swung([Turn("h", 240, 6000, 0)]), 3900);
        Card[] early = Cards(gap);
        gap.Sim.Advance(5400);

        // Assert
        Assert.Contains("wind-change:domain", Cards(control, 3000).Select(c => c.Key));
        Assert.IsEmpty(early);
        Assert.IsEmpty(Cards(gap));
        foreach (double t in Every(60, 3900)) Assert.IsNull(Zone(gap, t), $"dmz t={t}");
        AssertSame(gap, control, Every(60, 3900), "madeAt", Windowed);
        Assert.AreEqual(270, Dir(gap, 3900), 1e-6);
    }

    /// <summary>
    /// What:  a change made now gets its own Watch card at the next cycle, in the person's words, with a zone while its
    ///        start is ahead and none once it has started.
    /// Why:   the person's own change raises no warning, or a warning that pauses the run.
    /// ELI18: Your wind change gets a warning before it happens.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Advance_ChangeMadeNow_RaisesItsOwnWatchCardAndZone()
    {
        // Arrange
        ScenarioData sc = Long(Turn("w1", 180, 3600, 0));

        // Act
        Run r = To(sc, 3720);
        Card[] cards = Cards(r);
        Card first = cards.First(c => c.Key == "wind-change:user:w1");
        Card[] zone = [.. cards.Where(c => c.Key == "dead-man-zone:user:w1")];

        // Assert
        Assert.AreEqual(InsightSeverity.Watch, first.Severity);
        Assert.StartsWith("You set the wind to swing from the west to the south, starting at about ", first.Body);
        Assert.IsLessThanOrEqualTo(120, first.Time);
        Assert.IsGreaterThan(0, zone.Length);
        Assert.AreEqual(InsightSeverity.Watch, zone[0].Severity);
        Assert.Contains("The change you set, to the south,", zone[0].Body);
        foreach (double t in Every(120, 3480, 360))
        {
            float[]? layer = Zone(r, t);
            Assert.IsNotNull(layer, $"dmz t={t}");
            Assert.IsGreaterThan(0, layer.Max(), $"dmz t={t}");
        }
        foreach (double t in new double[] { 3600, 3660, 3720 }) Assert.IsNull(Zone(r, t), $"dmz t={t}");
        Assert.IsEmpty(cards.Where(c => c.Severity == InsightSeverity.Danger).ToArray());
    }

    /// <summary>
    /// What:  a turn of 30 degrees, or a wind of 12 km/h after it, raises neither card; a change that starts within a
    ///        minute raises the card and no zone.
    /// Why:   small changes fill the screen with warnings.
    /// ELI18: A small change of wind gets no warning.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Advance_SmallSlowOrImmediateChanges_RaiseTheRightCards()
    {
        // Arrange
        ScenarioData small = Long(Turn("w1", 240, 3600, 0));
        ScenarioData slow = Flat([Turn("w1", 180, 3600, 0)], duration: 7200, windKmh: 12);
        ScenarioData now = Long(Turn("w1", 180, 60, 60));

        // Act
        Run a = To(small, 420);
        Run b = To(slow, 420);
        Run c = To(now, 300);

        // Assert
        Assert.IsEmpty(Cards(a));
        Assert.IsNull(Zone(a, 420));
        Assert.IsEmpty(Cards(b));
        CollectionAssert.AreEqual(new[] { "wind-change:user:w1" }, Cards(c).Select(x => x.Key).ToArray());
        foreach (double t in Every(60, 300)) Assert.IsNull(Zone(c, t), $"dmz t={t}");
    }

    /// <summary>
    /// What:  the engine counts only the changes made before the step time, and a change that starts inside an earlier
    ///        one starts from the direction that one has reached.
    /// Why:   the explanations speak of a change the person has not made yet, or from a wrong direction.
    /// ELI18: The engine knows a change from the moment you make it.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void StateView_ChangesMadeAtDifferentTimes_ListThoseAlreadyMade()
    {
        // Arrange
        ScenarioData sc = Flat([Turn("a", 180, 1800, 0), Turn("b", 90, 2100, 1000), Turn("c", 0, 4000, 1500)], extent: 1500, duration: 7200, ignitions: []);
        Run r = Start(sc);
        r.Sim.SpinUp();
        Assert.IsNull(r.Sim.StateView().WindUserChanges);
        Assert.IsNull(r.Sim.StateView().WindOverrideFromMs);
        string Ids(double t)
        {
            r.Sim.Advance(t);
            return string.Join(',', (r.Sim.StateView().WindUserChanges ?? []).Select(c => c.Id));
        }
        double s0 = sc.StartTime + 1_800_000;

        // Act and Assert
        Assert.AreEqual("a", Ids(120));
        Assert.AreEqual(s0, r.Sim.StateView().WindOverrideFromMs);
        Assert.AreEqual("a", Ids(900));
        Assert.AreEqual("a,b", Ids(1100));
        Assert.AreEqual(s0, r.Sim.StateView().WindOverrideFromMs);
        SimWindChange a = r.Sim.StateView().WindUserChanges![0];
        SimWindChange b = r.Sim.StateView().WindUserChanges![1];
        Assert.AreEqual(s0, a.Time);
        Assert.AreEqual(270, a.FromDir, 1e-6);
        Assert.AreEqual(180, a.ToDir);
        Assert.AreEqual(s0 + 300_000, b.Time);
        Assert.AreEqual(246.67, b.FromDir, 0.05);
        Assert.AreEqual(90, b.ToDir);
        Assert.AreEqual(10, a.PreSpeed, 1e-6);
        Assert.AreEqual(10, a.PostSpeed, 1e-6);
        Assert.AreEqual("a,b", Ids(1400));
        Assert.AreEqual("a,b,c", Ids(1600));
        Assert.AreEqual(90, r.Sim.StateView().WindUserChanges![2].FromDir, 1e-6);
    }

    /// <summary>
    /// What:  a change added during the run, one given from the start, and a replay say the same at every cycle.
    /// Why:   the cards depend on when the engine learnt of the change, not on when the person made it.
    /// ELI18: The same change gives the same words.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void Advance_ChangeAddedDuringTheRun_SaysWhatTheFreshRunSays()
    {
        // Arrange
        WindDirectionEdit e = Turn("w1", 180, 3000, 1200);
        double[] times = Every(60, 2100);
        Run fresh = To(Long(e), 2100);
        Run added = To(Long(), 1200);

        // Act
        added.Sim.Edit(e, 3000);
        int rewinds = added.Rewound.Count;
        added.Sim.Advance(2100);
        string live = Said(added, times);
        added.Snaps.Clear();
        added.Sim.Rewind(0);
        added.Sim.Advance(2100);

        // Assert
        Assert.AreEqual(0, rewinds);
        Assert.AreEqual(Said(fresh, times), live);
        Assert.IsEmpty(Cards(fresh, 0, 1200));
        Assert.Contains("wind-change:user:w1", Cards(fresh, 1200).Select(c => c.Key));
        Assert.AreEqual(Said(fresh, times), Said(added, times));
        AssertSame(added, fresh, times, "replay", Windowed);
    }

    /// <summary>
    /// What:  removing a change that has not started takes it away from when it was made: its cards and zone are gone
    ///        from then on, and the run is the one that never had it.
    /// Why:   the warnings of a removed change stay in the history.
    /// ELI18: Remove a change. Its warnings are removed too.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void RemoveEdit_ChangeMadeButNotStarted_GoesBackToWhenItWasMade()
    {
        // Arrange
        WindDirectionEdit e = Turn("w1", 180, 3600, 600);
        Run control = To(Long(), 2400);
        Run r = To(Long(), 600);
        r.Sim.Edit(e, 3600);
        r.Sim.Advance(1500);
        Assert.IsEmpty(r.Rewound);
        CollectionAssert.IsSubsetOf(new[] { "wind-change:user:w1", "dead-man-zone:user:w1" }, Cards(r, 600).Select(c => c.Key).ToArray());
        Assert.IsNotNull(Zone(r, 1500));
        Assert.IsEmpty(Cards(control));

        // Act
        r.Sim.RemoveEdit("w1");
        double[] rewound = [.. r.Rewound];
        foreach (double t in Every(660, 1500)) r.Snaps.Remove(t);
        r.Sim.Advance(2400);

        // Assert
        CollectionAssert.AreEqual(new double[] { 600 }, rewound);
        Assert.IsEmpty(Cards(r, 600).Where(c => c.Key.Contains(":user:", StringComparison.Ordinal)).ToArray());
        foreach (double t in Every(660, 2400)) Assert.IsNull(Zone(r, t), $"dmz t={t}");
        AssertSame(r, control, Every(660, 2400), "removed");
    }

    /// <summary>
    /// What:  removing a change that has started also goes back to when it was made: the cards from before its start go,
    ///        and the run equals the one that never had it.
    /// Why:   a card raised before the start survives the removal.
    /// ELI18: Even a change that started can be taken back completely.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void RemoveEdit_ChangeThatHasStarted_GoesBackToWhenItWasMade()
    {
        // Arrange
        WindDirectionEdit e = Turn("w1", 180, 1200, 600);
        Run control = To(Long(), 3000);
        Run r = To(Long(), 600);
        r.Sim.Edit(e, 1200);
        r.Sim.Advance(2400);
        Assert.AreEqual(180, Dir(r, 2400), 1e-6);
        Assert.Contains("wind-change:user:w1", Cards(r, 600, 1200).Select(c => c.Key));
        r.Rewound.Clear();

        // Act
        r.Sim.RemoveEdit("w1");
        double[] rewound = [.. r.Rewound];
        foreach (double t in Every(660, 2400)) r.Snaps.Remove(t);
        r.Sim.Advance(3000);

        // Assert
        CollectionAssert.AreEqual(new double[] { 600 }, rewound);
        Assert.IsEmpty(Cards(r, 600).Where(c => c.Key.Contains(":user:", StringComparison.Ordinal)).ToArray());
        Assert.AreEqual(270, Dir(r, 2400), 1e-6);
        AssertSame(r, control, Every(660, 3000), "removed after the start");
    }

    /// <summary>
    /// What:  removing a change without MadeAt, one of the scenario, goes back only to its start.
    /// Why:   removing a scenario change recomputes more than it has to.
    /// ELI18: A planned change is removed from the time it starts.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void RemoveEdit_ChangeOfTheScenario_GoesBackToItsStart()
    {
        // Arrange
        Run r = To(Long(Turn("w1", 180, 1200)), 1800);
        r.Rewound.Clear();

        // Act
        r.Sim.RemoveEdit("w1");

        // Assert
        CollectionAssert.AreEqual(new double[] { 1200 }, r.Rewound);
    }

    /// <summary>
    /// What:  with two changes made at different times, removing the later one keeps the cards of the earlier one and
    ///        takes its own.
    /// Why:   removing one change also forgets the other.
    /// ELI18: Each change keeps its own warnings.
    /// </summary>
    [TestMethod]
    [TestCategory("Wind")]
    public void RemoveEdit_LaterOfTwoChanges_KeepsTheCardsOfTheEarlier()
    {
        // Arrange
        Run control = To(Long(), 600);
        control.Sim.Edit(Turn("a", 180, 3600, 600), 3600);
        control.Sim.Advance(2100);
        Run r = To(Long(), 600);
        r.Sim.Edit(Turn("a", 180, 3600, 600), 3600);
        r.Sim.Advance(1200);
        r.Sim.Edit(Turn("b", 90, 3000, 1200), 3000);
        r.Sim.Advance(1800);
        Assert.IsGreaterThan(0, Cards(r, 1200).Count(c => c.Key.Contains(":user:b", StringComparison.Ordinal)));
        r.Rewound.Clear();

        // Act
        r.Sim.RemoveEdit("b");
        double[] rewound = [.. r.Rewound];
        foreach (double t in Every(1260, 1800)) r.Snaps.Remove(t);
        r.Sim.Advance(2100);

        // Assert
        CollectionAssert.AreEqual(new double[] { 1200 }, rewound);
        Assert.IsEmpty(Cards(r, 1200).Where(c => c.Key.Contains(":user:b", StringComparison.Ordinal)).ToArray());
        CollectionAssert.AreEqual(Cards(control).Where(c => c.Key == "wind-change:user:a").ToArray(), Cards(r).Where(c => c.Key == "wind-change:user:a").ToArray());
        AssertSame(r, control, Every(1260, 2100), "b removed");
    }
}
