// The Head fire figure after the fire has stopped (claim C-HEAD-TILE, finding F3 of docs/validity). Not in the TypeScript.
using System.IO.Compression;
using System.Text.Json;
using Fs.Explain;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;

namespace Fs.Solver.Tests.SimRuns;

[TestClass]
public sealed class HeadFireStopTests
{
    const double WetFrom = 1200;

    static List<SimSnapshot> Pictures(ScenarioData scenario, double until, HeadFireRule rule, Action<float[], float[], double>? moisture, TierRequest tier = TierRequest.Fast)
    {
        var snaps = new List<SimSnapshot>();
        var sim = new Simulation(scenario, new SimulationOptions
        {
            Tier = tier, HeadFire = rule, MinSnapshotWallMs = 0, ExplainFactory = InsightEngine.Create,
            TestHooks = new SimulationTestHooks { Moisture = moisture }, Hooks = new SimulationHooks { Snapshot = snaps.Add },
        });
        sim.SpinUp();
        sim.Advance(until);
        return snaps;
    }

    /// <summary>Dry forest burns for 20 minutes. Then the litter is soaked and the fire stops.</summary>
    static List<SimSnapshot> Soaked(HeadFireRule rule) =>
        Pictures(Scenarios.Synthetic([Scenarios.PointIgnition("a", -300, 0)], embers: false, duration: 7200), 7200, rule, (m, _, t) => Array.Fill(m, t < WetFrom ? 5f : 100f));

    static readonly Lazy<List<SimSnapshot>> Now = new(() => Soaked(HeadFireRule.Moving));
    static readonly Lazy<List<SimSnapshot>> AsInTypeScript = new(() => Soaked(HeadFireRule.AsInTypeScript));

    /// <summary>
    /// What:  in this run the fire has stopped, and with the rule of the TypeScript a speed is still shown.
    /// Why:   the next test would pass on a fire that never had the fault.
    /// ELI18: The old rule shows a wrong speed in this run. So the run is a good test of the new rule.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Stats_StoppedFireWithTheOldRule_KeepsASpeed()
    {
        // Arrange
        SimSnapshot[] late = [.. AsInTypeScript.Value.Where(s => s.Time >= 5400)];

        // Act
        bool stopped = late.All(s => s.Stats.BurningCells == 0 && s.Stats.BurntAreaHa == late[^1].Stats.BurntAreaHa && s.Stats.BurntAreaHa > 0);

        // Assert
        Assert.IsTrue(stopped && late.All(s => s.Stats.HeadRos > 0), $"stopped {stopped}, head fire {late[^1].Stats.HeadRos} m/s");
    }

    /// <summary>
    /// What:  the head fire speed is 0 in every picture after the fire has stopped.
    /// Why:   the screen shows the speed of a fire that does not move any more.
    /// ELI18: The fire has stopped. The program must not show a speed.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Stats_StoppedFire_ShowsNoSpeed()
    {
        // Arrange
        SimSnapshot[] late = [.. Now.Value.Where(s => s.Time >= 5400)];

        // Act
        double shown = late.Max(s => s.Stats.HeadRos);

        // Assert
        Assert.AreEqual(0, shown);
    }

    /// <summary>
    /// What:  while the fire grows, a speed is shown, and it is never above that of the old rule.
    /// Why:   "not moving" on a fire that moves would be worse than the fault that was corrected.
    /// ELI18: The fire moves. The program must show a speed.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Stats_GrowingFire_ShowsASpeed()
    {
        // Arrange
        var old = AsInTypeScript.Value.ToDictionary(s => s.Time, s => s.Stats.HeadRos);

        // Act
        SimSnapshot[] wrong = [.. Now.Value.Where(s => s.Time is > 0 and < WetFrom && !(s.Stats.HeadRos > 0 && s.Stats.HeadRos <= old[s.Time]))];

        // Assert
        Assert.AreEqual("", string.Join(' ', wrong.Select(s => $"{s.Time}:{s.Stats.HeadRos}")));
    }

