// src/fire/spread/geometry.ts: distances to lines and polygons, the distance transform and connected components.
namespace Fs.Solver.Fire.Spread;

public static class Geometry
{
    /// <summary>Distance (m) from (x, y) to a segment.</summary>
    public static double DistToSegment(double x, double y, double ax, double ay, double bx, double by)
    {
        double dx = bx - ax;
        double dy = by - ay;
        double l2 = dx * dx + dy * dy;
        double t = l2 > 0 ? ((x - ax) * dx + (y - ay) * dy) / l2 : 0;
        t = t < 0 ? 0 : t > 1 ? 1 : t;
        double px = ax + t * dx - x;
        double py = ay + t * dy - y;
        return Math.Sqrt(px * px + py * py);
    }

    /// <summary>Distance (m) from (x, y) to an open polyline (a single vertex is a point).</summary>
    public static double DistToPolyline(double x, double y, IReadOnlyList<(double X, double Y)> pts)
    {
        if (pts.Count == 1) return FsMath.Hypot(x - pts[0].X, y - pts[0].Y);
        double d = double.PositiveInfinity;
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            (double X, double Y) a = pts[i];
            (double X, double Y) b = pts[i + 1];
            double s = DistToSegment(x, y, a.X, a.Y, b.X, b.Y);
            if (s < d) d = s;
        }
        return d;
    }

    /// <summary>Even–odd point-in-polygon test (ring closed implicitly).</summary>
    public static bool PointInPolygon(double x, double y, IReadOnlyList<(double X, double Y)> pts)
    {
        bool inside = false;
        for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
        {
            double xi = pts[i].X;
            double yi = pts[i].Y;
            double xj = pts[j].X;
            double yj = pts[j].Y;
            if ((yi > y) != (yj > y) && x < ((xj - xi) * (y - yi)) / (yj - yi) + xi) inside = !inside;
        }
        return inside;
    }

    /// <summary>Signed distance (m) to a closed polygon: negative inside.</summary>
    public static double SignedDistToPolygon(double x, double y, IReadOnlyList<(double X, double Y)> pts)
    {
        if (pts.Count < 3) return DistToPolyline(x, y, pts);
        double d = double.PositiveInfinity;
        for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
        {
            double s = DistToSegment(x, y, pts[j].X, pts[j].Y, pts[i].X, pts[i].Y);
            if (s < d) d = s;
        }
        return PointInPolygon(x, y, pts) ? -d : d;
    }

    /// <summary>Length (m) of a polyline; <paramref name="closed"/> adds the closing edge.</summary>
    public static double PolylineLength(IReadOnlyList<(double X, double Y)> pts, bool closed = false)
    {
        double l = 0;
        for (int i = 0; i + 1 < pts.Count; i++) l += FsMath.Hypot(pts[i + 1].X - pts[i].X, pts[i + 1].Y - pts[i].Y);
        if (closed && pts.Count > 2) l += FsMath.Hypot(pts[0].X - pts[pts.Count - 1].X, pts[0].Y - pts[pts.Count - 1].Y);
        return l;
    }

    /// <summary>4-connected components of the cells where <paramref name="mask"/> is true, among cells[0..n). Returns the count.</summary>
    public static int LabelComponents4(int nx, int ny, int[] cells, int n, Func<int, bool> mask, int[] labels, int[] stack)
    {
        int count = 0;
        for (int a = 0; a < n; a++)
        {
            int seed = cells[a];
            if (labels[seed] != 0 || !mask(seed)) continue;
            count++;
            int sp = 0;
            stack[sp++] = seed;
            labels[seed] = count;
            while (sp > 0)
            {
                int k = stack[--sp];
                int i = k % nx;
                int j = (k - i) / nx;
                if (i > 0 && labels[k - 1] == 0 && mask(k - 1))
                {
                    labels[k - 1] = count;
                    stack[sp++] = k - 1;
                }
                if (i < nx - 1 && labels[k + 1] == 0 && mask(k + 1))
                {
                    labels[k + 1] = count;
                    stack[sp++] = k + 1;
                }
                if (j > 0 && labels[k - nx] == 0 && mask(k - nx))
                {
                    labels[k - nx] = count;
                    stack[sp++] = k - nx;
                }
                if (j < ny - 1 && labels[k + nx] == 0 && mask(k + nx))
                {
                    labels[k + nx] = count;
                    stack[sp++] = k + nx;
                }
            }
        }
        return count;
    }
}

