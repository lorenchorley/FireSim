// The driver attribution vectors of src/fire/spread/math.test.ts (section 7.12).
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;

namespace Fs.Solver.Tests.A6;

[TestClass]
public sealed class AttributionTests
{
    static SpreadDriver Driver(Action<AttributionInput> set)
    {
        AttributionInput a = Attribution.CreateAttributionInput();
        set(a);
        return Attribution.AttributeDriver(a);
    }

    /// <summary>What:  the special drivers win in the order spotting, lateral, junction, eruptive, backing, fire wind.
    /// Why:   the explanation of a cell would name the wrong cause.
    /// ELI18: When two causes apply, the first one in the list wins.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void AttributeDriver_SeveralCauses_FirstInOrderWins()
    {
        // Arrange

        // Act
        SpreadDriver[] got =
        [
            Driver(a => (a.Seeded, a.Gain) = (true, 2)),
            Driver(a => (a.VlsTerm, a.Ros, a.Junction) = (0.4, 1, 2)),
            Driver(a => (a.Junction, a.Gain) = (1.4, 2)),
            Driver(a => (a.Gain, a.Direction) = (1.3, 0.1)),
            Driver(a => (a.Direction, a.FireWindShare) = (0.3, 0.5)),
            Driver(a => (a.FireWindShare, a.Wind) = (0.3, 30)),
        ];

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            SpreadDriver.Spotting, SpreadDriver.LateralVorticity, SpreadDriver.Junction, SpreadDriver.Eruptive, SpreadDriver.Backing,
            SpreadDriver.FireInducedWind,
        }, got);
    }

    /// <summary>What:  the factor rule picks wind, slope, dry fuel or fuel by the largest logarithm.
    /// Why:   the map of drivers would show the wrong colour.
    /// ELI18: The strongest effect gets the name.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void AttributeDriver_FactorsOnly_LargestEffectWins()
    {
        // Arrange

        // Act
        SpreadDriver[] got =
        [
            Driver(a => (a.Wind, a.Slope) = (1.1, 1.1)),
            Driver(a => (a.Wind, a.Slope) = (28, 4)),
            Driver(a => (a.Wind, a.Slope) = (28, 2)),
            Driver(a => (a.Wind, a.Slope) = (1, 8)),
            Driver(a => (a.Wind, a.Moisture) = (1.3, 2.1)),
            Driver(a => (a.Wind, a.Moisture) = (1.3, 1.45)),
            Driver(a => (a.Wind, a.Fuel) = (1.3, 0.3)),
        ];

        // Assert
        CollectionAssert.AreEqual(new[]
        {
            SpreadDriver.None, SpreadDriver.WindAndSlope, SpreadDriver.Wind, SpreadDriver.Slope, SpreadDriver.DryFuel, SpreadDriver.Wind, SpreadDriver.Fuel,
        }, got);
    }
}
