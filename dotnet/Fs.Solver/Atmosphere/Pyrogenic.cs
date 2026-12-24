// src/atmosphere/pyrogenic.ts: the pyrogenic potential of the fast tier. The solve is Fs.Kernel.PyrogenicKernel.
namespace Fs.Solver.Atmosphere;

public sealed class PyrogenicPotential
{
    readonly PyrogenicKernel _kernel;

    public GridSpec Fire { get; }
    public int Nx => _kernel.Nx;
    public int Ny => _kernel.Ny;
    public double H => _kernel.H;
    /// <summary>Potential (m2/s) on the coarse grid and u_p on the fire grid.</summary>
    public double[] Psi => _kernel.Psi;
    public float[] Up => _kernel.Up;
    public float[] Vp => _kernel.Vp;

    public PyrogenicPotential(GridSpec fire)
    {
        Fire = fire;
        _kernel = new PyrogenicKernel(fire.Nx, fire.Ny, fire.CellSize, AtmosParams.PyroK, AtmosParams.PyroMax);
    }

    /// <summary>Solve for the heat-flux field (kW/m2, fire grid) and refresh u_p.</summary>
    public void Solve(float[] qFire) => _kernel.Solve(qFire, KernelExec.Vec);
}
