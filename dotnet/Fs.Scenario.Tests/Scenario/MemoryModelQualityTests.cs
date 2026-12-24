// src/scenario/memoryModel.quality.test.ts, and the tests of memoryModel.test.ts that need a built scenario. A built area with its fine terrain
// removed stands for the TypeScript's synthetic scenario, which has none (with fine terrain the cliff copies kept in the main thread also
// follow the tier). Not carried: the comparison with the 3-D view's table (the view is not part of this project).
using System.Text.RegularExpressions;
using Fs.Scenario.Data;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
[DoNotParallelize]
public sealed class MemoryModelQualityTests
{
    [ClassInitialize]
    public static void PublicFolder(TestContext _) => Assets.SetNodePublicDir(DataLoading.Kit.Public + Path.DirectorySeparatorChar);

    private static Task<ScenarioData>? _built;

    private static Task<ScenarioData> Built() => _built ??= Build();

    private static async Task<ScenarioData> Build()
    {
        using var n = new ScenarioKit.Network();
        ScenarioData s = await Fs.Scenario.Build.BuildScenario(new ScenarioRequest
        {
            Centre = new LatLon { Lat = -34.4, Lon = 150.0 }, Extent = 3000, Duration = 3600, Online = false,
            Options = new SimOptionsPatch { Tier = TierRequest.Standard },
            Weather = new WeatherMode.Preset { PresetId = "mild-spring-hr", Start = ScenarioKit.KatoombaNow },
        });
        s.TerrainHiRes = null;
        return s;
    }

    private static WorkingMemory Memory(ScenarioData s, RenderQuality? q) =>
        MemoryModel.WorkingMemoryForScenario(s, new WorkingMemoryOptions { RenderQuality = q });

    private static WorkingMemoryItem Row(WorkingMemory m, string id) => m.Items.Single(x => x.Id == id);

    /// What:  what each picture quality costs in memory.
    /// Why:   High would look free, or change figures it does not touch.
    /// ELI18: A finer picture needs more memory on the graphics chip only.
    [TestMethod]
    [TestCategory("Memory")]
    public async Task WorkingMemoryForScenario_ByRenderQuality_GrowsTheGpuRowsOnly()
    {
        // Arrange
        ScenarioData s = await Built();

        // Act
        WorkingMemory lo = Memory(s, RenderQuality.Low), md = Memory(s, RenderQuality.Medium), hi = Memory(s, RenderQuality.High);

        // Assert
        Assert.IsTrue(lo.GpuBytes < md.GpuBytes && md.GpuBytes < hi.GpuBytes);
        Assert.AreEqual((md.MainBytes, md.MainBytes), (lo.MainBytes, hi.MainBytes));
        Assert.AreEqual((md.WorkerBytes, md.WorkerBytes), (lo.WorkerBytes, hi.WorkerBytes));
        StringAssert.Contains(Row(hi, "gpu-trees").Formula, "48,000");
        StringAssert.Contains(Row(lo, "gpu-trees").Formula, "16,000");
        StringAssert.Contains(Row(hi, "gpu-terrain").Formula, "400 x 400");
        StringAssert.Contains(Row(lo, "gpu-terrain").Formula, "224 x 224");
    }

    /// What:  the estimate with no quality given.
    /// Why:   a device setting would enter the scenario data.
    /// ELI18: With no setting the middle quality is counted.
    [TestMethod]
    [TestCategory("Memory")]
    public async Task WorkingMemoryForScenario_WithNoQuality_IsTheMediumEstimate()
    {
        // Arrange
        ScenarioData s = await Built();

        // Act
        WorkingMemory none = Memory(s, null), md = Memory(s, RenderQuality.Medium);

        // Assert
        Assert.AreEqual(md.TotalBytes, none.TotalBytes);
        CollectionAssert.AreEqual(md.Items.Select(x => x.Bytes).ToArray(), none.Items.Select(x => x.Bytes).ToArray());
    }

    // The next tests are of src/scenario/memoryModel.test.ts: they need a built scenario too.

