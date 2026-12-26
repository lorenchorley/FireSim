// src/fire/spread/FireSpreadModel.ts: the masks (crests, lee separation, VLS zones) and the preparation of the cells.
namespace Fs.Solver.Fire.Spread;

using Fs.Solver.Fire.Models;
using Terrain = Fs.Solver.Core.Terrain;

public sealed partial class FireSpreadModel
{
    /// <summary>
    /// Masks (every 60 s and on a sector change): the crest cache of the current 22.5° sector, the lee-separation weight,
    /// the VLS score and its 4-connected zones (activation state carried across relabelling), frontDist.
    /// </summary>
    public void RefreshMasks(SpreadEnvironment env)
    {
        SyncClock(env);
        bool mountain = MountainOn(env);
        if (!mountain)
        {
            if (_masksOn)
            {
                for (int a = 0; a < _steepCount; a++)
                {
                    int k = _steep[a];
                    _vls[k] = 0;
                    _sep[k] = 0;
                    _vlsZone[k] = 0;
                    _vlsActive[k] = 0;
                }
                _zoneCount = 0;
                _masksOn = false;
            }
            RefreshFrontDist();
            return;
        }
        double from = WindFrom(env);
        const double secW = TerrainFeatureParams.Crest.SectorDeg;
        double sector = FsConv.Round((((from % 360) + 360) % 360) / secW) % FsConv.Round(360 / secW);
        if (sector != _crestSector)
        {
            ComputeCrests(from);
            _crestSector = sector;
        }
        double windTo = from + 180;
        float[] aspect = _terrain.AspectDeg;
        float[] z = _terrain.Elevation;
        float[] s30 = _features.Slope30;
        float[] M = _mCacheSet ? _mCache : env.Moisture;
        VlsParams VP = _p.Vls;
        SepParams SP = _p.Sep;
        for (int a = 0; a < _steepCount; a++)
        {
            int k = _steep[a];
            bool has = _cK[a] >= 0;
            double lee = SpreadMath.LeeAlignment(FsConv.D(aspect[k]), windTo);
            double uR = FsConv.D(env.URidge[k]);
            double d = FsConv.D(_cD[a]);
            double rel = FsConv.D(_cRel[a]);
            double sRidge = has && d <= VP.RidgeMaxDistM && FsConv.D(_cZ[a]) - FsConv.D(z[k]) <= rel * VP.RidgeUpperFraction ? 1 : 0;
            _vls[k] = (float)SpreadMath.VlsScore(FsConv.D(s30[k]), lee, uR, sRidge, FsConv.D(M[k]), VP);
            bool sepOk = has && d <= Math.Min(SP.ReliefFactor * rel, SP.MaxDistM);
            _sep[k] = (float)SpreadMath.LeeSeparation(FsConv.D(s30[k]), lee, uR, sepOk, SP);
        }
        RelabelZones();
        _masksOn = true;
        RefreshFrontDist();
    }

    /// <summary>
    /// Per atmosphere step: apply due debris ignitions, record pending ignition cells, update VLS zone activation, then
    /// prepare every unburnt band cell near the front (and never-prepared burnt band cells).
    /// </summary>
    public void Prepare(SpreadEnvironment env)
    {
        SyncClock(env);
        _env = env;
        if (!_mCacheSet) RefreshMoistureCache(env);
        double t = _t;
        ApplyDueDebris(t);
        LevelSetCore ls = _ls;
        ls.Stamp++;
        ProcessPendingIgnitions(env, t);
        UpdateVlsActivation(env, t);
        bool mountain = MountainOn(env);
        double prepH = _p.LevelSet.PrepareCells * _h;
        int[] band = ls.Band;
        double[] phi = ls.Phi;
        for (int a = 0; a < ls.BandCount; a++)
        {
            int k = band[a];
            int z = _vlsZone[k];
            // VLS lateral rate of every band cell in an active zone that can spread now (non-zero ellipse speeds).
            if (z > 0 && mountain && _zActive[z] == 1 && _canBurn[k] == 1 && !Holding(k, t) && (ls.SA2[k] != 0 || ls.SB2[k] != 0))
            {
                ls.SVls[k] = (float)VlsRateAt(k, z, t);
            }
            else if (ls.SVls[k] != 0) ls.SVls[k] = 0;
            double p = phi[k];
            // Unburnt cells near the front, and burnt cells the front never reached (ignition cells).
            if ((p > 0 && p <= prepH) || (!(p > 0) && ls.SBurnt[k] == 0 && ls.PrepStamp[k] != ls.Stamp)) PrepareCell(k, env, t);
        }
        _prepared = true;
    }

