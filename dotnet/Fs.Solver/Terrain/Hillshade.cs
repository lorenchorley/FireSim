// src/terrain/hillshade.ts: hillshade of the terrain.
namespace Fs.Solver.Terrain;

using Terrain = Fs.Solver.Core.Terrain;

public enum HillshadeWeighting
{
    [Wire("aspect")] Aspect,
    [Wire("equal")] Equal,
}

public sealed class MultiHillshadeOptions
{
    public double[]? Azimuths { get; set; }
    public double? Elevation { get; set; }
    public double? ZFactor { get; set; }
    public HillshadeWeighting? Weighting { get; set; }
}

public static class Hillshades
{
    /// <summary>Light direction unit vector (east, north, up) from a compass azimuth and elevation angle (deg).</summary>
    static (double X, double Y, double Z) LightVector(double azimuthDeg, double elevationDeg)
    {
        double a = azimuthDeg * Units.Deg;
        double e = elevationDeg * Units.Deg;
        return (FsMath.Sin(a) * FsMath.Cos(e), FsMath.Cos(a) * FsMath.Cos(e), FsMath.Sin(e));
    }

    /// <summary>Single-light hillshade, 0 to 1.</summary>
    public static float[] Hillshade(Terrain terrain, double azimuth = 315, double elevation = 45, double zFactor = 1)
    {
        float[] dzdx = terrain.Dzdx, dzdy = terrain.Dzdy;
        int n = dzdx.Length;
        var @out = new float[n];
        var (lx, ly, lz) = LightVector(azimuth, elevation);
        for (int k = 0; k < n; k++)
        {
            double p = dzdx[k] * zFactor;
            double q = dzdy[k] * zFactor;
            double v = (lz - p * lx - q * ly) / Math.Sqrt(1 + p * p + q * q);
            @out[k] = (float)(v > 0 ? v : 0);
        }
        return @out;
    }

    /// <summary>Multi-directional, aspect-weighted hillshade, 0 to 1.</summary>
    public static float[] MultiHillshade(Terrain terrain, MultiHillshadeOptions? opts = null)
    {
        double[] azimuths = opts?.Azimuths is { Length: > 0 } given ? given : [225, 270, 315, 360];
        double elevation = opts?.Elevation ?? 30;
        double zf = opts?.ZFactor ?? 1;
        bool aspectWeighted = (opts?.Weighting ?? HillshadeWeighting.Aspect) == HillshadeWeighting.Aspect;
        float[] dzdx = terrain.Dzdx, dzdy = terrain.Dzdy;
        int n = dzdx.Length;
        int m = azimuths.Length;
        var lights = new (double X, double Y, double Z)[m];
        // Horizontal unit vectors of each light, for the cos2 weights.
        var hx = new double[m];
        var hy = new double[m];
        for (int d = 0; d < m; d++)
        {
            lights[d] = LightVector(azimuths[d], elevation);
            hx[d] = FsMath.Sin(azimuths[d] * Units.Deg);
            hy[d] = FsMath.Cos(azimuths[d] * Units.Deg);
        }
        var @out = new float[n];
        for (int k = 0; k < n; k++)
        {
            double p = dzdx[k] * zf;
            double q = dzdy[k] * zf;
            double g2 = p * p + q * q;
            double inv = 1 / Math.Sqrt(1 + g2);
            double acc = 0;
            double wsum = 0;
            for (int d = 0; d < m; d++)
            {
                var l = lights[d];
                double v = (l.Z - p * l.X - q * l.Y) * inv;
                if (v < 0) v = 0;
                // Equal weights on flat cells.
                double w = 1;
                if (aspectWeighted && g2 > 1e-12)
                {
                    double c = p * hx[d] + q * hy[d];
                    w = (c * c) / g2 + 1e-3;
                }
                acc += w * v;
                wsum += w;
            }
            @out[k] = (float)(acc / wsum);
        }
        return @out;
    }
}
