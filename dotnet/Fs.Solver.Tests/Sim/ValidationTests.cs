// src/sim/validation.test.ts: the coupled model on the bundled demo sites, built offline by the scenario builder.
//  A. Katoomba, preset 'hot-nw-sw-change', a fire below the Narrow Neck cliffs, 3 h in the fast and the standard tier.
//  B. Black Summer replay 'gospers-2019-12-19' (fast tier, 3 h).
//  C. Calm night preset 'calm-night-katabatic': fast tier 20:00 to 03:00, standard tier 01:00 to 03:00.
// The runs are shared by the tests of a group and are long: the class is one WholeRun group.
using System.Diagnostics;
using System.Text.RegularExpressions;
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Sim;
using static Fs.Solver.Tests.SimRuns.DemoScenarios;
using static Fs.Solver.Tests.SimRuns.Scenarios;
using ScenarioWeather = Fs.Solver.Scenario.Weather;

namespace Fs.Solver.Tests.SimRuns;

[TestClass]
[DoNotParallelize]
public sealed class ValidationTests
{
    const double IgnX = -2170;
    const double IgnY = 900;
    const int Hours = 3;

    sealed class Result
    {
        public required Run Run { get; init; }
        public required ScenarioData Scenario { get; init; }
        public required double WallS { get; init; }
        public required double InitS { get; init; }
        public required SimPerf Perf { get; init; }
        /// <summary>The hashes of every whole snapshot, by time: without the speed figure, and also without the cards.</summary>
        public required Dictionary<double, (uint Cards, uint NoCards)> Hashes { get; init; }
        public SimSnapshot At(double t) => Run.Snaps[t];
    }

    // The runs share the process with the other tests: of a snapshot before the end only the figures, the cards and the
    // spot fires are kept, with the hashes of the whole.
    static Func<SimSnapshot, SimSnapshot> Keep(double until, Dictionary<double, (uint, uint)> hashes) => s =>
    {
        hashes[s.Time] = (Hash.SnapshotHash(s, ["stats.msPerSimMinute"]), Hash.SnapshotHash(s, ["stats.msPerSimMinute", "insights"]));
        if (s.Time == until) return s;
        SimSnapshot light = s.Copy();
        light.Fire = null!;
        light.Moisture = null!;
        light.Atmosphere = null;
        light.Embers = null!;
        light.Layers = null;
        light.FireWind = null;
        return light;
    };

    static readonly Dictionary<string, Result> Results = [];

    static Result RunOnce(string key, Func<ScenarioData> scenario, TierRequest tier, double until)
    {
        lock (Results)
        {
            if (Results.TryGetValue(key, out Result? known)) return known;
            ScenarioData sc = scenario();
            var clock = Stopwatch.StartNew();
            var hashes = new Dictionary<double, (uint, uint)>();
            Run run = Run.Start(sc, new SimulationOptions { Tier = tier }, Keep(until, hashes));
            double initS = clock.Elapsed.TotalSeconds;
            run.Sim.SpinUp();
            clock.Restart();
            run.Sim.Advance(until);
            double wallS = clock.Elapsed.TotalSeconds;
            var result = new Result { Run = run, Scenario = sc, WallS = wallS, InitS = initS, Perf = run.Sim.Perf(), Hashes = hashes };
            Console.WriteLine($"[validation] {key}: init {initS:F2} s, {wallS:F1} s for {result.Perf.SimSeconds / 3600:F2} h, {result.Perf.Steps} steps");
            Results[key] = result;
            return result;
        }
    }

    static Result Escarpment(string tier) => RunOnce($"katoomba-{tier}", () =>
    {
        ScenarioData b = Demo(startCivil: (2025, 12, 20, 14), duration: Hours * 3600);
        return WithIgnitions(b, [PointIgnition("escarpment", IgnX, IgnY, 0, 60)]);
    }, tier == "fast" ? TierRequest.Fast : TierRequest.Standard, Hours * 3600);

    static Result Gospers() => RunOnce("gospers", () =>
    {
        ScenarioData b = Demo(site: "gospers", replay: "gospers-2019-12-19", duration: 3 * 3600);
        // First dry-forest cell west of the centre.
        double x = -2000;
        for (int q = 0; q < 60; q++, x += 30)
            if (b.Fuel.Type[CellOf(b.Terrain, x, 0)] == 4) break;
        return WithIgnitions(b, [PointIgnition("gospers", x, 0, 0, 60)]);
    }, TierRequest.Fast, 3 * 3600);

