// src/fire/models/common.ts: Byram intensity, slope factor, fuel availability and flame heights.
// The availability functions it re-exports are in Fuel.Moisture.Availability.
using Fs.Solver.Fuel.Moisture;

namespace Fs.Solver.Fire.Models;

public static class Common
{
    const double LN2 = 0.6931471805599453; // Math.LN2
    const double Ln2_10 = LN2 / 10;

    /// <summary>I (kW/m) = BYRAM·w (t/ha)·ROS (m/h).</summary>
    public static double Byram => Physics.HeatYieldKjPerKg / 36000;

    /// <summary>x^a for x &gt; 0 as exp(a·ln x); 0 for x ≤ 0 (a &gt; 0 assumed).</summary>
    public static double PowPos(double x, double a) => x > 0 ? FsMath.Exp(a * FsMath.Log(x)) : 0;

    public static double ByramIntensity(double wTha, double rosMh) => Byram * wTha * rosMh;

    /// <summary>Slope factor for a directional slope θ (deg, + upslope).</summary>
    public static double SlopeFactor(double thetaDeg)
    {
        if (thetaDeg > 0)
        {
            double s = FsMath.Exp(thetaDeg * Ln2_10);
            return s < FireModelParams.Slope.SfMax ? s : FireModelParams.Slope.SfMax;
        }
        if (thetaDeg < 0)
        {
            double s = FsMath.Exp(-thetaDeg * Ln2_10);
            return s / (2 * s - 1);
        }
        return 1; // θ = 0, and NaN treated as flat
    }

    /// <summary>True when the upslope factor reached its cap.</summary>
    public static bool SlopeFactorCapped(double thetaDeg) => thetaDeg > 10 * FsMath.Log2(FireModelParams.Slope.SfMax);

    /// <summary>True when the wet-forest C1 is used outside its published domain W ∈ [3, 5].</summary>
    public static bool WetC1OutOfDomain(double wrf) => wrf < 3 || wrf > 5;

    /// <summary>AFDRS-parity (Vesta 2012) availability.</summary>
    public static double FuelAvailabilityAfdrs(double df, bool wet, double kbdi, double wrf)
    {
        double lin = 0.1 * df;
        double fa = wet ? Math.Min(Availability.FuelAvailabilityWet(df, kbdi, wrf), lin) : lin;
        return fa < 0 ? 0 : fa > 1 ? 1 : fa;
    }

    public static double FlameHeightVesta(double rosMh, double hElM) =>
        rosMh > 0 ? 0.0193 * 1.07 * FsMath.Exp(0.723 * FsMath.Log(rosMh) + 0.64 * hElM) : 0;

    public static double FlameHeightShrub(double iKwm) => iKwm > 0 ? FsMath.Exp(-4.142 + 0.633 * FsMath.Log(iKwm)) : 0;

    public static double FlameHeightGrass(double rosMh, bool natural) =>
        rosMh > 0 ? (natural ? 2.66 : 1.12) * FsMath.Exp(0.295 * FsMath.Log(rosMh / 3600)) : 0;

    public static double ByramFlameLength(double iKwm) => iKwm > 0 ? 0.0775 * FsMath.Exp(0.46 * FsMath.Log(iKwm)) : 0;
}
