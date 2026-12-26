namespace Fs.Reference.Fire;

/// <summary>
/// Makes phi the true distance to the front again, and the band with it: points are found on the front of a bicubic surface through phi, then for each cell the closest
/// point of the front by Newton's method (Chopp 2001; Saye 2014).
/// </summary>
public sealed partial class FrontSolver
{
    double[]? near;      // squared distance to the nearest point found so far, in cells
    int[]? nearest;
    readonly List<(double X, double Y)> points = [];

    /// <summary>Cells whose closest point was not found by Newton's method in the last rebuild: they take the distance to the nearest point found on the front.</summary>
    public int Fallbacks { get; private set; }
    public long AllFallbacks { get; private set; }

    public void Rebuild()
    {
        near ??= NewFilled(double.PositiveInfinity);
        nearest ??= new int[phi.Length];
        FindPoints();
        int reach = Options.Band + Shell;
        int i0 = stride, i1 = -1, j0 = rows, j1 = -1;
        for (int n = 0; n < points.Count; n++)
        {
            var (x, y) = points[n];
            int a = Math.Max(0, (int)Math.Ceiling(x - reach)), b = Math.Min(stride - 1, (int)Math.Floor(x + reach));
            int c = Math.Max(0, (int)Math.Ceiling(y - reach)), d = Math.Min(rows - 1, (int)Math.Floor(y + reach));
            if (a < i0) i0 = a; if (b > i1) i1 = b; if (c < j0) j0 = c; if (d > j1) j1 = d;
            for (int j = c; j <= d; j++)
            {
                double dy = j - y, dy2 = dy * dy; int o = j * stride + a;
                for (int i = a; i <= b; i++, o++)
                {
                    double dx = i - x, r = dx * dx + dy2;
                    if (r < near[o]) { near[o] = r; nearest[o] = n; }
                }
            }
        }

        // distances from the old phi, which must not change before all are known
        var cells = new List<int>();
        for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) { int o = j * stride + i; if (near[o] <= (double)reach * reach) cells.Add(o); }
        var list = cells.ToArray();
        var value = new double[list.Length];
        var missed = new int[list.Length];
        Over(list.Length, (a, b) =>
        {
            for (int n = a; n < b; n++)
            {
                int o = list[n]; var p = points[nearest[o]];
                double d = Closest(o % stride, o / stride, p.X, p.Y, Math.Sqrt(near[o]), out bool found);
                if (!found) missed[n] = 1;
                value[n] = (phi[o] > 0 ? d : -d) * Cell;
            }
        });
        Fallbacks = missed.Sum(); AllFallbacks += Fallbacks;

        for (int n = 0; n < phi.Length; n++) phi[n] = phi[n] > 0 ? far : -far;
        for (int n = 0; n < list.Length; n++) phi[list[n]] = value[n];
        for (int j = Math.Max(0, j0); j <= j1; j++) Array.Fill(near, double.PositiveInfinity, j * stride + i0, i1 - i0 + 1);

