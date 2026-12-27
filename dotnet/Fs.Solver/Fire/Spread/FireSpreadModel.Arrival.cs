// src/fire/spread/FireSpreadModel.ts: arrivals and ignitions, the work after a step, and the minute tasks.
namespace Fs.Solver.Fire.Spread;

using Fs.Solver.Fire.Models;
using Fs.Solver.Fuel.Moisture;

public sealed partial class FireSpreadModel
{
    /// <summary>
    /// Records the arrival of the front at cell k: factors, driver, phase, ros, intensity, flame height, spread direction.
    /// <paramref name="ignition"/> = the cell was set burning by an ignition (origin preset, normal = ê, ros = R_H, which is
    /// not held to the level set's speed limit: <see cref="Shown"/>).
    /// </summary>
    private void RecordArrival(int k, double tA, double r, double nX, double nY, SpreadEnvironment env, bool ignition, int driver = -1)
    {
        FireField f = _field;
        LevelSetCore ls = _ls;
        if (_followsFront) KeepRate(k, r, ignition);
        // The front moves on the map; the rate, and all that is worked out from it, is given along the ground.
        if (_p.RatesAlongGround) r = Math.Min(r * SpreadMath.GroundShare(FsConv.D(_gX[k]), FsConv.D(_gY[k]), nX, nY), Math.Max(r, _p.LevelSet.RosMaxMs));
        f.ArrivalTime[k] = (float)tA;
        f.BurnState[k] = (byte)BurnState.Burning;
        ls.Touched[k] = 1;
        if (!ignition) _origin[k] = OriginEstimateAtArrival(k, tA);
        f.Ros[k] = (float)r;
        f.SpreadDir[k] = (float)SpreadMath.AzimuthOf(nX, nY);
        double ex = FsConv.D(ls.SEx[k]);
        double ey = FsConv.D(ls.SEy[k]);
        double rH = FsConv.D(_pRH[k]);
        double rEll = rH > 0 ? SpreadMath.OffsetEllipseSpeed(rH, FsConv.D(_pRB[k]), FsConv.D(_pRF[k]), nX * ex + nY * ey) : 0;
        double dir = ignition ? 1 : rH > 0 ? rEll / rH : 1;
        double tt = nX * FsConv.D(ls.STx[k]) + nY * FsConv.D(ls.STy[k]);
        double vlsTerm = FsConv.D(ls.SVls[k]) * (tt < 0 ? -tt : tt);
        double fa = FsConv.D(_kFA[k]);
        CellFuelParams p = _fc.Load(k, _pScratch);
        IntensityOut IO = _io;
        double rMax = _p.LevelSet.RosMaxMs;
        if (r > rMax)
        {
            Models.Kernel.IntensityKernel(p, rMax * 3600, !double.IsNaN(fa) ? fa : 0, IO, env.DroughtFactor, FsConv.D(_kRs[k]));
            _overCap[k] = new OverCapCell { K = k, Intensity = IO.Intensity, FlameHeight = IO.FlameHeight, Nc = 0 };
        }
        Models.Kernel.IntensityKernel(p, r * 3600, !double.IsNaN(fa) ? fa : 0, IO, env.DroughtFactor, FsConv.D(_kRs[k]));
        f.Intensity[k] = (float)IO.Intensity;
        f.FlameHeight[k] = (float)IO.FlameHeight;
        f.Phase[k] = _kPhase[k];
        _wC[k] = (float)IO.W;
        _crownFrac[k] = (float)IO.CrownShare;
        _cfb[k] = (float)IO.Cfb;
        _direction[k] = (float)dir;
        // Factor decomposition with the kernel's own U10/M/FA, of the rate as shown (the factors are only ever shown).
        double kU = FsConv.D(_kU[k]);
        FactorScratch? fx = !double.IsNaN(kU) ? FactorsFor(k, r > rMax ? rMax : r, dir, kU, FsConv.D(_kM[k]), fa, FsConv.D(_kRw[k]), FsConv.D(_pRHyb[k]), env.DroughtFactor) : null;
        if (fx is not null)
        {
            _fBase[k] = (float)fx.Base;
            _fWind[k] = (float)fx.Wind;
            _fFuel[k] = (float)fx.Fuel;
            _fMoist[k] = (float)fx.Moisture;
            _fSlope[k] = (float)fx.Slope;
            _fTerrain[k] = (float)fx.Terrain;
        }
        double fws = FsConv.D(_pFws[k]);
        _fShare[k] = (float)fws;
        // Driver.
        if (driver >= 0) f.Driver[k] = (byte)driver;
        else
        {
            AttributionInput att = _att;
            att.Seeded = false;
            att.VlsTerm = vlsTerm;
            att.Ros = r;
            att.Junction = FsConv.D(ls.SJun[k]);
            att.Gain = FsConv.D(_pG[k]);
            att.Direction = dir;
            att.FireWindShare = fws;
            att.Wind = fx is not null ? fx.Wind : 1;
            att.Slope = fx is not null ? fx.Slope : 1;
            att.Moisture = fx is not null ? fx.Moisture : 1;
            att.Fuel = fx is not null ? fx.Fuel : 1;
            f.Driver[k] = (byte)Attribution.AttributeDriver(att, _p.Attribution);
        }
        double rEllMs = rEll / 3600;
        _cValid[k] = (byte)(IsValidated(
            _kValid[k], FsConv.D(_pThetaE[k]), (_pFlags[k] & FlagCapped) != 0, FsConv.D(_pG[k]), FsConv.D(ls.SJun[k]), rEllMs > 0 ? vlsTerm / rEllMs : 0, FsConv.D(_attach[k])) ? 1 : 0);
        // Bookkeeping: heat list, origin estimates ahead, domain edge.
        _active[_activeCount++] = k;
        _crownOut[k] = (float)IO.CrownShare;
        PropagateOrigin(k);
        int i = k % _nx;
        int j = (k - i) / _nx;
        if (i == 0 || j == 0 || i == _nx - 1 || j == _ny - 1) _leftDomain = true;
    }

