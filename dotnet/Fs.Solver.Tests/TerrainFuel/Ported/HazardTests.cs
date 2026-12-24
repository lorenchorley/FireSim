// src/fuel/hazard.test.ts carried over.
using Fs.Solver.Fuel;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Check;

[TestClass]
public sealed class HazardTests
{
    /// <summary>
    /// What:  the surface load at hazard score 3.25.
    /// Why:   it is a worked figure of the specification.
    /// ELI18: A score of 3.25 means 13 tonnes per hectare.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void LoadFromFhs_SurfaceScore325_Gives13Tonnes()
    {
        // Arrange
        const double score = 3.25;

        // Act
        double load = Hazard.LoadFromFhs(HazardLayer.Surface, score);

        // Assert
        Close(load, 13.0, 6);
    }

    /// <summary>
    /// What:  every point of the load tables of the four layers.
    /// Why:   the tables are copied by hand.
    /// ELI18: Each score gives the fuel amount of the table.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow(HazardLayer.Surface, new double[] { 1, 4, 2, 8, 3, 12, 3.5, 14, 4, 20 })]
    [DataRow(HazardLayer.NearSurface, new double[] { 1, 1, 2, 2, 3, 3, 3.5, 3.5, 4, 4 })]
    [DataRow(HazardLayer.Elevated, new double[] { 1, 1, 2, 2, 3, 3, 3.5, 4, 4, 6 })]
    [DataRow(HazardLayer.Bark, new double[] { 0, 0, 1, 1, 2, 2, 3, 5, 4, 7 })]
    public void LoadFromFhs_TablePoints_PassesThroughThem(HazardLayer layer, double[] pairs)
    {
        // Arrange
        int points = pairs.Length / 2;

        // Act
        double zero = Hazard.LoadFromFhs(layer, 0);
        double[] loads = [.. Enumerable.Range(0, points).Select(i => Hazard.LoadFromFhs(layer, pairs[2 * i]))];

        // Assert
        Assert.AreEqual(0, zero);
        for (int i = 0; i < points; i++) Close(loads[i], pairs[2 * i + 1], 9);
    }

    /// <summary>
    /// What:  scores outside 0 to 4 and rising scores.
    /// Why:   a higher score must never give less fuel.
    /// ELI18: The amount stays in range and only goes up.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void LoadFromFhs_AnyScore_ClampsAndRises()
    {
        // Arrange
        double previous = -1;

        // Act
        double low = Hazard.LoadFromFhs(HazardLayer.Surface, -1), high = Hazard.LoadFromFhs(HazardLayer.Surface, 9);

        // Assert
        Assert.AreEqual(0, low);
        Assert.AreEqual(20, high);
        for (double f = 0; f <= 4; f += 0.05)
        {
            double v = Hazard.LoadFromFhs(HazardLayer.Elevated, f);
            AtLeast(v, previous);
            previous = v;
        }
    }

    /// <summary>
    /// What:  the score from a load, for the three lower layers.
    /// Why:   a user may give a load; the fire needs the score.
    /// ELI18: From the fuel amount we get back the same score.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow(HazardLayer.Surface)]
    [DataRow(HazardLayer.NearSurface)]
    [DataRow(HazardLayer.Elevated)]
    public void FhsFromLoad_Layer_InvertsTheLoadCurve(HazardLayer layer)
    {
        // Arrange
        double[] scores = [.. Enumerable.Range(0, 17).Select(i => i * 0.25)];

        // Act
        double[] back = [.. scores.Select(f => Hazard.FhsFromLoad(layer, Hazard.LoadFromFhs(layer, f)))];

        // Assert
        for (int i = 0; i < scores.Length; i++) Close(back[i], scores[i], 9);
        Assert.AreEqual(4, Hazard.FhsFromLoad(HazardLayer.Surface, 100));
        Assert.AreEqual(0, Hazard.FhsFromLoad(HazardLayer.Surface, -3));
    }

    /// <summary>
    /// What:  the steps of the bark hazard.
    /// Why:   bark hazard drives the spotting of embers.
    /// ELI18: More bark gives a higher bark danger in steps.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    [DataRow(0.0, 0.0)]
    [DataRow(0.01, 1.0)]
    [DataRow(1.0, 1.0)]
    [DataRow(1.5, 2.0)]
    [DataRow(2.0, 2.0)]
    [DataRow(2.67, 3.0)]
    [DataRow(5.0, 3.0)]
    [DataRow(5.01, 4.0)]
    [DataRow(9.0, 4.0)]
    public void BarkHazardFromLoad_Load_FollowsTheSteps(double load, double hazard)
    {
        // Arrange
        double whole = Math.Floor(hazard);

        // Act
        double actual = Hazard.BarkHazardFromLoad(load), back = Hazard.BarkHazardFromLoad(Hazard.LoadFromFhs(HazardLayer.Bark, whole));

        // Assert
        Assert.AreEqual(hazard, actual);
        Assert.AreEqual(whole, back);
    }

    /// <summary>
    /// What:  field ratings to scores and scores to ratings.
    /// Why:   field crews give ratings, not scores.
    /// ELI18: The words "Low" to "Extreme" match the numbers.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Ratings_ToAndFromScores_FollowTheTable()
    {
        // Arrange
        OfhagRating[] ratings = [OfhagRating.Low, OfhagRating.Moderate, OfhagRating.High, OfhagRating.VeryHigh, OfhagRating.Extreme];

        // Act
        double[] surface = [.. ratings.Select(r => Hazard.FhsFromRating(HazardLayer.Surface, r))];
        double[] bark = [.. ratings.Select(r => Hazard.FhsFromRating(HazardLayer.Bark, r))];

        // Assert
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 3.5, 4 }, surface);
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4.0 }, bark);
        Assert.AreEqual(OfhagRating.VeryHigh, Hazard.RatingFromFhs(HazardLayer.Surface, 3.4));
        Assert.IsNull(Hazard.RatingFromFhs(HazardLayer.Surface, 0.2));
        Assert.AreEqual(OfhagRating.VeryHigh, Hazard.RatingFromFhs(HazardLayer.Bark, 3));
    }

    /// <summary>
    /// What:  the load from the litter depth.
    /// Why:   crews measure the depth with a ruler.
    /// ELI18: One centimetre of leaves is about 4 tonnes per hectare.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void LoadFromLitterDepthMm_Depth_GivesFourTonnesPerCentimetre()
    {
        // Arrange
        const double depth = 10;

        // Act
        double load = Hazard.LoadFromLitterDepthMm(depth), negative = Hazard.LoadFromLitterDepthMm(-5);

        // Assert
        Close(load, 4, 9);
        Assert.AreEqual(0, negative);
    }
}
