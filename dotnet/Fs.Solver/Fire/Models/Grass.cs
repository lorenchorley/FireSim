// src/fire/models/grass.ts: the grassland rate of spread.
namespace Fs.Solver.Fire.Models;

public static class Grass
{
    /// <summary>Grass moisture function φM (M %, U10 km/h).</summary>
    public static double GrassPhiM(double mPct, double u10)
    {
        double v = mPct < 12 ? FsMath.Exp(-0.108 * mPct) : u10 <= 10 ? 0.684 - 0.0342 * mPct : 0.547 - 0.0228 * mPct;
        return v > 0.001 ? v : 0.001;
    }

    /// <summary>Curing function φC (C %).</summary>
    public static double GrassPhiC(double curingPct) => 1.036 / (1 + 103.989 * FsMath.Exp(-0.0996 * (curingPct - 20)));

    public static GrassState GrassStateFromLoad(double lTha) =>
        lTha >= FireModelParams.Grass.NaturalMinLoad ? GrassState.Natural : lTha >= FireModelParams.Grass.GrazedMinLoad ? GrassState.Grazed : GrassState.EatenOut;

    /// <summary>Wind function R (km/h, before moisture, curing and WAF) for a grass state.</summary>
    public static double GrassWindRate(double u10, GrassState state, bool fbitgLowWind = false)
    {
        double u = u10 > 0 ? u10 : 0;
        if (state == GrassState.Natural) return u < 5 ? 0.054 + 0.269 * u : 1.4 + 0.838 * Common.PowPos(u - 5, 0.844);
        if (state == GrassState.Grazed) return u < 5 ? 0.054 + 0.209 * u : 1.1 + 0.715 * Common.PowPos(u - 5, 0.844);
        if (u < 5) return fbitgLowWind ? 0.054 + 0.209 * u : 0.027 + 0.1045 * u;
        return 0.55 + 0.357 * Common.PowPos(u - 5, 0.844);
    }

    /// <summary>CSIRO grassland head ROS (m/h, flat).</summary>
    public static double GrassRos(double u10, double mPct, double curingPct, GrassState state, double waf, bool fbitgLowWind = false) =>
        1000 * GrassWindRate(u10, state, fbitgLowWind) * GrassPhiM(mPct, u10) * GrassPhiC(curingPct) * waf;
}
