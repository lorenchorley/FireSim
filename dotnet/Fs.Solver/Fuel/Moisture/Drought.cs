// src/fuel/moisture/drought.ts: KBDI and the drought factor.
namespace Fs.Solver.Fuel.Moisture;

public sealed class DroughtState
{
    public required double Kbdi { get; set; }
    public required double Df { get; set; }
    public required double[] KbdiDaily { get; set; }
    public required double AnnualRainfall { get; set; }
    public required string[] Warnings { get; set; }
}

public static class Drought
{
    public const double KbdiMax = 203.2;
    public const double KbdiSpellInterception = 5;
    public const double KbdiColdDayC = 10;

    public static double KbdiIncrement(double k, double tMaxC, double annualRainMm) => throw new NotImplementedException();
    public static double[] KbdiPass(IReadOnlyList<DailyWeather> daily, double annualRainMm, double k0 = 0) => throw new NotImplementedException();
    public static double[] KbdiSeries(IReadOnlyList<DailyWeather> daily, double annualRainfall) => throw new NotImplementedException();
    public static double DroughtXLimit(double k) => throw new NotImplementedException();
    public static double DroughtFactorFromX(double k, double x) => throw new NotImplementedException();
    public static double RainRecencyX(IReadOnlyList<double> rain, int nLast = 1) => throw new NotImplementedException();
    public static double DroughtFactor(double kbdi, IReadOnlyList<double> rainLast20, double? rainTodayMm = null) => throw new NotImplementedException();
    public static double DroughtFactorNoble(double kbdi, double daysSinceRain, double lastRainMm) => throw new NotImplementedException();
    public static double KbdiFromDf(double df) => throw new NotImplementedException();
    public static DroughtState DroughtState(IReadOnlyList<DailyWeather>? daily, double? annualRainfall = null, double? rainTodayMm = null) => throw new NotImplementedException();
}
