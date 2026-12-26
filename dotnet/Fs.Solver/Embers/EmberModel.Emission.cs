// src/embers/EmberModel.ts: the emission of embers by the burning cells, the class weights and the new particles.
namespace Fs.Solver.Embers;

public sealed partial class EmberModel
{
    /// <summary>Emit firebrands from the burning cells over [time, time + dt] (s from the start of the scenario).</summary>
    public void Emit(FireField fire, FuelMap fuel, int[] burning, double dt, double time, FireAux aux)
    {
        SyncIn();
        _fuel = fuel;
        Time = time;
        _vlsActive = aux.VlsActive;
        _sepField = _env.Sep ?? aux.Sep;
        _ncField = aux.Nc;
        var p = Params;
        var e = p.Emission;
        double tEnd = time + dt;
        int nx = _nx;
        int ny = _ny;
        // 1. Track newly burning cells (front list and 8 neighbours, so that interior cells are not missed).
        for (int q = 0; q < burning.Length; q++)
        {
            int k = burning[q];
            AddCell(k, fire, fuel, tEnd);
            int i = k % nx;
            int j = (k - i) / nx;
            for (int dj = -1; dj <= 1; dj++)
            {
                int jj = j + dj;
                if (jj < 0 || jj >= ny) continue;
                for (int di = -1; di <= 1; di++)
                {
                    int ii = i + di;
                    if (ii < 0 || ii >= nx || (di == 0 && dj == 0)) continue;
                    AddCell(jj * nx + ii, fire, fuel, tEnd);
                }
            }
        }
        // 2. Exact emission integrals per cell and class over the window.
        int nAct = NAct;
        if (_scratchN.Length < nAct * NClasses)
        {
            int size = FsConv.ToInt32(Math.Ceiling(nAct * 1.5));
            _scratchN = new double[size * NClasses];
            _scratchT0 = new double[size];
            _scratchT1 = new double[size];
        }
        var sN = _scratchN;
        var classSum = _classSum;
        Array.Clear(classSum);
        double heat = 0;
        double hx = 0;
        double hy = 0;
        var vls = _vlsActive;
        bool plumeOn = _loftMode == EmberLoft.Plume;
        double cw = p.Transport.Cw;
        foreach (int c in _usedCols) _colIndex[c] = -1;
        _usedCols.Clear();
        _sources.Clear();
        for (int a = 0; a < nAct; a++)
        {
            double tArr = ATArr[a];
            double tau = FsConv.D(ATau[a]);
            double t0 = Math.Max(AUntil[a], tArr);
            double tFin = tArr + e.FlamingWindow * tau;
            double t1 = Math.Min(tEnd, tFin);
            _scratchT0[a] = t0;
            _scratchT1[a] = t1;
            for (int c = 0; c < NClasses; c++) sN[a * NClasses + c] = 0;
            if (!(t1 > t0)) continue;
            double frac = (FsMath.Exp(-(t0 - tArr) / tau) - FsMath.Exp(-(t1 - tArr) / tau)) / E3;
            int k = ACell[a];
            double amp = FsConv.D(AAmp[a]);
            if (amp > 0)
            {
                int m = AMask[a];
                double boost = vls != null && vls[k] != 0 ? e.VlsBoost : 1;
                for (int c = 0; c < NClasses; c++)
                {
                    double sh = _shareTable[m * NClasses + c];
                    if (sh == 0) continue;
                    double dN = amp * sh * frac * (c <= ClsTwig ? boost : 1);
                    sN[a * NClasses + c] = dN;
                    classSum[c] += dN;
                }
            }
            double hk = FsConv.D(AHeat[a]) * frac; // kJ released in the window
            heat += hk;
            double cx = _gx0 + (k % nx) * _h;
            double cy = _gy0 + (k / nx) * _h;
            hx += hk * cx;
            hy += hk * cy;
            if (plumeOn && AFL13[a] > 0)
            {
                int col = FsConv.ToInt32(Math.Floor((cx - _xMin) / _dxa) + Math.Floor((cy - _yMin) / _dxa) * _nxa);
                double w0 = cw * FsConv.D(AFL13[a]);
                double alpha = vls != null && vls[k] != 0 ? p.Transport.AlphaPVls : p.Transport.AlphaP;
                int s = _colIndex[col];
                if (s < 0)
                {
                    _colIndex[col] = _sources.Push(cx, cy, FsConv.D(_terrain.Elevation[k]), w0, alpha);
                    _usedCols.Add(col);
                }
                else if (w0 > _sources.W0[s])
                {
                    _sources.X[s] = cx;
                    _sources.Y[s] = cy;
                    _sources.Z0[s] = FsConv.D(_terrain.Elevation[k]);
                    _sources.W0[s] = w0;
                    _sources.Alpha[s] = alpha;
                }
                else if (alpha > _sources.Alpha[s]) _sources.Alpha[s] = alpha;
            }
            AUntil[a] = t1;
        }
        for (int c = 0; c < NClasses; c++) Emitted[c] += classSum[c];
        if (dt > 0)
        {
            // Fire power of the emitting cells, bias-corrected moving average (plume input, Briggs).
            double bp = FsMath.Exp(-dt / p.Loft.PowerTau);
            PowerM = PowerM * bp + ((heat * 1000) / dt) * (1 - bp);
            PowerNorm = PowerNorm * bp + (1 - bp);
            FirePowerW = PowerM / PowerNorm;
        }
        if (heat > 0)
        {
            _heatCx = hx / heat;
            _heatCy = hy / heat;
        }
        // 3. Class weights W_c.
        if (dt > 0)
        {
            double beta = FsMath.Exp(-dt / p.Weights.RateTau);
            RateNorm = RateNorm * beta + (1 - beta);
            for (int c = 0; c < NClasses; c++)
            {
                RateNow[c] = classSum[c] / dt;
                _rateM[c] = _rateM[c] * beta + RateNow[c] * (1 - beta);
            }
            UpdateWeights();
        }
        // 4. Super-particles.
        _victimsBuilt = false;
        for (int a = 0; a < nAct; a++)
        {
            double t0 = _scratchT0[a];
            double t1 = _scratchT1[a];
            if (!(t1 > t0)) continue;
            for (int c = 0; c < NClasses; c++)
            {
                double dN = sN[a * NClasses + c];
                if (!(dN > 0)) continue;
                double np = _r.Poisson(dN / WC[c]);
                for (int q = 0; q < np; q++) Spawn(a, c, t0 + (t1 - t0) * _r.Next());
            }
        }
        _victimsBuilt = false;
        // 5. Retire burnt-out emitters.
        int b = 0;
        while (b < NAct)
        {
            if (ATArr[b] + e.FlamingWindow * FsConv.D(ATau[b]) <= tEnd)
            {
                CellState[ACell[b]] = 2;
                RemoveActive(b);
            }
            else b++;
        }
        SyncOut();
    }