    private double OriginEstimateAtArrival(int k, double tA)
    {
        int nx = _nx, ny = _ny;
        int i = k % nx;
        int j = (k - i) / nx;
        float[] tArr = _field.ArrivalTime;
        double o = double.PositiveInfinity;
        for (int dj = -1; dj <= 1; dj++)
        {
            int jj = j + dj;
            if (jj < 0 || jj >= ny) continue;
            for (int di = -1; di <= 1; di++)
            {
                int ii = i + di;
                if ((di == 0 && dj == 0) || ii < 0 || ii >= nx) continue;
                int q = jj * nx + ii;
                if (FsConv.D(tArr[q]) <= tA && _origin[q] < o) o = _origin[q];
            }
        }
        if (o < double.PositiveInfinity) return o;
        double e = _originEst[k];
        return e < double.PositiveInfinity ? e : _firstOrigin < double.PositiveInfinity ? _firstOrigin : tA;
    }

    private void PropagateOrigin(int k)
    {
        int nx = _nx, ny = _ny;
        int i = k % nx;
        int j = (k - i) / nx;
        double o = _origin[k];
        float[] tArr = _field.ArrivalTime;
        for (int dj = -1; dj <= 1; dj++)
        {
            int jj = j + dj;
            if (jj < 0 || jj >= ny) continue;
            for (int di = -1; di <= 1; di++)
            {
                int ii = i + di;
                if ((di == 0 && dj == 0) || ii < 0 || ii >= nx) continue;
                int q = jj * nx + ii;
                if (tArr[q] < float.PositiveInfinity) continue;
                if (o < _originEst[q])
                {
                    _originEst[q] = o;
                    _ls.Touched[q] = 1;
                }
            }
        }
    }