        // the band: cells inside the lattice within reach of the front
        double width = Options.Band * Cell;
        count = 0;
        if (band.Length < list.Length) { int size = list.Length * 3 / 2; band = new int[size]; l1 = new double[size]; l2 = new double[size]; l3 = new double[size]; l4 = new double[size]; speeds = new Speed[size]; }
        for (int n = 0; n < list.Length; n++)
        {
            int o = list[n], i = o % stride - Rim, j = o / stride - Rim;
            if (i < 0 || j < 0 || i >= Nx || j >= Ny || Math.Abs(phi[o]) > width) continue;
            band[count++] = o;
            if ((i == 0 || j == 0 || i == Nx - 1 || j == Ny - 1) && phi[o] <= width) ReachedEdge = true;
        }
        if (Options.Block > 1) BlocksPassedByRebuild();
        Array.Copy(phi, stage, phi.Length);
        moved = 0; speedsKnown = false; Rebuilds++;
    }

    /// <summary>
    /// A rebuild keeps the side of every cell, but the value at a corner between cells may go through 0 by it. No step sees that crossing, so it is recorded here;
    /// without this the place never got a time.
    /// </summary>
    void BlocksPassedByRebuild()
    {
        int b = Options.Block, nx = Nx / b;
        for (int n = 0; n < count; n++)
        {
            int o = band[n], j = o / stride - Rim, i = o % stride - Rim, k = j / b * nx + i / b;
            if (i % b == b / 2 && j % b == b / 2 && double.IsPositiveInfinity(blocks[k]) && Corner(phi, o) <= 0) blocks[k] = Time;
        }
    }

    double[] NewFilled(double v) { var a = new double[phi.Length]; Array.Fill(a, v); return a; }

    /// <summary>Points on the front, in cell units of the stored array: from five starts in every square whose corners differ in sign.</summary>
    void FindPoints()
    {
        points.Clear();
        ReadOnlySpan<double> sx = [0.5, 0.2, 0.8, 0.2, 0.8], sy = [0.5, 0.2, 0.2, 0.8, 0.8];
        for (int j = 1; j < rows - 2; j++)
            for (int i = 1; i < stride - 2; i++)
            {
                int o = j * stride + i;
                bool a = phi[o] > 0;
                if (a == phi[o + 1] > 0 && a == phi[o + stride] > 0 && a == phi[o + stride + 1] > 0) continue;
                int before = points.Count;
                for (int s = 0; s < 5; s++)
                {
                    double x = sx[s], y = sy[s]; bool good = false;
                    for (int it = 0; it < 20; it++)
                    {
                        Surface(i, j, x, y, out double p, out double gx, out double gy, out _, out _, out _);
                        double g2 = gx * gx + gy * gy;
                        if (!(g2 > 0)) break;
                        double q = p / g2; x -= q * gx; y -= q * gy;
                        if (Math.Abs(x - 0.5) > 1.5 || Math.Abs(y - 0.5) > 1.5) break;
                        if (q * q * g2 < 1e-24) { good = true; break; }
                    }
                    if (good && x >= -0.01 && x <= 1.01 && y >= -0.01 && y <= 1.01) points.Add((i + x, j + y));
                }
                if (points.Count > before) continue;
                // a sharp corner: take the crossings on the sides
                void Side(int p, int q, double x, double y, bool alongX)
                {
                    if (phi[p] > 0 == phi[q] > 0) return;
                    double t = phi[p] / (phi[p] - phi[q]);
                    points.Add((x + (alongX ? t : 0), y + (alongX ? 0 : t)));
                }
                Side(o, o + 1, i, j, true); Side(o + stride, o + stride + 1, i, j + 1, true); Side(o, o + stride, i, j, false); Side(o + 1, o + 1 + stride, i + 1, j, false);
            }
    }

    /// <summary>Value (in cells), slope and curvature of the bicubic through the 4 by 4 values around square (i, j) at (x, y) in the square.</summary>
    void Surface(int i, int j, double x, double y, out double p, out double gx, out double gy, out double hxx, out double hxy, out double hyy)
    {
        Span<double> wx = stackalloc double[12], wy = stackalloc double[12];
        Weights(x, wx); Weights(y, wy);
        p = gx = gy = hxx = hxy = hyy = 0;
        for (int b = 0; b < 4; b++)
        {
            int o = (j - 1 + b) * stride + i - 1;
            double v = 0, d = 0, e = 0;
            for (int a = 0; a < 4; a++) { double f = phi[o + a]; v += wx[a] * f; d += wx[4 + a] * f; e += wx[8 + a] * f; }
            p += wy[b] * v; gx += wy[b] * d; gy += wy[4 + b] * v; hxx += wy[b] * e; hxy += wy[4 + b] * d; hyy += wy[8 + b] * v;
        }
        double inv = 1 / Cell;
        p *= inv; gx *= inv; gy *= inv; hxx *= inv; hxy *= inv; hyy *= inv;
    }

    /// <summary>Weights of the cubic through the points -1, 0, 1, 2: value, first and second derivative.</summary>
    static void Weights(double s, Span<double> w)
    {
        double s2 = s * s, s3 = s2 * s;
        w[0] = (-s3 + 3 * s2 - 2 * s) / 6; w[1] = (s3 - 2 * s2 - s + 2) / 2; w[2] = (-s3 + s2 + 2 * s) / 2; w[3] = (s3 - s) / 6;
        w[4] = (-3 * s2 + 6 * s - 2) / 6; w[5] = (3 * s2 - 4 * s - 1) / 2; w[6] = (-3 * s2 + 2 * s + 2) / 2; w[7] = (3 * s2 - 1) / 6;
        w[8] = 1 - s; w[9] = 3 * s - 2; w[10] = 1 - 3 * s; w[11] = s;
    }

    /// <summary>Distance in cells from the centre (cx, cy) to the front, by Newton's method on: y - c + m·grad p = 0, p(y) = 0, from a point already on the front.</summary>
    double Closest(int cx, int cy, double x, double y, double first, out bool found)
    {
        double sx = x, sy = y, m = 0; int i = 0, j = 0; found = false;
        for (int it = 0; it < 12; it++)
        {
            // between two squares the slope of the surface jumps a little: after some steps the square is kept, or the search could go to and fro for ever
            if (it < 5) { i = Math.Clamp((int)Math.Floor(x), 1, stride - 3); j = Math.Clamp((int)Math.Floor(y), 1, rows - 3); }
            Surface(i, j, x - i, y - j, out double p, out double gx, out double gy, out double hxx, out double hxy, out double hyy);
            if (it == 0) { double g2 = gx * gx + gy * gy; if (!(g2 > 0)) return first; m = ((cx - x) * gx + (cy - y) * gy) / g2; }
            double r1 = x - cx + m * gx, r2 = y - cy + m * gy, a = 1 + m * hxx, b = m * hxy, d = 1 + m * hyy;
            // [a b gx; b d gy; gx gy 0]·(dx, dy, dm) = -(r1, r2, p)
            double det = -a * gy * gy + 2 * b * gx * gy - d * gx * gx;
            if (!(Math.Abs(det) > 1e-12)) return first;
            double dx = (gy * gy * r1 - gx * gy * r2 + (d * gx - b * gy) * p) / det, dy = (gx * gx * r2 - gx * gy * r1 + (a * gy - b * gx) * p) / det;
            double dm = ((d * gx - b * gy) * r1 + (a * gy - b * gx) * r2 + (b * b - a * d) * p) / det;
            x += dx; y += dy; m += dm;
            if (Math.Abs(x - sx) > 2 || Math.Abs(y - sy) > 2) return first;
            double step = dx * dx + dy * dy;
            if (step < 1e-22)
            {
                double r = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                if (r > first + 1e-6) return first;
                found = true; return r;
            }
        }
        return first;
    }
}
