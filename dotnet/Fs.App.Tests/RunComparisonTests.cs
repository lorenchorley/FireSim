// The difference of two runs against fires whose difference is known exactly.
using Fs.App.Analysis;

namespace Fs.App.Tests;

[TestClass]
public sealed class RunComparisonTests
{
    private static ComparedRun Run(Func<double, double, double> arrival, double end = 3600, double cell = 30, AtmosphereView? air = null, string name = "run") =>
        new(name, Made.Fire(arrival, end, cell: cell), end, air);

    private static double Disc(double x, double y, double metresPerSecond) => Math.Sqrt(x * x + y * y) / metresPerSecond;

    /// <summary>
    /// What:  a run that is two minutes later everywhere.
    /// Why:   the sign or the unit of the difference could be wrong on the map and in the table.
    /// ELI18: Run B is two minutes later at each place. The program must say plus two minutes.
    /// </summary>
    [TestMethod]
    [TestCategory("Comparison")]
    public void Compare_RunTwoMinutesLater_GivesTwoMinutes()
    {
        // Arrange
        var a = Run((x, y) => Disc(x, y, 0.5));
        var b = Run((x, y) => Disc(x, y, 0.5) + 120);

        // Act
        var d = RunComparison.Compare(a, b);

        // Assert
        Assert.AreEqual((120.0, 120.0), (Math.Round(d.Arrival!.MedianS, 3), Math.Round(d.Arrival.MeanS, 3)));
    }

    /// <summary>
    /// What:  the same even fire on cells of 20 m and of 30 m.
    /// Why:   the cell size alone would be shown as a difference between the two runs.
    /// ELI18: The same fire is written on small squares and on large squares. The times must be equal.
    /// </summary>
    [TestMethod]
    [TestCategory("Comparison")]
    public void Compare_SameFireOnOtherCells_GivesNoTimeDifferenceInside()
    {
        // Arrange
        static double Plane(double x, double y) => (x + 1500) / 0.5;
        var a = Run(Plane, cell: 30);
        var b = Run(Plane, cell: 20);

        // Act
        var d = RunComparison.Compare(a, b);

        // Assert
        var inside = d.ArrivalS.Where((v, k) => float.IsFinite(v) && k % d.Grid.Nx is > 1 && d.Grid.X0 + k % d.Grid.Nx * 20 < 200);
        Assert.IsLessThan(0.01f, inside.Max(Math.Abs));
    }

    /// <summary>
    /// What:  areas of two fires with straight edges that cut the cells of 20 m and 30 m differently.
    /// Why:   counting cells of one grid would give areas that do not add up between the map, the table and each run.
    /// ELI18: The burnt areas are known here. The program must find them, with squares of different size.
    /// </summary>
    [TestMethod]
    [TestCategory("Comparison")]
    public void Compare_OtherCells_GivesExactAreas()
    {
        // Arrange
        var a = Run((x, _) => x < 0 ? 0 : double.PositiveInfinity, cell: 30); // 1500 m by 3000 m
        var b = Run((_, y) => y < -500 ? 0 : double.PositiveInfinity, cell: 20); // 3000 m by 1000 m

        // Act
        var d = RunComparison.Compare(a, b);

        // Assert
        Assert.AreEqual((450.0, 300.0, 150.0), (Math.Round(d.AreaAHa, 6), Math.Round(d.AreaBHa, 6), Math.Round(d.BothHa, 6)));
    }

    /// <summary>
    /// What:  cells that burnt in one run only.
    /// Why:   they would get a time difference that does not exist, and pull the mean.
    /// ELI18: Ground that burned in one run only has no time difference. The program must say "only in A" and give no number.
    /// </summary>
    [TestMethod]
    [TestCategory("Comparison")]
    public void Compare_GroundBurntInOneRunOnly_HasNoNumber()
    {
        // Arrange
        var a = Run((x, y) => Disc(x, y, 0.3));
        var b = Run((x, y) => Disc(x, y, 0.2));

        // Act
        var d = RunComparison.Compare(a, b);

        // Assert
        var onlyA = Enumerable.Range(0, d.Verdict.Length).Where(k => d.Verdict[k] == (byte)CellVerdict.OnlyA).ToList();
        Assert.IsTrue(onlyA.Count > 0 && onlyA.All(k => float.IsNaN(d.ArrivalS[k])));
    }

    /// <summary>
    /// What:  a run of one hour against the same fire followed for half an hour.
    /// Why:   the longer run would look like the larger fire.
    /// ELI18: One film is longer. The program must compare only the time that both films have.
    /// </summary>
    [TestMethod]
    [TestCategory("Comparison")]
    public void Compare_RunsOfDifferentLength_StopsAtTheShorterEnd()
    {
        // Arrange
        var a = Run((x, y) => Disc(x, y, 0.3), end: 3600);
        var b = Run((x, y) => Disc(x, y, 0.3) is var t && t <= 1800 ? t : double.PositiveInfinity, end: 1800);

        // Act
        var d = RunComparison.Compare(a, b);

        // Assert
        Assert.AreEqual((1800.0, 1.0), (d.Time, d.Shared));
    }

