// The synthetic terrain cases of src/data/terrainTiles.test.ts.
using Fs.Scenario.Data;
using Fs.Solver.Core;

namespace Fs.Scenario.Tests.DataLoading;

[TestClass]
public class SyntheticTerrainTests
{
    private static readonly LatLon origin = new() { Lat = -33.7, Lon = 150.3 };
    private static GridSpec Area => Grid.MakeGridSpec(origin, 6000, 30);

    private static GridSpec Spec(int nx, int ny, double cell, double x0, double y0) => new() { Nx = nx, Ny = ny, CellSize = cell, X0 = x0, Y0 = y0, Origin = origin };

    private static double ColumnBandMean(GridSpec g, float[] f, int from, int to)
    {
        double sum = 0;
        for (int j = 0; j < g.Ny; j++)
            for (int i = from; i < to; i++) sum += f[j * g.Nx + i];
        return sum / (g.Ny * (to - from));
    }

    private static int Steeper(GridSpec g, float[] e, double degrees)
    {
        var (dx, dy) = Grid.Gradient(g, e);
        int n = 0;
        for (int k = 0; k < e.Length; k++)
            if (Math.Atan(Math.Sqrt((double)dx[k] * dx[k] + (double)dy[k] * dy[k])) * 180 / Math.PI > degrees) n++;
        return n;
    }

    /// What:  the same call gives the same finite surface and another seed another surface.
    /// Why:   a saved scenario gets different ground on each run.
    /// ELI18: The made-up mountains are the same each time for the same number.
    [TestMethod]
    [TestCategory("Terrain")]
    [DataRow(SyntheticTerrainKind.Escarpment)]
    [DataRow(SyntheticTerrainKind.Gorge)]
    [DataRow(SyntheticTerrainKind.Ridges)]
    public void SyntheticElevation_SameSeed_IsDeterministic(SyntheticTerrainKind kind)
    {
        // Arrange
        var grid = Area;

        // Act
        var a = SyntheticTerrain.SyntheticElevation(grid, kind);
        var again = SyntheticTerrain.SyntheticElevation(grid, kind);
        var other = SyntheticTerrain.SyntheticElevation(grid, kind, 7);

        // Assert
        CollectionAssert.AreEqual(a, again);
        Assert.IsTrue(a.All(float.IsFinite));
        Assert.IsGreaterThan(10, a.Zip(other).Max(p => Math.Abs(p.First - p.Second)));
    }

    /// What:  a 60 m grid samples the same surface as a 30 m grid.
    /// Why:   the mountains change with the cell size.
    /// ELI18: A coarser map shows the same ground.
    [TestMethod]
    [TestCategory("Terrain")]
    [DataRow(SyntheticTerrainKind.Escarpment)]
    [DataRow(SyntheticTerrainKind.Gorge)]
    [DataRow(SyntheticTerrainKind.Ridges)]
    public void SyntheticElevation_CoarserGrid_SamplesTheSameSurface(SyntheticTerrainKind kind)
    {
        // Arrange
        var fineGrid = Spec(201, 201, 30, -3000, -3000);
        var coarseGrid = Spec(101, 101, 60, -3000, -3000);

        // Act
        var fine = SyntheticTerrain.SyntheticElevation(fineGrid, kind);
        var coarse = SyntheticTerrain.SyntheticElevation(coarseGrid, kind);

        // Assert
        for (int j = 0; j < 101; j += 10)
            for (int i = 0; i < 101; i += 10) Assert.AreEqual(fine[2 * j * 201 + 2 * i], coarse[j * 101 + i], 0.0005);
    }

    /// What:  no step larger than 6 m between points 1 m apart.
    /// Why:   walls and pits appear that the fire and wind models react to.
    /// ELI18: The made-up ground has no sudden steps.
    [TestMethod]
    [TestCategory("Terrain")]
    [DataRow(SyntheticTerrainKind.Escarpment)]
    [DataRow(SyntheticTerrainKind.Gorge)]
    [DataRow(SyntheticTerrainKind.Ridges)]
    public void SyntheticElevation_OneMetreApart_HasNoSteps(SyntheticTerrainKind kind)
    {
        // Arrange
        double worst = 0;

        // Act
        for (int line = -4500; line <= 4500; line += 150)
        {
            var eastWest = SyntheticTerrain.SyntheticElevation(Spec(9001, 1, 1, -4500, line), kind);
            var northSouth = SyntheticTerrain.SyntheticElevation(Spec(1, 9001, 1, line, -4500), kind);
            for (int k = 1; k < 9001; k++)
                worst = Math.Max(worst, Math.Max(Math.Abs(eastWest[k] - eastWest[k - 1]), Math.Abs(northSouth[k] - northSouth[k - 1])));
        }

        // Assert
        Assert.IsLessThan(6, worst);
    }

