// src/sim/simulation.test.ts: the orchestrator on a small synthetic scenario (3 km, 30 m, flat west half and a 15 degree
// slope rising east, dry forest, constant hot westerly).
using System.Text.RegularExpressions;
using Fs.Explain;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using static Fs.Solver.Tests.SimRuns.Scenarios;

namespace Fs.Solver.Tests.SimRuns;

[TestClass]
public sealed class SimulationTests
{
    sealed class Collected
    {
        public readonly OrderedDictionary<double, SimSnapshot> Snaps = [];
        public readonly List<double> Rewound = [];
        public SimulationHooks Hooks => new() { Snapshot = s => Snaps[s.Time] = s, Rewound = t => Rewound.Add(t) };
    }

    static Simulation Sim(ScenarioData scenario, Collected? c = null, TierRequest? tier = null, Func<double>? clock = null, bool? perfStats = null) =>
        new(scenario, new SimulationOptions { Hooks = c?.Hooks, Tier = tier, Clock = clock, PerfStats = perfStats, ExplainFactory = InsightEngine.Create });

    static ScenarioData Slope() => Synthetic([PointIgnition("a", -300, 0, 0, 60)], snapshotInterval: 300);

    static List<string> DiffParts(SimSnapshot a, SimSnapshot b)
    {
        var pa = Hash.SnapshotPartHashes(a);
        var pb = Hash.SnapshotPartHashes(b);
        return pa.Keys.Where(k => !pb.TryGetValue(k, out uint v) || v != pa[k]).ToList();
    }

    static void AssertSame(Collected a, Collected b, params double[] times)
    {
        foreach (double t in times) Assert.AreEqual("", string.Join(' ', DiffParts(a.Snaps[t], b.Snaps[t])), $"t={t}");
    }

    /// <summary>One run of an hour, shared by the tests that only read it.</summary>
    static readonly Lazy<(Simulation Sim, Collected C, SimSnapshot T0, bool ReadyAtStart)> Hour = new(() =>
    {
        var c = new Collected();
        Simulation sim = Sim(Slope(), c);
        bool ready = sim.IsReady;
        SimSnapshot t0 = sim.Snapshot();
        sim.Advance(3600);
        return (sim, c, t0, ready);
    });

    /// <summary>
    /// What:  a new fast-tier simulation is ready at once and gives a picture of time 0.
    /// Why:   the screen waits for a spin-up that the fast tier does not have, or starts without a picture.
    /// ELI18: The fast model starts immediately. It shows the start state first.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Constructor_FastTier_IsReadyWithAPictureOfTimeZero()
    {
        // Arrange
        var run = Hour.Value;

        // Act
        SimSnapshot s0 = run.T0;

        // Assert
        Assert.IsTrue(run.ReadyAtStart);
        Assert.AreEqual(QualityTier.Fast, run.Sim.Tier);
        Assert.AreEqual(0, s0.Time);
        Assert.AreEqual(0, s0.Stats.BurntAreaHa);
        Assert.IsGreaterThan(0, s0.Atmosphere!.SurfaceU.Length);
        Assert.IsTrue(double.IsFinite(s0.Stats.DeadFuelMoistureMean));
    }

    /// <summary>
    /// What:  an hour gives one picture at every 300 s, with a burnt area that only grows and finite statistics.
    /// Why:   pictures at other times, or a NaN in a statistic, reach the screen.
    /// ELI18: The program makes a picture each five minutes. The burnt area does not become smaller.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_OneHour_GivesAPictureAtEveryStepWithSaneStatistics()
    {
        // Arrange
        var run = Hour.Value;
        int cells = run.Sim.Snapshot().Fire.ArrivalTime.Length;

        // Act
        double[] times = [.. run.C.Snaps.Keys];

        // Assert
        CollectionAssert.AreEqual(Enumerable.Range(1, 12).Select(i => i * 300.0).ToArray(), times);
        double previous = 0;
        foreach (SimSnapshot s in run.C.Snaps.Values)
        {
            Assert.IsGreaterThanOrEqualTo(previous, s.Stats.BurntAreaHa);
            previous = s.Stats.BurntAreaHa;
            foreach (double v in new[] { s.Stats.PerimeterKm, s.Stats.MaxRos, s.Stats.MaxIntensity, s.Stats.HeadRos, s.Stats.Ffdi, s.Stats.DeadFuelMoistureMean, s.Stats.ConvectiveNumber })
                Assert.IsTrue(double.IsFinite(v));
            foreach (string layer in new[] { "attach", "landing", "trench", "vls" }) Assert.IsTrue(s.Layers!.ContainsKey(layer), layer);
            Assert.HasCount(cells, s.Fire.ArrivalTime);
        }
        Assert.IsGreaterThan(5, run.C.Snaps[3600].Stats.BurntAreaHa);
        Assert.IsGreaterThan(0.5, run.C.Snaps[3600].Stats.PerimeterKm);
    }

