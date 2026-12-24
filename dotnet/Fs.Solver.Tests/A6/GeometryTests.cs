// The vectors of src/fire/spread/geometry.test.ts.
using Fs.Solver.Fire.Spread;

namespace Fs.Solver.Tests.A6;

[TestClass]
public sealed class GeometryTests
{
    /// <summary>What:  the distance transform gives the distance to the nearest source on a non-square grid.
    /// Why:   the distance to the front would be wrong on the map and in the warnings.
    /// ELI18: For each square, how far is the fire? We check against the slow method.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Compute_RandomSources_EqualsBruteForce()
    {
        // Arrange
        const int Nx = 37, Ny = 23;
        const double H = 30;
        var random = new Random(7);
        var source = new bool[Nx * Ny];
        for (int k = 0; k < source.Length; k++) source[k] = random.NextDouble() < 0.03;
        source[0] = true;
        var @out = new float[Nx * Ny];

        // Act
        new DistanceTransform(Nx, Ny).Compute(k => source[k], H, @out);

        // Assert
        for (int k = 0; k < @out.Length; k++)
        {
            double best = double.PositiveInfinity;
            for (int q = 0; q < source.Length; q++)
            {
                if (!source[q]) continue;
                double di = q % Nx - k % Nx, dj = q / Nx - k / Nx;
                best = Math.Min(best, Math.Sqrt(di * di + dj * dj) * H);
            }
            Assert.AreEqual(best, @out[k], 1e-3, $"cell {k}");
        }
    }

    /// <summary>What:  the distance transform with no source and with one source.
    /// Why:   a map without fire would show a distance of zero.
    /// ELI18: With no fire, the distance is infinite.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void Compute_NoSourceThenOne_InfinityThenDistances()
    {
        // Arrange
        var none = new float[20];
        var one = new float[20];
        var dt = new DistanceTransform(5, 4);

        // Act
        dt.Compute(_ => false, 10, none);
        dt.Compute(k => k == 7, 10, one);

        // Assert
        Assert.IsTrue(none.All(float.IsPositiveInfinity));
        Assert.AreEqual(0, one[7]);
        Assert.AreEqual(10, one[8], 1e-5);
        Assert.AreEqual(Math.Sqrt(5) * 10, one[0], 1e-5);
    }

    /// <summary>What:  4-connected components get numbers in the order of the cell list; a diagonal contact does not connect.
    /// Why:   two lee slope zones would merge into one.
    /// ELI18: Squares that touch by a side are one group.</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void LabelComponents4_DiagonalContact_SeparateComponents()
    {
        // Arrange
        int[] m =
        [
            1, 1, 0, 0, 0, 1,
            1, 0, 0, 0, 0, 1,
            0, 1, 1, 0, 0, 1,
            0, 0, 0, 0, 0, 0,
        ];
        int[] cells = [.. Enumerable.Range(0, m.Length)];
        var labels = new int[m.Length];

        // Act
        int n = Geometry.LabelComponents4(6, 4, cells, cells.Length, k => m[k] == 1, labels, new int[m.Length]);

        // Assert
        Assert.AreEqual(3, n);
        CollectionAssert.AreEqual(new[]
        {
            1, 1, 0, 0, 0, 2,
            1, 0, 0, 0, 0, 2,
            0, 3, 3, 0, 0, 2,
            0, 0, 0, 0, 0, 0,
        }, labels);
    }

    /// <summary>What:  distances to a polyline and to a polygon, the length of a line, and the point-in-polygon test.
    /// Why:   ignition lines and areas would light the wrong cells.
    /// ELI18: How far is a point from a line or a shape?</summary>
    [TestMethod]
    [TestCategory("FireSpread")]
    public void LinesAndPolygons_KnownShapes_KnownDistances()
    {
        // Arrange
        (double X, double Y)[] line = [(0, 0), (100, 0), (100, 100)];
        (double X, double Y)[] square = [(0, 0), (100, 0), (100, 100), (0, 100)];

        // Act
        bool inside = Geometry.PointInPolygon(50, 50, square);

        // Assert
        Assert.AreEqual(20, Geometry.DistToPolyline(50, 20, line), 1e-12);
        Assert.AreEqual(30, Geometry.DistToPolyline(130, 50, line), 1e-12);
        Assert.AreEqual(50, Geometry.DistToPolyline(-30, -40, line), 1e-12);
        Assert.AreEqual(200, Geometry.PolylineLength(line), 1e-12);
        Assert.AreEqual(200 + 100 * Math.Sqrt(2), Geometry.PolylineLength(line, true), 1e-12);
        Assert.IsTrue(inside);
        Assert.AreEqual(-40, Geometry.SignedDistToPolygon(50, 40, square), 1e-12);
        Assert.AreEqual(50, Geometry.SignedDistToPolygon(150, 50, square), 1e-12);
        Assert.AreEqual(Math.Sqrt(50), Geometry.SignedDistToPolygon(5, 5, [(0, 0)]), 1e-12);
    }
}
