// What each parameter changes on the recorded scenarios: the same whole run with the parameter off and on.
using Fs.Explain;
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
            foreach (string rule in new[] { "today", "closing", "front" })
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                Burn(folder, GrassFireStudy.Rules[rule], null);
                lines.Add($"{scenario},{rule},{turn},{StudyOut.N(System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalSeconds, "0.00")}");
            }

        // Assert
        StudyOut.Write($"time-{scenario}.csv", lines);
        Assert.HasCount(16, lines);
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
