// src/embers/physics.test.ts: the closed-form vectors of the ember physics, with their expected values.
using Fs.Solver.Core;
using Fs.Solver.Embers;
using Fs.Solver.Fuel.Moisture;
using static Fs.Solver.Tests.Embers.EmberTestKit;

namespace Fs.Solver.Tests.Embers;

[TestClass]
public sealed class PhysicsTests
{
    /// <summary>
    /// What:  terminal velocity of thin plates and cylinders.
    /// Why:   a wrong drag formula moves every landing distance without any error.
    /// ELI18: The test drops three pieces of bark. Each must fall at its known speed.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow(false, 300.0, 0.002, 2.99)]
    [DataRow(false, 300.0, 0.004, 4.22)]
    [DataRow(true, 400.0, 0.005, 4.83)]
    public void TerminalVelocity_KnownPieces_MatchesTheTable(bool cylinder, double density, double size, double expected)
    {
        // Arrange
        double air = Physics.RhoRef;

        // Act
        double v = cylinder ? EmberPhysics.TerminalVelocityCylinder(density, size, air) : EmberPhysics.TerminalVelocityPlate(density, size, air);

        // Assert
        Close(expected, v, 2);
    }

    /// <summary>
    /// What:  Albini burnout time and fall height of a 5 m/s brand, and the constant of the law.
    /// Why:   twigs would burn too long or too short.
    /// ELI18: A small branch burns for a time that depends on its fall speed. The test checks that time and the height it falls.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void AlbiniLaws_FiveMetresPerSecond_GiveTheDocumentedTimeAndHeight()
    {
        // Arrange
        const double v = 5;

        // Act
        double time = EmberPhysics.AlbiniBurnoutTime(v);
        double height = EmberPhysics.AlbiniFallHeight(v);

        // Assert
        Close(121.7, time, 1);
        Close(304, height, 0);
        Close((v * time) / 2, height, 6);
        Close(24.34, EmberParams.Default.AlbiniK, 2);
    }

    /// <summary>
    /// What:  the fall height of a brand that burns all the way down, as a share of v_t0 times tau_b.
    /// Why:   the release height that burns out exactly at landing sets the longest spot distance.
    /// ELI18: A burning ember falls more slowly when it gets small. The test checks how far it falls before it is gone.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow(0.25, 0.3, 0.8005, 4)]
    [DataRow(1.0, 0.0, 0.5, 12)]
    [DataRow(1.0, 0.3, 0.545, 3)]
    public void BurnoutFallCoefficient_ClassShapes_MatchTheVectors(double n, double floor, double expected, int digits)
    {
        // Arrange
        double shape = n;

        // Act
        double k = EmberPhysics.BurnoutFallCoefficient(shape, floor);

        // Assert
        Close(expected, k, digits);
    }

    /// <summary>
    /// What:  the closed-form fall integral against a fine quadrature.
    /// Why:   an error in the closed form changes where every brand lands.
    /// ELI18: The test adds the fall in many very small steps and compares the sum with the formula.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow(0.25, 0.3)]
    [DataRow(0.5, 0.3)]
    [DataRow(1.0, 0.0)]
    [DataRow(1.0, 0.3)]
    public void FallIntegral_WholeLife_EqualsTheQuadrature(double n, double floor)
    {
        // Arrange
        const double tau = 250;
        const int steps = 200000;
        double sum = 0;
        for (int q = 0; q < steps; q++)
        {
            double a = ((q + 0.5) / steps) * tau;
            sum += Math.Max(floor, Math.Pow(1 - a / tau, n)) * (tau / steps);
        }

        // Act
        double integral = EmberPhysics.FallIntegral(tau, n, floor, 0, tau);

        // Assert
        Below(1e-5, Math.Abs(integral - sum) / Math.Abs(sum));
    }

    /// <summary>
    /// What:  the fall integral over three intervals that reach past burnout.
    /// Why:   the transport adds the fall of many sub-steps.
    /// ELI18: The fall in three parts must be the same as the fall in one part.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow(0.25, 0.3)]
    [DataRow(0.5, 0.3)]
    [DataRow(1.0, 0.0)]
    [DataRow(1.0, 0.3)]
    public void FallIntegral_SplitIntervals_AddUp(double n, double floor)
    {
        // Arrange
        const double tau = 250;

        // Act
        double parts = EmberPhysics.FallIntegral(tau, n, floor, 0, 100) + EmberPhysics.FallIntegral(tau, n, floor, 100, 249)
            + EmberPhysics.FallIntegral(tau, n, floor, 249, 300);

        // Assert
        Close(EmberPhysics.FallIntegral(tau, n, floor, 0, tau), parts, 9);
    }