    private EmberCellFuel CellFuel(int k) => _cellFuelFn != null ? _cellFuelFn(k) : FuelInfo.CatalogueCellFuel(_fuel, k, _cf);

    // Start tracking cell k if it has ignited by tEnd (emission, heat and plume source).
    private void AddCell(int k, FireField fire, FuelMap fuel, double tEnd)
    {
        if (CellState[k] != 0) return;
        double tArr = FsConv.D(fire.ArrivalTime[k]);
        if (!(tArr <= tEnd)) return;
        if (fire.BurnState[k] == (byte)BurnState.NonFlammable)
        {
            CellState[k] = 2;
            return;
        }
        var e = Params.Emission;
        var cf = CellFuel(k);
        // A non-finite intensity, spread rate, flame height or bark hazard emits nothing.
        double iRaw = FsConv.D(fire.Intensity[k]);
        double intensity = iRaw > 0 && iRaw < double.PositiveInfinity ? iRaw : 0;
        double rRaw = FsConv.D(fire.Ros[k]);
        double ros = rRaw > e.RosFloor ? rRaw : e.RosFloor;
        double fhRaw = FsConv.D(fire.FlameHeight[k]);
        double fh = fhRaw > 0 ? fhRaw : 0;
        double bhRaw = FsConv.D(fuel.BarkHazard[k]);
        double bh = !double.IsNaN(bhRaw) ? bhRaw : 0;
        double h = _h;
        double amp = 0;
        int mask = 0;
        if (cf.Spotting && intensity > 0)
        {
            double ev = (fh - 1) / (e.HBark - 1);
            double g = (intensity - e.OnsetI0) / (e.OnsetI1 - e.OnsetI0);
            double ee = ev > 0 ? (ev < 1 ? ev : 1) : 0;
            double gg = g > 0 ? (g < 1 ? g : 1) : 0;
            amp = e.E0 * e.DensityScale * FsMath.Pow(e.BarkBase, bh - e.BarkRef) * (intensity / 1000) * ee * gg * h * (h / ros);
            if (!(amp > 0 && amp < double.PositiveInfinity)) amp = 0;
            if (FuelInfo.HasStringybark(cf, e.MixedIsStringy)) mask |= 1 << ClsFlake;
            if (bh >= e.RibbonMinBh && FuelInfo.HasRibbonBark(cf, e.MixedIsRibbon)) mask |= 1 << ClsRibbon;
            if (cf.HOEff > 0 && fh > e.LeafFhFrac * cf.HOEff) mask |= 1 << ClsLeaf;
            mask |= (1 << ClsTwig) | (1 << 4);
        }
        EnsureActive(NAct + 1);
        int a = NAct++;
        ACell[a] = k;
        // A cell first seen after it ignited does not dump its past emission into the current window.
        AUntil[a] = tArr > Time ? tArr : Time;
        ATArr[a] = tArr;
        ATau[a] = (float)(cf.TauF > 0 ? cf.TauF : 30);
        AAmp[a] = (float)amp;
        AMask[a] = (byte)mask;
        double t = (_env.TemperatureC ?? _env.Weather?.Temperature ?? 25) + 273.15;
        AFL13[a] = (float)(intensity > 0
            ? FsMath.Cbrt(EmberPhysics.LineBuoyancyFlux(intensity, RhoAt(FsConv.D(_terrain.Elevation[k])), t, Params.Transport.Chi))
            : 0);
        AHeat[a] = (float)(intensity > 0 ? (intensity / ros) * h * h : 0);
        AFH[a] = (float)fh;
        AHO[a] = (float)cf.HOEff;
        AI[a] = (float)intensity;
        CellState[k] = 1;
    }

