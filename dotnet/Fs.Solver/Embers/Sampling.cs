// src/embers/sampling.ts: the fast copy of the generator, the normal table and the class sampling.
namespace Fs.Solver.Embers;

/// <summary>mulberry32, identical to <see cref="Rng.Next"/>, with its state in a public field.</summary>
public sealed class FastRng
{
    /// <summary>The 32-bit state (same stream as <see cref="Rng"/>).</summary>
    public uint S;
    /// <summary>Cached second Box–Muller variate (NaN = none).</summary>
    public double Spare = double.NaN;

    public FastRng(double state) => S = FsConv.ToUint32(state);

    public double Next()
    {
        uint t = S = unchecked(S + 0x6d2b79f5u);
        t = unchecked((t ^ (t >> 15)) * (t | 1));
        t ^= unchecked(t + (t ^ (t >> 7)) * (t | 61));
        return (t ^ (t >> 14)) / 4294967296.0;
    }

    public double Range(double lo, double hi) => lo + (hi - lo) * Next();

    /// <summary>Standard normal (Box–Muller pairs).</summary>
    public double Normal()
    {
        double sp = Spare;
        if (!double.IsNaN(sp))
        {
            Spare = double.NaN;
            return sp;
        }
        double u = 0;
        while (u == 0) u = Next();
        double v = Next();
        double r = Math.Sqrt(-2 * FsMath.Log(u));
        double a = 2 * Math.PI * v;
        Spare = r * FsMath.Sin(a);
        return r * FsMath.Cos(a);
    }

    /// <summary>Poisson count (Knuth below 30, normal approximation above).</summary>
    public double Poisson(double mean)
    {
        if (!(mean > 0)) return 0;
        if (mean > 30) return Math.Max(0, FsConv.Round(mean + Math.Sqrt(mean) * Normal()));
        double l = FsMath.Exp(-mean);
        int k = 0;
        double p = 1;
        do
        {
            k++;
            p *= Next();
        } while (p > l);
        return k - 1;
    }
}

public sealed class EmberDraw
{
    public required double Vt0 { get; set; }
    public required double TauF { get; set; }
    public required double TauB { get; set; }
    /// <summary>Likelihood ratio f/q of the τ_b draw (1 without a proposal).</summary>
    public required double Weight { get; set; }
}

public static class Sampling
{
    public const int NormalTableBits = 12;
    private const int TableSize = 1 << NormalTableBits;
    private static readonly double[] s_normalTable = BuildNormalTable();
    private static readonly double s_sqrt2Pi = Math.Sqrt(2 * Math.PI);

    public static int NormalTableSize => TableSize;
    /// <summary>Unit-variance table of N(0,1) quantiles at (i + 0.5)/N (shared: do not change it).</summary>
    public static double[] NormalTable => s_normalTable;

    /// <summary>Acklam's inverse normal CDF.</summary>
    public static double InverseNormalCdf(double p)
    {
        ReadOnlySpan<double> a = [-3.969683028665376e1, 2.209460984245205e2, -2.759285104469687e2, 1.38357751867269e2, -3.066479806614716e1, 2.506628277459239];
        ReadOnlySpan<double> b = [-5.447609879822406e1, 1.615858368580409e2, -1.556989798598866e2, 6.680131188771972e1, -1.328068155288572e1];
        ReadOnlySpan<double> c = [-7.784894002430293e-3, -3.223964580411365e-1, -2.400758277161838, -2.549732539343734, 4.374664141464968, 2.938163982698783];
        ReadOnlySpan<double> d = [7.784695709041462e-3, 3.224671290700398e-1, 2.445134137142996, 3.754408661907416];
        double pl = 0.02425;
        if (p < pl)
        {
            double q0 = Math.Sqrt(-2 * FsMath.Log(p));
            return (((((c[0] * q0 + c[1]) * q0 + c[2]) * q0 + c[3]) * q0 + c[4]) * q0 + c[5]) / ((((d[0] * q0 + d[1]) * q0 + d[2]) * q0 + d[3]) * q0 + 1);
        }
        if (p > 1 - pl)
        {
            double q1 = Math.Sqrt(-2 * FsMath.Log(1 - p));
            return -(((((c[0] * q1 + c[1]) * q1 + c[2]) * q1 + c[3]) * q1 + c[4]) * q1 + c[5]) / ((((d[0] * q1 + d[1]) * q1 + d[2]) * q1 + d[3]) * q1 + 1);
        }
        double q = p - 0.5;
        double r = q * q;
        return ((((((a[0] * r + a[1]) * r + a[2]) * r + a[3]) * r + a[4]) * r + a[5]) * q) /
            (((((b[0] * r + b[1]) * r + b[2]) * r + b[3]) * r + b[4]) * r + 1);
    }