    static Result NightFast() => RunOnce("night-fast", () =>
    {
        ScenarioData night = Demo(preset: "calm-night-katabatic", startCivil: (2025, 3, 15, 20), duration: 7 * 3600);
        return WithIgnitions(night, [PointIgnition("night", IgnX, IgnY, 0, 60)]);
    }, TierRequest.Fast, 7 * 3600);

    static Result NightStandard() => RunOnce("night-standard", () =>
    {
        ScenarioData late = Demo(preset: "calm-night-katabatic", startCivil: (2025, 3, 16, 1), duration: 2 * 3600);
        return WithIgnitions(late, [PointIgnition("night-std", IgnX, IgnY, 0, 60)]);
    }, TierRequest.Standard, 2 * 3600);

    static double Median(List<double> v)
    {
        if (v.Count == 0) return double.NaN;
        double[] s = [.. v.Order()];
        return s[s.Length >> 1];
    }

    static WeatherHour WeatherAt(Result r, double seconds) => ScenarioWeather.WeatherAt(r.Scenario.Weather, r.Scenario.StartTime + seconds * 1000);

    /// <summary>
    /// What:  a fire below the escarpment in dry forest grows each hour and passes 100 ha in three hours under an
    ///        extreme afternoon, on both tiers.
    /// Why:   the fire stops spreading in the coupled model and every unit test still passes.
    /// ELI18: A fire on a hot windy day must get bigger each hour.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    [DataRow("fast")]
    [DataRow("standard")]
    public void Advance_EscarpmentFire_GrowsEveryHourToALargeFire(string tier)
    {
        // Arrange
        Result r = Escarpment(tier);
        int k = CellOf(r.Scenario.Terrain, IgnX, IgnY);
        Assert.IsGreaterThan(15f, r.Scenario.Terrain.SlopeDeg[k]);
        Assert.AreEqual(4, r.Scenario.Fuel.Type[k]);

        // Act
        double[] area = [.. new double[] { 3600, 7200, 10800 }.Select(t => r.At(t).Stats.BurntAreaHa)];
        SimStats last = r.At(10800).Stats;

        // Assert
        Console.WriteLine($"{tier}: burnt area {string.Join(" -> ", area.Select(a => a.ToString("F0")))} ha, perimeter {last.PerimeterKm:F1} km");
        Assert.IsGreaterThan(5, area[0]);
        Assert.IsGreaterThan(area[0], area[1]);
        Assert.IsGreaterThan(area[1], area[2]);
        Assert.IsGreaterThan(100, area[2]);
        Assert.IsGreaterThan(40, last.Ffdi);
        CollectionAssert.Contains(new[] { "High", "Extreme", "Catastrophic" }, last.FireDangerRating);
    }

    /// <summary>
    /// What:  the head rate of spread stays under the level-set cap, and the spread aligned with the wind is that of
    ///        an extreme forest day.
    /// Why:   a units mistake makes the fire ten times too fast or too slow.
    /// ELI18: The front of the fire moves at a believable speed.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    [DataRow("fast")]
    [DataRow("standard")]
    public void Advance_EscarpmentFire_HasAPlausibleHeadRateOfSpread(string tier)
    {
        // Arrange
        Result r = Escarpment(tier);
        double cap = SpreadParams.Default.LevelSet.RosMaxMs;
        SimSnapshot snap = r.At(10800);
        FireField f = snap.Fire;

        // Act
        var v = new List<double>();
        for (int k = 0; k < f.ArrivalTime.Length; k++)
        {
            double ta = f.ArrivalTime[k];
            if (!(ta <= snap.Time) || ta < 1200 || f.Driver[k] == (byte)SpreadDriver.Spotting) continue;
            WeatherHour w = WeatherAt(r, ta);
            if (Math.Abs(Units.AngleDiffDeg(f.SpreadDir[k], w.WindDir10 + 180)) <= 30) v.Add(3.6 * f.Ros[k]);
        }
        v.Sort();
        double p90 = v.Count > 0 ? v[(int)Math.Floor(0.9 * (v.Count - 1))] : double.NaN;
        double p50 = v.Count > 0 ? v[v.Count >> 1] : double.NaN;

        // Assert
        Console.WriteLine($"{tier}: head-aligned rate of spread p50 {p50:F2} km/h, p90 {p90:F2} km/h (n {v.Count})");
        foreach (SimSnapshot s in r.Run.Snaps.Values) Assert.IsLessThanOrEqualTo(cap + 1e-6, s.Stats.HeadRos);
        Assert.IsGreaterThan(50, v.Count);
        Assert.IsGreaterThan(0.3, p50);
        Assert.IsGreaterThan(1, p90);
        Assert.IsLessThan(3.6 * cap + 1e-6, p90);
    }