    /// <summary>
    /// What:  in every picture of a real landscape with a burning cell, the head fire has the speed and direction of the old rule.
    /// Why:   a first version of the rule also lowered the speed of fires that still moved. Too low a speed is the unsafe error.
    /// ELI18: The new rule is only for a fire that has stopped. It must not change the speed of a fire that burns.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Stats_BurningFire_ShowsTheSpeedOfTheOldRule()
    {
        // Arrange
        ScenarioData sc = DemoScenarios.WithIgnitions(
            DemoScenarios.Demo(startCivil: (2025, 12, 20, 14), extent: 3000, tier: TierRequest.Fast, duration: 3600),
            [Scenarios.PointIgnition("escarpment", -800, 300, 0, 60)], o => { o.SnapshotInterval = 60; o.Seed = 11; });

        // Act
        List<SimSnapshot> now = Pictures(sc, 1800, HeadFireRule.Moving, null), old = Pictures(sc, 1800, HeadFireRule.AsInTypeScript, null);

        // Assert
        SimStats[] burning = [.. now.Select(s => s.Stats).Where(s => s.BurningCells > 0)];
        Assert.IsGreaterThan(20, burning.Length);
        Assert.AreEqual(
            string.Join(' ', old.Select(s => s.Stats).Where(s => s.BurningCells > 0).Select(s => $"{s.Time}:{s.HeadRos}/{s.HeadDir}")),
            string.Join(' ', burning.Select(s => $"{s.Time}:{s.HeadRos}/{s.HeadDir}")));
    }

    /// <summary>
    /// What:  the two rules give the same pictures, except for the statistics and the insight cards.
    /// Why:   to read the speed would change the fire.
    /// ELI18: The rule changes numbers and cards on the screen. It does not change the fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void Snapshot_TwoHeadFireRules_GiveTheSameFire()
    {
        // Arrange
        List<SimSnapshot> a = Now.Value, b = AsInTypeScript.Value;

        // Act
        string[] parts = [.. a.Zip(b).SelectMany(p => Run.Parts(p.First, p.Second)).Distinct()];

        // Assert
        Assert.AreEqual("", string.Join(' ', parts.Except(["stats", "insights"])));
    }

    /// <summary>
    /// What:  once nothing burns, the insight cards get the same head fire speed as the figure on the screen.
    /// Why:   a card would give the speed of a fire that has stopped, beside a figure that says "no active head".
    /// ELI18: The card and the figure are about the same fire. They must agree.
    /// </summary>
    [TestMethod]
    [TestCategory("Sim")]
    public void StateView_NothingBurns_HasTheSpeedOfTheFigure()
    {
        // Arrange
        var sim = new Simulation(
            Scenarios.Synthetic([Scenarios.PointIgnition("a", -300, 0)], embers: false, duration: 7200),
            new SimulationOptions
            {
                Tier = TierRequest.Fast, MinSnapshotWallMs = 0, ExplainFactory = InsightEngine.Create,
                TestHooks = new SimulationTestHooks { Moisture = (m, _, t) => Array.Fill(m, t < WetFrom ? 5f : 100f) },
            });
        sim.SpinUp();
        var pairs = new List<(double Figure, double Card)>();

        // Act
        for (double t = 600; t <= 5400; t += 600)
        {
            sim.Advance(t);
            SimStats s = sim.Snapshot().Stats;
            if (s.BurningCells == 0) pairs.Add((s.HeadRos, sim.StateView().HeadOnceNothingBurns!().Ros));
        }

        // Assert
        Assert.IsTrue(pairs.Count > 0 && pairs.All(p => p.Figure == p.Card), string.Join(' ', pairs));
    }

