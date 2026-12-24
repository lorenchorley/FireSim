// The vectors of src/fire/models/models.test.ts for the files of lane p3: slope factor, flame height, grass, heath, pine.
using Fs.Solver.Core;
using Fs.Solver.Fire.Models;
using Fs.Solver.Fuel.Moisture;

namespace Fs.Solver.Tests.A5;

[TestClass]
public sealed class ModelTests
{
    /// <summary>What:  the slope factor at 14 directional slopes of spec section 7.3.
    /// Why:   every uphill and downhill spread rate uses this factor.
    /// ELI18: A fire goes faster uphill. This test checks by how much.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    [DataRow(-40d, "0.516")]
    [DataRow(-30d, "0.533")]
    [DataRow(-20d, "0.571")]
    [DataRow(-10d, "0.667")]
    [DataRow(-5d, "0.773")]
    [DataRow(0d, "1")]
    [DataRow(5d, "1.414")]
    [DataRow(10d, "2")]
    [DataRow(15d, "2.828")]
    [DataRow(20d, "4")]
    [DataRow(25d, "5.657")]
    [DataRow(30d, "8")]
    [DataRow(35d, "11.314")]
    [DataRow(40d, "16")]
    public void SlopeFactor_SpecSlopes_SpecValue(double theta, string printed)
    {
        // Arrange

        // Act
        double sf = Common.SlopeFactor(theta);

        // Assert
        Vector.Check(sf, printed);
    }

    /// <summary>What:  the factor stays between 0.5 and the cap 16, never falls when the slope rises, and is 1 for NaN.
    /// Why:   a factor below 0.5 or above 16 gives an impossible fire speed.
    /// ELI18: The slope effect has a floor and a ceiling.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void SlopeFactor_Sweep_MonotoneAndBounded()
    {
        // Arrange
        double previous = 0;
        var bad = new List<double>();

        // Act
        for (double t = -60; t <= 45; t += 0.5)
        {
            double s = Common.SlopeFactor(t);
            if (s < previous || s < 0.5 || s > 16) bad.Add(t);
            previous = s;
        }

        // Assert
        Assert.IsEmpty(bad);
        Assert.AreEqual(16, Common.SlopeFactor(50));
        Assert.AreEqual(1, Common.SlopeFactor(double.NaN));
    }

    /// <summary>What:  Vesta flame height, Byram flame length and the Byram intensity factor at spec values.
    /// Why:   flame height gates the elevated and canopy fuel and drives the display.
    /// ELI18: From a fire speed we get the flame size. This test checks it.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void FlameHelpers_SpecInputs_SpecValues()
    {
        // Arrange
        double[] intensities = [500, 2000, 4000, 10000];
        string[] lengths = ["1.35", "2.56", "3.52", "5.36"];

        // Act
        double flame = Common.FlameHeightVesta(1000, 1.5);
        double[] byram = [.. intensities.Select(Common.ByramFlameLength)];

        // Assert
        Vector.Check(flame, "7.96");
        for (int i = 0; i < 4; i++) Vector.Check(byram[i], lengths[i]);
        Assert.AreEqual(18600, Common.ByramIntensity(10, 3600), 1e-8);
    }

    /// <summary>What:  grass head rate of spread at spec inputs, for the natural and eaten-out states.
    /// Why:   grass fires are the fastest fires of the model.
    /// ELI18: For each grass input we know the speed of the fire. The code must give it.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    [DataRow(10d, 8d, 90d, GrassState.Natural, "1854")]
    [DataRow(30d, 5d, 100d, GrassState.Natural, "8205")]
    [DataRow(4.99, 5d, 100d, GrassState.EatenOut, "320")]
    [DataRow(5d, 5d, 100d, GrassState.EatenOut, "321")]
    [DataRow(4.99, 8d, 90d, GrassState.EatenOut, "218")]
    [DataRow(5d, 8d, 90d, GrassState.EatenOut, "219")]
    public void GrassRos_SpecInputs_SpecRate(double u10, double m, double curing, GrassState state, string printed)
    {
        // Arrange

        // Act
        double r = Grass.GrassRos(u10, m, curing, state, 1);

        // Assert
        Vector.Check(r, printed, 1);
    }

    /// <summary>What:  the curing function at spec values and the grass state chosen from the load.
    /// Why:   a wrong state picks the wrong wind curve for a whole paddock.
    /// ELI18: Dry grass burns better. Short grass burns slower.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void GrassCuringAndState_SpecInputs_SpecValues()
    {
        // Arrange
        double[] curing = [20, 50, 70, 80, 90, 100];
        string[] printed = ["0.01", "0.17", "0.60", "0.82", "0.94", "1.00"];

        // Act
        double[] phi = [.. curing.Select(Grass.GrassPhiC)];
        GrassState[] states = [.. new double[] { 7, 6, 5, 3, 2 }.Select(Grass.GrassStateFromLoad)];

        // Assert
        for (int i = 0; i < phi.Length; i++) Vector.Check(phi[i], printed[i]);
        CollectionAssert.AreEqual(new[] { GrassState.Natural, GrassState.Natural, GrassState.Grazed, GrassState.Grazed, GrassState.EatenOut }, states);
    }

    /// <summary>What:  heath rate and spread likelihood of the 2024 refit at spec inputs.
    /// Why:   heath covers the ridges of the scenarios.
    /// ELI18: For heath we know the speed for some winds and moistures.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    [DataRow(30d, 6d, 1.3, "3860.6", "1.00")]
    [DataRow(10d, 10d, 1.3, "694.5", "0.85")]
    [DataRow(5d, 12d, 1.3, "181.5", "0.41")]
    [DataRow(40d, 5d, 2.0, "8079.2", null)]
    public void HeathRefit_SpecInputs_SpecRateAndLikelihood(double u10, double m, double h, string rate, string? likelihood)
    {
        // Arrange
        const double Waf = 0.667;

        // Act
        double r = Heath.HeathRefitRos(u10, m, h, Waf);
        double si = Heath.HeathRefitSI(u10, m, h, Waf);

        // Assert
        Vector.Check(r, rate, 1);
        if (likelihood is not null) Vector.Check(si, likelihood);
    }

