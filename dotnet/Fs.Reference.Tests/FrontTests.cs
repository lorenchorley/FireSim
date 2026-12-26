using Fs.Reference.Checks;
using Fs.Reference.Coupled;
using Fs.Reference.Fire;

namespace Fs.Reference.Tests;

/// <summary>Short forms of the checks F1 to F7 of DESIGN.md, and the parts they are made of.</summary>
[TestClass]
public class FrontTests
{
    /// <summary>
    /// What:  the burnt area of a circle that grows at a constant speed, 10 m cells, against pi r².
    /// Why:   a front that is too fast or too slow everywhere would look right in every picture.
    /// ELI18: The fire starts as a circle. It grows at the same speed on all sides. The burnt area must be the area of the larger circle.
    /// </summary>
    [TestMethod]
    [TestCategory("Fire front")]
    public void AdvanceTo_CircleConstantSpeed_AreaIsExact()
    {
        // Arrange
        const double mark = 0.001;

        // Act
        double error = FireChecks.Circle(10).Area;

        // Assert
        Assert.IsLessThan(mark, error);
    }

    /// <summary>
    /// What:  the arrival times of the growing circle with 10 m and 5 m cells: the error falls with an order of at least 2.5.
    /// Why:   a lost order makes the error estimate of the three levels wrong, and nothing else shows it.
    /// ELI18: The program finds the time when the fire arrives at each place. With smaller cells the times must become much better.
    /// </summary>
    [TestMethod]
    [TestCategory("Fire front")]
    public void AdvanceTo_CircleSmallerCells_ArrivalErrorFallsWithHighOrder()
    {
        // Arrange
        double coarse = FireChecks.Circle(10).Mean;

        // Act
        double fine = FireChecks.Circle(5).Mean;

        // Assert
        Assert.IsGreaterThanOrEqualTo(2.5, Math.Log2(coarse / fine));
    }

    /// <summary>
    /// What:  the burnt area of an ellipse on a slope of 20 degrees, 5 m cells, against the exact ellipse.
    /// Why:   an error in the projection of the slope would change every fire in hills by a few percent, without a sign.
    /// ELI18: Wind makes the fire long and narrow. The ground has a slope. The burnt area on the map must agree with the exact answer.
    /// </summary>
    [TestMethod]
    [TestCategory("Fire front")]
    public void AdvanceTo_EllipseOnSlope_AreaIsExact()
    {
        // Arrange
        const double mark = 0.005;

        // Act
        double error = FireChecks.SlopeEllipse(5).Area;

        // Assert
        Assert.IsLessThan(mark, error);
    }

    /// <summary>
    /// What:  the burnt area after the wind turned by 90 degrees half way, 5 m cells.
    /// Why:   the flank becomes the head after a wind change; a front that keeps the old shape would miss the most dangerous part of a fire.
    /// ELI18: The wind changes its direction. The long side of the fire becomes the front. The burnt area must agree with the exact answer.
    /// </summary>
    [TestMethod]
    [TestCategory("Fire front")]
    public void AdvanceTo_WindTurns_AreaIsExact()
    {
        // Arrange
        const double mark = 0.005;

        // Act
        double error = FireChecks.TurningWind(5).AreaError;

        // Assert
        Assert.IsLessThan(mark, error);
    }

    /// <summary>
    /// What:  the burnt area after two circles have merged, 5 m cells.
    /// Why:   a front that breaks where two fires meet would burn ground twice or leave holes.
    /// ELI18: Two fires grow and touch. They become one fire. The burnt area must agree with the exact answer.
    /// </summary>
    [TestMethod]
    [TestCategory("Fire front")]
    public void AdvanceTo_TwoFiresMerge_AreaIsExact()
    {
        // Arrange
        const double mark = 0.005;

        // Act
        double error = FireChecks.Merge(5).Area;

        // Assert
        Assert.IsLessThan(mark, error);
    }

    /// <summary>
    /// What:  the same run on 1 and on 6 threads gives the same bits.
    /// Why:   a result that changes with the computer cannot be used as a reference.
    /// ELI18: The program can use many processor threads. The answer must be the same with one thread and with six threads.
    /// </summary>
    [TestMethod]
    [TestCategory("Fire front")]
    public void AdvanceTo_OneAndSixThreads_SameBits()
    {
        // Arrange
        // Act
        var result = FireChecks.F7();

        // Assert
        Assert.IsTrue(result.Pass, result.ToString());
    }

    /// <summary>
    /// What:  ground without fuel, 40 m wide, stops the front: no cell beyond it is reached.
    /// Why:   a leak through a river or a road would let every fire pass barriers.
    /// ELI18: A strip of ground cannot burn. The fire must stop at the strip. The other side must not burn.
    /// </summary>
    [TestMethod]
    [TestCategory("Fire front")]
    public void AdvanceTo_StripWithoutFuel_OtherSideNotReached()
    {
        // Arrange
        var front = new FrontSolver(60, 40, 5, -150, -100);
        front.Ignite((x, y) => x + 60);
        var speeds = new SpeedFunction((x, y, t) => x > 0 && x < 40 ? Speed.None : Speed.Circle(1), true);

        // Act
        front.AdvanceTo(600, speeds);

        // Assert
        int reached = Enumerable.Range(0, 40).Count(j => double.IsFinite(front.Arrival(39, j)));
        Assert.AreEqual(0, reached);
    }

