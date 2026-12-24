// Fuel availability, carried over from src/fuel/moisture/availability.test.ts.
using Fs.Solver.Core;
using Fs.Solver.Fuel.Moisture;

namespace Fs.Solver.Tests.Moisture;

[TestClass]
public sealed class AvailabilityTests
{
    /// <summary>
    /// What:  the dry-forest availability for drought factors 3 to 10.
    /// Why:   it multiplies the fuel that burns in every dry forest.
    /// ELI18: In a long dry time, more of the fuel can burn.
    /// </summary>
    [TestMethod]
    [DataRow(3, 0.136)]
    [DataRow(4, 0.285)]
    [DataRow(5, 0.504)]
    [DataRow(6, 0.723)]
    [DataRow(7, 0.872)]
    [DataRow(8, 0.95)]
    [DataRow(9, 0.984)]
    [DataRow(10, 0.998)]
    [TestCategory("Moisture")]
    public void FuelAvailabilityMk2_DroughtFactor_FollowsTheLogisticCurve(double df, double expected)
    {
        // Arrange
        // Act
        double got = Availability.FuelAvailabilityMk2(df);

        // Assert
        Assert.AreEqual(expected, got, 0.0005);
    }

    /// <summary>
    /// What:  the C1 factor of the wet forest at two wind reduction factors.
    /// Why:   C1 makes a closed wet forest less available than a dry one.
    /// ELI18: A closed wet forest keeps its fuel wet longer.
    /// </summary>
    [TestMethod]
    [DataRow(100, 5, 0.43)]
    [DataRow(100, 4, 0.762)]
    [TestCategory("Moisture")]
    public void WetForestC1_SpecVectors_MatchToTheThousandth(double kbdi, double wrf, double expected)
    {
        // Arrange
        // Act
        double got = Availability.WetForestC1(kbdi, wrf);

        // Assert
        Assert.AreEqual(expected, got, 0.0005);
    }

    /// <summary>
    /// What:  a wind reduction factor above 6 is read as 6.
    /// Why:   the fit has no data outside 3 to 6.
    /// ELI18: A value above the limit counts as the limit.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void WetForestC1_WrfAboveSix_IsClamped()
    {
        // Arrange
        double atSix = Availability.WetForestC1(0, 6);

        // Act
        double got = Availability.WetForestC1(0, 7);

        // Assert
        Assert.AreEqual(atSix, got);
    }

    /// <summary>
    /// What:  the wet-forest availability at DF 10 for five drought indices and three wind reduction factors.
    /// Why:   these values decide whether a rainforest gully burns.
    /// ELI18: A wet forest burns only after a long dry time.
    /// </summary>
    [TestMethod]
    [DataRow(3.5, new[] { 0.939, 0.966, 0.983, 0.993, 0.998 })]
    [DataRow(4.5, new[] { 0.061, 0.298, 0.736, 0.954, 0.998 })]
    [DataRow(5.0, new[] { 0.01, 0.034, 0.345, 0.893, 0.998 })]
    [TestCategory("Moisture")]
    public void FuelAvailabilityWet_DroughtIndex_MatchesTheTable(double wrf, double[] expected)
    {
        // Arrange
        double[] kbdi = [0, 50, 100, 150, 200];

        // Act
        double[] got = Array.ConvertAll(kbdi, k => Availability.FuelAvailabilityWet(10, k, wrf));

        // Assert
        for (int i = 0; i < kbdi.Length; i++) Assert.AreEqual(expected[i], got[i], 0.0006, $"KBDI {kbdi[i]}");
    }

    /// <summary>
    /// What:  the wet-forest availability rises with the drought index.
    /// Why:   a wrong sign (D9) would make a long drought protect the wet forest.
    /// ELI18: When the ground is drier, more of the wet forest can burn.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void FuelAvailabilityWet_RisingKbdi_NeverDecreases()
    {
        // Arrange
        var values = new List<double>();

        // Act
        for (int k = 0; k <= 200; k += 25) values.Add(Availability.FuelAvailabilityWet(9, k, 4.5));

        // Assert
        for (int i = 1; i < values.Count; i++) Assert.IsGreaterThanOrEqualTo(values[i - 1], values[i]);
    }

