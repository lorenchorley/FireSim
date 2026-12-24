// src/fire/terrainFeatures.test.ts carried over. Its two bundled-DTM cases need the data layer's area average
// (loadDemoElevation), which belongs to the scenario layer.
using Fs.Kernel;
using Fs.Solver.Core;
using Fs.Solver.Fire;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Check;
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class TerrainFeaturesTests
{
    static (Terrain T, TerrainDerived D, TerrainFeaturesExt F) Make(GridSpec g, float[] z)
    {
        Terrain t = Analysis.BuildTerrain(g, z, "synthetic");
        TerrainDerived d = Analysis.TerrainDerived(t);
        return (t, d, TerrainFeaturesExt.ComputeTerrainFeatures(t, d));
    }

    static int At(GridSpec g, double x, double y) => Grid.CellAt(g, x, y);
    static double AngDiff(double a, double b) => Math.Abs(((a - b + 540) % 360) - 180);

    /// <summary>
    /// What:  filling, receivers and accumulation on random hills with pits.
    /// Why:   gullies and drainage come from this flow.
    /// ELI18: Water from every cell reaches the edge, and no area is lost.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void FlowAccumulation_FilledRandomHills_DrainsEveryInteriorCell()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        float[] z = Synthetic.RandomHills(g, 7, 30, 200);
        int n = g.Nx * g.Ny;

        // Act
        double[] filled = TerrainFeaturesExt.PriorityFloodFill(g, z);
        int[] recv = TerrainFeaturesExt.D8Receivers(g, filled);
        var (acc, order, _) = TerrainFeaturesExt.FlowAccumulation(g, recv);

        // Assert
        double outlet = 0;
        for (int k = 0; k < n; k++)
        {
            AtLeast(filled[k], z[k] - 1e-3);
            int i = k % g.Nx, j = k / g.Nx;
            if (i > 0 && j > 0 && i < g.Nx - 1 && j < g.Ny - 1) Assert.IsTrue(recv[k] >= 0, $"cell {k}");
            if (recv[k] >= 0) Less(filled[recv[k]], filled[k]);
            else outlet += acc[k];
        }
        Close(outlet, n * 900, -2);
        Assert.AreEqual(n, order.Distinct().Count());
    }

    /// <summary>
    /// What:  receivers and upslope area on a plane that rises to the north.
    /// Why:   it is the simplest case of flow.
    /// ELI18: On a slope, water goes straight down and adds up.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ComputeTerrainFeatures_TiltedPlane_DrainsStraightDown()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        int k = At(g, 0, 0), j = k / g.Nx;

        // Act
        var (_, _, f) = Make(g, Synthetic.Plane(g, 0, 0.3));

        // Assert
        Assert.AreEqual(k - g.Nx, f.Receiver[k]);
        Close(f.FlowAcc[k], (g.Ny - j) * 900, -1);
    }

    /// <summary>
    /// What:  the valley drop and crest rise on the same plane.
    /// Why:   the slope wind of the night uses them.
    /// ELI18: A cell knows how far it is below the top and above the bottom.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ComputeTerrainFeatures_TiltedPlane_MeasuresDropAndRise()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        int k = At(g, 0, 0);

        // Act
        var (t, _, f) = Make(g, Synthetic.Plane(g, 0, 0.3));

        // Assert
        double south = t.Elevation[k % g.Nx], north = t.Elevation[(g.Ny - 1) * g.Nx + (k % g.Nx)];
        Close(f.ValleyDrop[k], t.Elevation[k] - south, 0);
        Close(f.CrestRise[k], north - t.Elevation[k], 0);
        Close(f.CrestDist[k], (g.Ny - 1 - k / g.Nx) * 30, 0);
    }

    /// <summary>
    /// What:  drop, rise and distance on a cone over a flat base.
    /// Why:   the walk must stop at the foot and at the top.
    /// ELI18: On a cone, the way down ends at its foot and the way up at its tip.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ComputeTerrainFeatures_Cone_StopsAtTheFootAndTheSummit()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(4000, 20);
        int k = At(g, 600, 0), flat = At(g, 1850, 1850);

        // Act
        var (t, _, f) = Make(g, Synthetic.Cone(g, 300, 1500));

        // Assert
        Greater(f.ValleyDrop[k], 160);
        Less(f.ValleyDrop[k], 200);
        Close(f.CrestRise[k], t.MaxElevation - t.Elevation[k], -1);
        Greater(f.CrestDist[k], 560);
        Less(f.CrestDist[k], 700);
        Less(f.ValleyDrop[flat], 1);
        Less(f.CrestRise[flat], 1);
    }

    /// <summary>
    /// What:  every feature of a flat plane.
    /// Why:   flat ground must change nothing in the fire.
    /// ELI18: Flat ground has no slope effects.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ComputeTerrainFeatures_FlatPlane_HasNoFeature()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(2000, 30);

        // Act
        var (_, _, f) = Make(g, Synthetic.Plane(g, 0, 0));

        // Assert
        for (int k = 0; k < g.Nx * g.Ny; k++)
        {
            Assert.AreEqual(0, f.ValleyDrop[k]);
            Assert.AreEqual(0, f.CrestRise[k]);
            Assert.AreEqual(0, f.Trench[k]);
            Assert.AreEqual(0, f.NarrowValley[k]);
        }
    }

    /// <summary>
    /// What:  drainage, gully axis, trench strength and gully base of a north-south valley.
    /// Why:   fire races up such trenches.
    /// ELI18: A steep valley is found, with its direction and its lowest point.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ComputeTerrainFeatures_NorthSouthValley_FindsTheTrench()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        int k = At(g, 0, 0), wall = At(g, 30, 0), far = At(g, 600, 0);

        // Act
        var (_, _, f) = Make(g, Synthetic.NsValley(g, 0.004, 0.05));

        // Assert
        Assert.AreEqual(1, f.Drainage[k]);
        Less(AngDiff(f.GullyAxis[k], 0), 5);
        Close(f.Trench[k], 1, 5);
        Assert.AreEqual(0, f.Drainage[wall]);
        Close(f.Trench[wall], 0.5, 5);
        Less(AngDiff(f.GullyAxis[wall], 0), 5);
        Assert.IsTrue(float.IsNaN(f.GullyAxis[far]));
        Assert.AreEqual(0, f.Trench[far]);
        int lowest = f.GullyBase[k];
        AtLeast(lowest, 0);
        Assert.AreEqual(lowest, f.GullyBase[wall]);
        AtMost(lowest / g.Nx, 1);
    }

    /// <summary>
    /// What:  a valley with walls under 10 degrees.
    /// Why:   a gentle valley must not speed up the fire.
    /// ELI18: A shallow valley is not a trench.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ComputeTerrainFeatures_ShallowValley_HasNoTrench()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);

        // Act
        var (_, _, f) = Make(g, Synthetic.NsValley(g, 0.0005, 0.05));

        // Assert
        Assert.AreEqual(0, f.Trench[At(g, 0, 0)]);
    }

    /// <summary>
    /// What:  a narrow gully 60 m deep with steep walls and a steep floor.
    /// Why:   it is the typical place of an eruptive fire.
    /// ELI18: A deep narrow gully is marked strongly, also on its walls.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ComputeTerrainFeatures_VGully_IsANarrowTrench()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(2400, 20);
        double tan25 = FsMath.Tan(25 * Math.PI / 180), tan30 = FsMath.Tan(30 * Math.PI / 180);
        float[] z = Synthetic.Surface(g, (x, y) => 500 + Math.Min(Math.Abs(x) * tan25, 60) + tan30 * y);
        int k = At(g, 0, -200);

        // Act
        var (_, _, f) = Make(g, z);

        // Assert
        Assert.AreEqual(1, f.Drainage[k]);
        Greater(f.Trench[k], 0.95);
        Less(AngDiff(f.GullyAxis[k], 0), 5);
        Assert.AreEqual(1, f.NarrowValley[k]);
        Close(f.Trench[At(g, 40, -200)], f.Trench[k] * (1 - 40.0 / 60), 2);
        Greater(f.ValleyDrop[At(g, 100, -200)], 20);
    }

    /// <summary>
    /// What:  the same walls around a 450 m floor and around a 120 m floor.
    /// Why:   only narrow valleys channel the wind.
    /// ELI18: A wide valley is not narrow; a tight one is.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    [DataRow(300.0, 0)]
    [DataRow(60.0, 1)]
    public void ComputeTerrainFeatures_FlatFlooredValley_IsNarrowOnlyWhenTight(double halfFloor, int narrow)
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        float[] z = Synthetic.Surface(g, (x, y) => 500 + 0.02 * y + (Math.Abs(x) > halfFloor ? (Math.Abs(x) - halfFloor) * 0.5 : 0) + 0.0002 * x * x);
        int k = At(g, 0, -600);

        // Act
        var (_, _, f) = Make(g, z);

        // Assert
        Assert.AreEqual(1, f.Drainage[k]);
        Assert.AreEqual(narrow, f.NarrowValley[k]);
    }

    /// <summary>
    /// What:  the saddle and ridge marks of two summits joined by a crest.
    /// Why:   fire and wind behave differently there.
    /// ELI18: The pass and the crest are marked; the sides are not.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ComputeTerrainFeatures_SaddleRidge_MarksSaddleAndCrestOnly()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(4000, 30);

        // Act
        var (_, _, f) = Make(g, Synthetic.SaddleRidge(g));

        // Assert
        Assert.AreEqual(1, f.Saddle[At(g, 0, 0)]);
        Assert.AreEqual(1, f.Ridge[At(g, 1000, 0)]);
        Assert.AreEqual(0, f.Ridge[At(g, 0, -900)]);
        Assert.AreEqual(0, f.Saddle[At(g, 0, -900)]);
    }

    /// <summary>
    /// What:  cliff marks on the walls of a mesa, from the 30 m grid and from 10 m elevations.
    /// Why:   cliffs stop the fire.
    /// ELI18: The steep sides of a table hill are cliffs; its top is not.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ComputeTerrainFeatures_Mesa_MarksTheWallsAsCliffs()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30), g10 = Synthetic.TestGrid(3000, 10);
        var (t, d, f) = Make(g, Synthetic.Mesa(g, 1000, 200));
        var hi = new TerrainHiRes { Grid = g10, Elevation = Synthetic.Mesa(g10, 1000, 200) };
        int centre = At(g, 0, 0);

        // Act
        int coarse = f.Cliff.Count(c => c != 0);
        Array.Fill(t.Landform, (byte)Landform.MidSlope);
        TerrainFeaturesExt fine = TerrainFeaturesExt.ComputeTerrainFeatures(t, d, hi);

        // Assert
        Greater(coarse, 0);
        Assert.AreEqual(0, f.Cliff[centre]);
        Assert.IsTrue(fine.Cliff[At(g, 500, 0)] == 1 || fine.Cliff[At(g, 510, 0)] == 1 || fine.Cliff[At(g, 490, 0)] == 1);
        Assert.AreEqual(0, fine.Cliff[centre]);
    }

    /// <summary>
    /// What:  the slope at the 30 m scale on a plane and on a fine corrugation.
    /// Why:   small bumps must not count as steep ground.
    /// ELI18: A flat tilt keeps its angle; small waves are smoothed.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void SlopeAtScale_PlaneAndCorrugation_KeepsThePlaneAndSmoothsTheBumps()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(2000, 20);
        Terrain plane = Analysis.BuildTerrain(g, Synthetic.Plane(g, FsMath.Tan(0.3), 0), "s");
        Terrain waves = Analysis.BuildTerrain(g, Synthetic.Surface(g, (x, _) => 500 + 10 * FsMath.Sin((2 * Math.PI * x) / 60)), "s");

        // Act
        float[] s = TerrainFeaturesExt.SlopeAtScale(plane), smooth = TerrainFeaturesExt.SlopeAtScale(waves);

        // Assert
        Close(s[At(g, 0, 0)], 0.3 * 180 / Math.PI, 3);
        Less(smooth.Sum(v => (double)v), 0.8 * waves.SlopeDeg.Sum(v => (double)v));
    }

    /// <summary>
    /// What:  the crest search from a south slope with north wind and south wind.
    /// Why:   the lee eddy and the slope fire need the crest upwind.
    /// ELI18: From below a ridge, we find the ridge in the direction of the wind.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void Crest_EastWestRidge_FindsTheCrestUpwind()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(4000, 30);
        var (t, d, f) = Make(g, Synthetic.EwRidge(g, 300, 500));
        int k = At(g, 0, -300);

        // Act
        CrestInfo? c = f.Crest(k, 0);

        // Assert
        Assert.IsNotNull(c);
        AtLeast(c.D, 270);
        AtMost(c.D, 360);
        AtMost(Math.Abs(g.Y0 + c.KCrest / g.Nx * 30), 60);
        Greater(c.ZCrest, t.Elevation[k]);
        Close(c.Relief, c.ZCrest - (t.Elevation[k] - d.HeightAboveValley[k]), 4);
        Assert.IsNull(f.Crest(k, 180));
        Assert.AreEqual(c.KCrest, f.Crest(k, 8)!.KCrest);
        Assert.IsNull(f.Crest(k, 90));
        Assert.IsNull(f.Crest(At(g, 0, -1300), 0));
    }

    /// <summary>
    /// What:  the crest maps of a whole wind sector against single searches.
    /// Why:   the fire uses the maps, the display uses the search.
    /// ELI18: The map of all cells agrees with the answer for one cell.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void CrestSector_WholeSector_AgreesWithCrest()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        var (_, _, f) = Make(g, Synthetic.EwRidge(g, 300, 500));

        // Act
        CrestSectorMaps sector = f.CrestSector(3);

        // Assert
        Assert.AreEqual(0, sector.SectorFromDeg);
        int found = 0;
        for (int k = 0; k < g.Nx * g.Ny; k += 17)
        {
            CrestInfo? c = f.Crest(k, 0);
            if (c == null)
            {
                Assert.AreEqual(-1, sector.KCrest[k]);
                continue;
            }
            found++;
            Assert.AreEqual(c.KCrest, sector.KCrest[k]);
            Assert.AreEqual(c.D, sector.D[k]);
        }
        Greater(found, 10);
    }

    /// <summary>
    /// What:  features rebuilt from a copy of their plain arrays.
    /// Why:   another thread receives the arrays only.
    /// ELI18: A copy of the data answers like the original.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void RestoreTerrainFeatures_PlainData_KeepsArraysAndCrests()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        var (t, d, f) = Make(g, Synthetic.EwRidge(g, 300, 500));
        int k = At(g, 0, -300);

        // Act
        TerrainFeaturesExt r = TerrainFeaturesExt.RestoreTerrainFeatures(f.Data(), t, d);
        CrestInfo? a = r.Crest(k, 0), b = f.Crest(k, 0);

        // Assert
        CollectionAssert.AreEqual(f.Trench, r.Trench);
        Assert.AreEqual((b?.D, b?.ZCrest, b?.Relief, b?.KCrest), (a?.D, a?.ZCrest, a?.Relief, a?.KCrest));
    }

    /// <summary>
    /// What:  the time of the features and one crest sector on 200 x 200 cells.
    /// Why:   the user waits for this at the start of a scenario.
    /// ELI18: A large terrain is analysed quickly.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ComputeTerrainFeatures_200By200_TakesLessThan150Ms()
    {
        // Arrange
        GridSpec g = Grid.MakeGridSpec(Synthetic.Origin, 6000, 30);
        Terrain t = Analysis.BuildTerrain(g, Synthetic.RandomHills(g, 3, 60, 300), "perf");
        TerrainDerived d = Analysis.TerrainDerived(t);
        TerrainFeaturesExt.ComputeTerrainFeatures(t, d);
        double best = double.PositiveInfinity;

        // Act
        for (int run = 0; run < 3; run++)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            TerrainFeaturesExt.ComputeTerrainFeatures(t, d).CrestSector(270);
            best = Math.Min(best, System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
        }

        // Assert
        Assert.AreEqual(200, g.Nx);
        Less(best, 150);
    }
}