    /// <summary>
    /// What:  cells burnt upslope spread faster than cells burnt downslope, for each alignment with the wind that has
    ///        enough cells.
    /// Why:   the slope term is lost or has the wrong sign in the coupled model.
    /// ELI18: Fire climbs a hill faster than it goes down.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    [DataRow("fast")]
    [DataRow("standard")]
    public void Advance_EscarpmentFire_SpreadsFasterUpslopeThanDownslope(string tier)
    {
        // Arrange
        Result r = Escarpment(tier);
        Fs.Solver.Core.Terrain t = r.Scenario.Terrain;
        SimSnapshot snap = r.At(10800);
        FireField f = snap.Fire;
        var up = new List<double>[] { [], [], [], [] };
        var down = new List<double>[] { [], [], [], [] };

        // Act
        for (int k = 0; k < f.ArrivalTime.Length; k++)
        {
            double ta = f.ArrivalTime[k];
            if (!(ta <= snap.Time) || ta < 600 || f.Driver[k] == (byte)SpreadDriver.Spotting) continue;
            double dir = f.SpreadDir[k];
            if (!double.IsFinite(dir)) continue;
            var (ux, uy) = Units.AzimuthToUnit(dir);
            double th = Math.Atan(t.Dzdx[k] * ux + t.Dzdy[k] * uy) * 180 / Math.PI;
            double a = Math.Cos(Units.AngleDiffDeg(dir, WeatherAt(r, ta).WindDir10 + 180) * Math.PI / 180);
            int b = (int)Math.Min(3, Math.Floor((a + 1) * 2));
            if (th > 10) up[b].Add(f.Ros[k]);
            else if (th < -10) down[b].Add(f.Ros[k]);
        }
        int[] usable = [.. Enumerable.Range(0, 4).Where(i => up[i].Count >= 30 && down[i].Count >= 30)];
        double pooled = Median([.. up.SelectMany(x => x)]) / Median([.. down.SelectMany(x => x)]);

        // Assert
        Console.WriteLine($"{tier}: pooled upslope/downslope ratio {pooled:F2}, usable alignment bins {usable.Length}");
        Assert.IsGreaterThanOrEqualTo(2, usable.Length);
        foreach (int i in usable) Assert.IsGreaterThan(Median(down[i]), Median(up[i]), $"alignment bin {i}");
        Assert.IsGreaterThan(1.5, pooled);
    }

    /// <summary>
    /// What:  the fire starts spot fires mostly downwind of their sources, some more than 300 m away, with more than
    ///        100 embers in flight.
    /// Why:   embers are made and never land, or land against the wind.
    /// ELI18: Burning pieces fly with the wind and start new fires ahead.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    [DataRow("fast")]
    [DataRow("standard")]
    public void Advance_EscarpmentFire_SpotsDownwindWithEmbersInFlight(string tier)
    {
        // Arrange
        Result r = Escarpment(tier);
        SimSnapshot last = r.At(10800);

        // Act
        SpotFire[] spots = last.SpotFires;
        int maxEmbers = r.Run.Snaps.Values.Max(s => s.Stats.ActiveEmbers);
        int downwind = 0, withSource = 0;
        foreach (SpotFire s in spots)
        {
            if (s.SourceX is not double sx || s.SourceY is not double sy) continue;
            withSource++;
            var (ux, uy) = Units.AzimuthToUnit(WeatherAt(r, s.Time).WindDir10 + 180);
            if ((s.X - sx) * ux + (s.Y - sy) * uy > 0) downwind++;
        }
        double[] travel = [.. spots.Select(s => s.Travel).Order()];

        // Assert
        Console.WriteLine($"{tier}: {spots.Length} spot fires ({downwind}/{withSource} downwind), most embers {maxEmbers}");
        Assert.IsGreaterThan(100, maxEmbers);
        Assert.IsGreaterThanOrEqualTo(3, spots.Length);
        Assert.IsGreaterThanOrEqualTo(0.7, (double)downwind / Math.Max(1, withSource));
        Assert.IsGreaterThan(300, travel[^1]);
    }