    /// <summary>
    /// What:  with a westerly wind and a slope that rises east, the head runs east and far faster than the back.
    /// Why:   a wrong sign in the wind or in the slope still gives a fire that grows.
    /// ELI18: The wind comes from the west. The fire must go mostly to the east.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_WesterlyWindOnARisingSlope_HeadRunsEast()
    {
        // Arrange
        var run = Hour.Value;
        SimSnapshot last = run.C.Snaps[3600];
        GridSpec g = run.Sim.StateView().Terrain.Grid;

        // Act: checked at 50 min; by 60 min the head has reached the east edge of the 3 km domain.
        double headDir = run.C.Snaps[3000].Stats.HeadDir;
        double east = double.NegativeInfinity, west = double.PositiveInfinity;
        for (int k = 0; k < last.Fire.ArrivalTime.Length; k++)
        {
            if (!(last.Fire.ArrivalTime[k] <= 3600) || last.Fire.Driver[k] == (byte)SpreadDriver.Spotting) continue;
            double x = g.X0 + (k % g.Nx) * g.CellSize;
            if (Math.Abs(g.Y0 + (k / g.Nx) * g.CellSize) > 60) continue;
            east = Math.Max(east, x);
            west = Math.Min(west, x);
        }

        // Assert
        Assert.IsLessThan(50, Math.Abs((headDir - 90 + 540) % 360 - 180));
        Assert.IsGreaterThan(4 * (-300 - west), east - -300);
    }

    /// <summary>
    /// What:  the fast tier takes 10 s steps and keeps a checkpoint at time 0 and every 1800 s.
    /// Why:   a lost checkpoint makes a rewind run again from the start; a shorter step changes every result.
    /// ELI18: The program saves its state each half hour. It can go back to a saved state.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_OneHour_KeepsCheckpointsEveryHalfHourAfterTenSecondSteps()
    {
        // Arrange
        var run = Hour.Value;

        // Act
        SimPerf perf = run.Sim.Perf();

        // Assert
        CollectionAssert.AreEqual(new double[] { 0, 1800, 3600 }, run.Sim.CheckpointTimes);
        Assert.AreEqual(360, perf.Steps);
        Assert.IsGreaterThanOrEqualTo(0, perf.Modules["atmosphere"]);
    }

