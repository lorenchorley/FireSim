// src/embers/EmberModel.ts: the flight of the particles (loft, rise, turbulent transport, lee eddy, exit of the domain).
namespace Fs.Solver.Embers;

public sealed partial class EmberModel
{
    /// <summary>
    /// Advance every particle to time + dt through the frozen wind: land, burn out, leave the domain; then call
    /// <paramref name="onIgnite"/> for the due ignitions and holdover conversions.
    /// </summary>
    public void Step(double dt, WindFn wind, TurbFn turb, LandingFn landing, IgniteFn onIgnite)
    {
        SyncIn();
        StepId = unchecked(StepId + 1); // new turbulence-cache generation (0 = never sampled)
        if (StepId == 0) StepId = 1;
        double t0 = Time;
        double t1 = t0 + dt;
        var p = Params;
        // Fire-scale ambient: wind direction at the fire, Briggs plume top, sub-grid plume field.
        if (FirePowerW > 0)
        {
            wind(_heatCx, _heatCy, 10, _wOut);
            double u = FsConv.D(_wOut[0]);
            double v = FsConv.D(_wOut[1]);
            if (u * u + v * v > 0.01) WindToDeg = ((FsMath.Atan2(u, v) / Units.Deg) % 360 + 360) % 360;
        }
        PlumeTop = DiagnosePlumeTop(wind);
        if (_loftMode == EmberLoft.Plume) _plume.Build(_sources, _dxa, wind);
        else _plume.Active = false;
        _victimsBuilt = false;
        // Decay the residence estimates.
        double bl = FsMath.Exp(-dt / p.Weights.LifeTau);
        for (int c = 0; c < NClasses; c++)
        {
            LifeS[c] *= bl;
            LifeN[c] *= bl;
        }
        int i = 0;
        while (i < Count)
        {
            if (Advance(i, t0, t1, wind, turb, landing)) RemoveAt(i, _goneAt);
            else i++;
        }
        ProcessIgnitions(t1, landing, onIgnite);
        Time = t1;
        _win.Advance(t1);
        SyncOut();
    }

    // Briggs plume top (m AGL) of the current fire power, or the override.
    private double DiagnosePlumeTop(WindFn wind)
    {
        var l = Params.Loft;
        double? over = _env.PlumeTopAGL;
        if (over != null && over.Value > 0) return over.Value;
        if (!(FirePowerW > 0)) return 0;
        double? n2 = _env.NSquared;
        double n = Math.Sqrt(Math.Max(n2 ?? l.NDefault * l.NDefault, 1e-6));
        double t = (_env.TemperatureC ?? _env.Weather?.Temperature ?? 25) + 273.15;
        double zf = Ground(_heatCx, _heatCy);
        double rho = RhoAt(zf);
        double q = Params.Transport.Chi * FirePowerW;
        double zp = PlumeTop > 0 ? PlumeTop : 800;
        for (int it = 0; it < 3; it++)
        {
            wind(_heatCx, _heatCy, Math.Max(10, l.UHeightFrac * zp), _wOut);
            double u = FsMath.Hypot(FsConv.D(_wOut[0]), FsConv.D(_wOut[1]));
            zp = EmberPhysics.BriggsPlumeRise(q, u, n, rho, t).Rise;
        }
        return Math.Min(l.ZpMax, Math.Max(l.ZpMin, zp));
    }

