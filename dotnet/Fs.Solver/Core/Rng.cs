// src/core/rng.ts: the seeded generator (mulberry32) of every random draw of a run.
namespace Fs.Solver.Core;

public sealed class Rng
{
    public Rng(double seed = 1) => throw new NotImplementedException();

    /// <summary>The 32-bit state; checkpoints save and restore it.</summary>
    public uint State
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    public double Next() => throw new NotImplementedException();
    public double Range(double lo, double hi) => throw new NotImplementedException();
    public int Int(int n) => throw new NotImplementedException();
    public double Normal() => throw new NotImplementedException();
    public double LogNormal(double median, double sigmaLn) => throw new NotImplementedException();
    public double Poisson(double mean) => throw new NotImplementedException();
}