    /// <summary>What:  heath v1.0 rate and damping at spec inputs.
    /// Why:   the v1.0 switch would give wrong rates without notice.
    /// ELI18: The old heath formula still works.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void HeathV1_SpecInputs_SpecValues()
    {
        // Arrange

        // Act
        double a = Heath.HeathV1Ros(30, 6, 1.3, 0.667);
        double b = Heath.HeathV1Ros(10, 10, 1.3, 0.667);
        double damping = Heath.HeathV1Damping(10, 10);

        // Assert
        Vector.Check(a, "3495.8", 1);
        Vector.Check(b, "760.6", 1);
        Vector.Check(damping, "0.802");
    }

    /// <summary>What:  the pine surface and crown fire at the spec example (RH 20, T 30, DF 10, U10 30, KBDI 100).
    /// Why:   the crown initiation changes the intensity of a pine fire by a factor of two.
    /// ELI18: A fire in a pine forest can climb into the tree tops. This test checks when.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void PineCore_SpecExample_SpecSurfaceAndCrownValues()
    {
        // Arrange
        double m = Pine.PineLitterMoisture(20, 30);
        double fa = Availability.FuelAvailabilityWet(10, 100, 4);
        PineOut o = Pine.CreatePineOut();

        // Act
        Pine.PineCore(30, m, fa, 10, 2, 2, 10, 1.0, 1.0, 20, 4, 10, false, o);

        // Assert
        Vector.Check(m, "6.09");
        Vector.Check(o.RSurf, "1081", 1);
        Vector.Check(o.FhSurf, "6.11");
        Vector.Check(o.WSurf, "12.97");
        Vector.Check(o.ISurf, "7245", 1);
        Vector.Check(o.ICrit, "3811", 1);
        Vector.Check(o.StandWind, "16.17");
        Vector.Check(o.RActive, "1970", 1);
        Assert.AreEqual(0.451, o.Cfb, 0.001);
        Vector.Check(o.Ros, "1481", 1);
        Vector.Check(o.FlameHeight, "12.37");
        Vector.Check(o.Intensity, "13128", 1);
    }

    /// <summary>What:  the grass rate is continuous at 5 km/h, and the FBI-TG eaten-out form halves at that wind.
    /// Why:   the speed would jump when the wind passes 5 km/h.
    /// ELI18: At 5 km/h the formula changes. The speed must not jump.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void GrassRos_AroundFiveKmh_ContinuousExceptFbitg()
    {
        // Arrange
        GrassState[] states = [GrassState.Natural, GrassState.Grazed];

        // Act
        double[] steps = [.. states.Select(s => Math.Abs(Grass.GrassRos(4.999, 6, 100, s, 1) - Grass.GrassRos(5, 6, 100, s, 1)) / Grass.GrassRos(5, 6, 100, s, 1))];
        double fbitg = Grass.GrassRos(4.99, 5, 100, GrassState.EatenOut, 1, true) / Grass.GrassRos(5, 5, 100, GrassState.EatenOut, 1, true);

        // Assert
        Assert.IsTrue(steps.All(s => s < 0.002));
        Assert.IsGreaterThan(1.9, fbitg);
    }

    /// <summary>What:  the flame height and intensity of a fast grass fire, and the logit of the heath likelihood.
    /// Why:   a grass or heath output would drift from the spec.
    /// ELI18: More numbers that we know in advance.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    public void GrassAndHeath_SpecExamples_FlameIntensityAndLogit()
    {
        // Arrange
        double r = Grass.GrassRos(30, 5, 100, GrassState.Natural, 1);
        double si = Heath.HeathRefitSI(10, 10, 1.3, 0.667);

        // Act
        double flame = Common.FlameHeightGrass(r, true);
        double intensity = Common.ByramIntensity(5, r);

        // Assert
        Vector.Check(flame, "3.39");
        Vector.Check(intensity, "21196", 1);
        Vector.Check(Math.Log(si / (1 - si)), "1.7147");
    }

    /// <summary>What:  the pine model at KBDI 200 and in a cooler, wetter case where the crown does not start.
    /// Why:   the crown fire would start at the wrong dryness.
    /// ELI18: A dry pine forest burns to the tree tops. A wet one does not.</summary>
    [TestMethod]
    [TestCategory("FireBehaviour")]
    [DataRow(20d, 30d, 10d, 30d, 200d, "0.998", "1648", "11905", 1d, "1970")]
    [DataRow(40d, 25d, 8d, 15d, 100d, "0.740", "172", "920", 0d, "172")]
    public void PineCore_OtherSpecCases_SpecValues(double rh, double t, double df, double u10, double kbdi, string fa, string rSurf, string iSurf, double cfb, string ros)
    {
        // Arrange
        double m = Pine.PineLitterMoisture(rh, t);
        double available = Availability.FuelAvailabilityWet(df, kbdi, 4);
        PineOut o = Pine.CreatePineOut();

        // Act
        Pine.PineCore(u10, m, available, 10, 2, 2, 10, 1.0, 1.0, 20, 4, df, false, o);

        // Assert
        Vector.Check(available, fa);
        Vector.Check(o.RSurf, rSurf, 1);
        Vector.Check(o.ISurf, iSurf, 1);
        Assert.AreEqual(cfb, o.Cfb);
        Vector.Check(o.Ros, ros, 1);
    }
}