    // Fast-tier loft of a newborn: a random height under the plume top, capped, reached along the tilted plume axis.
    private void Loft(int i, WindFn wind)
    {
        var p = Params;
        State[i] = (byte)(State[i] & ~StNeedLoft);
        double zp = PlumeTop;
        double wc = p.Transport.Cw * FsConv.D(Fl13[i]);
        double x = FsConv.D(Px[i]);
        double y = FsConv.D(Py[i]);
        double zg = Ground(x, y);
        double h0 = FsConv.D(Pz[i]) - zg;
        double vt = FsConv.D(Vt0[i]) * DensAt(FsConv.D(Pz[i]));
        if (!(zp > h0) || !(wc > vt)) return;
        double ls = p.Loft.CapDecay > 0 ? p.Loft.CapDecay * zp : p.Transport.Zd;
        double zL = zp * Math.Sqrt(_r.Next());
        double zcap = ls * FsMath.Log(wc / vt);
        if (zL > zcap) zL = zcap;
        if (!(zL > h0 + 1)) return;
        double wr = Math.Max(wc - vt, p.Loft.RiseFloor * wc);
        double tRise = (zL - h0) / wr;
        wind(x, y, 0.5 * (h0 + zL), _wOut);
        double u = FsConv.D(_wOut[0]);
        double v = FsConv.D(_wOut[1]);
        double tilt = (zL - h0) / wc;
        Rx[i] = (float)(x + u * tilt);
        Ry[i] = (float)(y + v * tilt);
        Rz[i] = (float)(zg + zL);
        RiseT[i] = (float)(FsConv.D(Age[i]) + tRise);
        SumU[i] = (float)(FsConv.D(SumU[i]) + u * tilt);
        SumV[i] = (float)(FsConv.D(SumV[i]) + v * tilt);
        State[i] = (byte)(State[i] | StRising);
    }

    // Rise along the tilted plume axis until the release age. Returns the time used, or -1 when the particle is gone.
    private double RiseStep(int i, double rem, double tc, WindFn wind)
    {
        double rt = FsConv.D(RiseT[i]);
        double sx = FsConv.D(SrcX[i]);
        double sy = FsConv.D(SrcY[i]);
        double sz = FsConv.D(ZLaunch[i]);
        double tauB = FsConv.D(TauB[i]);
        double age = FsConv.D(Age[i]);
        double zgs = Ground(sx, sy);
        if (age + rem < rt)
        {
            age += rem;
            double f = age / rt;
            Px[i] = (float)(sx + (FsConv.D(Rx[i]) - sx) * f);
            Py[i] = (float)(sy + (FsConv.D(Ry[i]) - sy) * f);
            Pz[i] = (float)(sz + (FsConv.D(Rz[i]) - sz) * f);
            Age[i] = (float)age;
            double up = FsConv.D(Pz[i]) - zgs;
            if (up > FsConv.D(MaxH[i])) MaxH[i] = (float)up;
            if (age >= tauB)
            {
                BurntOut++;
                _goneAt = tc + rem;
                return -1;
            }
            return rem;
        }
        double dr = rt - age;
        age = rt;
        double x = FsConv.D(Rx[i]);
        double y = FsConv.D(Ry[i]);
        double z = FsConv.D(Rz[i]);
        Px[i] = (float)x;
        Py[i] = (float)y;
        Pz[i] = (float)z;
        Age[i] = (float)age;
        State[i] = (byte)(State[i] & ~StRising);
        double hh = z - zgs;
        if (hh > FsConv.D(MaxH[i])) MaxH[i] = (float)hh;
        if (age >= tauB)
        {
            BurntOut++;
            _goneAt = tc + dr;
            return -1;
        }
        if (x < _xMin || x > _xMax || y < _yMin || y > _yMax)
        {
            ExitDomain(i, x, y, hh, tc + dr, wind);
            _goneAt = tc + dr;
            return -1;
        }
        return dr;
    }

