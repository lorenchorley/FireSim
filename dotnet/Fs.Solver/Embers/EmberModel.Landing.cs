// src/embers/EmberModel.ts: landing, spot ignition, delays and holdovers.
namespace Fs.Solver.Embers;

public sealed partial class EmberModel
{
    // Landing: exclusion zone, ignition probability, pile synergy, spot probability, delays, holdovers.
    private void Land(int i, double xl, double yl, double zgl, double uAir, double vAir, double t, LandingFn landing)
    {
        var p = Params;
        var ig = p.Ignition;
        int k = CellIndex(xl, yl);
        double wgt = FsConv.D(W[i]);
        int c = Cls[i];
        double age = FsConv.D(Age[i]);
        double tauB = FsConv.D(TauB[i]);
        bool flaming = Age[i] < FlameEnd[i];
        int st = State[i];
        var stateName = flaming ? ((st & StReflamed) != 0 ? LandingState.Reflamed : LandingState.Flaming) : LandingState.Glowing;
        double travel = FsMath.Hypot(xl - FsConv.D(SrcX[i]), yl - FsConv.D(SrcY[i]));
        _win.Add(t, Win.Landings, wgt);
        if (k >= 0) _ovLanding.Add(k, wgt / (_h * _h), t);
        var info = landing(xl, yl);
        var outcome = LandingOutcome.Discarded;
        double prob = 0;
        double pSpot = 0;
        bool scheduled = false;
        bool hold = false;
        if (info.Burnable && !info.Burnt && k >= 0)
        {
            // Exclusion zone: short-range spotting is already inside the empirical rate of spread.
            double dex = Math.Max(ig.ExclusionCells * _h, info.RosLocal * ig.ExclusionTime);
            bool downwind = true;
            if (info.DistToFront < dex)
            {
                double wx = uAir;
                double wy = vAir;
                if (wx * wx + wy * wy < 0.01)
                {
                    wx = FsMath.Sin(WindToDeg * Units.Deg);
                    wy = FsMath.Cos(WindToDeg * Units.Deg);
                }
                double fx = info.FrontDirX;
                double fy = info.FrontDirY;
                downwind = fx == 0 && fy == 0 ? true : fx * wx + fy * wy > 0;
            }
            if (info.DistToFront < dex && downwind)
            {
                outcome = LandingOutcome.ShortRange;
                _win.Add(t, Win.ShortRange, wgt);
            }
            else
            {
                outcome = LandingOutcome.Attempt;
                double sState = flaming ? 1 : ig.GlowFactor * Clamp01(info.BedWindMs / ig.BedWindRef);
                double fam = info.Family switch
                {
                    FuelFamily.Vesta2 or FuelFamily.Pine => Math.Min(1, info.SurfaceHazard / 2),
                    FuelFamily.Heath => Math.Min(1, info.NearSurfaceHazard / 2),
                    FuelFamily.Grass => Clamp01(info.Curing / 100),
                    _ => 0,
                };
                double rec = _cellFuelFn != null ? _cellFuelFn(k).Receptivity : FuelInfo.CatalogueReceptivity(_fuel, k);
                double m = Math.Max(0, 1 - age / tauB);
                prob = Fuel.Moisture.FuelPhysics.IgnitionProbability(info.FuelTempC, info.Moisture) * sState * rec * fam * Math.Sqrt(Math.Sqrt(m));
                // Pile synergy: several real brands in one cell within the window.
                if (t - PileT0[k] > ig.PileWindow)
                {
                    PileT0[k] = t;
                    PileN[k] = 0;
                }
                double pn = FsConv.D(PileN[k]) + wgt; // the sum before the float32 store, as in the TypeScript
                PileN[k] = (float)pn;
                if (pn >= ig.PileMin) prob *= 1 + ig.PileGain * Math.Min(pn - 1, ig.PileMaxN);
                if (prob > ig.PMax) prob = ig.PMax;
                if (prob >= ig.CapableP)
                {
                    _win.Add(t, Win.Capable, wgt);
                    _win.Max(t, travel);
                }
                if (prob > 0) _ovIgnition.Add(k, wgt * prob, t);
                pSpot = 1 - FsMath.Exp(-wgt * prob);
                if (pSpot > 0 && _r.Next() < pSpot)
                {
                    var (lo, hi) = flaming ? ig.DelayFlaming : ig.DelayGlowing;
                    double due = t + _r.Range(lo, hi);
                    var prov = Provenance(i, zgl, k, stateName, info.Moisture, prob, travel);
                    Schedule(new EmberPendingIgnition { Due = due, X = xl, Y = yl, Travel = travel, Prov = prov });
                    scheduled = true;
                }
                else if (!flaming)
                {
                    // Holdover: a share of the glowing brands that did not start a fire now smoulder in heavy fuel.
                    bool heavy = info.SurfaceHazard >= ig.HoldoverFhs ||
                        ((_fuel.Flags != null ? _fuel.Flags[k] : 0) & (int)FuelFlag.HeavyFuel) != 0;
                    double lam = ig.HoldoverShare * wgt;
                    double pHold = 1 - FsMath.Exp(-lam);
                    if (heavy && _r.Next() < pHold)
                    {
                        hold = true;
                        var prov = Provenance(i, zgl, k, LandingState.Holdover, info.Moisture, prob, travel);
                        if (Holdovers.Count >= ig.MaxHoldovers && Holdovers.Count > 0) Holdovers.RemoveAt(0);
                        Holdovers.Add(new EmberHoldover { X = xl, Y = yl, TLand = t, TCheck = t, N = lam / pHold, Prov = prov });
                    }
                }
            }
        }
        _onLanding?.Invoke(new EmberLandingEvent
        {
            X = xl,
            Y = yl,
            Cell = k,
            EmberClass = EmberConstants.EmberClasses[c],
            Weight = wgt,
            P = prob,
            PSpot = pSpot,
            Travel = travel,
            FlightTime = age,
            MaxHeightAGL = FsConv.D(MaxH[i]),
            State = stateName,
            Outcome = outcome,
            Scheduled = scheduled,
            Holdover = hold,
            Moisture = info.Moisture,
            SourceCell = SrcCell[i],
            LeeEddy = (st & StEddy) != 0,
            RidgeDrop = FsConv.D(ZLaunch[i]) - zgl,
            SourceClass = (SourceClass)SrcClass[i],
        });
    }

