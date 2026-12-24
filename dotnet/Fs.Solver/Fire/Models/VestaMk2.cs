// src/fire/models/vestaMk2.ts: Vesta Mk 2 rate of spread.
namespace Fs.Solver.Fire.Models;

using M = FireModelParams.Mk2;

public sealed class Mk2Out
{
    public double R1;
    public double R2;
    public double R3;
    public double P2;
    public double P3;
    public double Fme;
    public double PhiM;
    public double RosMix;
    public double R0;
    public double Rw;
    public double Phase;
}

public static class VestaMk2
{
    static readonly double PhiC0 = M.PhiM.C[0];
    static readonly double PhiC1 = M.PhiM.C[1];
    static readonly double PhiC2 = M.PhiM.C[2];
    static readonly double PhiC3 = M.PhiM.C[3];
    static readonly double PhiC4 = M.PhiM.C[4];

    public static Mk2Out CreateMk2Out() => new() { Phase = 1 };

    /// <summary>Mk2 moisture function φM (M in %).</summary>
    public static double Mk2PhiM(double m)
    {
        if (m <= M.PhiM.MLow) return 1;
        if (m > M.PhiM.MHigh) return 0;
        double v = PhiC0 + m * (PhiC1 + m * (PhiC2 + m * (PhiC3 + m * PhiC4)));
        return v < 0 ? 0 : v > 1 ? 1 : v;
    }

    /// <summary>Understorey height H_u (m).</summary>
    public static double UnderstoreyHeight(double fhsEl, double hElM)
    {
        double h = M.Hu.A + M.Hu.BFhsEl * fhsEl + M.Hu.CHel * hElM;
        return h > M.Hu.HuMin ? h : M.Hu.HuMin;
    }

    /// <summary>logistic(g) with exact saturation beyond |g| &gt; 36.</summary>
    static double Sat(double g) => g > 36 ? 1 : g < -36 ? 0 : 1 / (1 + FsMath.Exp(-g));

    /// <summary>Mk2 on flat ground from precomputed logarithms (the hot-loop entry). With <paramref name="fast"/>, skipped terms are NaN.</summary>
    public static void VestaMk2Eval(double u10, double mPct, double fa, double fl, double lnFl, double lnHu, double wrf, double lnWrf, bool normalised, Mk2Out @out, bool fast)
    {
        double phiM = Mk2PhiM(mPct);
        double fme = phiM * fa;
        double u = u10 > 0 ? u10 / wrf : 0;
        double lnU = u > 0 ? FsMath.Log(u) : double.NegativeInfinity;
        double p2 = fl < M.P2.FlMin ? 0 : Sat(M.P2.C0 + M.P2.CU * u + M.P2.CFme * fme + M.P2.CFl * fl);
        // Phase 1 (surface). Fast path: skip R1 when its weight 1 − P2 < 1e-9.
        double w1 = 1 - p2;
        bool skipR1 = fast && w1 < 1e-9;
        double r1;
        if (skipR1) r1 = double.NaN;
        else
        {
            r1 = M.R1.A;
            if (u > 1 && fl > 0)
            {
                double ramp = (u - M.R1Ramp.Start) / M.R1Ramp.Width;
                ramp = ramp < 0 ? 0 : ramp > 1 ? 1 : ramp;
                if (ramp > 0) r1 += ramp * M.R1.B * FsMath.Exp(M.R1.EU * FsMath.Log(u - 1) + M.R1.EFl * lnFl);
            }
            r1 *= 1000 * fme;
        }
        // Phase 2 (surface + elevated).
        double r2 = u > 0 && fl > 0 && fme > 0 ? 1000 * M.R2.A * fme * FsMath.Exp(M.R2.EU * lnU + M.R2.EFl * lnFl + M.R2.EHu * lnHu) : 0;
        double p3 = r2 < M.P3.GateMh ? 0 : Sat(M.P3.C0 + M.P3.CU10 * u10 + M.P3.CFme * fme);
        // Phase 3 (crown).
        double r3 = !fast || (p3 > 0 && (normalised || p2 >= 0.5)) ? (u > 0 && fme > 0 ? 1000 * M.R3.A * fme * FsMath.Exp(M.R3.EU * (lnU + lnWrf)) : 0) : double.NaN;
        double t1 = skipR1 ? 0 : r1 * w1;
        double mix;
        if (normalised) mix = t1 + p2 * (p3 > 0 ? (1 - p3) * r2 + p3 * r3 : r2);
        else if (p2 < 0.5) mix = t1 + r2 * p2;
        else mix = t1 + r2 * p2 * (1 - p3) + (p3 > 0 ? r3 * p3 : 0);
        double r0 = M.R0PerFme * fme;
        @out.R1 = r1;
        @out.R2 = r2;
        @out.R3 = r3;
        @out.P2 = p2;
        @out.P3 = p3;
        @out.Fme = fme;
        @out.PhiM = phiM;
        @out.RosMix = mix;
        @out.R0 = r0;
        @out.Rw = mix > r0 ? mix : r0;
        @out.Phase = p2 < 0.5 ? 1 : p3 < 0.5 ? 2 : 3;
    }

    /// <summary>Mk2 on flat ground.</summary>
    public static void VestaMk2Core(double u10, double mPct, double fa, double fl, double hu, double wrf, bool normalised, Mk2Out @out, bool allTerms = true)
    {
        double w = wrf > 0 ? wrf : 1; // a non-positive WRF would make u infinite
        VestaMk2Eval(u10 > 0 ? u10 : 0, mPct, fa, fl, fl > 0 ? FsMath.Log(fl / 10) : double.NegativeInfinity, FsMath.Log(hu > 0 ? hu : M.Hu.HuMin), w, FsMath.Log(w), normalised, @out, !allTerms);
    }

    /// <summary>Mk2 data range.</summary>
    public static bool Mk2InRange(double u10, double mPct, double wrf) =>
        u10 >= M.Valid.U10Min && u10 <= M.Valid.U10Max && mPct >= M.Valid.MMin && mPct <= M.Valid.MMax && wrf >= M.Valid.WrfMin && wrf <= M.Valid.WrfMax;
}