    // Advance particle i from max(t0, birth) to t1; true when it is gone. The hot loop: locals only, no allocation, the
    // mulberry32 draws inline and the exact burning-fall integral carried as r^(n+1).
    private bool Advance(int i, double t0, double t1, WindFn wind, TurbFn turb, LandingFn landing)
    {
        double tb = TBirth[i];
        double tc = tb > t0 ? tb : t0;
        double rem = t1 - tc;
        if (!(rem > 0)) return false;
        if ((State[i] & StNeedLoft) != 0) Loft(i, wind);
        if ((State[i] & StRising) != 0)
        {
            double used = RiseStep(i, rem, tc, wind);
            if (used < 0) return true;
            rem -= used;
            tc += used;
            if (!(rem > 1e-9)) return false;
        }
        var p = Params;
        var tp = p.Transport;
        var tu = p.Turbulence;
        int c = Cls[i];
        double tauB = FsConv.D(TauB[i]);
        double invTau = 1 / tauB;
        double vt0 = FsConv.D(Vt0[i]);
        int nCode = _clsNCode[c];
        double n = _clsN[c];
        double fl = _clsFloor[c];
        double tauN1 = tauB / (n + 1);
        double ac = tauB * (1 - _clsRc[c]); // age where the v_t floor starts
        double rpc = fl * _clsRc[c]; // r^(n+1) at the floor age
        double age = FsConv.D(Age[i]);
        double x = FsConv.D(Px[i]);
        double y = FsConv.D(Py[i]);
        double z = FsConv.D(Pz[i]);
        int st = State[i];
        double up = FsConv.D(Up[i]);
        double vp = FsConv.D(Vp[i]);
        double wp = FsConv.D(Wp[i]);
        double flameEnd = FsConv.D(FlameEnd[i]);
        double maxH = FsConv.D(MaxH[i]);
        double sumU = FsConv.D(SumU[i]);
        double sumV = FsConv.D(SumV[i]);
        double reflame = _clsReflame[c];
        double reflameDur = p.Ignition.ReflameDuration;
        double r = 1 - age * invTau;
        if (r < 0) r = 0;
        double rp = nCode == 0 ? r * r : nCode == 1 ? r * Math.Sqrt(r) : nCode == 2 ? r * Math.Sqrt(Math.Sqrt(r)) : FsMath.Pow(r, n + 1);
        var elev = _terrain.Elevation;
        int gnx = _nx;
        int gny = _ny;
        double gx0 = _gx0;
        double gy0 = _gy0;
        double h = _h;
        double invH = 1 / h;
        double fxMax = gnx - 1;
        double fyMax = gny - 1;
        double xMin = _xMin;
        double xMax = _xMax;
        double yMin = _yMin;
        double yMax = _yMax;
        var densLut = _densLut;
        double densLo = _densLo;
        double invDensDz = 1 / _densDz;
        int densTop = densLut.Length - 1;
        double zg = Ground(x, y);
        // Turbulence scales (z_i, w*, u*): sampled once per atmosphere column and step.
        var @out = _wOut;
        int tc3 = TurbColumn(x, y, turb);
        var tcache = _turbCache;
        double zi = FsConv.D(tcache[tc3]);
        double ws = FsConv.D(tcache[tc3 + 1]);
        double us = FsConv.D(tcache[tc3 + 2]);
        double sqrtCblA = Math.Sqrt(tu.CblA);
        double sigFree = tu.SigmaFree;
        double tMin = tu.TMin;
        double tMax = tu.TMax;
        double beta = tu.Beta;
        var sep = _mountainOn ? _sepField : null;
        var plume = _plume;
        bool plumeOn = plume.Active;
        double dxa = _dxa;
        double dz1 = _dz1;
        // Above the model top the ambient profile replaces the callback (only when a profile has been set).
        double modelTop = _profH.Length > 0 ? _modelTop : double.PositiveInfinity;
        double cfl = tp.Cfl;
        double dtMin = tp.DtMin;
        double dtMax = tp.DtMax;
        double dzGrowth = tp.DzGrowth;
        double landEps = tp.LandEps;
        double zd = tp.Zd;
        double[] nt = Sampling.NormalTable;
        var rr = _r;
        uint rs = rr.S; // mulberry32 state (written back before every exit)
        double u = 0;
        double v = 0;
        while (rem > 1e-9)
        {
            SubSteps++;
            double zagl = z - zg;
            double w;
            if (zagl > modelTop)
            {
                ProfileAt(zagl, @out);
                u = FsConv.D(@out[0]);
                v = FsConv.D(@out[1]);
                w = 0;
            }
            else
            {
                wind(x, y, zagl > 0 ? zagl : 0, @out);
                u = FsConv.D(@out[0]);
                v = FsConv.D(@out[1]);
                w = FsConv.D(@out[2]);
            }
            // Lee eddy: low over separated cells, blend toward a part of the ridge wind, upslope.
            if (sep != null)
            {
                int ci = FsConv.ToInt32((x - gx0) * invH + 0.5);
                int cj = FsConv.ToInt32((y - gy0) * invH + 0.5);
                if (ci >= 0 && cj >= 0 && ci < gnx && cj < gny)
                {
                    double s = FsConv.D(sep[cj * gnx + ci]);
                    if (s >= p.Mountain.SepMin)
                    {
                        if (LeeEddy(cj * gnx + ci, s, x, y, zagl, u, v, wind))
                        {
                            u = FsConv.D(@out[0]);
                            v = FsConv.D(@out[1]);
                            st |= StEddy;
                        }
                    }
                }
            }
            // Sub-grid plume (3-D tiers): w = max(w resolved, w sub-grid).
            double wsg = 0;
            double alpha = 0;
            if (plumeOn)
            {
                wsg = plume.Sample(x, y, z);
                if (wsg > 0)
                {
                    alpha = plume.LastAlpha;
                    if (wsg > w) w = wsg;
                }
            }
            // Terminal velocity now.
            int q = FsConv.ToInt32((z - densLo) * invDensDz + 0.5);
            if (q < 0) q = 0;
            else if (q > densTop) q = densTop;
            double dens = densLut[q];
            double vf = r > 0 ? rp / r : 0;
            if (vf < fl) vf = fl;
            double vtNow = vt0 * dens * vf;
            // Sub-step.
            double wrel = w + wp - vtNow;
            if (wrel < 0) wrel = -wrel;
            double uh = Math.Sqrt(u * u + v * v);
            double dzl = zagl * dzGrowth > dz1 ? zagl * dzGrowth : dz1;
            double b1 = wrel > 1e-6 ? dzl / wrel : 1e9;
            double b2 = uh > 1e-6 ? dxa / uh : 1e9;
            double dte = cfl * (b1 < b2 ? b1 : b2);
            if (dte < dtMin) dte = dtMin;
            if (dte > dtMax) dte = dtMax;
            if (dte > rem) dte = rem;
            double left = tauB - age;
            if (dte > left) dte = left;
            if (!(dte > 0))
            {
                rr.S = rs;
                BurntOut++;
                _goneAt = tc;
                return true;
            }
            // Turbulence sigmas and Lagrangian time scales.
            double su = 0;
            double sv = 0;
            double sw = 0;
            double th = tMax;
            double tw = tMax;
            double dsw2 = 0;
            double zz = zagl > 1 ? zagl : 1;
            if (zi > 0)
            {
                if (zz < tu.SlFrac * zi)
                {
                    su = tu.SlSigmaU * us;
                    sv = tu.SlSigmaV * us;
                    sw = tu.SlSigmaW * us;
                    if (sw > 0)
                    {
                        tw = (0.5 * zz) / sw;
                        tw = tw < tMin ? tMin : tw > tMax ? tMax : tw;
                    }
                    th = tw;
                }
                else if (zz < zi)
                {
                    if (ws > 0)
                    {
                        double zr = zz / zi;
                        double qq = 1 - 0.8 * zr;
                        double cb = FsMath.Cbrt(zr);
                        sw = ws * sqrtCblA * cb * qq;
                        su = tu.CblH * ws;
                        sv = su;
                        th = (tu.CblT * zi) / su;
                        th = th < tMin ? tMin : th > 10 * tMax ? 10 * tMax : th;
                        if (sw > 0)
                        {
                            tw = (tu.CblT * zi) / sw;
                            tw = tw < tMin ? tMin : tw > 10 * tMax ? 10 * tMax : tw;
                        }
                        dsw2 = ((tu.CblA * ws * ws) / zi) * (((2.0 / 3.0) * (qq * qq)) / cb - 1.6 * cb * cb * qq);
                    }
                    else
                    {
                        double f = FsMath.Pow(1 - zz / zi, tu.StableExp);
                        su = tu.SlSigmaU * us * f;
                        sv = tu.SlSigmaV * us * f;
                        sw = tu.SlSigmaW * us * f;
                        if (sw > 0)
                        {
                            tw = (0.5 * tu.SlFrac * zi) / sw;
                            tw = tw < tMin ? tMin : tw > tMax ? tMax : tw;
                        }
                        th = tw;
                        double s0 = tu.SlSigmaW * us;
                        dsw2 = -((2 * tu.StableExp * s0 * s0) / zi) * FsMath.Pow(1 - zz / zi, 2 * tu.StableExp - 1);
                    }
                    if (su < sigFree) su = sigFree;
                    if (sv < sigFree) sv = sigFree;
                    if (sw < sigFree) sw = sigFree;
                }
                else
                {
                    su = sigFree;
                    sv = sigFree;
                    sw = sigFree;
                    th = tu.TFree;
                    tw = tu.TFree;
                }
            }
            if (wsg > 0)
            {
                // In plume: sigma_w = alpha_p times the updraught at the particle.
                double spw = alpha * w;
                if (spw > sw)
                {
                    sw = spw;
                    tw = (0.5 * zz) / sw;
                    tw = tw < tMin ? tMin : tw > tMax ? tMax : tw;
                    dsw2 = (-2 * spw * spw) / zd;
                }
            }
            // Ornstein-Uhlenbeck update with crossing trajectories and the well-mixed drift.
            if (su > 0)
            {
                double rv = (beta * vtNow) / su;
                double e = FsMath.Exp((-dte * Math.Sqrt(1 + rv * rv)) / th);
                double sq = Math.Sqrt(1 - e * e);
                up = up * e + su * sq * nt[NextU32(ref rs) >> 20];
                vp = vp * e + sv * sq * nt[NextU32(ref rs) >> 20];
            }
            else if (up != 0 || vp != 0)
            {
                double e = FsMath.Exp(-dte / th);
                up *= e;
                vp *= e;
            }
            if (sw > 0)
            {
                double rv = (beta * vtNow) / sw;
                double e = FsMath.Exp((-dte * Math.Sqrt(1 + rv * rv)) / tw);
                wp = wp * e + sw * Math.Sqrt(1 - e * e) * nt[NextU32(ref rs) >> 20] + 0.5 * dsw2 * dte;
            }
            else if (wp != 0) wp *= FsMath.Exp(-dte / tw);
            // Exact burning fall over [age, age + dte].
            double a1 = age + dte;
            double r1 = 1 - a1 * invTau;
            if (r1 < 0) r1 = 0;
            double rp1 = nCode == 0 ? r1 * r1 : nCode == 1 ? r1 * Math.Sqrt(r1) : nCode == 2 ? r1 * Math.Sqrt(Math.Sqrt(r1)) : FsMath.Pow(r1, n + 1);
            double fi;
            if (a1 <= ac) fi = tauN1 * (rp - rp1);
            else if (age >= ac) fi = fl * dte;
            else fi = tauN1 * (rp - rpc) + fl * (a1 - ac);
            double fall = vt0 * dens * fi;
            r = r1;
            rp = rp1;
            // Move.
            double xPrev = x;
            double yPrev = y;
            double zPrev = z;
            double zgPrev = zg;
            double ut = u + up;
            double vt = v + vp;
            x += ut * dte;
            y += vt * dte;
            z += (w + wp) * dte - fall;
            sumU += ut * dte;
            sumV += vt * dte;
            age = a1;
            rem -= dte;
            double tPrev = tc;
            tc += dte;
            // Glowing stringybark re-flames with a hazard.
            if (reflame > 0 && age >= flameEnd)
            {
                double lt = reflame * dte;
                if (NextU32(ref rs) / 4294967296.0 < lt * (1 - 0.5 * lt))
                {
                    flameEnd = age + reflameDur;
                    st |= StReflamed;
                }
            }
            // Non-finite state (a NaN wind sample): the particle is lost, never rendered or landed.
            if (double.IsNaN(x) || double.IsNaN(y) || double.IsNaN(z))
            {
                rr.S = rs;
                BurntOut++;
                _goneAt = tc;
                return true;
            }
            // Left the domain: analytic continuation.
            if (x < xMin || x > xMax || y < yMin || y > yMax)
            {
                rr.S = rs;
                StoreState(i, x, y, z, up, vp, wp, age, flameEnd, maxH, sumU, sumV, st);
                ExitDomain(i, x, y, zPrev - zgPrev, tc, wind);
                _goneAt = tc;
                return true;
            }
            // Ground under the new position (bilinear on the fire grid, clamped at the edges).
            {
                double fx = (x - gx0) * invH;
                double fy = (y - gy0) * invH;
                if (fx < 0) fx = 0;
                else if (fx > fxMax) fx = fxMax;
                if (fy < 0) fy = 0;
                else if (fy > fyMax) fy = fyMax;
                int gi = FsConv.ToInt32(fx);
                int gj = FsConv.ToInt32(fy);
                if (gi > gnx - 2) gi = gnx - 2;
                if (gj > gny - 2) gj = gny - 2;
                double tx = fx - gi;
                double ty = fy - gj;
                int gk = gj * gnx + gi;
                double e00 = FsConv.D(elev[gk]);
                double e10 = FsConv.D(elev[gk + 1]);
                double e01 = FsConv.D(elev[gk + gnx]);
                double e11 = FsConv.D(elev[gk + gnx + 1]);
                zg = (e00 + (e10 - e00) * tx) * (1 - ty) + (e01 + (e11 - e01) * tx) * ty;
            }
            if (z <= zg + landEps)
            {
                rr.S = rs;
                double hp = zPrev - zgPrev;
                double hl = z - zg;
                double f = hp - hl > 1e-9 ? Math.Min(1, Math.Max(0, hp / (hp - hl))) : 1;
                double xl = xPrev + (x - xPrev) * f;
                double yl = yPrev + (y - yPrev) * f;
                double zgl = Ground(xl, yl);
                double ageL = age - dte * (1 - f);
                StoreState(i, xl, yl, zgl, up, vp, wp, ageL, flameEnd, maxH, sumU - ut * dte * (1 - f), sumV - vt * dte * (1 - f), st);
                _goneAt = tPrev + dte * f;
                Land(i, xl, yl, zgl, u, v, _goneAt, landing);
                return true;
            }
            double hn = z - zg;
            if (hn > maxH) maxH = hn;
            if (age >= tauB - 1e-9)
            {
                rr.S = rs;
                BurntOut++;
                _goneAt = tc;
                return true;
            }
        }
        rr.S = rs;
        StoreState(i, x, y, z, up, vp, wp, age, flameEnd, maxH, sumU, sumV, st);
        return false;
    }

