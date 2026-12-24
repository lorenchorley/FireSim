// src/scenario/memoryModel.test.ts: the working-memory model. Carried here: what needs only the model. Not carried: the comparison
// with the arrays of a real simulation run and with the screens' snapshot store (other parts of the port).
using Fs.Solver;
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

    /// What:  the model's atmosphere grid against the engine's, for every tier and extent.
    /// Why:   the estimate would count cells the engine does not have.
    /// ELI18: The estimate uses the same air grid as the simulation.
    [TestMethod]
    [TestCategory("Memory")]
    public void AtmosphereGrid_EveryTierAndExtent_IsTheEnginesGrid()
    {
        // Arrange
        (double, QualityTier)[] cases = [.. new[] { QualityTier.Fast, QualityTier.Standard, QualityTier.High }
            .SelectMany(tier => new double[] { 2000, 3000, 4500, 6000, 9000, 12000 }.Select(ext => (ext, tier)))];

        // Act
        var got = cases.Select(c => (c, g: MemoryModel.AtmosphereGrid(c.Item1, c.Item2))).ToList();

        // Assert
        foreach (var ((ext, tier), g) in got)
        {
            double cell = Fs.Solver.Atmosphere.AtmosGrid.AtmosCellSize(ext, tier);
            GridSpec spec = Fs.Solver.Core.Grid.MakeGridSpec(new LatLon { Lat = -33.7, Lon = 150.3 }, ext, cell);
            Assert.AreEqual(cell, g.CellM, 1e-9);
            Assert.AreEqual(((double)spec.Nx, (double)spec.Ny, tier == QualityTier.High ? 24 : 20), (g.Nx, g.Ny, g.Nz));
        }
    }

    /// What:  the budget and sample size of the Air slices recording.
    /// Why:   the note would promise another size than the recorder takes.
    /// ELI18: The estimate and the recorder agree on the size of a recording.
    [TestMethod]
    [DataRow(48.0, 6.0)]
    [DataRow(61.44, 7.68)]
    [DataRow(96.0, 12.0)]
    [DataRow(160.0, 12.0)]
    [TestCategory("Memory")]
    public void SliceRecorderBudgetBytes_AHistoryBudget_IsAnEighthUpTo12MiB(double historyMiB, double wantMiB)
    {
        // Arrange
        // Act
        double bytes = MemoryModel.SliceRecorderBudgetBytes(historyMiB * MiB);

        // Assert
        Assert.AreEqual(wantMiB, bytes / MiB, 0.005);
    }

    /// What:  the bytes of one recorded sample per tier.
    /// Why:   a recording would be shorter or longer than announced.
    /// ELI18: A sample of a line has a known size.
    [TestMethod]
    [DataRow(90, 54, QualityTier.Standard, 48696)]
    [DataRow(90, 54, QualityTier.High, 48696)]
    [DataRow(90, 54, QualityTier.Fast, 29256)]
    [DataRow(192, 56, QualityTier.Standard, 107616)]
    [TestCategory("Memory")]
    public void SliceSampleBytesModel_ALine_IsTheKnownSize(int columns, int rows, QualityTier tier, double want)
    {
        // Arrange
        // Act
        double bytes = MemoryModel.SliceSampleBytesModel(columns, rows, tier);

        // Assert
        Assert.AreEqual(want, bytes);
    }

    private const double MiB = 1048576;

    private static MemoryModelInput Run(TierRequest tier = TierRequest.Standard, double? budget = null) => new()
    {
        Tier = tier, FireNx = 300, FireNy = 300, ExtentM = 9000, DurationS = 6 * 3600, SnapshotIntervalS = 60, SnapshotBudgetBytes = budget,
    };

    /// What:  the one note about the recording.
    /// Why:   the recording would be hidden, or take the place of the tier note.
    /// ELI18: The list says at the end how much a recording adds.
    [TestMethod]
    [TestCategory("Memory")]
    public void WorkingMemory_ForTheRecording_AppendsOneNoteLast()
    {
        // Arrange
        // Act
        WorkingMemory auto = MemoryModel.WorkingMemory(Run(TierRequest.Auto, 48 * MiB));
        WorkingMemory standard = MemoryModel.WorkingMemory(Run(budget: 48 * MiB));

        // Assert
        StringAssert.StartsWith(auto.Notes[0], "Auto tier: shown for Standard");
        Assert.AreEqual("An Air slices recording adds up to 6.3 MB while a line is recorded; it is not in the figures above.", auto.Notes[^1]);
        Assert.AreEqual(1, auto.Notes.Count(n => n.Contains("Air slices recording")));
        Assert.DoesNotContain("Air slices recording", standard.Notes[0]);
        StringAssert.Contains(MemoryModel.WorkingMemory(Run(budget: 61.44 * MiB)).Notes[^1], "8.1 MB");
        StringAssert.Contains(MemoryModel.WorkingMemory(Run(budget: 122.88 * MiB)).Notes[^1], "12.6 MB");
        StringAssert.Contains(MemoryModel.WorkingMemory(Run()).Notes[^1], "12.6 MB");
    }

    /// What:  the history item and the totals at three budgets, long and short runs.
    /// Why:   the recording would take bytes from the history.
    /// ELI18: Adding the recording changed none of the old figures.
    [TestMethod]
    [DataRow(TierRequest.Fast, 3903328.0)]
    [DataRow(TierRequest.Standard, 5810880.0)]
    [TestCategory("Memory")]
    public void WorkingMemory_TheHistory_IsUnchangedByTheRecording(TierRequest tier, double shortRun)
    {
        // Arrange
        double fireWind = Fs.Solver.Core.FireWind.FireWindBytesModel(100, 100, 30);
        double[] budgets = [48, 61.44, 122.88];
        double[] capped = [50331648, 64424509, 128849019];
        MemoryModelInput Short(double budget) => new()
        {
            Tier = tier, FireNx = 100, FireNy = 100, ExtentM = 3000, DurationS = 1800, SnapshotIntervalS = 60, SnapshotBudgetBytes = budget,
        };

        // Act
        var runs = budgets.Select(b => (
            Long: MemoryModel.WorkingMemory(Run(tier, FsConv.Round(b * MiB))),
            Short: MemoryModel.WorkingMemory(Short(FsConv.Round(b * MiB))))).ToList();

        // Assert
        Assert.AreEqual(10064, fireWind);
        for (int k = 0; k < runs.Count; k++)
        {
            Assert.AreEqual(capped[k], Item(runs[k].Long, "snapshots")!.Bytes);
            Assert.AreEqual(shortRun + 8 * fireWind, Item(runs[k].Short, "snapshots")!.Bytes);
            Assert.IsNull(Item(runs[k].Long, "slice-recording"));
            Assert.AreEqual(runs[k].Long.MainBytes + runs[k].Long.WorkerBytes + runs[k].Long.GpuBytes, runs[k].Long.TotalBytes);
        }
        Assert.AreEqual(Item(runs[2].Long, "snapshots")!.Bytes - Item(runs[0].Long, "snapshots")!.Bytes, runs[2].Long.TotalBytes - runs[0].Long.TotalBytes);
    }
}
