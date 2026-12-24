// Point physics of the litter, carried over from src/fuel/moisture/fuelPhysics.test.ts.
using Fs.Solver.Core;
using Fs.Solver.Fuel.Moisture;

namespace Fs.Solver.Tests.Moisture;

[TestClass]
public sealed class FuelPhysicsTests
{
    const double Dni = 900, Dhi = 110, SunElev = 49.9, SunAzimuth = 301.7;

    /// <summary>
    /// What:  the time-lag ratio from the fuel humidity, the wind and the fuel temperature.
    /// Why:   it sets how fast the litter follows the air.
    /// ELI18: Wind and heat make the litter dry faster.
    /// </summary>
    [TestMethod]
    [DataRow(30, 5, 30, 1.0)]
    [DataRow(15, 20, 35, 0.609)]
    [DataRow(20, 10, 30, 0.851)]
    [DataRow(60, 5, 15, 2.274)]
    [DataRow(80, 2, 12, 4.693)]
    [TestCategory("Moisture")]
    public void TimeLagRatio_SpecVectors_MatchToTheThousandth(double h, double w, double t, double expected)
    {
        // Arrange
        // Act
        double got = FuelPhysics.TimeLagRatio(h, w, t);

        // Assert
        Assert.AreEqual(expected, got, 0.0005);
    }

    /// <summary>
    /// What:  the time-lag ratio stays between 0.3 and 5.
    /// Why:   an unbounded ratio would freeze the litter or make it jump.
    /// ELI18: The speed of drying has a minimum and a maximum.
    /// </summary>
    [TestMethod]
    [DataRow(1, 60, 45, 0.3, 5)]
    [DataRow(99, 0, -5, 5, 5)]
    [TestCategory("Moisture")]
    public void TimeLagRatio_ExtremeInputs_IsClamped(double h, double w, double t, double min, double max)
    {
        // Arrange
        // Act
        double got = FuelPhysics.TimeLagRatio(h, w, t);

        // Assert
        Assert.IsGreaterThanOrEqualTo(min, got);
        Assert.IsLessThanOrEqualTo(max, got);
    }

    /// <summary>
    /// What:  the moisture after a step is between the old value and the equilibrium, for steps up to 24 h.
    /// Why:   an overshoot would make the field oscillate with long steps.
    /// ELI18: The litter moisture moves to the new value and does not go past it.
    /// </summary>
    [TestMethod]
    [DataRow(600, 30, 6)]
    [DataRow(600, 4, 20)]
    [DataRow(3 * 3600, 30, 6)]
    [DataRow(3 * 3600, 4, 20)]
    [DataRow(24 * 3600, 30, 6)]
    [DataRow(24 * 3600, 4, 20)]
    [TestCategory("Moisture")]
    public void RelaxMoisture_LongSteps_DoNotOvershoot(double dt, double m0, double eq)
    {
        // Arrange
        // Act
        double got = FuelPhysics.RelaxMoisture(m0, eq, 0.3, dt);

        // Assert
        Assert.IsGreaterThanOrEqualTo(Math.Min(m0, eq) - 1e-9, got);
        Assert.IsLessThanOrEqualTo(Math.Max(m0, eq) + 1e-9, got);
    }

    /// <summary>
    /// What:  the drying time constant of 1.5 h and the wetting time constant of 2 h.
    /// Why:   these two numbers set the delay of the litter behind the air.
    /// ELI18: Litter dries faster than it gets wet.
    /// </summary>
    [TestMethod]
    [DataRow(20, 10, 1.5, 10 + 10 / Math.E)]
    [DataRow(10, 20, 2, 20 - 10 / Math.E)]
    [TestCategory("Moisture")]
    public void RelaxMoisture_OneTimeConstant_LeavesOneOverEOfTheGap(double m0, double eq, double hours, double expected)
    {
        // Arrange
        // Act
        double got = FuelPhysics.RelaxMoisture(m0, eq, 1, hours * 3600);

        // Assert
        Assert.AreEqual(expected, got, 1e-9);
    }

