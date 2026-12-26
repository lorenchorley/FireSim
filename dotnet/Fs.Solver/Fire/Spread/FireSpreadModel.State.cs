// src/fire/spread/FireSpreadModel.ts: the fire as it is shown and explained, and the checkpoints.
namespace Fs.Solver.Fire.Spread;

using Fs.Solver.Fire.Models;

public sealed partial class FireSpreadModel
{
    /// <summary>
    /// The fire as it is shown and explained: <see cref="Field"/> and <see cref="Aux"/>, with no rate above the speed limit.
    /// Only an ignition cell can be above it. The stored values stay as they are, because the solver reads them.
    /// The arrays are live: copy them to keep them.
    /// </summary>
    public (FireField Field, FireAux Aux) Shown()
    {
        FireAux aux = Aux();
        if (_overCap.Count == 0) return (_field, aux);
        FireField f = _field;
        int n = _n;
        var b = _shownBuf ??= (new float[n], new float[n], new float[n], new float[n]);
        f.Ros.CopyTo(b.Ros, 0);
        f.Intensity.CopyTo(b.Intensity, 0);
        f.FlameHeight.CopyTo(b.FlameHeight, 0);
        _nc.CopyTo(b.Nc, 0);
        foreach (OverCapCell c in _overCap.Values)
        {
            b.Ros[c.K] = (float)_p.LevelSet.RosMaxMs;
            b.Intensity[c.K] = (float)c.Intensity;
            b.FlameHeight[c.K] = (float)c.FlameHeight;
            if (_isFront[c.K] == 1) b.Nc[c.K] = (float)c.Nc;
        }
        FireField field = f.Copy();
        field.Ros = b.Ros;
        field.Intensity = b.Intensity;
        field.FlameHeight = b.FlameHeight;
        var shownAux = new FireAux
        {
            Vls = aux.Vls,
            VlsActive = aux.VlsActive,
            Sep = aux.Sep,
            Attach = aux.Attach,
            Junction = aux.Junction,
            Build = aux.Build,
            HeatFlux = aux.HeatFlux,
            FrontDist = aux.FrontDist,
            Nc = b.Nc,
            Cfb = aux.Cfb,
            Direction = aux.Direction,
            Debris = aux.Debris,
            Front = aux.Front,
            FrontNormalX = aux.FrontNormalX,
            FrontNormalY = aux.FrontNormalY,
            HeadIndex = aux.HeadIndex,
            LeftDomain = aux.LeftDomain,
        };
        return (field, shownAux);
    }

    /// <summary>The factors recorded at arrival; for unburnt cells the evaluation with the last environment.</summary>
    public SpreadFactors FactorsAt(int k)
    {
        if (_field.ArrivalTime[k] < float.PositiveInfinity && _fBase[k] > 0)
        {
            return new SpreadFactors
            {
                Base = FsConv.D(_fBase[k]), Wind = FsConv.D(_fWind[k]), Fuel = FsConv.D(_fFuel[k]), Moisture = FsConv.D(_fMoist[k]), Slope = FsConv.D(_fSlope[k]),
                Terrain = FsConv.D(_fTerrain[k]), Build = _buildArr[k], FireWindShare = _fShare[k], Direction = _direction[k],
            };
        }
        if (_env is not null) return EvaluateCell(k, _env).Factors;
        return ZeroFactors();
    }

    private static SpreadFactors ZeroFactors() => new()
    {
        Base = 0, Wind = 1, Fuel = 1, Moisture = 1, Slope = 1, Terrain = 1, Build = 0, FireWindShare = 0, Direction = 1,
    };

