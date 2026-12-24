// src/fuel/polygon.ts: projected rings, the scanline rasteriser and point in rings.
using Fs.Solver.Terrain;

namespace Fs.Solver.Fuel;

public sealed class Lattice
{
    public required double X0 { get; set; }
    public required double Y0 { get; set; }
    public required double Step { get; set; }
    public required int Nx { get; set; }
    public required int Ny { get; set; }
}

public delegate void SpanFn(int j, int i0, int i1);

/// <summary>A <c>LocalRings</c> is a <c>double[][]</c> (x, y pairs, flat).</summary>
public static class Polygon
{
    /// <summary>Lattice of the cell centres of a grid.</summary>
    public static Lattice CellCentreLattice(GridSpec g) => new() { X0 = g.X0, Y0 = g.Y0, Step = g.CellSize, Nx = g.Nx, Ny = g.Ny };

    /// <summary>Lattice of an s x s sub-point pattern per cell.</summary>
    public static Lattice SubPointLattice(GridSpec g, int s)
    {
        double step = g.CellSize / s;
        double off = ((s - 1) / 2.0) * step;
        return new Lattice { X0 = g.X0 - off, Y0 = g.Y0 - off, Step = step, Nx = g.Nx * s, Ny = g.Ny * s };
    }

    /// <summary>Project rings of (lon, lat) points to local metres. Rings with fewer than <c>minPoints</c> points are dropped.</summary>
    public static double[][] ProjectRings(IReadOnlyList<(double X, double Y)[]> rings, LocalProjection proj, int minPoints = 3)
    {
        var @out = new List<double[]>();
        foreach (var ring in rings)
        {
            if (ring == null || ring.Length < minPoints) continue;
            var a = new double[ring.Length * 2];
            for (int p = 0; p < ring.Length; p++)
            {
                var (x, y) = proj.ToLocal(new LatLon { Lon = ring[p].X, Lat = ring[p].Y });
                a[2 * p] = x;
                a[2 * p + 1] = y;
            }
            @out.Add(a);
        }
        return @out.ToArray();
    }

    /// <summary>Bounding box of local rings (infinite and inverted when empty).</summary>
    public static (double MinX, double MinY, double MaxX, double MaxY) RingsBounds(double[][] rings)
    {
        double xmin = double.PositiveInfinity;
        double ymin = double.PositiveInfinity;
        double xmax = double.NegativeInfinity;
        double ymax = double.NegativeInfinity;
        foreach (double[] r in rings)
        {
            for (int p = 0; p + 1 < r.Length; p += 2)
            {
                double x = r[p];
                double y = r[p + 1];
                if (x < xmin) xmin = x;
                if (x > xmax) xmax = x;
                if (y < ymin) ymin = y;
                if (y > ymax) ymax = y;
            }
        }
        return (xmin, ymin, xmax, ymax);
    }

    /// <summary>Even-odd point-in-polygon over flat local rings.</summary>
    public static bool PointInRings(double x, double y, double[][] rings)
    {
        bool inside = false;
        foreach (double[] ring in rings)
        {
            int np = ring.Length >> 1;
            for (int e = 0, f = np - 1; e < np; f = e++)
            {
                double xa = ring[2 * e];
                double ya = ring[2 * e + 1];
                double xb = ring[2 * f];
                double yb = ring[2 * f + 1];
                if ((ya > y) != (yb > y) && x < ((xb - xa) * (y - ya)) / (yb - ya) + xa) inside = !inside;
            }
        }
        return inside;
    }
}

/// <summary>Scanline fill of a point lattice, even-odd over all rings. Buffers are reused between polygons.</summary>
public sealed class ScanlineRasteriser
{
    int[] _rowCount = new int[256];
    int[] _rowStart = new int[257];
    double[] _xs = new double[1024];