    /// <summary>
    /// What:  the run raises at least six kinds of insight cards, among them an upslope run, spotting and the wind change.
    /// Why:   the explanations fall silent in a real run while their own tests still pass.
    /// ELI18: The app tells the person what the fire does.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    [DataRow("fast")]
    [DataRow("standard")]
    public void Advance_EscarpmentFire_RaisesInsightsOfSeveralKinds(string tier)
    {
        // Arrange
        Result r = Escarpment(tier);
        Insight[] insights = [.. r.Run.Insights];

        // Act
        var kinds = insights.Select(i => i.Kind).ToHashSet();
        var forecast = r.Run.Sim.ForecastInsights.Select(i => i.Kind).ToHashSet();

        // Assert
        Console.WriteLine($"{tier}: insights {string.Join(", ", kinds)}; forecast {string.Join(", ", forecast)}");
        Assert.IsGreaterThanOrEqualTo(6, kinds.Count);
        Assert.Contains(InsightKind.UpslopeRun, kinds);
        Assert.IsTrue(kinds.Contains(InsightKind.Spotting) || kinds.Contains(InsightKind.SpotFire) || kinds.Contains(InsightKind.MassSpotting));
        Assert.IsTrue(kinds.Contains(InsightKind.WindChange) || forecast.Contains(InsightKind.WindChange));
        foreach (Insight i in insights)
        {
            Assert.IsGreaterThan(0, i.Title.Length);
            Assert.IsGreaterThanOrEqualTo(0, i.Time);
            Assert.IsLessThanOrEqualTo(Hours * 3600, i.Time);
        }
    }

    /// <summary>
    /// What:  "Why here?" gives a story with slope, wind or litter for a burnt escarpment cell, and an answer for a
    ///        cell ahead of the fire.
    /// Why:   the person clicks the map and reads nothing, or numbers that are not numbers.
    /// ELI18: A click on the map explains why the fire did that there.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    [DataRow("fast")]
    [DataRow("standard")]
    public void Explain_BurntAndUnburntCells_GivesACoherentNarrative(string tier)
    {
        // Arrange
        Result r = Escarpment(tier);
        Fs.Solver.Core.Terrain t = r.Scenario.Terrain;
        FireField f = r.At(10800).Fire;
        // The steepest burnt cell within 400 m of the ignition.
        int best = -1;
        for (int k = 0; k < f.ArrivalTime.Length; k++)
        {
            if (!(f.ArrivalTime[k] < float.PositiveInfinity)) continue;
            var (x, y) = CellXY(t, k);
            if (Math.Sqrt((x - IgnX) * (x - IgnX) + (y - IgnY) * (y - IgnY)) > 400) continue;
            if (best < 0 || t.SlopeDeg[k] > t.SlopeDeg[best]) best = k;
        }
        Assert.IsGreaterThanOrEqualTo(0, best);
        var (bx, by) = CellXY(t, best);

        // Act
        CellExplanation burnt = r.Run.Sim.Explain(bx, by);
        CellExplanation ahead = r.Run.Sim.Explain(3000, -3500);

        // Assert
        Assert.IsTrue(double.IsFinite(burnt.ArrivalTime));
        Assert.IsGreaterThan(0, burnt.Ros);
        Assert.AreNotEqual(SpreadDriver.None, burnt.Driver);
        Assert.IsGreaterThanOrEqualTo(3, burnt.Narrative.Length);
        StringAssert.Matches(string.Join(' ', burnt.Narrative), new Regex("slope|wind|litter", RegexOptions.IgnoreCase));
        Assert.IsGreaterThan(2, burnt.DeadFuelMoisture);
        Assert.IsLessThan(15, burnt.DeadFuelMoisture);
        Assert.IsTrue(double.IsFinite(ahead.Ros));
        Assert.IsGreaterThanOrEqualTo(1, ahead.Narrative.Length);
    }

