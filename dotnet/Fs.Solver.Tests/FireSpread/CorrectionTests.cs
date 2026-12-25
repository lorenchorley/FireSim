// The faults of the TypeScript that a parameter corrects (dotnet/reports/PORT-NOTES.md). Each has two cases: off shows the fault, on the correction.
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;

namespace Fs.Solver.Tests.FireSpread;

[TestClass]
public sealed class CorrectionTests
{
    /// <summary>A strip of break in forest, with a strong wind made by the fire. The break holds, and then an ember lights a cell on it.</summary>
    private static double WindShareOnAHoldingBreak(bool corrected)
    {
        var terrain = SpreadKit.SyntheticTerrain(1200, 30, (_, _) => 500);
        GridSpec g = terrain.Grid;
        FuelMap fuel = SpreadKit.UniformFuel(g, FuelType.DryForestShrubby);
        int column = (int)Math.Round((15 - g.X0) / g.CellSize);
        var width = new float[g.Nx * g.Ny];
        for (int j = 0; j < g.Ny; j++) width[j * g.Nx + column] = 12;
        fuel.BreakWidth = width;
        Scenario s = SpreadKit.Make(terrain, fuel, new Air(WindKmh: 15), p => p.NoFireWindWhereNoSpread = corrected);
        // Half of the wind is made by the fire.
        for (int k = 0; k < width.Length; k++)
        {
            s.Env.WindBgU[k] = s.Env.WindU[k] / 2;
            s.Env.FireIndU[k] = s.Env.WindU[k] / 2;
        }
        s.Line(-200, -300, -200, 300);
        double x = g.X0 + column * g.CellSize;
        for (int step = 0; step < 240; step++)
        {
            SpreadKit.Run(s, 60);
            for (int j = 5; j < g.Ny - 5; j++)
            {
                double y = g.Y0 + j * g.CellSize;
                // The cell before the break has burnt and the break has not: it holds.
                if (!(s.TArr(x - g.CellSize, y) < s.Model.Time - 600) || s.TArr(x, y) < double.PositiveInfinity) continue;
                if (!s.Model.IgniteAt(x, y, s.Model.Time)) continue;
                SpreadKit.Run(s, 12);
                return s.Model.FactorsAt(s.Cell(x, y)).FireWindShare!.Value;
            }
        }
        throw new InvalidOperationException("the break never held");
    }

    /// <summary>
    /// What:  the share of fire-made wind that is shown for a cell on a break that holds, lit by an ember.
    /// Why:   the explanation of that cell would give the wind of another cell, whichever was calculated just before it.
    /// ELI18: Fire does not spread on this strip. So the app must not say that the wind of the fire pushed it there.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(false, false)]
    [DataRow(true, true)]
    public void FactorsAt_CellOnAHoldingBreak_HasNoFireWindOnlyWhenCorrected(bool corrected, bool zero)
    {
        // Arrange
        double share;

        // Act
        share = WindShareOnAHoldingBreak(corrected);

        // Assert
        Assert.AreEqual(zero, share == 0, $"share {share}");
    }

    private static double[] Distances(Scenario s) =>
        ((Fs.Kernel.LevelSet.LevelSetCore)typeof(FireSpreadModel).GetField("_ls", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(s.Model)!).Phi;

    private static (Scenario Before, Scenario After) SavedAfterALine(bool corrected)
    {
        Scenario Make()
        {
            var terrain = SpreadKit.SyntheticTerrain(1800, 30, (_, _) => 500);
            return SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby), new Air(WindKmh: 20), p => p.KeepFarDistances = corrected);
        }
        Scenario a = Make(), b = Make();
        a.Line(-300, -200, 100, 250);
        b.Model.Restore(a.Model.Checkpoint());
        return (a, b);
    }

    /// <summary>
    /// What:  how many cells hold another distance to the front after a checkpoint is taken and restored just after an ignition.
    /// Why:   the state after going back in time would not be the state that was saved.
    /// ELI18: The app saves the fire and loads it again. Every number must be the same.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(false, false)]
    [DataRow(true, true)]
    public void Restore_JustAfterAnIgnition_KeepsEveryDistanceOnlyWhenCorrected(bool corrected, bool same)
    {
        // Arrange
        var (before, after) = SavedAfterALine(corrected);

        // Act
        int differ = Distances(before).Zip(Distances(after)).Count(p => p.First != p.Second);

        // Assert
        Assert.AreEqual(same, differ == 0, $"{differ} cells differ");
    }

    /// <summary>
    /// What:  the arrival times of a run that goes on after such a restore, against the run without it, with the correction off and on.
    /// Why:   a run after going back in time would differ from the same run without going back.
    /// ELI18: We go back in time and run again. The fire is the same.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(false)]
    [DataRow(true)]
    public void Restore_JustAfterAnIgnition_LeavesTheFireTheSame(bool corrected)
    {
        // Arrange
        var (before, after) = SavedAfterALine(corrected);

        // Act
        SpreadKit.Run(before, 3600);
        SpreadKit.Run(after, 3600);

        // Assert
        CollectionAssert.AreEqual(before.Model.Field.ArrivalTime, after.Model.Field.ArrivalTime);
    }

    /// <summary>
    /// What:  the speed on the map of a calm fire straight up a plane, with rates along the ground, against the speed without it.
    /// Why:   the parameter could turn the wrong part of the speed, and nobody would see it on a map.
    /// ELI18: A slope is longer than its line on the map. The fire must also cross the extra length.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(10.0)]
    [DataRow(20.0)]
    [DataRow(30.0)]
    public void Step_RatesAlongGround_SlowsTheClimbByTheCosineOfTheSlope(double theta)
    {
        // Arrange
        Scenario Fire(bool along)
        {
            var terrain = SpreadKit.SyntheticTerrain(1200, 10, (_, y) => 500 + Math.Tan(theta * SpreadKit.Deg) * y);
            Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby), new Air(), p =>
            {
                p.RatesAlongGround = along;
                p.Build.MinBuild = 1;
            });
            s.Line(-500, -400, 500, -400);
            SpreadKit.Run(s, 4 * 3600, dtA: 60);
            return s;
        }
        static double Speed(Scenario s) => Studies.Arrivals.Speed(s.G, s.Model.Field.ArrivalTime, 0, -400, 0, 40, 120);

        // Act
        double share = Speed(Fire(true)) / Speed(Fire(false));

        // Assert
        Assert.AreEqual(Math.Cos(theta * SpreadKit.Deg), share, 0.01);
    }

    /// <summary>
    /// What:  the rate shown at the cells straight up a plane, with rates along the ground, against the rate shown without it.
    /// Why:   the number on the screen would mean a map speed while the text and the flame height mean the speed over the ground.
    /// ELI18: The app shows the speed over the ground. That number does not change.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_RatesAlongGround_KeepsTheRateShown()
    {
        // Arrange
        double Shown(bool along)
        {
            var terrain = SpreadKit.SyntheticTerrain(1200, 10, (_, y) => 500 + Math.Tan(20 * SpreadKit.Deg) * y);
            Scenario s = SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.DryForestShrubby), new Air(), p =>
            {
                p.RatesAlongGround = along;
                p.Build.MinBuild = 1;
            });
            s.Line(-500, -400, 500, -400);
            SpreadKit.Run(s, 4 * 3600, dtA: 60);
            return s.Model.Field.Ros[s.Cell(0, -320)];
        }

        // Act
        double share = Shown(true) / Shown(false);

        // Assert
        Assert.AreEqual(1, share, 0.01);
    }
}
