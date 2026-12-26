// What each parameter changes on the recorded scenarios: the same whole run with the parameter off and on.
using Fs.Explain;
using Fs.Scenario;
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.SimRuns;

namespace Fs.Solver.Tests.Studies;

[TestClass]
[DoNotParallelize]
public sealed class ScenarioStudy
{
    private sealed record Result(float[] Arrival, double AreaHa, int Spots, double HeadKmh, uint Hash, OrderedDictionary<string, uint> Parts);

    private static Result Burn(string folder, Action<SpreadParams>? change, double? rewindTo)
    {
        var init = (ToWorker.Init)Codec.DecodeMessage(File.ReadAllBytes(Path.Combine(folder, "init.bin")));
        using var meta = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "meta.json")));
        double to = meta.RootElement.GetProperty("runToS").GetDouble();
        var sim = new Simulation(init.Scenario, new SimulationOptions { MinSnapshotWallMs = 0, ExplainFactory = InsightEngine.Create, Spread = change });
        sim.SpinUp();
        sim.Advance(to);
        if (rewindTo is double back)
        {
            sim.Rewind(back);
            sim.Advance(to);
        }
        SimStats st = sim.Stats();
        SimSnapshot last = sim.Snapshot();
        return new Result([.. last.Fire.ArrivalTime], st.BurntAreaHa, sim.SpotFires.Length, st.HeadRos * 3.6, Hash.SnapshotHash(last, ["stats.msPerSimMinute"]), Hash.SnapshotPartHashes(last));
    }

    /// <summary>
    /// What:  every 10 minutes: burnt area, head speed as shown, the speed of the front read from the arrival times, burnt cells on the edge of the map.
    /// Why:   the head speed at the end of a run can be that of the last flank, after the head has left the map.
    /// ELI18: We follow the fire during the run. We see when its fastest part leaves the map.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    [DataRow("warrumbungles6-fast-4h")]
    [DataRow("katoomba6-fast-4h")]
    public void Advance_HeadOverTime_WritesTheSeries(string scenario)
    {
        // Arrange
        StudyOut.Folder();
        StudyOut.Only($"head {scenario}");
        var init = (ToWorker.Init)Codec.DecodeMessage(File.ReadAllBytes(Path.Combine(WholeRun.Folder(scenario), "init.bin")));
        List<string> lines = ["scenario,rule,minutes,area_ha,burnt_share_of_what_can_burn,head_kmh,wind_kmh,wind_from,front_kmh_from_arrival_p99,cells_in_10_min,burnt_cells_on_the_edge"];

        // Act
        foreach (string rule in new[] { "today", "closing", "front" })
        {
            var sim = new Simulation(init.Scenario, new SimulationOptions { MinSnapshotWallMs = 0, ExplainFactory = InsightEngine.Create, Spread = GrassFireStudy.Rules[rule] });
            sim.SpinUp();
            for (int t = 600; t <= 14400; t += 600)
            {
                sim.Advance(t);
                SimStats st = sim.Stats();
                FireField f = sim.Snapshot().Fire;
                GridSpec g = f.Grid;
                float[] at = f.ArrivalTime;
                var speeds = new List<double>();
                int edge = 0;
                for (int k = 0; k < at.Length; k++)
                {
                    int i = k % g.Nx, j = k / g.Nx;
                    bool border = i == 0 || j == 0 || i == g.Nx - 1 || j == g.Ny - 1;
                    if (border && float.IsFinite(at[k])) edge++;
                    if (border || !(at[k] > t - 600 && at[k] <= t)) continue;
                    double dx = Math.Max(0, at[k] - Math.Min(at[k - 1], at[k + 1])), dy = Math.Max(0, at[k] - Math.Min(at[k - g.Nx], at[k + g.Nx]));
                    double slow = Math.Sqrt(dx * dx + dy * dy);
                    if (slow > 0) speeds.Add(g.CellSize / slow * 3.6);
                }
                speeds.Sort();
                lines.Add(string.Join(',', scenario, rule, t / 60, StudyOut.N(st.BurntAreaHa, "0.0"), StudyOut.N(at.Count(float.IsFinite) / (double)f.BurnState.Count(b => b != (byte)BurnState.NonFlammable), "0.000"), StudyOut.N(st.HeadRos * 3.6, "0.00"),
                    StudyOut.N(st.Weather.WindSpeed10 * 3.6, "0"), StudyOut.N(st.Weather.WindDir10, "0"), speeds.Count > 0 ? StudyOut.N(speeds[(int)(0.99 * (speeds.Count - 1))], "0.00") : "", speeds.Count, edge));
            }
        }

        // Assert
        StudyOut.Write($"head-{scenario}.csv", lines);
        Assert.HasCount(73, lines);
    }

    /// <summary>
    /// What:  burnt area of the fire of the Warrumbungle Range before it reaches the edge of the map, with fire cells of 30 and 20 m (the smallest that the level allows), without and with the
    ///        corrections of the front. No embers; the same first circle of 60 m for all cells.
    /// Why:   on real ground no exact fire is known. The better scheme is the one that gives the same fire with small and with large cells.
    /// ELI18: We burn the same hills with large and with small squares. A good calculation gives nearly the same fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    public void Advance_RealHillsWithSmallerCells_WritesTheArea()
    {
        // Arrange
        StudyOut.Folder();
        StudyOut.Only("cells warrumbungles");
        Ignition first = ((ToWorker.Init)Codec.DecodeMessage(File.ReadAllBytes(Path.Combine(WholeRun.Folder("warrumbungles6-fast-4h"), "init.bin")))).Scenario.Ignitions[0];
        List<string> lines = ["cell_m,rule,minutes,area_ha,burnt_cells_on_the_edge"];

        // Act
        foreach (double cell in new double[] { 30, 20 })
        {
            ScenarioData s = DemoScenarios.WithIgnitions(
                DemoScenarios.Demo("warrumbungles", extent: 6000, tier: TierRequest.Fast, duration: 4 * 3600, options: new SimOptionsPatch { FireCellSize = cell }),
                [Scenarios.PointIgnition("a", first.Points[0].X, first.Points[0].Y, 0, 60)], o => o.Embers = false);
            GridSpec g = s.Terrain.Grid;
            foreach (string rule in new[] { "today", "front" })
            {
                var sim = new Simulation(s, new SimulationOptions { MinSnapshotWallMs = 0, ExplainFactory = InsightEngine.Create, Spread = GrassFireStudy.Rules[rule] });
                sim.SpinUp();
                for (int t = 900; t <= 5400; t += 900)
                {
                    sim.Advance(t);
                    float[] at = sim.Snapshot().Fire.ArrivalTime;
                    int edge = Enumerable.Range(0, at.Length).Count(k => float.IsFinite(at[k]) && (k % g.Nx == 0 || k % g.Nx == g.Nx - 1 || k < g.Nx || k >= at.Length - g.Nx));
                    lines.Add(string.Join(',', StudyOut.N(g.CellSize), rule, t / 60, StudyOut.N(at.Count(float.IsFinite) * g.CellSize * g.CellSize / 1e4, "0.0"), edge));
                }
            }
        }

        // Assert
        StudyOut.Write("cells-warrumbungles.csv", lines);
        Assert.HasCount(25, lines);
    }

    /// <summary>
    /// What:  the wall time of a recorded scenario without and with the corrections of the front, five times each, one after the other in turn.
    /// Why:   the corrections turn off the vector form of the front solver, and nobody would know what that costs.
    /// ELI18: We measure how much longer the calculation takes with the corrections.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba6-fast-4h")]
    [DataRow("katoomba3-standard")]
    public void Advance_FrontCorrections_WritesTheTime(string scenario)
    {
        // Arrange
        StudyOut.Folder();
        StudyOut.Only(scenario);
        string folder = WholeRun.Folder(scenario);
        List<string> lines = ["scenario,rule,turn,wall_s"];
        Burn(folder, null, null);

        // Act
        for (int turn = 1; turn <= 5; turn++)
            foreach (string rule in new[] { "today", "heat", "front", "everything" })
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                Burn(folder, GrassFireStudy.Rules[rule], null);
                lines.Add($"{scenario},{rule},{turn},{StudyOut.N(System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalSeconds, "0.00")}");
            }

        // Assert
        StudyOut.Write($"time-{scenario}.csv", lines);
        Assert.HasCount(21, lines);
    }

    /// <summary>
    /// What:  burnt area, head speed, spot fires and arrival times at the end of a recorded scenario with each parameter on, against the run without it, and
    ///        the same after going back in time.
    /// Why:   nobody could say what a correction costs or brings on a real landscape.
    /// ELI18: We run the same fire twice: without the change and with it. We count what is different.
    /// </summary>
    [TestMethod]
    [TestCategory("Study")]
    [DataRow("katoomba3-fast")]
    [DataRow("katoomba3-fast-noembers")]
    [DataRow("katoomba3-standard")]
    [DataRow("katoomba6-fast-4h")]
    [DataRow("warrumbungles6-fast-4h")]
    public void Advance_RecordedScenario_WritesWhatEachParameterChanges(string scenario)
    {
        // Arrange
        StudyOut.Folder();
        StudyOut.Only(scenario);
        string folder = WholeRun.Folder(scenario);
        List<string> lines = ["scenario,parameter,area_ha,head_kmh,spot_fires,cells_burnt,cells_only_in_one,cells_with_another_time,middle_difference_s,largest_difference_s,same_picture,same_after_going_back,parts_changed_by_going_back"];
        // FS_STUDY_RULES names the rules to run (separated by ;): all of them take long.
        string[] rules = Environment.GetEnvironmentVariable("FS_STUDY_RULES") is { Length: > 0 } some ? some.Split(';')
            : ["today", "fault-wind", "fault-checkpoint", "ground", "rule", "closing", "front", "rule-front", "all"];
        Result off = Burn(folder, null, null);

        // Act
        foreach (string rule in rules)
        {
            Action<SpreadParams>? change = GrassFireStudy.Rules[rule];
            Result on = rule == "today" ? off : Burn(folder, change, null), back = Burn(folder, change, 900);
            int one = 0;
            var d = new List<double>();
            for (int k = 0; k < off.Arrival.Length; k++)
            {
                bool a = float.IsFinite(off.Arrival[k]), b = float.IsFinite(on.Arrival[k]);
                if (a != b) one++;
                else if (a && off.Arrival[k] != on.Arrival[k]) d.Add(on.Arrival[k] - (double)off.Arrival[k]);
            }
            d.Sort();
            lines.Add(string.Join(',', scenario, rule, StudyOut.N(on.AreaHa, "0.0"), StudyOut.N(on.HeadKmh, "0.00"), on.Spots, on.Arrival.Count(float.IsFinite), one, d.Count,
                d.Count > 0 ? StudyOut.N(d[d.Count / 2], "0.0") : "0", d.Count > 0 ? StudyOut.N(d.MaxBy(Math.Abs), "0.0") : "0", on.Hash == off.Hash ? "yes" : "no", back.Hash == on.Hash ? "yes" : "no", string.Join(' ', on.Parts.Where(q => back.Parts[q.Key] != q.Value).Select(q => q.Key))));
        }

        // Assert
        StudyOut.Write($"scenario-{scenario}.csv", lines);
        Assert.HasCount(rules.Length + 1, lines);
    }
}
