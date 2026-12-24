// src/fuel/moisture/fastMath.ts: the lookup tables of the moisture step.
namespace Fs.Solver.Fuel.Moisture;

/// <summary>FAST_TABLES.</summary>
public sealed class FastTables
{
    public const double TLo = -60;
    public const double TInv = 100;
    public const double HInv = 100;
    const double THi = 80;
    static readonly int TN = FsConv.ToInt32(FsConv.Round((THi - TLo) * TInv)) + 2;
    const int HN = 100 * 100 + 2;

    public static double TTop => TN - 2;
    public static double HTop => HN - 2;
    public static double[] Esat { get; } = new double[TN];
    public static double[] RateT { get; } = new double[TN];
    public static double[] Edk { get; } = new double[4 * HN];

    /// <summary>0.942 H^0.679 + 11 e^((H-100)/10)</summary>
    internal static readonly double[] EdA = new double[HN];
    /// <summary>0.18 (1 - e^(-0.115 H))</summary>
    internal static readonly double[] EdB = new double[HN];
    /// <summary>0.424 (1 - (H/100)^1.7)</summary>
    internal static readonly double[] KA = new double[HN];
    /// <summary>0.0694 (1 - (H/100)^8)</summary>
    internal static readonly double[] KB = new double[HN];

    static FastTables()
    {
        for (int i = 0; i < TN; i++)
        {
            double t = TLo + i / TInv;
            Esat[i] = Physics.Esat(t);
            RateT[i] = 0.0579 * FsMath.Exp(0.0365 * t);
        }
        for (int i = 0; i < HN; i++)
        {
            double h = Math.Min(100, i / HInv);
            EdA[i] = 0.942 * FsMath.Pow(h, 0.679) + 11 * FsMath.Exp((h - 100) / 10);
            EdB[i] = 0.18 * (1 - FsMath.Exp(-0.115 * h));
            double r = h / 100;
            KA[i] = 0.424 * (1 - FsMath.Pow(r, 1.7));
            KB[i] = 0.0694 * (1 - FsMath.Pow(r, 8));
        }
        for (int i = 0; i < HN; i++)
        {
            Edk[4 * i] = EdA[i];
            Edk[4 * i + 1] = EdB[i];
            Edk[4 * i + 2] = KA[i];
            Edk[4 * i + 3] = KB[i];
        }
    }
}

/// <summary>EXPNEG_TABLE.</summary>
public static class ExpNegTable
{
    public const double XInv = 200;
    public const double XMax = 40;
    const int N = 40 * 200 + 2;

    public static double XTop => N - 2;
    public static double[] Table { get; } = Build();

    static double[] Build()
    {
        var t = new double[N];
        for (int i = 0; i < t.Length; i++) t[i] = FsMath.Exp(-i / XInv);
        return t;
    }
}

public static class FastMath
{
    public static double LerpTable(double[] tab, double x)
    {
        int top = tab.Length - 2;
        if (!(x > 0)) x = 0;
        else if (x > top) x = top;
        int i = FsConv.ToInt32(x);
        double a = tab[i];
        return a + (tab[i + 1] - a) * (x - i);
    }

    public static double EsatFast(double tC) => LerpTable(FastTables.Esat, (tC - FastTables.TLo) * FastTables.TInv);

    public static double RateTempFast(double tC) => LerpTable(FastTables.RateT, (tC - FastTables.TLo) * FastTables.TInv);

    public static double VanWagnerEdFast(double h, double tC)
    {
        double x = h * FastTables.HInv;
        return LerpTable(FastTables.EdA, x) + (21.1 - tC) * LerpTable(FastTables.EdB, x);
    }

    public static double VanWagnerRateFast(double h, double sqrtWKmh, double tC)
    {
        double x = h * FastTables.HInv;
        return (LerpTable(FastTables.KA, x) + LerpTable(FastTables.KB, x) * sqrtWKmh) * RateTempFast(tC);
    }

    public static double ExpNegFast(double x) => x < ExpNegTable.XMax ? LerpTable(ExpNegTable.Table, x * ExpNegTable.XInv) : 0;

    public static void FillExpTable(double[] @out, double a, double step)
    {
        for (int j = 0; j < @out.Length; j++) @out[j] = FsMath.Exp(a * j * step);
    }
}
