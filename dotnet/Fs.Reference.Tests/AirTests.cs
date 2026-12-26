using Fs.Reference.Air;
using Fs.Reference.Checks;

namespace Fs.Reference.Tests;

/// <summary>Short forms of the air checks of DESIGN.md section 7. The long ones (A2, A6 to A8, A11) are run from the command line.</summary>
[TestClass]
public class AirTests
{
    /// <summary>
    /// What:  air equal to the sounding stays at rest over a 45 degree hill for two minutes.
    /// Why:   false winds on slopes would be read as real mountain winds and would drive the fire.
    /// ELI18: There is no wind and no heat. The ground is steep. The air must not move.
    /// </summary>
    [TestMethod]
    [TestCategory("Air")]
    public void Step_RestOverSteepHill_AirStaysAtRest()
    {
        // Arrange
        const double seconds = 120;

        // Act
        var result = AirChecks.RestSteep(seconds);

        // Assert
        Assert.IsTrue(result.Pass, result.ToString());
    }

    /// <summary>
    /// What:  the mass of the air in a closed case with hill, bubble, wind and turbulence is constant over 50 steps.
    /// Why:   lost mass gives a slow false pressure change that no picture shows.
    /// ELI18: No air goes in and no air goes out. The total quantity of air must stay the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Air")]
    public void Step_ClosedCase_MassIsConstant()
    {
        // Arrange
        const int steps = 50;

        // Act
        var result = AirChecks.Mass(steps);

        // Assert
        Assert.IsTrue(result.Pass, result.ToString());
    }

    /// <summary>
    /// What:  a uniform wind of 10 m/s through a bent grid, 100 m cells, is changed by less than 1 %.
    /// Why:   an error in the slope terms gives false up and down winds above every hill.
    /// ELI18: The wind is the same everywhere. The lines of the grid are bent. The bent lines must not change the wind.
    /// </summary>
    [TestMethod]
    [TestCategory("Air")]
    public void Step_UniformWindThroughBentGrid_WindIsUnchanged()
    {
        // Arrange
        const double cell = 100;

        // Act
        double error = AirChecks.UniformWind(cell);

        // Assert
        Assert.IsLessThan(0.01, error);
    }

    /// <summary>
    /// What:  the same case along x and along y gives the same wind and temperature.
    /// Why:   x and y have separate code; an error in one of them would show only for some wind directions.
    /// ELI18: We turn the hill and the wind by 90 degrees. The answer must turn too, and stay the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Air")]
    public void Step_CaseTurnedToOtherAxis_SameResult()
    {
        // Arrange
        // Act
        var result = AirChecks.Turned();

        // Assert
        Assert.IsTrue(result.Pass, result.ToString());
    }

    /// <summary>
    /// What:  the same three-dimensional run on 1 and on 6 threads gives the same bits.
    /// Why:   a result that changes with the computer cannot be used as a reference.
    /// ELI18: The program can use many processor threads. The answer must be the same with one thread and with six threads.
    /// </summary>
    [TestMethod]
    [TestCategory("Air")]
    public void Step_OneAndSixThreads_SameBits()
    {
        // Arrange
        // Act
        var result = AirChecks.Threads();

        // Assert
        Assert.IsTrue(result.Pass, result.ToString());
    }

    /// <summary>
    /// What:  the error of w against the exact sound and gravity waves in a channel falls with an order of at least 1.8 from 1000 m to 500 m cells.
    /// Why:   the error estimate of the three levels assumes this order; a filter that is too strong takes it away and nothing else shows it.
    /// ELI18: We know the exact answer for small waves in air. When the cells and the steps are half as large, the error must become about four times smaller.
    /// </summary>
    [TestMethod]
    [TestCategory("Air")]
    public void Step_ChannelWavesHalfTheCells_ErrorFallsWithSecondOrder()
    {
        // Arrange
        double coarse = AirChecks.ChannelError(1000, 500, 8).W;

        // Act
        double fine = AirChecks.ChannelError(500, 250, 4).W;

        // Assert
        Assert.IsGreaterThanOrEqualTo(1.8, Math.Log2(coarse / fine));
    }

    /// <summary>
    /// What:  a first step that is far too inaccurate is thrown away and made smaller.
    /// Why:   without it the steps would be limited by stability only, and the time error would be unknown.
    /// ELI18: The program measures the error of a step. The error is too large. The program must do the step again with less time.
    /// </summary>
    [TestMethod]
    [TestCategory("Air")]
    public void AdvanceTo_ErrorAboveTolerance_StepIsRejected()
    {
        // Arrange
        var air = AirChecks.WarmBubble(50, 1, 0);
        var control = new StepControl(air, speedTolerance: 1e-9, thetaTolerance: 1e-9, firstStep: 2);

        // Act
        control.AdvanceTo(4);

        // Assert
        Assert.IsGreaterThan(0, control.Rejected, $"last error over the tolerance: {control.LastError}");
    }

    /// <summary>
    /// What:  AdvanceTo ends exactly at the time asked for.
    /// Why:   the coupling with the fire assumes that both parts are at the same time.
    /// ELI18: You ask the program to go to a time. It must stop at that time.
    /// </summary>
    [TestMethod]
    [TestCategory("Air")]
    public void AdvanceTo_AnyTime_EndsAtThatTime()
    {
        // Arrange
        var air = AirChecks.WarmBubble(50, 1, 0);
        var control = new StepControl(air, speedTolerance: 0.01, thetaTolerance: 0.01, firstStep: 0.7);

        // Act
        control.AdvanceTo(13.3);

        // Assert
        Assert.AreEqual(13.3, air.Time, 1e-9);
    }