    /// <summary>Lowers φ by a signed-distance function over a window and marks the newly burning cells (pending records).</summary>
    private void IgniteGeometry(Func<double, double, double> sd, double x0, double x1, double y0, double y1, double time, double org, int driver, double width = 0)
    {
        if (_growNewCount > 0) CommitGrowth();
        GridSpec grid = _grid;
        int nx = _nx, ny = _ny;
        double h = _h;
        LevelSetCore ls = _ls;
        double pad = _p.LevelSet.FarCells * h;
        double i0 = Math.Max(0, Math.Floor((x0 - pad - grid.X0) / h));
        double i1 = Math.Min(nx - 1, Math.Ceiling((x1 + pad - grid.X0) / h));
        double j0 = Math.Max(0, Math.Floor((y0 - pad - grid.Y0) / h));
        double j1 = Math.Min(ny - 1, Math.Ceiling((y1 + pad - grid.Y0) / h));
        double bandMax = _p.LevelSet.BandCells * h;
        FireField f = _field;
        for (int j = FsConv.ToInt32(j0); j <= j1; j++)
        {
            double y = grid.Y0 + j * h;
            for (int i = FsConv.ToInt32(i0); i <= i1; i++)
            {
                int k = j * nx + i;
                double d = sd(grid.X0 + i * h, y);
                double before = ls.Phi[k];
                if (_canBurn[k] == 1 && f.ArrivalTime[k] == float.PositiveInfinity)
                {
                    double p = ls.LowerPhi(k, d);
                    if (before > 0 && p <= 0)
                    {
                        f.ArrivalTime[k] = (float)time;
                        f.BurnState[k] = (byte)BurnState.Burning;
                        _origin[k] = org;
                        if (_byWidth) LitWith(k, time, width);
                        _pendingIgn.Add(k);
                        _pendingDrv.Add(driver);
                    }
                    else if (Math.Abs(p) <= bandMax && org < _originEst[k])
                    {
                        _originEst[k] = org;
                        if (_byWidth && _grow[k] == NoGrowth) LitWith(k, time, width);
                    }
                }
                else if (before > 0) ls.LowerPhi(k, d > 1e-3 * h ? d : 1e-3 * h);
                if (_p.KeepFarDistances && ls.Phi[k] < ls.Far) ls.Touched[k] = 1;
            }
        }
        ls.CommitInserts();
        for (int a = 0; a < _pendingIgn.Count; a++) ls.Touched[_pendingIgn[a]] = 1;
        if (org < _firstOrigin) _firstOrigin = org;
        UpdateFront(_env);
    }

    /// <summary>Records the ignition cells queued by Ignite/IgniteAt (needs the environment of the step).</summary>
    private void ProcessPendingIgnitions(SpreadEnvironment env, double t)
    {
        List<int> cells = _pendingIgn;
        if (cells.Count == 0) return;
        List<int> drv = _pendingDrv;
        _pendingIgn = [];
        _pendingDrv = [];
        for (int a = 0; a < cells.Count; a++)
        {
            int k = cells[a];
            PrepareCell(k, env, t);
            LevelSetCore ls = _ls;
            RecordArrival(k, FsConv.D(_field.ArrivalTime[k]), FsConv.D(_pRH[k]) / 3600, FsConv.D(ls.SEx[k]), FsConv.D(ls.SEy[k]), env, true, drv[a]);
        }
        UpdateFront(env);
    }

    private void ApplyDueDebris(double t)
    {
        if (_pendingDebris.Count == 0) return;
        List<PendingDebris> keep = [];
        foreach (PendingDebris d in _pendingDebris)
        {
            if (d.Time <= t)
            {
                if (IgniteAt(d.X, d.Y, d.Time, SpreadDriver.Spotting))
                {
                    _debrisOut.Add(new DebrisIgnition { X = d.X, Y = d.Y, Time = d.Time, SourceCell = d.Source, Travel = d.Travel, EmberClass = EmberClass.Heavy });
                }
            }
            else keep.Add(d);
        }
        _pendingDebris = keep;
    }

    // ── After-step bookkeeping ──

    /// <summary>Heat release over [t0, t1] (exact integral / Δt), burn state, heat list pruning, fire power.</summary>
    private void UpdateHeat(double t0, double t1)
    {
        if (_followsFront)
        {
            UpdateHeatWithFront(t0, t1);
            return;
        }
        HeatParams HP = _p.Heat;
        FireField f = _field;
        double dt = t1 - t0;
        int w = 0;
        double power = 0;
        for (int a = 0; a < _activeCount; a++)
        {
            int k = _active[a];
            double tA = FsConv.D(f.ArrivalTime[k]);
            double tauRaw = FsConv.D(_fc.TauF[k]);
            double tau = tauRaw > HP.MinTauS ? tauRaw : HP.MinTauS;
            double end = tA + HP.CutoffTau * tau;
            double aa = t0 > tA ? t0 : tA;
            double bb = t1 < end ? t1 : end;
            double q = 0;
            if (bb > aa && dt > 0) q = (Core.Physics.HeatYieldKjPerKg * (FsConv.D(_wC[k]) / 10.0) * (FsMath.Exp(-(aa - tA) / tau) - FsMath.Exp(-(bb - tA) / tau))) / dt;
            _heat[k] = (float)q;
            power += q;
            f.BurnState[k] = (byte)(t1 - tA < HP.BurningTau * tau ? BurnState.Burning : BurnState.BurntOut);
            if (t1 >= end)
            {
                if (q == 0)
                {
                    _crownOut[k] = 0;
                    continue; // drop: no heat in this step or later
                }
            }
            _active[w++] = k;
        }
        _activeCount = w;
        _heatT0 = t0;
        _heatT1 = t1;
        _firePower = power * _h * _h * 1000;
    }