    /// <summary>
    /// The same prepare, normal speed and attribution with n = ê for any cell. No side effects on the state of the fire
    /// (no E update, no breach draw, no cache write).
    /// </summary>
    public CellEvaluation EvaluateCell(int k, SpreadEnvironment env)
    {
        Prep s = _prepEval;
        double t = _t;
        if (k < 0 || k >= _n || !ComputeCell(k, env, t, s))
        {
            return new CellEvaluation
            {
                Ros = 0, RH = 0, RB = 0, RF = 0, HeadDir = 0, Lb = 1, Intensity = 0, FlameHeight = 0, Phase = 0,
                Factors = ZeroFactors(), Driver = SpreadDriver.None, Validated = true,
            };
        }
        double ex = s.Hyb.Ex;
        double ey = s.Hyb.Ey;
        double tt = ex * FsConv.D(_ls.STx[k]) + ey * FsConv.D(_ls.STy[k]);
        double vlsTerm = s.VlsR * Math.Abs(tt);
        double rH = s.Ell.RH / s.HeadMapShare; // along the ground
        double ros = Math.Max(rH / 3600, vlsTerm) * FsConv.D(_ls.SJun[k]); // VLS: absolute lateral rate (levelSet.ts)
        if (ros > _p.LevelSet.RosMaxMs) ros = _p.LevelSet.RosMaxMs;
        CellFuelParams p = _fc.Load(k, _pScratch);
        Models.Kernel.IntensityKernel(p, ros * 3600, s.Fa, _io, env.DroughtFactor, s.Rs);
        FactorScratch f = FactorsFor(k, ros, 1, s.UKmh, s.M, s.Fa, s.Rw, s.Hyb.RHyb, env.DroughtFactor);
        var factors = new SpreadFactors
        {
            Base = f.Base, Wind = f.Wind, Fuel = f.Fuel, Moisture = f.Moisture, Slope = f.Slope, Terrain = f.Terrain, Build = s.Build,
            FireWindShare = s.Fws, Direction = 1,
        };
        AttributionInput att = _att;
        att.Seeded = false;
        att.VlsTerm = vlsTerm;
        att.Ros = ros;
        att.Junction = FsConv.D(_ls.SJun[k]);
        att.Gain = s.G;
        att.Direction = 1;
        att.FireWindShare = s.Fws;
        att.Wind = f.Wind;
        att.Slope = f.Slope;
        att.Moisture = f.Moisture;
        att.Fuel = f.Fuel;
        double rEll = rH / 3600;
        return new CellEvaluation
        {
            Ros = ros, RH = rH / 3600, RB = s.Ell.RB / s.HeadMapShare / 3600, RF = s.Ell.RF / 3600, HeadDir = s.Hyb.E, Lb = s.Ell.LbB,
            Intensity = _io.Intensity, FlameHeight = _io.FlameHeight, Phase = s.Phase, Factors = factors,
            Driver = Attribution.AttributeDriver(att, _p.Attribution),
            Validated = IsValidated(s.Valid, s.Hyb.ThetaE, s.Ell.Capped, s.G, FsConv.D(_ls.SJun[k]), rEll > 0 ? vlsTerm / rEll : 0, s.A * s.E),
        };
    }

    public FireSpreadCheckpoint Checkpoint()
    {
        LevelSetCore ls = _ls;
        if (_growNewCount > 0 && _t > _growNewT) CommitGrowth();
        int zc = _zoneCount + 1;
        var debris = new DebrisPath[_debrisList.Count];
        for (int a = 0; a < debris.Length; a++) debris[a] = new DebrisPath { Path = [.. _debrisList[a].Path], T = _debrisList[a].T };
        var pending = new PendingDebris[_pendingDebris.Count];
        for (int a = 0; a < pending.Length; a++) pending[a] = CopyOf(_pendingDebris[a]);
        var over = new OverCapCell[_overCap.Count];
        int q = 0;
        foreach (OverCapCell c in _overCap.Values) over[q++] = CopyOf(c);
        return new FireSpreadCheckpoint
        {
            Version = 1,
            T = _t,
            Stamp = ls.Stamp,
            SubCount = ls.SubCount,
            Band = ls.Band.AsSpan(0, ls.BandCount).ToArray(),
            Cells = _reg.Pack(ls.Touched),
            Active = _active.AsSpan(0, _activeCount).ToArray(),
            Front = _frontBuf.AsSpan(0, _frontCount).ToArray(),
            BurnFront = _burnFrontBuf.AsSpan(0, _burnFrontCount).ToArray(),
            JunList = _junList.AsSpan(0, _junCount).ToArray(),
            Zones = new VlsZonesCheckpoint
            {
                Count = _zoneCount,
                Active = _zActive.AsSpan(0, zc).ToArray(),
                TAct = _zTAct.AsSpan(0, zc).ToArray(),
                Tp = _zTp.AsSpan(0, zc).ToArray(),
                Last = _zLast.AsSpan(0, zc).ToArray(),
            },
            PendingIgn = [.. _pendingIgn],
            PendingDrv = [.. _pendingDrv],
            PendingDebris = pending,
            Debris = debris,
            OverCap = over,
            Rng = _rng.State,
            Scalars = new FireSpreadScalars
            {
                FirstOrigin = _firstOrigin, LastMinuteT = _lastMinuteT, FrontDistT = _frontDistT, HeatT0 = _heatT0, HeatT1 = _heatT1,
                FirePower = _firePower, HeadIndex = _headIndex, LeftDomain = _leftDomain, MCacheSet = _mCacheSet, MasksOn = _masksOn,
                Prepared = _prepared,
            },
            Growth = _byWidth ? OpenGrowth() : null,
            Entered = _followsFront ? _entered.AsSpan(0, _enteredCount).ToArray() : null,
        };
    }