    /// What:  the totals and texts of the estimate of a built scenario.
    /// Why:   the table would not add up, or print NaN.
    /// ELI18: The memory list adds up and every line can be read.
    [TestMethod]
    [TestCategory("Memory")]
    public async Task WorkingMemoryForScenario_AnAutoTier_AddsUpForStandard()
    {
        // Arrange
        ScenarioData s = await Built();
        var options = new WorkingMemoryOptions { Imagery = new MemoryImagery { Width = 1125, Height = 1125 }, SnapshotBudgetBytes = 96 * 1024 * 1024 };
        s.Options.Tier = TierRequest.Auto;

        // Act
        WorkingMemory wm = MemoryModel.WorkingMemoryForScenario(s, options);
        s.Options.Tier = TierRequest.Standard;

        // Assert
        Assert.AreEqual(QualityTier.Standard, wm.Tier);
        StringAssert.StartsWith(wm.Notes[0], "Auto tier: shown for Standard, the usual result; on a phone far too slow for the 3-D air, Auto picks Fast at the start");
        Assert.AreEqual(100 * 100, wm.Cells);
        Assert.AreEqual(wm.MainBytes + wm.WorkerBytes + wm.GpuBytes, wm.TotalBytes);
        Assert.AreEqual(MemoryModel.ScenarioArrayBytes(s), Row(wm, "scenario-main").Bytes);
        Assert.IsLessThanOrEqualTo(96 * 1024 * 1024, Row(wm, "snapshots").Bytes);
        Assert.IsTrue(wm.Items.Any(x => x.Id == "gpu-imagery"));
        foreach (WorkingMemoryItem x in wm.Items)
        {
            Assert.IsTrue(double.IsFinite(x.Bytes) && x.Bytes >= 0, x.Id);
            Assert.DoesNotMatchRegex(new Regex("NaN|undefined|Infinity"), $"{x.Label} {x.Formula} {x.Note}");
        }
    }

    /// What:  the figures of the fast tier against the others.
    /// Why:   the fast tier would be described as the 3-D air.
    /// ELI18: The fast mode needs less memory and says it is the fast mode.
    [TestMethod]
    [TestCategory("Memory")]
    public async Task WorkingMemoryForScenario_TheFastTier_HoldsLessAndSaysSo()
    {
        // Arrange
        ScenarioData s = await Built();
        WorkingMemory Of(TierRequest tier) => MemoryModel.WorkingMemoryForScenario(s, new WorkingMemoryOptions { Tier = tier });

        // Act
        WorkingMemory fast = Of(TierRequest.Fast), high = Of(TierRequest.High), auto = Of(TierRequest.Auto);

        // Assert
        Assert.IsLessThan(high.WorkerBytes, fast.WorkerBytes);
        Assert.IsLessThan(auto.WorkerBytes, fast.WorkerBytes);
        Assert.AreEqual(QualityTier.Fast, fast.Tier);
        StringAssert.Contains(Row(fast, "atmosphere").Label, "fast mode");
        Assert.DoesNotContain("3-D", Row(fast, "atmosphere").Label);
        StringAssert.Contains(Row(auto, "atmosphere").Label, "3-D");
        Assert.DoesNotContain("Auto tier", string.Join(' ', fast.Notes));
    }

    /// What:  the cliff rows of a scenario given a 10 m terrain.
    /// Why:   the mesh would be counted finer than the terrain it draws.
    /// ELI18: A small fine terrain gives a small mesh.
    [TestMethod]
    [TestCategory("Memory")]
    public async Task WorkingMemoryForScenario_WithAFineTerrain_HasTheCliffRows()
    {
        // Arrange
        ScenarioData s = await Built();
        GridSpec g = s.Terrain.Grid;
        s.TerrainHiRes = new TerrainHiRes
        {
            Grid = new GridSpec { Nx = 300, Ny = 300, CellSize = 10, X0 = g.X0, Y0 = g.Y0, Origin = g.Origin },
            Elevation = new float[300 * 300],
        };

        // Act
        WorkingMemory wm = MemoryModel.WorkingMemoryForScenario(s, new WorkingMemoryOptions { RenderQuality = RenderQuality.Medium });
        s.TerrainHiRes = null;

        // Assert
        Assert.AreEqual(300 * 300 * (1 + 8) + 300 * 300 * 4, Row(wm, "cliff-main").Bytes);
        Assert.AreEqual(300 * 300 * 4, Row(wm, "gpu-cliff-rock").Bytes);
        foreach (WorkingMemoryItem x in wm.Items.Where(y => y.Id.Contains("cliff", StringComparison.Ordinal)))
            Assert.DoesNotMatchRegex(new Regex("NaN|undefined|Infinity"), $"{x.Label} {x.Formula} {x.Note}");
    }
}