    /// <summary>
    /// What:  AdvanceTo ends exactly at the time asked for.
    /// Why:   the coupling with the air assumes that both parts are at the same time; a small gap would add up.
    /// ELI18: You ask the program to go to a time. It must stop at that time, not before and not after.
    /// </summary>
    [TestMethod]
    [TestCategory("Fire front")]
    public void AdvanceTo_AnyTime_EndsAtThatTime()
    {
        // Arrange
        var front = new FrontSolver(60, 60, 5, -150, -150);
        front.Ignite((x, y) => Math.Sqrt(x * x + y * y) - 30);

        // Act
        front.AdvanceTo(37.3, new SpeedFunction((x, y, t) => Speed.Circle(1), true));

        // Assert
        Assert.AreEqual(37.3, front.Time, 1e-9);
    }

    /// <summary>
    /// What:  the speed along the head, flank and back of an ellipse on flat ground.
    /// Why:   the five stored numbers are not the speeds themselves; a swapped sign would exchange head and back.
    /// ELI18: The fire is fast in front, slower at the side and slowest behind. The program must give back these three speeds.
    /// </summary>
    [TestMethod]
    [TestCategory("Fire front")]
    [DataRow(1.0, 0.0, 1.0)]
    [DataRow(-1.0, 0.0, 0.2)]
    [DataRow(0.0, 1.0, 0.3)]
    [DataRow(0.0, -1.0, 0.3)]
    public void Along_HeadBackAndFlank_GivesTheRates(double px, double py, double expected)
    {
        // Arrange
        var speed = Speed.Ellipse(head: 1, flank: 0.3, back: 0.2, ex: 1, ey: 0);

        // Act
        double along = speed.Along(px, py);

        // Assert
        Assert.AreEqual(expected, along, 1e-12);
    }

    /// <summary>
    /// What:  a circle on a slope of 30 degrees: uphill the speed on the map is the ground speed times cos 30°.
    /// Why:   without the projection every fire on a slope would be too fast on the map.
    /// ELI18: A fire goes up a hill. On the map it moves a shorter distance than on the ground.
    /// </summary>
    [TestMethod]
    [TestCategory("Fire front")]
    public void Ellipse_UphillOnSlope_MapSpeedIsShortenedByCosine()
    {
        // Arrange
        double slope = Math.Tan(Math.PI / 6);

        // Act
        double along = Speed.Ellipse(1, 1, 1, 1, 0, slope, 0).Along(1, 0);

        // Assert
        Assert.AreEqual(Math.Cos(Math.PI / 6), along, 1e-12);
    }

    /// <summary>
    /// What:  the arrival at the centres of blocks of 4 cells, for a circle that grows at 1 m/s, close to its start and far from it.
    /// Why:   the levels of detail are compared at these places; a mean of the cells beside them gave errors of 25 s next to the first burning area.
    /// ELI18: The fire grows as a circle. The time at a place is its distance from the circle, divided by the speed. The recorded times must agree with this.
    /// </summary>
    [TestMethod]
    [TestCategory("Fire front")]
    public void BlockArrival_CircleConstantSpeed_IsDistanceOverSpeed()
    {
        // Arrange
        const double cell = 2.5, radius = 60, centre = 200;
        static double Distance(double x, double y) => Math.Sqrt((x - centre) * (x - centre) + (y - centre) * (y - centre)) - radius;
        var front = new FrontSolver(160, 160, cell, 0, 0, new FrontOptions { Block = 4 });
        front.Ignite(Distance);

        // Act
        front.AdvanceTo(60, new SpeedFunction((_, _, _) => Speed.Circle(1), true));

        // Assert
        double most = 0;
        for (int j = 0; j < 40; j++)
            for (int i = 0; i < 40; i++)
            {
                double exact = Math.Max(0, Distance((i + 0.5) * 4 * cell, (j + 0.5) * 4 * cell));
                if (exact < 59) most = Math.Max(most, Math.Abs(front.BlockArrival(i, j) - exact));
            }
        Assert.IsLessThan(0.02, most);
    }

    /// <summary>
    /// What:  whether every block centre well behind a front with a slow back has a time of arrival.
    /// Why:   when the distance is made again, the value between cells can go through 0 without a step; such places had no time, and sizes were then read too small.
    /// ELI18: The fire goes over a place. The program must write the time for that place. It must not forget a place.
    /// </summary>
    [TestMethod]
    [TestCategory("Fire front")]
    public void BlockArrival_FrontWithSlowBackHasPassed_IsKnownEverywhere()
    {
        // Arrange
        const double cell = 5, end = 1200; const int n = 120; var fuel = Cases.Heath(8);
        var front = new FrontSolver(n, n, cell, 0, 0, new FrontOptions { Block = 2 });
        front.Ignite((x, y) => Math.Sqrt((x - 250) * (x - 250) + (y - 260) * (y - 260)) - 60);

        // Act
        front.AdvanceTo(end, new SpeedFunction((_, _, _) => FireModel.SpeedOf(fuel, 1.7, 1.05, 0, 0, false), true));

        // Assert
        int burnt = 0, missed = 0;
        for (int j = 1; j < n - 1; j += 2)
            for (int i = 1; i < n - 1; i += 2)
            {
                if (!(Math.Max(Math.Max(front.Arrival(i - 1, j - 1), front.Arrival(i, j - 1)), Math.Max(front.Arrival(i - 1, j), front.Arrival(i, j))) < end)) continue;
                burnt++; if (double.IsInfinity(front.BlockArrival(i / 2, j / 2)) && front.Phi(i, j) < -cell) missed++;
            }
        Assert.AreEqual(0, missed, $"of {burnt}");
    }
}