    private SpotProvenance Provenance(int i, double zgl, int k, LandingState landingState, double moisture, double p, double travel)
    {
        double age = FsConv.D(Age[i]);
        double ft = age > 0 ? age : 1;
        return new SpotProvenance
        {
            SourceCell = SrcCell[i],
            EmberClass = EmberConstants.EmberClasses[Cls[i]],
            EmitTime = TBirth[i],
            MaxHeightAGL = FsConv.D(MaxH[i]),
            FlightTime = age,
            Distance = travel,
            MeanWindAloft = (FsConv.D(SumU[i]) / ft, FsConv.D(SumV[i]) / ft),
            LandingState = landingState,
            LandingMoisture = moisture,
            PIgnite = p,
            LandingSlope = FsConv.D(_terrain.SlopeDeg[k]),
            LandingAspect = FsConv.D(_terrain.AspectDeg[k]),
            LeeEddy = (State[i] & StEddy) != 0,
            RidgeDrop = FsConv.D(ZLaunch[i]) - zgl,
            ConvectiveNumber = FsConv.D(Cn[i]),
            SourceClass = (SourceClass)SrcClass[i],
        };
    }

    // The pending ignitions stay in due-time order; equal times keep their order of arrival.
    private void Schedule(EmberPendingIgnition p)
    {
        var q = Pending;
        int j = q.Count;
        while (j > 0 && q[j - 1].Due > p.Due) j--;
        q.Insert(j, p);
    }

    // Due ignitions (in due-time order) and holdover conversions up to t1.
    private void ProcessIgnitions(double t1, LandingFn landing, IgniteFn onIgnite)
    {
        var q = Pending;
        int n = 0;
        while (n < q.Count && q[n].Due <= t1) n++;
        if (n > 0)
        {
            var due = q.GetRange(0, n);
            q.RemoveRange(0, n);
            foreach (var p in due)
            {
                var info = landing(p.X, p.Y);
                if (!info.Burnable || info.Burnt) continue;
                _win.Add(p.Due, Win.Ignitions, 1);
                onIgnite(p.X, p.Y, p.Travel, p.Prov);
            }
        }
        // Holdovers: smoulder for a limited time, convert with a hazard that the moisture sets.
        var ig = Params.Ignition;
        if (Holdovers.Count == 0)
        {
            LastHoldoverCheck = t1;
            return;
        }
        if (t1 - LastHoldoverCheck < ig.HoldoverCheck) return;
        LastHoldoverCheck = t1;
        var keep = new List<EmberHoldover>();
        foreach (var hv in Holdovers)
        {
            if (t1 - hv.TLand > ig.HoldoverMaxAge) continue;
            var info = landing(hv.X, hv.Y);
            if (!info.Burnable || info.Burnt) continue;
            // Hazard integrated since the last check of this holdover.
            double dtc = t1 - hv.TCheck;
            hv.TCheck = t1;
            double hz = (1 / ig.HoldoverTime) * Clamp01((ig.HoldoverM0 - info.Moisture) / ig.HoldoverDm);
            double pc = 1 - FsMath.Exp(-hz * hv.N * dtc);
            if (pc > 0 && _r.Next() < pc)
            {
                var prov = CloneProv(hv.Prov, info.Moisture, pc);
                _win.Add(t1, Win.Ignitions, 1);
                onIgnite(hv.X, hv.Y, prov.Distance, prov);
            }
            else keep.Add(hv);
        }
        Holdovers = keep;
    }
}
