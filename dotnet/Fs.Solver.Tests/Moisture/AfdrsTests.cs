// The AFDRS-equivalent moisture M_A, carried over from src/fuel/moisture/afdrs.test.ts.
using Fs.Solver.Core;
using Fs.Solver.Fuel.Moisture;

namespace Fs.Solver.Tests.Moisture;

[TestClass]
public sealed class AfdrsTests
{
    /// <summary>
    /// What:  the forest, grass, heath and pine moisture at the four (T, RH) vectors of spec 5.3.
    /// Why:   the fire danger index reads these values; a wrong coefficient changes every rating.
    /// ELI18: For a given temperature and humidity, each fuel kind has the moisture that the specification gives.
    /// </summary>
    [TestMethod]
    [DataRow(15, 80, 12.4, 16.45, 18.2, 17.55, 18.25, 13.53)]
    [DataRow(25, 40, 7.25, 9.24, 9.79, 9.98, 9.73, 8.57)]
    [DataRow(30, 20, 4.68, 5.63, 5.59, 6.19, 6.55, 6.09)]
    [DataRow(40, 10, 3.25, 3.49, 3.13, 5.0, 4.21, 4.69)]
    [TestCategory("Moisture")]
    public void AfdrsMoisture_SpecVectors_MatchToTheHundredth(double t, double rh, double p1, double p2, double p3, double grass, double heath, double pine)
    {
        // Arrange
        double[] expected = [p1, p2, p3, grass, heath, pine];

        // Act
        double[] got =
        [
            Afdrs.ForestMoisture(1, t, rh), Afdrs.ForestMoisture(2, t, rh), Afdrs.ForestMoisture(3, t, rh),
            Afdrs.GrassMoisture(t, rh), Afdrs.HeathMc1(t, rh), Afdrs.PineMoisture(t, rh),
        ];

        // Assert
        for (int i = 0; i < expected.Length; i++) Assert.AreEqual(expected[i], got[i], 0.006, $"model {i}");
    }

    /// <summary>
    /// What:  the humidity correction of the heath moisture above and at 60 % RH.
    /// Why:   the term is dropped above 60 %; keeping it would dry the heath on humid days.
    /// ELI18: Above 60 percent humidity, the heath formula does not use one of its terms.
    /// </summary>
    [TestMethod]
    [DataRow(15, 80, 18.25)]
    [DataRow(25, 60, 4.37 + 0.161 * 60 - 0.027 * 60)]
    [TestCategory("Moisture")]
    public void HeathMc1_HumidityLimit_DropsTheTermOnlyAbove60(double t, double rh, double expected)
    {
        // Arrange
        // Act
        double got = Afdrs.HeathMc1(t, rh);

        // Assert
        Assert.AreEqual(expected, got, 0.005);
    }

    /// <summary>
    /// What:  the rain memory of the heath moisture.
    /// Why:   without it a wet heath burns in the model the day after rain.
    /// ELI18: Rain makes the heath wet, and this wetness becomes less with time.
    /// </summary>
    [TestMethod]
    [DataRow(1, 12, 22.93)]
    [DataRow(1, 24, 8.19)]
    [DataRow(0, 1, 0)]
    [TestCategory("Moisture")]
    public void RainMemoryMc2_SpecVectors_DecaysWithTheHours(double rain48, double hours, double expected)
    {
        // Arrange
        // Act
        double got = Afdrs.RainMemoryMc2(rain48, hours);

        // Assert
        Assert.AreEqual(expected, got, 0.005);
    }

    /// <summary>
    /// What:  the forest period from the local solar time, the month and the cloud.
    /// Why:   the period selects the moisture formula; a wrong limit changes the afternoon danger.
    /// ELI18: The time of day, the month and the clouds select one of three formulas.
    /// </summary>
    [TestMethod]
    [DataRow(16 + 59.0 / 60, 10, 0, 1)]
    [DataRow(17, 10, 0, 2)]
    [DataRow(12, 10, 0, 1)]
    [DataRow(11.99, 10, 0, 2)]
    [DataRow(6.9, 1, 0, 3)]
    [DataRow(19, 1, 0, 3)]
    [DataRow(18.9, 1, 0, 2)]
    [DataRow(14, 7, 0, 2)]
    [DataRow(14, 3, 0.59, 1)]
    [DataRow(14, 3, 0.6, 2)]
    [TestCategory("Moisture")]
    public void ForestPeriod_TimeMonthCloud_GivesThePeriodOfTheSpec(double hour, int month, double cloud, int period)
    {
        // Arrange
        // Act
        int got = Afdrs.ForestPeriod(hour, month, cloud);

        // Assert
        Assert.AreEqual(period, got);
    }

    /// <summary>
    /// What:  the moisture of each family through the dispatch.
    /// Why:   a wrong branch would give one fuel the formula of another.
    /// ELI18: Each fuel family uses its own formula.
    /// </summary>
    [TestMethod]
    [DataRow(MoistureFamily.Forest, 25, 40, 14, 0, 0, 7.25, 0.005)]
    [DataRow(MoistureFamily.WetForest, 25, 40, 14, 0, 0, 9.24, 0.006)]
    [DataRow(MoistureFamily.WetForest, 25, 40, 22, 0, 0, 9.79, 0.006)]
    [DataRow(MoistureFamily.Heath, 30, 20, 14, 1, 12, 6.55 + 22.93, 0.05)]
    [DataRow(MoistureFamily.Grass, 40, 10, 14, 0, 0, 5, 0)]
    [DataRow(MoistureFamily.Pine, 30, 20, 14, 0, 0, 6.09, 0.005)]
    [DataRow(MoistureFamily.None, 30, 20, 14, 0, 0, 0, 0)]
    [TestCategory("Moisture")]
    public void AfdrsMoisture_EachFamily_UsesItsOwnModel(MoistureFamily family, double t, double rh, double hour, double rain48, double since, double expected, double tolerance)
    {
        // Arrange
        // Act
        double got = Afdrs.AfdrsMoisture(family, t, rh, hour, 12, 0, rain48, since);

        // Assert
        Assert.AreEqual(expected, got, tolerance);
    }
}
