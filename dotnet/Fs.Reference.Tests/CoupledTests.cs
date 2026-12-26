using Fs.Reference.Checks;
using Fs.Reference.Coupled;

namespace Fs.Reference.Tests;

/// <summary>The parts of the coupled run and of its result (DESIGN.md sections 4 to 7).</summary>
[TestClass]
public class CoupledTests
{
    /// <summary>
    /// What:  the error estimate for three values that follow 5 + h² exactly.
    /// Why:   every published error of the reference comes from this formula.
    /// ELI18: The values come closer to 5 at a known speed. The estimate must find that speed.
    /// </summary>
    [TestMethod]
    [TestCategory("Coupled run")]
    public void Of_SecondOrderValues_OrderIsTwo()
    {
        // Arrange
        const double exact = 5;

        // Act
        var r = Refined.Of(exact + 16, exact + 4, exact + 1);

        // Assert
        Assert.AreEqual(2, r.Order, 1e-12);
    }

    /// <summary>
    /// What:  the error estimate for three values that go up and then down.
    /// Why:   an order made from such values would promise an accuracy that nobody measured.
    /// ELI18: The values do not come closer evenly. The program must then give their full spread as the error.
    /// </summary>
    [TestMethod]
    [TestCategory("Coupled run")]
    public void Of_ValuesGoUpAndDown_ErrorIsTheSpread()
    {
        // Arrange
        const double low = 1, high = 3;

        // Act
        var r = Refined.Of(low, high, 2);

        // Assert
        Assert.AreEqual(high - low, r.Error);
    }

    /// <summary>
    /// What:  check C5: a run that is stopped, saved, loaded and continued.
    /// Why:   long runs are done in pieces; a small difference at each restart would never be seen.
    /// ELI18: One run goes on without a stop. One run stops two times. Both must give the same numbers, to the last bit.
    /// </summary>
    [TestMethod]
    [TestCategory("Coupled run")]
    public void Load_StoppedRun_ContinuesWithTheSameBits()
    {
        // Arrange
        const string check = "stop, save, load, go on";

        // Act
        var result = CoupledChecks.C5();

        // Assert
        Assert.IsTrue(result.Measures[0].Pass, $"{check}: {result.Measures[0].Value} values differ");
    }

    /// <summary>
    /// What:  the arrival raster after writing and reading a result file.
    /// Why:   a cell that the fire did not reach could come back as reached at 0 s.
    /// ELI18: The program writes a result to a file and reads it. All arrival times must be the same, also the empty ones.
    /// </summary>
    [TestMethod]
    [TestCategory("Coupled run")]
    public void Read_WrittenResult_ArrivalIsTheSame()
    {
        // Arrange
        double[] arrival = [0, 12.5, double.NaN, 1.0 / 3];
        LevelResult Level(int n) => new(new Level(n, 200, 16, 60, 20, 4), 2, 2, 20, arrival, [new(60, 1, 2, 3)], [0], [0], 0, false, 1, 1, 1);
        var written = Series.Combine(Cases.GrassFire(false), [Level(1), Level(2), Level(3)]);
        string file = Path.GetTempFileName();

        // Act
        double[] read;
        try { written.Write(file); read = SeriesResult.Read(file).ArrivalS; } finally { File.Delete(file); }

        // Assert
        CollectionAssert.AreEqual(arrival, read);
    }

    /// <summary>
    /// What:  the wind read at a height between two levels, and below the lowest one, when the wind follows the logarithm of the height.
    /// Why:   a straight line between the levels gave 2.4 % too little wind on the first grid and 0.2 % on the third, so the levels of detail did not agree.
    /// ELI18: The wind grows with the height by a known rule. The program must read the correct wind between two levels.
    /// </summary>
    [TestMethod]
    [TestCategory("Coupled run")]
    [DataRow(50.0)]
    [DataRow(10.0)]
    public void WindAt_LogarithmicWind_IsExact(double height)
    {
        // Arrange
        var c = Cases.GrassFire(false);
        var air = new AirBoxes(c, Cases.FirstLevel, new AirGround(c), 100, 1);
        var u = new double[air.Inner.G.Nx * air.Inner.G.Ny]; var v = new double[u.Length];

        // Act
        air.WindAt(height, u, v);

        // Assert
        Assert.AreEqual(c.Wind(height).Item1, u[u.Length / 2], 1e-9);
    }
}
