// src/fuel/moisture/fastMath.ts: the lookup tables of the moisture step.
namespace Fs.Solver.Fuel.Moisture;

/// <summary>FAST_TABLES.</summary>
public sealed class FastTables
{
    public const double TLo = -60;
    public const double TInv = 100;
    public const double HInv = 100;
    public static double TTop => throw new NotImplementedException();
    public static double HTop => throw new NotImplementedException();
    public static double[] Esat => throw new NotImplementedException();
    public static double[] RateT => throw new NotImplementedException();
    public static double[] Edk => throw new NotImplementedException();
}

/// <summary>EXPNEG_TABLE.</summary>
public static class ExpNegTable
{
    public const double XInv = 200;
    public const double XMax = 40;
    public static double XTop => throw new NotImplementedException();
    public static double[] Table => throw new NotImplementedException();
}

public static class FastMath
{
    public static double LerpTable(double[] tab, double x) => throw new NotImplementedException();
    public static double EsatFast(double tC) => throw new NotImplementedException();
    public static double RateTempFast(double tC) => throw new NotImplementedException();
    public static double VanWagnerEdFast(double h, double tC) => throw new NotImplementedException();
    public static double VanWagnerRateFast(double h, double sqrtWKmh, double tC) => throw new NotImplementedException();
    public static double ExpNegFast(double x) => throw new NotImplementedException();
    public static void FillExpTable(double[] @out, double a, double step) => throw new NotImplementedException();
}