    /// What:  the escarpment: a high plateau east, cliffs, a lower valley west, gullies in the rim.
    /// Why:   the teaching terrain no longer shows cliffs.
    /// ELI18: The made-up escarpment has a high side, a low side and cliffs between them.
    [TestMethod]
    [TestCategory("Terrain")]
    public void SyntheticElevation_Escarpment_HasPlateauCliffsAndValley()
    {
        // Arrange
        var grid = Area;

        // Act
        var e = SyntheticTerrain.SyntheticElevation(grid, SyntheticTerrainKind.Escarpment);

        // Assert
        Assert.IsTrue(e.Max() is > 990 and < 1060, $"max {e.Max()}");
        Assert.IsTrue(e.Min() is > 380 and < 650, $"min {e.Min()}");
        Assert.IsGreaterThan(350, ColumnBandMean(grid, e, 150, 200) - ColumnBandMean(grid, e, 0, 50));
        Assert.IsGreaterThan(200, Steeper(grid, e, 60));
        int tall = 0;
        var rim = new List<int>();
        for (int j = 0; j < grid.Ny; j++)
        {
            int row = j * grid.Nx, at = -1;
            for (int i = grid.Nx - 1; i >= 0; i--)
                if (e[row + i] < 960)
                {
                    at = i;
                    break;
                }
            if (at < 5) continue;
            rim.Add(at);
            if (e[row + at + 1] - e[row + at - 5] > 200) tall++;
        }
        Assert.IsGreaterThan(0.5, (double)tall / grid.Ny);
        Assert.IsGreaterThan(300, (rim.Max() - rim.Min()) * grid.CellSize);
    }

    /// What:  a deep east-west gorge with walls that face each other.
    /// Why:   the gorge teaching case has the wrong aspects.
    /// ELI18: The made-up gorge goes from west to east, with a wall on each side.
    [TestMethod]
    [TestCategory("Terrain")]
    public void SyntheticElevation_Gorge_RunsEastWestWithFacingWalls()
    {
        // Arrange
        var grid = Area;

        // Act
        var e = SyntheticTerrain.SyntheticElevation(grid, SyntheticTerrainKind.Gorge);

        // Assert
        var (_, dy) = Grid.Gradient(grid, e);
        Assert.IsGreaterThan(0, Steeper(grid, e, 55));
        int right = 0, wall = 0;
        for (int i = 0; i < grid.Nx; i += 3)
        {
            int floor = 0;
            for (int j = 0; j < grid.Ny; j++)
                if (e[j * grid.Nx + i] < e[floor * grid.Nx + i]) floor = j;
            float low = e[floor * grid.Nx + i];
            Assert.IsLessThan(520, low);
            Assert.IsLessThan(0.8, Math.Abs((grid.Y0 + floor * grid.CellSize) / 1000));
            Assert.IsGreaterThan(400, e[(grid.Ny - 1) * grid.Nx + i] - low);
            Assert.IsGreaterThan(400, e[i] - low);
            for (int d = 5; d <= 15; d++)
            {
                int north = floor + d, south = floor - d;
                if (north < grid.Ny)
                {
                    wall++;
                    if (dy[north * grid.Nx + i] > 0.1) right++;
                }
                if (south >= 0)
                {
                    wall++;
                    if (dy[south * grid.Nx + i] < -0.1) right++;
                }
            }
        }
        Assert.IsGreaterThan(0.85, (double)right / wall);
    }

    /// What:  at least three parallel ridges whose crests rise and fall.
    /// Why:   the ridge teaching case loses its saddles.
    /// ELI18: The made-up ridges have high points and low passes.
    [TestMethod]
    [TestCategory("Terrain")]
    public void SyntheticElevation_Ridges_HaveCrestsAndSaddles()
    {
        // Arrange
        var grid = Area;

        // Act
        var e = SyntheticTerrain.SyntheticElevation(grid, SyntheticTerrainKind.Ridges);

        // Assert
        Assert.IsGreaterThan(180, e.Max() - e.Min());
        var profile = e.Skip((grid.Ny >> 1) * grid.Nx).Take(grid.Nx).ToArray();
        int ridges = 0;
        for (int i = 20; i < grid.Nx - 20; i++)
        {
            var window = profile.Skip(i - 20).Take(41).ToArray();
            if (profile[i] == window.Max() && profile[i] - window.Min() > 50) ridges++;
        }
        Assert.IsGreaterThanOrEqualTo(3, ridges);
        int at = grid.Nx >> 1;
        var crest = new List<float>();
        for (int j = 0; j < grid.Ny; j++)
        {
            int best = at;
            for (int i = Math.Max(0, at - 4); i <= Math.Min(grid.Nx - 1, at + 4); i++)
                if (e[j * grid.Nx + i] > e[j * grid.Nx + best]) best = i;
            at = best;
            crest.Add(e[j * grid.Nx + best]);
        }
        Assert.IsGreaterThan(60, crest.Max() - crest.Min());
    }
}