    /// <summary>
    /// What:  the ignition probability of Schroeder at eleven points of fuel temperature and moisture.
    /// Why:   the app shows this probability for embers.
    /// ELI18: Dry and warm fuel starts to burn more easily.
    /// </summary>
    [TestMethod]
    [DataRow(30, 3, 0.811)]
    [DataRow(30, 5, 0.61)]
    [DataRow(30, 6, 0.529)]
    [DataRow(30, 7, 0.458)]
    [DataRow(30, 10, 0.293)]
    [DataRow(30, 12, 0.214)]
    [DataRow(30, 15, 0.129)]
    [DataRow(30, 20, 0.049)]
    [DataRow(30, 25, 0.014)]
    [DataRow(20, 5, 0.571)]
    [DataRow(20, 10, 0.267)]
    [TestCategory("Moisture")]
    public void IgnitionProbability_SpecVectors_MatchWithin0015(double t, double m, double expected)
    {
        // Arrange
        // Act
        double got = FuelPhysics.IgnitionProbability(t, m);

        // Assert
        Assert.AreEqual(expected, got, 0.0015);
    }

    /// <summary>
    /// What:  the ignition probability is zero for wet fuel.
    /// Why:   embers must not start fires in saturated fuel.
    /// ELI18: Very wet fuel does not start to burn.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void IgnitionProbability_SaturatedFuel_IsZero()
    {
        // Arrange
        // Act
        double got = FuelPhysics.IgnitionProbability(20, 60);

        // Assert
        Assert.AreEqual(0, got);
    }

    /// <summary>
    /// What:  the ignition probability does not rise when the moisture rises.
    /// Why:   a rise would tell the trainee that wetter fuel is more dangerous.
    /// ELI18: Wetter fuel never burns more easily.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void IgnitionProbability_RisingMoisture_NeverIncreases()
    {
        // Arrange
        var values = new List<double>();

        // Act
        for (int m = 2; m < 40; m++) values.Add(FuelPhysics.IgnitionProbability(25, m));

        // Assert
        for (int i = 1; i < values.Count; i++) Assert.IsLessThanOrEqualTo(values[i - 1], values[i]);
    }

    /// <summary>
    /// What:  the drying equilibrium is above the wetting equilibrium and rises with the humidity.
    /// Why:   swapped curves would wet the litter when it should dry.
    /// ELI18: Humid air gives wetter litter.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void VanWagnerEquilibria_RisingHumidity_StayOrderedAndRise()
    {
        // Arrange
        double previous = -1;
        var wrong = new List<double>();

        // Act
        for (int h = 5; h <= 95; h += 10)
        {
            double drying = FuelPhysics.VanWagnerEd(h, 20);
            if (!(drying > FuelPhysics.VanWagnerEw(h, 20) && drying > previous)) wrong.Add(h);
            previous = drying;
        }

        // Assert
        Assert.IsEmpty(wrong, string.Join(", ", wrong));
    }

    /// <summary>
    /// What:  dew forms when the fuel is colder than the dew point, up to 0.09 mm per hour, and dries by day.
    /// Why:   dew keeps a fire low in the early morning.
    /// ELI18: A cold fuel collects water at night. The sun removes it.
    /// </summary>
    [TestMethod]
    [DataRow(0, 5, 6, 0, 0.02)]
    [DataRow(0, 0, 10, 0, 0.09)]
    [DataRow(0.2, 20, 10, 300, 0)]
    [TestCategory("Moisture")]
    public void DewStore_OneHour_FollowsTheFuelTemperature(double store, double tf, double td, double sun, double expected)
    {
        // Arrange
        // Act
        double got = FuelPhysics.DewStore(store, tf, td, sun, 1);

        // Assert
        Assert.AreEqual(expected, got, 1e-9);
    }

    /// <summary>
    /// What:  the dew store adds moisture points, up to 40.
    /// Why:   without the cap a long calm night would give impossible moisture.
    /// ELI18: Dew makes the fuel wetter, but only to a limit.
    /// </summary>
    [TestMethod]
    [DataRow(0.15, 40)]
    [DataRow(0.03, 10)]
    [TestCategory("Moisture")]
    public void DewTerm_Store_GivesPointsUpToTheCap(double store, double expected)
    {
        // Arrange
        // Act
        double got = FuelPhysics.DewTerm(store);

        // Assert
        Assert.AreEqual(expected, got, 1e-9);
    }

    /// <summary>
    /// What:  a long drought halves the differences between slopes.
    /// Why:   in a severe drought every aspect is dry.
    /// ELI18: In a very dry time, the shady side is almost as dry as the sunny side.
    /// </summary>
    [TestMethod]
    [DataRow(7, 1)]
    [DataRow(10, 0.5)]
    [TestCategory("Moisture")]
    public void DroughtDamping_DroughtFactor_HalvesAtTen(double df, double expected)
    {
        // Arrange
        // Act
        double got = FuelPhysics.DroughtDamping(df);

        // Assert
        Assert.AreEqual(expected, got, 1e-9);
    }