    // One mulberry32 draw on a local copy of the state; the same stream as FastRng.Next, without the division.
    private static uint NextU32(ref uint state)
    {
        uint t = state = unchecked(state + 0x6d2b79f5u);
        t = unchecked((t ^ (t >> 15)) * (t | 1));
        t ^= unchecked(t + (t ^ (t >> 7)) * (t | 61));
        return t ^ (t >> 14);
    }

    // Offset into the turbulence cache of the column of (x, y); turb is sampled there once per step.
    private int TurbColumn(double x, double y, TurbFn turb)
    {
        int ci = FsConv.ToInt32((x - _xMin) / _dxa);
        int cj = FsConv.ToInt32((y - _yMin) / _dxa);
        if (ci < 0) ci = 0;
        else if (ci >= _nxa) ci = _nxa - 1;
        if (cj < 0) cj = 0;
        else if (cj >= _nya) cj = _nya - 1;
        int col = cj * _nxa + ci;
        if (_turbStamp[col] != StepId)
        {
            _turbStamp[col] = StepId;
            var t = _tOut;
            turb(_xMin + (ci + 0.5) * _dxa, _yMin + (cj + 0.5) * _dxa, 10, t);
            _turbCache[3 * col] = t[0];
            _turbCache[3 * col + 1] = t[1];
            _turbCache[3 * col + 2] = t[2];
        }
        return 3 * col;
    }

