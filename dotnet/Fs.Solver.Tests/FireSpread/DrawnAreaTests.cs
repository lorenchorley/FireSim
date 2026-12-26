// The size of a drawn area when it is lit (LevelSetSpreadParams.AreaAsDrawn).
using Fs.Solver.Core;
using Fs.Solver.Fire;
using Fs.Solver.Fire.Spread;
using Fs.Solver.Terrain;

namespace Fs.Solver.Tests.FireSpread;

[TestClass]
public sealed class DrawnAreaTests
{
    private const double H = 30;

    private static Scenario Flat(bool asDrawn, Func<double, double, int, FuelType?>? other = null)
    {
        var terrain = SpreadKit.SyntheticTerrain(900, H, (_, _) => 500);
        return SpreadKit.Make(terrain, SpreadKit.UniformFuel(terrain.Grid, FuelType.Grassland, other), new Air(WindKmh: 15), p => p.LevelSet.AreaAsDrawn = asDrawn);
    }

    private static (double X, double Y)[] Circle(double x, double y, double r) =>
        [.. Enumerable.Range(0, 64).Select(q => (x + r * Math.Cos(q * Math.PI / 32), y + r * Math.Sin(q * Math.PI / 32)))];

    private static void Light(Scenario s, IgnitionKind kind, (double X, double Y)[] points, double? radius = null) =>
        s.Model.Ignite(new Ignition { Id = "a", Kind = kind, Points = points, Time = 0, Radius = radius, Origin = IgnitionOrigin.Observed });

    private static int Lit(Scenario s) => s.Model.Field.ArrivalTime.Count(float.IsFinite);

    /// <summary>The front along the row through (x, y), in metres east of x.</summary>
    private static double EdgeEast(Scenario s, double x, double y)
    {
        double[] phi = s.Model.LevelSet.Phi;
        int k = s.Cell(x, y);
        int a = k;
        while (!(phi[a] > 0)) a++;
        double inside = s.G.X0 + (a - 1) % s.G.Nx * H;
        return inside + H * phi[a - 1] / (phi[a - 1] - phi[a]) - x;
    }

    /// <summary>A cell centre near the middle of the map.</summary>
    private static (double X, double Y) Centre(Scenario s) => (s.G.X0 + s.G.Nx / 2 * H, s.G.Y0 + s.G.Ny / 2 * H);

    /// <summary>
    /// What:  the radius at which a drawn circle of 60 m starts, without and with the option.
    /// Why:   a small drawn fire would start larger than drawn, and nobody would see why.
    /// ELI18: We draw a circle of 60 m. With the option the fire starts with 60 m. Without it the fire starts with 82.5 m.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(false, 82.5)]
    [DataRow(true, 60.0)]
    public void Ignite_DrawnCircle_StartsWithTheRadius(bool asDrawn, double radius)
    {
        // Arrange
        Scenario s = Flat(asDrawn);
        var (x, y) = Centre(s);

        // Act
        Light(s, IgnitionKind.Area, Circle(x, y, 60));

        // Assert
        Assert.AreEqual(radius, EdgeEast(s, x, y), 0.2);
    }

    /// <summary>
    /// What:  the start of a drawn circle of 60 m that has its own radius of 15 m, with the option.
    /// Why:   an area that asks for a margin would lose it.
    /// ELI18: The drawing says: add 15 m. The fire starts with 75 m.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Ignite_DrawnCircleWithItsOwnRadius_AddsOnlyThatRadius()
    {
        // Arrange
        Scenario s = Flat(true);
        var (x, y) = Centre(s);

        // Act
        Light(s, IgnitionKind.Area, Circle(x, y, 60), 15);

        // Assert
        Assert.AreEqual(75, EdgeEast(s, x, y), 0.2);
    }

    /// <summary>
    /// What:  the number of cells lit by a drawn square of 4 m, at several places inside a cell, with the option.
    /// Why:   a small drawn fire between the cell centres would light nothing, and the run would show no fire.
    /// ELI18: The drawing is smaller than one square of the map. At least one square burns.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(0.0, 0.0, 1)]
    [DataRow(9.0, 4.0, 1)]
    [DataRow(15.0, 0.0, 2)]
    [DataRow(15.0, 15.0, 4)]
    public void Ignite_AreaSmallerThanACell_LightsTheNearestCells(double dx, double dy, int cells)
    {
        // Arrange
        Scenario s = Flat(true);
        var (x, y) = Centre(s);

        // Act
        Light(s, IgnitionKind.Area, [(x + dx - 2, y + dy - 2), (x + dx + 2, y + dy - 2), (x + dx + 2, y + dy + 2), (x + dx - 2, y + dy + 2)]);

        // Assert
        Assert.AreEqual(cells, Lit(s));
    }

    /// <summary>
    /// What:  the cells burnt 10 minutes after a very small area was lit between the cell centres, with the option.
    /// Why:   a fire that starts with its edge exactly on a cell centre could stay there and never move.
    /// ELI18: The smallest fire must also grow.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Step_AreaSmallerThanACell_Spreads()
    {
        // Arrange
        Scenario s = Flat(true);
        var (x, y) = Centre(s);
        Light(s, IgnitionKind.Area, [(x + 7, y + 7), (x + 11, y + 7), (x + 11, y + 11), (x + 7, y + 11)]);
        int before = Lit(s);

        // Act
        SpreadKit.Run(s, 600);

        // Assert
        Assert.IsGreaterThan(before + 5, Lit(s));
    }

    /// <summary>
    /// What:  a very small area on a cell of water, with the option.
    /// Why:   the fire would not start, although the ground beside it can burn.
    /// ELI18: The drawing is on a small pond. The nearest square with grass burns.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Ignite_SmallAreaOnACellThatCannotBurn_LightsTheNearestOneThatCan()
    {
        // Arrange
        var (cx, cy) = Centre(Flat(true));
        Scenario s = Flat(true, (x, y, _) => Math.Abs(x - cx) < 1 && Math.Abs(y - cy) < 1 ? FuelType.Water : null);

        // Act
        Light(s, IgnitionKind.Area, [(cx + 8, cy - 2), (cx + 12, cy - 2), (cx + 12, cy + 2), (cx + 8, cy + 2)]);

        // Assert
        Assert.IsTrue(float.IsFinite(s.Model.Field.ArrivalTime[s.Cell(cx + H, cy)]));
    }

    /// <summary>
    /// What:  the state just after a point or a line is lit, without and with the option.
    /// Why:   the option would change fires that it is not made for.
    /// ELI18: The option is only for drawn areas. Points and lines stay the same.
    /// </summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    [DataRow(IgnitionKind.Point)]
    [DataRow(IgnitionKind.Line)]
    public void Ignite_PointOrLineWithTheOption_StaysTheSame(IgnitionKind kind)
    {
        // Arrange
        Scenario off = Flat(false), on = Flat(true);
        var (x, y) = Centre(off);
        (double X, double Y)[] points = kind == IgnitionKind.Point ? [(x + 4, y + 9)] : [(x - 50, y + 9), (x + 70, y + 20)];

        // Act
        Light(off, kind, points);
        Light(on, kind, points);

        // Assert
        CollectionAssert.AreEqual(off.Model.LevelSet.Phi, on.Model.LevelSet.Phi);
    }
}