    /// <summary>
    /// What:  rewinding the three hour run and running it again gives the same snapshots, bit for bit.
    /// Why:   a checkpoint forgets a part of the state and a rewound fire differs from the first one.
    /// ELI18: Go back in time and run again. The fire must do the same thing.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    [DataRow("fast")]
    [DataRow("standard")]
    public void Rewind_ThreeHourRun_RunsAgainBitForBit(string tier)
    {
        // Arrange
        Result r = Escarpment(tier);
        var first = new Dictionary<double, SimSnapshot>(r.Run.Snaps);
        var firstHashes = new Dictionary<double, (uint Cards, uint NoCards)>(r.Hashes);
        double target = Hours * 3600 - 2400; // restores the checkpoint before that

        // Act
        double checkpoint = r.Run.Sim.Rewind(target);
        r.Run.Sim.Advance(Hours * 3600);
        KeyValuePair<double, SimSnapshot>[] again = [.. r.Run.Snaps.Where(s => !ReferenceEquals(s.Value, first[s.Key]))];

        // Assert
        Assert.IsLessThan(target, checkpoint);
        Assert.IsGreaterThan(0, again.Length);
        Assert.IsGreaterThan(target, again[0].Key);
        for (int i = 0; i < again.Length; i++)
        {
            double t = again[i].Key;
            (uint Cards, uint NoCards) a = firstHashes[t], b = r.Hashes[t];
            Assert.AreEqual(i == 0 ? a.NoCards : a.Cards, i == 0 ? b.NoCards : b.Cards, $"t={t}");
        }
    }

    /// <summary>
    /// What:  the run stays within three times the time budget of its tier per simulated hour, and starts in under 10 s.
    /// Why:   the engine becomes much slower and the app can no longer keep up.
    /// ELI18: The computer must work the fire out fast enough.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    [TestCategory("Performance")]
    [DataRow("fast", 3.75)]
    [DataRow("standard", 10.0)]
    public void Advance_EscarpmentFire_MeetsThePerformanceBudget(string tier, double gate)
    {
        // Arrange
        Result r = Escarpment(tier);

        // Act
        double perHour = r.WallS / (r.Perf.SimSeconds / 3600);

        // Assert
        Console.WriteLine($"{tier}: {perHour:F2} s per simulated hour (gate {gate} s/h, allowed three times)");
        Assert.IsLessThan(3 * gate, perHour);
        Assert.IsLessThan(10, r.InitS);
    }

    /// <summary>
    /// What:  the replay of 19 December 2019 runs with its drought state (KBDI 125, drought factor 10) and says that
    ///        its upper air is synthetic.
    /// Why:   the replay quietly uses another drought state, or presents made-up upper air as measured.
    /// ELI18: A past fire day starts with the dryness of that day.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    public void Constructor_GospersReplay_UsesItsDroughtStateAndFlagsSyntheticAir()
    {
        // Arrange
        Result r = Gospers();

        // Act
        double kbdi = r.Run.Sim.Kbdi;
        double factor = r.Run.Sim.DroughtFactor;
        string warnings = string.Join(' ', r.Scenario.Weather.Warnings ?? []);

        // Assert
        Assert.IsGreaterThan(122, kbdi);
        Assert.IsLessThan(128, kbdi);
        Assert.AreEqual(10, factor, 0.5);
        Assert.AreEqual(UpperAirSource.Synthetic, r.Scenario.Weather.UpperAirSource);
        StringAssert.Matches(warnings, new Regex("upper-air|synthetic", RegexOptions.IgnoreCase));
    }

    /// <summary>
    /// What:  under the replay weather the fire spreads, spots, runs hot and dry, and raises at least four kinds of card.
    /// Why:   the replay loses its extreme weather on the way into the engine.
    /// ELI18: The replay of a very bad day must give a very bad fire.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    public void Advance_GospersReplay_SpreadsSpotsAndRunsHot()
    {
        // Arrange
        Result r = Gospers();

        // Act
        SimStats last = r.At(10800).Stats;

        // Assert
        Assert.IsGreaterThan(50, last.BurntAreaHa);
        Assert.IsGreaterThan(r.At(3600).Stats.BurntAreaHa * 2, last.BurntAreaHa);
        Assert.IsGreaterThan(0, last.SpotFires);
        Assert.IsGreaterThan(30, last.Ffdi);
        Assert.IsGreaterThan(35, last.Weather.Temperature);
        Assert.IsLessThan(7, last.DeadFuelMoistureMean);
        Assert.IsGreaterThanOrEqualTo(4, r.Run.Insights.Select(i => i.Kind).Distinct().Count());
    }