    /// <summary>
    /// What:  the table lookups of the vapour pressure, the equilibrium and the rate against the exact functions.
    /// Why:   the kernel reads the tables; a wrong table would give plausible but wrong moisture.
    /// ELI18: The fast method gives almost the same number as the slow method.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void FastTables_AcrossTheRange_MatchTheExactFunctions()
    {
        // Arrange
        double esat = 0, emc = 0, rate = 0;

        // Act
        for (double t = -20; t <= 55; t += 0.37) esat = Math.Max(esat, Math.Abs(FastMath.EsatFast(t) / Physics.Esat(t) - 1));
        for (double h = 1; h <= 100; h += 0.73)
        {
            foreach (double t in new[] { 0, 15, 32.3, 45 })
            {
                emc = Math.Max(emc, Math.Abs(FastMath.VanWagnerEdFast(h, t) - FuelPhysics.VanWagnerEd(h, t)));
                rate = Math.Max(rate, Math.Abs(FastMath.VanWagnerRateFast(h, Math.Sqrt(12), t) / FuelPhysics.VanWagnerRate(h, 12, t) - 1));
            }
        }

        // Assert
        Assert.IsLessThan(1e-5, esat);
        Assert.IsLessThan(1e-4, emc);
        Assert.IsLessThan(1e-4, rate);
    }

    static double Equilibrium(double direct, double diffuse) =>
        FuelPhysics.ColumnEmc(new ColumnInput { TC = 25, Rh = 30, Direct = direct, Diffuse = diffuse, Cover = 0.6, Lai = 1.5, SunElevDeg = SunElev, UF = 15 / 3.6 / (2 * 3.5), CloudFrac = 0 }).E;

    static double Reference => Equilibrium(Dni * Math.Sin(SunElev * Math.PI / 180), Dhi);

    static double Anomaly(double aspect)
    {
        double h = SunElev * Math.PI / 180, az = SunAzimuth * Math.PI / 180, a = aspect * Math.PI / 180, beta = 30 * Math.PI / 180;
        double sx = Math.Sin(az) * Math.Cos(h), sy = Math.Cos(az) * Math.Cos(h), sz = Math.Sin(h);
        double cosi = Math.Max(0, sx * Math.Sin(beta) * Math.Sin(a) + sy * Math.Sin(beta) * Math.Cos(a) + sz * Math.Cos(beta));
        return Equilibrium(Dni * cosi, Dhi * (1 + Math.Cos(beta)) / 2) - Reference;
    }

    /// <summary>
    /// What:  the reference column of the calibration case (15 October 14:00, spec 5.4).
    /// Why:   the anomaly is a difference from this column; a drift would move every slope.
    /// ELI18: On a flat open forest, the calculation stays near the official value.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void ColumnEmc_CalibrationReference_IsNearTheSpecValue()
    {
        // Arrange
        double afdrs = Afdrs.ForestMoisture(1, 25, 30);

        // Act
        double got = Reference;

        // Assert
        Assert.AreEqual(4.82, got, 0.2);
        Assert.AreEqual(6.01, afdrs, 0.005);
        Assert.IsLessThan(1.5, Math.Abs(afdrs - got));
    }

    /// <summary>
    /// What:  the moisture difference of six 30 degree slopes in the calibration case.
    /// Why:   it is the effect of the aspect that the app teaches.
    /// ELI18: A slope that faces the sun is drier than a slope that faces away.
    /// </summary>
    [TestMethod]
    [DataRow(315, -0.62)]
    [DataRow(0, -0.19)]
    [DataRow(270, -0.46)]
    [DataRow(90, 1.42)]
    [DataRow(180, 1.09)]
    [DataRow(135, 1.62)]
    [TestCategory("Moisture")]
    public void ColumnEmc_CalibrationSlopes_MatchTheAnomalyOfTheSpec(double aspect, double expected)
    {
        // Arrange
        // Act
        double got = Anomaly(aspect);

        // Assert
        Assert.AreEqual(expected, got, 0.15);
    }

    /// <summary>
    /// What:  the north-west slope against the south-east slope in the calibration case.
    /// Why:   the acceptance band of the specification.
    /// ELI18: The sunny slope is drier than the shady slope by a moderate amount.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void ColumnEmc_NorthWestMinusSouthEast_IsInTheAcceptanceBand()
    {
        // Arrange
        // Act
        double difference = Anomaly(315) - Anomaly(135);

        // Assert
        Assert.IsGreaterThan(-3.5, difference);
        Assert.IsLessThan(-1.2, difference);
    }
}
