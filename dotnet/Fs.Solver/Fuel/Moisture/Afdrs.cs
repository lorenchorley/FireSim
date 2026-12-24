// src/fuel/moisture/afdrs.ts: the AFDRS dead fuel moisture.
namespace Fs.Solver.Fuel.Moisture;

public enum MFam { None = 0, Forest = 1, WetForest = 2, Heath = 3, Grass = 4, Pine = 5 }

public static class Afdrs
{
    public static MFam FamilyCode(MoistureFamily f) => throw new NotImplementedException();
    public static MoistureFamily FamilyName(MFam c) => throw new NotImplementedException();
    public static bool IsSummerHalf(int month) => throw new NotImplementedException();
    public static bool IsAfdrsNight(double lmstHour) => throw new NotImplementedException();
    /// <summary>1, 2 or 3. A null <paramref name="cloudMax"/> is <c>MOISTURE_PARAMS.period1CloudMax</c>.</summary>
    public static int ForestPeriod(double lmstHour, int month, double cloudFrac, double? cloudMax = null) => throw new NotImplementedException();
    public static double ForestMoisture(int period, double tC, double rh) => throw new NotImplementedException();
    public static double WetForestMoisture(bool night, double tC, double rh) => throw new NotImplementedException();
    public static double HeathMc1(double tC, double rh) => throw new NotImplementedException();
    public static double RainMemoryMc2(double rain48, double hoursSinceRain) => throw new NotImplementedException();
    public static double GrassMoisture(double tC, double rh) => throw new NotImplementedException();
    public static double PineMoisture(double tC, double rh) => throw new NotImplementedException();
    public static double AfdrsMoisture(MoistureFamily family, double tC, double rh, double lmstHour, int month, double cloudFrac, double rain48, double hoursSinceRain)
        => throw new NotImplementedException();
    public static double AfdrsMoistureCode(MFam fam, double tC, double rh, int period, bool night, double mc2) => throw new NotImplementedException();
}
