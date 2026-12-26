// src/scenario/terrain.test.ts: fire-grid terrain from the 10 m DEM (spec §11.6): block averaging, slopeP90Deg and cliffFraction;
// DEM fallbacks.
using Fs.Scenario.Data;
using Fs.Scenario.Tests.DataLoading;
using Fs.Solver.Core;
using Terrain = Fs.Solver.Core.Terrain;

namespace Fs.Scenario.Tests.Scenario;

[TestClass]
[DoNotParallelize]
public sealed class TerrainTests
{
    private static readonly LatLon O = new() { Lat = -33.7, Lon = 150.3 };

    [ClassInitialize]
    public static void Assets_(TestContext _) => Assets.SetNodePublicDir(Kit.Public + Path.DirectorySeparatorChar);

    private static float[] Field(GridSpec g, Func<int, int, double> z)
    {
        var f = new float[g.Nx * g.Ny];
        for (int j = 0; j < g.Ny; j++)
            for (int i = 0; i < g.Nx; i++) f[j * g.Nx + i] = (float)z(i, j);
        return f;
    }

    /// What:  a plane averaged to 20 m and 30 m cells.
    /// Why:   the fire grid could be shifted or its slopes wrong.
    /// ELI18: A flat tilted ground must stay the same after making bigger cells.
    [TestMethod]
    [DataRow(20)]
    [DataRow(30)]
    [TestCategory("Terrain")]
    public void FireTerrainFromHiRes_APlane_KeepsHeightsSlopesAndAlignment(double cell)
    {
        // Arrange
        GridSpec g = Grid.MakeGridSpec(O, 3000, 10);
        float[] z = Field(g, (i, j) => 500 + 0.2 * (g.X0 + i * 10) + 0.1 * (g.Y0 + j * 10));
        GridSpec want = Grid.MakeGridSpec(O, 3000, cell);

        // Act
        Terrain t = HiResTerrain.FireTerrainFromHiRes(new HiResDem { Grid = g, Elevation = z, Source = "plane" }, cell);

        // Assert
        Assert.AreEqual((want.Nx, want.Ny, want.X0, want.Y0), (t.Grid.Nx, t.Grid.Ny, t.Grid.X0, t.Grid.Y0));
        double slope = Math.Atan(Math.Sqrt(0.2 * 0.2 + 0.1 * 0.1)) * 180 / Math.PI;
        int i = t.Grid.Nx >> 1, j = t.Grid.Ny >> 1, k = j * t.Grid.Nx + i;
        Assert.AreEqual(500 + 0.2 * (t.Grid.X0 + i * cell) + 0.1 * (t.Grid.Y0 + j * cell), t.Elevation[k], 5e-3);
        Assert.AreEqual(slope, t.SlopeDeg[k], 5e-4);
        Assert.AreEqual(slope, t.SlopeP90Deg![k], 5e-4);
        Assert.AreEqual(0, t.CliffFraction![k]);
    }

    /// What:  a 20 m wide 75 degree cliff band under a 30 m grid.
    /// Why:   the mean slope would hide the cliff and the fire would cross it.
    /// ELI18: A thin cliff must still be marked in the bigger cells.
    [TestMethod]
    [TestCategory("Terrain")]
    public void FireTerrainFromHiRes_ANarrowCliffBand_IsFlaggedByCliffFractionAndP90()
    {
        // Arrange
        GridSpec g = Grid.MakeGridSpec(O, 3000, 10);
        double rise = Math.Tan(75 * Math.PI / 180) * 10;
        float[] z = Field(g, (i, _) => 600 + (i - 150 <= 0 ? 0 : i - 150 >= 2 ? 2 * rise : (i - 150) * rise));

        // Act
        Terrain t = HiResTerrain.FireTerrainFromHiRes(new HiResDem { Grid = g, Elevation = z, Source = "cliff" }, 30);

        // Assert
        Assert.IsGreaterThanOrEqualTo(1 / 3.0 - 1e-6, t.CliffFraction!.Max());
        Assert.IsGreaterThan(60, t.SlopeP90Deg!.Max());
        Assert.IsLessThan(0.05 * t.CliffFraction!.Length, t.CliffFraction!.Count(v => v > 0));
    }

