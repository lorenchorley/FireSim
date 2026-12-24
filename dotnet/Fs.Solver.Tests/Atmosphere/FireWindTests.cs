// src/core/fireWind.test.ts carried over (the cases of publishFireWind belong to the simulation).
using Fs.Solver.Core;

namespace Fs.Solver.Tests.AirArea;

[TestClass]
public class FireWindTests
{
    static readonly LatLon Origin = new() { Lat = -33.7, Lon = 150.3 };

    static GridSpec FireGrid(double extent, double cellSize) => Grid.MakeGridSpec(Origin, extent, cellSize);

    static GridSpec Sized(int nx, int ny, double cellSize, double x0, double y0) => new() { Nx = nx, Ny = ny, CellSize = cellSize, X0 = x0, Y0 = y0, Origin = Origin };

    /// <summary>The picture of a fire grid, filled with q(k) in u and -q(k) in v.</summary>
    static FireWindRaster Picture(GridSpec g, Func<int, int>? q = null)
    {
        q ??= k => k;
        int k = FireWind.FireWindBlock(g.CellSize);
        GridSpec grid = FireWind.FireWindGrid(g, k);
        int n = grid.Nx * grid.Ny;
        var u = new short[n];
        var v = new short[n];
        for (int i = 0; i < n; i++)
        {
            u[i] = FsConv.ToInt16(q(i));
            v[i] = FsConv.ToInt16(-q(i));
        }
        return new FireWindRaster { Grid = grid, U = u, V = v, Block = k, Time = 600 };
    }

    /// What:  the numbers of the contract.
    /// Why:   the screens decode the picture with these numbers.
    /// ELI18: The test reads three fixed numbers. They must not change.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Constants_Contract_HaveTheAgreedValues()
    {
        // Arrange
        (double, double, int) expected = (0.01, 60, 64);

        // Act
        var actual = (FireWind.FireWindQuantum, FireWind.FireWindTargetCellM, FireWind.FireWindFixedBytes);

        // Assert
        Assert.AreEqual(expected, actual);
    }

    /// What:  the number of fire cells to a side of one block.
    /// Why:   the picture would become too large or too coarse.
    /// ELI18: The test asks how many small cells make one large cell. It must be close to 60 m.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(30, 2)]
    [DataRow(20, 3)]
    [DataRow(25, 2)]
    [DataRow(40, 2)]
    [DataRow(10, 6)]
    [DataRow(41, 1)]
    [DataRow(60, 1)]
    [DataRow(100, 1)]
    [DataRow(120, 1)]
    [DataRow(300, 1)]
    [DataRow(0, 1)]
    [DataRow(-30, 1)]
    [DataRow(double.NaN, 1)]
    [DataRow(double.PositiveInfinity, 1)]
    public void FireWindBlock_CellSize_GivesTheBlock(double cellSize, int expected)
    {
        // Arrange
        double cs = cellSize;

        // Act
        int k = FireWind.FireWindBlock(cs);

        // Assert
        Assert.AreEqual(expected, k);
    }

    /// What:  the block of every cell size from 5 m to 200 m.
    /// Why:   a block of zero cells would divide by zero.
    /// ELI18: The test tries many cell sizes. The block must be one or more.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void FireWindBlock_AnySize_IsAtLeastOne()
    {
        // Arrange
        int smallest = int.MaxValue;

        // Act
        for (double cs = 5; cs <= 200; cs += 0.5) smallest = Math.Min(smallest, FireWind.FireWindBlock(cs));

        // Assert
        Assert.AreEqual(1, smallest);
    }

    /// What:  the block grid of a 30 m grid of 100 x 100 cells.
    /// Why:   the picture would be shifted over the terrain.
    /// ELI18: The test halves a grid. The new centres must sit in the middle of the old cells.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void FireWindGrid_ThirtyMetreGrid_HalvesIt()
    {
        // Arrange
        GridSpec g = FireGrid(3000, 30);

        // Act
        GridSpec f = FireWind.FireWindGrid(g, 2);

        // Assert
        Assert.AreEqual((100, 100, 50, 50, 60.0), (g.Nx, g.Ny, f.Nx, f.Ny, f.CellSize));
        Assert.AreEqual(g.X0 + 15, f.X0, 5e-10);
        Assert.AreEqual(g.Y0 + 15, f.Y0, 5e-10);
    }

    /// What:  the centre of each block for any block size.
    /// Why:   the wind of a block would be drawn beside its cells.
    /// ELI18: The test checks the middle of each large cell. It must match the small cells.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    public void FireWindGrid_AnyBlock_CentresOnTheAveragedCells(int k)
    {
        // Arrange
        GridSpec g = FireGrid(3000, 20);
        GridSpec f = FireWind.FireWindGrid(g, k);
        double worst = 0;

        // Act
        foreach (int b in (int[])[0, 1, 7, f.Nx - 1])
        {
            double first = g.X0 + b * k * g.CellSize;
            double last = first + (k - 1) * g.CellSize;
            worst = Math.Max(worst, Math.Abs(f.X0 + b * f.CellSize - (first + last) / 2));
        }

        // Assert
        Assert.IsTrue(worst < 5e-10, $"worst {worst}");
    }

