// src/scenario/memoryModel.test.ts: the working-memory model. Carried here: what needs only the model. Not carried: the comparison
// with the arrays of a real simulation run and with the screens' snapshot store (other parts of the port).
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
public sealed class MemoryModelTests
{
    private static MemoryModelInput Input(double? hiRes = null, RenderQuality? quality = null) => new()
    {
        Tier = TierRequest.Standard,
        FireNx = 300,
        FireNy = 300,
        ExtentM = 9000,
        DurationS = 3600,
        HiResNx = hiRes,
        HiResNy = hiRes,
        RenderQuality = quality,
    };

    private static WorkingMemoryItem? Item(WorkingMemory wm, string id) => wm.Items.FirstOrDefault(x => x.Id == id);

    /// What:  the number of checkpoints for a duration.
    /// Why:   the memory of rewinding would be over or under counted.
    /// ELI18: One picture of the run is kept every half hour, at most eight and the start.
    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(1799, 1)]
    [DataRow(14400, 9)]
    [DataRow(43200, 9)]
    [TestCategory("Memory")]
    public void CheckpointCount_ADuration_IsTheStartPlusTheRing(double duration, double want)
    {
        // Arrange
        // Act
        double n = MemoryModel.CheckpointCount(duration);

        // Assert
        Assert.AreEqual(want, n);
    }

    /// What:  the history of a long run under a budget.
    /// Why:   the model would predict more memory than the app may use.
    /// ELI18: The saved pictures never take more than their limit.
    [TestMethod]
    [TestCategory("Memory")]
    public void WorkingMemory_ALongRun_KeepsTheHistoryAtTheBudget()
    {
        // Arrange
        MemoryModelInput input = Input();
        input.DurationS = 12 * 3600;
        input.SnapshotIntervalS = 10;
        input.SnapshotBudgetBytes = 64e6;

        // Act
        WorkingMemory wm = MemoryModel.WorkingMemory(input);

        // Assert
        Assert.AreEqual(64e6, Item(wm, "snapshots")!.Bytes);
        StringAssert.Contains(Item(wm, "checkpoints")!.Formula, "9 x");
    }

    /// What:  the rows of the cliff drawing with a 10 m terrain.
    /// Why:   the graphics memory of the drawing would be missing from the totals.
    /// ELI18: The cliff picture needs extra memory, and the list shows it.
    [TestMethod]
    [TestCategory("Memory")]
    public void WorkingMemory_WithA10mTerrain_HasTheCliffRows()
    {
        // Arrange
        // Act
        WorkingMemory wm = MemoryModel.WorkingMemory(Input(900, RenderQuality.High));
        WorkingMemory without = MemoryModel.WorkingMemory(Input(quality: RenderQuality.High));

        // Assert
        const double kept = 810_000 + 900.0 * 900 * 8 + 400.0 * 400 * 4;
        Assert.AreEqual((MemoryWhere.Main, kept), (Item(wm, "cliff-main")!.Where, Item(wm, "cliff-main")!.Bytes));
        Assert.AreEqual(900.0 * 900 * 4 + 400 * 400 * 4, Item(wm, "gpu-cliff-light")!.Bytes);
        Assert.AreEqual(900.0 * 900 * 4, Item(wm, "gpu-cliff-rock")!.Bytes);
        StringAssert.Contains(Item(wm, "cliff-main")!.Note, $"While the scenario is set up about {Datasets.FormatBytes(16 * 810_000)} more is held");
        Assert.AreEqual(wm.MainBytes + wm.WorkerBytes + wm.GpuBytes, wm.TotalBytes);
        Assert.AreEqual(900.0 * 900 * 8 + 400 * 400 * 4, wm.GpuBytes - without.GpuBytes);
        Assert.AreEqual(kept + (Item(wm, "scenario-main")!.Bytes - Item(without, "scenario-main")!.Bytes), wm.MainBytes - without.MainBytes);
    }

    /// What:  the mesh slope follows the picture quality and never exceeds the terrain's samples.
    /// Why:   a small terrain would be charged for a large mesh.
    /// ELI18: A lower picture quality uses less memory.
    [TestMethod]
    [DataRow(900, RenderQuality.Low, 224)]
    [DataRow(150, RenderQuality.High, 150)]
    [TestCategory("Memory")]
    public void WorkingMemory_AMeshSize_FollowsQualityAndTerrain(double hiRes, RenderQuality quality, double mesh)
    {
        // Arrange
        // Act
        WorkingMemory wm = MemoryModel.WorkingMemory(Input(hiRes, quality));

        // Assert
        Assert.AreEqual(hiRes * hiRes * 4 + mesh * mesh * 4, Item(wm, "gpu-cliff-light")!.Bytes);
    }

    /// What:  a scenario on synthetic ground.
    /// Why:   rows for a drawing that does not happen would be shown.
    /// ELI18: With no fine terrain there is no cliff drawing to count.
    [TestMethod]
    [TestCategory("Memory")]
    public void WorkingMemory_WithoutA10mTerrain_HasNoCliffRows()
    {
        // Arrange
        // Act
        WorkingMemory wm = MemoryModel.WorkingMemory(Input(quality: RenderQuality.High));

        // Assert
        Assert.IsFalse(wm.Items.Any(x => x.Id.Contains("cliff", StringComparison.Ordinal)));
    }

    /// What:  the live reading of a web view's heap.
    /// Why:   a missing figure would be shown as zero.
    /// ELI18: The app shows the memory in use only when the device tells it.
    [TestMethod]
    [TestCategory("Memory")]
    public void LiveMemory_WithAndWithoutAHeapReading_SaysWhatItKnows()
    {
        // Arrange
        var heap = new PerfMemory { UsedJSHeapSize = 52e6, TotalJSHeapSize = 80e6, JsHeapSizeLimit = 2e9 };

        // Act
        LiveMemory read = MemoryModel.LiveMemory(heap, 1000);
        LiveMemory none = MemoryModel.LiveMemory(null);

        // Assert
        Assert.AreEqual((true, (double?)52e6, (double?)80e6, (double?)2e9, (double?)1000), (read.Available, read.UsedJSHeapBytes, read.TotalJSHeapBytes, read.LimitBytes, read.MeasuredAt));
        StringAssert.Contains(read.Note, "screen thread only");
        Assert.IsFalse(none.Available);
        StringAssert.Contains(none.Note, "Not available on this device");
    }
}
