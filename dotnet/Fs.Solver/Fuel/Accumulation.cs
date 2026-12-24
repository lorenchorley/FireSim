// src/fuel/accumulation.ts: fuel build-up with the time since fire.
using Fs.Solver.Terrain;

namespace Fs.Solver.Fuel;

public sealed class CellHistory
{
    public required int N;
    public required double[] Tb;
    public required byte[] Kind;
}

public sealed class FuelState
{
    public double S;
    public double Ns;
    public double El;
    public double B;
    public double O;
    public double FhsS;
    public double FhsNs;
    public double FhsEl;
    public double BarkHazard;
    public double PostFireW;
    public double Tsf;
    public int LastKind;
}

public static class Accumulation
{
    /// <summary>Olson accumulation from x0 towards xss over dtYears at rate k (/yr).</summary>
    public static double Olson(double xss, double x0, double k, double dtYears) => xss - (xss - x0) * FsMath.Exp(-k * Math.Max(0, dtYears));

    /// <summary>Accumulation from 0 after a full reset.</summary>
    static double Grow(double xss, double k, double tYears) => xss * (1 - FsMath.Exp(-k * tYears));

    public static CellHistory MakeCellHistory(int capacity = 64) => new() { N = 0, Tb = new double[capacity], Kind = new byte[capacity] };

    /// <summary>Copy cell k's records from the compact history into <c>out</c> (grows the buffer if needed).</summary>
    public static CellHistory LoadCellHistory(FuelHistoryCompact? h, int k, CellHistory @out)
    {
        if (h == null)
        {
            @out.N = 0;
            return @out;
        }
        int a = (int)h.RecStart[k];
        int b = (int)h.RecStart[k + 1];
        int n = b - a;
        if (@out.Tb.Length < n)
        {
            @out.Tb = new double[n * 2];
            @out.Kind = new byte[n * 2];
        }
        for (int q = 0; q < n; q++)
        {
            int r = (int)h.RecIndex[a + q];
            @out.Tb[q] = h.Tb[r];
            @out.Kind[q] = h.Kind[r];
        }
        @out.N = n;
        return @out;
    }

    /// <summary>A single synthetic record (setTimeSinceFire edit) in <c>out</c>.</summary>
    public static CellHistory SyntheticCellHistory(double tb, CellHistory @out)
    {
        @out.Tb[0] = tb;
        @out.Kind[0] = History.FireKindUserBurn;
        @out.N = 1;
        return @out;
    }

    /// <summary>
    /// Evolve one quantity through the records. <c>retPb</c> / <c>retUser</c> are the retained fractions after a prescribed / user burn;
    /// wildfire and unknown kinds reset to 0.
    /// </summary>
    public static double Evolve(double xss, double k, double retPb, double retUser, CellHistory h, double t0)
    {
        double x = xss;
        double tPrev = double.NaN;
        double kPerMs = k / FuelParams.YearMs;
        for (int q = 0; q < h.N; q++)
        {
            double tb = h.Tb[q];
            if (!double.IsNaN(tPrev)) x = xss - (xss - x) * FsMath.Exp(-kPerMs * Math.Max(0, tb - tPrev));
            int kind = h.Kind[q];
            if (kind == (int)FireHistoryKind.PrescribedBurn) x *= retPb;
            else if (kind == History.FireKindUserBurn) x *= retUser;
            else x = 0;
            tPrev = tb;
        }
        if (!double.IsNaN(tPrev)) x = xss - (xss - x) * FsMath.Exp(-kPerMs * Math.Max(0, t0 - tPrev));
        return x;
    }

    public static FuelState MakeFuelState() => new() { Tsf = JsRules.NaN };

    /// <summary>True for classes that take the post-fire regime.</summary>
    public static bool PostFireEligible(ResolvedFuelClass cls) =>
        cls.Id == FuelType.DryForestShrubby || cls.Id == FuelType.SnowGumWoodland || cls.ClassId == 30;

    /// <summary>FESM severity code to post-fire blend weight: 0 unknown, 1 low/moderate, 2 high/extreme.</summary>
    public static double PostFireWeight(double severity, FuelParams P) =>
        severity == 2 ? P.PostFireWeightHighSeverity : severity == 1 ? P.PostFireWeightLowSeverity : P.PostFireWeightUnknownSeverity;

