// src/terrain/analysis.test.ts carried over.
using Fs.Solver.Core;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Check;
using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public sealed class AnalysisTests
{
    static double Rad => Units.Rad;

    static Terrain Build(GridSpec g, float[] z) => Analysis.BuildTerrain(g, z, "synthetic");
    static int At(GridSpec g, double x, double y) => Grid.CellAt(g, x, y);
    static double Angle(double a, double b) => Math.Abs(Units.AngleDiffDeg(a, b));
    static Landform Class(Terrain t, double x, double y) => (Landform)t.Landform[At(t.Grid, x, y)];

    /// <summary>
    /// What:  slope, aspect, gradient, TPI and curvature of a plane rising to the north.
    /// Why:   a wrong gradient or edge padding moves the whole fire spread.
    /// ELI18: A flat tilted board has the same slope everywhere, also at its edges.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void BuildTerrain_PlaneRisingNorth_FacesSouthWithTheExactSlope()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        double grade = Math.Tan(20 / Rad);

        // Act
        Terrain t = Build(g, Synthetic.Plane(g, 0, grade));

        // Assert
        foreach (int k in new[] { 0, g.Nx - 1, (g.Ny >> 1) * g.Nx + (g.Nx >> 1), g.Nx * g.Ny - 1, g.Nx * (g.Ny - 1) })
        {
            Close(t.SlopeDeg[k], 20, 3);
            Close(t.AspectDeg[k], 180, 3);
            Close(t.Dzdy[k], grade, 5);
            Close(t.Dzdx[k], 0, 6);
            Less(Math.Abs(t.Tpi[k]), 0.05);
            Less(Math.Abs(t.Curvature[k]), 1e-6);
        }
    }

    /// <summary>
    /// What:  the aspect and slope of planes turned in five directions.
    /// Why:   a swapped axis turns a north slope into an east slope.
    /// ELI18: Tilted boards face the direction that we expect.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    [DataRow(0.2, 0.0, 270.0)]
    [DataRow(-0.2, 0.0, 90.0)]
    [DataRow(0.0, -0.2, 0.0)]
    [DataRow(0.1, 0.1, 225.0)]
    [DataRow(-0.1, 0.1, 135.0)]
    public void BuildTerrain_PlaneInOtherDirections_GivesTheMatchingAspect(double gx, double gy, double aspect)
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        int k = (g.Ny >> 1) * g.Nx + (g.Nx >> 1);

        // Act
        Terrain t = Build(g, Synthetic.Plane(g, gx, gy));

        // Assert
        Less(Angle(t.AspectDeg[k], aspect), 1e-3);
        Close(t.SlopeDeg[k], Math.Atan(double.Hypot(gx, gy)) * Rad, 3);
    }

    /// <summary>
    /// What:  slope, aspect and landform of flat ground.
    /// Why:   flat ground must have no direction, not a random one.
    /// ELI18: Flat ground has no slope and faces no direction.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void BuildTerrain_FlatGround_HasNoAspectAndIsFlat()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);

        // Act
        Terrain t = Build(g, Synthetic.Plane(g, 0, 0));

        // Assert
        Assert.IsTrue(t.SlopeDeg.All(s => s == 0));
        Assert.IsTrue(t.AspectDeg.All(float.IsNaN));
        Assert.IsTrue(t.Landform.All(l => l == (byte)Landform.Flat));
        Assert.AreEqual(500, t.MinElevation);
        Assert.AreEqual(500, t.MaxElevation);
    }

    /// <summary>
    /// What:  the aspect just below and just above half a degree of slope.
    /// Why:   noise on nearly flat ground must not give a direction.
    /// ELI18: A very small slope faces no direction. A slightly larger one does.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void BuildTerrain_SlopeAroundHalfADegree_DefinesTheAspectOnlyAbove()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);

        // Act
        Terrain below = Build(g, Synthetic.Plane(g, 0, Math.Tan(0.4 / Rad)));
        Terrain above = Build(g, Synthetic.Plane(g, 0, Math.Tan(0.6 / Rad)));

        // Assert
        Assert.IsTrue(float.IsNaN(below.AspectDeg[100]));
        Close(above.AspectDeg[100], 180, 3);
    }

    /// <summary>
    /// What:  slope, aspect, uphill azimuth and the Peak class of a cone.
    /// Why:   every direction is checked at once; the apex must be the only peak.
    /// ELI18: A cone has the same slope all round and faces outward. Its top is a peak.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void BuildTerrain_Cone_FacesOutwardWithAPeakAtTheTop()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        const double H = 400, R = 1200;
        double expected = Math.Atan(H / R) * Rad;

        // Act
        Terrain t = Build(g, Synthetic.Cone(g, H, R));

        // Assert
        for (int a = 0; a < 360; a += 45)
        {
            int k = At(g, 600 * Math.Sin(a / Rad), 600 * Math.Cos(a / Rad));
            int ci = k % g.Nx, cj = k / g.Nx;
            double radial = (Math.Atan2(g.X0 + ci * g.CellSize, g.Y0 + cj * g.CellSize) * Rad + 360) % 360;
            Close(t.SlopeDeg[k], expected, 1);
            Less(Angle(t.AspectDeg[k], radial), 0.5);
            Less(Angle(t.AspectDeg[k], a), 3);
            Less(Angle(Analysis.UpslopeAzimuth(t, k), radial + 180), 0.5);
        }
        Assert.AreEqual(Landform.Peak, Class(t, 0, 0));
        Assert.AreNotEqual(Landform.Peak, Class(t, 700, 0));
    }

    /// <summary>
    /// What:  the gradient of a quadratic surface at an interior cell.
    /// Why:   the Horn weights must be exact for curved ground.
    /// ELI18: On a smooth bowl shape the computed slope is the true slope.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void BuildTerrain_QuadraticSurface_GivesTheExactGradient()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        float[] z = Synthetic.Surface(g, (x, y) => 500 + 1e-4 * x * x + 2e-4 * x * y - 5e-5 * y * y + 0.1 * x);
        int k = At(g, 300, -450);
        double cx = g.X0 + (k % g.Nx) * g.CellSize, cy = g.Y0 + (k / g.Nx) * g.CellSize;

        // Act
        Terrain t = Build(g, z);

        // Assert
        Close(t.Dzdx[k], 2e-4 * cx + 2e-4 * cy + 0.1, 4);
        Close(t.Dzdy[k], 2e-4 * cx - 1e-4 * cy, 4);
    }

    /// <summary>
    /// What:  wrong array sizes and no-data values.
    /// Why:   a NaN in the elevations would spread to every derived field.
    /// ELI18: Bad input is refused or repaired.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void BuildTerrain_BadInput_IsRefusedOrRepaired()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        float[] z = Synthetic.Plane(g, 0.1, 0);
        z[500] = float.NaN;
        float[] none = new float[g.Nx * g.Ny];
        Array.Fill(none, float.NaN);

        // Act
        Terrain t = Build(g, z);
        Terrain all = Build(g, none);

        // Assert
        Assert.Throws<Exception>(() => Analysis.BuildTerrain(g, new float[10], "x"));
        Assert.IsTrue(float.IsFinite(t.Elevation[500]));
        Assert.IsTrue(double.IsFinite(t.MinElevation) && double.IsFinite(t.MaxElevation));
        Assert.IsTrue(all.Elevation.All(v => v == 0));
    }

    static List<int> Hole(GridSpec g, int c)
    {
        var hole = new List<int>();
        for (int dj = -4; dj < 4; dj++)
            for (int di = -4; di < 4; di++) hole.Add(c + dj * g.Nx + di);
        return hole;
    }

    /// <summary>
    /// What:  a hole of 8 x 8 cells on a plateau beside a valley.
    /// Why:   filling with the mean of the domain made a false pit with cliffs around it.
    /// ELI18: A hole in flat high ground is filled with the same height, not with a lower one.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void BuildTerrain_HoleOnAPlateau_IsFilledFromItsSurroundings()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        float[] z = Synthetic.Surface(g, (_, y) => y > -600 ? 1000 : 400);
        int c = At(g, 600, 600);
        List<int> hole = Hole(g, c);
        foreach (int k in hole) z[k] = float.NaN;

        // Act
        Terrain t = Build(g, z);

        // Assert
        foreach (int k in hole) Close(t.Elevation[k], 1000, 3);
        for (int dj = -7; dj < 7; dj++)
            for (int di = -7; di < 7; di++)
            {
                int k = c + dj * g.Nx + di;
                Less(t.SlopeDeg[k], 0.01);
                Assert.AreNotEqual((byte)Landform.Cliff, t.Landform[k]);
                Assert.AreNotEqual((byte)Landform.Gully, t.Landform[k]);
            }
    }

    /// <summary>
    /// What:  a hole in a plane, and the input array after the fill.
    /// Why:   the fill must continue the slope and must not change the caller's data.
    /// ELI18: A hole in a tilted board is filled with the board. The input stays as it was.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void BuildTerrain_HoleInAPlane_IsFilledWithThePlaneOnACopy()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(3000, 30);
        List<int> hole = Hole(g, At(g, 600, 600));
        float[] p = Synthetic.Plane(g, 0.1, -0.05);
        float[] reference = (float[])p.Clone();
        foreach (int k in hole) p[k] = float.NaN;

        // Act
        Terrain t = Build(g, p);

        // Assert
        foreach (int k in hole) Less(Math.Abs(t.Elevation[k] - reference[k]), 0.05);
        Assert.IsTrue(float.IsNaN(p[hole[0]]));
    }

    /// <summary>
    /// What:  an aspect that rounds to 360 degrees in float32.
    /// Why:   a stored 360 breaks every sector lookup that expects 0 to below 360.
    /// ELI18: A direction just west of north is stored as 0, never as 360.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void BuildTerrain_AspectThatRoundsTo360_StaysBelow360()
    {
        // Arrange
        GridSpec g = Grid.MakeGridSpec(Synthetic.Origin, 150, 30);
        float[] z = Synthetic.Surface(g, (_, y) => -0.2 * y);
        int kc = 2 * g.Nx + 2;
        z[kc + 1] = 1e-9f;

        // Act
        Terrain t = Build(g, z);
        double aspect = t.AspectDeg[kc];
        bool allBelow = t.AspectDeg.All(a => float.IsNaN(a) || a < 360);
        t.Dzdx[kc] = -1e-18f;
        t.Dzdy[kc] = 0.2f;
        double up = Analysis.UpslopeAzimuth(t, kc);

        // Assert
        AtLeast(aspect, 0);
        Less(aspect, 360);
        Less(Angle(aspect, 0), 1e-3);
        Assert.IsTrue(allBelow);
        AtLeast(up, 0);
        Less(up, 360);
    }

    /// <summary>
    /// What:  a grid with more columns than rows, with a plane and then a bump.
    /// Why:   a swapped nx and ny reads cells from the wrong place.
    /// ELI18: A wide grid keeps east to the right and north upward.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void BuildTerrain_NonSquareGrid_KeepsTheRowOrder()
    {
        // Arrange
        GridSpec g = Synthetic.Rect(150, 90, 30, -2235, -1335);
        double expected = (Math.Atan2(-0.1, 0.2) * Rad + 360) % 360;
        float[] bump = Synthetic.Surface(g, (x, y) => 500 + 200 * Math.Exp(-((x - 1515) * (x - 1515) + (y - 795) * (y - 795)) / (2 * 300.0 * 300)));

        // Act
        Terrain t = Build(g, Synthetic.Plane(g, 0.1, -0.2));
        Terrain b = Build(g, bump);

        // Assert
        foreach (int k in new[] { 0, g.Nx - 1, 45 * g.Nx + 70, g.Nx * g.Ny - 1 })
        {
            Less(Angle(t.AspectDeg[k], expected), 1e-3);
            Less(Math.Abs(t.Tpi[k]), 0.05);
        }
        int top = At(g, 1515, 795);
        Assert.AreEqual(71 * g.Nx + 125, top);
        Close(b.Elevation[top], 700, 0);
        Assert.AreEqual((byte)Landform.Peak, b.Landform[top]);
        Less(Angle(b.AspectDeg[At(g, 1515, 495)], 180), 0.1);
        Less(Angle(b.AspectDeg[At(g, 1815, 795)], 90), 0.1);
    }

    /// <summary>
    /// What:  grids of a few cells.
    /// Why:   the edge padding must not read outside the arrays.
    /// ELI18: Very small maps work too.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    [DataRow(2, 2)]
    [DataRow(3, 5)]
    [DataRow(7, 2)]
    public void BuildTerrain_TinyGrid_GivesFiniteFields(int nx, int ny)
    {
        // Arrange
        GridSpec g = Synthetic.Rect(nx, ny, 30, 0, 0);

        // Act
        Terrain t = Build(g, Synthetic.Surface(g, (x, y) => 500 + 0.1 * x + 0.05 * y));

        // Assert
        foreach (float[] f in new[] { t.SlopeDeg, t.Dzdx, t.Dzdy, t.Tpi, t.Curvature }) Assert.IsTrue(f.All(float.IsFinite));
        Close(t.SlopeDeg[0], Math.Atan(double.Hypot(0.1, 0.05)) * Rad, 3);
        Assert.IsTrue(double.IsFinite(Analysis.ReliefStats(t).MeanTRI));
    }

    static (GridSpec G, Terrain T, int K) Slope20()
    {
        GridSpec g = Synthetic.TestGrid(2000, 20);
        return (g, Build(g, Synthetic.Plane(g, 0, Math.Tan(20 / Rad))), At(g, 0, 0));
    }

    /// <summary>
    /// What:  the slope along four directions.
    /// Why:   the fire uses the sign: uphill is faster, downhill is slower.
    /// ELI18: Up is positive, down is negative, sideways is zero.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void DirectionalSlopeDeg_PlaneRisingNorth_IsPositiveUphill()
    {
        // Arrange
        var (_, t, k) = Slope20();

        // Act
        double north = Analysis.DirectionalSlopeDeg(t, k, 0), south = Analysis.DirectionalSlopeDeg(t, k, 180);
        double east = Analysis.DirectionalSlopeDeg(t, k, 90), diagonal = Analysis.DirectionalSlopeDeg(t, k, 45);

        // Assert
        Close(north, 20, 4);
        Close(south, -20, 4);
        Close(east, 0, 4);
        Close(diagonal, Math.Atan(Math.Tan(20 / Rad) * Math.Sqrt(0.5)) * Rad, 4);
    }

    /// <summary>
    /// What:  the uphill azimuth on a slope and on flat ground.
    /// Why:   flat ground has no uphill; a number there would steer the fire.
    /// ELI18: The uphill direction is opposite to the facing direction.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void UpslopeAzimuth_SlopeAndFlat_PointsUphillOrIsNaN()
    {
        // Arrange
        var (g, t, k) = Slope20();
        Terrain flat = Build(g, Synthetic.Plane(g, 0, 0));

        // Act
        double up = Analysis.UpslopeAzimuth(t, k), none = Analysis.UpslopeAzimuth(flat, k);

        // Assert
        Close(up, 0, 4);
        Assert.IsTrue(double.IsNaN(none));
    }

    /// <summary>
    /// What:  curvature, TPI, landform, valley axis and Hessian of a north to south valley.
    /// Why:   the gully effects depend on the axis and the drainage direction.
    /// ELI18: In a long valley that falls to the south, C# finds the valley and its direction.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ValleyAxis_NorthSouthValley_DrainsSouth()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(4000, 30);
        Terrain t = Build(g, Synthetic.NsValley(g, 4e-4, 0.2));
        int k = At(g, 0, 0);

        // Act
        double axis = Analysis.ValleyAxisAzimuth(t, k), down = Analysis.DownValleyAzimuth(t, k);
        HessianInfo h = Analysis.HessianAt(t, k);

        // Assert
        Less(t.Curvature[k], -5e-4);
        Close(t.Curvature[k], -8e-4, 5);
        Less(t.Tpi[k], -5);
        Assert.AreEqual((byte)Landform.Gully, t.Landform[k]);
        Less(Math.Min(axis, 180 - axis), 1);
        Less(Angle(down, 180), 1);
        Close(h.LambdaMax, 8e-4, 5);
        Less(Math.Abs(h.LambdaMin), 1e-5);
        Close(h.AcrossValleyAzimuth, 90, 1);
    }

    /// <summary>
    /// What:  the axis and drainage direction of a valley that runs north-east to south-west.
    /// Why:   an axis rule that only works along the grid lines fails on real valleys.
    /// ELI18: A slanted valley is found with its slanted direction.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ValleyAxis_ObliqueValley_FollowsTheValley()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(4000, 30);
        double c = Math.Sqrt(0.5);
        float[] z = Synthetic.Surface(g, (x, y) =>
        {
            double across = x * c - y * c, along = x * c + y * c;
            return 500 + 4e-4 * across * across + 0.15 * along;
        });
        Terrain t = Build(g, z);
        int k = At(g, 0, 0);

        // Act
        double axis = Analysis.ValleyAxisAzimuth(t, k), down = Analysis.DownValleyAzimuth(t, k);

        // Assert
        Less(Angle(axis, 45), 1);
        Less(Angle(down, 225), 1);
    }

    /// <summary>
    /// What:  a V-shaped gully with planar walls.
    /// Why:   only the bottom line converges; the straight walls must not read as gully.
    /// ELI18: In a V-shaped cut, the bottom is a gully and the sides are plain slopes.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ClassifyLandforms_VShapedGully_IsCurvedOnTheAxisOnly()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(4000, 30);
        double wall = Math.Tan(20 * Units.Deg);

        // Act
        Terrain t = Build(g, Synthetic.Surface(g, (x, y) => 500 + wall * Math.Abs(x) + 0.15 * y));
        TerrainDerived d = Analysis.TerrainDerived(t);
        int axis = At(g, 0, 0);

        // Assert
        Less(t.Curvature[axis], -1e-3);
        Less(d.PlanCurvature[axis], -1e-3);
        Assert.AreEqual((byte)Landform.Gully, t.Landform[axis]);
        Less(Angle(Analysis.DownValleyAzimuth(t, axis), 180), 2);
        foreach (double x in new double[] { -450, 450 })
        {
            int k = At(g, x, 0);
            Less(Math.Abs(t.Curvature[k]), 1e-5);
            Assert.AreNotEqual((byte)Landform.Gully, t.Landform[k]);
            Close(t.AspectDeg[k], (Math.Atan2(-Math.Sign(x) * wall, -0.15) * Rad + 360) % 360, 2);
        }
    }

    /// <summary>
    /// What:  the valley axis on a plane and on a ridge.
    /// Why:   a ridge read as a valley would channel wind and cold air on a crest.
    /// ELI18: A flat board and a ridge have no valley direction.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ValleyAxisAzimuth_PlaneOrRidge_IsNaN()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(4000, 30);
        int k = At(g, 0, 0);

        // Act
        double plane = Analysis.ValleyAxisAzimuth(Build(g, Synthetic.Plane(g, 0.1, 0.1)), k);
        double ridge = Analysis.ValleyAxisAzimuth(Build(g, Synthetic.NsValley(g, -4e-4, 0.2)), k);

        // Assert
        Assert.IsTrue(double.IsNaN(plane));
        Assert.IsTrue(double.IsNaN(ridge));
    }

    /// <summary>
    /// What:  the signs of TPI and curvature on crests and in troughs.
    /// Why:   a flipped sign swaps ridges and valleys everywhere.
    /// ELI18: Tops are positive and bottoms are negative.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void BuildTerrain_CorrugatedGround_HasPositiveCrestsAndNegativeTroughs()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(4000, 30);

        // Act
        Terrain t = Build(g, Synthetic.Corrugated(g, 100, 1200));
        TerrainDerived d = Analysis.TerrainDerived(t);
        int crest = At(g, 0, 0), trough = At(g, 600, 0);

        // Assert
        Greater(t.Tpi[crest], 20);
        Less(t.Tpi[trough], -20);
        Greater(t.Curvature[crest], 1e-3);
        Less(t.Curvature[trough], -1e-3);
        Greater(d.TpiSmall[crest], 0);
        Less(d.TpiSmall[trough], 0);
    }

    static readonly double[] Rows = [-1500, -500, 0, 700, 1400];

    static void AllIn(Terrain t, double x, params Landform[] allowed)
    {
        foreach (double y in Rows) Assert.IsTrue(allowed.Contains(Class(t, x, y)), $"x={x} y={y}: {Class(t, x, y)}");
    }

    /// <summary>
    /// What:  the classes across level parallel ridges and valleys.
    /// Why:   the classes drive wind speed-up and moisture.
    /// ELI18: Tops are ridges, bottoms are valley floors and the sides are slopes.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ClassifyLandforms_LevelRidgesAndValleys_ClassesEachPosition()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(6000, 30);

        // Act
        Terrain t = Build(g, Synthetic.Corrugated(g, 100, 1200));

        // Assert
        AllIn(t, 0, Landform.Ridge);
        AllIn(t, 600, Landform.ValleyFloor);
        AllIn(t, 300, Landform.MidSlope, Landform.UpperSlope, Landform.LowerSlope);
        AllIn(t, 150, Landform.UpperSlope, Landform.Ridge, Landform.Spur);
        AllIn(t, 480, Landform.LowerSlope, Landform.ValleyFloor, Landform.Gully);
    }

    /// <summary>
    /// What:  the classes of the same ridges on a regional slope.
    /// Why:   sloping crests and troughs are spurs and gullies, not ridges and floors.
    /// ELI18: On tilted ground the tops are spurs and the bottoms are gullies.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ClassifyLandforms_SlopingRidgesAndValleys_GivesSpursAndGullies()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(6000, 30);

        // Act
        Terrain t = Build(g, Synthetic.Corrugated(g, 100, 1200, 0.25));

        // Assert
        AllIn(t, 0, Landform.Spur);
        AllIn(t, 600, Landform.Gully);
    }

    /// <summary>
    /// What:  a pass between two summits.
    /// Why:   saddles speed up fire; a false saddle on a flank is a false warning.
    /// ELI18: The low point between two hills is a saddle. The hill tops are peaks.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ClassifyLandforms_TwoSummits_GivesASaddleAndTwoPeaks()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(6000, 30);

        // Act
        Terrain t = Build(g, Synthetic.SaddleRidge(g));
        double axis = Analysis.ValleyAxisAzimuth(t, At(g, 0, 0));

        // Assert
        Assert.AreEqual(Landform.Saddle, Class(t, 0, 0));
        Assert.AreEqual(Landform.Saddle, Class(t, 30, -30));
        Assert.AreEqual(Landform.Peak, Class(t, 1000, 0));
        Assert.AreEqual(Landform.Peak, Class(t, -1000, 0));
        Assert.IsTrue(new[] { Landform.Ridge, Landform.Saddle, Landform.Peak }.Contains(Class(t, 500, 0)));
        int bad = 0;
        for (int k = 0; k < t.Landform.Length; k++)
        {
            double y = g.Y0 + (k / g.Nx) * g.CellSize;
            if (Math.Abs(y) > 500 && t.Landform[k] is (byte)Landform.Saddle or (byte)Landform.Peak) bad++;
        }
        Assert.AreEqual(0, bad);
        Assert.IsTrue(double.IsNaN(axis) || Math.Abs(axis - 90) < 5);
    }

    /// <summary>
    /// What:  slopes above 45 degrees, on a smooth step and on a mesa wall.
    /// Why:   cliffs stop or jump the fire; a missed cliff changes the whole run.
    /// ELI18: Very steep ground is a cliff.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ClassifyLandforms_SlopeOver45Degrees_IsCliff()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(6000, 30);

        // Act
        Terrain t = Build(g, Synthetic.Surface(g, (x, _) => 500 + 300 / (1 + Math.Exp(-x / 60))));
        Terrain mesa = Build(g, Synthetic.Mesa(g, 600, 150));

        // Assert
        Assert.AreEqual(Landform.Cliff, Class(t, 0, 0));
        Assert.AreNotEqual(Landform.Cliff, Class(t, 1500, 0));
        Assert.AreEqual(Landform.Cliff, Class(mesa, 300, 0));
    }

    /// <summary>
    /// What:  the classes of a uniform plane.
    /// Why:   noise must not create ridges or gullies.
    /// ELI18: A flat tilted board has only slope classes.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ClassifyLandforms_UniformPlane_HasSlopeClassesOnly()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(6000, 30);

        // Act
        Terrain t = Build(g, Synthetic.Plane(g, 0.05, 0.2));

        // Assert
        Assert.IsTrue(t.Landform.All(l => l is (byte)Landform.UpperSlope or (byte)Landform.MidSlope or (byte)Landform.LowerSlope));
    }

    /// <summary>
    /// What:  a changed cliff threshold.
    /// Why:   the option would be silently ignored.
    /// ELI18: When we lower the cliff limit, more ground is a cliff.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void BuildTerrain_ChangedThreshold_IsUsedAndKept()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(6000, 30);
        var options = new BuildTerrainOptions { Thresholds = x => x.CliffSlopeDeg = 20 };

        // Act
        Terrain t = Analysis.BuildTerrain(g, Synthetic.Corrugated(g, 100, 1200), "x", options);

        // Assert
        Assert.AreEqual(Landform.Cliff, Class(t, 300, 0));
        Assert.AreEqual(20, Analysis.TerrainDerived(t).Thresholds.CliffSlopeDeg);
    }

    /// <summary>
    /// What:  the time of buildTerrain on 200 x 200 cells, best of three.
    /// Why:   the app builds the terrain while the user waits.
    /// ELI18: C# builds a large map in less than 200 ms.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void BuildTerrain_LargeGrid_TakesLessThan200Ms()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(6000, 30);
        float[] z = Synthetic.RandomHills(g, 7);
        Analysis.BuildTerrain(g, z, "warm-up");
        double best = double.PositiveInfinity;

        // Act
        for (int r = 0; r < 3; r++)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Analysis.BuildTerrain(g, z, "perf");
            best = Math.Min(best, System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
        }

        // Assert
        Assert.AreEqual(200, g.Nx);
        Less(best, 200);
    }

    /// <summary>
    /// What:  the derived fields of a copy of a terrain.
    /// Why:   a terrain that comes from another process has no cached fields.
    /// ELI18: A copied terrain computes its extra fields again and keeps them.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void TerrainDerived_CopiedTerrain_IsRebuiltThenCached()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(2000, 20);
        Terrain t = Build(g, Synthetic.Corrugated(g, 50, 800));
        Terrain copy = t.Copy();
        TerrainDerived d0 = Analysis.TerrainDerived(t);

        // Act
        TerrainDerived d1 = Analysis.TerrainDerived(copy);

        // Assert
        Assert.AreNotSame(d0, d1);
        CollectionAssert.AreEqual(d0.TpiSmall[..50], d1.TpiSmall[..50]);
        Assert.AreSame(d1, Analysis.TerrainDerived(copy));
    }

    /// <summary>
    /// What:  the sliding minimum and maximum against a full search.
    /// Why:   the fast filter feeds relief and position on the slope.
    /// ELI18: The fast search and the slow search find the same lowest and highest values.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void SlidingMinMax_RandomField_MatchesAFullSearch()
    {
        // Arrange
        GridSpec g = Grid.MakeGridSpec(new LatLon { Lat = 0, Lon = 0 }, 37 * 10, 10);
        float[] f = Synthetic.RandomHills(g, 3, 10, 50);
        const int R = 4;

        // Act
        var (min, max) = Analysis.SlidingMinMax(g, f, R);

        // Assert
        for (int j = 0; j < g.Ny; j += 3)
            for (int i = 0; i < g.Nx; i += 2)
            {
                float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
                for (int jj = Math.Max(0, j - R); jj <= Math.Min(g.Ny - 1, j + R); jj++)
                    for (int ii = Math.Max(0, i - R); ii <= Math.Min(g.Nx - 1, i + R); ii++)
                    {
                        lo = Math.Min(lo, f[jj * g.Nx + ii]);
                        hi = Math.Max(hi, f[jj * g.Nx + ii]);
                    }
                Assert.AreEqual(lo, min[j * g.Nx + i]);
                Assert.AreEqual(hi, max[j * g.Nx + i]);
            }
    }

    /// <summary>
    /// What:  wind shelter behind an east-west ridge, for two wind directions, and on a plane.
    /// Why:   the fire model slows the wind in the lee.
    /// ELI18: Behind a ridge the wind is weaker. In front of it the wind is not.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void WindShelter_EastWestRidge_SheltersTheLeeSide()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(4000, 30);
        Terrain t = Build(g, Synthetic.EwRidge(g, 300, 400));
        Terrain p = Build(g, Synthetic.Plane(g, 0, Math.Tan(15 / Rad)));

        // Act
        float[] north = Analysis.WindShelter(t, 0), south = Analysis.WindShelter(t, 180);

        // Assert
        Less(north[At(g, 0, 400)], -10);
        Greater(north[At(g, 0, -300)], 10);
        Less(Math.Abs(north[At(g, 0, 1900)]), 1);
        Greater(south[At(g, 0, 400)], 10);
        Less(south[At(g, 0, -300)], -10);
        Close(Analysis.WindShelter(p, 0)[At(g, 0, 0)], 15, 3);
        Close(Analysis.WindShelter(p, 180)[At(g, 0, 0)], -15, 3);
    }

    /// <summary>
    /// What:  height above the valley and local relief beside a gorge.
    /// Why:   cold air pools and thermal belts come from these.
    /// ELI18: The bottom of the gorge is at zero height. The plateau is 400 m above it.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void TerrainDerived_Gorge_GivesTheHeightAboveTheValley()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(4000, 20);
        Terrain t = Build(g, Synthetic.EwGorge(g, 400, 150));

        // Act
        TerrainDerived d = Analysis.TerrainDerived(t);

        // Assert
        Close(d.HeightAboveValley[At(g, 0, 0)], 0, 3);
        Close(d.HeightAboveValley[At(g, 0, 900)], 400, -1);
        Close(d.LocalRelief[At(g, 0, 300)], 400, -1);
    }

    /// <summary>
    /// What:  compass points and aspect names.
    /// Why:   the explanations name directions with these words.
    /// ELI18: Angles become words like "N" or "north-west-facing".
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void CompassNames_Angles_GivesTheWords()
    {
        // Arrange
        double[] angles = [0, 359, 135, -90, double.NaN];

        // Act
        string[] points = [.. angles.Select(Analysis.CompassPoint)];
        string northWest = Analysis.AspectName(315), flat = Analysis.AspectName(double.NaN);

        // Assert
        CollectionAssert.AreEqual(new[] { "N", "N", "SE", "W", "" }, points);
        Assert.AreEqual("north-west-facing", northWest);
        Assert.AreEqual("flat", flat);
    }

    /// <summary>
    /// What:  relief statistics of nearly flat and of mountainous ground.
    /// Why:   the site description shows the class.
    /// ELI18: Flat ground is called flat. Deep folded ground is called mountainous.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ReliefStats_FlatAndMountainousGround_ClassesThem()
    {
        // Arrange
        GridSpec g = Synthetic.TestGrid(4000, 30);

        // Act
        ReliefStats flat = Analysis.ReliefStats(Build(g, Synthetic.Plane(g, 0.001, 0)));
        ReliefStats mountain = Analysis.ReliefStats(Build(g, Synthetic.Corrugated(g, 200, 1500, 0.1)));

        // Assert
        Assert.AreEqual(ReliefClass.Flat, flat.ReliefClass);
        Assert.AreEqual(0, flat.FractionSteep20);
        Assert.AreEqual(ReliefClass.Mountainous, mountain.ReliefClass);
        Greater(mountain.Relief, 400);
        Greater(mountain.FractionSteep20, 0.2);
        Close(mountain.LandformFractions.Sum(), 1, 6);
        Greater(mountain.MeanTRI, 5);
    }

    /// <summary>
    /// What:  the landform shares of the bundled Katoomba elevation data.
    /// Why:   synthetic shapes do not show whether real cliffs and gullies are found.
    /// ELI18: On the real map of Katoomba, C# finds cliffs, gullies, ridges and saddles.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ClassifyLandforms_KatoombaDem_FindsCliffsGulliesAndRidges()
    {
        // Arrange
        var (grid, elevation) = Synthetic.DemoDem("katoomba", new LatLon { Lat = -33.715, Lon = 150.285 }, 6000, 30);

        // Act
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        Terrain t = Analysis.BuildTerrain(grid, elevation, "demo");
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        ReliefStats r = Analysis.ReliefStats(t);
        TerrainDerived d = Analysis.TerrainDerived(t);

        // Assert
        Less(ms, 400);
        Assert.AreEqual(ReliefClass.Mountainous, r.ReliefClass);
        Greater(r.Relief, 400);
        double[] f = r.LandformFractions;
        Greater(f[(int)Landform.Cliff], 0.01);
        Greater(f[(int)Landform.Gully], 0.05);
        Less(f[(int)Landform.Gully], 0.3);
        Greater(f[(int)Landform.Ridge] + f[(int)Landform.Spur], 0.05);
        Greater(f[(int)Landform.Saddle], 0.002);
        Less(f[(int)Landform.Saddle], 0.06);
        Less(f[(int)Landform.Peak], 0.06);
        var cliffs = Enumerable.Range(0, t.Landform.Length).Where(k => t.Landform[k] == (byte)Landform.Cliff).Select(k => (double)d.RelPos[k]).ToList();
        Greater(cliffs.Average(), 0.3);
        Less(cliffs.Average(), 0.95);
    }

    /// <summary>
    /// What:  the mean relative position of ridge, gully and slope cells in the Grose Valley.
    /// Why:   ridges must lie higher than gullies on real ground.
    /// ELI18: In the real Grose Valley, ridges are high and gullies are low.
    /// </summary>
    [TestMethod]
    [TestCategory("Terrain")]
    public void ClassifyLandforms_GroseDem_PutsRidgesAboveGullies()
    {
        // Arrange
        var (grid, elevation) = Synthetic.DemoDem("grose", new LatLon { Lat = -33.62, Lon = 150.33 }, 6000, 30);

        // Act
        Terrain t = Analysis.BuildTerrain(grid, elevation, "demo");
        TerrainDerived d = Analysis.TerrainDerived(t);
        double Mean(Landform f) => Enumerable.Range(0, t.Landform.Length).Where(k => t.Landform[k] == (byte)f).Average(k => (double)d.RelPos[k]);

        // Assert
        Greater(Mean(Landform.Ridge), Mean(Landform.Gully) + 0.15);
        Greater(Mean(Landform.UpperSlope), Mean(Landform.LowerSlope));
    }
}
