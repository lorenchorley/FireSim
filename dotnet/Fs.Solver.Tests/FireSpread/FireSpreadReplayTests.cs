// The C# fire model against recordings of the TypeScript one (record/record.ts): areas A7 and A8, checkpoints and evaluation.
using Fs.Solver.Tests.Probes;

namespace Fs.Solver.Tests.FireSpread;

[TestClass]
public sealed class FireSpreadReplayTests
{
    public TestContext TestContext { get; set; } = null!;

    private static Recording Open(string name)
    {
        string? root = Recording.Root;
        if (root is null || !Directory.Exists(Path.Combine(root, name))) Assert.Inconclusive("No recording: run record/run.mjs and set FS_FIRE_REC.");
        return new Recording(Path.Combine(root!, name));
    }

    /// <summary>
    /// What:  every recorded call of the fire model, with every array and scalar of its state after the call.
    /// Why:   the C# fire would differ from the TypeScript fire and no other test would show it.
    /// ELI18: The test calls the new fire model as the old one was called. All the numbers are the same.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow("synthetic-busy")]
    [DataRow("synthetic-vls")]
    [DataRow("synthetic-gully")]
    [DataRow("synthetic-junction")]
    [DataRow("synthetic-debris")]
    [DataRow("synthetic-edit")]
    [DataRow("synthetic-cap")]
    [DataRow("synthetic-calm")]
    [DataRow("p-katoomba3-fast-noembers")]
    [DataRow("p-katoomba3-fast")]
    [DataRow("p-katoomba3-standard-noembers")]
    [DataRow("p-katoomba3-standard")]
    [DataRow("p-katoomba3-standard-4h")]
    [DataRow("p-katoomba6-fast-4h")]
    [DataRow("p-warrumbungles6-fast-4h")]
    public void Replay_RecordedRun_GivesTheSameStateAfterEveryCall(string name)
    {
        // Arrange
        using Recording recording = Open(name);
        string? tape = Samples.Fix is { } fix ? Path.Combine(fix, name, "probes", "steps.json") : null;
        var replay = new ModelReplay(recording) { TapePath = File.Exists(tape) ? tape : null };

        // Act
        IReadOnlyList<string> differences = replay.Run();

        // Assert
        TestContext.WriteLine(
            $"{name}: {replay.Calls} calls, {replay.Steps} steps, {replay.Probes} probes compared; {replay.TapeSteps} steps against steps.json");
        Assert.IsEmpty(differences, $"{differences.Count} differences\n{string.Join('\n', differences.Take(12))}");
        Assert.IsGreaterThan(30, replay.Steps);
        Assert.AreEqual(replay.TapePath is null ? 0 : replay.Steps, replay.TapeSteps);
    }

    // The step is never a multiple of 50: a probe follows those, and a restored model has no environment until its next step.
    /// <summary>
    /// What:  a model restored from a checkpoint in the middle of a run goes on as the recorded run does.
    /// Why:   a state that the checkpoint forgets would change the fire after every rewind of a scenario.
    /// ELI18: The test saves the fire, loads it into a new model and continues. The numbers stay the same.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow("synthetic-busy", 101)]
    [DataRow("synthetic-vls", 151)]
    [DataRow("synthetic-cap", 6)]
    [DataRow("p-katoomba3-standard-4h", 701)]
    public void Restore_MidRun_ContinuesAsTheRecordedRun(string name, int step)
    {
        // Arrange
        using Recording recording = Open(name);
        var replay = new ModelReplay(recording) { RestoreAfterStep = step };

        // Act
        IReadOnlyList<string> differences = replay.Run();

        // Assert
        Assert.IsEmpty(differences, $"{differences.Count} differences\n{string.Join('\n', differences.Take(12))}");
        Assert.IsTrue(replay.Restored);
    }
}
