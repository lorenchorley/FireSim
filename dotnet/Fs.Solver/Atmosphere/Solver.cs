// src/atmosphere/solver.ts: the multigrid and PCG solver of the elliptic equation.
// Kernels to call: Fs.Kernel.Air (AirRelax for the line relaxation, AirOps for gradient and divergence).
namespace Fs.Solver.Atmosphere;

public sealed class BoundaryMasks
{
    public required byte[] ActiveU { get; set; }
    public required byte[] ActiveV { get; set; }
    public required bool TopActive { get; set; }
}

public enum SolveMethod
{
    [Wire("dc")] Dc,
    [Wire("pcg")] Pcg,
    [Wire("none")] None,
}

public sealed class SolveResult
{
    public required int Iterations { get; set; }
    public required double RelResidual { get; set; }
    public required double Rate { get; set; }
    public required SolveMethod Method { get; set; }
}

public sealed class SolveOptions
{
    public required double Tol { get; set; }
    public int? MinIter { get; set; }
    public required int MaxIter { get; set; }
    public bool? AllowPcg { get; set; }
    public bool? CheckLast { get; set; }
}

public sealed class EllipticSolver
{
    public AtmosGrid G { get; }
    public double Rh;
    public double Rv;
    public BoundaryMasks Masks;
    public bool Singular;

    public EllipticSolver(AtmosGrid g, double Rh, double Rv, BoundaryMasks masks) => throw new NotImplementedException();

    public static BoundaryMasks AllLateralActive(AtmosGrid g, bool topActive) => throw new NotImplementedException();
    public void Reconfigure(double Rh, double Rv, BoundaryMasks masks) => throw new NotImplementedException();
    public (double[] Gu, double[] Gv, double[] Gw) Gradient(double[] phi) => throw new NotImplementedException();
    public void Divergence(float[] u, float[] v, float[] w, double[] @out, double scaleU = 1, double scaleW = 1) => throw new NotImplementedException();
    public void Divergence(double[] u, double[] v, double[] w, double[] @out, double scaleU = 1, double scaleW = 1) => throw new NotImplementedException();
    public void ApplyFull(double[] phi, double[] @out) => throw new NotImplementedException();
    public void Correct(double[] phi, float[] u, float[] v, float[] w, double scale = 1) => throw new NotImplementedException();
    public void Precondition(double[] r, double[] z, bool symmetric = false) => throw new NotImplementedException();
    public void SmoothOnly(double[] r, double[] z, int sweeps) => throw new NotImplementedException();
    public SolveResult Solve(double[] phi, double[] rhs, SolveOptions opts) => throw new NotImplementedException();
    public int LevelCount => throw new NotImplementedException();
}
