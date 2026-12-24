// src/fuel/catalogue.test.ts carried over.
using System.Text.RegularExpressions;
using Fs.Solver.Core;
using Fs.Solver.Fuel;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Check;

[TestClass]
public sealed class CatalogueTests
{
    const int TypeCount = 13;
    static FuelTypeInfo Type(FuelType t) => Catalogue.FuelTypes[(int)t];
    static ResolvedFuelClass Class(int id) => Catalogue.ResolveClass(id);

    /// <summary>
    /// What:  one well-formed row for each fuel type.
    /// Why:   a negative load or a bad colour breaks the fire or the legend.
    /// ELI18: Every fuel kind has sensible numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void FuelTypes_EveryType_HasAWellFormedRow()
    {
        for (int t = 0; t < TypeCount; t++)
        {
            // Arrange
            FuelTypeInfo r = Catalogue.FuelTypes[t];

            // Act
            LayerParams[] layers = [r.Surface, r.NearSurface, r.Elevated, r.Bark, r.Canopy];

            // Assert
            Assert.AreEqual(t, (int)r.Id);
            foreach (LayerParams layer in layers) Assert.IsTrue(layer.Load >= 0 && layer.K >= 0, $"type {t}");
            foreach (double v in new[] { r.FhsMax.Surface, r.FhsMax.NearSurface, r.FhsMax.Elevated }) Assert.IsTrue(v >= 0 && v <= 4, $"type {t}");
            Assert.IsTrue(Regex.IsMatch(r.Colour, "^#[0-9a-f]{6}$"), r.Colour);
            Assert.IsTrue(double.IsFinite(r.Wrf) && r.Wrf > 0, $"type {t}");
            Assert.IsTrue(r.Receptivity >= 0 && r.Receptivity <= 1, $"type {t}");
        }
    }

    /// <summary>
    /// What:  the key rows of the fuel table.
    /// Why:   these numbers come from the specification.
    /// ELI18: The main fuels have the published values.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void FuelTypes_KeyRows_MatchTheTable()
    {
        // Arrange
        FuelTypeInfo d = Type(FuelType.DryForestShrubby), w = Type(FuelType.WetForest), h = Type(FuelType.Heath), g = Type(FuelType.Grassland);

        // Act
        double[] loads = [d.Surface.Load, d.Surface.K, d.NearSurface.Load, d.Elevated.Load, d.Bark.Load, d.Canopy.Load];

        // Assert
        CollectionAssert.AreEqual(new[] { 14.5, 0.17, 1.9, 4.9, 2.67, 3.5 }, loads);
        CollectionAssert.AreEqual(new[] { 3.4, 2.9, 3.3 }, new[] { d.FhsMax.Surface, d.FhsMax.NearSurface, d.FhsMax.Elevated });
        Assert.AreEqual((FuelFamily.Vesta2, MoistureFamily.Forest, 3.5, BarkClass.Stringy), (d.Family, d.MoistureFamily, d.Wrf, d.BarkClass));
        Assert.AreEqual((MoistureFamily.WetForest, true, 4.5, 0.35), (w.MoistureFamily, w.WetSubmodel, w.Wrf, w.Canopy.K));
        Assert.AreEqual(20, h.Surface.Load + h.NearSurface.Load + h.Elevated.Load);
        Assert.AreEqual((1.3, FuelFamily.Heath), (h.ElevatedHeight, h.Family));
        Close(g.Surface.Load + g.NearSurface.Load, 5.1, 9);
        Assert.AreEqual(((double?)1.0, 1.2), (g.GrassWaf, g.Wrf));
        Assert.AreEqual(GrassState.EatenOut, Type(FuelType.Urban).GrassStateDefault);
        Assert.IsTrue(Type(FuelType.Rainforest).TfiAvoid);
        Assert.AreEqual(FuelFamily.None, Type(FuelType.NonFuel).Family);
        Assert.AreEqual(FuelFamily.None, Type(FuelType.Water).Family);
    }

    /// <summary>
    /// What:  the ids of the classes and the 13 generic classes.
    /// Why:   maps store the class id; a moved row changes their fuel.
    /// ELI18: The first 13 classes are the 13 basic fuel kinds.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void FuelClasses_Ids_AreTheirIndexWithGenericClassesFirst()
    {
        // Arrange
        var classes = Catalogue.FuelClasses;

        // Act
        int count = Catalogue.FuelClassCount;

        // Assert
        Assert.AreEqual(49, count);
        for (int i = 0; i < count; i++) Assert.AreEqual(i, classes[i].Id);
        for (int t = 0; t < TypeCount; t++)
        {
            Assert.AreEqual(t, Catalogue.GenericClassOf((FuelType)t));
            Assert.AreEqual((FuelType)t, classes[t].FuelType);
            Assert.IsTrue(typeof(FuelTypeOverrides).GetProperties().All(p => p.GetValue(classes[t].Overrides) == null), $"class {t}");
        }
    }