    /// <summary>
    /// What:  fallTime as the inverse of fallIntegral, and the infinite result beyond the burnout capacity.
    /// Why:   brands that leave the domain use it to know where they would have landed.
    /// ELI18: The test asks how long a fall takes. Then it checks that the fall in that time has the correct length.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow(0.25, 0.3)]
    [DataRow(0.5, 0.3)]
    [DataRow(1.0, 0.0)]
    [DataRow(0.5, 0.0)]
    public void FallTime_HeightWithinCapacity_InvertsTheIntegral(double n, double floor)
    {
        // Arrange
        const double tau = 300;
        foreach (double a0 in new double[] { 0, 50, 280 })
        {
            double capacity = EmberPhysics.FallIntegral(tau, n, floor, a0, tau);
            foreach (double f in new[] { 0.1, 0.5, 0.9, 0.999 })
            {
                // Act
                double t = EmberPhysics.FallTime(tau, n, floor, a0, f * capacity);

                // Assert
                Assert.IsTrue(t >= 0 && a0 + t <= tau + 1e-9, $"time {t} from age {a0}");
                Close(f * capacity, EmberPhysics.FallIntegral(tau, n, floor, a0, a0 + t), 6);
            }
            Assert.AreEqual(double.PositiveInfinity, EmberPhysics.FallTime(tau, n, floor, a0, 1.001 * capacity + 1e-6));
        }
    }

    /// <summary>
    /// What:  fallTime for no height and for a brand that is already burnt out.
    /// Why:   these two ends would otherwise give NaN.
    /// ELI18: No fall takes no time. A burnt ember cannot fall more.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow(0.0, 0.0, 0.0)]
    [DataRow(100.0, 1.0, double.PositiveInfinity)]
    public void FallTime_Ends_AreZeroOrInfinite(double age, double height, double expected)
    {
        // Arrange
        const double tau = 100;

        // Act
        double t = EmberPhysics.FallTime(tau, 0.5, 0.3, age, height);

        // Assert
        Assert.AreEqual(expected, t);
    }

    /// <summary>
    /// What:  buoyancy flux of a line fire for three intensities.
    /// Why:   it sets the updraft that lofts the embers.
    /// ELI18: A stronger fire pushes the air up harder. The test checks the numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow(1000.0, 29.3, 1)]
    [DataRow(10000.0, 293.0, 0)]
    public void LineBuoyancyFlux_Intensity_MatchesTheTable(double intensity, double expected, int digits)
    {
        // Arrange
        const double air = 1.1;

        // Act
        double flux = EmberPhysics.LineBuoyancyFlux(intensity, air, 303, 1);

        // Assert
        Close(expected, flux, digits);
    }

    /// <summary>
    /// What:  cube root of the flux of a 20 MW/m fire, and no flux without fire.
    /// Why:   the plume speed uses the cube root.
    /// ELI18: The test checks the updraft scale of a very large fire and of no fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void LineBuoyancyFlux_ExtremeAndZeroIntensity_GivesTheScaleAndZero()
    {
        // Arrange
        const double air = 1.1;

        // Act
        double scale = Math.Cbrt(EmberPhysics.LineBuoyancyFlux(20000, air, 303, 1));
        double none = EmberPhysics.LineBuoyancyFlux(0, air, 303);

        // Assert
        Close(8.4, scale, 1);
        Assert.AreEqual(0, none);
    }

    /// <summary>
    /// What:  Byram convective number for two fires.
    /// Why:   the provenance of a spot fire shows it to the user.
    /// ELI18: This number says if the fire or the wind is stronger. The test checks two cases.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    [DataRow(10000.0, 5.0, 4.7)]
    [DataRow(1000.0, 3.0, 2.2)]
    public void ConvectiveNumber_LineFire_MatchesTheTable(double intensity, double wind, double expected)
    {
        // Arrange
        double flux = EmberPhysics.LineBuoyancyFlux(intensity, 1.1, 303, 1);

        // Act
        double nc = EmberPhysics.ConvectiveNumber(flux, wind, 0);

        // Assert
        Close(expected, nc, 1);
    }

    /// <summary>
    /// What:  the Briggs plume rise vectors.
    /// Why:   the plume top is the height the fast tier lofts embers to.
    /// ELI18: The test checks how high the smoke of a very large fire rises in wind.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void BriggsPlumeRise_GigawattFire_MatchesTheVectors()
    {
        // Arrange
        const double wind = 5;

        // Act
        var b = EmberPhysics.BriggsPlumeRise(1e9, wind, 0.01);
        double larger = EmberPhysics.BriggsPlumeRise(1e10, wind, 0.01).Rise;

        // Assert
        Close(8837, b.Flux, -1);
        Close(677, b.Windy, 0);
        Close(1533, b.Calm, -1);
        Close(677, b.Rise, 0);
        Close(1459, larger, 0);
    }