    /// What:  blocks that are partly outside the grid.
    /// Why:   the cells of the last row or column would be dropped.
    /// ELI18: The test uses an odd grid. The last part block must be there.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(101, 7, 30.0, 2, 51, 4)]
    [DataRow(300, 300, 20.0, 3, 100, 100)]
    public void FireWindGrid_PartialBlocks_AreKept(int nx, int ny, double cellSize, int k, int fx, int fy)
    {
        // Arrange
        GridSpec g = Sized(nx, ny, cellSize, -1500, -90);

        // Act
        GridSpec f = FireWind.FireWindGrid(g, k);

        // Assert
        Assert.AreEqual((fx, fy), (f.Nx, f.Ny));
    }

    /// What:  the block grid for one cell to a block.
    /// Why:   a shared origin would let one grid change the other.
    /// ELI18: The test asks for the same grid. It must be equal and separate.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void FireWindGrid_BlockOfOne_IsTheSameGridWithItsOwnOrigin()
    {
        // Arrange
        GridSpec g = FireGrid(1200, 30);

        // Act
        GridSpec f = FireWind.FireWindGrid(g, 1);

        // Assert
        Assert.AreEqual((g.Nx, g.Ny, g.CellSize, g.X0, g.Y0, g.Origin.Lat, g.Origin.Lon), (f.Nx, f.Ny, f.CellSize, f.X0, f.Y0, f.Origin.Lat, f.Origin.Lon));
        Assert.AreNotSame(g.Origin, f.Origin);
    }

    /// What:  the bytes of no picture and of one picture.
    /// Why:   the memory budget of the history would be wrong.
    /// ELI18: The test counts the bytes of a picture. Nothing costs nothing.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void FireWindBytes_PictureOrNone_CountsBothArraysAndTheFixedPart()
    {
        // Arrange
        FireWindRaster fw = Picture(FireGrid(3000, 30));

        // Act
        var bytes = (FireWind.FireWindBytes(null), FireWind.FireWindBytes(fw));

        // Assert
        Assert.AreEqual((0.0, 2.0 * 2 * 50 * 50 + 64), bytes);
    }

    /// What:  the bytes model against the table of the contract.
    /// Why:   the memory budget is planned from this table.
    /// ELI18: The test compares the size estimate with four agreed numbers.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(100, 100, 30.0, 10_064.0)]
    [DataRow(200, 200, 30.0, 40_064.0)]
    [DataRow(300, 300, 20.0, 40_064.0)]
    [DataRow(400, 400, 30.0, 160_064.0)]
    public void FireWindBytesModel_ContractGrids_MatchesTheTable(int nx, int ny, double cellSize, double expected)
    {
        // Arrange
        double cs = cellSize;

        // Act
        double bytes = FireWind.FireWindBytesModel(nx, ny, cs);

        // Assert
        Assert.AreEqual(expected, bytes);
    }

    /// What:  the bytes model against the bytes of a real picture.
    /// Why:   the estimate and the real cost could drift apart.
    /// ELI18: The test makes real pictures. Their size must equal the estimate.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(3000, 30)]
    [DataRow(6000, 30)]
    [DataRow(6000, 20)]
    [DataRow(4000, 25)]
    [DataRow(8000, 40)]
    [DataRow(9000, 60)]
    [DataRow(1500, 10)]
    public void FireWindBytesModel_RealPicture_GivesTheSameBytes(double extent, double cellSize)
    {
        // Arrange
        GridSpec g = FireGrid(extent, cellSize);

        // Act
        double model = FireWind.FireWindBytesModel(g.Nx, g.Ny, g.CellSize);

        // Assert
        Assert.AreEqual(FireWind.FireWindBytes(Picture(g)), model);
    }

    /// What:  the bytes model of an odd-sized grid with partial edge blocks.
    /// Why:   the estimate would miss the part blocks.
    /// ELI18: The test uses an odd grid. The estimate must still be right.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void FireWindBytesModel_OddGrid_GivesTheSameBytes()
    {
        // Arrange
        GridSpec odd = Sized(101, 53, 30, 0, 0);

        // Act
        double model = FireWind.FireWindBytesModel(odd.Nx, odd.Ny, odd.CellSize);

        // Assert
        Assert.AreEqual(FireWind.FireWindBytes(Picture(odd)), model);
    }

    /// What:  the decoded values of a picture that holds the whole Int16 range.
    /// Why:   the arrows of the wind would have the wrong length.
    /// ELI18: The test turns stored integers into metres per second.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void DecodeFireWind_Picture_MultipliesByTheQuantum()
    {
        // Arrange
        int[] values = [0, 1, -1, 123, -250, 32767, -32767, 5];
        FireWindRaster fw = Picture(FireGrid(300, 30), k => values[k % 8]);

        // Act
        var d = FireWind.DecodeFireWind(fw);

        // Assert
        CollectionAssert.AreEqual(fw.U.Select(q => (float)(q * 0.01)).ToArray(), d.U);
        CollectionAssert.AreEqual(fw.V.Select(q => (float)(q * 0.01)).ToArray(), d.V);
        Assert.AreEqual(327.67, d.U.Max(), 5e-5);
        Assert.AreEqual(-327.67, d.V.Min(), 5e-5);
    }

