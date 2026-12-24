// Geometry of the fuel brush, fire-line and wind tools. From src/ui/brushGeometry.ts. A point is (X, Y), as in the shared types.
namespace Fs.App;

public static class BrushGeometry
{
    public static double SignedArea(IReadOnlyList<(double X, double Y)> poly)
    {
        double a = 0;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++) a += (poly[j].X - poly[i].X) * (poly[j].Y + poly[i].Y);
        return a / 2;
    }

    public static double PolygonArea(IReadOnlyList<(double X, double Y)> poly) => Math.Abs(SignedArea(poly));

    public static double PolylineLength(IReadOnlyList<(double X, double Y)> pts)
    {
        double length = 0;
        for (var i = 1; i < pts.Count; i++) length += double.Hypot(pts[i].X - pts[i - 1].X, pts[i].Y - pts[i - 1].Y);
        return length;
    }

    public static List<(double X, double Y)> CirclePolygon(double cx, double cy, double r, int segments = 32)
    {
        var n = Math.Max(3, segments);
        var rv = r * Math.Sqrt(2 * Math.PI / (n * Math.Sin(2 * Math.PI / n)));
        var output = new List<(double X, double Y)>(n);
        for (var s = 0; s < n; s++)
        {
            var a = 2 * Math.PI * s / n;
            output.Add((cx + rv * Math.Cos(a), cy + rv * Math.Sin(a)));
        }

        return output;
    }

    private static double DistToSegment(double px, double py, (double X, double Y) a, (double X, double Y) b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var l2 = dx * dx + dy * dy;
        var t = l2 > 0 ? ((px - a.X) * dx + (py - a.Y) * dy) / l2 : 0;
        t = t < 0 ? 0 : t > 1 ? 1 : t;
        return double.Hypot(px - (a.X + t * dx), py - (a.Y + t * dy));
    }

    public static List<(double X, double Y)> SimplifyPolyline(IReadOnlyList<(double X, double Y)> pts, double tolerance)
    {
        if (pts.Count <= 2) return [.. pts];
        var keep = new bool[pts.Count];
        keep[0] = keep[^1] = true;
        var stack = new Stack<(int S, int E)>();
        stack.Push((0, pts.Count - 1));
        while (stack.Count > 0)
        {
            var (s, e) = stack.Pop();
            double maxD = 0;
            var idx = -1;
            for (var i = s + 1; i < e; i++)
            {
                var d = DistToSegment(pts[i].X, pts[i].Y, pts[s], pts[e]);
                if (d > maxD) (maxD, idx) = (d, i);
            }

            if (idx >= 0 && maxD > tolerance)
            {
                keep[idx] = true;
                stack.Push((s, idx));
                stack.Push((idx, e));
            }
        }

        return pts.Where((_, i) => keep[i]).ToList();
    }

    public static List<(double X, double Y)> SimplifyRing(IReadOnlyList<(double X, double Y)> ring, double tolerance)
    {
        if (ring.Count <= 4) return [.. ring];
        var far = 0;
        double farD = -1;
        for (var i = 1; i < ring.Count; i++)
        {
            var d = double.Hypot(ring[i].X - ring[0].X, ring[i].Y - ring[0].Y);
            if (d > farD) (farD, far) = (d, i);
        }

        var a = SimplifyPolyline(ring.Take(far + 1).ToList(), tolerance);
        var b = SimplifyPolyline([.. ring.Skip(far), ring[0]], tolerance);
        List<(double X, double Y)> output = [.. a.Take(a.Count - 1), .. b.Take(b.Count - 1)];
        return output.Count >= 3 ? output : [.. ring];
    }

    /// <summary>Outline (counter-clockwise) of the union of discs of the radius along the polyline.</summary>
    public static List<(double X, double Y)> StrokeToPolygon(IReadOnlyList<(double X, double Y)> points, double radius, double cellsPerRadius = 6)
    {
        if (points.Count == 0 || !(radius > 0)) return [];
        if (points.Count == 1 || PolylineLength(points) < radius * 0.25) return CirclePolygon(points[0].X, points[0].Y, radius);
        var cell = radius / cellsPerRadius;
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity, maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        foreach (var p in points)
        {
            minX = Math.Min(minX, p.X);
            minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X);
            maxY = Math.Max(maxY, p.Y);
        }

        var x0 = minX - radius - 2 * cell;
        var y0 = minY - radius - 2 * cell;
        var nx = (int)Math.Ceiling((maxX - minX + 2 * radius + 4 * cell) / cell);
        var ny = (int)Math.Ceiling((maxY - minY + 2 * radius + 4 * cell) / cell);
        if ((long)nx * ny > 4_000_000) return CirclePolygon(points[0].X, points[0].Y, radius);
        var mask = new byte[nx * ny];
        for (var s = 0; s < points.Count - 1; s++)
        {
            var a = points[s];
            var b = points[s + 1];
            var i0 = (int)Math.Max(0, Math.Floor((Math.Min(a.X, b.X) - radius - x0) / cell));
            var i1 = (int)Math.Min(nx - 1, Math.Ceiling((Math.Max(a.X, b.X) + radius - x0) / cell));
            var j0 = (int)Math.Max(0, Math.Floor((Math.Min(a.Y, b.Y) - radius - y0) / cell));
            var j1 = (int)Math.Min(ny - 1, Math.Ceiling((Math.Max(a.Y, b.Y) + radius - y0) / cell));
            for (var j = j0; j <= j1; j++)
                for (var i = i0; i <= i1; i++)
                {
                    var k = j * nx + i;
                    if (mask[k] == 0 && DistToSegment(x0 + (i + 0.5) * cell, y0 + (j + 0.5) * cell, a, b) <= radius) mask[k] = 1;
                }
        }

        var ring = TraceOuterBoundary(mask, nx, ny);
        if (ring.Count < 3) return CirclePolygon(points[0].X, points[0].Y, radius);
        var world = ring.Select(p => (X: x0 + p.X * cell, Y: y0 + p.Y * cell)).ToList();
        var simple = SimplifyRing(world, cell * 0.75);
        if (SignedArea(simple) < 0) simple.Reverse();
        return simple;
    }

    public static List<(double X, double Y)> TraceOuterBoundary(byte[] mask, int nx, int ny)
    {
        bool Filled(int i, int j) => i >= 0 && j >= 0 && i < nx && j < ny && mask[j * nx + i] == 1;
        var start = -1;
        for (var k = 0; k < mask.Length; k++)
            if (mask[k] != 0) { start = k; break; }
        if (start < 0) return [];
        var si = start % nx;
        var sj = start / nx;
        int[] dx = [1, 0, -1, 0];
        int[] dy = [0, 1, 0, -1];
        var x = si;
        var y = sj;
        var d = 0;
        List<(double X, double Y)> output = [(x, y)];
        var maxSteps = 4L * (nx + 1) * (ny + 1);
        for (long step = 0; step < maxSteps; step++)
        {
            x += dx[d];
            y += dy[d];
            if (x == si && y == sj) break;
            var (alI, alJ, arI, arJ) = d switch
            {
                0 => (x, y, x, y - 1),
                1 => (x - 1, y, x, y),
                2 => (x - 1, y - 1, x - 1, y),
                _ => (x, y - 1, x - 1, y - 1),
            };
            var nd = Filled(arI, arJ) ? (d + 3) % 4 : Filled(alI, alJ) ? d : (d + 1) % 4;
            if (nd != d) output.Add((x, y));
            d = nd;
        }

        return output;
    }

    public static bool PointInRing(double x, double y, IReadOnlyList<(double X, double Y)> ring)
    {
        var inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            double xi = ring[i].X, yi = ring[i].Y, xj = ring[j].X, yj = ring[j].Y;
            if (yi > y != yj > y && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
        }

        return inside;
    }

    public static List<(double X, double Y)> ThinPath(IReadOnlyList<(double X, double Y)> pts, double minSpacing)
    {
        if (pts.Count == 0) return [];
        List<(double X, double Y)> output = [pts[0]];
        for (var i = 1; i < pts.Count; i++)
        {
            var p = pts[i];
            var q = output[^1];
            if (double.Hypot(p.X - q.X, p.Y - q.Y) >= minSpacing || i == pts.Count - 1) output.Add(p);
        }

        return output;
    }

    /// <summary>Screen rotation (degrees clockwise) of the local-wind glyph, from a projected downwind point.</summary>
    public static double WindScreenRotation((double X, double Y) at, double dirFrom, (double X, double Y) q, Func<double, double, (double X, double Y)?> project)
    {
        var rad = dirFrom * Math.PI / 180;
        if (project(at.X - 150 * Math.Sin(rad), at.Y - 150 * Math.Cos(rad)) is not { } q2) return dirFrom;
        var dx = q2.X - q.X;
        var dy = q2.Y - q.Y;
        if (double.Hypot(dx, dy) < 2) return dirFrom;
        return Math.Floor(Math.Atan2(-dx, dy) * 180 / Math.PI * 2 + 0.5) / 2;
    }
}