    private void ComputeCrests(double fromDeg)
    {
        var f = _features as TerrainFeaturesExt;
        var tmp = new CrestInfo { D = 0, ZCrest = 0, Relief = 0, KCrest = -1 };
        for (int a = 0; a < _steepCount; a++)
        {
            int k = _steep[a];
            bool ok;
            if (f is not null) ok = f.CrestInto(k, fromDeg, tmp);
            else
            {
                CrestInfo? c = _features.Crest(k, fromDeg);
                ok = c is not null;
                if (c is not null)
                {
                    tmp.D = c.D;
                    tmp.ZCrest = c.ZCrest;
                    tmp.Relief = c.Relief;
                    tmp.KCrest = c.KCrest;
                }
            }
            _cK[a] = ok ? tmp.KCrest : -1;
            _cD[a] = (float)(ok ? tmp.D : double.PositiveInfinity);
            _cZ[a] = (float)(ok ? tmp.ZCrest : double.NaN);
            _cRel[a] = (float)(ok ? tmp.Relief : double.NaN);
        }
    }

    private void EnsureZoneCapacity(int c)
    {
        if (_zActive.Length >= c) return;
        int cap = _zActive.Length;
        while (cap < c) cap *= 2;
        Array.Resize(ref _zActive, cap);
        Array.Resize(ref _zTAct, cap);
        Array.Resize(ref _zTp, cap);
        Array.Resize(ref _zLast, cap);
        Array.Resize(ref _zSat, cap);
    }

    /// <summary>Relabels the zones of VLS ≥ 0.5 and carries each old zone's activation to the new zone that contains its cells.</summary>
    private void RelabelZones()
    {
        int[] steep = _steep;
        int steepCount = _steepCount;
        int[] vlsZone = _vlsZone;
        for (int a = 0; a < steepCount; a++)
        {
            int k = steep[a];
            _zoneOld[a] = vlsZone[k];
            vlsZone[k] = 0;
        }
        int count = Geometry.LabelComponents4(_nx, _ny, steep, steepCount, _vlsZoneMask, vlsZone, _labelStack);
        byte[] oldA = _zActive.AsSpan(0, _zoneCount + 1).ToArray();
        double[] oldT = _zTAct.AsSpan(0, _zoneCount + 1).ToArray();
        double[] oldP = _zTp.AsSpan(0, _zoneCount + 1).ToArray();
        double[] oldL = _zLast.AsSpan(0, _zoneCount + 1).ToArray();
        EnsureZoneCapacity(count + 1);
        Array.Clear(_zActive, 0, count + 1);
        Array.Clear(_zTAct, 0, count + 1);
        Array.Clear(_zTp, 0, count + 1);
        Array.Clear(_zLast, 0, count + 1);
        for (int a = 0; a < steepCount; a++)
        {
            int L = vlsZone[steep[a]];
            int Lo = _zoneOld[a];
            if (L == 0 || Lo == 0 || Lo >= oldA.Length || oldA[Lo] != 1) continue;
            if (_zActive[L] != 1 || oldT[Lo] < _zTAct[L])
            {
                _zActive[L] = 1;
                _zTAct[L] = oldT[Lo];
                _zTp[L] = oldP[Lo];
                _zLast[L] = oldL[Lo];
            }
        }
        _zoneCount = count;
        for (int a = 0; a < steepCount; a++)
        {
            int k = steep[a];
            int z = vlsZone[k];
            _vlsActive[k] = (byte)(z > 0 && _zActive[z] == 1 ? 1 : 0);
        }
    }

