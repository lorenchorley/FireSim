// src/core/rng.ts: the seeded generator (mulberry32) of every random draw of a run.
namespace Fs.Solver.Core;

public sealed class Rng
{
    private uint _s;

    public Rng(double seed = 1)
    {
        uint s = FsConv.ToUint32(seed);
        _s = s != 0 ? s : 0x9e3779b9;
    }

    /// <summary>The 32-bit state; checkpoints save and restore it.</summary>
    public uint State
    {
        get => _s;
        set => _s = value;
    }

    /// <summary>Uniform in [0, 1).</summary>
    public double Next()
    {
        unchecked
        {
            uint t = _s += 0x6d2b79f5;
            t = (t ^ (t >> 15)) * (t | 1);
            t ^= t + (t ^ (t >> 7)) * (t | 61);
            return (t ^ (t >> 14)) / 4294967296.0;
        }
    }

    public double Range(double lo, double hi) => lo + (hi - lo) * Next();

    public int Int(int n) => FsConv.ToInt32(Math.Floor(Next() * n));

    /// <summary>Standard normal via Box–Muller.</summary>
    public double Normal()
    {
        double u = 0;
        while (u == 0) u = Next();
        double v = Next();
        return Math.Sqrt(-2 * FsMath.Log(u)) * FsMath.Cos(2 * Math.PI * v);
    }

    /// <summary>Log-normal with given median and geometric standard deviation (sigma of ln).</summary>
    public double LogNormal(double median, double sigmaLn) => median * FsMath.Exp(sigmaLn * Normal());

    /// <summary>Poisson-distributed count (Knuth for small means, normal approximation for large).</summary>
    public double Poisson(double mean)
    {
        if (mean <= 0) return 0;
        if (mean > 30) return Math.Max(0, FsConv.Round(mean + Math.Sqrt(mean) * Normal()));
        double L = FsMath.Exp(-mean);
        double k = 0;
        double p = 1;
        do
        {
            k++;
            p *= Next();
        }
        while (p > L);
        return k - 1;
    }
}
