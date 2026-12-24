// The proof of the port as a whole: recorded runs of the TypeScript in Node 22, run again in C#.
namespace Fs.Solver.Tests.SimRuns;

[TestClass]
public sealed class WholeRunTests
{
    /// <summary>
    /// What:  whole runs with the fast and the standard tier give the recorded snapshots, bit for bit, on 1 and 4 threads.
    /// Why:   a difference in any part of the solver, or in the order of its steps, would pass the tests of each part.
    /// ELI18: The C# program runs a fire again. Each picture must be the same as the picture of the old program.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRun")]
    [DataRow("katoomba3-fast-noembers", 1)]
    [DataRow("katoomba3-fast-noembers", 4)]
    [DataRow("katoomba3-fast", 1)]
    [DataRow("katoomba3-fast", 4)]
    [DataRow("katoomba3-fast", 2)]
    [DataRow("katoomba3-fast", 8)]
    [DataRow("katoomba3-standard-noembers", 1)]
    [DataRow("katoomba3-standard", 1)]
    [DataRow("katoomba3-standard", 4)]
    [DataRow("katoomba3-standard", 2)]
    [DataRow("katoomba3-standard", 8)]
    public void FirstDifference_RecordedRun_IsNull(string scenario, int threads)
    {
        // Arrange
        string folder = WholeRun.Folder(scenario);

        // Act
        string? difference = WholeRun.FirstDifference(folder, threads);

        // Assert
        Assert.IsNull(difference, difference);
    }

    /// <summary>
    /// What:  runs of four simulated hours give the recorded snapshots, bit for bit.
    /// Why:   the change of wind, the night and the checkpoints come only late in a run.
    /// ELI18: The C# program runs a fire for four hours. Each picture must be the same as the picture of the old program.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    [DataRow("katoomba3-standard-4h", 1)]
    [DataRow("katoomba3-standard-4h", 4)]
    [DataRow("katoomba6-fast-4h", 1)]
    [DataRow("katoomba6-fast-4h", 4)]
    [DataRow("warrumbungles6-fast-4h", 1)]
    [DataRow("warrumbungles6-fast-4h", 4)]
    public void FirstDifference_FourHourRun_IsNull(string scenario, int threads)
    {
        // Arrange
        string folder = WholeRun.Folder(scenario);

        // Act
        string? difference = WholeRun.FirstDifference(folder, threads);

        // Assert
        Assert.IsNull(difference, difference);
    }
}