    /// <summary>
    /// What:  the family of grass classes that sit on another fuel type.
    /// Why:   the fire equations follow the family of the class, not of its type.
    /// ELI18: Some special classes behave like grass.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ResolveClass_GrassClasses_TakeTheirOwnFamily()
    {
        // Arrange
        int[] ids = [35, 39, 48];

        // Act
        ResolvedFuelClass[] classes = [.. ids.Select(Class)];

        // Assert
        foreach (ResolvedFuelClass c in classes) Assert.AreEqual((FuelFamily.Grass, MoistureFamily.Grass), (c.Family, c.MoistureFamily));
        Assert.AreEqual(GrassState.EatenOut, classes[0].GrassStateFixed);
        Assert.AreEqual(GrassState.EatenOut, classes[2].GrassStateFixed);
        Assert.IsNull(classes[1].GrassStateFixed);
        Assert.AreEqual(-15, classes[1].CuringOffset);
        Close(classes[1].TotalFineLoad, 5.8, 2);
        Close(classes[0].TotalFineLoad, 2.6, 2);
        Assert.AreEqual((int)FuelType.AlpineHeathGrass, (int)classes[0].Id);
    }

    /// <summary>
    /// What:  fields that a class changes and fields that it takes from its type.
    /// Why:   a lost field gives a class with zero fuel.
    /// ELI18: A class keeps the values of its kind unless it has its own.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ResolveClass_Overrides_InheritTheOtherFields()
    {
        // Arrange
        LayerParams surface = Type(FuelType.DryForestShrubby).Surface;

        // Act
        ResolvedFuelClass c14 = Class(14), c30 = Class(30), c16 = Class(16);

        // Assert
        Assert.AreEqual(2.62, c14.Bark.Load);
        Assert.AreEqual(25, c14.CanopyHeight);
        Assert.AreEqual((surface.Load, surface.K), (c14.Surface.Load, c14.Surface.K));
        Assert.AreEqual((24.0, 0.2, 0.0, 3.5, BarkClass.Ribbon), (c30.Surface.Load, c30.Surface.K, c30.NearSurface.Load, c30.Wrf, c30.BarkClass));
        Assert.AreEqual((4.0, 3.0, 2.8), (c30.FhsMax.Surface, c30.FhsMax.NearSurface, c30.FhsMax.Elevated));
        Assert.AreEqual((false, BarkClass.Smooth, 0.6), (c16.Spotting, c16.BarkClass, c16.Bark.Load));
        Assert.AreEqual(4.0, Class(22).Wrf);
        Assert.AreEqual(4.0, Class(47).Wrf);
        Assert.AreEqual((int)FuelType.Water, (int)Class(36).Id);
        Assert.AreEqual(FuelFamily.None, Class(36).Family);
    }

    /// <summary>
    /// What:  the heath classes that give a total fuel load.
    /// Why:   the split into layers and the hazard scores are derived from the total.
    /// ELI18: The heath classes have the right total fuel.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ResolveClass_HeathTotals_CarryTheirLoads()
    {
        // Arrange
        int[] heath = [32, 33, 34, 35, 37, 39];

        // Act
        ResolvedFuelClass c32 = Class(32), c33 = Class(33), c34 = Class(34);

        // Assert
        Close(c32.TotalFineLoad, 11.8, 6);
        Assert.AreEqual(0.6, c32.Surface.K);
        Assert.AreEqual(1.5, c32.ElevatedHeight);
        Close(c33.TotalFineLoad, 36.9, 6);
        Assert.AreEqual(4.0, c33.ElevatedHeight);
        foreach (int id in heath)
        {
            FhsMax f = Class(id).FhsMax;
            foreach (double v in new[] { f.Surface, f.NearSurface, f.Elevated }) Assert.IsTrue(v >= 0 && v <= 4, $"class {id}");
        }
        Assert.AreEqual((3.0, 100.0), (c34.MoistureOffsetIfKbdiBelow!.Pp, c34.MoistureOffsetIfKbdiBelow.Kbdi));
    }

    /// <summary>
    /// What:  the minimum safe fire interval of several classes.
    /// Why:   the short-interval count uses it.
    /// ELI18: Each forest needs a number of years between fires.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow(13, false, 7.0)]
    [DataRow(13, true, 10.0)]
    [DataRow(31, false, 50.0)]
    [DataRow(30, false, 10.0)]
    [DataRow(25, false, 25.0)]
    [DataRow((int)FuelType.PinePlantation, false, double.NaN)]
    public void TfiMinYears_Class_FollowsTheTable(int classId, bool lmz, double years)
    {
        // Arrange
        ResolvedFuelClass cls = Class(classId);

        // Act
        double tfi = Catalogue.TfiMinYears(cls, lmz ? TfiThreshold.MinLmz : TfiThreshold.MinSfaz, 50);

        // Assert
        Assert.AreEqual(years, tfi);
    }

    /// <summary>
    /// What:  an unknown class id.
    /// Why:   a map from another source must not crash the run.
    /// ELI18: An unknown class is treated as ground that does not burn.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void ResolveClass_UnknownId_FallsBackToNonFuel()
    {
        // Arrange
        const int unknown = 200;

        // Act
        ResolvedFuelClass c = Class(unknown);

        // Assert
        Assert.AreEqual((int)FuelType.NonFuel, (int)c.Id);
    }
}
