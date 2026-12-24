// src/scenario/weather.ts: the weather of a series at any instant. Here because the simulation uses it.
namespace Fs.Solver.Scenario;

public static class Weather
{
    public static int StampIndex(IReadOnlyList<WeatherHour> hours, double t) => throw new NotImplementedException();
    public static double? ClearnessAt(WeatherSeries series, double t) => throw new NotImplementedException();
    public static double? GhiAt(WeatherSeries series, double t) => throw new NotImplementedException();
    public static WeatherHour WeatherAt(WeatherSeries series, double t) => throw new NotImplementedException();
    public static (WeatherHour Hour, int NextIndex, double? NextPrecipitation) InsertStamp(WeatherSeries series, double t) => throw new NotImplementedException();
    public static (double Start, double End) SeriesSpan(WeatherSeries series) => throw new NotImplementedException();
    public static bool SeriesCovers(WeatherSeries series, double from, double to) => throw new NotImplementedException();
    public static WeatherSeries TrimSeries(WeatherSeries series, double from, double to) => throw new NotImplementedException();
    public static double RainBetween(WeatherSeries series, double from, double to) => throw new NotImplementedException();
}
