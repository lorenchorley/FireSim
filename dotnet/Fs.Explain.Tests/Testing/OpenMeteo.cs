// src/explain/testing/openMeteo.ts: reader of the bundled Open-Meteo fixtures (tests/fixtures/live/*.json).
using System.Globalization;
using System.Text.Json;
using Fs.Solver.Core;

namespace Fs.Explain.Tests.Testing;

internal static class OpenMeteo
{
    static readonly int[] Levels = [925, 850, 700, 500];

    static string Fixture(string name)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            string path = Path.Combine(d.FullName, "tests", "fixtures", "live", name);
            if (File.Exists(path)) return path;
        }
        throw new FileNotFoundException("tests/fixtures/live is in no folder above the test", name);
    }

    public static WeatherSeries Read(string name)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(Fixture(name)));
        JsonElement d = doc.RootElement, h = d.GetProperty("hourly"), times = h.GetProperty("time");
        double offset = d.GetProperty("utc_offset_seconds").GetDouble();
        double? Num(string key, int i) =>
            h.TryGetProperty(key, out JsonElement a) && i < a.GetArrayLength() && a[i].ValueKind == JsonValueKind.Number ? a[i].GetDouble() : null;
        var hours = new List<WeatherHour>();
        for (int i = 0; i < times.GetArrayLength(); i++)
        {
            var local = DateTimeOffset.Parse(times[i].GetString() + ":00Z", CultureInfo.InvariantCulture);
            double t = local.ToUnixTimeMilliseconds() - offset * 1000;
            var levels = new List<PressureLevelData>();
            foreach (int p in Levels)
            {
                double? temperature = Num($"temperature_{p}hPa", i), rh = Num($"relative_humidity_{p}hPa", i), ws = Num($"wind_speed_{p}hPa", i),
                    wd = Num($"wind_direction_{p}hPa", i), z = Num($"geopotential_height_{p}hPa", i);
                if (temperature == null || rh == null || ws == null || wd == null || z == null) continue;
                levels.Add(new PressureLevelData { HPa = p, Height = z.Value, Temperature = temperature.Value, RelativeHumidity = rh.Value, WindSpeed = ws.Value, WindDir = wd.Value });
            }
            var w = new WeatherHour
            {
                Time = t,
                Temperature = Num("temperature_2m", i) ?? double.NaN,
                RelativeHumidity = Num("relative_humidity_2m", i) ?? double.NaN,
                WindSpeed10 = Num("wind_speed_10m", i) ?? 0,
                WindDir10 = Num("wind_direction_10m", i) ?? 0,
                CloudCover = Num("cloud_cover", i) ?? 0,
                Precipitation = Num("precipitation", i) ?? 0,
                DewPoint = Num("dew_point_2m", i),
            };
            if (levels.Count > 0) w.PressureLevels = [.. levels];
            if (double.IsFinite(w.Temperature) && double.IsFinite(w.RelativeHumidity)) hours.Add(w);
        }
        string zone = d.GetProperty("timezone").GetString() ?? "";
        return new WeatherSeries
        {
            Kind = WeatherSourceKind.Fixture,
            Source = "Open-Meteo fixture " + name,
            Location = new LatLon { Lat = d.GetProperty("latitude").GetDouble(), Lon = d.GetProperty("longitude").GetDouble() },
            SourceElevation = d.GetProperty("elevation").GetDouble(),
            Timezone = zone.Length > 0 ? zone : "Australia/Sydney",
            Hours = [.. hours],
            UpperAirSource = hours.Any(x => x.PressureLevels != null) ? UpperAirSource.Model : null,
        };
    }
}
