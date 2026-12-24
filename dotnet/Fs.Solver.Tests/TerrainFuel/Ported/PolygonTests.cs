// src/fuel/polygon.test.ts carried over.
using Fs.Solver.Core;
using Fs.Solver.Fuel;

namespace Fs.Solver.Tests.TerrainFuel;

using static Fs.Solver.Tests.TerrainFuel.Check;

[TestClass]
public sealed class PolygonTests
{
    static readonly Lattice Lat = new() { X0 = 0, Y0 = 0, Step = 10, Nx = 60, Ny = 50 };

    static byte[] Raster(double[][] rings, Lattice lat)
    {
        var m = new byte[lat.Nx * lat.Ny];
        new ScanlineRasteriser().Rasterise(rings, lat, (j, i0, i1) =>
        {
            for (int i = i0; i <= i1; i++) m[j * lat.Nx + i]++;
        });
        return m;
    }

    static double[] Ring(bool close, params (double X, double Y)[] points) =>
        [.. (close ? points.Append(points[0]) : points).SelectMany(p => new[] { p.X, p.Y })];

    static int Sum(byte[] a) => a.Sum(v => v);

    /// <summary>
    /// What:  60 random polygons with holes and crossings against a point-by-point test.
    /// Why:   the fast fill must agree with the simple rule.
    /// ELI18: The quick painting and the slow check agree on every point.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Rasterise_RandomPolygons_MatchesPointInPolygon()
    {
        // Arrange
        var rng = new Rng(12345);

        for (int trial = 0; trial < 60; trial++)
        {
            var rings = new double[1 + (int)Math.Floor(rng.Next() * 3)][];
            for (int r = 0; r < rings.Length; r++)
            {
                double cx = -50 + rng.Next() * 700, cy = -50 + rng.Next() * 600;
                var points = new (double, double)[3 + (int)Math.Floor(rng.Next() * 12)];
                for (int v = 0; v < points.Length; v++)
                {
                    double a = trial % 2 == 0 ? (2 * Math.PI * v) / points.Length : rng.Next() * 2 * Math.PI;
                    double rad = 20 + rng.Next() * 250;
                    points[v] = (cx + rad * Math.Cos(a), cy + rad * Math.Sin(a));
                }
                rings[r] = Ring(trial % 3 != 0, points);
            }

            // Act
            byte[] filled = Raster(rings, Lat);

            // Assert
            AtMost(filled.Max(), 1);
            int different = 0;
            for (int j = 0; j < Lat.Ny; j++)
                for (int i = 0; i < Lat.Nx; i++)
                    if ((filled[j * Lat.Nx + i] != 0) != Polygon.PointInRings(Lat.X0 + i * Lat.Step, Lat.Y0 + j * Lat.Step, rings)) different++;
            Assert.AreEqual(0, different, $"trial {trial}");
        }
    }

    /// <summary>
    /// What:  nine squares that share their edges on lattice lines.
    /// Why:   a shared edge must not be counted twice or lost.
    /// ELI18: Squares side by side paint each point exactly once.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Rasterise_TiledSquares_FillsEachPointOnce()
    {
        // Arrange
        var m = new byte[Lat.Nx * Lat.Ny];
        var rasteriser = new ScanlineRasteriser();

        // Act
        for (int a = 0; a < 3; a++)
            for (int b = 0; b < 3; b++)
            {
                double x = 100 + 100 * a, y = 100 + 100 * b;
                rasteriser.Rasterise([Ring(true, (x, y), (x + 100, y), (x + 100, y + 100), (x, y + 100))], Lat, (j, i0, i1) =>
                {
                    for (int i = i0; i <= i1; i++) m[j * Lat.Nx + i]++;
                });
            }

        // Assert
        Assert.AreEqual(1, m.Max());
        Assert.AreEqual(30 * 30, Sum(m));
    }

    /// <summary>
    /// What:  closed and open rings, rings beyond the edges and rings with no area.
    /// Why:   real GeoJSON has all of these.
    /// ELI18: Odd shapes paint what they should, or nothing.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Rasterise_OpenClippedAndFlatRings_AreHandled()
    {
        // Arrange
        (double, double)[] square = [(-1000, -1000), (250, -1000), (250, 5000), (-1000, 5000)];

        // Act
        byte[] closed = Raster([Ring(true, square)], Lat), open = Raster([Ring(false, square)], Lat);
        byte[] outside = Raster([Ring(true, (-500, -500), (-400, -500), (-400, -400))], Lat);
        byte[] thin = Raster([Ring(true, (10, 10), (300, 10), (300, 10))], Lat);
        byte[] line = Raster([Ring(true, (10, 10), (100, 100), (200, 200))], Lat);
        byte[] none = Raster([], Lat);

        // Assert
        CollectionAssert.AreEqual(closed, open);
        Assert.AreEqual(25 * Lat.Ny, Sum(closed));
        Assert.AreEqual(0, Sum(outside));
        Assert.AreEqual(0, Sum(thin));
        Assert.AreEqual(0, Sum(line));
        Assert.AreEqual(0, Sum(none));
    }

    /// <summary>
    /// What:  the time for a polygon far larger than the lattice.
    /// Why:   a state-wide polygon must not cost its whole size.
    /// ELI18: A huge shape is painted as fast as a small one.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void Rasterise_HugePolygon_CostsTheRowsOnly()
    {
        // Arrange
        double[] big = Ring(true, (-1e7, -1e7), (1e7, -1e7), (1e7, 1e7), (-1e7, 1e7));

        // Act
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        byte[] m = Raster([big], Lat);
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;

        // Assert
        Less(ms, 50);
        Assert.AreEqual(Lat.Nx * Lat.Ny, Sum(m));
    }

    /// <summary>
    /// What:  the 3 x 3 sub-points of each cell.
    /// Why:   the plant map is sampled on them.
    /// ELI18: Each cell has nine points around its centre.
    /// </summary>
    [TestMethod]
    [TestCategory("Fuel")]
    public void SubPointLattice_ThreePerCell_CentresOnTheCells()
    {
        // Arrange
        var g = new GridSpec { Nx = 4, Ny = 5, CellSize = 30, X0 = -45, Y0 = -60, Origin = Synthetic.Origin };

        // Act
        Lattice s = Polygon.SubPointLattice(g, 3);

        // Assert
        Assert.AreEqual((12, 15, 10.0), (s.Nx, s.Ny, s.Step));
        Close(s.X0 + s.Step, g.X0, 9);
        Close(s.Y0 + s.Step, g.Y0, 9);
        Close(s.X0 + 2 * s.Step - g.X0, 10, 9);
    }
}
