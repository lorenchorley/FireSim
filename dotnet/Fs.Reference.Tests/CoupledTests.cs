using Fs.Reference.Checks;
using Fs.Reference.Coupled;
using Fs.Reference.Fire;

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
        LevelResult Level(int n) => new(new Level(n, 200, 16, 60, 20, 4), 2, 2, 20, arrival, [new(60, 1, 2, 3, 0, 0, 0, 0, 0)], [0], [0], 0, false, 1, 1, 1);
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

    /// <summary>
    /// What:  area, head and width that are read from a map of arrival times with cells of 5 m and of 30 m, for a circle that grows at 0.5 m/s.
    /// Why:   both programs are measured with this; an error in it would look like an error of the application, whose cells are 30 m.
    /// ELI18: The fire is a circle that grows. We know its size at each time. The size that we read from the map must be the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Coupled run")]
    [DataRow(5.0)]
    [DataRow(30.0)]
    public void Shape_GrowingCircle_IsTheCircle(double cell)
    {
        // Arrange
        const double radius = 60, speed = 0.5, time = 120, exact = radius + speed * time;
        int n = (int)(600 / cell);
        var arrival = Enumerable.Range(0, n * n).Select(k => Math.Max(0, (Math.Sqrt(Math.Pow((k % n + 0.5) * cell - 300, 2) + Math.Pow((k / n + 0.5) * cell - 300, 2)) - radius) / speed)).ToArray();

        // Act
        var s = new ArrivalMap(arrival, n, n, cell, cell / 2 - 300, cell / 2 - 300, radius).Shape(time);

        // Assert
        Assert.AreEqual(0, Math.Max(Math.Abs(s.Head / exact - 1), Math.Max(Math.Abs(s.Width / 2 / exact - 1), Math.Abs(s.Hectares * 10_000 / (Math.PI * exact * exact) - 1))), 0.02);
    }

    /// <summary>
    /// What:  the mean wind towards the middle, read from a map where the air flows in with 0.01 m/s for each metre of distance.
    /// Why:   the wind of the fire in both programs is judged with this number; a wrong sign or a wrong place would look like a fault of the application.
    /// ELI18: The air moves to the middle from all sides. We know how fast at each distance. The reading must give this speed.
    /// </summary>
    [TestMethod]
    [TestCategory("Coupled run")]
    public void Ring_AirFlowsInEvenly_IsTheSpeedAtThatDistance()
    {
        // Arrange
        const int n = 40; const double cell = 25, rate = 0.01, distance = 300;
        double Place(int i) => (i + 0.5) * cell - 500;
        var u = Enumerable.Range(0, n * n).Select(k => -rate * Place(k % n)).ToArray();
        var v = Enumerable.Range(0, n * n).Select(k => -rate * Place(k / n)).ToArray();

        // Act
        double all = new WindMap(u, v, n, n, cell, Place(0), Place(0)).Ring(distance).All;

        // Assert
        Assert.AreEqual(rate * distance, all, 1e-9);
    }

    /// <summary>
    /// What:  whether the size can be read when the cells just outside the front have not burnt when the run ends.
    /// Why:   the size was then read too small without any sign of it, and the first comparison with the application was wrong by some per cent.
    /// ELI18: The run stops too early. The cells beside the fire have no time. The program must say that it cannot read the size.
    /// </summary>
    [TestMethod]
    [TestCategory("Coupled run")]
    public void Whole_RunEndsAtTheTimeOfTheSize_IsFalse()
    {
        // Arrange
        const int n = 60; const double cell = 10, radius = 60, speed = 0.1, time = 120;
        var arrival = Enumerable.Range(0, n * n).Select(k => Math.Max(0, (Math.Sqrt(Math.Pow((k % n + 0.5) * cell - 300, 2) + Math.Pow((k / n + 0.5) * cell - 300, 2)) - radius) / speed))
            .Select(t => t <= time ? t : double.NaN).ToArray();

        // Act
        bool whole = new ArrivalMap(arrival, n, n, cell, cell / 2 - 300, cell / 2 - 300, radius).Whole(time);

        // Assert
        Assert.IsFalse(whole);
    }

    /// <summary>
    /// What:  the arrival times behind a fire whose head has left the lattice, against those of a lattice twice as long.
    /// Why:   sizes are read after the front went on alone, and the head is then often outside; a wrong time behind the fire would change every size without a sign.
    /// ELI18: The front of the fire goes out of the map. The back of the fire is still on the map. The times at the back must not change.
    /// </summary>
    [TestMethod]
    [TestCategory("Coupled run")]
    public void Arrival_HeadHasLeftTheLattice_IsTheSameBehindTheFire()
    {
        // Arrange
        const double cell = 5, end = 1000; var fuel = Cases.Grass(8);
        var wind = new SpeedFunction((_, _, _) => FireModel.SpeedOf(fuel, 4, 0, 0, 0, false), true);
        FrontSolver Front(int nx) { var f = new FrontSolver(nx, 120, cell); f.Ignite((x, y) => Math.Sqrt((x - 150) * (x - 150) + (y - 300) * (y - 300)) - 60); return f; }
        var narrow = Front(120); var wide = Front(240);

        // Act
        narrow.AdvanceTo(end, wind); wide.AdvanceTo(end, wind);

        // Assert
        double most = 0;
        for (int j = 50; j < 70; j++) for (int i = 0; i < 20; i++) if (double.IsFinite(wide.Arrival(i, j))) most = Math.Max(most, Math.Abs(wide.Arrival(i, j) - narrow.Arrival(i, j)));
        Assert.IsTrue(narrow.ReachedEdge && !wide.ReachedEdge && most < 0.5, $"edge {narrow.ReachedEdge} {wide.ReachedEdge}, largest difference {most} s");
    }
}