    /// <summary>
    /// Zone activation: the fire has reached the zone (a zone cell burns, or an unburnt zone cell touches the burnt area) and
    /// a strong fire stands just upwind of that cell. Active while that holds, plus 10 min; each activation draws its pulse
    /// period from the fire random stream.
    /// </summary>
    private void UpdateVlsActivation(SpreadEnvironment env, double t)
    {
        int count = _zoneCount;
        if (count == 0) return;
        bool mountain = MountainOn(env);
        VlsParams VP = _p.Vls;
        Array.Clear(_zSat, 0, count + 1);
        if (mountain)
        {
            double from = WindFrom(env);
            byte[] bs = _field.BurnState;
            int[] zone = _vlsZone;
            void Check(int q)
            {
                int z = zone[q];
                if (z == 0 || _zSat[z] == 1) return;
                if (UpwindMaxIntensity(q, from, t) >= VP.ActivationKwm) _zSat[z] = 1;
            }
            for (int a = 0; a < _activeCount; a++)
            {
                int k = _active[a];
                if (bs[k] == (byte)BurnState.Burning) Check(k);
            }
            if (VP.ActivateOnContact)
            {
                int nx = _nx, ny = _ny;
                float[] tA = _field.ArrivalTime;
                for (int a = 0; a < _frontCount; a++)
                {
                    int k = _frontBuf[a];
                    Check(k);
                    int i = k % nx;
                    int j = (k - i) / nx;
                    if (i > 0 && tA[k - 1] == float.PositiveInfinity) Check(k - 1);
                    if (i < nx - 1 && tA[k + 1] == float.PositiveInfinity) Check(k + 1);
                    if (j > 0 && tA[k - nx] == float.PositiveInfinity) Check(k - nx);
                    if (j < ny - 1 && tA[k + nx] == float.PositiveInfinity) Check(k + nx);
                }
            }
        }
        bool changed = false;
        for (int z = 1; z <= count; z++)
        {
            if (_zSat[z] == 1)
            {
                _zLast[z] = t;
                if (_zActive[z] != 1)
                {
                    _zActive[z] = 1;
                    _zTAct[z] = t;
                    _zTp[z] = _rng.Range(VP.PeriodMinS, VP.PeriodMaxS);
                    changed = true;
                }
            }
            else if (_zActive[z] == 1 && (!mountain || t - _zLast[z] > VP.HoldS))
            {
                _zActive[z] = 0;
                changed = true;
            }
        }
        if (changed)
        {
            for (int a = 0; a < _steepCount; a++)
            {
                int k = _steep[a];
                int z = _vlsZone[k];
                _vlsActive[k] = (byte)(z > 0 && _zActive[z] == 1 ? 1 : 0);
            }
        }
    }

    /// <summary>
    /// Max arrival intensity (kW/m) of the cells upwind of cell k (±1 cell laterally) that are burning or burnt recently.
    /// </summary>
    private double UpwindMaxIntensity(int k, double fromDeg, double t)
    {
        int nx = _nx, ny = _ny;
        double h = _h;
        int i = k % nx;
        int j = (k - i) / nx;
        double ux = FsMath.Sin(fromDeg * Deg);
        double uy = FsMath.Cos(fromDeg * Deg);
        double px = uy;
        double py = -ux;
        double steps = Math.Max(1, FsConv.Round(_p.Vls.UpwindM / h));
        int lat = _p.Vls.UpwindLateralCells;
        double recent = t - _p.Vls.RecentS;
        byte[] bs = _field.BurnState;
        float[] tA = _field.ArrivalTime;
        float[] I = _field.Intensity;
        double max = 0;
        for (int s = 1; s <= steps; s++)
        {
            for (int l = -lat; l <= lat; l++)
            {
                double ii = FsConv.Round(i + s * ux + l * px);
                double jj = FsConv.Round(j + s * uy + l * py);
                if (ii < 0 || jj < 0 || ii >= nx || jj >= ny) continue;
                int m = FsConv.ToInt32(jj * nx + ii);
                if (!(FsConv.D(tA[m]) <= t)) continue;
                if ((bs[m] == (byte)BurnState.Burning || FsConv.D(tA[m]) >= recent) && FsConv.D(I[m]) > max) max = FsConv.D(I[m]);
            }
        }
        return max;
    }