    private void EnsureActive(int n)
    {
        if (n <= ACell.Length) return;
        int cap = Math.Max(n, ACell.Length * 2);
        Array.Resize(ref ACell, cap);
        Array.Resize(ref AUntil, cap);
        Array.Resize(ref ATArr, cap);
        Array.Resize(ref ATau, cap);
        Array.Resize(ref AAmp, cap);
        Array.Resize(ref AMask, cap);
        Array.Resize(ref AFL13, cap);
        Array.Resize(ref AHeat, cap);
        Array.Resize(ref AFH, cap);
        Array.Resize(ref AHO, cap);
        Array.Resize(ref AI, cap);
    }

    private void RemoveActive(int a)
    {
        int l = --NAct;
        if (a == l) return;
        ACell[a] = ACell[l];
        AUntil[a] = AUntil[l];
        ATArr[a] = ATArr[l];
        ATau[a] = ATau[l];
        AAmp[a] = AAmp[l];
        AMask[a] = AMask[l];
        AFL13[a] = AFL13[l];
        AHeat[a] = AHeat[l];
        AFH[a] = AFH[l];
        AHO[a] = AHO[l];
        AI[a] = AI[l];
    }

    // Measured mean slot residence of class c (moving average with the proposal mean as a prior).
    private double LifeEstimate(int c)
    {
        double n0 = Params.Weights.LifePriorCount;
        return (LifeS[c] + n0 * _lifePrior[c]) / (LifeN[c] + n0);
    }

