// Small seedable random generator (mulberry32), same draws as src/core/rng.ts. For the demo engine only.
namespace Fs.App.Core;

public sealed class Rng(double seed = 1)
{
    private uint _s = ToUint32(seed) != 0 ? ToUint32(seed) : 0x9e3779b9u;

    private static uint ToUint32(double v) => unchecked((uint)(long)v);

    /// <summary>Uniform in [0, 1).</summary>
    public double Next()
    {
        unchecked
        {
            _s += 0x6d2b79f5u;
            var t = _s;
            t = (t ^ (t >> 15)) * (t | 1u);
            t ^= t + (t ^ (t >> 7)) * (t | 61u);
            return (t ^ (t >> 14)) / 4294967296.0;
        }
    }

    public double Range(double lo, double hi) => lo + (hi - lo) * Next();

    public int Int(int n) => (int)Math.Floor(Next() * n);

    public double Normal()
    {
        double u = 0;
        while (u == 0) u = Next();
        var v = Next();
        return Math.Sqrt(-2 * Math.Log(u)) * Math.Cos(2 * Math.PI * v);
    }

    public double LogNormal(double median, double sigmaLn) => median * Math.Exp(sigmaLn * Normal());
}