    /// <summary>
    /// What:  after a rewind, the run with later ignitions, fuel and wind edits and an option change repeats bit for bit.
    /// Why:   a state that a checkpoint does not hold changes the fire only after the user goes back.
    /// ELI18: The user goes back and runs again. The pictures must be the same as the first time.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Rewind_WithEditsIgnitionsAndOptions_RepeatsTheRunBitForBit()
    {
        // Arrange
        ScenarioData scenario = Slope();
        var c = new Collected();
        Simulation sim = Sim(scenario, c);
        sim.Advance(1800);
        var brk = new FuelEdit { Id = "break", Shape = new BrushShape.Polygon { Points = [(600, -1500), (690, -1500), (690, 1500), (600, 1500)] }, SetType = FuelType.NonFuel };
        var wet = new FuelEdit { Id = "wet", Shape = new BrushShape.Circle { X = -300, Y = 600, Radius = 200 }, MoistureDelta = 10 };
        var wind = new WindEdit { Id = "w1", X = 0, Y = 0, Radius = 800, Speed = 8, Dir = 250, Time = 1800 };
        sim.Edit(brk, 1800);
        sim.Edit(wet, 1800);
        sim.Edit(wind, 1800);
        Ignition later = PointIgnition("b", -900, -900, 2400);
        later.Origin = IgnitionOrigin.Spot;
        sim.Ignite(later);
        sim.SetOption(SimOptionKey.MaxEmbers, 600);
        sim.Advance(3600);
        var first = new Collected();
        foreach (var (t, s) in c.Snaps) first.Snaps[t] = s;

        // Act
        c.Snaps.Clear();
        double checkpoint = sim.Rewind(2700);
        double timeAfter = sim.Time;
        sim.Advance(3600);
        var middle = new Collected();
        foreach (var (t, s) in c.Snaps) middle.Snaps[t] = s;
        c.Snaps.Clear();
        double start = sim.Rewind(600);
        sim.Advance(3600);

        // Assert
        Assert.AreEqual(1800, checkpoint);
        Assert.AreEqual(1800, timeAfter);
        CollectionAssert.AreEqual(new double[] { 2700, 600 }, c.Rewound);
        CollectionAssert.AreEqual(new double[] { 3000, 3300, 3600 }, middle.Snaps.Keys.ToArray()); // nothing sent twice up to the target
        AssertSame(first, middle, 3000, 3300, 3600);
        Assert.AreEqual(0, start);
        AssertSame(first, c, 900, 1800, 2400, 3000, 3600);
        Assert.IsGreaterThan(first.Snaps[1800].Stats.BurntAreaHa, first.Snaps[3600].Stats.BurntAreaHa);
        GridSpec g = scenario.Terrain.Grid;
        FireField f = first.Snaps[3600].Fire;
        for (int j = 0; j < g.Ny; j++) Assert.AreEqual((byte)BurnState.NonFlammable, f.BurnState[Grid.CellAt(g, 645, g.Y0 + j * g.CellSize)]);
        double arrival = f.ArrivalTime[Grid.CellAt(g, -900, -900)];
        Assert.IsGreaterThanOrEqualTo(2400 - 1e-3, arrival);
        Assert.IsLessThan(2500, arrival);
    }

    /// <summary>
    /// What:  two new runs of one scenario with one seed give the same pictures.
    /// Why:   a shared generator or a race makes each run different, and no other comparison is then possible.
    /// ELI18: The same start gives the same fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_TwoRunsOfOneSeed_GiveTheSameHashes()
    {
        // Arrange
        var a = new Collected();
        var b = new Collected();

        // Act
        Sim(Slope(), a).Advance(1800);
        Sim(Slope(), b).Advance(1800);

        // Assert
        foreach (var (t, s) in a.Snaps) Assert.AreEqual(Hash.SnapshotHash(s), Hash.SnapshotHash(b.Snaps[t]), $"t={t}");
    }

    /// <summary>
    /// What:  another seed changes the embers.
    /// Why:   the seed of the scenario is not used, and the user cannot get another run.
    /// ELI18: Another seed gives other flying sparks.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_AnotherSeed_ChangesTheEmbers()
    {
        // Arrange
        var a = new Collected();
        var b = new Collected();
        ScenarioData other = Slope();
        other.Options.Seed = 99;

        // Act
        Sim(Slope(), a).Advance(600);
        Sim(other, b).Advance(600);

        // Assert
        CollectionAssert.Contains(DiffParts(a.Snaps[600], b.Snaps[600]), "embers");
    }

    /// <summary>
    /// What:  an edit in the past goes back to it, and the result is that of a run that knew the edit from the start.
    /// Why:   the replay starts from a checkpoint that already holds a later state.
    /// ELI18: The user adds a road in the past. The fire is computed again as if the road was always there.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Edit_InThePast_GivesTheRunThatKnewTheEditFromTheStart()
    {
        // Arrange
        FuelEdit Road() => new() { Id = "b", Shape = new BrushShape.Circle { X = 300, Y = 0, Radius = 150 }, SetType = FuelType.NonFuel };
        var late = new Collected();
        Simulation sim = Sim(Slope(), late);
        sim.Advance(2400);
        var early = new Collected();
        Simulation reference = Sim(Slope(), early);
        reference.Edit(Road(), 1200);
        reference.Advance(2400);

        // Act
        sim.Edit(Road(), 1200);
        double timeAfter = sim.Time;
        late.Snaps.Clear();
        sim.Advance(2400);

        // Assert
        CollectionAssert.AreEqual(new double[] { 1200 }, late.Rewound);
        Assert.AreEqual(0, timeAfter); // the checkpoint of 1800 s is after the edit
        AssertSame(early, late, 1500, 1800, 2100, 2400);
    }

