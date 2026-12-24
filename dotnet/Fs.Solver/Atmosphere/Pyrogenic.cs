// src/atmosphere/pyrogenic.ts: the pyrogenic potential of the fast tier.
// Kernel to call: Fs.Kernel.Pyrogenic.PyrogenicKernel (same psi, up, vp).
namespace Fs.Solver.Atmosphere;

public sealed class PyrogenicPotential
{
    public GridSpec Fire { get; }
    public int Nx { get; }
    public int Ny { get; }
    public double H { get; }
    public double[] Psi => throw new NotImplementedException();
    public float[] Up => throw new NotImplementedException();
    public float[] Vp => throw new NotImplementedException();

    public PyrogenicPotential(GridSpec fire) => throw new NotImplementedException();

    public void Solve(float[] qFire) => throw new NotImplementedException();
}
