// src/fire/spread/levelSet.ts: the level-set solver of the front.
// Kernel to call: Fs.Kernel.LevelSet.LevelSetCore (evaluate, bound, advance, reinit); setPhi, lowerPhi, commitInserts and setBand are here.
// The TypeScript LevelSetHooks is Fs.Kernel.LevelSet.ILevelSetHooks.
using Fs.Kernel.LevelSet;

namespace Fs.Solver.Fire.Spread;

public sealed class LevelSetCore
{
    /// <summary>How the kernel runs (threads, vector).</summary>
    public KernelExec Exec;

    public int Nx => throw new NotImplementedException();
    public int Ny => throw new NotImplementedException();
    public int N => throw new NotImplementedException();
    public double H => throw new NotImplementedException();
    public double[] Phi => throw new NotImplementedException();
    public double[] PhiS => throw new NotImplementedException();
    public float[] SA2 => throw new NotImplementedException();
    public float[] SB2 => throw new NotImplementedException();
    public float[] SC => throw new NotImplementedException();
    public float[] SEx => throw new NotImplementedException();
    public float[] SEy => throw new NotImplementedException();
    public float[] SVls => throw new NotImplementedException();
    public float[] SJun => throw new NotImplementedException();
    public float[] SBurnt => throw new NotImplementedException();
    public float[] STx => throw new NotImplementedException();
    public float[] STy => throw new NotImplementedException();
    public int[] PrepStamp => throw new NotImplementedException();
    public int Stamp { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
    public int[] Band => throw new NotImplementedException();
    public int BandCount { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
    public byte[] InBand => throw new NotImplementedException();
    public byte[] Touched => throw new NotImplementedException();
    public int SubCount { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
    public double LastBound { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
    public bool Lazy { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
    public ILevelSetHooks Hooks { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }

    /// <summary>A null <paramref name="params"/> is <c>SPREAD_PARAMS.levelSet</c>.</summary>
    public LevelSetCore(GridSpec grid, LevelSetSpreadParams? @params = null) => throw new NotImplementedException();

    public double Far => throw new NotImplementedException();
    public void SetPhi(int k, double v) => throw new NotImplementedException();
    public double LowerPhi(int k, double v) => throw new NotImplementedException();
    public void CommitInserts() => throw new NotImplementedException();
    public void SetBand(int[] cells, int count) => throw new NotImplementedException();
    public double Bound() => throw new NotImplementedException();
    public double Advance(double t, double dtMax) => throw new NotImplementedException();
    public void StepFixed(double t, double dt) => throw new NotImplementedException();
    public void Reinit() => throw new NotImplementedException();
}
