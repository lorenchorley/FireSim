namespace Fs.Reference.Coupled;

/// <summary>
/// Wind that a fire makes (m/s) on a lattice around the centre of its first burning circle, read the same way whichever program made it (DESIGN.md section 11).
/// Places are metres from that centre, x along the wind. <paramref name="x0"/> and <paramref name="y0"/> are the centre of the first cell.
/// </summary>
public sealed class WindMap(IReadOnlyList<double> u, IReadOnlyList<double> v, int nx, int ny, double cell, double x0, double y0)
{
    /// <summary>The part of the wind towards the centre, by straight lines between the centres of four cells.</summary>
    public double Towards(double x, double y)
    {
        double p = (x - x0) / cell, q = (y - y0) / cell; int i = (int)Math.Floor(p), j = (int)Math.Floor(q);
        if (i < 0 || j < 0 || i >= nx - 1 || j >= ny - 1) return double.NaN;
        p -= i; q -= j; int o = j * nx + i;
        double Read(IReadOnlyList<double> a) => (1 - q) * ((1 - p) * a[o] + p * a[o + 1]) + q * ((1 - p) * a[o + nx] + p * a[o + nx + 1]);
        return -(Read(u) * x + Read(v) * y) / Math.Sqrt(x * x + y * y);
    }

    /// <summary>Against the wind, to the side (mean of both), down the wind, and the mean of 24 directions: positive when air flows in towards the fire.</summary>
    public (double Upwind, double Side, double Downwind, double All) Ring(double radius)
    {
        double all = 0;
        for (int n = 0; n < 24; n++) all += Towards(radius * Math.Cos(n * Math.PI / 12), radius * Math.Sin(n * Math.PI / 12)) / 24;
        return (Towards(-radius, 0), 0.5 * (Towards(0, radius) + Towards(0, -radius)), Towards(radius, 0), all);
    }
}
