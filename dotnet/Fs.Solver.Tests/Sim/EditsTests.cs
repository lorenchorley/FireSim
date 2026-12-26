// Ignitions, edits, rewinds, options and a change of tier on a recorded scenario, against the TypeScript in Node 22
// (make-edits.mjs). Every step is a ToWorker message of the golden.
using System.Text.Json;
using Fs.Explain;
using Fs.Solver.Core;
using Fs.Solver.Sim;
using Fs.Solver.Sim.Remote;
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.SimRuns;

[TestClass]
public sealed class EditsTests
{
    /// <summary>
    /// What:  after each step, the snapshots, the rewinds and the explanations are those of the TypeScript, bit for bit.
    /// Why:   a checkpoint that forgets one array, or an edit replayed in another order, changes a run only after a rewind.
    /// ELI18: The user changes the past. The C# program must compute the same new pictures as the old program.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRun")]
    [DataRow("katoomba3-fast", 1)]
    [DataRow("katoomba3-fast", 4)]
    public void Run_RecordedSteps_GivesTheSameEvents(string scenario, int threads)
    {
        // Arrange
        string folder = WholeRun.Folder(scenario);
        var init = (ToWorker.Init)Codec.DecodeMessage(File.ReadAllBytes(Path.Combine(folder, "init.bin")));
        using JsonDocument golden = JsonDocument.Parse(File.ReadAllText(Path.Combine(Samples.DotnetRoot, "Fs.Solver.Tests", "Sim", "goldens", $"edits-{scenario}.json")));
        string[] expected = [.. golden.RootElement.GetProperty("events").EnumerateArray().Select(e => $"{e[0].GetString()} {e[1].GetDouble():R} {e[2].GetUInt32()}")];
        var events = new List<string>();
        var sim = new Simulation(init.Scenario, new SimulationOptions
        {
            MinSnapshotWallMs = 0,
            HeadFire = HeadFireRule.AsInTypeScript,
            Threads = threads,
            ExplainFactory = InsightEngine.Create,
            Hooks = new SimulationHooks
            {
                Snapshot = s => Note("snapshot", s.Time, Hash.SnapshotHash(s)),
                Rewound = t => Note("rewound", t, 0),
            },
        });
        void Note(string what, double time, uint value)
        {
            events.Add($"{what} {time:R} {value}");
            // Stop at the first difference: everything after it would differ too.
            int i = events.Count - 1;
            Assert.IsTrue(i < expected.Length && events[i] == expected[i], $"event {i}: {(i < expected.Length ? expected[i] : "none")} recorded, {events[i]} now");
        }

        // Act
        Note("snapshot", 0, Hash.SnapshotHash(sim.Snapshot()));
        sim.SpinUp();
        foreach (JsonElement op in golden.RootElement.GetProperty("ops").EnumerateArray())
        {
            switch (Codec.DecodeMessage(op.GetBytesFromBase64()))
            {
                case ToWorker.Run m: sim.Advance(m.Until); break;
                case ToWorker.Ignite m: sim.Ignite(m.Ignition); break;
                case ToWorker.Edit m: sim.Edit(m.ScenarioEdit, m.Time); break;
                case ToWorker.RemoveEdit m: sim.RemoveEdit(m.Id); break;
                case ToWorker.RemoveIgnition m: sim.RemoveIgnition(m.Id); break;
                case ToWorker.SetOption m: sim.SetOption(m.Key, m.Value); break;
                case ToWorker.SetQuality m: sim.SetQuality(m.Tier); break;
                case ToWorker.Rewind m: sim.Rewind(m.Time); break;
                case ToWorker.Explain m: Note("explain", sim.Time, Hash.SnapshotHash(sim.Explain(m.X, m.Y, m.Time))); break;
                case WireMessage other: Assert.Fail($"unexpected step {other.Type}"); break;
            }
        }
        sim.EmitRunEnd();
        Note("end", sim.Time, sim.IsReady ? 1u : 0u);

        // Assert
        Assert.HasCount(expected.Length, events);
    }
}