    /// <summary>
    /// What:  the removal of a marked fire gives, from its time on, the run that never had it.
    /// Why:   a removed fire stays in the burnt cells or in the statistics.
    /// ELI18: The user deletes a fire that was wrong. The program computes again without it.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void RemoveIgnition_MarkedFire_GivesTheRunThatNeverHadIt()
    {
        // Arrange
        var c = new Collected();
        Simulation sim = Sim(Slope(), c);
        sim.Ignite(PointIgnition("wrong", 600, 600, 900, 40));
        sim.Advance(2400);
        var clean = new Collected();
        Sim(Slope(), clean).Advance(2400);

        // Act
        bool unknown = sim.RemoveIgnition("nope");
        bool removed = sim.RemoveIgnition("wrong");
        double logicalNow = sim.LogicalNow;
        c.Snaps.Clear();
        sim.Advance(2400);

        // Assert
        Assert.IsFalse(unknown);
        Assert.IsTrue(removed);
        CollectionAssert.AreEqual(new double[] { 900 }, c.Rewound);
        Assert.AreEqual(2400, logicalNow);
        CollectionAssert.AreEqual(new double[] { 1200, 1500, 1800, 2100, 2400 }, c.Snaps.Keys.ToArray());
        AssertSame(clean, c, 1200, 1800, 2400);
    }

    /// <summary>
    /// What:  the removal of a fuel edit gives back the fuel of the scenario, and options apply from the next step.
    /// Why:   a removed road stays a road, or a switch of the user does nothing.
    /// ELI18: The user removes a change. The ground is as before.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void RemoveEdit_FuelEdit_RestoresTheBaseFuel()
    {
        // Arrange
        ScenarioData scenario = Slope();
        Simulation sim = Sim(scenario);
        sim.Edit(new FuelEdit { Id = "road", Shape = new BrushShape.Circle { X = 900, Y = 0, Radius = 120 }, SetType = FuelType.NonFuel }, 0);
        sim.Advance(600);
        int k = Grid.CellAt(scenario.Terrain.Grid, 900, 0);
        byte typeWithRoad = sim.StateView().Fuel.Type[k];
        byte burnWithRoad = sim.StateView().Fire.BurnState[k];

        // Act
        sim.RemoveEdit("road");
        sim.SetOption(SimOptionKey.Embers, false);
        sim.SetOption(SimOptionKey.Coupling, 0);
        sim.Advance(660);

        // Assert
        Assert.AreEqual((byte)FuelType.NonFuel, typeWithRoad);
        Assert.AreEqual((byte)BurnState.NonFlammable, burnWithRoad);
        Assert.AreEqual((byte)FuelType.DryForestShrubby, sim.StateView().Fuel.Type[k]);
        Assert.AreEqual((byte)BurnState.Unburnt, sim.StateView().Fire.BurnState[k]);
        Assert.IsFalse(sim.Options.Embers);
        Assert.AreEqual(0, sim.Options.Coupling);
        Assert.AreEqual(0, sim.Snapshot().Embers.Count);
    }

    /// <summary>
    /// What:  a cell is explained with its spread and in words, now and at an earlier view time.
    /// Why:   the "why" panel of the screen is empty or speaks of the wrong time.
    /// ELI18: The user touches a place. The program says why the fire went there.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Explain_BurntAndUnburntCells_GivesNarratives()
    {
        // Arrange
        Simulation sim = Sim(Slope());
        sim.Advance(2400);

        // Act
        CellExplanation burnt = sim.Explain(-100, 0);
        CellExplanation ahead = sim.Explain(1300, 0);
        CellExplanation earlier = sim.Explain(-100, 0, 1);

        // Assert
        Assert.IsLessThan(2400, burnt.ArrivalTime);
        Assert.IsGreaterThanOrEqualTo(2, burnt.Narrative.Length);
        Assert.IsTrue(Regex.IsMatch(string.Join(' ', burnt.Narrative), "wind|slope|moisture|litter", RegexOptions.IgnoreCase));
        Assert.IsGreaterThan(0, burnt.Ros);
        Assert.IsTrue(double.IsFinite(ahead.Ros));
        Assert.IsGreaterThanOrEqualTo(1, ahead.Narrative.Length);
        Assert.IsGreaterThanOrEqualTo(1, earlier.Narrative.Length);
    }

