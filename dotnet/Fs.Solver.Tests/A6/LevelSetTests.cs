// The scenarios of src/fire/spread/levelSet.test.ts, on the C# wrapper of the level-set kernels.
using Fs.Solver.Core;
using Fs.Solver.Fire.Spread;
using LevelSetCore = Fs.Solver.Fire.Spread.LevelSetCore;

namespace Fs.Solver.Tests.A6;

[TestClass]
public sealed class LevelSetTests
{
    static GridSpec Grid(double extent, double cell)
    {
        int n = (int)Math.Max(2, Math.Round(extent / cell));
        double half = (n - 1) * cell / 2;
        return new GridSpec { Nx = n, Ny = n, CellSize = cell, X0 = -half, Y0 = -half, Origin = default! };
    }

    /// <summary>A core with phi = signed distance to the union of discs, the band built and uniform speed coefficients.</summary>
    static LevelSetCore Setup(GridSpec g, (double X, double Y, double R)[] discs, double a, double c, double b, double ex, double ey)
    {
        var ls = new LevelSetCore(g) { Lazy = false };
        var band = new int[g.Nx * g.Ny];
        int nb = 0;
        double far = ls.Far;
        double bandMax = SpreadParams.Default.LevelSet.BandCells * g.CellSize;
        for (int j = 0; j < g.Ny; j++)
        {
            for (int i = 0; i < g.Nx; i++)
            {
                int k = j * g.Nx + i;
                double x = g.X0 + i * g.CellSize, y = g.Y0 + j * g.CellSize;
                double d = double.PositiveInfinity;
                foreach ((double cx, double cy, double r) in discs) d = Math.Min(d, Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r);
                double v = d < -far ? -far : d > far ? far : d;
                ls.SetPhi(k, v);
                if (Math.Abs(v) <= bandMax) band[nb++] = k;
                ls.SA2[k] = (float)(a * a);
                ls.SB2[k] = (float)(b * b);
                ls.SC[k] = (float)c;
                ls.SEx[k] = (float)ex;
                ls.SEy[k] = (float)ey;
                ls.PrepStamp[k] = ls.Stamp;
            }
        }
        ls.SetBand(band, nb);
        return ls;
    }

    static int Run(LevelSetCore ls, double total)
    {
        double t = 0;
        int steps = 0;
        while (total - t > 1e-9)
        {
            t += ls.Advance(t, total - t);
            steps++;
        }
        return steps;
    }

    /// <summary>Zero crossing of phi along a ray (bilinear sampling, quarter-cell steps).</summary>
    static double Crossing(LevelSetCore ls, GridSpec g, double x0, double y0, double ux, double uy, double maxD)
    {
        double At(double x, double y)
        {
            double fx = (x - g.X0) / g.CellSize, fy = (y - g.Y0) / g.CellSize;
            int i = (int)Math.Floor(fx), j = (int)Math.Floor(fy);
            double tx = fx - i, ty = fy - j;
            int k = j * g.Nx + i;
            double[] p = ls.Phi;
            return (p[k] * (1 - tx) + p[k + 1] * tx) * (1 - ty) + (p[k + g.Nx] * (1 - tx) + p[k + g.Nx + 1] * tx) * ty;
        }
        double step = g.CellSize / 4;
        double prev = At(x0, y0);
        for (double s = step; s <= maxD; s += step)
        {
            double v = At(x0 + s * ux, y0 + s * uy);
            if (prev <= 0 && v > 0) return s - step + step * -prev / (v - prev);
            prev = v;
        }
        return double.NaN;
    }

    static double BurntArea(LevelSetCore ls, GridSpec g) => ls.Phi.Count(p => p <= 0) * g.CellSize * g.CellSize;

