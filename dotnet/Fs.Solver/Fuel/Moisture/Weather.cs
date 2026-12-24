// src/fuel/moisture/weather.ts: the series interpolation the moisture model uses.
namespace Fs.Solver.Fuel.Moisture;

public static class Weather
{
    /// <summary>Index of the last stamp with time ≤ t (−1 before the first).</summary>
    public static int StampIndex(IReadOnlyList<WeatherHour> hours, double t)
    {
        int lo = 0;
        int hi = hours.Count - 1;
        if (hi < 0 || t < hours[0].Time) return -1;
        if (t >= hours[hi].Time) return hi;
        while (hi - lo > 1)
        {
            int m = (lo + hi) >> 1;
            if (hours[m].Time <= t) lo = m;
            else hi = m;
        }
        return lo;
    }

    private static double? Lin(double? a, double? b, double f) =>
        a is not double x || !double.IsFinite(x) ? b : b is not double y || !double.IsFinite(y) ? a : x + (y - x) * f;

    /// <summary>Interpolated weather at t (unix ms); held constant before the first and after the last stamp.</summary>
    public static WeatherHour SeriesWeatherAt(WeatherSeries series, double t)
    {
        WeatherHour[] hs = series.Hours;
        if (hs.Length == 0) throw new InvalidOperationException("seriesWeatherAt: empty weather series");
        int i = StampIndex(hs, t);
        if (i < 0)
        {
            WeatherHour first = hs[0].Copy();
            first.Time = t;
            first.Precipitation = 0;
            return first;
        }
        if (i >= hs.Length - 1)
        {
            WeatherHour last = hs[^1].Copy();
            last.Time = t;
            last.Precipitation = t == hs[i].Time ? hs[i].Precipitation : 0;
            return last;
        }
        WeatherHour a = hs[i];
        WeatherHour b = hs[i + 1];
        double f = (t - a.Time) / (b.Time - a.Time);
        var (ua, va) = Units.WindToUV(a.WindSpeed10, a.WindDir10);
        var (ub, vb) = Units.WindToUV(b.WindSpeed10, b.WindDir10);
        var (ws, wd) = Units.UvToWind(ua + (ub - ua) * f, va + (vb - va) * f);
        double tC = a.Temperature + (b.Temperature - a.Temperature) * f;
        double rh = a.RelativeHumidity + (b.RelativeHumidity - a.RelativeHumidity) * f;
        double tdA = a.DewPoint ?? Physics.DewPointC(a.Temperature, a.RelativeHumidity);
        double tdB = b.DewPoint ?? Physics.DewPointC(b.Temperature, b.RelativeHumidity);
        // Precipitation of the hour ending at the next stamp (piecewise constant over the preceding hour).
        double? precip = f == 0 ? a.Precipitation : b.Precipitation;
        return new WeatherHour
        {
            Time = t,
            Temperature = tC,
            RelativeHumidity = rh,
            DewPoint = tdA + (tdB - tdA) * f,
            WindSpeed10 = ws,
            WindDir10 = wd,
            WindGust10 = Lin(a.WindGust10, b.WindGust10, f),
            CloudCover = Lin(a.CloudCover, b.CloudCover, f),
            ShortwaveRadiation = Lin(a.ShortwaveRadiation, b.ShortwaveRadiation, f),
            DirectRadiation = Lin(a.DirectRadiation, b.DirectRadiation, f),
            DiffuseRadiation = Lin(a.DiffuseRadiation, b.DiffuseRadiation, f),
            Clearness = ClearnessAt(hs, t),
            Precipitation = precip ?? 0,
            BoundaryLayerHeight = Lin(a.BoundaryLayerHeight, b.BoundaryLayerHeight, f),
            SurfacePressure = Lin(a.SurfacePressure, b.SurfacePressure, f),
        };
    }

    /// <summary>Clearness k_t at t from the mid-hour stamps (hour.time − 30 min); null when the series has none.</summary>
    public static double? ClearnessAt(IReadOnlyList<WeatherHour> hs, double t)
    {
        double tm = t + 1.8e6; // compare against stamp times shifted by −30 min
        int i = StampIndex(hs, tm);
        double? Pick(int j) => j >= 0 && j < hs.Count && hs[j].Clearness is double v && double.IsFinite(v) ? v : null;
        if (i < 0) return Pick(0);
        double? a = Pick(i);
        double? b = Pick(i + 1);
        if (a is not double x || b is not double y || i + 1 >= hs.Count) return a ?? b;
        double f = (tm - hs[i].Time) / (hs[i + 1].Time - hs[i].Time);
        return x + (y - x) * f;
    }

    /// <summary>Rain (mm) in the 24 h before t from the hourly stamps.</summary>
    public static double RainBefore(WeatherSeries series, double t, double hours = 24)
    {
        double s = 0;
        double t0 = t - hours * 3.6e6;
        foreach (WeatherHour h in series.Hours)
            if (h.Time > t0 && h.Time <= t) s += h.Precipitation ?? 0;
        return s;
    }
}