    private double VlsRateAt(int k, int z, double t) => SpreadMath.VlsLateralRate(FsConv.D(_vls[k]), t - _zTAct[z], _zTp[z], _p.Vls);

    // ── Cell preparation ──

    private void ZeroSpeed(int k)
    {
        LevelSetCore ls = _ls;
        ls.SA2[k] = 0;
        ls.SB2[k] = 0;
        ls.SC[k] = 0;
        ls.SVls[k] = 0;
        _pRH[k] = 0;
        _pRB[k] = 0;
        _pRF[k] = 0;
        _pRHyb[k] = 0;
    }

    private bool Holding(int k, double t) => _breachState[k] == 2 && t < _breachUntil[k];

    /// <summary>
    /// Computes everything about the spread of cell k at time t into <paramref name="s"/> without touching the model state.
    /// False when the cell cannot spread now (not burnable, a holding break, or no fuel moisture room).
    /// </summary>
    private bool ComputeCell(int k, SpreadEnvironment env, double t, Prep s)
    {
        s.Zero = true;
        s.Fresh = false;
        if (_p.NoFireWindWhereNoSpread) s.Fws = 0;
        if (_canBurn[k] != 1 || Holding(k, t)) return false;
        SpreadParams P = _p;
        double u = FsConv.D(env.WindU[k]);
        double v = FsConv.D(env.WindV[k]);
        double U = Math.Sqrt(u * u + v * v);
        double uKmh = 3.6 * U;
        bool calm = !(U > P.Hybrid.CalmEps);
        double wx = calm ? 0 : u / U;
        double wy = calm ? 0 : v / U;
        double M = _mCacheSet ? _mCache[k] : env.Moisture[k];
        double FA = _mCacheSet ? _faCache[k] : env.Availability[k];
        // Kernel (reused while |ΔU10| <= 2 % and M, FA unchanged).
        double kU = FsConv.D(_kU[k]);
        if (Math.Abs(uKmh - kU) <= P.RwReuseRelTol * kU + 1e-9 && M == FsConv.D(_kM[k]) && FA == FsConv.D(_kFA[k]))
        {
            s.UKmh = kU;
            s.M = M;
            s.Fa = FA;
            s.R0 = FsConv.D(_kR0[k]);
            s.Rw = FsConv.D(_kRw[k]);
            s.Phase = _kPhase[k];
            s.Valid = _kValid[k];
            s.Cfb = FsConv.D(_kCfb[k]);
            s.Rs = FsConv.D(_kRs[k]);
        }
        else
        {
            CellFuelParams p = _fc.Load(k, _pScratch);
            HeadKernelOut K = _k;
            Models.Kernel.HeadRosKernel(p, uKmh, M, FA, K, env.DroughtFactor);
            s.Fresh = true;
            s.UKmh = uKmh;
            s.M = M;
            s.Fa = FA;
            s.R0 = K.R0;
            s.Rw = K.Rw;
            s.Phase = K.Phase;
            s.Valid = K.Valid;
            s.Cfb = K.Cfb;
            s.Rs = K.Rw > 0 ? K.RSurf / K.Rw : 1;
        }
        double iu = FsConv.D(env.FireIndU[k]);
        double iv = FsConv.D(env.FireIndV[k]);
        s.Fws = Math.Sqrt(iu * iu + iv * iv) / (U > 0.1 ? U : 0.1);
        if (!(s.Rw > 0)) return false;
        double gx = FsConv.D(_gX[k]);
        double gy = FsConv.D(_gY[k]);
        // Hybrid head.
        HybridOut hyb = SpreadMath.HybridHead(s.R0, s.Rw, gx, gy, wx, wy, s.Hyb, P.Hybrid);
        bool mountain = MountainOn(env);
        double T = FsConv.D(_features.Trench[k]);
        // Gully steering.
        if (mountain && T >= P.Gully.MinTrench)
        {
            double ax = FsConv.D(_features.GullyAxis[k]);
            if (!double.IsNaN(ax))
            {
                double alpha = FsMath.Atan(gx * FsMath.Sin(ax * Deg) + gy * FsMath.Cos(ax * Deg)) * Rad;
                if (SpreadMath.GullySteer(hyb, T, ax, alpha, P.Gully) > 0) SpreadMath.FinishHybrid(s.Rw, gx, gy, hyb);
            }
        }
        // Attachment.
        double A = 0;
        double sRes = 0;
        if (mountain)
        {
            A = SpreadMath.AttachmentScore(hyb.ThetaE, !double.IsNaN(T) ? T : 0, SpreadMath.AlignmentWeight(hyb.D, uKmh, P.Attachment), P.Attachment);
            double ind = (iu * FsConv.D(_upX[k]) + iv * FsConv.D(_upY[k])) / P.Attachment.SResWindMs;
            sRes = ind < 0 ? 0 : ind > 1 ? 1 : ind;
        }
        // A cell entering the prepared set takes the maximum E of its 8-neighbours.
        bool first = _ls.PrepStamp[k] == 0;
        double e0 = FsConv.D(_pE[k]);
        if (first) e0 = MaxNbr(k, _pE);
        double E = first ? SpreadMath.RelaxEngagement(e0, A, 0) : SpreadMath.RelaxEngagement(e0, A, t - _tPrep[k], P.Attachment.TauE);
        s.A = A;
        s.E = E;
        s.G = mountain ? SpreadMath.AmplifierGain(A, E, sRes, P.Attachment.GMax) : 1;
        s.Eruptive = A * E > P.Attachment.EruptiveAE;
        // Build-up.
        double o = OriginEstimate(k, t);
        s.Origin = o;
        if (_byWidth) GrowthOf(k, t, uKmh, M, s);
        else s.Build = SpreadMath.BuildFraction(t - o, s.Eruptive, P.Build);
        // Ellipse speeds.
        double cosW = calm ? 0 : wx * hyb.Ex + wy * hyb.Ey;
        double uAxis = uKmh * cosW > 0 ? uKmh * cosW : 0;
        double lb = Shape.LengthToBreadth(_fc.FamilyOf(k), uAxis);
        double thetaSide = FsMath.Atan(gx * hyb.Ey - gy * hyb.Ex) * Rad;
        int fam = _fc.Family[k];
        double cap = fam == FuelCache.FamVesta2 || fam == FuelCache.FamPine ? P.ForestCapMh : double.PositiveInfinity;
        SpreadMath.EllipseSpeeds(hyb.RHyb, s.G, s.Build, s.Rw, s.R0, hyb.ThetaE, thetaSide, lb, cap, s.Ell, P.Build.RoundWhenYoung);
        if (P.RatesAlongGround)
        {
            // Exact when the head runs straight up, down or along the slope; between those the turn of the ellipse's axes is left out.
            s.HeadMapShare = SpreadMath.MapShare(gx, gy, hyb.Ex, hyb.Ey);
            s.Ell.RH *= s.HeadMapShare;
            s.Ell.RB *= s.HeadMapShare;
            s.Ell.RF *= SpreadMath.MapShare(gx, gy, -hyb.Ey, hyb.Ex);
        }
        // VLS lateral rate.
        int z = _vlsZone[k];
        s.VlsR = mountain && z > 0 && _zActive[z] == 1 ? VlsRateAt(k, z, t) : 0;
        s.Zero = false;
        return true;
    }

