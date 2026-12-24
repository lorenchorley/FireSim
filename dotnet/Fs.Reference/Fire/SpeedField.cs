namespace Fs.Reference.Fire;

/// <summary>
/// Speed of the front at one place and time, for any direction (DESIGN.md section 3). For a gradient p of the front function
/// S(p) = c·p + sqrt(pᵀ M p) is |p| times the speed along p/|p|: an ellipse of half axes given by M whose centre moves with c.
/// Metres and seconds on the map. A place that does not burn has all five numbers 0.
/// </summary>
public readonly record struct Speed(double Cx, double Cy, double Mxx, double Mxy, double Myy)
{
    public static readonly Speed None = default;

    public static Speed Circle(double rate) => new(0, 0, rate * rate, 0, rate * rate);

    /// <summary>
    /// The fire ellipse on a slope. <paramref name="head"/>, flank and back rates are measured on the ground (m/s); (ex, ey) is the head direction as a unit vector in the
    /// plane of the ground, whose axes are the map directions tilted onto it; (gx, gy) is the slope dz/dx, dz/dy. The result is the projection on the map.
    /// </summary>
    public static Speed Ellipse(double head, double flank, double back, double ex, double ey, double gx = 0, double gy = 0)
    {
        double f = 0.5 * (head + back), g = 0.5 * (head - back), d = f * f - flank * flank, b2 = flank * flank;
        double cx = g * ex, cy = g * ey, mxx = b2 + d * ex * ex, mxy = d * ex * ey, myy = b2 + d * ey * ey;
        double s2 = gx * gx + gy * gy;
        if (s2 == 0) return new(cx, cy, mxx, mxy, myy);
        // P shortens the uphill part of a vector by the cosine of the slope: P = I - (1 - cos)·n nᵀ, n = uphill on the map
        double q = (1 - 1 / Math.Sqrt(1 + s2)) / s2, pxx = 1 - q * gx * gx, pxy = -q * gx * gy, pyy = 1 - q * gy * gy;
        double axx = pxx * mxx + pxy * mxy, axy = pxx * mxy + pxy * myy, ayx = pxy * mxx + pyy * mxy, ayy = pxy * mxy + pyy * myy;
        return new(pxx * cx + pxy * cy, pxy * cx + pyy * cy, axx * pxx + axy * pxy, axx * pxy + axy * pyy, ayx * pxy + ayy * pyy);
    }

    /// <summary>|p| times the speed along p.</summary>
    public double Along(double px, double py) => Cx * px + Cy * py + Math.Sqrt(Math.Max(0, Mxx * px * px + 2 * Mxy * px * py + Myy * py * py));
}

/// <summary>Where the front gets its speeds. Called from several threads at once: it must only read.</summary>
public interface ISpeedField
{
    /// <summary>The speeds do not change with time (they are then asked for once for each cell).</summary>
    bool Steady { get; }

    /// <param name="nx">outward normal of the front near this place (0, 0 when it is not known)</param>
    Speed At(double x, double y, double time, double nx, double ny);
}

/// <summary>A speed field written as a function, for checks and simple runs.</summary>
public sealed class SpeedFunction(Func<double, double, double, Speed> f, bool steady) : ISpeedField
{
    public bool Steady => steady;
    public Speed At(double x, double y, double time, double nx, double ny) => f(x, y, time);
}