    /// <summary>
    /// What:  a step that was undone leaves exactly the state from before.
    /// Why:   a rejected step that leaves traces would add an error that depends on the tolerance.
    /// ELI18: The program tries a step and goes back. After that, all numbers must be the same as before the step.
    /// </summary>
    [TestMethod]
    [TestCategory("Air")]
    public void UndoMeasured_AfterStep_StateIsTheSameBits()
    {
        // Arrange
        var air = AirChecks.SmallCase(1, 3);
        var before = air.Snapshot();

        // Act
        air.StepMeasured(1);
        air.UndoMeasured();

        // Assert
        var after = air.Snapshot();
        int differ = before.Zip(after).Sum(f => f.First.Zip(f.Second).Count(p => BitConverter.DoubleToInt64Bits(p.First) != BitConverter.DoubleToInt64Bits(p.Second)));
        Assert.AreEqual(0, differ);
    }

    /// <summary>
    /// What:  the pressure of a layered sounding falls with height as gravity asks: dp/dz = -g·p/(R·T).
    /// Why:   the sounding is subtracted everywhere; if it is not in balance, the air at rest gets a false push.
    /// ELI18: Air has weight. The pressure falls when you go up. The program must use the correct rate.
    /// </summary>
    [TestMethod]
    [TestCategory("Air")]
    [DataRow(200.0)]
    [DataRow(1500.0)]
    [DataRow(3500.0)]
    public void Pressure_LayeredSounding_IsInBalanceWithGravity(double z)
    {
        // Arrange
        var sounding = new LayeredSounding([0, 1000, 4000], [300, 303, 312]);
        double temperature = sounding.Theta(z) * sounding.Exner(z);

        // Act
        double slope = (sounding.Pressure(z + 1) - sounding.Pressure(z - 1)) / 2;

        // Assert
        double expected = -Physics.G * sounding.Pressure(z) / (Physics.Rd * temperature);
        Assert.AreEqual(expected, slope, 1e-6 * Math.Abs(expected));
    }

    /// <summary>
    /// What:  the sideways pressure force on a slope when the pressure depends on height alone, as a cubic, at the ground and higher up.
    /// Why:   an error here pushes resting air along every slope; over an hour this became more than 1 m/s.
    /// ELI18: The pressure changes only with height. So nothing may push the air to the side. The ground is steep, and the two cells beside a face are at different heights.
    /// </summary>
    [TestMethod]
    [TestCategory("Air")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(19)]
    public void Force_CubicPressureOfHeight_IsZero(int k)
    {
        // Arrange
        const double top = 2000, dx = 50;
        var grid = new AirGrid(16, 1, dx, dx, AirGrid.StretchedLevels(20, top, 40), AirGrid.LinearDecay(top), (i, _) => 100 + 30 * i);
        var air = new AirSolver(grid, new LayeredSounding([0, top], [300, 306]));

        // Act
        double force = air.ForceAt(z => { double s = z / 1000; return 500 * s - 300 * s * s + 200 * s * s * s; }, z => { double s = z / 1000; return 0.5 - 0.6 * s + 0.6 * s * s; }, 7, 0, k);

        // Assert
        Assert.AreEqual(0, force, 1e-10);
    }

    /// <summary>
    /// What:  the weights for the mass between two cell centres, for a density that is a cubic of height.
    /// Why:   the old mean of two cells did not carry the pressure of an inversion exactly; columns of different depth then push on each other.
    /// ELI18: The program adds up the air between two levels. For a smooth curve of the third degree the sum must be exact.
    /// </summary>
    [TestMethod]
    [TestCategory("Air")]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(10)]
    [DataRow(19)]
    public void Q_CubicDensity_MeanBetweenCentresIsExact(int k)
    {
        // Arrange
        var grid = new AirGrid(4, 1, 50, 50, AirGrid.StretchedLevels(20, 2, 0.04), AirGrid.LinearDecay(2), (_, _) => 0);
        double a = grid.ZC[k - 1], b = grid.ZC[k];

        // Act
        double mean = Enumerable.Range(0, 4).Sum(n => grid.Q[k][n] * Math.Pow(grid.ZC[grid.QStart[k] + n], 3));

        // Assert
        Assert.AreEqual((Math.Pow(b, 4) - Math.Pow(a, 4)) / 4 / (b - a), mean, 1e-12);
    }

    /// <summary>
    /// What:  a disturbance of 0.01 K in stable air that rests on a hill, after 40 minutes against 5 minutes.
    /// Why:   the first pressure force made such disturbances grow without limit (check A12); every hour over a hill would end in false winds.
    /// ELI18: A small push makes small waves. The waves must not become larger, because nothing gives them energy.
    /// </summary>
    [TestMethod]
    [TestCategory("Air")]
    public void Step_SmallDisturbanceOverHill_DoesNotGrow()
    {
        // Arrange
        const double early = 300, late = 2400;

        // Act
        double[] size = AirChecks.Disturbance(AirChecks.StrongStable, 100, [early, late]);

        // Assert
        Assert.IsLessThan(2 * size[0], size[1]);
    }
}
