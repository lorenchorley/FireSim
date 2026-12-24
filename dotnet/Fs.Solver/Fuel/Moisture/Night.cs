// src/fuel/moisture/night.ts: the stable night layer integrated through a weather series.
namespace Fs.Solver.Fuel.Moisture;

public static class Night
{
    /// <summary>Hours since the most recent sunrise at t (the previous day's before today's sunrise).</summary>
    public static double HoursSinceSunrise(double t, double lat, double lon)
    {
        double rise = Terrain.Solar.SunTimes(t, lat, lon).Sunrise;
        if (!double.IsFinite(rise)) return double.NaN;
        if (rise > t) rise = Terrain.Solar.SunTimes(t - 86400000, lat, lon).Sunrise;
        return (t - rise) / 3.6e6;
    }

    /// <summary>The input at time t from the series (grid-point wind, cloud, rain of the last 24 h) and the sun.</summary>
    public static StableNightInput StableNightInputAt(WeatherSeries series, double t, double? rain24 = null)
    {
        double lat = series.Location.Lat, lon = series.Location.Lon;
        WeatherHour w = Weather.SeriesWeatherAt(series, t);
        return new StableNightInput
        {
            Time = t,
            SunElevation = Terrain.Solar.SolarPosition(t, lat, lon).Elevation,
            HoursSinceSunrise = HoursSinceSunrise(t, lat, lon),
            U10 = w.WindSpeed10,
            CloudPct = w.CloudCover ?? 0,
            Rain24 = rain24 ?? Weather.RainBefore(series, t, 24),
        };
    }

    /// <summary>
    /// Integrate the stable-night state from <paramref name="from"/> to <paramref name="to"/> over the series in
    /// sub-steps of <paramref name="stepS"/> seconds, in place. The rain of the last 24 h is refreshed hourly.
    /// </summary>
    public static void IntegrateStableNight(StableNightState s, WeatherSeries series, double from, double to, double stepS = 600)
    {
        double lat = series.Location.Lat, lon = series.Location.Lon;
        double t = from;
        double rain24 = Weather.RainBefore(series, t, 24);
        double rainAt = t;
        double elT = Terrain.Solar.SolarPosition(t, lat, lon).Elevation;
        while (t < to - 1)
        {
            double tn = Math.Min(to, t + stepS * 1000);
            if (tn - rainAt >= 3.6e6)
            {
                rain24 = Weather.RainBefore(series, tn, 24);
                rainAt = tn;
            }
            StableNightInput inp = StableNightInputAt(series, tn, rain24);
            bool up = elT >= 0;
            if (up != inp.SunElevation >= 0)
            {
                // The sun crosses the horizon inside the sub-step: split at the crossing.
                double tc = HorizonCrossing(t, tn, up, lat, lon);
                Physics.StableNight(s, StableNightInputAt(series, tc, rain24), (tc - t) / 1000);
                Physics.StableNight(s, inp, (tn - tc) / 1000);
            }
            else Physics.StableNight(s, inp, (tn - t) / 1000);
            elT = inp.SunElevation;
            t = tn;
        }
    }

    /// <summary>Time (ms) in [a, b] where the sun elevation changes sign, on the side of a, by bisection.</summary>
    private static double HorizonCrossing(double a, double b, bool upAtA, double lat, double lon)
    {
        double lo = a;
        double hi = b;
        for (int it = 0; it < 10; it++)
        {
            double mid = 0.5 * (lo + hi);
            if ((Terrain.Solar.SolarPosition(mid, lat, lon).Elevation >= 0) == upAtA) lo = mid;
            else hi = mid;
        }
        return lo;
    }

    /// <summary>Stable-night state at t0 (spec §5.2a): zero at max(series start, t0 − hours), integrated to t0.</summary>
    public static StableNightState SpinUpStableNight(WeatherSeries series, double t0, double hours = 24, double stepS = 600)
    {
        StableNightState s = Physics.InitialStableNight(series.NightTemplate);
        if (series.Hours.Length == 0) return s;
        double from = Math.Max(series.Hours[0].Time, t0 - hours * 3.6e6);
        IntegrateStableNight(s, series, from, t0, stepS);
        return s;
    }
}