    /// <summary>What:  a circle that grows at 1 m/s reaches the analytic radius and area.
    /// Why:   the front would move at the wrong speed or become square.
    /// ELI18: A round fire with the same speed everywhere stays round.</summary>
    [TestMethod]
    [TestCategory("LevelSet")]
    public void Advance_ExpandingCircle_AnalyticRadiusAndArea()
    {
        // Arrange
        GridSpec g = Grid(3200, 20);
        LevelSetCore ls = Setup(g, [(0, 0, 200)], 1, 0, 1, 0, 1);
        double first = ls.Bound();

        // Act
        int steps = Run(ls, 1200);

        // Assert
        Assert.AreEqual(0.9 / ((Math.Sqrt(2) + 0.8) / 20), first, 0.05);
        Assert.IsGreaterThan(140, steps);
        Assert.IsLessThan(0.02, Math.Abs(Crossing(ls, g, 0, 0, 1, 0, 1600) / 1400 - 1));
        Assert.IsLessThan(0.02, Math.Abs(Crossing(ls, g, 0, 0, 0, 1, 1600) / 1400 - 1));
        Assert.IsLessThan(0.02, Math.Abs(Crossing(ls, g, 0, 0, Math.Sqrt(0.5), Math.Sqrt(0.5), 1600) / 1400 - 1));
        Assert.IsLessThan(0.05, Math.Abs(BurntArea(ls, g) / (Math.PI * 1400 * 1400) - 1));
    }

    /// <summary>What:  a fixed step of 1.2 times the CFL bound is refused and the bound itself is accepted.
    /// Why:   an unstable step would pass without notice.
    /// ELI18: A step that is too long is an error.</summary>
    [TestMethod]
    [TestCategory("LevelSet")]
    public void StepFixed_OverTheBound_Throws()
    {
        // Arrange
        GridSpec g = Grid(1200, 20);
        LevelSetCore ls = Setup(g, [(0, 0, 200)], 1, 0, 1, 0, 1);
        double bound = ls.Bound();

        // Act
        Action over = () => ls.StepFixed(0, 1.2 * bound);
        Action at = () => ls.StepFixed(0, bound);

        // Assert
        Assert.Throws<ArgumentOutOfRangeException>(over);
        at();
    }

    /// <summary>What:  head, back, flank and area of a point ignition against the analytic ellipse.
    /// Why:   a long fire would come out short or wide.
    /// ELI18: A fire with wind makes an egg shape. We check its size.</summary>
    [TestMethod]
    [TestCategory("LevelSet")]
    [DataRow(3d, 20d)]
    [DataRow(2d, 30d)]
    [DataRow(3.843, 30d)]
    public void Advance_ConstantEllipse_AnalyticShape(double lb, double dx)
    {
        // Arrange
        EllipseSpeedsOut e = SpreadMath.EllipseSpeeds(1, 1, 1, 1, 0, 0, 0, lb, double.PositiveInfinity, SpreadMath.CreateEllipseSpeedsOut());
        double a = 0.5 * (e.RH + e.RB), c = 0.5 * (e.RH - e.RB);
        GridSpec g = Grid(4200, dx);
        double r0 = 0.75 * dx;
        const double Y0 = -1500, T = 1800;
        LevelSetCore ls = Setup(g, [(0, Y0, r0)], a, c, e.RF, 0, 1);

        // Act
        Run(ls, T);

        // Assert
        double head = Crossing(ls, g, 0, Y0, 0, 1, 2500);
        double back = Crossing(ls, g, 0, Y0, 0, -1, 600);
        double half = Crossing(ls, g, 0, Y0 + c * T, 1, 0, 800);
        double area = Math.PI * a * T * e.RF * T;
        double perimeter = Math.PI * (3 * (a + e.RF) - Math.Sqrt((3 * a + e.RF) * (a + 3 * e.RF))) * T;
        double expected = area + perimeter * r0 + Math.PI * r0 * r0;
        if (lb > 3.5)
        {
            Assert.IsGreaterThan(0.95, (head - r0) / (e.RH * T));
            Assert.IsLessThanOrEqualTo(30, Math.Abs(back - (r0 + e.RB * T)));
        }
        else
        {
            Assert.IsLessThanOrEqualTo(Math.Max(dx, 0.03 * e.RH * T), Math.Abs(head - (r0 + e.RH * T)));
            Assert.IsLessThanOrEqualTo(Math.Max(dx, 0.03 * e.RB * T), Math.Abs(back - (r0 + e.RB * T)));
            Assert.IsLessThanOrEqualTo(Math.Max(dx, 0.03 * e.RF * T), Math.Abs(half - (r0 + e.RF * T)));
        }
        Assert.IsLessThan(0.05, Math.Abs(BurntArea(ls, g) / expected - 1));
    }