    /// <summary>
    /// What:  a change of tier runs again from the latest checkpoint, and a rewind across it repeats both tiers.
    /// Why:   the change of tier is not a record, and a rewind keeps the wrong atmosphere.
    /// ELI18: The user selects the detailed air. Later the user goes back before that change.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void SetQuality_DuringARun_SwitchesFromTheCheckpointAndReplays()
    {
        // Arrange
        var c = new Collected();
        Simulation sim = Sim(Synthetic([PointIgnition("a", -300, 0, 0, 60)], extent: 2400, snapshotInterval: 300), c);
        sim.Advance(2400);
        c.Snaps.Clear();

        // Act
        sim.SetQuality(QualityTier.Standard);
        double[] rewound = [.. c.Rewound];
        sim.Advance(2400);
        QualityTier switched = sim.Tier;
        var after = new Collected();
        foreach (var (t, s) in c.Snaps) after.Snaps[t] = s;
        c.Snaps.Clear();
        sim.Rewind(900);
        QualityTier before = sim.Tier;
        sim.Advance(2400);

        // Assert
        CollectionAssert.AreEqual(new double[] { 1800 }, rewound);
        Assert.AreEqual(QualityTier.Standard, switched);
        Assert.IsTrue(after.Snaps.ContainsKey(2100)); // the results changed, so they are sent again
        Assert.IsGreaterThan(0, after.Snaps[2400].Atmosphere!.Nz);
        Assert.AreEqual(QualityTier.Fast, before);
        Assert.AreEqual(QualityTier.Standard, sim.Tier);
        AssertSame(after, c, 2100, 2400);
    }

    /// <summary>
    /// What:  a rewind to the current time restores nothing and keeps the options changed there.
    /// Why:   a what-if at the head of the run loses the last change of the user.
    /// ELI18: The user goes back to now. Nothing is lost.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Rewind_ToTheCurrentTime_RestoresNothingAndKeepsTheOption()
    {
        // Arrange
        var c = new Collected();
        Simulation sim = Sim(Slope(), c);
        sim.Advance(1200);
        sim.SetOption(SimOptionKey.Coupling, 0.5);

        // Act
        double at = sim.Rewind(1200);
        double time = sim.Time;
        sim.Advance(1260);

        // Assert
        Assert.AreEqual(1200, at);
        Assert.AreEqual(1200, time);
        CollectionAssert.AreEqual(new double[] { 1200 }, c.Rewound);
        Assert.AreEqual(0.5, sim.Options.Coupling);
    }

    /// <summary>
    /// What:  line, area and backburn ignitions light their shapes at their times.
    /// Why:   only point fires light, and a backburn does nothing.
    /// ELI18: A fire can start as a point, a line or an area.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Ignite_LineAndArea_LightsTheirShapesAtTheirTimes()
    {
        // Arrange
        Simulation sim = Sim(Synthetic(extent: 2400, embers: false));
        sim.Ignite(new Ignition { Id = "line", Kind = IgnitionKind.Line, Points = [(-600, -600), (-600, 600)], Time = 0, Origin = IgnitionOrigin.Observed });
        sim.Ignite(new Ignition { Id = "area", Kind = IgnitionKind.Area, Points = [(300, -900), (600, -900), (600, -600), (300, -600)], Time = 120, Origin = IgnitionOrigin.Backburn });

        // Act
        sim.Advance(180);

        // Assert
        SimStateView view = sim.StateView();
        float[] arrival = view.Fire.ArrivalTime;
        GridSpec g = view.Terrain.Grid;
        for (int y = -540; y <= 540; y += 90) Assert.IsLessThanOrEqualTo(1e-3, arrival[Grid.CellAt(g, -600, y)]);
        foreach ((double x, double y) in new[] { (450.0, -750.0), (330, -870), (570, -630) })
        {
            double ta = arrival[Grid.CellAt(g, x, y)];
            Assert.IsLessThanOrEqualTo(120 + 1e-3, ta);
            Assert.IsGreaterThan(0, ta);
        }
        Assert.AreEqual(float.PositiveInfinity, arrival[Grid.CellAt(g, 450, 300)]);
    }

