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
    /// What:  the arrival at a corner between cells when some cells near it burnt from the start.
    /// Why:   a mean with their zeros gave errors of 25 s, which looked like an error of the front.
    /// ELI18: Some ground burns at time 0. The fire then goes out from it. The program must read the time near this ground from the later cells only.
    /// </summary>
    [TestMethod]
    [TestCategory("Coupled run")]
    public void Corner_NextToFirstBurningArea_IsOnTheSurfaceOfTheLaterCells()
    {
        // Arrange
        static double Time(double x, double y) => 40 * x + 3 * y + 2 * x * x;
        static double Cells(int i, int j) => i < 4 ? 0 : Time(i - 4 + 0.75, j + 0.5);

        // Act
        double arrival = Arrivals.Corner((i, j) => i == 4 && j == 4 ? 0 : Cells(Math.Max(i, 4), j), 10, 10, 5, 5);

        // Assert
        Assert.AreEqual(Time(1.25, 5), arrival, 1e-9);
    }
}