    private static double[] BuildNormalTable()
    {
        var t = new double[TableSize];
        double s2 = 0;
        for (int i = 0; i < TableSize; i++)
        {
            double z = InverseNormalCdf((i + 0.5) / TableSize);
            t[i] = z;
            s2 += z * z;
        }
        double k = 1 / Math.Sqrt(s2 / TableSize);
        for (int i = 0; i < TableSize; i++) t[i] *= k;
        return t;
    }

    public static double TableNormal(FastRng r) => s_normalTable[FsConv.ToInt32(r.Next() * TableSize)];

    // Lognormal pdf times tau (the 1/tau factor cancels in likelihood ratios).
    private static double LnPdf(double lnT, double mu, double s) => FsMath.Exp(-((lnT - mu) * (lnT - mu)) / (2 * s * s)) / (s * s_sqrt2Pi);

    // Log-uniform pdf times tau on [a, b].
    private static double LuPdf(double t, double a, double b) => t >= a && t <= b ? 1 / FsMath.Log(b / a) : 0;

    /// <summary>A null <paramref name="p"/> is EMBER_PARAMS.</summary>
    public static double NatureTauBDensity(EmberClassParams c, double tau, EmberParams? p = null)
    {
        p ??= EmberParams.Default;
        double lt = FsMath.Log(tau);
        if (c.TauB.Kind == TauBKind.Lognormal) return LnPdf(lt, FsMath.Log(c.TauB.Median), c.TauB.SigmaLn);
        if (c.TauB.Kind == TauBKind.RibbonMixture)
        {
            var r = p.RibbonTauB;
            double s = 0;
            foreach (double m in r.Means) s += LnPdf(lt, FsMath.Log(m) - (r.SigmaLn * r.SigmaLn) / 2, r.SigmaLn);
            return ((1 - r.TailWeight) * s) / r.Means.Length + r.TailWeight * LuPdf(tau, r.TailMin, r.TailMax);
        }
        return double.NaN;
    }

    internal static double SampleNature(EmberClassParams c, FastRng r, double vt0, EmberParams p)
    {
        switch (c.TauB.Kind)
        {
            case TauBKind.Lognormal:
                return c.TauB.Median * FsMath.Exp(c.TauB.SigmaLn * r.Normal());
            case TauBKind.RibbonMixture:
            {
                var rb = p.RibbonTauB;
                if (r.Next() < rb.TailWeight) return rb.TailMin * FsMath.Exp(r.Next() * FsMath.Log(rb.TailMax / rb.TailMin));
                double m = rb.Means[Math.Min(rb.Means.Length - 1, FsConv.ToInt32(r.Next() * rb.Means.Length))];
                return m * FsMath.Exp(-(rb.SigmaLn * rb.SigmaLn) / 2 + rb.SigmaLn * r.Normal());
            }
            case TauBKind.Albini:
                return p.AlbiniK * vt0;
            default:
                return c.TauB.Median;
        }
    }

