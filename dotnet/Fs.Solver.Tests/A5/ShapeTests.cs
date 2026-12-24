// The vectors of src/fire/models/shape.test.ts for length-to-breadth, the ellipse and the intensity gating.
using Fs.Solver.Core;
using Fs.Solver.Fire.Models;

namespace Fs.Solver.Tests.A5;

using Kernel = Fs.Solver.Fire.Models.Kernel;

[TestClass]
public sealed class ShapeTests
{
    /// <summary>What:  forest length-to-breadth ratio at spec winds.
    /// Why:   the ratio sets how long and thin the burnt area is.
    /// ELI18: More wind gives a longer fire shape.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    [DataRow(2d, "1")]
    [DataRow(3d, "1.027")]
    [DataRow(4d, "1.091")]
    [DataRow(5d, "1.195")]
    [DataRow(10d, "1.539")]
    [DataRow(20d, "2.550")]
    [DataRow(25d, "3.272")]
    [DataRow(30d, "3.843")]
    [DataRow(40d, "4.986")]
    [DataRow(60d, "7.272")]
    public void LbForest_SpecWinds_SpecRatio(double u, string printed)
    {
        // Arrange

        // Act
        double lb = Shape.LbForest(u);

        // Assert
        Vector.Check(lb, printed);
    }

    /// <summary>What:  grass length-to-breadth ratio at spec winds.
    /// Why:   a grass fire shape is narrower than a forest fire shape.
    /// ELI18: In grass, the fire shape is longer.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    [DataRow(1.9, "1")]
    [DataRow(3d, "1.277")]
    [DataRow(4d, "1.729")]
    [DataRow(5d, "2.321")]
    [DataRow(10d, "3.202")]
    [DataRow(20d, "4.416")]
    [DataRow(30d, "5.331")]
    public void LbGrass_SpecWinds_SpecRatio(double u, string printed)
    {
        // Arrange

        // Act
        double lb = Shape.LbGrass(u);

        // Assert
        Vector.Check(lb, printed);
    }

    /// <summary>What:  the ellipse speed at five angles for a ratio of 2.
    /// Why:   the flanks and the back of every fire use this function.
    /// ELI18: The fire is fast at the front and slow at the back.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    [DataRow(0d, "1.0")]
    [DataRow(45d, "0.7518")]
    [DataRow(90d, "0.2679")]
    [DataRow(135d, "0.0955")]
    [DataRow(180d, "0.0718")]
    public void EllipseSupport_RatioTwo_SpecSpeed(double psi, string printed)
    {
        // Arrange

        // Act
        double s = Shape.EllipseSupport(2, psi);

        // Assert
        Vector.Check(s, printed);
    }

    static IntensityOut Run(CellFuelParams p, double ros, double fa)
    {
        IntensityOut o = Kernel.CreateIntensityOut();
        Kernel.IntensityKernel(p, ros, fa, o);
        return o;
    }

    /// <summary>A dry forest cell with the loads of the spec examples.</summary>
    static CellFuelParams DryForest(double s, double ns, double el, double hEl) => new()
    {
        Type = FuelType.DryForestShrubby, FuelClass = 4, Family = FuelFamily.Vesta2, MoistureFamily = MoistureFamily.Forest, SurfaceLoad = s,
        NearSurfaceLoad = ns, ElevatedLoad = el, BarkLoad = 2.67, CanopyLoad = 3.5, FhsS = 3.4, FhsNs = 2.9, FhsEl = 3.3, BarkHazard = 3, HNs = 0.2,
        HEl = hEl, HO = 20, HOEff = 20, Cover = 0.6, Lai = 1.5, Wrf = 3.5, GrassState = GrassState.Natural, GrassWaf = 1, Curing = 100,
        UnderWoodland = false, WetSubmodel = false, Spotting = true, BarkClass = BarkClass.Stringy, TauF = 45, Receptivity = 1, CRef = 0.6,
        FaBlendW = 0, MoistureOffset = 0, Flags = 0, TimeSinceFire = double.NaN,
    };