    // Class weights with the budget shared by water-filling: a class at its floor gives its unused share to the others.
    private void UpdateWeights()
    {
        var pw = Params.Weights;
        double budget = pw.BudgetFraction * _maxEmbers;
        var nbar = _wTmpRate;
        var life = _wTmpLife;
        var low = _wTmpLow;
        var free = _wTmpFree;
        int present = 0;
        for (int c = 0; c < NClasses; c++)
        {
            double nb = RateNorm > 0 ? _rateM[c] / RateNorm : 0;
            nbar[c] = nb > RateNow[c] ? nb : RateNow[c];
            if (nbar[c] > 0) present++;
        }
        if (present == 0) return;
        double pi0 = 1.0 / present;
        for (int c = 0; c < NClasses; c++)
        {
            free[c] = (byte)(nbar[c] > 0 ? 1 : 0);
            if (free[c] == 0) continue;
            life[c] = LifeEstimate(c);
            double thr = (nbar[c] * _lifeFloor[c]) / (pi0 * budget);
            low[c] = thr > pw.WMin ? thr : pw.WMin;
        }
        double rest = budget;
        int nFree = present;
        for (int it = 0; it < NClasses && nFree > 0; it++)
        {
            double share = rest / nFree;
            bool changed = false;
            for (int c = 0; c < NClasses; c++)
            {
                if (free[c] == 0) continue;
                double w = (nbar[c] * life[c]) / share;
                if (!(w > low[c]))
                {
                    WC[c] = low[c];
                    rest -= (nbar[c] * life[c]) / low[c];
                    free[c] = 0;
                    nFree--;
                    changed = true;
                }
            }
            if (!changed) break;
        }
        if (nFree > 0)
        {
            double share = Math.Max(rest, 0) / nFree;
            for (int c = 0; c < NClasses; c++)
            {
                if (free[c] == 0) continue;
                double w = share > 0 ? (nbar[c] * life[c]) / share : low[c];
                WC[c] = w > low[c] ? w : low[c];
            }
        }
    }

    // Create one particle of class c from active emitter a, born at tBirth. The order of the draws is part of the result.
    private void Spawn(int a, int c, double tBirth)
    {
        int i = AcquireSlot();
        if (i < 0)
        {
            WCarry[c] += WC[c];
            return;
        }
        var p = Params;
        var e = p.Emission;
        var cp = p.Classes[c];
        var d = Sampling.SampleClass(cp, _r, _draw, p);
        int k = ACell[a];
        int ci = k % _nx;
        int cj = (k - ci) / _nx;
        double x = _gx0 + (ci + _r.Next() - 0.5) * _h;
        double y = _gy0 + (cj + _r.Next() - 0.5) * _h;
        double zg = Ground(x, y);
        double fh = FsConv.D(AFH[a]);
        double ho = FsConv.D(AHO[a]);
        double hl;
        switch (cp.Launch)
        {
            case LaunchRule.Bark:
                hl = _r.Range(0.3, 1) * Math.Min(fh, e.HBark);
                break;
            case LaunchRule.Ribbon:
                if ((ho > 0 && fh > e.LeafFhFrac * ho) || FsConv.D(AI[a]) > e.RibbonCrownI)
                {
                    double top = ho > 0 ? ho : Math.Min(fh, e.HBark);
                    hl = _r.Range(e.CrownBaseFrac * top, top);
                }
                else hl = _r.Range(0.3, 1) * Math.Min(fh, e.HBark);
                break;
            case LaunchRule.Canopy:
                hl = ho;
                break;
            case LaunchRule.Flame:
                hl = _r.Range(0.5, 1) * fh;
                break;
            default:
                hl = e.HeavyLaunch;
                break;
        }
        // VLS injection: launch at crest height (classes 1 to 4).
        if (c <= ClsTwig && _vlsActive != null && _vlsActive[k] != 0)
        {
            double zc = CrestHeight(k);
            if (zc > zg + hl) hl = zc - zg;
        }
        if (!(hl > 0.1)) hl = 0.1;
        double wNew = (WC[c] + WCarry[c]) * d.Weight;
        WCarry[c] = 0;
        InitParticle(i, c, x, y, zg + hl, zg, d.Vt0, d.TauF, d.TauB, wNew, tBirth, k, _ncField != null ? _ncField[k] : 0, FsConv.D(AFL13[a]));
        SrcClass[i] = (byte)SourceClassCode(k);
        if (_loftMode == EmberLoft.Briggs) State[i] = StNeedLoft;
    }