    /// What:  the grid of a decoded picture.
    /// Why:   the decoded wind would be placed on the fire grid.
    /// ELI18: The test checks that the answer keeps the grid of the picture.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void DecodeFireWind_Picture_ReturnsItsGrid()
    {
        // Arrange
        FireWindRaster fw = Picture(FireGrid(600, 30));

        // Act
        var d = FireWind.DecodeFireWind(fw);

        // Assert
        Assert.AreSame(fw.Grid, d.Grid);
    }

    /// What:  a value stored as round(x * 100) and decoded again.
    /// Why:   the picture would lose more than its quantum.
    /// ELI18: The test stores a wind and reads it back. The error must be very small.
    [TestMethod]
    [TestCategory("Atmosphere")]
    [DataRow(0)]
    [DataRow(0.004)]
    [DataRow(0.005)]
    [DataRow(0.006)]
    [DataRow(1.2345)]
    [DataRow(-1.2345)]
    [DataRow(7.77)]
    [DataRow(-12.3456)]
    [DataRow(33.333)]
    [DataRow(99.999)]
    [DataRow(-250.001)]
    public void DecodeFireWind_EncodedValue_ComesBackWithinHalfAQuantum(double x)
    {
        // Arrange
        FireWindRaster fw = Picture(FireGrid(120, 30), _ => 0);
        fw.U[0] = FsConv.ToInt16(FsConv.Round(x * 100));

        // Act
        double back = FireWind.DecodeFireWind(fw).U[0];

        // Assert
        Assert.IsTrue(Math.Abs(back - x) <= 0.005 + 1e-5, $"{back} for {x}");
    }

    /// What:  decoding into arrays that hold the picture.
    /// Why:   the screens would allocate new arrays at each frame.
    /// ELI18: The test gives two arrays to fill. The answer must use them.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void DecodeFireWind_LargeEnoughOut_FillsItsArrays()
    {
        // Arrange
        FireWindRaster fw = Picture(FireGrid(600, 30), k => k - 100);
        (float[] U, float[] V) output = (new float[fw.U.Length], new float[fw.V.Length]);

        // Act
        var d = FireWind.DecodeFireWind(fw, output);

        // Assert
        Assert.AreSame(output.U, d.U);
        Assert.AreSame(output.V, d.V);
        Assert.AreEqual((7 - 100) * 0.01, output.U[7], 5e-6);
        Assert.AreEqual(-(7 - 100) * 0.01, output.V[7], 5e-6);
    }

    /// What:  decoding into longer arrays.
    /// Why:   data after the picture would be erased.
    /// ELI18: The test gives long arrays. Only the first part must change.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void DecodeFireWind_LongerOut_LeavesTheRest()
    {
        // Arrange
        FireWindRaster fw = Picture(FireGrid(300, 30), _ => 100);
        int n = fw.U.Length;
        float[] u = Enumerable.Repeat(9f, n + 5).ToArray(), v = Enumerable.Repeat(9f, n + 5).ToArray();

        // Act
        var d = FireWind.DecodeFireWind(fw, (u, v));

        // Assert
        Assert.AreSame(u, d.U);
        Assert.AreEqual(1, u[n - 1], 5e-6);
        Assert.AreEqual((9f, 9f), (u[n], v[n + 4]));
    }

    /// What:  decoding when one given array is too small.
    /// Why:   the decoding would write past the end.
    /// ELI18: The test gives one short array. The answer must make a new one for it only.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void DecodeFireWind_ShortOut_MakesAFreshArrayForIt()
    {
        // Arrange
        FireWindRaster fw = Picture(FireGrid(300, 30), _ => 100);
        int n = fw.U.Length;
        float[] u = Enumerable.Repeat(9f, n - 1).ToArray(), v = new float[n];

        // Act
        var d = FireWind.DecodeFireWind(fw, (u, v));

        // Assert
        Assert.AreNotSame(u, d.U);
        Assert.AreSame(v, d.V);
        Assert.AreEqual((n, 1f, 9f), (d.U.Length, d.U[n - 1], u[0]));
    }

    /// What:  an empty picture.
    /// Why:   an empty grid would stop the screen with an error.
    /// ELI18: The test decodes nothing. The answer must be empty.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void DecodeFireWind_EmptyPicture_GivesEmptyArrays()
    {
        // Arrange
        var fw = new FireWindRaster { Grid = Sized(0, 0, 60, 0, 0), U = [], V = [], Block = 2, Time = 0 };

        // Act
        var d = FireWind.DecodeFireWind(fw);

        // Assert
        Assert.AreEqual((0, 0), (d.U.Length, d.V.Length));
    }
}