    // Lee eddy wind on separated cell k. Writes (u, v) to _wOut; false (and _wOut untouched) above the eddy or on flat ground.
    private bool LeeEddy(int k, double s, double x, double y, double zagl, double u, double v, WindFn wind)
    {
        var m = Params.Mountain;
        double relief = ReliefAt(k);
        double asp = FsConv.D(_terrain.AspectDeg[k]);
        if (!(zagl < m.EddyDepth * relief) || double.IsNaN(asp)) return false;
        var uRidge = _env.URidge;
        double ur = uRidge != null ? FsConv.D(uRidge[k]) : double.NaN;
        var @out = _wOut;
        if (double.IsNaN(ur))
        {
            wind(x, y, relief, @out);
            ur = FsMath.Hypot(FsConv.D(@out[0]), FsConv.D(@out[1]));
        }
        double a = asp * Units.Deg;
        @out[0] = (float)((1 - s) * u - s * m.EddyFraction * ur * FsMath.Sin(a));
        @out[1] = (float)((1 - s) * v - s * m.EddyFraction * ur * FsMath.Cos(a));
        return true;
    }

    private void StoreState(int i, double x, double y, double z, double up, double vp, double wp, double age, double flameEnd,
        double maxH, double sumU, double sumV, int st)
    {
        Px[i] = (float)x;
        Py[i] = (float)y;
        Pz[i] = (float)z;
        Up[i] = (float)up;
        Vp[i] = (float)vp;
        Wp[i] = (float)wp;
        Age[i] = (float)age;
        FlameEnd[i] = (float)flameEnd;
        MaxH[i] = (float)maxH;
        SumU[i] = (float)sumU;
        SumV[i] = (float)sumV;
        State[i] = (byte)st;
    }

