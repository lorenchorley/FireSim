// src/fuel/moisture/afdrs.ts: the AFDRS dead fuel moisture.
namespace Fs.Solver.Fuel.Moisture;

public enum MFam { None = 0, Forest = 1, WetForest = 2, Heath = 3, Grass = 4, Pine = 5 }

public static class Afdrs
{
    public static MFam FamilyCode(MoistureFamily f) => f switch
    {
        MoistureFamily.Forest => MFam.Forest,
        MoistureFamily.WetForest => MFam.WetForest,
        MoistureFamily.Heath => MFam.Heath,
        MoistureFamily.Grass => MFam.Grass,
        MoistureFamily.Pine => MFam.Pine,
        _ => MFam.None,
    };

    public static MoistureFamily FamilyName(MFam c) => c switch
    {
        MFam.Forest => MoistureFamily.Forest,
        MFam.WetForest => MoistureFamily.WetForest,
        MFam.Heath => MoistureFamily.Heath,
        MFam.Grass => MoistureFamily.Grass,
        MFam.Pine => MoistureFamily.Pine,
        _ => MoistureFamily.None,
    };

    /// <summary>True for the Oct-Mar fire-season months (local month 1-12).</summary>
    public static bool IsSummerHalf(int month) => month >= 10 || month <= 3;

    /// <summary>True in the AFDRS "night" window: LMST &lt; 7 or LMST &gt;= 19.</summary>
    public static bool IsAfdrsNight(double lmstHour) => lmstHour < 7 || lmstHour >= 19;

    /// <summary>1, 2 or 3. A null <paramref name="cloudMax"/> is <c>MOISTURE_PARAMS.period1CloudMax</c>.</summary>
    public static int ForestPeriod(double lmstHour, int month, double cloudFrac, double? cloudMax = null)
    {
        if (IsAfdrsNight(lmstHour)) return 3;
        if (IsSummerHalf(month) && lmstHour >= 12 && lmstHour < 17 && !(cloudFrac >= (cloudMax ?? MoistureParams.Default.Period1CloudMax))) return 1;
        return 2;
    }

    public static double ForestMoisture(int period, double tC, double rh)
    {
        if (period == 1) return 2.76 + 0.124 * rh - 0.0187 * tC;
        if (period == 3) return 3.08 + 0.198 * rh - 0.0483 * tC;
        return 3.6 + 0.169 * rh - 0.045 * tC;
    }

    public static double WetForestMoisture(bool night, double tC, double rh) => ForestMoisture(night ? 3 : 2, tC, rh);

    public static double HeathMc1(double tC, double rh) => 4.37 + 0.161 * rh - 0.1 * (tC - 25) - (rh <= 60 ? 0.027 * rh : 0);

    public static double RainMemoryMc2(double rain48, double hoursSinceRain)
    {
        if (!(rain48 > 0)) return 0;
        double h = hoursSinceRain > 0 ? hoursSinceRain : 0;
        return 67.128 * (1 - FsMath.Exp(-3.132 * rain48)) * FsMath.Exp(-0.0858 * h);
    }

    public static double GrassMoisture(double tC, double rh) => Math.Max(5, 9.58 - 0.205 * tC + 0.138 * rh);

    public static double PineMoisture(double tC, double rh) => 4.3426 + 0.1188 * rh - 0.0211 * tC;

    public static double AfdrsMoisture(MoistureFamily family, double tC, double rh, double lmstHour, int month, double cloudFrac, double rain48, double hoursSinceRain) =>
        AfdrsMoistureCode(FamilyCode(family), tC, rh, ForestPeriod(lmstHour, month, cloudFrac), IsAfdrsNight(lmstHour), RainMemoryMc2(rain48, hoursSinceRain));

    public static double AfdrsMoistureCode(MFam fam, double tC, double rh, int period, bool night, double mc2)
    {
        switch (fam)
        {
            case MFam.Forest:
                return ForestMoisture(period, tC, rh);
            case MFam.WetForest:
                return WetForestMoisture(night, tC, rh);
            case MFam.Heath:
                return HeathMc1(tC, rh) + mc2;
            case MFam.Grass:
                return GrassMoisture(tC, rh);
            case MFam.Pine:
                return PineMoisture(tC, rh);
            default:
                return 0;
        }
    }
}