    /// <summary>
    /// What:  plume top of a 1 km line fire of 10 MW/m, with and without the radiation loss.
    /// Why:   a plume far too high or low moves all the spot distances.
    /// ELI18: A fire line of one kilometre makes a smoke column near 1.2 km high.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void BriggsPlumeRise_KilometreLineFire_IsNearTwelveHundredMetres()
    {
        // Arrange
        double heat = EmberParams.Default.Transport.Chi * 1e7 * 1000;

        // Act
        var b = EmberPhysics.BriggsPlumeRise(heat, 10, 0.01, 1.1, 303);
        var whole = EmberPhysics.BriggsPlumeRise(1e10, 10, 0.01, 1.1, 303);

        // Assert
        Between(1200 * 0.7, 1200 * 1.3, b.Rise);
        Close(9.3e4, whole.Flux, -3);
        Close(1175, whole.Rise, -1);
    }

    /// <summary>
    /// What:  Schroeder ignition probability against the BehavePlus vectors.
    /// Why:   it decides how many landings start a fire.
    /// ELI18: Dry fuel lights more easily than wet fuel. The test checks the chance for many moisture values.
    /// </summary>
    [TestMethod]
    [TestCategory("Ignition")]
    [DataRow(30.0, 3.0, 0.811)]
    [DataRow(30.0, 5.0, 0.61)]
    [DataRow(30.0, 6.0, 0.529)]
    [DataRow(30.0, 7.0, 0.458)]
    [DataRow(30.0, 10.0, 0.293)]
    [DataRow(30.0, 12.0, 0.214)]
    [DataRow(30.0, 15.0, 0.129)]
    [DataRow(30.0, 20.0, 0.049)]
    [DataRow(30.0, 25.0, 0.014)]
    [DataRow(20.0, 5.0, 0.571)]
    [DataRow(20.0, 10.0, 0.267)]
    public void IgnitionProbability_FuelTemperatureAndMoisture_MatchesTheVectors(double temperature, double moisture, double expected)
    {
        // Arrange
        double m = moisture;

        // Act
        double p = FuelPhysics.IgnitionProbability(temperature, m);

        // Assert
        Close(expected, p, 3);
    }

    /// <summary>
    /// What:  the probability falls and stays positive as the moisture rises.
    /// Why:   a rise with moisture would make rain start fires.
    /// ELI18: More water in the fuel never gives a higher chance of fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Ignition")]
    public void IgnitionProbability_RisingMoisture_NeverRises()
    {
        // Arrange
        double previous = 1;

        // Act
        for (double m = 0; m <= 40; m += 0.5)
        {
            double p = FuelPhysics.IgnitionProbability(35, m);

            // Assert
            Assert.IsTrue(p <= previous + 1e-12 && p >= 0, $"{p} at moisture {m}");
            previous = p;
        }
        Above(5, FuelPhysics.IgnitionProbability(30, 6) / FuelPhysics.IgnitionProbability(30, 18));
    }

    /// <summary>
    /// What:  the reference emission per metre of front and per second.
    /// Why:   it calibrates the number of embers of the whole model.
    /// ELI18: A reference fire throws 324 embers for each kilometre in each hour.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void EmissionPerUnitLength_ReferenceFire_Gives324BrandsPerKilometreAndHour()
    {
        // Arrange
        const double intensity = 10000;

        // Act
        double q = EmberPhysics.EmissionPerUnitLength(intensity, 3, 20);

        // Assert
        Close(9e-5, q, 10);
        Close(324, q * 1000 * 3600, 6);
    }

    /// <summary>
    /// What:  bark hazard triples the emission; the intensity and flame height gates.
    /// Why:   a lost gate makes a weak fire or a grass fire throw embers.
    /// ELI18: More loose bark gives more embers. A small fire gives none.
    /// </summary>
    [TestMethod]
    [TestCategory("Embers")]
    public void EmissionPerUnitLength_BarkAndOnsetGates_ScaleAsSpecified()
    {
        // Arrange
        double reference = EmberPhysics.EmissionPerUnitLength(10000, 3, 20);

        // Act
        double ratio = reference / EmberPhysics.EmissionPerUnitLength(10000, 2, 20);
        double[] ramp = [EmberPhysics.OnsetRamp(500), EmberPhysics.OnsetRamp(1250), EmberPhysics.OnsetRamp(2000)];
        double[] bark = [EmberPhysics.BarkEngagement(1), EmberPhysics.BarkEngagement(4.5), EmberPhysics.BarkEngagement(12)];

        // Assert
        Close(3, ratio, 12);
        Close(0, ramp[0], 12);
        Close(0.5, ramp[1], 12);
        Close(1, ramp[2], 12);
        Close(0, bark[0], 12);
        Close(0.5, bark[1], 12);
        Close(1, bark[2], 12);
        Assert.AreEqual(0, EmberPhysics.EmissionPerUnitLength(400, 4, 20));
    }
}
