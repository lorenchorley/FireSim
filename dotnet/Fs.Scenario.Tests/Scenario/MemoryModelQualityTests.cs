// src/scenario/memoryModel.quality.test.ts: the picture quality tier of the working-memory estimate. A built area with its fine terrain
// removed stands for the TypeScript's synthetic scenario, which has none (with fine terrain the cliff copies kept in the main thread also
// follow the tier). Not carried: the comparison with the 3-D view's table (the view is not part of this project).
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
}