    /// <summary>
    /// What:  the random stress cases of the validity checks (FS_FUZZ, written by ts-export/fuzz/run.mjs): no speed is left after
    ///        the fire has stopped, and "no speed" is never followed by growth of the edge in the next minute.
    /// Why:   one made-up fire says little about steep, wet, windy or broken ground.
    /// ELI18: We try hundreds of strange fires. Each speed on the screen must agree with the fire.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    public void Stats_RandomFires_AgreeWithTheMoveOfTheEdge()
    {
        // Arrange
        if (Environment.GetEnvironmentVariable("FS_FUZZ") is not { Length: > 0 } folder) { Assert.Inconclusive("No cases: set FS_FUZZ."); return; }
        string[] cases = [.. Directory.GetFiles(folder, "*.bin.gz").Order(StringComparer.Ordinal)];
        var lines = new List<string>();
        int oldLeft = 0, left = 0, silent = 0;

        // Act
        foreach (string file in cases)
        {
            using JsonDocument about = JsonDocument.Parse(File.ReadAllText(file.Replace(".bin.gz", ".json")));
            JsonElement o = about.RootElement;
            double cell = o.GetProperty("cellM").GetDouble(), until = o.GetProperty("durationS").GetDouble();
            float? pct = o.GetProperty("moisturePct").ValueKind == JsonValueKind.Null ? null : o.GetProperty("moisturePct").GetSingle();
            double[] lit = [.. o.GetProperty("ignitions").EnumerateArray().Select(x => x.GetDouble())];
            TierRequest tier = o.GetProperty("tier").GetString() == "standard" ? TierRequest.Standard : TierRequest.Fast;
            Action<float[], float[], double>? hook = pct is { } p ? (m, _, _) => Array.Fill(m, p) : null;
            (int Left, int Silent, string First) Look(HeadFireRule rule)
            {
                using var gz = new GZipStream(File.OpenRead(file), CompressionMode.Decompress);
                var bytes = new MemoryStream();
                gz.CopyTo(bytes);
                return Judge(Pictures(((ToWorker.Init)Codec.DecodeMessage(bytes.ToArray())).Scenario, until, rule, hook, tier), cell, lit);
            }
            var before = Look(HeadFireRule.AsInTypeScript);
            var now = Look(HeadFireRule.Moving);
            if (before.Left > 0) oldLeft++;
            if (now.Left > 0) left++;
            if (now.Silent > 0) silent++;
            if (before.Left > 0 || now.Left > 0 || now.Silent > 0) lines.Add($"{Path.GetFileName(file)}: left {before.Left} -> {now.Left}, silent {now.Silent} {now.First}");
        }
        Console.WriteLine($"{cases.Length} cases; a speed left after the stop in {oldLeft} with the old rule, {left} now; no speed on a moving fire in {silent}\n{string.Join('\n', lines)}");

        // Assert
        Assert.IsTrue(cases.Length > 0 && left == 0 && silent == 0, $"{cases.Length} cases, {left} with a speed left, {silent} silent\n{string.Join('\n', lines)}");
    }

    /// <summary>
    /// Left: pictures with a speed and no burning cell, after which the fire does not grow in the time that this speed needs for 5
    /// cells (finding F3, src/sim/validation/fuzzCases.ts). Silent: pictures of a fire with no speed, after which the area grows
    /// before the next picture with no new ignition and no spot fire.
    /// </summary>
    static (int Left, int Silent, string First) Judge(List<SimSnapshot> snaps, double cell, double[] lit)
    {
        int left = 0, silent = 0;
        string first = "";
        for (int i = 0; i < snaps.Count; i++)
        {
            SimStats s = snaps[i].Stats;
            if (s.HeadRos > 0 && s.BurningCells == 0)
            {
                double until = s.Time + 5 * cell / s.HeadRos;
                if (snaps.Exists(x => x.Time >= until) && !snaps.Exists(x => x.Time > s.Time && x.Time <= snaps.First(y => y.Time >= until).Time && x.Stats.BurntAreaHa > s.BurntAreaHa))
                {
                    left++;
                    if (first == "") first = $"t {s.Time} speed {s.HeadRos}";
                }
            }
            if (s.HeadRos == 0 && s.BurntAreaHa > 0 && i + 1 < snaps.Count)
            {
                SimStats next = snaps[i + 1].Stats;
                if (next.BurntAreaHa > s.BurntAreaHa && next.SpotFires == s.SpotFires && !lit.Any(t => t >= s.Time && t <= next.Time))
                {
                    silent++;
                    if (first == "") first = $"t {s.Time} silent, {s.BurntAreaHa} to {next.BurntAreaHa} ha, burning {s.BurningCells}";
                }
            }
        }
        return (left, silent, first);
    }
}
