using Fs.Reference.Fire;

namespace Fs.Reference.Coupled;

/// <summary>
/// A map of arrival times (s, infinity or NaN = not reached) around the centre of a first burning circle, read the same way whichever program made it (DESIGN.md section 10).
/// Places are metres from that centre, x along the wind. <paramref name="x0"/> and <paramref name="y0"/> are the centre of the first cell.
/// </summary>
public sealed class ArrivalMap(IReadOnlyList<double> arrival, int nx, int ny, double cell, double x0, double y0, double radius)
{
    /// <summary>
    /// Arrival between the centres of four cells, by straight lines; infinity when one was not reached. Cells that burnt from the start have no time of their own: they get a time before 0,
    /// from their depth inside the circle and the slowness of the other cells of the four, so that the map has no kink at the circle.
    /// </summary>
    public double At(double x, double y)
    {
        double p = (x - x0) / cell, q = (y - y0) / cell; int i = (int)Math.Floor(p), j = (int)Math.Floor(q);
        if (i < 0 || j < 0 || i >= nx - 1 || j >= ny - 1) return double.PositiveInfinity;
        p -= i; q -= j;
        Span<double> t = stackalloc double[4], d = stackalloc double[4]; double times = 0, ways = 0;
        for (int c = 0; c < 4; c++)
        {
            int ii = i + (c & 1), jj = j + (c >> 1);
            t[c] = arrival[jj * nx + ii];
            if (!double.IsFinite(t[c])) return double.PositiveInfinity;
            double cx = x0 + ii * cell, cy = y0 + jj * cell;
            d[c] = Math.Sqrt(cx * cx + cy * cy) - radius;
            if (t[c] > 0) { times += t[c]; ways += Math.Max(0, d[c]); }
        }
        if (times == 0) return 0;
        if (ways > 0) for (int c = 0; c < 4; c++) if (t[c] <= 0) t[c] = Math.Min(0, d[c]) * times / ways;
        return (1 - q) * ((1 - p) * t[0] + p * t[1]) + q * ((1 - p) * t[2] + p * t[3]);
    }

    /// <summary>
    /// The size at a time can be read: all cells beside the front of that time have a time of arrival. If not, the run must go on for longer. Without this a slow flank or back was cut off
    /// at the last cell that had burnt, and the fire looked too small, most of all with large cells.
    /// </summary>
    public bool Whole(double time) => Gap(time) == null;

    /// <summary>First place beside the front of a time that has no time of arrival (degrees from the wind, metres from the centre); null when there is none.</summary>
    public (double Degrees, double Distance)? Gap(double time)
    {
        for (int n = 0; n < Rays; n++)
        {
            double a = 2 * Math.PI * n / Rays, r = Reach(a, time) + 1;
            if (!double.IsFinite(At(r * Math.Cos(a), r * Math.Sin(a)))) return (360.0 * n / Rays, r);
        }
        return null;
    }

    /// <summary>The arrival times of a front in a given wind, which goes on until the size at a time can be read.</summary>
    public static ArrivalMap Of(FrontSolver front, ISpeedField speeds, (double X, double Y) centre, double radius, double time)
    {
        for (double end = Math.Max(front.Time, time) + 60; ; end += 60)
        {
            front.AdvanceTo(end, speeds);
            var map = new ArrivalMap([.. Enumerable.Range(0, front.Nx * front.Ny).Select(k => front.Arrival(k % front.Nx, k / front.Nx))], front.Nx, front.Ny, front.Cell,
                front.X(0) - centre.X, front.Y(0) - centre.Y, radius);
            if (map.Whole(time)) return map;
            if (end > time + 3600) throw new InvalidOperationException($"the cells beside the front of {time} s are not reached at {map.Gap(time)} (degrees, m) after {end:F0} s");
        }
    }

    const int Rays = 720;

    /// <summary>Distance of the front from the centre at a time (s), in a direction (radians from the wind). It is right only when the map is <see cref="Whole"/> at that time.</summary>
    public double Reach(double angle, double time)
    {
        const double step = 1; double c = Math.Cos(angle), s = Math.Sin(angle), r = radius, before = 0;
        while (true)
        {
            double t = At((r + step) * c, (r + step) * s);
            if (!(t <= time)) return double.IsFinite(t) ? r + step * Math.Clamp((time - before) / (t - before), 0, 1) : r;
            r += step; before = t;
        }
    }

    /// <summary>Burnt area (ha), distance of the head from the centre and greatest width across the wind (m) at a time.</summary>
    public (double Hectares, double Head, double Width) Shape(double time)
    {
        const int rays = Rays; double area = 0, head = 0, left = 0, right = 0;
        for (int n = 0; n < rays; n++)
        {
            double a = 2 * Math.PI * n / rays, r = Reach(a, time);
            area += Math.PI / rays * r * r; head = Math.Max(head, r * Math.Cos(a)); left = Math.Max(left, r * Math.Sin(a)); right = Math.Max(right, -r * Math.Sin(a));
        }
        return (area / 10_000, head, left + right);
    }

    /// <summary>The places of DESIGN.md section 10: 24 directions, every 10 m from 70 m on.</summary>
    public static IEnumerable<(double X, double Y)> Places()
    {
        for (int n = 0; n < 24; n++) for (double r = 70; r <= 600; r += 10) yield return (r * Math.Cos(n * Math.PI / 12), r * Math.Sin(n * Math.PI / 12));
    }

    /// <summary>Size of the difference of the arrival at the places that both maps reach after 0 and before a time: mean and 90 % value (s), the same as shares of the arrival in the second map, the mean with its sign.</summary>
    public static (double Mean, double Ninety, double MeanShare, double NinetyShare, double Signed, int Count) Difference(ArrivalMap a, ArrivalMap b, double until)
    {
        var d = new List<double>(); var share = new List<double>(); double signed = 0;
        foreach (var (x, y) in Places())
        {
            double s = a.At(x, y), t = b.At(x, y);
            if (!(s > 0 && t > 0 && s <= until && t <= until)) continue;
            d.Add(Math.Abs(s - t)); share.Add(Math.Abs(s - t) / t); signed += s - t;
        }
        if (d.Count == 0) return (double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, 0);
        d.Sort(); share.Sort(); int at = (int)Math.Ceiling(0.9 * d.Count) - 1;
        return (d.Average(), d[at], share.Average(), share[at], signed / d.Count, d.Count);
    }
}
