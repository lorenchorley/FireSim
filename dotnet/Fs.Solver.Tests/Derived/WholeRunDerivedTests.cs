// The derived fields change nothing in a run: the recorded runs of the TypeScript again, with the fields on.
// WholeRunTests runs the same recordings with the fields off.
using Fs.Solver.Derived;
using Fs.Solver.Tests.SimRuns;

namespace Fs.Solver.Tests.Derived;

[TestClass]
public sealed class WholeRunDerivedTests
{
    /// <summary>
    /// What:  recorded runs give the recorded snapshots, bit for bit, while the ash and the dry leaves are computed.
    /// Why:   a field made for the looks that changes the fire would make the map change the answer of the simulation.
    /// ELI18: The program computes the ash and the dry leaves too. The fire must stay the same in each number.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRun")]
    [DataRow("katoomba3-fast-noembers", 1)]
    [DataRow("katoomba3-fast", 1)]
    [DataRow("katoomba3-fast", 4)]
    [DataRow("katoomba3-standard-noembers", 1)]
    [DataRow("katoomba3-standard", 1)]
    [DataRow("katoomba3-standard", 4)]
    public void FirstDifference_RecordedRunWithTheDerivedFields_IsNull(string scenario, int threads)
    {
        // Arrange
        string folder = WholeRun.Folder(scenario);

        // Act
        string? difference = WholeRun.FirstDifference(folder, threads, new DerivedOptions { Ash = true, LeafDrying = true });

        // Assert
        Assert.IsNull(difference, difference);
    }

    /// <summary>
    /// What:  runs of four simulated hours give the recorded snapshots, bit for bit, while the fields are computed.
    /// Why:   the checkpoints and the change of wind come only late in a run.
    /// ELI18: The same proof as above, with a long fire.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRunLong")]
    [DataRow("katoomba3-standard-4h", 4)]
    [DataRow("katoomba6-fast-4h", 1)]
    [DataRow("warrumbungles6-fast-4h", 4)]
    public void FirstDifference_FourHourRunWithTheDerivedFields_IsNull(string scenario, int threads)
    {
        // Arrange
        string folder = WholeRun.Folder(scenario);

        // Act
        string? difference = WholeRun.FirstDifference(folder, threads, new DerivedOptions { Ash = true, LeafDrying = true });

        // Assert
        Assert.IsNull(difference, difference);
    }

    /// <summary>
    /// What:  15 minutes on the high tier give the recorded snapshots, bit for bit, while the fields are computed.
    /// Why:   the high tier has its own grids (20 m fire cells).
    /// ELI18: The same proof as above, with the finest air model.
    /// </summary>
    [TestMethod]
    [TestCategory("WholeRun")]
    public void FirstDifference_HighTierRunWithTheDerivedFields_IsNull()
    {
        // Arrange
        string folder = WholeRun.ExtraFolder("katoomba3-high-900");

        // Act
        string? difference = WholeRun.FirstDifference(folder, 4, new DerivedOptions { Ash = true, LeafDrying = true });

        // Assert
        Assert.IsNull(difference, difference);
    }
}
