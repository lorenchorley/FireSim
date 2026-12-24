// Interpolation of a weather series. From src/ui/weatherSeries.ts (weatherAt, sampleSeries). manualSeries is U2's, not here yet.
using static Fs.App.Core.Units;

namespace Fs.App;

public static class WeatherSeriesHelpers
{
    public static WeatherHour WeatherAt(WeatherSeries series, double time)
    {
        var hs = series.Hours;
        if (hs.Length == 0) throw new InvalidOperationException("weatherAt: empty series");
        if (time <= hs[0].Time) return hs[0];
        if (time >= hs[^1].Time) return hs[^1];
        var lo = 0;
        var hi = hs.Length - 1;
        while (hi - lo > 1)
        {
            var mid = (lo + hi) >> 1;
            if (hs[mid].Time <= time) lo = mid;
            else hi = mid;
        }

        var a = hs[lo];
        var b = hs[hi];
        var t = (time - a.Time) / (b.Time - a.Time);
        double L(double x, double y) => x + (y - x) * t;
        var (ua, va) = WindToUV(a.WindSpeed10, a.WindDir10);
        var (ub, vb) = WindToUV(b.WindSpeed10, b.WindDir10);
        var (speedVec, dir) = UvToWind(L(ua, ub), L(va, vb));
        var speed = L(a.WindSpeed10, b.WindSpeed10);
        return new WeatherHour
        {
            Time = time,
            Temperature = L(a.Temperature, b.Temperature),
            RelativeHumidity = L(a.RelativeHumidity, b.RelativeHumidity),
            WindSpeed10 = speed,
            WindDir10 = speedVec > 1e-6 ? dir : a.WindDir10,
            WindGust10 = a.WindGust10 is { } ga && b.WindGust10 is { } gb ? L(ga, gb) : null,
            CloudCover = a.CloudCover is { } ca && b.CloudCover is { } cb ? L(ca, cb) : null,
            DewPoint = a.DewPoint is { } da && b.DewPoint is { } db ? L(da, db) : null,
        };
    }

    public static IReadOnlyList<WeatherHour> SampleSeries(WeatherSeries series, double t0, double t1, int n)
    {
        if (series.Hours.Length == 0 || n < 2) return [];
        return Enumerable.Range(0, n).Select(i => WeatherAt(series, t0 + (t1 - t0) * i / (n - 1))).ToList();
    }
}
