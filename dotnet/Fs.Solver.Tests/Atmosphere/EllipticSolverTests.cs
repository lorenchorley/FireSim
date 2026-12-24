// src/atmosphere/solver.test.ts carried over (the case on the Katoomba elevation model is not: it needs the bundled model).
using Fs.Solver.Atmosphere;
using Fs.Solver.Core;

namespace Fs.Solver.Tests.AirArea;

using Terrain = Fs.Solver.Core.Terrain;

[TestClass]
public class EllipticSolverTests
{
    static double[] RandomRhs(int n, uint seed)
    {
        var r = new Rng(seed);
        var b = new double[n];
        for (int q = 0; q < n; q++) b[q] = r.Next() - 0.5;
        return b;
    }

    static Terrain Analytic(double extent, double cell, Func<double, double, double> f)
    {
        GridSpec grid = Core.Grid.MakeGridSpec(new LatLon { Lat = -33.715, Lon = 150.285 }, extent, cell);
        var z = new float[grid.Nx * grid.Ny];
        for (int j = 0; j < grid.Ny; j++)
            for (int i = 0; i < grid.Nx; i++) z[j * grid.Nx + i] = (float)f(grid.X0 + i * cell, grid.Y0 + j * cell);
        return global::Fs.Solver.Terrain.Analysis.BuildTerrain(grid, z, "analytic test surface");
    }

    /// What:  the residual after four V-cycles on a 48 x 48 x 24 flat grid.
    /// Why:   the air would not be solved in the time of one step.
    /// ELI18: The test solves a known problem four times. The error must become very small.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void Solve_FourCycles_ReducesTheResidualBelowTheLimit()
    {
        // Arrange
        double top = 20 * (Math.Pow(1.13, 24) - 1) / 0.13;
        Terrain t = Analytic(48 * 150, 150, (_, _) => 500);
        AtmosGrid g = AtmosGrid.BuildAtmosGrid(t, null, null, QualityTier.High, 48 * 150, new AtmosGridOptions { CellSize = 150, Levels = 24, Dz1 = 20, AtmosTop = top });
        var s = new EllipticSolver(g, 1, 1, EllipticSolver.AllLateralActive(g, false));
        double[] b = RandomRhs(g.N, 7);
        var phi = new double[g.N];

        // Act
        SolveResult res = s.Solve(phi, b, new SolveOptions { Tol = 0, MinIter = 4, MaxIter = 4, CheckLast = true });

        // Assert
        Assert.AreEqual((48, 1.13), (g.Nx, Math.Round(g.Stretch, 2)));
        Assert.IsLessThan(1e-5, res.RelResidual);
    }

    /// What:  the symmetry of the operator on steep ground.
    /// Why:   the conjugate gradient would stop converging without any error.
    /// ELI18: The test applies the operator in two orders. Both results must be equal.
    [TestMethod]
    [TestCategory("Atmosphere")]
    public void ApplyFull_SteepTerrain_IsSymmetric()
    {
        // Arrange
        Terrain t = Analytic(6000, 60, (x, y) => 500 + 600 * Math.Exp(-(x * x + y * y) / (2.0 * 900 * 900)));
        AtmosGrid g = AtmosGrid.BuildAtmosGrid(t, null, null, QualityTier.Standard, 6000);
        var s = new EllipticSolver(g, 0.5, 0.2, EllipticSolver.AllLateralActive(g, true));
        double[] a = RandomRhs(g.N, 1), b = RandomRhs(g.N, 2);
        double[] applied = new double[g.N], other = new double[g.N];

        // Act
        s.ApplyFull(a, applied);
        s.ApplyFull(b, other);
        double x = 0, y = 0;
        for (int q = 0; q < g.N; q++)
        {
            x += b[q] * applied[q];
            y += a[q] * other[q];
        }

        // Assert
        Assert.IsLessThan(1e-10, Math.Abs(x - y) / Math.Abs(x));
    }
}
