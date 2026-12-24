// src/embers/sampling.ts: the fast copy of the generator, the normal table and the class sampling.
namespace Fs.Solver.Embers;

public sealed class FastRng
{
    /// <summary>The 32-bit state (same stream as <see cref="Rng"/>).</summary>
    public uint S;
    public double Spare;

    public FastRng(double state) => throw new NotImplementedException();

    public double Next() => throw new NotImplementedException();
    public double Range(double lo, double hi) => throw new NotImplementedException();
    public double Normal() => throw new NotImplementedException();
    public double Poisson(double mean) => throw new NotImplementedException();
}

public sealed class EmberDraw
{
    public required double Vt0 { get; set; }
    public required double TauF { get; set; }
    public required double TauB { get; set; }
    public required double Weight { get; set; }
}

public static class Sampling
{
    public const int NormalTableBits = 12;
    public static int NormalTableSize => throw new NotImplementedException();
    public static double[] NormalTable => throw new NotImplementedException();

    public static double InverseNormalCdf(double p) => throw new NotImplementedException();
    public static double TableNormal(FastRng r) => throw new NotImplementedException();
    /// <summary>A null <paramref name="p"/> is EMBER_PARAMS.</summary>
    public static double NatureTauBDensity(EmberClassParams c, double tau, EmberParams? p = null) => throw new NotImplementedException();
    public static double ProposalMeanTauB(EmberClassParams c, EmberParams? p = null) => throw new NotImplementedException();
    public static double MedianTauB(EmberClassParams c, EmberParams? p = null) => throw new NotImplementedException();
    public static EmberDraw SampleClass(EmberClassParams c, FastRng r, EmberDraw @out, EmberParams? p = null) => throw new NotImplementedException();
}
