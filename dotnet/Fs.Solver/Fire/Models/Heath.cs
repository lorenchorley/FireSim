// src/fire/models/heath.ts: the heathland rate of spread (2024 refit and v1).
namespace Fs.Solver.Fire.Models;

using Si = FireModelParams.Heath.Refit.Si;
using Rf = FireModelParams.Heath.Refit.Ros;

public static class Heath
{
    /// <summary>10 m to 2 m wind factor for heath.</summary>
    public static double HeathWaf(bool underWoodland) => underWoodland ? FireModelParams.Heath.WafUnderWoodland : FireModelParams.Heath.WafOpen;

    /// <summary>Spread likelihood SI of the 2024 refit (0–1).</summary>
    public static double HeathRefitSI(double u10, double mPct, double hEl, double waf)
    {
        double u2 = waf * (u10 > 0 ? u10 : 0);
        double h = hEl > FireModelParams.Heath.HMin ? hEl : FireModelParams.Heath.HMin;
        return Physics.Logistic(Si.C0 + Si.CU2 * u2 + Si.CH * h + Si.CHU2 * h * u2 + Si.CM * mPct);
    }

    /// <summary>AFDRS 2024 refit heath ROS (m/h, flat).</summary>
    public static double HeathRefitRos(double u10, double mPct, double hEl, double waf)
    {
        double u2 = waf * (u10 > 0 ? u10 : 0);
        double h = hEl > FireModelParams.Heath.HMin ? hEl : FireModelParams.Heath.HMin;
        double m = mPct / 100;
        m = m < FireModelParams.Heath.MFracMin ? FireModelParams.Heath.MFracMin : m > FireModelParams.Heath.MFracMax ? FireModelParams.Heath.MFracMax : m;
        double si = Physics.Logistic(Si.C0 + Si.CU2 * u2 + Si.CH * h + Si.CHU2 * h * u2 + Si.CM * mPct);
        return si * FsMath.Exp(Rf.C0 + Rf.CSqrtU2 * Math.Sqrt(u2) + Rf.CLogit * FsMath.Log(m / (1 - m)) + Rf.CLnH * FsMath.Log(h));
    }

    /// <summary>FBI-TG v1.0 damping factor.</summary>
    public static double HeathV1Damping(double u10, double mPct) => Physics.Logistic(16.57 + 1.188 * u10 - 2.705 * mPct);

    /// <summary>FBI-TG v1.0 heath ROS (m/h, flat). Zero in calm air.</summary>
    public static double HeathV1Ros(double u10, double mPct, double hEl, double waf)
    {
        double u = u10 > 0 ? u10 : 0;
        if (u == 0) return 0;
        double h = hEl > FireModelParams.Heath.HMin ? hEl : FireModelParams.Heath.HMin;
        return 5.6715 * FsMath.Pow(waf * u, 0.9102) * FsMath.Pow(h, 0.227) * FsMath.Exp(-0.0762 * mPct) * 60 * HeathV1Damping(u, mPct);
    }

    /// <summary>Heath ROS with the selected model (m/h, flat).</summary>
    public static double HeathRos(double u10, double mPct, double hEl, double waf, bool v1) =>
        v1 ? HeathV1Ros(u10, mPct, hEl, waf) : HeathRefitRos(u10, mPct, hEl, waf);
}