    /// <summary>Prepares cell k (computes and commits to the model and level-set arrays), including the break draw.</summary>
    private void PrepareCell(int k, SpreadEnvironment env, double t)
    {
        LevelSetCore ls = _ls;
        if (_breakW[k] > 0 && _canBurn[k] == 1) BreachDraw(k, t);
        Prep s = _prep;
        bool ok = ComputeCell(k, env, t, s);
        if (s.Fresh)
        {
            _kU[k] = (float)s.UKmh;
            _kM[k] = (float)s.M;
            _kFA[k] = (float)s.Fa;
            _kR0[k] = (float)s.R0;
            _kRw[k] = (float)s.Rw;
            _kPhase[k] = FsConv.ToUint8(s.Phase);
            _kValid[k] = FsConv.ToUint8(s.Valid);
            _kCfb[k] = (float)s.Cfb;
            _kRs[k] = (float)s.Rs;
        }
        ls.PrepStamp[k] = ls.Stamp;
        _tPrep[k] = t;
        ls.Touched[k] = 1;
        if (!ok)
        {
            ZeroSpeed(k);
            _pFws[k] = (float)s.Fws;
            return;
        }
        EllipseSpeedsOut ell = s.Ell;
        double rH = ell.RH / 3600;
        double rB = ell.RB / 3600;
        double a = 0.5 * (rH + rB);
        double c = 0.5 * (rH - rB);
        double bF = ell.RF / 3600;
        ls.SA2[k] = (float)(a * a);
        ls.SB2[k] = (float)(bF * bF);
        ls.SC[k] = (float)c;
        ls.SEx[k] = (float)s.Hyb.Ex;
        ls.SEy[k] = (float)s.Hyb.Ey;
        ls.SVls[k] = (float)s.VlsR;
        _pThetaE[k] = (float)s.Hyb.ThetaE;
        _pRHyb[k] = (float)s.Hyb.RHyb;
        _pA[k] = (float)s.A;
        _pE[k] = (float)s.E;
        _pG[k] = (float)s.G;
        _pLb[k] = (float)ell.LbB;
        _pRH[k] = (float)ell.RH;
        _pRB[k] = (float)ell.RB;
        _pRF[k] = (float)ell.RF;
        _pFws[k] = (float)s.Fws;
        _pFlags[k] = (byte)((ell.Capped ? FlagCapped : 0) | (s.Eruptive ? FlagEruptive : 0));
        _originEst[k] = s.Origin;
        if (_byWidth) KeepGrowth(k, t, s.Grow);
        _attach[k] = (float)(s.A * s.E);
        _buildArr[k] = (float)s.Build;
    }