    /// <summary>
    /// What:  in the 3-D tier the steps land on every 60 s and are never longer than 12 s.
    /// Why:   the minute tasks and the cards run at other times, and the run changes.
    /// ELI18: The detailed air takes small steps. A step ends exactly at each minute.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_StandardTier_LandsOnEveryMinute()
    {
        // Arrange
        Simulation sim = Sim(Synthetic(extent: 2400), tier: TierRequest.Standard);
        bool readyBefore = sim.IsReady;
        bool spunUp = sim.SpinUp();
        var seen = new List<double>();

        // Act
        for (int q = 0; q < 40; q++)
        {
            sim.Advance(sim.Time + 1);
            seen.Add(sim.Time);
        }

        // Assert
        Assert.IsFalse(readyBefore);
        Assert.IsTrue(spunUp);
        for (double m = 60; m <= Math.Floor(seen[^1] / 60) * 60; m += 60) CollectionAssert.Contains(seen, m);
        for (int q = 1; q < seen.Count; q++) Assert.IsLessThanOrEqualTo(SimParams.DtMaxS + 1e-9, seen[q] - seen[q - 1]);
    }

    // Results never depend on speed, display or statistics.

    /// <summary>A clock that only goes forward but jumps about: 0 to 40 ms per read, and now and then a 5 s stall.</summary>
    static Func<double> WildClock(uint seed)
    {
        double now = 0;
        uint x = seed;
        return () =>
        {
            x = unchecked(x * 1664525 + 1013904223);
            return now += x % 7 == 0 ? 5000 : x % 41;
        };
    }

    static Func<double> SteadyClock()
    {
        double now = 0;
        return () => now += 1;
    }

    static (OrderedDictionary<double, uint> Hashes, EngineInfo? Info) HashesOf(ScenarioData sc, double chunk, double until,
        Func<double>? clock = null, bool? perfStats = null, TierRequest? tier = null)
    {
        var hashes = new OrderedDictionary<double, uint>();
        EngineInfo? info = null;
        var sim = new Simulation(sc, new SimulationOptions
        {
            Clock = clock, PerfStats = perfStats, Tier = tier, ExplainFactory = InsightEngine.Create,
            Hooks = new SimulationHooks
            {
                Snapshot = snap =>
                {
                    hashes[snap.Time] = Hash.SnapshotHash(snap);
                    info = snap.Engine;
                },
            },
        });
        for (double t = chunk; t < until + chunk; t += chunk) sim.Advance(Math.Min(t, until));
        return (hashes, info);
    }

    static ScenarioData Minutes(double extent) => Synthetic([PointIgnition("a", -300, 0, 0, 60)], extent);

    /// <summary>
    /// What:  the statistics, the clock and the size of the pieces asked for do not change a picture.
    /// Why:   the fire on a slow device differs from the fire on a fast one.
    /// ELI18: A slow computer shows the same fire as a fast computer.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_OtherClocksAndPieces_GivesTheSameHashes()
    {
        // Arrange
        ScenarioData sc = Minutes(2400);
        var reference = HashesOf(sc, 1800, 1800, perfStats: false);

        // Act
        var steady = HashesOf(sc, 60, 1800, SteadyClock());
        var wild = HashesOf(sc, 700, 1800, WildClock(7));
        var wild2 = HashesOf(sc, 250, 1800, WildClock(12345));

        // Assert
        Assert.IsNull(reference.Info!.Perf); // off means off
        Assert.HasCount(30, reference.Hashes);
        foreach (var run in new[] { steady, wild, wild2 })
        {
            CollectionAssert.AreEqual(reference.Hashes.Keys.ToArray(), run.Hashes.Keys.ToArray());
            foreach (var (t, h) in reference.Hashes) Assert.AreEqual(h, run.Hashes[t], $"t={t}");
        }
        Assert.IsNotNull(steady.Info!.Perf!.Step.MedianMs);
        Assert.IsGreaterThan(0, wild.Info!.Perf!.Step.Over250);
        Assert.AreEqual(0, steady.Info.Perf.Step.Over250);
        Assert.IsGreaterThan(steady.Info.Perf.Step.MaxMs!.Value, wild.Info.Perf.Step.MaxMs!.Value);
    }