    /// <summary>
    /// What:  the weight of the dry availability from the small-scale position and the aspect.
    /// Why:   a north-west ridge dries before a south-east gully.
    /// ELI18: A sunny ridge counts as dry ground. A gully does not.
    /// </summary>
    [TestMethod]
    [DataRow(30, double.NaN, 0.5)]
    [DataRow(40, 315, 1)]
    [DataRow(40, 135, 0)]
    [DataRow(-20, 315, 0)]
    [TestCategory("Moisture")]
    public void FaBlendWeight_PositionAndAspect_GivesTheWeight(double tpi, double aspect, double expected)
    {
        // Arrange
        // Act
        double got = Availability.FaBlendWeight(tpi, aspect);

        // Assert
        Assert.AreEqual(expected, got, 1e-9);
    }

    /// <summary>
    /// What:  a blended wet-forest cell is between the dry and the wet availability.
    /// Why:   without the blend every wet-forest cell is the same, on a ridge or in a gully.
    /// ELI18: Half ridge means half of the dry value and half of the wet value.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void CellAvailability_WetForestHalfBlend_AveragesDryAndWet()
    {
        // Arrange
        double expected = 0.5 * Availability.FuelAvailabilityMk2(8) + 0.5 * Availability.FuelAvailabilityWet(8, 50, 4.5);

        // Act
        double got = Availability.CellAvailability(MoistureFamily.WetForest, 8, 50, 4.5, 0.5);

        // Assert
        Assert.AreEqual(expected, got, 1e-9);
    }

    /// <summary>
    /// What:  the availability of grass, heath, no fuel, dry forest and pine.
    /// Why:   grass and heath do not use the drought factor; water does not burn.
    /// ELI18: Each fuel family has its own rule.
    /// </summary>
    [TestMethod]
    [DataRow(MoistureFamily.Grass, 5, 50, 1, 1)]
    [DataRow(MoistureFamily.Heath, 5, 50, 1, 1)]
    [DataRow(MoistureFamily.None, 5, 50, 1, 0)]
    [DataRow(MoistureFamily.Forest, 5, 50, 3.5, 0.504)]
    [TestCategory("Moisture")]
    public void CellAvailability_EachFamily_FollowsItsRule(MoistureFamily family, double df, double kbdi, double wrf, double expected)
    {
        // Arrange
        // Act
        double got = Availability.CellAvailability(family, df, kbdi, wrf);

        // Assert
        Assert.AreEqual(expected, got, 0.0005);
    }

    /// <summary>
    /// What:  pine uses the wet-forest curve with the wind reduction factor not clamped.
    /// Why:   another curve would change every pine plantation.
    /// ELI18: A pine plantation uses the wet forest formula.
    /// </summary>
    [TestMethod]
    [TestCategory("Moisture")]
    public void CellAvailability_Pine_UsesTheUnclampedWetCurve()
    {
        // Arrange
        double expected = Availability.FuelAvailabilityWet(10, 100, 4, false);

        // Act
        double got = Availability.CellAvailability(MoistureFamily.Pine, 10, 100, 4);

        // Assert
        Assert.AreEqual(expected, got, 1e-9);
    }

    /// <summary>
    /// What:  which wind reduction factors are inside the validated range.
    /// Why:   the app marks a result outside the range as not validated.
    /// ELI18: The formula is checked up to 5.
    /// </summary>
    [TestMethod]
    [DataRow(5, true)]
    [DataRow(5.5, false)]
    [TestCategory("Moisture")]
    public void WetForestValidated_Wrf_IsFalseAboveFive(double wrf, bool expected)
    {
        // Arrange
        // Act
        bool got = Availability.WetForestValidated(wrf);

        // Assert
        Assert.AreEqual(expected, got);
    }

    /// <summary>
    /// What:  the availability of the AFDRS-parity fire danger path.
    /// Why:   the fire danger index must agree with the official one.
    /// ELI18: The fire danger number uses a simpler rule for the fuel.
    /// </summary>
    [TestMethod]
    [DataRow(MoistureFamily.Forest, 5, 50, 3.5, 0.5)]
    [DataRow(MoistureFamily.Forest, 12, 50, 3.5, 1)]
    [DataRow(MoistureFamily.WetForest, 10, 100, 5, 0.345)]
    [DataRow(MoistureFamily.WetForest, 5, 200, 3.5, 0.5)]
    [TestCategory("Moisture")]
    public void AfdrsAvailability_DryAndWet_FollowsTheParityRule(MoistureFamily family, double df, double kbdi, double wrf, double expected)
    {
        // Arrange
        // Act
        double got = Availability.AfdrsAvailability(family, df, kbdi, wrf);

        // Assert
        Assert.AreEqual(expected, got, 0.0005);
    }
}
