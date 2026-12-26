// The section averaged along the front against fields whose mean is known exactly.
using Fs.App.Analysis;

namespace Fs.App.Tests;

[TestClass]
public sealed class FrontSectionTests
{
    private const double Now = 600;

    /// <summary>A straight front that runs to the given direction at 1 m/s; it stands 0 m from the middle at <see cref="Now"/>.</summary>
    private static FireField Straight(double towards)
    {
        var (e, n) = (Math.Sin(towards * Math.PI / 180), Math.Cos(towards * Math.PI / 180));
        return Made.Fire((x, y) => x * e + y * n + Now is >= 0 and var t ? t : 0, Now, towards);
    }

    private static float At(FrontSection s, float[] field, double distance, double height)
    {
        var i = Array.FindIndex(s.Distance, d => Math.Abs(d - distance) < 0.1);
        var k = Array.FindIndex(s.Height, h => Math.Abs(h - height) < 0.1);
        return field[k * s.Distance.Length + i];
    }

    /// <summary>
    /// What:  the mean of a wind that grows evenly with the distance from the front and with the height, for fronts in four directions.
    /// Why:   the section would be turned, shifted or upside down, and still look like air.
    /// ELI18: The wind is a simple rule here, so the right answer is known. The program must find it for each direction of the fire.
    /// </summary>
    [TestMethod]
    [TestCategory("Air views")]
    [DataRow(0.0)]
    [DataRow(90.0)]
    [DataRow(141.0)]
    [DataRow(270.0)]
    public void Of_WindThatGrowsEvenly_GivesTheExactMean(double towards)
    {
        // Arrange
        var (e, n) = (Math.Sin(towards * Math.PI / 180), Math.Cos(towards * Math.PI / 180));
        var air = Made.Air((x, y, z) =>
        {
            var ahead = x * e + y * n;
            var along = 3 + 0.004 * ahead + 0.002 * z;
            return (along * e, along * n, 0.001 * ahead);
        });

        // Act
        var s = FrontSection.Of(Straight(towards), air, Now)!;

        // Assert
        var edge = At(s, s.Up, 0, 210) / 0.001; // the edge of the burnt cells, a part of a 30 m cell from the middle
        Assert.IsLessThan(35, Math.Abs(edge));
        Assert.AreEqual(3 + 0.004 * (edge + 500) + 0.002 * 210, At(s, s.Across, 500, 210), 1e-3);
    }

    /// <summary>
    /// What:  rising and sinking air that alternates along the front and is zero in the mean.
    /// Why:   one eddy would be shown as if the air rose along the whole front.
    /// ELI18: Along the fire the air goes up, down, up, down by the same amount. The mean must be zero.
    /// </summary>
    [TestMethod]
    [TestCategory("Air views")]
    public void Of_AirThatAlternatesAlongTheFront_AveragesToZero()
    {
        // Arrange
        var air = Made.Air((_, y, _) => (5, 0, Math.Abs(Math.Floor(y / 100)) % 2 == 0 ? 2 : -2)); // cells 100 m wide: a period of 200 m

        // Act
        var s = FrontSection.Of(Straight(90), air, Now, new FrontSectionOptions { WidthM = 375 })!; // 16 lines, two whole periods

        // Assert
        Assert.AreEqual(0, At(s, s.Up, 0, 210), 1e-4);
    }

    /// <summary>
    /// What:  a front that lies at an angle to its own direction, with rising air exactly above the edge.
    /// Why:   the rising air of a curved front would be smeared over its whole depth and look weak.
    /// ELI18: The edge of the fire is not a straight line across. The mean must follow the edge.
    /// </summary>
    [TestMethod]
    [TestCategory("Air views")]
    public void Of_ObliqueFront_FollowsTheEdge()
    {
        // Arrange
        var fire = Made.Fire((x, y) => Math.Max(0, x - 0.5 * y + Now), Now);
        var air = Made.Air((x, y, _) => (5, 0, 0.001 * (x - 0.5 * y)));

        // Act
        var s = FrontSection.Of(fire, air, Now)!;

        // Assert
        Assert.AreEqual(0.001 * 300, At(s, s.Up, 300, 210) - At(s, s.Up, 0, 210), 1e-4);
    }

