// The heat of a cell over the time in which the front crosses it (HeatParams.FollowsFront). Not in the TypeScript.
// The front cuts a cell along a straight line. The share behind that line has caught fire; it then gives its heat over the flame time of the fuel.
namespace Fs.Solver.Fire.Spread;

using Fs.Solver.Fire.Models;

/// <summary>The cells that the front has entered but not reached the centre of, and the numbers of the burning cells followed by those of the entered ones.</summary>
public sealed class HeatPass
{
    public required int[] Entered { get; init; }
    public required float[] Share { get; init; }
    public required float[] Caught { get; init; }
    public required float[] ToGive { get; init; }
    public required float[] OnRate { get; init; }
}

public sealed partial class FireSpreadModel
{
    private readonly bool _followsFront;
    // Share of the cell that the front has passed (it never falls), fuel that has caught fire so far, and the part of it that still has to give its heat (t/ha).
    private readonly float[] _share;
    private readonly float[] _caught;
    private readonly float[] _toGive;
    // Rate (m/s) at which the front goes on over a lit cell when the distance to the front does not grow.
    private readonly float[] _onRate;
    // Cells that the front has entered but whose centre it has not reached: they are not in _active yet.
    private readonly int[] _entered;
    private int _enteredCount;

    // Only these cells still need their numbers: a cell that has given all its heat is never looked at again.
    private HeatPass SaveHeat()
    {
        int[] cells = [.. _active.AsSpan(0, _activeCount), .. _entered.AsSpan(0, _enteredCount)];
        float[] Of(float[] all) => Array.ConvertAll(cells, k => all[k]);
        return new HeatPass { Entered = _entered.AsSpan(0, _enteredCount).ToArray(), Share = Of(_share), Caught = Of(_caught), ToGive = Of(_toGive), OnRate = Of(_onRate) };
    }

    /// <summary>After the restore of _active.</summary>
    private void RestoreHeat(HeatPass? s)
    {
        if (s is null) throw new ArgumentException("FireSpreadModel.restore: a checkpoint without the heat of the cells");
        _enteredCount = s.Entered.Length;
        s.Entered.CopyTo(_entered, 0);
        void Put(float[] from, float[] all)
        {
            Array.Clear(all);
            for (int a = 0; a < from.Length; a++) all[a < _activeCount ? _active[a] : _entered[a - _activeCount]] = from[a];
        }
        Put(s.Share, _share);
        Put(s.Caught, _caught);
        Put(s.ToGive, _toGive);
        Put(s.OnRate, _onRate);
    }

    /// <summary>
    /// Share of a square of side 1 behind a straight front with the normal (nx, ny), when the centre is <paramref name="depth"/> behind the front
    /// (negative: before it).
    /// </summary>
    internal static double ShareBehind(double depth, double nx, double ny)
    {
        double a = Math.Abs(nx);
        double b = Math.Abs(ny);
        if (a < b) (a, b) = (b, a);
        double all = a + b;
        double u = depth + 0.5 * all;
        if (u <= 0) return 0;
        if (u >= all) return 1;
        if (u < b) return u * u / (2 * a * b);
        if (u <= a) return (u - 0.5 * b) / a;
        double rest = all - u;
        return 1 - rest * rest / (2 * a * b);
    }

    /// <summary>The share of cell k that the front has passed at time t.</summary>
    private double ShareNow(int k, double t, out double nX, out double nY)
    {
        double[] phi = _ls.Phi;
        int nx = _nx, ny = _ny;
        int i = k % nx;
        int j = (k - i) / nx;
        double p = phi[k];
        double pl = i > 0 ? phi[k - 1] : 2 * p - phi[k + 1];
        double pr = i < nx - 1 ? phi[k + 1] : 2 * p - phi[k - 1];
        double pd = j > 0 ? phi[k - nx] : 2 * p - phi[k + nx];
        double pu = j < ny - 1 ? phi[k + nx] : 2 * p - phi[k - nx];
        double cx = pr - pl;
        double cy = pu - pd;
        double cn = Math.Sqrt(cx * cx + cy * cy);
        nX = cn > 0 ? cx / cn : FsConv.D(_ls.SEx[k]);
        nY = cn > 0 ? cy / cn : FsConv.D(_ls.SEy[k]);
        double share = ShareBehind(-p / _h, nX, nY);
        double tA = FsConv.D(_field.ArrivalTime[k]);
        if (!(tA < double.PositiveInfinity)) return share < 0.5 ? share : 0.5;
        // Beside ground that cannot burn the distance to the front stops growing. The cell must burn all the same.
        double rate = FsConv.D(_onRate[k]);
        if (!(rate > 0)) return 1;
        double least = ShareBehind(rate * (t - tA) / _h, nX, nY);
        return least > share ? least : share;
    }

    /// <summary>Keeps the rate at which the front goes on over cell k: that of the arrival, or in a lit cell the slowest one of the grown fire.</summary>
    private void KeepRate(int k, double r, bool ignition)
    {
        double build = FsConv.D(_buildArr[k]);
        _onRate[k] = (float)(!ignition ? r : build > 0 ? FsConv.D(_pRB[k]) / 3600 / build : 0);
    }