    /// What:  a fire cell that is not a multiple of the DEM cell.
    /// Why:   blocks would mix cells and move the ground.
    /// ELI18: The big cell must hold a whole number of small cells.
    [TestMethod]
    [TestCategory("Terrain")]
    public void BlockFactor_ACellThatIsNotAMultiple_Throws()
    {
        // Arrange
        // Act
        Exception? error = null;
        try { HiResTerrain.BlockFactor(10, 25); }
        catch (Exception e) { error = e; }

        // Assert
        Assert.IsNotNull(error);
        Assert.AreEqual(3, HiResTerrain.BlockFactor(10, 30));
    }

    /// What:  slope of a 45 degree ramp and the height at the centre.
    /// Why:   slope and lookup feed every spread rate.
    /// ELI18: A ramp of 45 degrees must measure 45 degrees.
    [TestMethod]
    [TestCategory("Terrain")]
    public void SlopeDegOf_ARamp_Is45DegreesAndTheCentreIsInterpolated()
    {
        // Arrange
        GridSpec g = Grid.MakeGridSpec(O, 200, 10);
        float[] z = Field(g, (i, _) => 10 * i);

        // Act
        float[] slope = HiResTerrain.SlopeDegOf(g, z);
        Terrain t = HiResTerrain.FireTerrainFromHiRes(new HiResDem { Grid = g, Elevation = z, Source = "ramp" }, 20);

        // Assert
        Assert.AreEqual(45, slope[5 * g.Nx + 5], 5e-7);
        Assert.AreEqual(95, HiResTerrain.ElevationAtLocal(t, 0, 0), 5e-4);
    }

    /// What:  the median of an odd and an even list.
    /// Why:   the terrain's middle height sets the weather correction.
    /// ELI18: The middle value of a list must be right.
    [TestMethod]
    [TestCategory("Terrain")]
    public void MedianOf_OddAndEvenLists_IsTheMiddle()
    {
        // Arrange
        // Act
        double odd = HiResTerrain.MedianOf([5, 1, 3]);
        double even = HiResTerrain.MedianOf([4, 1, 3, 2]);

        // Assert
        Assert.AreEqual((3.0, 2.5), (odd, even));
    }

    /// What:  the demo sites near a centre, the named one first.
    /// Why:   the wrong bundled terrain would be used.
    /// ELI18: The app looks for example places near the chosen point.
    [TestMethod]
    [TestCategory("Terrain")]
    public void DemoSitesNear_ACentre_ListsTheSitesWithTheNamedOneFirst()
    {
        // Arrange
        var katoomba = new LatLon { Lat = -33.715, Lon = 150.285 };

        // Act
        List<string> near = HiResTerrain.DemoSitesNear(katoomba);
        List<string> named = HiResTerrain.DemoSitesNear(katoomba, "grose");

        // Assert
        CollectionAssert.AreEqual(new[] { "katoomba" }, near);
        Assert.AreEqual("grose", named[0]);
        Assert.IsEmpty(HiResTerrain.DemoSitesNear(new LatLon { Lat = -30, Lon = 140 }));
    }

    /// What:  a demo site loads its bundled LiDAR without the network.
    /// Why:   offline training would fall back to made-up terrain.
    /// ELI18: The example place works with no internet.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadHiResDem_ADemoSiteOffline_UsesTheBundledLidarWithNoRequest()
    {
        // Arrange
        using var net = new ScenarioKit.Network();

        // Act
        HiResResult r = await HiResTerrain.LoadHiResDem(new HiResRequest { Centre = ScenarioKit.Katoomba, Extent = 6000, Online = false, Kv = net.Kv });

        // Assert
        Assert.AreEqual((TerrainOrigin.Lidar, "katoomba", 600), (r.Origin, r.SiteId, r.Dem.Grid.Nx));
        Assert.IsEmpty(net.Calls.ToArray());
    }

    /// What:  the tile service cannot be reached.
    /// Why:   made-up terrain could be shown as real.
    /// ELI18: With no terrain the app makes one up and says so loudly.
    [TestMethod]
    [TestCategory("Terrain")]
    public async Task LoadHiResDem_WithTheTileServiceUnreachable_IsSyntheticWithAWarning()
    {
        // Arrange
        using var net = new ScenarioKit.Network();

        // Act
        HiResResult r = await HiResTerrain.LoadHiResDem(new HiResRequest { Centre = new LatLon { Lat = -30.5, Lon = 151.6 }, Extent = 3000, Online = true, Kv = net.Kv });

        // Assert
        Assert.AreEqual(TerrainOrigin.Synthetic, r.Origin);
        StringAssert.Contains(r.Warnings[0], "SYNTHETIC TERRAIN");
        Assert.IsTrue(net.Calls.Any(u => u.Contains("elevation-tiles-prod", StringComparison.Ordinal)));
    }
}