    /// <summary>Max of <paramref name="arr"/> over the 8-neighbours of k (0 when none).</summary>
    private double MaxNbr(int k, float[] arr)
    {
        int nx = _nx, ny = _ny;
        int i = k % nx;
        int j = (k - i) / nx;
        double m = 0;
        for (int dj = -1; dj <= 1; dj++)
        {
            int jj = j + dj;
            if (jj < 0 || jj >= ny) continue;
            for (int di = -1; di <= 1; di++)
            {
                int ii = i + di;
                if ((di == 0 && dj == 0) || ii < 0 || ii >= nx) continue;
                double v = FsConv.D(arr[jj * nx + ii]);
                if (v > m) m = v;
            }
        }
        return m;
    }

    /// <summary>Max of <paramref name="arr"/> over the burnt (arrived by t) 8-neighbours of k (0 when none).</summary>
    private double MaxBurntNbr(int k, float[] arr, double t)
    {
        int nx = _nx, ny = _ny;
        int i = k % nx;
        int j = (k - i) / nx;
        float[] tA = _field.ArrivalTime;
        double m = 0;
        for (int dj = -1; dj <= 1; dj++)
        {
            int jj = j + dj;
            if (jj < 0 || jj >= ny) continue;
            for (int di = -1; di <= 1; di++)
            {
                int ii = i + di;
                if ((di == 0 && dj == 0) || ii < 0 || ii >= nx) continue;
                int q = jj * nx + ii;
                if (FsConv.D(tA[q]) <= t && FsConv.D(arr[q]) > m) m = FsConv.D(arr[q]);
            }
        }
        return m;
    }