    // Domain exit: the remaining burning fall takes t; the distance beyond the edge is the mean ambient speed times t.
    private void ExitDomain(int i, double x, double y, double zagl, double t, WindFn wind)
    {
        var p = Params;
        LeftDomain++;
        double wgt = FsConv.D(W[i]);
        _win.Add(t, Win.Exits, wgt);
        int c = Cls[i];
        double age = FsConv.D(Age[i]);
        double h = zagl > 0 ? zagl : 0;
        double dens = DensAt(FsConv.D(Pz[i]));
        double tFall = EmberPhysics.FallTime(FsConv.D(TauB[i]), _clsN[c], _clsFloor[c], age, h / (FsConv.D(Vt0[i]) * dens));
        if (!(tFall < double.PositiveInfinity)) return; // burns out before landing
        double ubar;
        if (_profH.Length > 0) ubar = ProfileMean(h);
        else
        {
            double xe = x < _xMin ? _xMin : x > _xMax ? _xMax : x;
            double ye = y < _yMin ? _yMin : y > _yMax ? _yMax : y;
            wind(xe, ye, 0.5 * h, _tOut);
            ubar = FsMath.Hypot(FsConv.D(_tOut[0]), FsConv.D(_tOut[1]));
        }
        double d = ubar * tFall;
        bool flaming = age + tFall < FsConv.D(FlameEnd[i]);
        double pig = Fuel.Moisture.FuelPhysics.IgnitionProbability(
            _env.AmbientFuelTempC ?? p.Ignition.AmbientFuelTemp, _env.AmbientMoisture ?? p.Ignition.AmbientMoisture);
        double s = flaming ? 1 : p.Ignition.GlowFactor * Clamp01(p.Ignition.AmbientBedWind / p.Ignition.BedWindRef);
        double bin = Math.Min(p.Stats.EdgeBins - 1, Math.Floor(d / p.Stats.EdgeBinM));
        if (!double.IsNaN(bin)) _win.AddHist(t, FsConv.ToInt32(bin), wgt * pig);
        _win.Add(t, Win.ExitExpected, wgt * pig);
        if (pig * s >= p.Ignition.CapableP) _win.Add(t, Win.ExitAlive, wgt);
    }
}