    public static double ProposalMeanTauB(EmberClassParams c, EmberParams? p = null)
    {
        p ??= EmberParams.Default;
        double nature;
        switch (c.TauB.Kind)
        {
            case TauBKind.Lognormal:
                nature = c.TauB.Median * FsMath.Exp((c.TauB.SigmaLn * c.TauB.SigmaLn) / 2);
                break;
            case TauBKind.RibbonMixture:
            {
                var rb = p.RibbonTauB;
                double sum = 0;
                foreach (double v in rb.Means) sum += v;
                double mean = sum / rb.Means.Length;
                nature = (1 - rb.TailWeight) * mean + (rb.TailWeight * (rb.TailMax - rb.TailMin)) / FsMath.Log(rb.TailMax / rb.TailMin);
                break;
            }
            case TauBKind.Albini:
                nature = p.AlbiniK * 0.5 * (c.Vt0.Min + c.Vt0.Max);
                break;
            default:
                nature = c.TauB.Median;
                break;
        }
        var q = c.Proposal;
        if (q == null) return nature;
        double g = q.Kind == ProposalKind.Lognormal ? q.P1 * FsMath.Exp((q.P2 * q.P2) / 2) : (q.P2 - q.P1) / FsMath.Log(q.P2 / q.P1);
        return (1 - q.Mix) * nature + q.Mix * g;
    }

    public static double MedianTauB(EmberClassParams c, EmberParams? p = null)
    {
        p ??= EmberParams.Default;
        switch (c.TauB.Kind)
        {
            case TauBKind.RibbonMixture:
            {
                var m = (double[])p.RibbonTauB.Means.Clone();
                Array.Sort(m);
                return m[(m.Length - 1) >> 1];
            }
            case TauBKind.Albini:
                return p.AlbiniK * 0.5 * (c.Vt0.Min + c.Vt0.Max);
            default:
                return c.TauB.Median;
        }
    }

    /// <summary>Sample v_t0, τ_f, τ_b and the importance ratio of a class into <paramref name="out"/>.</summary>
    public static EmberDraw SampleClass(EmberClassParams c, FastRng r, EmberDraw @out, EmberParams? p = null)
    {
        p ??= EmberParams.Default;
        double vt0;
        if (c.Vt0.Kind == VtKind.Uniform) vt0 = r.Range(c.Vt0.Min, c.Vt0.Max);
        else
        {
            vt0 = double.NaN;
            for (int tries = 0; tries < 8; tries++)
            {
                double v = c.Vt0.Median * FsMath.Exp(c.Vt0.SigmaLn * r.Normal());
                if (v >= c.Vt0.Min && v <= c.Vt0.Max)
                {
                    vt0 = v;
                    break;
                }
            }
            if (double.IsNaN(vt0)) vt0 = Math.Min(c.Vt0.Max, Math.Max(c.Vt0.Min, c.Vt0.Median));
        }
        double tauB;
        double w = 1;
        var q = c.Proposal;
        if (q != null)
        {
            if (r.Next() < q.Mix)
            {
                tauB = q.Kind == ProposalKind.Lognormal ? q.P1 * FsMath.Exp(q.P2 * r.Normal()) : q.P1 * FsMath.Exp(r.Next() * FsMath.Log(q.P2 / q.P1));
            }
            else tauB = SampleNature(c, r, vt0, p);
            double f = NatureTauBDensity(c, tauB, p);
            double g = q.Kind == ProposalKind.Lognormal ? LnPdf(FsMath.Log(tauB), FsMath.Log(q.P1), q.P2) : LuPdf(tauB, q.P1, q.P2);
            double qd = (1 - q.Mix) * f + q.Mix * g;
            w = qd > 0 ? f / qd : 0;
        }
        else tauB = SampleNature(c, r, vt0, p);
        if (!(tauB > 1)) tauB = 1;
        // τ_f is never longer than the brand lives.
        double tauF = c.TauF.SigmaLn > 0 ? c.TauF.Median * FsMath.Exp(c.TauF.SigmaLn * r.Normal()) : c.TauF.Median;
        if (tauF > tauB) tauF = tauB;
        @out.Vt0 = vt0;
        @out.TauF = tauF;
        @out.TauB = tauB;
        @out.Weight = w;
        return @out;
    }
}