    /// <summary>What:  flame height, fuel load and intensity of a forest cell at four spec points.
    /// Why:   the flame height decides which layers burn, so the intensity jumps if the gate is wrong.
    /// ELI18: Big flames reach more fuel. This test checks the sum of the fuel.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    [DataRow(14.5, 1.9, 4.9, 2.0, 2114d, 0.95, "18.83", "17.62", "19248")]
    [DataRow(9.94, 1.9, 4.9, 2.0, 415d, 0.72, "5.80", "12.05", "2584")]
    [DataRow(14.5, 1.9, 4.9, 2.0, 4000d, 1d, "29.86", "18.55", "38337")]
    [DataRow(5d, 1d, 1d, 1d, 100d, 0.5, "1.09", "3.5", "181")]
    public void IntensityKernel_ForestCell_SpecFlameLoadAndIntensity(double s, double ns, double el, double hEl, double ros, double fa, string fh, string w, string intensity)
    {
        // Arrange
        CellFuelParams p = DryForest(s, ns, el, hEl);

        // Act
        IntensityOut o = Run(p, ros, fa);

        // Assert
        Vector.Check(o.FlameHeight, fh);
        Vector.Check(o.W, w);
        Vector.Check(o.Intensity, intensity, 1);
    }

    /// <summary>What:  the grass load is held between 1 and 6 t/ha and does not use the availability; heath uses all layers.
    /// Why:   a grass or heath intensity would be wrong by the availability or by a missing layer.
    /// ELI18: Grass and heath count their fuel in a different way.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void IntensityKernel_GrassAndHeath_LoadRulesOfTheFamily()
    {
        // Arrange
        CellFuelParams grass = DryForest(4, 4, 0, 0);
        grass.Family = FuelFamily.Grass;
        CellFuelParams thin = DryForest(0.2, 0.3, 0, 0);
        thin.Family = FuelFamily.Grass;
        CellFuelParams heath = DryForest(8, 6, 6, 1.3);
        heath.Family = FuelFamily.Heath;

        // Act
        IntensityOut a = Run(grass, 8205, 0.1);
        IntensityOut b = Run(thin, 1000, 1);
        IntensityOut c = Run(heath, 3860.6, 0.2);

        // Assert
        Assert.AreEqual(6, a.W);
        Vector.Check(a.FlameHeight, "3.39");
        Assert.AreEqual(1, b.W);
        Assert.AreEqual(20, c.W);
        Vector.Check(c.Intensity, "39892", 1);
        Vector.Check(c.FlameHeight, "12.99");
    }

    /// <summary>What:  the two length-to-breadth forms never fall and never jump as the wind rises; each family uses its form.
    /// Why:   the fire shape would jump between two wind values.
    /// ELI18: A little more wind changes the shape a little.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void LengthToBreadth_WindSweep_ContinuousAndByFamily()
    {
        // Arrange
        var bad = new List<string>();

        // Act
        foreach (Func<double, double> f in new Func<double, double>[] { Shape.LbForest, Shape.LbGrass })
        {
            double previous = f(0);
            for (double u = 0.01; u <= 80; u += 0.01)
            {
                double v = f(u);
                // The published forest form steps from 3.280 to 3.272 at 25 km/h.
                if (v < previous - 0.009 || v - previous >= 0.01) bad.Add($"{f.Method.Name} {u}");
                previous = v;
            }
        }

        // Assert
        Assert.IsEmpty(bad);
        Assert.AreEqual(Shape.LbGrass(10), Shape.LengthToBreadth(FuelFamily.Heath, 10));
        Assert.AreEqual(Shape.LbForest(10), Shape.LengthToBreadth(FuelFamily.Pine, 10));
        Assert.AreEqual(1, Shape.LengthToBreadth(FuelFamily.None, 10));
    }

    /// <summary>What:  the ellipse gives the head, flank and back values, and a circle for a ratio of 1.
    /// Why:   the flank or back speed would be wrong for every fire.
    /// ELI18: The formula gives the front, the side and the back.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void EllipseCoefficients_SeveralRatios_HeadFlankBack()
    {
        // Arrange
        double[] ratios = [1, 1.3, 2.5, 5, 8];

        // Act
        EllipseCoeffs long3 = Shape.EllipseCoefficients(3.843, Shape.CreateEllipseCoeffs());
        EllipseCoeffs three = Shape.EllipseCoefficients(3, Shape.CreateEllipseCoeffs());

        // Assert
        Vector.Check(long3.H, "0.1324");
        Vector.Check(long3.Cb, "0.0175");
        Vector.Check(three.H, "0.1716");
        Vector.Check(three.Cb, "0.0294");
        foreach (double lb in ratios)
        {
            EllipseCoeffs e = Shape.EllipseCoefficients(lb, Shape.CreateEllipseCoeffs());
            Assert.AreEqual(1, Shape.EllipseSupportCos(e, 1), 1e-12);
            Assert.AreEqual(e.H, Shape.EllipseSupportCos(e, 0), 1e-12);
            Assert.AreEqual(e.Cb, Shape.EllipseSupportCos(e, -1), 1e-12);
        }
        for (int a = 0; a <= 180; a += 15) Assert.AreEqual(1, Shape.EllipseSupport(1, a), 1e-12);
    }
}
