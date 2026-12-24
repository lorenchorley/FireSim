// src/fire/spread/shown.test.ts: the fire as it is shown, held to the speed limit, the solver's own arrays left alone.
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;

namespace Fs.Solver.Tests.FireSpread;

[TestClass]
public sealed class ShownTests
{
    private static readonly double Cap = SpreadParams.Default.LevelSet.RosMaxMs;

    /// <summary>Dry heath on a slope that rises to the east, a west wind, a point ignition; 35° stores a rate above the limit.</summary>
    private static Scenario Lit(double steepDeg)
    {
        var terrain = SpreadKit.SyntheticTerrain(900, 30, (x, _) => 800 + Math.Tan(steepDeg * SpreadKit.Deg) * x);
        Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.Heath), new Air(WindKmh: 80, MoisturePct: 4));
        s.Point(-300, 0, 60);
        return s;
    }

    /// <summary>
    /// What:  the arrays that Shown gives when no stored rate is above the limit.
    /// Why:   each picture and each run of the explanations would copy three arrays for nothing.
    /// ELI18: Most fires stay below the limit. Then nothing changes and nothing is copied.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Shown_NoStoredRateAboveTheLimit_GivesTheSolverFieldItself()
    {
        // Arrange
        Scenario s = Lit(0);
        SpreadKit.Run(s, 60);

        // Act
        var (field, _) = s.Model.Shown();

        // Assert
        Assert.AreSame(s.Model.Field, field);
    }

    /// <summary>
    /// What:  the stored rates of the solver before and after Shown is called.
    /// Why:   the embers and the fire breaks read them, so a changed value would change the fire.
    /// ELI18: The display gets its own copy. The values that the model uses to calculate the fire stay the same.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Shown_StoredRatesAboveTheLimit_LeavesThemAsTheyAre()
    {
        // Arrange
        Scenario s = Lit(35);
        SpreadKit.Run(s, 60);
        float[] before = [.. s.Model.Field.Ros];

        // Act
        s.Model.Shown();

        // Assert
        Assert.IsTrue(before.Any(r => r > Cap));
        CollectionAssert.AreEqual(before, s.Model.Field.Ros);
    }

    /// <summary>
    /// What:  the convective number that Shown gives at a front cell whose stored rate is above the limit.
    /// Why:   the convective number tile and the smoke column cards would compare the wind with a speed the fire does not have.
    /// ELI18: The convective number compares the heat of the fire with the wind. It must use the speed that the app shows.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Shown_FrontCellAboveTheLimit_GivesTheConvectiveNumberOfTheLimit()
    {
        // Arrange
        Scenario s = Lit(35);
        SpreadKit.Run(s, 12);
        var (field, aux) = s.Model.Shown();
        int k = aux.Front.First(c => s.Model.Field.Ros[c] > Cap);
        double az = field.SpreadDir[k] * SpreadKit.Deg;
        double along = s.Env.WindU[k] * Math.Sin(az) + s.Env.WindV[k] * Math.Cos(az);
        double expected = SpreadMath.ByramConvectiveNumber(field.Intensity[k], along, Cap, s.Env.AirRho[k], s.Env.AirT[k]);

        // Act
        double nc = aux.Nc[k];

        // Assert
        Assert.AreEqual(1, nc / expected, 5e-5);
    }

    /// <summary>
    /// What:  Shown on a model restored from a checkpoint, against the model that made the checkpoint.
    /// Why:   after a jump back in time the speed above the limit would come back.
    /// ELI18: The app saves the state of the fire. It loads that state later. The speeds shown are the same as before.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Shown_RestoredModel_GivesTheSameRates()
    {
        // Arrange
        Scenario s = Lit(35);
        SpreadKit.Run(s, 60);
        FireSpreadCheckpoint saved = s.Model.Checkpoint();
        float[] before = [.. s.Model.Shown().Field.Ros];
        Scenario fresh = Lit(35);

        // Act
        fresh.Model.Restore(saved);

        // Assert
        CollectionAssert.AreEqual(before, fresh.Model.Shown().Field.Ros);
    }
}
