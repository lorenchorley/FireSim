// H15: the heat balance of a leaf ahead of the front.
using Fs.Solver.Derived;

namespace Fs.Solver.Tests.Derived;

[TestClass]
public sealed class LeafDryingTests
{
    static LeafExposure Leaf(double distance, double flame = 15, double intensity = 10000, double wind = 5) =>
        new(distance, flame, intensity, wind, wind, 5, 1.5, 32);

    /// <summary>
    /// What:  a leaf at half the flame height gets the share of the flame that the known formula of a wide wall gives.
    /// Why:   the shares above and below the leaf are easy to swap, and the result would still look possible.
    /// ELI18: A wide flame fills a known part of what the leaf sees. Near the flame it fills all, far away almost nothing.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    [DataRow(0.0, 1.0)]
    [DataRow(10.0, 0.70710678)]
    [DataRow(1000.0, 0.0099995)]
    public void Radiation_LeafAtHalfTheFlameHeight_IsTheShareOfAWideWall(double distance, double share)
    {
        // Arrange
        double full = 0.8 * 0.95 * 5.67e-8 * Math.Pow(1090, 4);

        // Act
        double w = LeafDrying.Radiation(distance, 20, 10);

        // Assert
        Assert.AreEqual(share, w / full, 1e-4);
    }

    /// <summary>
    /// What:  a leaf above the flame gets less than a leaf beside it, and never less than nothing.
    /// Why:   the formula changes sign above the flame; negative heat would make a brown leaf green.
    /// ELI18: High leaves are above the flame. They get less heat, but never cold from it.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    [DataRow(5.0)]
    [DataRow(50.0)]
    public void Radiation_LeafAboveTheFlame_IsSmallAndNotNegative(double distance)
    {
        // Arrange
        double beside = LeafDrying.Radiation(distance, 10, 5);

        // Act
        double above = LeafDrying.Radiation(distance, 10, 20);

        // Assert
        Assert.IsTrue(above >= 0 && above < beside, $"{above} above, {beside} beside");
    }

    /// <summary>
    /// What:  the gas is not hotter where the wind blows from the leaf to the fire.
    /// Why:   hot gas on the wrong side would dry the leaves behind the fire.
    /// ELI18: The wind carries the hot air away from this leaf.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void GasRise_WindTowardsTheFire_IsZero()
    {
        // Arrange
        const double WindTo = -5;

        // Act
        double rise = LeafDrying.GasRise(20, 5, 10000, WindTo);

        // Assert
        Assert.AreEqual(0, rise);
    }

    /// <summary>
    /// What:  the heat that dries a leaf falls with the distance and is zero 200 m away.
    /// Why:   leaves that turn brown far ahead of a fire would show a danger that is not there.
    /// ELI18: Close to the fire the leaf dries. Far from it the leaf stays green.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void DryingHeat_MoreDistance_FallsToZero()
    {
        // Arrange
        double[] distances = [5, 10, 20, 30, 200];

        // Act
        double[] heat = [.. distances.Select(d => LeafDrying.DryingHeat(Leaf(d), LeafParams.Forest))];

        // Assert
        Assert.IsTrue(heat[0] > 0 && heat[^1] == 0 && heat.Zip(heat.Skip(1)).All(p => p.First >= p.Second), string.Join(' ', heat));
    }

    /// <summary>
    /// What:  where the quick check says that no leaf can dry, the full balance gives zero for every leaf, wind and height tried.
    /// Why:   the quick check saves time; a wrong one would leave green leaves in front of the flames, and nothing else would tell.
    /// ELI18: A quick test skips the leaves that are too far away. It must never skip a leaf that dries.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void CanDry_False_MeansThatNoLeafGetsHeat()
    {
        // Arrange
        LeafKind[] leaves = [LeafParams.Forest, LeafParams.Heath, LeafParams.Pine, LeafParams.Grass];
        var wrong = new List<string>();
        int skipped = 0;

        // Act
        foreach (double d in new[] { 1.0, 5, 15, 30, 60, 120, 240 })
            foreach (double flame in new[] { 0.5, 3, 10, 30, 80 })
                foreach (double intensity in new[] { 200.0, 2000, 20000, 150000 })
                {
                    if (LeafDrying.CanDry(d, flame, intensity, 30)) continue;
                    skipped++;
                    foreach (double height in new[] { 0.1, 2, 0.5 * flame, 14, 25 })
                        foreach (double wind in new[] { -5.0, 0.2, 2, 8, 20 })
                            foreach (LeafKind leaf in leaves)
                                if (LeafDrying.DryingHeat(new LeafExposure(d, flame, intensity, wind, Math.Abs(wind), height, Math.Abs(wind) / 3, 30), leaf) > 0)
                                    wrong.Add($"{d} m, flame {flame} m, {intensity} kW/m, height {height} m, wind {wind} m/s");
                }

        // Assert
        Assert.IsTrue(skipped > 20 && wrong.Count == 0, $"{skipped} skipped; {string.Join("; ", wrong.Take(5))}");
    }

    /// <summary>
    /// What:  a low fire of 500 kW/m with 1 m flames does not dry a leaf 5 m up and 10 m away.
    /// Why:   a mild burn leaves the crowns green, and the look must show it.
    /// ELI18: A small fire does not make the tree tops brown before it comes.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void DryingHeat_LowFire_IsZero()
    {
        // Arrange
        LeafExposure e = Leaf(10, flame: 1, intensity: 500, wind: 2);

        // Act
        double heat = LeafDrying.DryingHeat(e, LeafParams.Forest);

        // Assert
        Assert.AreEqual(0, heat);
    }

    /// <summary>
    /// What:  the heat to dry a leaf is the sum of its parts: dry leaf, water warmed, water boiled off.
    /// Why:   a slip between grams and kilograms would dry the leaves a thousand times too fast.
    /// ELI18: You must warm the leaf, warm its water, and boil the water away.
    /// </summary>
    [TestMethod]
    [TestCategory("Derived")]
    public void FullHeat_EucalyptLeaf_IsTheSumOfItsParts()
    {
        // Arrange
        double want = 0.25 * 1500 * 70 + 0.3 * 4186 * 70 + 0.3 * 2.257e6;

        // Act
        double heat = LeafDrying.FullHeat(LeafParams.Forest, 30);

        // Assert
        Assert.AreEqual(want, heat, 1e-6 * want);
    }
}
