// src/core/airPack.ts: the 3-D wind of a view packed into 16-bit integers.
namespace Fs.Solver.Core;

public sealed class PackedWind
{
    public required int Count { get; set; }
    public required (double U, double V, double W) Scale { get; set; }
    public required short[] Q { get; set; }
}

public static class AirPack
{
    public const int WindPackLevels = 32767;
    public const int WindPackBytesPerValue = 2;
    public const int WindPackFixedBytes = 64;
    /// <summary>WIND_PACK_ERROR_PER_SCALE: half a quantum plus the rounding of the float32 read back.</summary>
    public static double WindPackErrorPerScale => 0.5 + WindPackLevels * (1.0 / (1 << 24));

    /// <summary>Null when the arrays are empty or differ in length.</summary>
    public static PackedWind? PackWind(float[] u, float[] v, float[] w)
    {
        int n = u.Length;
        if (n == 0 || v.Length != n || w.Length != n) return null;
        var q = new short[3 * n];
        Span<double> scale = stackalloc double[3];
        for (int c = 0; c < 3; c++)
        {
            float[] f = c == 0 ? u : c == 1 ? v : w;
            double m = 0;
            for (int i = 0; i < n; i++)
            {
                double a = Math.Abs((double)f[i]);
                if (a > m && a != double.PositiveInfinity) m = a; // NaN never compares greater
            }
            if (!(m > 0)) continue;
            double s = m / WindPackLevels;
            double inv = 1 / s;
            scale[c] = s;
            int o = c * n;
            for (int i = 0; i < n; i++)
            {
                double x = f[i];
                q[o + i] = Math.Abs(x) <= m ? FsConv.ToInt16(FsConv.Round(x * inv)) : (short)0;
            }
        }
        return new PackedWind { Count = n, Scale = (scale[0], scale[1], scale[2]), Q = q };
    }

    public static (float[] U, float[] V, float[] W) UnpackWind(PackedWind p)
    {
        int n = p.Count;
        float[] Field(int c, double s)
        {
            var f = new float[n];
            int o = c * n;
            for (int i = 0; i < n; i++) f[i] = (float)(p.Q[o + i] * s);
            return f;
        }
        return (Field(0, p.Scale.U), Field(1, p.Scale.V), Field(2, p.Scale.W));
    }

    public static double PackedWindBytes(PackedWind p) => (double)p.Q.Length * WindPackBytesPerValue + WindPackFixedBytes;

    /// <summary>The most (m/s) a restored u, v and w can differ from the exact ones.</summary>
    public static (double U, double V, double W) WindPackErrorBound(PackedWind p)
        => (p.Scale.U * WindPackErrorPerScale, p.Scale.V * WindPackErrorPerScale, p.Scale.W * WindPackErrorPerScale);
}