    /// <summary>The heat of the step [t0, t1] when each cell catches fire bit by bit. The heat of a cell over all time is the same as without the option.</summary>
    private void UpdateHeatWithFront(double t0, double t1)
    {
        HeatParams HP = _p.Heat;
        FireField f = _field;
        double dt = t1 - t0;
        double cut = FsMath.Exp(-HP.CutoffTau);
        double power = 0;
        int w = 0;
        for (int a = 0; a < _activeCount; a++)
        {
            int k = _active[a];
            double tauRaw = FsConv.D(_fc.TauF[k]);
            double tau = tauRaw > HP.MinTauS ? tauRaw : HP.MinTauS;
            double q = GiveHeat(k, ShareNow(k, t1, out _, out _), FsConv.D(_wC[k]) * (1 - cut), tau, dt, cut);
            _heat[k] = (float)q;
            power += q;
            f.BurnState[k] = (byte)(t1 - FsConv.D(f.ArrivalTime[k]) < HP.BurningTau * tau ? BurnState.Burning : BurnState.BurntOut);
            if (q == 0 && _share[k] >= 1f)
            {
                _crownOut[k] = 0;
                continue; // drop: no heat in this step or later
            }
            _active[w++] = k;
        }
        _activeCount = w;
        power += HeatBeforeTheCentre(t1, dt, cut);
        _heatT0 = t0;
        _heatT1 = t1;
        _firePower = power * _h * _h * 1000;
    }

    /// <summary>The heat of the cells that the front has entered and whose centre it has not reached (sum of kW/m²).</summary>
    private double HeatBeforeTheCentre(double t1, double dt, double cut)
    {
        LevelSetCore ls = _ls;
        float[] tA = _field.ArrivalTime;
        double reach = 0.7072 * _h; // a front farther than this from the centre is outside the cell
        for (int a = 0; a < ls.BandCount; a++)
        {
            int k = ls.Band[a];
            double p = ls.Phi[k];
            if (!(p > 0) || p > reach || _share[k] > 0f || _canBurn[k] == 0 || tA[k] < float.PositiveInfinity || float.IsNaN(_kFA[k])) continue;
            if (!(ShareNow(k, t1, out _, out _) > 0)) continue;
            _entered[_enteredCount++] = k;
            ls.Touched[k] = 1;
        }
        double power = 0;
        int w = 0;
        for (int a = 0; a < _enteredCount; a++)
        {
            int k = _entered[a];
            if (tA[k] < float.PositiveInfinity) continue; // it is in _active now
            double tauRaw = FsConv.D(_fc.TauF[k]);
            double tau = tauRaw > _p.Heat.MinTauS ? tauRaw : _p.Heat.MinTauS;
            double share = ShareNow(k, t1, out double nX, out double nY);
            double had = FsConv.D(_share[k]);
            if (_canBurn[k] == 0) share = had;
            double q = GiveHeat(k, share, share > had ? FuelAhead(k, nX, nY) * (1 - cut) : 0, tau, dt, cut);
            _heat[k] = (float)q;
            power += q;
            _entered[w++] = k;
        }
        _enteredCount = w;
        return power;
    }

    /// <summary>
    /// The fuel (t/ha) that cell k will burn at its rate of now. At most twice what the slowest fire burns: at most half of it is given before the
    /// arrival, so never more than the cell burns in the end.
    /// </summary>
    private double FuelAhead(int k, double nX, double nY)
    {
        double rH = FsConv.D(_pRH[k]);
        double r = rH > 0 ? SpreadMath.OffsetEllipseSpeed(rH, FsConv.D(_pRB[k]), FsConv.D(_pRF[k]), nX * FsConv.D(_ls.SEx[k]) + nY * FsConv.D(_ls.SEy[k])) : 0;
        CellFuelParams p = _fc.Load(k, _pScratch);
        double fa = FsConv.D(_kFA[k]);
        double rs = FsConv.D(_kRs[k]);
        Models.Kernel.IntensityKernel(p, 0, fa, _io, _env!.DroughtFactor, rs);
        double least = _io.W;
        Models.Kernel.IntensityKernel(p, r, fa, _io, _env.DroughtFactor, rs);
        return _io.W < 2 * least ? _io.W : 2 * least;
    }

    /// <summary>
    /// Cell k is behind the front by <paramref name="share"/> at the end of a step of dt seconds and burns <paramref name="whole"/> (t/ha) in all.
    /// Returns its mean heat in the step (kW/m²).
    /// </summary>
    private double GiveHeat(int k, double share, double whole, double tau, double dt, double cut)
    {
        if (!(dt > 0)) return 0;
        double before = FsConv.D(_share[k]);
        double caught = FsConv.D(_caught[k]);
        double burning = FsConv.D(_toGive[k]);
        double more = 0;
        if (share > before)
        {
            more = share >= 1 ? whole - caught : (whole - caught) * (share - before) / (1 - before);
            if (!(more > 0)) more = 0;
            caught += more;
            _share[k] = (float)share;
            _caught[k] = (float)caught;
        }
        else share = before;
        double x = dt / tau;
        double gone = 1 - FsMath.Exp(-x);
        // What was burning gives its heat; what catches fire does so evenly over the step.
        double given = burning * gone + more * (1 - gone / x);
        double left = burning + more - given;
        if (share >= 1 && left <= caught * cut)
        {
            given += left;
            left = 0;
        }
        _toGive[k] = (float)left;
        return Core.Physics.HeatYieldKjPerKg * (given / 10.0) / dt;
    }
}