    /// <summary>Level-set front (arrived cells with a burnable unburnt 4-neighbour), normals, head, N_c and the burning front.</summary>
    private void UpdateFront(SpreadEnvironment? env)
    {
        int nx = _nx, ny = _ny;
        LevelSetCore ls = _ls;
        double[] phi = ls.Phi;
        FireField f = _field;
        for (int a = 0; a < _frontCount; a++)
        {
            int k = _frontBuf[a];
            _isFront[k] = 0;
            _nc[k] = 0;
        }
        int nf = 0;
        int head = -1;
        double headR = -1;
        int[] band = ls.Band;
        for (int a = 0; a < ls.BandCount; a++)
        {
            int k = band[a];
            double p = phi[k];
            if (p > 0 || !(f.ArrivalTime[k] < float.PositiveInfinity)) continue;
            int i = k % nx;
            int j = (k - i) / nx;
            bool open =
                (i > 0 && phi[k - 1] > 0 && _canBurn[k - 1] == 1) ||
                (i < nx - 1 && phi[k + 1] > 0 && _canBurn[k + 1] == 1) ||
                (j > 0 && phi[k - nx] > 0 && _canBurn[k - nx] == 1) ||
                (j < ny - 1 && phi[k + nx] > 0 && _canBurn[k + nx] == 1);
            if (!open) continue;
            _frontBuf[nf++] = k;
            _isFront[k] = 1;
            double pl = i > 0 ? phi[k - 1] : 2 * p - phi[k + 1];
            double pr = i < nx - 1 ? phi[k + 1] : 2 * p - phi[k - 1];
            double pd = j > 0 ? phi[k - nx] : 2 * p - phi[k + nx];
            double pu = j < ny - 1 ? phi[k + nx] : 2 * p - phi[k - nx];
            double cx = pr - pl;
            double cy = pu - pd;
            double cn = Math.Sqrt(cx * cx + cy * cy);
            _frontNX[k] = (float)(cn > 0 ? cx / cn : FsConv.D(ls.SEx[k]));
            _frontNY[k] = (float)(cn > 0 ? cy / cn : FsConv.D(ls.SEy[k]));
            if (FsConv.D(f.Ros[k]) > headR)
            {
                headR = FsConv.D(f.Ros[k]);
                head = k;
            }
            if (env is not null)
            {
                double sd = FsConv.D(f.SpreadDir[k]);
                double ux = !double.IsNaN(sd) ? FsMath.Sin(sd * Deg) : FsConv.D(_frontNX[k]);
                double uy = !double.IsNaN(sd) ? FsMath.Cos(sd * Deg) : FsConv.D(_frontNY[k]);
                double along = FsConv.D(env.WindU[k]) * ux + FsConv.D(env.WindV[k]) * uy;
                double rho = env.AirRho[k] > 0 ? FsConv.D(env.AirRho[k]) : Core.Physics.RhoRef;
                double tc = !float.IsNaN(env.AirT[k]) ? env.AirT[k] : 20;
                _nc[k] = (float)SpreadMath.ByramConvectiveNumber(FsConv.D(f.Intensity[k]), along, FsConv.D(f.Ros[k]), rho, tc, _p.Nc);
                if (_overCap.Count > 0 && _overCap.TryGetValue(k, out OverCapCell? over))
                {
                    over.Nc = SpreadMath.ByramConvectiveNumber(over.Intensity, along, _p.LevelSet.RosMaxMs, rho, tc, _p.Nc);
                }
            }
        }
        _frontCount = nf;
        _headIndex = head;
        // Burning cells with an unburnt 4-neighbour (ember emitters).
        byte[] bs = f.BurnState;
        const byte burning = (byte)BurnState.Burning;
        const byte unburnt = (byte)BurnState.Unburnt;
        int nb = 0;
        for (int a = 0; a < _activeCount; a++)
        {
            int k = _active[a];
            if (bs[k] != burning) continue;
            int i = k % nx;
            int j = (k - i) / nx;
            if (
                (i > 0 && bs[k - 1] == unburnt) ||
                (i < nx - 1 && bs[k + 1] == unburnt) ||
                (j > 0 && bs[k - nx] == unburnt) ||
                (j < ny - 1 && bs[k + nx] == unburnt))
            {
                _burnFrontBuf[nb++] = k;
            }
        }
        _burnFrontCount = nb;
    }