    /// <summary>
    /// What:  the comparison the other way round.
    /// Why:   the table would depend on which run was chosen first.
    /// ELI18: If you change A and B, plus becomes minus, and the size stays the same.
    /// </summary>
    [TestMethod]
    [TestCategory("Comparison")]
    public void Compare_RunsSwapped_TurnsTheSign()
    {
        // Arrange
        var a = Run((x, y) => Disc(x, y, 0.3), cell: 20);
        var b = Run((x, y) => Disc(x - 100, y, 0.25), cell: 30);

        // Act
        var (d, r) = (RunComparison.Compare(a, b), RunComparison.Compare(b, a));

        // Assert
        Assert.AreEqual((d.Arrival!.MedianS, d.OnlyAHa, d.OnlyBHa), (-r.Arrival!.MedianS, r.OnlyBHa, r.OnlyAHa));
    }

    /// <summary>
    /// What:  a run whose ground covers only a part of the other.
    /// Why:   ground outside the smaller run would count as "not burnt there".
    /// ELI18: The small map says nothing about the ground outside it.
    /// </summary>
    [TestMethod]
    [TestCategory("Comparison")]
    public void Compare_SmallerGround_LeavesTheRestOut()
    {
        // Arrange
        var a = Run((_, _) => 0);
        var b = new ComparedRun("small", Made.Fire((_, _) => 0, 3600, extent: 1500), 3600);

        // Act
        var d = RunComparison.Compare(a, b);

        // Assert
        Assert.AreEqual((225.0, 0.0, (byte)CellVerdict.Outside), (Math.Round(d.AreaAHa, 6), Math.Round(d.OnlyAHa, 6), d.Verdict[0]));
    }

    /// <summary>
    /// What:  two winds of 5 m/s, one from the west and one from the south, on cells of 100 m and 50 m.
    /// Why:   a change of direction alone would be reported as "no difference in wind".
    /// ELI18: Both winds are equally strong but go to different sides. The program must see that.
    /// </summary>
    [TestMethod]
    [TestCategory("Comparison")]
    public void Compare_WindThatOnlyTurns_IsSeenAsADifference()
    {
        // Arrange
        var a = Run((x, y) => Disc(x, y, 0.3), air: Made.Air((_, _, _) => (5, 0, 0)));
        var b = Run((x, y) => Disc(x, y, 0.3), air: Made.Air((_, _, _) => (0, 5, 0), cell: 50));

        // Act
        var w = RunComparison.Compare(a, b).Wind!;

        // Assert
        Assert.AreEqual((0.0, 5 * Math.Sqrt(2)), (w.MeanB - w.MeanA, w.MeanVector), new Near(1e-5));
    }

    /// <summary>
    /// What:  winds of two moments ten minutes apart.
    /// Why:   the change of the wind during the day would be shown as a difference between the runs.
    /// ELI18: You can compare two winds only if they are of the same time.
    /// </summary>
    [TestMethod]
    [TestCategory("Comparison")]
    public void Compare_WindsOfDifferentMoments_GivesAReasonAndNoNumber()
    {
        // Arrange
        var a = Run((_, _) => 0, air: Made.Air((_, _, _) => (5, 0, 0), time: 600));
        var b = Run((_, _) => 0, air: Made.Air((_, _, _) => (5, 0, 0), time: 1200));

        // Act
        var d = RunComparison.Compare(a, b);

        // Assert
        Assert.IsTrue(d.Wind is null && d.NoWindBecause is not null);
    }

    /// <summary>
    /// What:  two runs of different places.
    /// Why:   two maps of different ground would be laid over each other.
    /// ELI18: Two fires at two places cannot be compared on one map.
    /// </summary>
    [TestMethod]
    [TestCategory("Comparison")]
    public void WhyNot_OtherPlace_GivesAReason()
    {
        // Arrange
        var a = Run((_, _) => 0);
        var b = Run((_, _) => 0);
        b.Fire.Grid.Origin = new LatLon { Lat = -35, Lon = 149 };

        // Act
        var reason = RunComparison.WhyNot(a, b);

        // Assert
        Assert.IsNotNull(reason);
    }

    private sealed class Near(double tolerance) : IEqualityComparer<(double, double)>
    {
        public bool Equals((double, double) p, (double, double) q) => Math.Abs(p.Item1 - q.Item1) <= tolerance && Math.Abs(p.Item2 - q.Item2) <= tolerance;
        public int GetHashCode((double, double) p) => 0;
    }
}
