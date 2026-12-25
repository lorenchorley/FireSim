namespace Fs.Reference.Coupled;

/// <summary>Arrival times read at the corners between cells, to compare lattices whose centres do not lie on each other.</summary>
public static class Arrivals
{
    /// <summary>
    /// Arrival at the corner between the cells i - 1 and i, j - 1 and j: the cubic through the 16 cells around it. Next to the first burning area (0) or to ground that was not reached
    /// (infinity) the arrival has a kink there: then the parabolic surface that fits best the cells that burnt later than 0. Not reached when one of the four nearest was not reached;
    /// 0 when at least two of them burnt from the start.
    /// </summary>
    public static double Corner(Func<int, int, double> arrival, int nx, int ny, int i, int j)
    {
        double cubic = 0; int start = 0, n = 0; bool all = true;
        // sums for the fit of 1, x, y, xx, xy, yy
        var m = new double[6, 7]; Span<double> f = stackalloc double[6];
        for (int q = -2; q < 2; q++)
            for (int p = -2; p < 2; p++)
            {
                bool inside = i + p >= 0 && j + q >= 0 && i + p < nx && j + q < ny, middle = p is -1 or 0 && q is -1 or 0;
                double a = inside ? arrival(i + p, j + q) : double.PositiveInfinity;
                if (middle) { if (!double.IsFinite(a)) return double.PositiveInfinity; if (a <= 0) start++; }
                cubic += (p is -1 or 0 ? 9 : -1) * (q is -1 or 0 ? 9 : -1) / 256.0 * a;
                if (!(a > 0 && double.IsFinite(a))) { all = false; continue; }
                double x = p + 0.5, y = q + 0.5; n++;
                f[0] = 1; f[1] = x; f[2] = y; f[3] = x * x; f[4] = x * y; f[5] = y * y;
                for (int r = 0; r < 6; r++) { for (int c = 0; c < 6; c++) m[r, c] += f[r] * f[c]; m[r, 6] += f[r] * a; }
            }
        if (all) return cubic;
        if (start >= 2) return 0;
        // too few cells for a parabolic surface: a plane
        int size = n >= 8 ? 6 : 3;
        for (int c = 0; c < size; c++)
        {
            int best = c;
            for (int r = c + 1; r < size; r++) if (Math.Abs(m[r, c]) > Math.Abs(m[best, c])) best = r;
            if (Math.Abs(m[best, c]) < 1e-9) return double.PositiveInfinity;
            for (int k = 0; k < 7; k++) (m[c, k], m[best, k]) = (m[best, k], m[c, k]);
            for (int r = 0; r < size; r++) if (r != c) { double w = m[r, c] / m[c, c]; for (int k = c; k < 7; k++) m[r, k] -= w * m[c, k]; }
        }
        return Math.Max(0, m[0, 6] / m[0, 0]);
    }
}
