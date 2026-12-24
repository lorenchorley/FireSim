// src/fuel/moisture/weather.ts: the series interpolation the moisture model uses.
namespace Fs.Solver.Fuel.Moisture;

public static class Weather
{
    public static int StampIndex(IReadOnlyList<WeatherHour> hours, double t) => throw new NotImplementedException();
    public static WeatherHour SeriesWeatherAt(WeatherSeries series, double t) => throw new NotImplementedException();
    public static double? ClearnessAt(IReadOnlyList<WeatherHour> hs, double t) => throw new NotImplementedException();
    public static double RainBefore(WeatherSeries series, double t, double hours = 24) => throw new NotImplementedException();
}
