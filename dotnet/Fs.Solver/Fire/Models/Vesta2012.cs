// src/fire/models/vesta2012.ts: Project Vesta 2012 rate of spread.
namespace Fs.Solver.Fire.Models;

public static class Vesta2012
{
    public static double Vesta2012PhiM(double mPct)
    {
        if (mPct <= 4) return 2.31;
        if (mPct > 20) return 0;
        return 18.35 * FsMath.Pow(mPct, -1.495);
    }

    public static double Vesta2012R0(double u10, double fhsS, double fhsNs, double hNsCm, double fa, double wrf)
    {
        double u = (u10 * 3) / wrf;
        if (!(u > 5)) return 30;
        double s = fhsS * fa;
        double ns = fhsNs * fa;
        double h = Math.Min(hNsCm, 20);
        if (!(s > 0) || !(ns * h > 0)) return 30;
        return 30 + 1.5308 * FsMath.Pow(u - 5, 0.8576) * FsMath.Pow(s, 0.9301) * FsMath.Pow(ns * h, 0.6366) * 1.03;
    }

    public static double Vesta2012Ros(double u10, double fhsS, double fhsNs, double hNsCm, double mPct, double fa, double wrf) =>
        Vesta2012R0(u10, fhsS, fhsNs, hNsCm, fa, wrf) * Vesta2012PhiM(mPct);
}