    /// <summary>
    /// What:  a run in wall-clock pieces, as the host asks for it, and a rewind in it give the same pictures.
    /// Why:   a piece that ends in the middle of a minute changes the next step.
    /// ELI18: The program works in small pieces of time. The result does not change.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    [DataRow(3u, 25.0)]
    [DataRow(99u, 400.0)]
    public void Advance_WallClockDeadlines_GivesTheSameHashes(uint seed, double chunkMs)
    {
        // Arrange
        ScenarioData sc = Minutes(2400);
        var reference = HashesOf(sc, 1800, 1800, perfStats: false).Hashes;
        Func<double> clock = WildClock(seed);
        var hashes = new OrderedDictionary<double, uint>();
        var sim = new Simulation(sc, new SimulationOptions
        {
            Clock = clock, ExplainFactory = InsightEngine.Create, Hooks = new SimulationHooks { Snapshot = s => hashes[s.Time] = Hash.SnapshotHash(s) },
        });
        int pieces = 0;

        // Act
        while (!sim.Advance(1800, clock() + chunkMs)) Assert.IsLessThan(100_000, ++pieces, "no progress");
        var first = new OrderedDictionary<double, uint>(hashes);
        hashes.Clear();
        sim.Rewind(900);
        while (!sim.Advance(1800, clock() + chunkMs)) Assert.IsLessThan(200_000, ++pieces, "no progress");

        // Assert
        Assert.IsGreaterThan(1, pieces);
        foreach (var (t, h) in reference) Assert.AreEqual(h, first[t], $"t={t}");
        Assert.IsNotEmpty(hashes);
        foreach (var (t, h) in hashes) Assert.AreEqual(reference[t], h, $"after a rewind, t={t}");
    }

    /// <summary>
    /// What:  in the standard tier, the clock does not change a picture.
    /// Why:   the 3-D air or its spin-up reads the wall clock.
    /// ELI18: The detailed air also gives the same result on a slow computer.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Advance_StandardTierWithAWildClock_GivesTheSameHashes()
    {
        // Arrange
        ScenarioData sc = Minutes(1500);
        var reference = HashesOf(sc, 600, 600, perfStats: false, tier: TierRequest.Standard);

        // Act
        var wild = HashesOf(sc, 180, 600, WildClock(5), tier: TierRequest.Standard);

        // Assert
        Assert.HasCount(10, reference.Hashes);
        foreach (var (t, h) in reference.Hashes) Assert.AreEqual(h, wild.Hashes[t], $"t={t}");
        Assert.IsNotNull(wild.Info!.Perf!.Quality.LimitedBy);
    }

    /// <summary>
    /// What:  after a run, the memory report measures each large part and every picture carries the figures.
    /// Why:   a failure of the measurement is caught, so the statistics screen would lose its memory figures silently.
    /// ELI18: The program can say how much memory each part uses.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void MemoryReport_AfterARun_MeasuresThePartsAndReachesThePicture()
    {
        // Arrange
        var c = new Collected();
        Simulation sim = Sim(Slope(), c);
        sim.Advance(600);

        // Act
        SimMemoryReport report = sim.MemoryReport();
        EngineMemoryInfo? shown = sim.Snapshot().Engine!.Memory;

        // Assert
        Assert.HasCount(9, report.Parts);
        foreach (SimMemoryPart part in new[] { SimMemoryPart.Scenario, SimMemoryPart.Fuel, SimMemoryPart.Fire, SimMemoryPart.Moisture, SimMemoryPart.Atmosphere, SimMemoryPart.Embers })
            Assert.IsGreaterThan(0, report.Parts[part], $"{part}");
        Assert.AreEqual(report.Parts.Values.Sum(), report.TotalBytes);
        Assert.IsNotNull(shown);
        Assert.IsGreaterThan(0, shown.TotalBytes);
    }
}