    /// <summary>What:  two circles that meet join without a burnt cell turning unburnt again.
    /// Why:   merging fires would flicker or leave holes.
    /// ELI18: Two fires become one. Burnt ground stays burnt.</summary>
    [TestMethod]
    [TestCategory("LevelSet")]
    public void Advance_TwoCircles_MergeWithoutOscillation()
    {
        // Arrange
        GridSpec g = Grid(2000, 20);
        LevelSetCore ls = Setup(g, [(-250, 0, 100), (250, 0, 100)], 1, 0, 1, 0, 1);
        double area = BurntArea(ls, g);
        double[] previous = [.. ls.Phi];
        int rose = 0, shrank = 0;

        // Act
        double t = 0;
        while (t < 400)
        {
            t += ls.Advance(t, 400 - t);
            for (int k = 0; k < ls.N; k++)
            {
                if (previous[k] <= 0 && ls.Phi[k] > 0) rose++;
                previous[k] = ls.Phi[k];
            }
            double next = BurntArea(ls, g);
            if (next < area) shrank++;
            area = next;
        }

        // Assert
        const double R = 500, Dist = 500;
        double lens = 2 * R * R * Math.Acos(Dist / (2 * R)) - Dist / 2 * Math.Sqrt(4 * R * R - Dist * Dist);
        Assert.AreEqual(0, rose);
        Assert.AreEqual(0, shrank);
        Assert.IsLessThan(0.03, Math.Abs(area / (2 * Math.PI * R * R - lens) - 1));
        Assert.IsGreaterThan(0.9 * Math.Sqrt(R * R - Dist / 2 * (Dist / 2)), Crossing(ls, g, 0, 0, 0, 1, 900));
    }

    /// <summary>What:  the lateral finger on a lee strip runs sideways at the VLS rate.
    /// Why:   the sideways run on lee slopes would be about 1.6 times too fast.
    /// ELI18: A thin strip of fire goes sideways at the set speed.</summary>
    [TestMethod]
    [TestCategory("LevelSet")]
    public void Advance_LateralStrip_RunsAtTheVlsRate()
    {
        // Arrange
        GridSpec g = Grid(3000, 30);
        const double Kmh = 1 / 3.6, T = 1800;
        double rH = 7.7 * Kmh, rB = 0.02 * Kmh, vls = 2.8 * Kmh;
        LevelSetCore ls = Setup(g, [(75, -1200, 25)], 0.5 * (rH + rB), 0.5 * (rH - rB), 0.19 * Kmh, -1, 0);
        for (int k = 0; k < ls.N; k++)
        {
            double x = g.X0 + k % g.Nx * g.CellSize;
            if (x < 15 || x > 150) (ls.SA2[k], ls.SB2[k], ls.SC[k]) = (0, 0, 0);
            else (ls.SVls[k], ls.STx[k], ls.STy[k]) = ((float)vls, 0, 1);
        }

        // Act
        Run(ls, T);

        // Assert
        double rate = (Crossing(ls, g, 75, -1200, 0, 1, 2500) - 25) / T / Kmh;
        Assert.IsGreaterThan(2.8 * 0.9, rate);
        Assert.IsLessThan(2.8 * 1.1, rate);
    }

    /// <summary>What:  a small circle stepped at the bound and a point ignition both keep the analytic radius.
    /// Why:   a young fire would grow at the wrong speed.
    /// ELI18: A small fire stays round and has the right size.</summary>
    [TestMethod]
    [TestCategory("LevelSet")]
    public void Advance_SmallCircles_AnalyticRadius()
    {
        // Arrange
        GridSpec small = Grid(1600, 20);
        LevelSetCore a = Setup(small, [(0, 0, 150)], 1, 0, 1, 0, 1);
        GridSpec point = Grid(2400, 20);
        LevelSetCore b = Setup(point, [(0, 0, 15)], 1, 0, 1, 0, 1);
        const double R = 915;

        // Act
        Run(a, 400);
        Run(b, 900);

        // Assert
        Assert.IsLessThan(0.02, Math.Abs(Crossing(a, small, 0, 0, 1, 0, 780) / 550 - 1));
        Assert.IsLessThan(0.02, Math.Abs(Crossing(b, point, 0, 0, 1, 0, 1150) / R - 1));
        Assert.IsLessThan(0.025, Math.Abs(Crossing(b, point, 0, 0, Math.Sqrt(0.5), Math.Sqrt(0.5), 1150) / R - 1));
        Assert.IsLessThan(0.05, Math.Abs(BurntArea(b, point) / (Math.PI * R * R) - 1));
    }
}