    /// <summary>Distance (m) to the nearest burning or front cell (Infinity without fire).</summary>
    private void RefreshFrontDist()
    {
        if (_frontDistT == _t) return;
        _frontDistT = _t;
        _dtf.Compute(_fireSource, _h, _frontDist);
    }

    // ── Minute tasks ──

    private void DecayJunctions(double dt)
    {
        if (_junCount == 0) return;
        float[] jun = _ls.SJun;
        double f = FsMath.Exp(-dt / _p.Junction.TauS);
        int w = 0;
        for (int a = 0; a < _junCount; a++)
        {
            int k = _junList[a];
            double v = 1 + (FsConv.D(jun[k]) - 1.0) * f;
            if (v < 1.0005)
            {
                jun[k] = 1;
                _inJun[k] = 0;
            }
            else
            {
                jun[k] = (float)v;
                _junList[w++] = k;
            }
        }
        _junCount = w;
    }

    /// <summary>Unburnt band cells within 2 cells of the front whose nearby front normals differ by 120° or more.</summary>
    private void DetectJunctions()
    {
        int nx = _nx, ny = _ny;
        double h = _h;
        LevelSetCore ls = _ls;
        JunctionParams JP = _p.Junction;
        double[] phi = ls.Phi;
        int[] band = ls.Band;
        double cand = JP.CandidateCells * h;
        int r = JP.SearchCells;
        double cosMax = FsMath.Cos(JP.MinNormalDiffDeg * Deg);
        float[] bx = _junNx ??= new float[(2 * r + 1) * (2 * r + 1)];
        float[] by = _junNy ??= new float[bx.Length];
        int[] at = _junAt ??= new int[bx.Length];
        bool closing = JP.OnlyClosing;
        for (int a = 0; a < ls.BandCount; a++)
        {
            int k = band[a];
            double p = phi[k];
            if (!(p > 0) || p > cand || _canBurn[k] != 1) continue;
            int i = k % nx;
            int j = (k - i) / nx;
            int m = 0;
            for (int dj = -r; dj <= r; dj++)
            {
                int jj = j + dj;
                if (jj < 0 || jj >= ny) continue;
                for (int di = -r; di <= r; di++)
                {
                    int ii = i + di;
                    if (ii < 0 || ii >= nx) continue;
                    int q = jj * nx + ii;
                    if (_isFront[q] != 1) continue;
                    double fx = FsConv.D(_frontNX[q]);
                    double fy = FsConv.D(_frontNY[q]);
                    // Only fronts advancing toward the candidate (it lies ahead of them).
                    if (fx * -di + fy * -dj <= 0) continue;
                    bx[m] = (float)fx;
                    by[m] = (float)fy;
                    at[m] = q;
                    m++;
                }
            }
            if (m < 2) continue;
            double minDot = 1;
            for (int u = 0; u < m; u++)
            {
                for (int v = u + 1; v < m; v++)
                {
                    double d = FsConv.D(bx[u]) * FsConv.D(bx[v]) + FsConv.D(by[u]) * FsConv.D(by[v]);
                    // The gap between the two fronts gets smaller when the normals point towards each other along the line that joins them.
                    if (closing && (FsConv.D(bx[v]) - FsConv.D(bx[u])) * (at[v] % nx - at[u] % nx) + (FsConv.D(by[v]) - FsConv.D(by[u])) * (at[v] / nx - at[u] / nx) >= 0) continue;
                    if (d < minDot) minDot = d;
                }
            }
            if (minDot > cosMax) continue;
            double dPsi = FsMath.Acos(Math.Max(-1, Math.Min(1, minDot))) * Rad;
            double theta0 = 180 - dPsi;
            double boost = SpreadMath.JunctionBoost(theta0, JP);
            if (boost > FsConv.D(ls.SJun[k]))
            {
                ls.SJun[k] = (float)boost;
                if (_inJun[k] != 1)
                {
                    _inJun[k] = 1;
                    _junList[_junCount++] = k;
                }
            }
        }
    }