    /// <summary>
    /// What:  through a calm night the fuel takes up moisture, the fire loses intensity and grows more slowly, and the
    ///        danger never reads Extreme.
    /// Why:   the night has no effect on the fire.
    /// ELI18: At night the air is damp. The fire slows down.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    public void Advance_CalmNightFast_SlowsTheFireAsFuelWetsUp()
    {
        // Arrange
        Result r = NightFast();
        SimStats At(double h) => r.At(h * 3600).Stats;

        // Act
        double early = Enumerable.Range(1, 6).Max(m => r.At(m * 300).Stats.MaxIntensity);
        double late = Enumerable.Range(1, 6).Max(m => r.At(6 * 3600 + m * 300).Stats.MaxIntensity);
        double growthEarly = At(2).BurntAreaHa - At(1).BurntAreaHa;
        double growthLate = At(7).BurntAreaHa - At(6).BurntAreaHa;
        var ratings = r.Run.Snaps.Values.Select(s => s.Stats.FireDangerRating).ToHashSet();

        // Assert
        Assert.IsGreaterThan(At(1).DeadFuelMoistureMean + 3, At(7).DeadFuelMoistureMean);
        Assert.IsLessThan(0.5 * early, late);
        Assert.IsLessThan(growthEarly, growthLate);
        Assert.IsFalse(ratings.Contains("Catastrophic") || ratings.Contains("Extreme"));
    }

    /// <summary>Share of slopes over 10 degrees whose background wind drains downslope at 0.5 to 3 m/s, and the valley floor.</summary>
    static (double Share, double ValleyMean) Katabatic(Result r)
    {
        var v = r.Run.Sim.StateView();
        Fs.Solver.Core.Terrain t = r.Scenario.Terrain;
        int n = 0, down = 0, vn = 0;
        double vs = 0;
        for (int k = 0; k < t.Elevation.Length; k++)
        {
            double u = v.WindBgU[k];
            double w = v.WindBgV[k];
            double sp = Math.Sqrt(u * u + w * w);
            if (t.SlopeDeg[k] > 10 && float.IsFinite(t.AspectDeg[k]))
            {
                n++;
                var (ax, ay) = Units.AzimuthToUnit(t.AspectDeg[k]);
                if (sp >= 0.5 && sp <= 3 && (u * ax + w * ay) / sp >= 0.5) down++;
            }
            if (v.Derived.HeightAboveValley[k] < 20 && t.SlopeDeg[k] < 5)
            {
                vn++;
                vs += sp;
            }
        }
        return ((double)down / n, vs / Math.Max(1, vn));
    }

    /// <summary>
    /// What:  at 03:00 on the fast tier most steep slopes drain downslope, the valley floor is calm, night cards are
    ///        raised and the stable layer is established.
    /// Why:   the night drainage disappears and the night looks like a weak day.
    /// ELI18: At night cold air flows down the hills.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    public void Advance_CalmNightFast_DrainsTheSlopes()
    {
        // Arrange
        Result r = NightFast();

        // Act
        var (share, valley) = Katabatic(r);
        var kinds = r.Run.Insights.Select(i => i.Kind).ToHashSet();
        double dTheta = r.Run.Sim.StateView().Night.DTheta;

        // Assert
        Console.WriteLine($"night fast: {100 * share:F0} % of slopes drain, valley floor {valley:F2} m/s, stable-night difference {dTheta:F2} K");
        Assert.IsGreaterThanOrEqualTo(0.6, share);
        Assert.IsLessThan(2, valley);
        Assert.IsTrue(kinds.Contains(InsightKind.KatabaticWind) || kinds.Contains(InsightKind.ThermalBelt));
        Assert.IsGreaterThan(3, dTheta);
    }

    /// <summary>
    /// What:  the 3-D air of the standard tier has its own drainage flows by 03:00, after its spin-up.
    /// Why:   the 3-D air never cools at night and only the simple air shows drainage.
    /// ELI18: The detailed air model also lets cold air flow down.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    public void Advance_CalmNightStandard_DrainsTheSlopesInThe3DAir()
    {
        // Arrange
        Result r = NightStandard();

        // Act
        var (share, valley) = Katabatic(r);
        var kinds = r.Run.Insights.Select(i => i.Kind).ToHashSet();

        // Assert
        Console.WriteLine($"night standard: {100 * share:F0} % of slopes drain, valley floor {valley:F2} m/s");
        Assert.AreEqual(QualityTier.Standard, r.Run.Sim.Tier);
        Assert.IsGreaterThanOrEqualTo(0.6, share);
        Assert.IsLessThan(2, valley);
        Assert.Contains(InsightKind.KatabaticWind, kinds);
    }
}