    private void InitParticle(int i, int c, double x, double y, double z, double zg, double vt0, double tauF, double tauB, double w,
        double tBirth, int k, double cn, double fl13)
    {
        Px[i] = (float)x;
        Py[i] = (float)y;
        Pz[i] = (float)z;
        Up[i] = 0;
        Vp[i] = 0;
        Wp[i] = 0;
        Age[i] = 0;
        Vt0[i] = (float)vt0;
        TauB[i] = (float)tauB;
        FlameEnd[i] = (float)tauF;
        W[i] = (float)w;
        ZLaunch[i] = (float)z;
        MaxH[i] = (float)Math.Max(0, z - zg);
        SumU[i] = 0;
        SumV[i] = 0;
        Cn[i] = (float)cn;
        SrcX[i] = (float)x;
        SrcY[i] = (float)y;
        Rx[i] = (float)x;
        Ry[i] = (float)y;
        Rz[i] = (float)z;
        RiseT[i] = 0;
        Fl13[i] = (float)fl13;
        TBirth[i] = tBirth;
        Cls[i] = (byte)c;
        State[i] = 0;
        SrcClass[i] = 1;
        SrcCell[i] = k;
    }

    // A free slot, or -1. When the budget is full the oldest glowing leaf or twig is dropped first. When none is left the
    // newborn is refused, and the caller carries its weight to the next particle of the class.
    private int AcquireSlot()
    {
        if (Count < _maxEmbers) return Count++;
        if (!_victimsBuilt) BuildVictims();
        Dropped++;
        if (_victimList.Count == 0) return -1;
        int v = _victimList[^1];
        _victimList.RemoveAt(_victimList.Count - 1);
        RecordResidence(v, Time);
        return v;
    }

    // Glowing leaf and twig particles, youngest first: the last one is the oldest.
    private void BuildVictims()
    {
        var pri = _victimList;
        pri.Clear();
        for (int i = 0; i < Count; i++)
        {
            if (Age[i] < FlameEnd[i]) continue; // flaming: keep
            int c = Cls[i];
            if (c == ClsLeaf || c == ClsTwig) pri.Add(i);
        }
        var age = Age;
        pri.Sort((a, b) =>
        {
            double d = FsConv.D(age[a]) - FsConv.D(age[b]);
            return d < 0 ? -1 : d > 0 ? 1 : b - a;
        });
        _victimsBuilt = true;
    }

    // Crest height upwind of cell k (m ASL) for the VLS launch.
    private double CrestHeight(int k)
    {
        double from = (WindToDeg + 180) % 360;
        var c = _env.Crest?.Invoke(k, from);
        if (c != null) return c.ZCrest;
        double ux = FsMath.Sin(from * Units.Deg);
        double uy = FsMath.Cos(from * Units.Deg);
        double x0 = _gx0 + (k % _nx) * _h;
        double y0 = _gy0 + (k / _nx) * _h;
        double zmax = FsConv.D(_terrain.Elevation[k]);
        double steps = Math.Ceiling(Params.Mountain.CrestSearch / _h);
        for (int s = 1; s <= steps; s++)
        {
            double x = x0 + ux * s * _h;
            double y = y0 + uy * s * _h;
            if (x < _xMin || x > _xMax || y < _yMin || y > _yMax) break;
            double z = Ground(x, y);
            if (z > zmax) zmax = z;
        }
        return zmax;
    }

    // Location class of source cell k (0 ridge, 1 windward, 2 leeward, 3 valley).
    private int SourceClassCode(int k)
    {
        var t = _terrain;
        var m = Params.Mountain;
        var lf = (Landform)t.Landform[k];
        double tpi = FsConv.D(t.Tpi[k]);
        if (lf == Landform.Ridge || lf == Landform.Peak || lf == Landform.Spur || tpi >= m.TpiRidge) return 0;
        if (lf == Landform.ValleyFloor || lf == Landform.Gully || tpi <= m.TpiValley) return 3;
        double asp = FsConv.D(t.AspectDeg[k]);
        if (double.IsNaN(asp)) return 1;
        return FsMath.Cos((asp - WindToDeg) * Units.Deg) > 0 ? 2 : 1;
    }
}