    private static PendingDebris CopyOf(PendingDebris d) => new() { Time = d.Time, X = d.X, Y = d.Y, Source = d.Source, Travel = d.Travel };

    private static OverCapCell CopyOf(OverCapCell c) => new() { K = c.K, Intensity = c.Intensity, FlameHeight = c.FlameHeight, Nc = c.Nc };

    public void Restore(object c)
    {
        if (c is not FireSpreadCheckpoint s || s.Version != 1) throw new ArgumentException("FireSpreadModel.restore: unknown checkpoint");
        LevelSetCore ls = _ls;
        _reg.Unpack(s.Cells, ls.Touched);
        ls.Phi.CopyTo(ls.PhiS, 0);
        Array.Clear(ls.InBand);
        ls.BandCount = 0;
        ls.SetBand(s.Band, s.Band.Length);
        ls.Stamp = s.Stamp;
        ls.SubCount = s.SubCount;
        _t = s.T;
        s.Active.CopyTo(_active, 0);
        _activeCount = s.Active.Length;
        s.Front.CopyTo(_frontBuf, 0);
        _frontCount = s.Front.Length;
        s.BurnFront.CopyTo(_burnFrontBuf, 0);
        _burnFrontCount = s.BurnFront.Length;
        s.JunList.CopyTo(_junList, 0);
        _junCount = s.JunList.Length;
        int zc = s.Zones.Count + 1;
        EnsureZoneCapacity(zc);
        _zoneCount = s.Zones.Count;
        s.Zones.Active.CopyTo(_zActive, 0);
        s.Zones.TAct.CopyTo(_zTAct, 0);
        s.Zones.Tp.CopyTo(_zTp, 0);
        s.Zones.Last.CopyTo(_zLast, 0);
        _pendingIgn = [.. s.PendingIgn];
        _pendingDrv = [.. s.PendingDrv];
        _pendingDebris = [];
        foreach (PendingDebris d in s.PendingDebris) _pendingDebris.Add(CopyOf(d));
        _debrisList.Clear();
        foreach (DebrisPath d in s.Debris) _debrisList.Add(new DebrisPath { Path = [.. d.Path], T = d.T });
        _overCap.Clear();
        foreach (OverCapCell o in s.OverCap) _overCap[o.K] = CopyOf(o);
        _debrisOut.Clear();
        _breachOut.Clear();
        _rng.State = s.Rng;
        FireSpreadScalars sc = s.Scalars;
        _firstOrigin = sc.FirstOrigin;
        _lastMinuteT = sc.LastMinuteT;
        _frontDistT = sc.FrontDistT;
        _heatT0 = sc.HeatT0;
        _heatT1 = sc.HeatT1;
        _firePower = sc.FirePower;
        _headIndex = sc.HeadIndex;
        _leftDomain = sc.LeftDomain;
        _mCacheSet = sc.MCacheSet;
        _masksOn = sc.MasksOn;
        _prepared = sc.Prepared;
        if (_byWidth) RestoreGrowth(s.Growth);
        if (_followsFront)
        {
            _enteredCount = s.Entered!.Length;
            s.Entered.CopyTo(_entered, 0);
        }
        _env = null;
        _crestSector = -1;
    }
}
