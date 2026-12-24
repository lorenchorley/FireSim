// The demo engine's weather (mockWeather and synthSeries of src/ui/mockScenario.ts).
namespace Fs.App.Mock;

public static class MockWeather
{
    private sealed record Change(double AfterHours, double Dir, double WindKmh, double TDrop, double RhRise);

    private sealed record Shape(double TMax, double RhMin, double WindKmh, double Dir, double DroughtFactor, Change? Change = null, bool Night = false);

    private static readonly Dictionary<string, (string Name, Shape Shape)> Presets = new()
    {
        ["hot-nw-sw-change"] = ("Hot NW wind ahead of a SW change", new Shape(37, 11, 40, 315, 9, new Change(4, 230, 42, 9, 28))),
        ["calm-night-katabatic"] = ("Calm night – katabatic drainage", new Shape(22, 35, 6, 140, 6, Night: true)),
        ["mild-spring-hr"] = ("Mild spring hazard-reduction day", new Shape(21, 42, 11, 135, 5)),
        ["catastrophic-black-summer"] = ("Catastrophic Black-Summer-like day", new Shape(42, 6, 55, 300, 10, new Change(6, 215, 55, 12, 30))),
    };

    private static WeatherSeries Synth(double start, double hours, Shape shape, string source, LatLon location, WeatherSourceKind kind)
    {
        const double h = 3600_000;
        var t0 = Math.Floor(start / h) * h - h;
        var output = new List<WeatherHour>();
        for (var t = t0; t <= start + (hours + 2) * h; t += h)
        {
            var lh = ((t / h + Format.TzOffsetHours(t)) % 24 + 24) % 24;
            var diurnal = Math.Cos((lh - 15) / 24 * 2 * Math.PI);
            var temperature = shape.TMax - 9 * (1 - diurnal) * 0.5 - (shape.Night ? 4 : 0);
            var rh = shape.RhMin + (shape.Night ? 45 : 32) * (1 - diurnal) * 0.5;
            var kmh = shape.WindKmh * (0.75 + 0.25 * diurnal) * (shape.Night ? 0.6 : 1);
            var dir = shape.Dir + 10 * Math.Sin(t / (5 * h));
            if (shape.Change is { } ch && t >= start + ch.AfterHours * h)
            {
                dir = ch.Dir;
                kmh = ch.WindKmh;
                temperature -= ch.TDrop;
                rh += ch.RhRise;
            }

            rh = Math.Min(98, Math.Max(3, rh));
            output.Add(new WeatherHour
            {
                Time = t,
                Temperature = temperature,
                RelativeHumidity = rh,
                DewPoint = WeatherCalc.DewPoint(temperature, rh),
                WindSpeed10 = Units.KmhToMs(kmh),
                WindDir10 = Units.WrapDeg(dir),
                WindGust10 = Units.KmhToMs(kmh * 1.5),
                CloudCover = shape.Night ? 5 : 15,
            });
        }

        return new WeatherSeries
        {
            Kind = kind, Source = source, Location = location, Timezone = Format.DEFAULT_TZ, Hours = [.. output],
            DroughtFactor = shape.DroughtFactor, Kbdi = shape.DroughtFactor * 15,
        };
    }

    public static (WeatherSeries Series, double Start) Of(ScenarioRequest request, double nowMs)
    {
        var hours = Math.Ceiling(request.Duration / 3600);
        var now = Math.Floor(nowMs / 600_000) * 600_000;
        switch (request.Weather)
        {
            case WeatherMode.Manual m:
                var first = m.Series.Hours[0].Time;
                return (m.Series, m.Series.Hours.FirstOrDefault(x => x.Time >= first + 3600_000)?.Time ?? first);
            case WeatherMode.Preset p:
                var preset = Presets.GetValueOrDefault(p.PresetId, Presets["hot-nw-sw-change"]);
                var name = Presets.TryGetValue(p.PresetId, out var known) ? known.Name : p.PresetId;
                return (Synth(p.Start, hours, preset.Shape, $"Preset: {name}", request.Centre, WeatherSourceKind.Preset), p.Start);
            case WeatherMode.Replay r:
                // The replay catalogue is Fs.Scenario's: the demo takes the date from the id "<site>-yyyy-mm-dd".
                var date = r.ReplayId.Length >= 10 && r.ReplayId[^3] == '-' ? r.ReplayId[^10..] : "2019-12-19";
                var start = Format.ZonedTime(date, 10);
                return (Synth(start, hours, Presets["catastrophic-black-summer"].Shape, $"Replay (mock): {r.ReplayId}", request.Centre, WeatherSourceKind.Historical), start);
            case WeatherMode.Past past:
                return (Synth(past.Start, hours, Live(5), "Mock historical weather", request.Centre, WeatherSourceKind.Historical), past.Start);
            case WeatherMode.Forecast forecast:
                return (Synth(forecast.Start, hours, Live(5), "Mock forecast weather", request.Centre, WeatherSourceKind.Forecast), forecast.Start);
            default:
                return (Synth(now, hours, Live(4), "Mock live weather + forecast", request.Centre, WeatherSourceKind.Forecast), now);
        }
    }

    private static Shape Live(double changeAfterHours) => new(32, 18, 28, 320, 8, new Change(changeAfterHours, 225, 35, 7, 25));
}