    /// <summary>Fills <c>out</c> from the class steady state and the cell's records at time t0.</summary>
    public static FuelState Accumulate(ResolvedFuelClass cls, CellHistory h, double t0, FuelParams P, double severity, FuelState @out)
    {
        double p = P.Patchiness;
        double pu = P.EditBurnPatchiness;
        double r1 = 1 - p;
        double r2 = 1 - 0.5 * p;
        double u1 = 1 - pu;
        double u2 = 1 - 0.5 * pu;
        LayerParams S = cls.Surface;
        LayerParams NS = cls.NearSurface;
        LayerParams EL = cls.Elevated;
        LayerParams B = cls.Bark;
        LayerParams O = cls.Canopy;
        FhsMax F = cls.FhsMax;
        // Evolve is linear in X_ss, so each layer and its hazard share one relative trajectory (same k, same retention).
        if (h.N == 0)
        {
            @out.S = S.Load; @out.Ns = NS.Load; @out.El = EL.Load; @out.B = B.Load; @out.O = O.Load;
            @out.FhsS = F.Surface; @out.FhsNs = F.NearSurface; @out.FhsEl = F.Elevated;
        }
        else
        {
            double gS = Evolve(1, S.K, r1, u1, h, t0);
            double gNs = NS.K == S.K ? gS : Evolve(1, NS.K, r1, u1, h, t0);
            double gEl = Evolve(1, EL.K, r2, u2, h, t0);
            double gB = B.K == EL.K ? gEl : Evolve(1, B.K, r2, u2, h, t0);
            double gO = Evolve(1, O.K, 1, 1, h, t0);
            @out.S = S.Load * gS; @out.FhsS = F.Surface * gS;
            @out.Ns = NS.Load * gNs; @out.FhsNs = F.NearSurface * gNs;
            @out.El = EL.Load * gEl; @out.FhsEl = F.Elevated * gEl;
            @out.B = B.Load * gB;
            @out.O = O.Load * gO;
        }
        @out.PostFireW = 0;
        if (h.N == 0)
        {
            @out.Tsf = JsRules.NaN;
            @out.LastKind = 0;
        }
        else
        {
            int last = h.N - 1;
            @out.Tsf = (t0 - h.Tb[last]) / FuelParams.YearMs;
            int lk = h.Kind[last];
            @out.LastKind = lk == History.FireKindUserBurn ? (int)FireHistoryKind.PrescribedBurn : lk;
            if (lk == (int)FireHistoryKind.Wildfire && @out.Tsf >= P.PostFireTsfMin && @out.Tsf <= P.PostFireTsfMax && PostFireEligible(cls))
            {
                double w = PostFireWeight(severity, P);
                if (w > 0)
                {
                    double t = @out.Tsf;
                    double v = 1 - w;
                    double kS = S.K * P.PostFireKSurfaceMult;
                    double kNsEl = P.PostFireKNsEl;
                    double nsSs = NS.Load * P.PostFireNsMult;
                    double elSs = EL.Load * P.PostFireElMult;
                    double fNs = Math.Min(4, Math.Max(F.NearSurface, Hazard.FhsFromLoad(HazardLayer.NearSurface, nsSs)));
                    double fEl = Math.Min(4, Math.Max(F.Elevated, Hazard.FhsFromLoad(HazardLayer.Elevated, elSs)));
                    @out.S = v * @out.S + w * Grow(S.Load, kS, t);
                    @out.Ns = v * @out.Ns + w * Grow(nsSs, kNsEl, t);
                    @out.El = v * @out.El + w * Grow(elSs, kNsEl, t);
                    @out.B = v * @out.B + w * Grow(B.Load, P.PostFireKBark, t);
                    @out.FhsS = v * @out.FhsS + w * Grow(F.Surface, kS, t);
                    @out.FhsNs = v * @out.FhsNs + w * Grow(fNs, kNsEl, t);
                    @out.FhsEl = v * @out.FhsEl + w * Grow(fEl, kNsEl, t);
                    @out.PostFireW = w;
                }
            }
        }
        @out.BarkHazard = Hazard.BarkHazardFromLoad(@out.B);
        return @out;
    }
}
