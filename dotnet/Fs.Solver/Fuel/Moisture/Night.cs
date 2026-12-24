// src/fuel/moisture/night.ts: the stable night layer integrated through a weather series.
namespace Fs.Solver.Fuel.Moisture;

public static class Night
{
    public static double HoursSinceSunrise(double t, double lat, double lon) => throw new NotImplementedException();
    public static StableNightInput StableNightInputAt(WeatherSeries series, double t, double? rain24 = null) => throw new NotImplementedException();
    public static void IntegrateStableNight(StableNightState s, WeatherSeries series, double from, double to, double stepS = 600) => throw new NotImplementedException();
    public static StableNightState SpinUpStableNight(WeatherSeries series, double t0, double hours = 24, double stepS = 600) => throw new NotImplementedException();
}
