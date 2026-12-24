// Weather series: interpolation and the series of typed or belt-kit readings. From src/ui/weatherSeries.ts.
using static Fs.App.Core.Units;

namespace Fs.App;

public sealed record ManualChange(double Time, double WindKmh, double WindDir, double? Temperature = null, double? RelativeHumidity = null);

/// <summary><see cref="Start"/> is unix ms; <see cref="Hours"/> to cover after it; <see cref="WindDir"/> is the direction FROM.</summary>
public sealed record ManualWeatherInput(LatLon Location, double Start, double Hours, double Temperature, double RelativeHumidity, double WindKmh, double WindDir)
{
    public double? DroughtFactor { get; init; }
    public ManualChange? Change { get; init; }
    public WeatherSourceKind? Kind { get; init; }
    public string? Source { get; init; }
    public string? Timezone { get; init; }
}

public static class WeatherSeriesHelpers
{
    /// <summary>
    /// An hourly series from manual or belt-kit values. Conditions stay as entered; a wind change ramps over 30 minutes
    /// (a record on each side keeps it sharp in the timeline).
    /// </summary>
    public static WeatherSeries ManualSeries(ManualWeatherInput inp)
    {
        var kind = inp.Kind ?? WeatherSourceKind.Manual;
        const double H = 3600_000;
        var start = Math.Floor(inp.Start / 60_000) * 60_000;
        var end = start + Math.Max(1, Math.Ceiling(inp.Hours)) * H;
        var before = (T: inp.Temperature, Rh: inp.RelativeHumidity, Speed: KmhToMs(inp.WindKmh), Dir: inp.WindDir);
        var ch = inp.Change;
        var after = ch is null ? before : (T: ch.Temperature ?? inp.Temperature, Rh: ch.RelativeHumidity ?? inp.RelativeHumidity, Speed: KmhToMs(ch.WindKmh), Dir: ch.WindDir);
        var times = new SortedSet<double>();
        for (var t = start - H; t <= end + H; t += H) times.Add(t);
        if (ch is not null && ch.Time > start - H && ch.Time < end + H)
        {
            times.Add(ch.Time - 15 * 60_000);
            times.Add(ch.Time + 15 * 60_000);
        }

        var hours = times.Select(t =>
        {
            var v = ch is null || t <= ch.Time - 15 * 60_000 ? before : after;
            return new WeatherHour { Time = t, Temperature = v.T, RelativeHumidity = v.Rh, WindSpeed10 = v.Speed, WindDir10 = v.Dir, DewPoint = WeatherCalc.DewPoint(v.T, v.Rh) };
        }).ToArray();
        return new WeatherSeries
        {
            Kind = kind,
            Source = inp.Source ?? (kind == WeatherSourceKind.BeltKit ? "Belt weather kit reading" : "Manual entry"),
            Location = inp.Location.Copy(),
            Timezone = inp.Timezone ?? Format.DEFAULT_TZ,
            Hours = hours,
            DroughtFactor = inp.DroughtFactor,
        };
    }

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