    /// <summary>Fill every lattice point inside the polygon. Returns the number of points filled.</summary>
    public int Rasterise(double[][] rings, Lattice lat, SpanFn fill)
    {
        if (rings.Length == 0) return 0;
        var (_, ymin, _, ymax) = Polygon.RingsBounds(rings);
        double x0 = lat.X0, y0 = lat.Y0, step = lat.Step;
        int nx = lat.Nx, ny = lat.Ny;
        // Rows whose ordinate lies in [ymin, ymax), clipped to the lattice.
        double lowRow = Math.Max(0, Math.Ceiling((ymin - y0) / step) - 1);
        while (lowRow < ny && y0 + lowRow * step < ymin) lowRow++;
        double highRow = Math.Min(ny - 1, Math.Ceiling((ymax - y0) / step));
        while (highRow >= 0 && y0 + highRow * step >= ymax) highRow--;
        if (!(highRow >= lowRow)) return 0;
        int jLo = FsConv.ToInt32(lowRow);
        int jHi = FsConv.ToInt32(highRow);
        int nRows = jHi - jLo + 1;
        if (_rowCount.Length < nRows)
        {
            _rowCount = new int[nRows * 2];
            _rowStart = new int[nRows * 2 + 1];
        }
        int[] cnt = _rowCount;
        Array.Clear(cnt, 0, nRows);

        // Pass 1: count crossings per row. Pass 2: store them.
        int total = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            if (pass == 1)
            {
                int[] st = _rowStart;
                st[0] = 0;
                for (int r = 0; r < nRows; r++) st[r + 1] = st[r] + cnt[r];
                total = st[nRows];
                if (_xs.Length < total) _xs = new double[Math.Max(total, _xs.Length * 2)];
                Array.Clear(cnt, 0, nRows);
            }
            foreach (double[] ring in rings)
            {
                int np = ring.Length >> 1;
                if (np < 2) continue;
                // Include the closing edge only when the ring is not explicitly closed.
                bool closed = ring[0] == ring[2 * np - 2] && ring[1] == ring[2 * np - 1];
                int nEdges = closed ? np - 1 : np;
                for (int e = 0; e < nEdges; e++)
                {
                    int a = 2 * e;
                    int b = e + 1 < np ? a + 2 : 0;
                    double xa = ring[a];
                    double ya = ring[a + 1];
                    double xb = ring[b];
                    double yb = ring[b + 1];
                    if (ya == yb) continue;
                    double lo = ya < yb ? ya : yb;
                    double hi = ya < yb ? yb : ya;
                    // Rows with lo <= y < hi.
                    double r0 = Math.Ceiling((lo - y0) / step) - 1;
                    while (y0 + r0 * step < lo) r0++;
                    double r1 = Math.Ceiling((hi - y0) / step);
                    while (y0 + r1 * step >= hi) r1--;
                    if (r0 < jLo) r0 = jLo;
                    if (r1 > jHi) r1 = jHi;
                    if (!(r1 >= r0)) continue;
                    double slope = (xb - xa) / (yb - ya);
                    int last = FsConv.ToInt32(r1);
                    for (int j = FsConv.ToInt32(r0); j <= last; j++)
                    {
                        int r = j - jLo;
                        if (pass == 0) cnt[r]++;
                        else
                        {
                            double y = y0 + j * step;
                            _xs[_rowStart[r] + cnt[r]] = xa + (y - ya) * slope;
                            cnt[r]++;
                        }
                    }
                }
            }
        }
        if (total == 0) return 0;

        int filled = 0;
        double[] xs = _xs;
        for (int r = 0; r < nRows; r++)
        {
            int s = _rowStart[r];
            int n = cnt[r];
            if (n < 2) continue;
            // Insertion sort (rows usually hold a handful of crossings); a typed sort for long rows.
            if (n <= 32)
            {
                for (int a = s + 1; a < s + n; a++)
                {
                    double v = xs[a];
                    int b = a - 1;
                    while (b >= s && xs[b] > v)
                    {
                        xs[b + 1] = xs[b];
                        b--;
                    }
                    xs[b + 1] = v;
                }
            }
            else JsRules.TypedSort(xs, s, n);
            int j = jLo + r;
            for (int q = s; q + 1 < s + n; q += 2)
            {
                double first = Math.Ceiling((xs[q] - x0) / step);
                double last = Math.Ceiling((xs[q + 1] - x0) / step) - 1;
                // Exact half-open test on the computed ordinates: x_i in [xa, xb).
                while (first > 0 && x0 + (first - 1) * step >= xs[q]) first--;
                while (x0 + first * step < xs[q]) first++;
                while (last >= first && x0 + last * step >= xs[q + 1]) last--;
                if (first < 0) first = 0;
                if (last > nx - 1) last = nx - 1;
                if (!(last >= first)) continue;
                int i0 = FsConv.ToInt32(first);
                int i1 = FsConv.ToInt32(last);
                fill(j, i0, i1);
                filled += i1 - i0 + 1;
            }
        }
        return filled;
    }
}
