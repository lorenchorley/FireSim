// src/fire/spread/levelSet.ts: the level-set solver of the front.
// The kernels (evaluate, bound, advance, reinit) are Fs.Kernel.LevelSet.LevelSetCore; setPhi, lowerPhi, commitInserts and setBand are here.
// The TypeScript LevelSetHooks is Fs.Kernel.LevelSet.ILevelSetHooks.
using Fs.Kernel.LevelSet;
using Kern = Fs.Kernel.LevelSet.LevelSetCore;

namespace Fs.Solver.Fire.Spread;

public sealed class LevelSetCore
{
    /// <summary>How the kernel runs (threads, vector).</summary>
    public KernelExec Exec;

    readonly Kern _core;
    int[] _pendingInsert = new int[256];
    int _pendingCount;

    public int Nx => _core.Nx;
    public int Ny => _core.Ny;
    public int N => _core.N;
    public double H => _core.H;
    public double[] Phi => _core.Phi;
    public double[] PhiS => _core.PhiS;
    public float[] SA2 => _core.SA2;
    public float[] SB2 => _core.SB2;
    public float[] SC => _core.SC;
    public float[] SEx => _core.SEx;
    public float[] SEy => _core.SEy;
    public float[] SVls => _core.SVls;
    public float[] SJun => _core.SJun;
    public float[] SBurnt => _core.SBurnt;
    public float[] STx => _core.STx;
    public float[] STy => _core.STy;
    public int[] PrepStamp => _core.PrepStamp;
    public int Stamp { get => _core.Stamp; set => _core.Stamp = value; }
    public int[] Band => _core.Band;
    public int BandCount { get => _core.BandCount; set => _core.BandCount = value; }
    public byte[] InBand => _core.InBand;
    public byte[] Touched => _core.Touched;
    public int SubCount { get => _core.SubCount; set => _core.SubCount = value; }
    public double LastBound { get => _core.LastBound; set => _core.LastBound = value; }
    public bool Lazy { get => _core.Lazy; set => _core.Lazy = value; }
    public ILevelSetHooks Hooks { get => _core.Hooks; set => _core.Hooks = value; }

    /// <summary>A null <paramref name="params"/> is <c>SPREAD_PARAMS.levelSet</c>. The values are copied at construction.</summary>
    public LevelSetCore(GridSpec grid, LevelSetSpreadParams? @params = null)
    {
        LevelSetSpreadParams p = @params ?? SpreadParams.Default.LevelSet;
        _core = new Kern(grid.Nx, grid.Ny, grid.CellSize, new LevelSetParams(
            p.Nu, p.CflSafety, p.CflGuard, p.RosMaxMs, p.BandCells, p.FarCells, p.LazyPrepareCells, p.ReinitEvery, p.BurntExtension,
            p.BurntExtensionMaxExtraCells, p.SweepIterations, p.NormalEps, p.SecondOrder, p.Characteristic));
    }

    /// <summary>The kernel itself (the tests replay evaluate on it).</summary>
    internal Kern Core => _core;

    /// <summary>phi outside the band (m).</summary>
    public double Far => _core.Far;

    /// <summary>Sets phi of cell k (both copies).</summary>
    public void SetPhi(int k, double v)
    {
        _core.Phi[k] = v;
        _core.PhiS[k] = v;
    }

    /// <summary>
    /// Lowers phi of cell k to min(phi, v), clamped to ±far, and queues it for the band when |phi| is in the band.
    /// Returns the new phi. Call <see cref="CommitInserts"/> after a batch.
    /// </summary>
    public double LowerPhi(int k, double v)
    {
        double far = Far;
        double c = v < -far ? -far : v > far ? far : v;
        double p = _core.Phi[k] < c ? _core.Phi[k] : c;
        _core.Phi[k] = p;
        _core.PhiS[k] = p;
        if (_core.InBand[k] == 0 && Math.Abs(p) <= _core.P.BandCells * _core.H)
        {
            if (_pendingCount >= _pendingInsert.Length) Array.Resize(ref _pendingInsert, _pendingInsert.Length * 2);
            _core.InBand[k] = 2; // queued
            _pendingInsert[_pendingCount++] = k;
        }
        return p;
    }

    /// <summary>Merges the queued cells into the sorted band list.</summary>
    public void CommitInserts()
    {
        if (_pendingCount == 0) return;
        for (int a = 0; a < _pendingCount; a++)
        {
            int k = _pendingInsert[a];
            _core.Band[_core.BandCount++] = k;
            _core.InBand[k] = 1;
            _core.Touched[k] = 1;
        }
        _pendingCount = 0;
        Array.Sort(_core.Band, 0, _core.BandCount);
    }

    /// <summary>Replaces the band by the given sorted cells (checkpoint restore).</summary>
    public void SetBand(int[] cells, int count)
    {
        for (int a = 0; a < _core.BandCount; a++) _core.InBand[_core.Band[a]] = 0;
        Array.Copy(cells, _core.Band, count);
        _core.BandCount = count;
        for (int a = 0; a < count; a++)
        {
            _core.InBand[cells[a]] = 1;
            _core.Touched[cells[a]] = 1;
        }
    }

    /// <summary>The CFL bound (s) at the current phi and speeds; no side effect.</summary>
    public double Bound() => _core.Bound(Exec);

    /// <summary>One sub-step from time t with min(dtMax, bound); returns the step used.</summary>
    public double Advance(double t, double dtMax) => _core.Advance(t, dtMax, Exec);

    /// <summary>One sub-step of exactly dt (s); throws when dt exceeds the CFL bound by more than the guard.</summary>
    public void StepFixed(double t, double dt) => _core.StepFixed(t, dt, Exec);

    public void Reinit() => _core.Reinit(Exec);
}
