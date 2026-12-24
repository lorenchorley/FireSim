// src/embers/plume.ts: the plume sources of the fire and the updraught they make.
namespace Fs.Solver.Embers;

public delegate void WindFn(double x, double y, double zAGL, float[] @out);

public sealed class PlumeSources
{
    public int N;
    public double[] X = null!;
    public double[] Y = null!;
    public double[] Z0 = null!;
    public double[] W0 = null!;
    public double[] Alpha = null!;

    public PlumeSources() => throw new NotImplementedException();

    public void Clear() => throw new NotImplementedException();
    public int Push(double x, double y, double z0, double w0, double alpha) => throw new NotImplementedException();
}

public sealed class PlumeField
{
    public bool Active;
    public double LastAlpha;

    public PlumeField(TransportParams? p = null) => throw new NotImplementedException();

    public void Build(PlumeSources src, double dxa, WindFn wind) => throw new NotImplementedException();
    public double Sample(double x, double y, double z) => throw new NotImplementedException();
}