/// <summary>Exact Euclidean distance transform on a regular grid. All buffers are allocated once.</summary>
public sealed class DistanceTransform
{
    const double Big = 1e20;

    readonly int _nx, _ny;
    readonly double[] _f, _d, _z, _tmp;
    readonly int[] _v;

    public DistanceTransform(int nx, int ny)
    {
        _nx = nx;
        _ny = ny;
        int m = Math.Max(nx, ny);
        _f = new double[m];
        _d = new double[m];
        _v = new int[m];
        _z = new double[m + 1];
        _tmp = new double[nx * ny];
    }

    /// <summary>Distance (m) from every cell to the nearest source cell; infinity everywhere when there is none.</summary>
    public void Compute(Func<int, bool> isSource, double cellSize, float[] @out)
    {
        int nx = _nx, ny = _ny;
        double[] tmp = _tmp, f = _f, d = _d;
        bool any = false;
        // Columns (along j).
        for (int i = 0; i < nx; i++)
        {
            for (int j = 0; j < ny; j++)
            {
                bool s = isSource(j * nx + i);
                if (s) any = true;
                f[j] = s ? 0 : Big;
            }
            Dt1(ny);
            for (int j = 0; j < ny; j++) tmp[j * nx + i] = d[j];
        }
        if (!any)
        {
            Array.Fill(@out, float.PositiveInfinity);
            return;
        }
        // Rows (along i).
        for (int j = 0; j < ny; j++)
        {
            int row = j * nx;
            for (int i = 0; i < nx; i++) f[i] = tmp[row + i];
            Dt1(nx);
            for (int i = 0; i < nx; i++)
            {
                double q = d[i];
                @out[row + i] = q >= Big * 0.5 ? float.PositiveInfinity : (float)(Math.Sqrt(q) * cellSize);
            }
        }
    }

    // 1-D squared distance transform of f[0..n) into d[0..n) (Felzenszwalb and Huttenlocher).
    void Dt1(int n)
    {
        double[] f = _f, d = _d, z = _z;
        int[] v = _v;
        int k = 0;
        // Find the first finite sample; with none, the result is all Big.
        int q0 = 0;
        while (q0 < n && f[q0] >= Big) q0++;
        if (q0 == n)
        {
            for (int q = 0; q < n; q++) d[q] = Big;
            return;
        }
        v[0] = q0;
        z[0] = double.NegativeInfinity;
        z[1] = double.PositiveInfinity;
        for (int q = q0 + 1; q < n; q++)
        {
            double fq = f[q];
            if (fq >= Big) continue;
            double s;
            for (;;)
            {
                double vk = v[k];
                s = (fq + (double)q * q - (f[v[k]] + vk * vk)) / (2.0 * q - 2 * vk);
                if (s <= z[k] && k > 0) k--;
                else break;
            }
            if (s <= z[k])
            {
                // k == 0 and the new parabola dominates everywhere.
                v[0] = q;
                z[0] = double.NegativeInfinity;
                z[1] = double.PositiveInfinity;
                continue;
            }
            k++;
            v[k] = q;
            z[k] = s;
            z[k + 1] = double.PositiveInfinity;
        }
        k = 0;
        for (int q = 0; q < n; q++)
        {
            while (z[k + 1] < q) k++;
            int vk = v[k];
            d[q] = (double)(q - vk) * (q - vk) + f[vk];
        }
    }
}