    /// <summary>
    /// What:  a wind that depends only on the height above the ground, over a hill side.
    /// Why:   on a slope the section would mix air near the ground with air high above it.
    /// ELI18: Height is counted from the ground, also on a hill.
    /// </summary>
    [TestMethod]
    [TestCategory("Air views")]
    public void Of_SlopingGround_AveragesAtTheSameHeightAboveTheGround()
    {
        // Arrange
        var air = Made.Air((_, _, z) => (2 + 0.01 * z, 0, 0), (x, y) => 300 + 0.1 * x + 0.05 * y);

        // Act
        var s = FrontSection.Of(Straight(90), air, Now)!;

        // Assert
        Assert.AreEqual(2 + 0.01 * 210, At(s, s.Across, -500, 210), 1e-3);
    }

    /// <summary>
    /// What:  the sum of the change of the wind at each height.
    /// Why:   the picture of the slow turning over would still hold a part of the main wind.
    /// ELI18: The program takes the mean wind away. What is left must be zero in the mean.
    /// </summary>
    [TestMethod]
    [TestCategory("Air views")]
    public void Of_AnyWind_ChangeIsZeroInTheMeanAtEachHeight()
    {
        // Arrange
        var air = Made.Air((x, y, z) => (8 + 3 * Math.Sin(x / 300) + 0.01 * z, Math.Cos(y / 200), Math.Sin((x + z) / 250)));

        // Act
        var s = FrontSection.Of(Straight(90), air, Now)!;

        // Assert
        var worst = Enumerable.Range(0, s.Height.Length).Max(k => Math.Abs(s.Change.Skip(k * s.Distance.Length).Take(s.Distance.Length).Sum(v => (double)v)));
        Assert.IsLessThan(1e-3, worst);
    }

    /// <summary>
    /// What:  the two numbers for air drawn in at the ground, with wind towards the front on both sides below a wind of 6 m/s.
    /// Why:   the numbers could have the wrong sign, and the text would say that the fire blows air away.
    /// ELI18: On both sides the air goes to the fire. Both numbers must be plus.
    /// </summary>
    [TestMethod]
    [TestCategory("Air views")]
    public void Of_AirThatRunsToTheFront_GivesPositiveDrawnIn()
    {
        // Arrange
        var air = Made.Air((x, _, _) => (6 - 2 * Math.Clamp(x / 100, -1, 1), 0, 0));

        // Act
        var s = FrontSection.Of(Straight(90), air, Now)!;

        // Assert
        Assert.AreEqual((2.0, 2.0), (Math.Round(s.DrawnInAhead, 1), Math.Round(s.DrawnInBehind, 1)));
    }

    /// <summary>
    /// What:  the place of the strongest rising air, which is put 200 m ahead of the front and 250 m up.
    /// Why:   the text under the picture would send the reader to the wrong place.
    /// ELI18: The program says where the air rises most. The place is known here, so it can be checked.
    /// </summary>
    [TestMethod]
    [TestCategory("Air views")]
    public void Of_OneColumnOfRisingAir_SaysWhereItIs()
    {
        // Arrange
        var air = Made.Air((x, _, z) => (5, 0, 6 * Math.Max(0, 1 - Math.Abs(x - 200) / 200) * Math.Max(0, 1 - Math.Abs(z - 250) / 300)));

        // Act
        var s = FrontSection.Of(Straight(90), air, Now)!;

        // Assert
        Assert.AreEqual((200.0, 250.0), (s.Rising.DistanceM, s.Rising.HeightM));
    }

    /// <summary>
    /// What:  the part of the section that lies outside the calculated air.
    /// Why:   the edge of the model would be repeated and shown as calculated air.
    /// ELI18: Outside the calculated box nothing is known. The picture must stay empty there.
    /// </summary>
    [TestMethod]
    [TestCategory("Air views")]
    public void Of_ReachBeyondTheModel_LeavesItEmpty()
    {
        // Arrange
        var air = Made.Air((_, _, _) => (5, 0, 0), extent: 1000);

        // Act
        var s = FrontSection.Of(Straight(90), air, Now)!;

        // Assert
        Assert.IsTrue(float.IsNaN(At(s, s.Up, 800, 210)));
    }

    /// <summary>
    /// What:  a snapshot in which no fire spreads any more.
    /// Why:   a section of an old front would be shown as the air of a fire that burns.
    /// ELI18: No moving fire means no section.
    /// </summary>
    [TestMethod]
    [TestCategory("Air views")]
    public void Of_FireThatHasStopped_GivesNothing()
    {
        // Arrange
        var fire = Made.Fire((x, _) => x < 0 ? 0 : double.PositiveInfinity, Now);

        // Act
        var s = FrontSection.Of(fire, Made.Air((_, _, _) => (5, 0, 0)), Now);

        // Assert
        Assert.IsNull(s);
    }
}