    /// <summary>Origin of the fire that will reach k: least origin of the burnt 8-neighbours, else the propagated estimate.</summary>
    private double OriginEstimate(int k, double t)
    {
        int nx = _nx, ny = _ny;
        float[] tA = _field.ArrivalTime;
        if (FsConv.D(tA[k]) <= t && _origin[k] < double.PositiveInfinity) return _origin[k];
        int i = k % nx;
        int j = (k - i) / nx;
        double o = double.PositiveInfinity;
        double est = _originEst[k];
        for (int dj = -1; dj <= 1; dj++)
        {
            int jj = j + dj;
            if (jj < 0 || jj >= ny) continue;
            for (int di = -1; di <= 1; di++)
            {
                int ii = i + di;
                if ((di == 0 && dj == 0) || ii < 0 || ii >= nx) continue;
                int q = jj * nx + ii;
                if (FsConv.D(tA[q]) <= t)
                {
                    if (_origin[q] < o) o = _origin[q];
                }
                else if (_originEst[q] < est) est = _originEst[q];
            }
        }
        if (o < double.PositiveInfinity) return o;
        if (est < double.PositiveInfinity) return est;
        // No fire has been lit yet (only EvaluateCell gets here): describe a developed fire (build 1), not a new ignition.
        return _firstOrigin < double.PositiveInfinity ? _firstOrigin : double.NegativeInfinity;
    }

    /// <summary>Breach draw the first time the front reaches a break cell, and again when a 30 min hold expires.</summary>
    private void BreachDraw(int k, double t)
    {
        int st = _breachState[k];
        if (st == 1 || (st == 2 && t < _breachUntil[k])) return;
        double I = MaxBurntNbr(k, _field.Intensity, t);
        if (!(I > 0) && !HasBurntNbr(k, t)) return;
        double p = SpreadMath.BreachProbability(I, FsConv.D(_breakW[k]), _treesNear[k] == 1, _p.Breach);
        bool breached = _rng.Next() < p;
        _breachState[k] = (byte)(breached ? 1 : 2);
        if (!breached) _breachUntil[k] = t + _p.Breach.HoldS;
        _ls.Touched[k] = 1;
        _breachOut.Add(new BreachEvent { Cell = k, Time = t, Probability = p, Breached = breached });
    }

    private bool HasBurntNbr(int k, double t)
    {
        int nx = _nx, ny = _ny;
        int i = k % nx;
        int j = (k - i) / nx;
        float[] tA = _field.ArrivalTime;
        for (int dj = -1; dj <= 1; dj++)
        {
            int jj = j + dj;
            if (jj < 0 || jj >= ny) continue;
            for (int di = -1; di <= 1; di++)
            {
                int ii = i + di;
                if ((di == 0 && dj == 0) || ii < 0 || ii >= nx) continue;
                if (FsConv.D(tA[jj * nx + ii]) <= t) return true;
            }
        }
        return false;
    }

    private bool IsValidated(double kernelValid, double thetaE, bool capped, double g, double jun, double vlsRel, double ae)
    {
        ValidationParams V = _p.Validation;
        return kernelValid == 1 && thetaE <= V.HeadSlopeMaxDeg && thetaE >= V.HeadSlopeMinDeg && !capped && g <= V.MultiplierMax && jun <= V.MultiplierMax &&
            1 + vlsRel <= V.MultiplierMax && ae <= _p.Attachment.EruptiveAE;
    }

    /// <summary>Factor decomposition at a normal speed rMs (m/s) with the direction factor dir, into the reusable scratch.</summary>
    private FactorScratch FactorsFor(int k, double rMs, double dir, double uKmh, double m, double fa, double rw, double rHyb, double df)
    {
        CellFuelParams p = _fc.Load(k, _pScratch);
        ReferenceFactorsOut RF = Factors.ReferenceFactors(p, uKmh, m, fa, _rf, df);
        double fuel = double.IsFinite(RF.Fuel) ? RF.Fuel : 1;
        double slope = rw > 0 ? rHyb / rw : 1;
        double denom = RF.Base * RF.Wind * fuel * RF.Moisture * slope * dir;
        FactorScratch o = _fx;
        o.Base = RF.Base;
        o.Wind = RF.Wind;
        o.Fuel = fuel;
        o.Moisture = RF.Moisture;
        o.Slope = slope;
        o.Terrain = denom > 0 ? rMs / denom : 1;
        return o;
    }
}
