// src/fuel/infer.test.ts carried over.
using Fs.Solver.Core;
using Fs.Solver.Fuel;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.TerrainFuel;

[TestClass]
public sealed class InferTests
{
    static FuelType Canopied(double h, double c, double z = 900, double s = 10, double a = double.NaN, Landform lf = Landform.MidSlope, double cliff = 0) =>
        Infer.InferCell(z, s, a, (int)lf, cliff, h, c, FuelParams.ResolveFuelParams());

    static FuelType Bare(double z = 900, double s = 10, double a = double.NaN, Landform lf = Landform.MidSlope) =>
        Canopied(double.NaN, double.NaN, z, s, a, lf);

    /// <summary>
    /// What:  cliffs and very steep rock.
    /// Why:   rock does not burn.
    /// ELI18: Very steep places have no fuel.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void InferCell_CliffOrVerySteep_IsNonFuel()
    {
        // Arrange
        const double h = 20, c = 0.8;

        // Act
        FuelType[] types = [Canopied(h, c, cliff: 0.5), Canopied(h, c, s: 55), Bare(s: 60), Canopied(h, c, cliff: 0.49, s: 54)];

        // Assert
        CollectionAssert.AreEqual(new[] { FuelType.NonFuel, FuelType.NonFuel, FuelType.NonFuel, FuelType.DryForestShrubby }, types);
    }

    /// <summary>
    /// What:  the classes by canopy height and cover.
    /// Why:   the canopy model is the best guide where no map exists.
    /// ELI18: The height of the trees tells which plants grow there.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow(1.0, 0.05, 900.0, 4, double.NaN, FuelType.Grassland)]
    [DataRow(4.0, 0.1, 900.0, 4, double.NaN, FuelType.GrassyWoodland)]
    [DataRow(2.0, 0.5, 900.0, 4, double.NaN, FuelType.Heath)]
    [DataRow(2.0, 0.5, 1600.0, 4, double.NaN, FuelType.AlpineHeathGrass)]
    [DataRow(10.0, 0.3, 900.0, 4, double.NaN, FuelType.GrassyWoodland)]
    [DataRow(10.0, 0.3, 1600.0, 4, double.NaN, FuelType.SnowGumWoodland)]
    [DataRow(18.0, 0.7, 1600.0, 4, double.NaN, FuelType.SnowGumWoodland)]
    [DataRow(18.0, 0.7, 900.0, 4, double.NaN, FuelType.DryForestShrubby)]
    [DataRow(18.0, 0.7, 900.0, 6, 180.0, FuelType.WetForest)]
    [DataRow(18.0, 0.7, 900.0, 5, 100.0, FuelType.WetForest)]
    [DataRow(12.0, 0.7, 900.0, 6, 180.0, FuelType.DryForestShrubby)]
    [DataRow(18.0, 0.7, 900.0, 6, 0.0, FuelType.DryForestShrubby)]
    [DataRow(18.0, 0.7, 900.0, 6, double.NaN, FuelType.DryForestShrubby)]
    [DataRow(18.0, 0.7, 900.0, 1, 180.0, FuelType.DryForestShrubby)]
    public void InferCell_Canopy_ChoosesByHeightAndCover(double h, double c, double z, int landform, double aspect, FuelType expected)
    {
        // Arrange
        var lf = (Landform)landform;

        // Act
        FuelType type = Canopied(h, c, z: z, lf: lf, a: aspect);

        // Assert
        Assert.AreEqual(expected, type);
    }

    /// <summary>
    /// What:  the classes from the terrain only.
    /// Why:   a site may have no canopy model.
    /// ELI18: Without tree data, the height and shape of the land decide.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow(1900.0, 10.0, double.NaN, Landform.MidSlope, FuelType.AlpineHeathGrass)]
    [DataRow(1600.0, 10.0, double.NaN, Landform.MidSlope, FuelType.SnowGumWoodland)]
    [DataRow(900.0, 20.0, 200.0, Landform.Gully, FuelType.WetForest)]
    [DataRow(900.0, 5.0, 200.0, Landform.ValleyFloor, FuelType.WetForest)]
    [DataRow(900.0, 35.0, 200.0, Landform.Gully, FuelType.DryForestShrubby)]
    [DataRow(900.0, 10.0, 200.0, Landform.LowerSlope, FuelType.DryForestShrubby)]
    [DataRow(900.0, 10.0, double.NaN, Landform.MidSlope, FuelType.DryForestShrubby)]
    public void InferCell_NoCanopy_ChoosesByTerrain(double z, double slope, double aspect, Landform landform, FuelType expected)
    {
        // Arrange
        var at = (z, slope, aspect, landform);

        // Act
        FuelType type = Bare(at.z, at.slope, at.aspect, at.landform);

        // Assert
        Assert.AreEqual(expected, type);
    }

    /// <summary>
    /// What:  the test of a south-facing aspect.
    /// Why:   wet forest needs it.
    /// ELI18: South-facing means between east and west through south.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow(91.0, true)]
    [DataRow(269.0, true)]
    [DataRow(90.0, false)]
    [DataRow(300.0, false)]
    [DataRow(double.NaN, false)]
    public void SouthernAspect_Azimuth_IsTrueSouthOfEastWest(double azimuth, bool expected)
    {
        // Arrange
        double a = azimuth;

        // Act
        bool south = Infer.SouthernAspect(a);

        // Assert
        Assert.AreEqual(expected, south);
    }

    /// <summary>
    /// What:  inference over a whole grid with a canopy validity mask and a cell mask.
    /// Why:   only unmapped cells must be guessed.
    /// ELI18: The guess is made only where it is asked, with tree data where it is good.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void InferFuelTypes_Masks_LimitTheCanopyAndTheCells()
    {
        // Arrange
        GridSpec g = Grid.MakeGridSpec(Synthetic.Origin, 300, 30);
        var t = Analysis.BuildTerrain(g, Synthetic.Plane(g, 0, 0, 800), "flat");
        int n = g.Nx * g.Ny;
        float[] height = new float[n], cover = new float[n];
        var valid = new byte[n];
        var mask = new byte[n];
        Array.Fill(height, 1f);
        Array.Fill(cover, 0.05f);
        Array.Fill(valid, (byte)1);
        Array.Fill(mask, (byte)1);
        valid[5] = 0;
        mask[7] = 0;

        // Act
        byte[] types = Infer.InferFuelTypes(t, new CanopyInput { Height = height, Cover = cover, Valid = valid }, mask);
        byte[] noCanopy = Infer.InferFuelTypes(t, null);

        // Assert
        Assert.AreEqual((int)FuelType.Grassland, types[0]);
        Assert.AreEqual((int)FuelType.DryForestShrubby, types[5]);
        Assert.AreEqual((int)FuelType.NonFuel, types[7]);
        Assert.AreEqual((int)FuelType.DryForestShrubby, noCanopy[0]);
    }
}
