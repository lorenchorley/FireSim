// src/fire/models/vestaMk2.ts: Vesta Mk 2 rate of spread.
namespace Fs.Solver.Fire.Models;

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
    public static Mk2Out CreateMk2Out() => throw new NotImplementedException();
    public static double Mk2PhiM(double m) => throw new NotImplementedException();
    public static double UnderstoreyHeight(double fhsEl, double hElM) => throw new NotImplementedException();
    public static void VestaMk2Eval(double u10, double mPct, double fa, double fl, double lnFl, double lnHu, double wrf, double lnWrf, bool normalised, Mk2Out @out, bool fast)
        => throw new NotImplementedException();
    public static void VestaMk2Core(double u10, double mPct, double fa, double fl, double hu, double wrf, bool normalised, Mk2Out @out, bool allTerms = true)
        => throw new NotImplementedException();
    public static bool Mk2InRange(double u10, double mPct, double wrf) => throw new NotImplementedException();
}