    /// <summary>
    /// Rolling debris from burning steep cells with heavy fuel or high bark hazard. Items follow the D8 receivers of the filled
    /// surface but stop where the next cell is not lower on the DEM (a pit: the filled surface would route them uphill).
    /// </summary>
    private void RollDebris(SpreadEnvironment env, double dtS, double t)
    {
        DebrisParams DP = _p.Debris;
        int nx = _nx;
        double h = _h;
        GridSpec grid = _grid;
        byte[] bs = _field.BurnState;
        float[] tA = _field.ArrivalTime;
        float[] M = _mCacheSet ? _mCache : env.Moisture;
        float[] zr = _terrain.Elevation;
        for (int a = 0; a < _activeCount; a++)
        {
            int k = _active[a];
            if (bs[k] != (byte)BurnState.Burning) continue;
            double th = FsConv.D(_slope[k]);
            if (th < DP.MinSlopeDeg) continue;
            bool heavy = (_fc.Flags[k] & (int)FuelFlag.HeavyFuel) != 0;
            if (!heavy && !(FsConv.D(_fc.BarkHazard[k]) >= DP.MinBarkHazard)) continue;
            double lambda = DP.LambdaPerMin * SpreadMath.LogisticS(th, DP.SCentreDeg, DP.SWidthDeg) * (heavy ? 1 : DP.NonHeavyFactor) * (dtS / 60);
            double nItems = _rng.Poisson(lambda);
            for (int it = 0; it < nItems; it++)
            {
                List<float> path = [];
                int cur = k;
                double travel = 0;
                void Push(int q)
                {
                    int i = q % nx;
                    path.Add((float)(grid.X0 + i * h));
                    path.Add((float)(grid.Y0 + ((q - i) / nx) * h));
                }
                Push(cur);
                for (int s = 0; s < DP.MaxPathCells; s++)
                {
                    int nxt = _descent[cur];
                    // The filled-surface receiver routes pits over their spill point; debris cannot roll uphill (raw DEM).
                    if (nxt < 0 || !(zr[nxt] < zr[cur])) break;
                    int di = (nxt % nx) - (cur % nx);
                    double len = di != 0 && Math.Abs(nxt - cur) != 1 ? Math.Sqrt(2) * h : h;
                    cur = nxt;
                    travel += len;
                    Push(cur);
                    if (FsConv.D(_slope[cur]) < DP.StopSlopeDeg) break;
                    double fh = FsConv.D(_fc.FhsEl[cur]) / 4.0;
                    double p = DP.StopBase + DP.StopFhsGain * (fh < 0 ? 0 : fh > 1 ? 1 : fh);
                    if (_rng.Next() < 1 - FsMath.Pow(1 - p, len / DP.StepM)) break;
                }
                _debrisList.Add(new DebrisPath { Path = [.. path], T = t });
                if (cur != k && tA[cur] == float.PositiveInfinity && _canBurn[cur] == 1)
                {
                    double pIg = FuelPhysics.IgnitionProbability(FsConv.D(env.FuelTempC[cur]), FsConv.D(M[cur])) * FsConv.D(_fc.Receptivity[cur]);
                    if (_rng.Next() < pIg)
                    {
                        int i = cur % nx;
                        _pendingDebris.Add(new PendingDebris
                        {
                            Time = t + _rng.Range(DP.DelayMinS, DP.DelayMaxS),
                            X = grid.X0 + i * h,
                            Y = grid.Y0 + ((cur - i) / nx) * h,
                            Source = k,
                            Travel = travel,
                        });
                    }
                }
            }
        }
    }
}
