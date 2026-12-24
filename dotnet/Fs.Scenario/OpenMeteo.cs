// src/scenario/openMeteo.ts: Open-Meteo requests and the parsing of their answers.
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Fs.Solver.Terrain;

namespace Fs.Scenario;

public sealed class ForecastUrlOptions
{
    public string? Model { get; set; }
    public double? PastDays { get; set; }
    public double? ForecastDays { get; set; }
    public IReadOnlyList<string>? Vars { get; set; }
}

public sealed class LevelFallbackOptions
{
    public double? PastDays { get; set; }
    public double? ForecastDays { get; set; }
    public string? StartDate { get; set; }
    public string? EndDate { get; set; }
}

public sealed class ParseHourlyOptions
{
    public WeatherSourceKind? Kind { get; set; }
    /// <summary>Provenance, e.g. "Open-Meteo best_match forecast".</summary>
    public string? Source { get; set; }
    /// <summary>Display time zone (default Australia/Sydney).</summary>
    public string? Timezone { get; set; }
}

public sealed class ParseHourlyResult
{
    public required WeatherSeries Series { get; set; }
    /// <summary>Required variables that are absent or have a gap above 3 h.</summary>
    public required List<string> MissingRequired { get; set; }
    /// <summary>Number of complete pressure levels.</summary>
    public required int Levels { get; set; }
    /// <summary>Variables present in the answer.</summary>
    public required List<string> Present { get; set; }
}

public sealed class WeatherParseError : Exception
{
    public WeatherParseError(string message) : base(message) { }
}

public static partial class OpenMeteo
{
    public static readonly IReadOnlyList<string> OmSurfaceVars =
    [
        "temperature_2m",
        "relative_humidity_2m",
        "dew_point_2m",
        "precipitation",
        "cloud_cover",
        "shortwave_radiation",
        "direct_radiation",
        "diffuse_radiation",
        "wind_speed_10m",
        "wind_direction_10m",
        "wind_gusts_10m",
        "wind_speed_80m",
        "wind_direction_80m",
        "wind_speed_120m",
        "wind_direction_120m",
        "wind_speed_180m",
        "wind_direction_180m",
        "boundary_layer_height",
        "cape",
        "vapour_pressure_deficit",
        "soil_moisture_0_to_1cm",
        "surface_pressure",
    ];

    public static readonly IReadOnlyList<int> OmLevels = [925, 850, 700, 500];
    static readonly string[] LevelFields = ["temperature", "relative_humidity", "wind_speed", "wind_direction", "geopotential_height"];

    /// <summary>5 fields at 925, 850, 700 and 500 hPa.</summary>
    public static readonly IReadOnlyList<string> OmLevelVars =
        [.. OmLevels.SelectMany(p => LevelFields.Select(f => $"{f}_{p.ToString(CultureInfo.InvariantCulture)}hPa"))];

    public static readonly IReadOnlyList<string> OmHourlyVars = [.. OmSurfaceVars, .. OmLevelVars];

    /// <summary>ERA5 archive: no 80/120/180 m wind and no pressure levels, 100 m wind instead.</summary>
    public static readonly IReadOnlyList<string> OmEra5Vars =
    [
        "temperature_2m",
        "relative_humidity_2m",
        "dew_point_2m",
        "precipitation",
        "cloud_cover",
        "shortwave_radiation",
        "direct_radiation",
        "diffuse_radiation",
        "wind_speed_10m",
        "wind_direction_10m",
        "wind_gusts_10m",
        "wind_speed_100m",
        "wind_direction_100m",
        "boundary_layer_height",
        "cape",
        "vapour_pressure_deficit",
        "soil_moisture_0_to_7cm",
        "surface_pressure",
    ];

    public static readonly IReadOnlyList<string> OmDailyVars = ["precipitation_sum", "temperature_2m_max", "temperature_2m_min"];

    /// <summary>Surface models in fallback order.</summary>
    public static readonly IReadOnlyList<string> SurfaceModels = ["best_match", "ecmwf_ifs"];
    public static readonly IReadOnlyList<string> LevelModels = ["ecmwf_ifs025", "gfs_seamless"];

    public const string OmForecastBase = "https://api.open-meteo.com/v1/forecast";
    public const string OmHistoricalBase = "https://historical-forecast-api.open-meteo.com/v1/forecast";
    public const string OmArchiveBase = "https://archive-api.open-meteo.com/v1/archive";

    static string Coord(double v) => Js.Fixed(v, 3);

    static string LocQuery(LatLon loc) => $"latitude={Coord(loc.Lat)}&longitude={Coord(loc.Lon)}";

    /// <summary>Forecast API (now, forecast, recent past).</summary>
    public static string ForecastUrl(LatLon loc, ForecastUrlOptions? o = null)
    {
        o ??= new ForecastUrlOptions();
        double past = Units.Clamp(FsConv.Round(o.PastDays ?? ScenarioParams.ForecastPastDays), 0, ScenarioParams.MaxPastDays);
        double fc = Units.Clamp(FsConv.Round(o.ForecastDays ?? ScenarioParams.ForecastDays), 1, ScenarioParams.MaxForecastDays);
        return $"{OmForecastBase}?{LocQuery(loc)}&models={o.Model ?? "best_match"}&past_days={Js.Str(past)}&forecast_days={Js.Str(fc)}" +
            $"&timezone=UTC&wind_speed_unit=ms&hourly={string.Join(",", o.Vars ?? OmHourlyVars)}";
    }

    /// <summary>Historical-forecast API. Dates are UTC 'yyyy-mm-dd'.</summary>
    public static string HistoricalForecastUrl(LatLon loc, string startDate, string endDate, string model = "ecmwf_ifs", IReadOnlyList<string>? vars = null) =>
        $"{OmHistoricalBase}?{LocQuery(loc)}&models={model}&start_date={startDate}&end_date={endDate}" +
        $"&timezone=UTC&wind_speed_unit=ms&hourly={string.Join(",", vars ?? OmHourlyVars)}";

    /// <summary>ERA5 archive, hourly.</summary>
    public static string ArchiveHourlyUrl(LatLon loc, string startDate, string endDate, IReadOnlyList<string>? vars = null) =>
        $"{OmArchiveBase}?{LocQuery(loc)}&models=era5&start_date={startDate}&end_date={endDate}" +
        $"&timezone=UTC&wind_speed_unit=ms&hourly={string.Join(",", vars ?? OmEra5Vars)}";

    /// <summary>ERA5 archive, daily rain, Tmax and Tmin in local (Australia/Sydney) days.</summary>
    public static string ArchiveDailyUrl(LatLon loc, string startDate, string endDate, IReadOnlyList<string>? vars = null) =>
        $"{OmArchiveBase}?{LocQuery(loc)}&start_date={startDate}&end_date={endDate}" +
        $"&daily={string.Join(",", vars ?? OmDailyVars)}&timezone=Australia%2FSydney&wind_speed_unit=ms";

    /// <summary>Request of the pressure levels alone, for the level fallbacks.</summary>
    public static string LevelFallbackUrl(LatLon loc, string model, LevelFallbackOptions o)
    {
        if (!string.IsNullOrEmpty(o.StartDate) && !string.IsNullOrEmpty(o.EndDate)) return HistoricalForecastUrl(loc, o.StartDate, o.EndDate, model, OmLevelVars);
        return ForecastUrl(loc, new ForecastUrlOptions { Model = model, PastDays = o.PastDays ?? ScenarioParams.ForecastPastDays, ForecastDays = o.ForecastDays ?? ScenarioParams.ForecastDays, Vars = OmLevelVars });
    }

    const double HMs = 3.6e6;

    [GeneratedRegex(@"^([0-9]{4})-([0-9]{2})-([0-9]{2})(?:T([0-9]{2}):([0-9]{2})(?::([0-9]{2}))?)?")]
    private static partial Regex OmTime();

    [GeneratedRegex(@"^geopotential_height_([0-9]+)hPa\z")]
    private static partial Regex LevelName();

    [GeneratedRegex(@"^wind_speed_([0-9]+)m\z")]
    private static partial Regex WindName();

    /// <summary>Epoch ms of an Open-Meteo time: ISO local time minus the answer's offset, or unix seconds.</summary>
    public static double ParseOmTime(JsonElement v, double offsetS)
    {
        if (v.ValueKind == JsonValueKind.Number) return v.GetDouble() * 1000;
        if (v.ValueKind != JsonValueKind.String) return double.NaN;
        return ParseOmTime(v.GetString()!, offsetS);
    }

    public static double ParseOmTime(string v, double offsetS)
    {
        Match m = OmTime().Match(v);
        if (!m.Success) return double.NaN;
        static int Part(Group g) => g.Success ? int.Parse(g.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture) : 0;
        double t = Js.DateUtc(Part(m.Groups[1]), Part(m.Groups[2]) - 1, Part(m.Groups[3]), Part(m.Groups[4]), Part(m.Groups[5]), Part(m.Groups[6]), 0);
        return t - offsetS * 1000;
    }

    static bool TryProp(JsonElement o, string name, out JsonElement v)
    {
        v = default;
        return o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out v);
    }

    static string? UnitOf(JsonElement json, string block, string name) =>
        TryProp(json, block, out JsonElement u) && TryProp(u, name, out JsonElement s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;

    /// <summary>Converter to SI (°C, m/s, %, W/m², mm, m, hPa, kPa) for a unit; null for an absent variable.</summary>
    static Func<double, double>? Converter(string? unit)
    {
        if (unit == null) return x => x;
        string u = unit.Trim();
        if (u is "undefined" or "") return null;
        return u switch
        {
            "km/h" => x => x / 3.6,
            "kn" or "knots" => x => x * 0.514444,
            "mph" or "mp/h" => x => x * 0.44704,
            "°F" => x => (x - 32) * 5 / 9,
            "inch" => x => x * 25.4,
            "ft" => x => x * 0.3048,
            "Pa" => x => x / 100,
            _ => x => x,
        };
    }

    /// <summary>Numeric column with nulls as NaN, in SI, or null when the variable is absent.</summary>
    static double[]? Column(JsonElement json, JsonElement raw, string name, int n)
    {
        if (raw.ValueKind != JsonValueKind.Array) return null;
        Func<double, double>? conv = Converter(UnitOf(json, "hourly_units", name));
        if (conv == null) return null;
        var values = new double[n];
        Array.Fill(values, double.NaN);
        bool any = false;
        int i = 0;
        foreach (JsonElement v in raw.EnumerateArray())
        {
            if (i >= n) break;
            if (v.ValueKind == JsonValueKind.Number)
            {
                double x = v.GetDouble();
                if (double.IsFinite(x))
                {
                    values[i] = conv(x);
                    any = true;
                }
            }
            i++;
        }
        return any ? values : null;
    }

    /// <summary>
    /// Fills the runs of NaN that last at most maxGapMs and have valid values on both sides, linearly in time (angles by
    /// the shortest arc). Gives the longest run left inside (ms) and the number of missing values at the ends.
    /// </summary>
    public static (double LongestGapMs, int Leading, int Trailing) FillGaps(IReadOnlyList<double> times, double[] v, double maxGapMs, bool angular = false)
    {
        int n = v.Length;
        double longest = 0;
        int first = 0;
        while (first < n && !(v[first] == v[first])) first++;
        int last = n - 1;
        while (last >= 0 && !(v[last] == v[last])) last--;
        if (first >= n) return (double.PositiveInfinity, n, n);
        int i = first;
        while (i < last)
        {
            if (v[i + 1] == v[i + 1])
            {
                i++;
                continue;
            }
            // Missing run (i+1 .. j-1), valid at i and j.
            int j = i + 1;
            while (j <= last && !(v[j] == v[j])) j++;
            double t0 = times[i];
            double t1 = times[j];
            double step = (t1 - t0) / (j - i);
            double dur = times[j - 1] - times[i + 1] + step;
            if (dur <= maxGapMs + 1)
            {
                double a = v[i];
                double b = v[j];
                double d = angular ? Units.AngleDiffDeg(b, a) : b - a;
                for (int k = i + 1; k < j; k++)
                {
                    double f = (times[k] - t0) / (t1 - t0);
                    v[k] = angular ? Units.WrapDeg(a + d * f) : a + d * f;
                }
            }
            else longest = Math.Max(longest, dur);
            i = j;
        }
        return (longest, first, n - 1 - last);
    }

    static readonly string[] Required = ["temperature_2m", "relative_humidity_2m", "wind_speed_10m", "wind_direction_10m"];

    /// <summary>Clear-sky GHI (W/m²) at an instant for a site.</summary>
    public static double ClearSkyGhi(double ms, double lat, double lon, double altitude) => Fs.Solver.Scenario.OpenMeteo.ClearSkyGhi(ms, lat, lon, altitude);

    /// <summary>
    /// Clearness of each hour: GHI of the hour over the clear-sky GHI 30 min before the stamp. Night hours copy the
    /// nearest daylight hour, or come from the cloud cover when the series has no daylight value.
    /// </summary>
    public static void StampClearness(IReadOnlyList<WeatherHour> hours, double lat, double lon, double altitude)
    {
        int n = hours.Count;
        var kt = new double[n];
        Array.Fill(kt, double.NaN);
        bool anyGhi = false;
        for (int i = 0; i < n; i++)
        {
            WeatherHour h = hours[i];
            if (h.ShortwaveRadiation is not { } radiation || !double.IsFinite(radiation)) continue;
            anyGhi = true;
            double clear = ClearSkyGhi(h.Time - 1.8e6, lat, lon, altitude);
            if (clear >= ScenarioParams.ClearSkyMinGhi) kt[i] = Units.Clamp(radiation / clear, 0, ScenarioParams.ClearnessMax);
        }
        if (!anyGhi) return;
        // Nearest daylight value (by stamp index distance, ties: earlier) for the night hours.
        var prev = new int[n];
        int p = -1;
        for (int i = 0; i < n; i++)
        {
            if (kt[i] == kt[i]) p = i;
            prev[i] = p;
        }
        int nx = -1;
        for (int i = n - 1; i >= 0; i--)
        {
            if (kt[i] == kt[i]) nx = i;
            double v = kt[i];
            if (double.IsNaN(v))
            {
                int a = prev[i];
                int b = nx;
                double ta = a >= 0 ? hours[i].Time - hours[a].Time : double.PositiveInfinity;
                double tb = b >= 0 ? hours[b].Time - hours[i].Time : double.PositiveInfinity;
                if (double.IsPositiveInfinity(ta) && double.IsPositiveInfinity(tb)) v = Solar.CloudAttenuation(hours[i].CloudCover ?? 0);
                else v = ta <= tb ? kt[a] : kt[b];
            }
            hours[i].Clearness = v;
        }
    }

    /// <summary>
    /// Parses an hourly answer. The series is cut to the span where all required variables are valid; inside gaps above
    /// 3 h are listed in <c>MissingRequired</c>. Throws <see cref="WeatherParseError"/> without an hourly block.
    /// </summary>
    public static ParseHourlyResult ParseOpenMeteoHourly(JsonElement json, ParseHourlyOptions? opts = null)
    {
        opts ??= new ParseHourlyOptions();
        if (json.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array)) throw new WeatherParseError("Open-Meteo: empty response");
        if (TryProp(json, "error", out JsonElement error) && error.ValueKind is not (JsonValueKind.False or JsonValueKind.Null))
        {
            string reason = TryProp(json, "reason", out JsonElement r) && r.ValueKind == JsonValueKind.String ? r.GetString()! : "unknown";
            throw new WeatherParseError($"Open-Meteo error: {reason}");
        }
        if (!TryProp(json, "hourly", out JsonElement hourly) || !TryProp(hourly, "time", out JsonElement tRaw) || tRaw.ValueKind != JsonValueKind.Array || tRaw.GetArrayLength() == 0)
            throw new WeatherParseError("Open-Meteo: response has no hourly data");
        double offset = TryProp(json, "utc_offset_seconds", out JsonElement off) && off.ValueKind == JsonValueKind.Number ? off.GetDouble() : 0;
        int nAll = tRaw.GetArrayLength();
        var times = new double[nAll];
        int at = 0;
        foreach (JsonElement t in tRaw.EnumerateArray()) times[at++] = ParseOmTime(t, offset);

        var present = new List<string>();
        var cols = new OrderedDictionary<string, double[]>();
        foreach (JsonProperty property in hourly.EnumerateObject())
        {
            string name = property.Name;
            if (name == "time") continue;
            double[]? c = Column(json, property.Value, name, nAll);
            if (c == null) continue;
            bool angular = name.StartsWith("wind_direction", StringComparison.Ordinal);
            FillGaps(times, c, ScenarioParams.MaxGapHours * HMs, angular);
            cols[name] = c;
            present.Add(name);
        }

        // Required variables: absent or with an inside gap above 3 h is missing; the valid span is where all are valid.
        var missingRequired = new List<string>();
        int lo = 0;
        int hi = nAll - 1;
        foreach (string name in Required)
        {
            if (!cols.TryGetValue(name, out double[]? c))
            {
                missingRequired.Add(name);
                continue;
            }
            int a = 0;
            while (a < nAll && !(c[a] == c[a])) a++;
            int b = nAll - 1;
            while (b >= 0 && !(c[b] == c[b])) b--;
            lo = Math.Max(lo, a);
            hi = Math.Min(hi, b);
            for (int i = a; i <= b; i++)
            {
                if (!(c[i] == c[i]))
                {
                    missingRequired.Add(name);
                    break;
                }
            }
        }
        if (missingRequired.Count > 0 || hi < lo)
        {
            return new ParseHourlyResult
            {
                Series = EmptySeries(json, opts),
                MissingRequired = missingRequired.Count > 0 ? missingRequired : [.. Required],
                Levels = 0,
                Present = present,
            };
        }

        double? Get(string name, int i)
        {
            if (!cols.TryGetValue(name, out double[]? c)) return null;
            double v = c[i];
            return double.IsNaN(v) ? null : v;
        }

        // Complete pressure levels (all five fields present in the answer).
        var levelHpa = new List<int>();
        foreach (string name in cols.Keys)
        {
            Match m = LevelName().Match(name);
            if (!m.Success) continue;
            int p = int.Parse(m.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
            if (LevelFields.All(f => cols.ContainsKey($"{f}_{p.ToString(CultureInfo.InvariantCulture)}hPa"))) levelHpa.Add(p);
        }
        levelHpa.Sort((a, b) => b - a);
        bool useLevels = levelHpa.Count >= ScenarioParams.MinPressureLevels;

        // Wind profile heights present (speed and direction).
        var heights = new List<int>();
        foreach (string name in cols.Keys)
        {
            Match m = WindName().Match(name);
            if (!m.Success) continue;
            int z = int.Parse(m.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
            if (z != 10 && cols.ContainsKey($"wind_direction_{z.ToString(CultureInfo.InvariantCulture)}m")) heights.Add(z);
        }
        heights.Sort();

        var hours = new List<WeatherHour>();
        for (int i = lo; i <= hi; i++)
        {
            double t = times[i];
            if (!double.IsFinite(t)) continue;
            double tC = Get("temperature_2m", i)!.Value;
            double rh = Units.Clamp(Get("relative_humidity_2m", i)!.Value, 0, 100);
            var h = new WeatherHour
            {
                Time = t,
                Temperature = tC,
                RelativeHumidity = rh,
                DewPoint = Get("dew_point_2m", i) ?? Physics.DewPointC(tC, rh),
                WindSpeed10 = Math.Max(0, Get("wind_speed_10m", i)!.Value),
                WindDir10 = Units.WrapDeg(Get("wind_direction_10m", i)!.Value),
            };
            if (Get("wind_gusts_10m", i) is { } gust) h.WindGust10 = Math.Max(gust, h.WindSpeed10);
            if (heights.Count > 0)
            {
                var prof = new List<WindAtHeight>();
                foreach (int z in heights)
                {
                    string at2 = z.ToString(CultureInfo.InvariantCulture);
                    double? s = Get($"wind_speed_{at2}m", i);
                    double? d = Get($"wind_direction_{at2}m", i);
                    if (s != null && d != null) prof.Add(new WindAtHeight { HeightAGL = z, Speed = Math.Max(0, s.Value), Dir = Units.WrapDeg(d.Value) });
                }
                if (prof.Count > 0) h.WindProfile = [.. prof];
            }
            if (useLevels)
            {
                var lv = new List<PressureLevelData>();
                foreach (int p in levelHpa)
                {
                    string hpa = p.ToString(CultureInfo.InvariantCulture);
                    double? temperature = Get($"temperature_{hpa}hPa", i);
                    double? humidity = Get($"relative_humidity_{hpa}hPa", i);
                    double? height = Get($"geopotential_height_{hpa}hPa", i);
                    double? speed = Get($"wind_speed_{hpa}hPa", i);
                    double? dir = Get($"wind_direction_{hpa}hPa", i);
                    if (temperature == null || humidity == null || height == null || speed == null || dir == null) continue;
                    double rhc = Units.Clamp(humidity.Value, 0.1, 100);
                    lv.Add(new PressureLevelData { HPa = p, Height = height.Value, Temperature = temperature.Value, RelativeHumidity = rhc, DewPoint = Physics.DewPointC(temperature.Value, rhc), WindSpeed = Math.Max(0, speed.Value), WindDir = Units.WrapDeg(dir.Value) });
                }
                if (lv.Count > 0) h.PressureLevels = [.. lv];
            }
            double? Opt(string name, double lo2 = double.NegativeInfinity, double hi2 = double.PositiveInfinity) =>
                Get(name, i) is { } v ? Units.Clamp(v, lo2, hi2) : null;
            h.CloudCover = Opt("cloud_cover", 0, 100);
            h.ShortwaveRadiation = Opt("shortwave_radiation", 0);
            h.DirectRadiation = Opt("direct_radiation", 0);
            h.DiffuseRadiation = Opt("diffuse_radiation", 0);
            h.Precipitation = Opt("precipitation", 0);
            h.BoundaryLayerHeight = Opt("boundary_layer_height", 0);
            h.Cape = Opt("cape", 0);
            h.Vpd = Opt("vapour_pressure_deficit", 0);
            h.SurfacePressure = Opt("surface_pressure", 0);
            hours.Add(h);
        }
        WeatherSeries series = EmptySeries(json, opts);
        series.Hours = [.. hours];
        series.UpperAirSource = useLevels ? Fs.Solver.Core.UpperAirSource.Model : Fs.Solver.Core.UpperAirSource.Synthetic;
        StampClearness(series.Hours, series.Location.Lat, series.Location.Lon, series.SourceElevation ?? 0);
        return new ParseHourlyResult { Series = series, MissingRequired = missingRequired, Levels = useLevels ? levelHpa.Count : 0, Present = present };
    }

    static double NumberProp(JsonElement o, string name) => TryProp(o, name, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : double.NaN;

    static WeatherSeries EmptySeries(JsonElement r, ParseHourlyOptions opts)
    {
        var s = new WeatherSeries
        {
            Kind = opts.Kind ?? WeatherSourceKind.Forecast,
            Source = opts.Source ?? "Open-Meteo",
            Location = new LatLon { Lat = NumberProp(r, "latitude"), Lon = NumberProp(r, "longitude") },
            Timezone = opts.Timezone ?? ScenarioParams.Timezone,
            Hours = [],
        };
        double elevation = NumberProp(r, "elevation");
        if (double.IsFinite(elevation)) s.SourceElevation = elevation;
        return s;
    }

    /// <summary>
    /// Copies the pressure levels of <paramref name="levels"/> onto the hours of <paramref name="series"/> (linear in time,
    /// matched by hPa). Gives the number of hours that received levels.
    /// </summary>
    public static int MergePressureLevels(WeatherSeries series, WeatherSeries levels)
    {
        WeatherHour[] src = [.. levels.Hours.Where(h => h.PressureLevels != null && h.PressureLevels.Length >= ScenarioParams.MinPressureLevels)];
        if (src.Length == 0) return 0;
        int j = 0;
        int count = 0;
        foreach (WeatherHour h in series.Hours)
        {
            while (j + 1 < src.Length && src[j + 1].Time <= h.Time) j++;
            WeatherHour a = src[j];
            WeatherHour b = src[Math.Min(j + 1, src.Length - 1)];
            if (h.Time < a.Time - 1.5 * HMs || h.Time > b.Time + 1.5 * HMs) continue;
            double f = b.Time > a.Time ? Units.Clamp((h.Time - a.Time) / (b.Time - a.Time), 0, 1) : 0;
            var levelsOut = new List<PressureLevelData>();
            foreach (PressureLevelData la in a.PressureLevels!)
            {
                PressureLevelData lb = Array.Find(b.PressureLevels!, q => q.HPa == la.HPa) ?? la;
                double L(double x, double y) => x + (y - x) * f;
                double rh = L(la.RelativeHumidity, lb.RelativeHumidity);
                double t = L(la.Temperature, lb.Temperature);
                levelsOut.Add(new PressureLevelData
                {
                    HPa = la.HPa,
                    Height = L(la.Height, lb.Height),
                    Temperature = t,
                    RelativeHumidity = rh,
                    DewPoint = Physics.DewPointC(t, rh),
                    WindSpeed = L(la.WindSpeed, lb.WindSpeed),
                    WindDir = Units.WrapDeg(la.WindDir + Units.AngleDiffDeg(lb.WindDir, la.WindDir) * f),
                });
            }
            h.PressureLevels = [.. levelsOut];
            count++;
        }
        if (count > 0) series.UpperAirSource = Fs.Solver.Core.UpperAirSource.Model;
        return count;
    }

    /// <summary>Daily rain and Tmax/Tmin of a daily answer; days with a null rain or Tmax are dropped.</summary>
    public static List<DailyWeather> ParseOpenMeteoDaily(JsonElement json)
    {
        var days = new List<DailyWeather>();
        if (!TryProp(json, "daily", out JsonElement d) || !TryProp(d, "time", out JsonElement time) || time.ValueKind != JsonValueKind.Array) return days;
        JsonElement[] Items(string name) => TryProp(d, name, out JsonElement a) && a.ValueKind == JsonValueKind.Array ? [.. a.EnumerateArray()] : [];
        JsonElement[] rain = Items("precipitation_sum");
        JsonElement[] tmax = Items("temperature_2m_max");
        JsonElement[] tmin = Items("temperature_2m_min");
        Func<double, double> cR = Converter(UnitOf(json, "daily_units", "precipitation_sum")) ?? (x => x);
        Func<double, double> cT = Converter(UnitOf(json, "daily_units", "temperature_2m_max")) ?? (x => x);
        int i = -1;
        foreach (JsonElement stamp in time.EnumerateArray())
        {
            i++;
            string date = stamp.ValueKind == JsonValueKind.String ? First10(stamp.GetString()!)
                : stamp.ValueKind == JsonValueKind.Number ? Js.IsoDay(stamp.GetDouble() * 1000) : "";
            if (date.Length == 0 || i >= rain.Length || i >= tmax.Length) continue;
            JsonElement p = rain[i];
            JsonElement t = tmax[i];
            if (p.ValueKind != JsonValueKind.Number || t.ValueKind != JsonValueKind.Number) continue;
            var rec = new DailyWeather { Date = date, Rain = Math.Max(0, cR(p.GetDouble())), TMax = cT(t.GetDouble()) };
            if (i < tmin.Length && tmin[i].ValueKind == JsonValueKind.Number) rec.TMin = cT(tmin[i].GetDouble());
            days.Add(rec);
        }
        return days;
    }

    static string First10(string s) => s.Length > 10 ? s[..10] : s;

    /// <summary>
    /// Local-day sums of an hourly series (rain) and Tmax/Tmin, by the civil date of each stamp. Only days with at least
    /// <paramref name="minStamps"/> stamps are given.
    /// </summary>
    public static List<DailyWeather> DailyFromHourly(WeatherSeries series, string tz = ScenarioParams.Timezone, int minStamps = 20)
    {
        var byDate = new Dictionary<string, (double Rain, double TMax, double TMin, int N)>(StringComparer.Ordinal);
        foreach (WeatherHour h in series.Hours)
        {
            string date = Time.CivilDate(h.Time, tz);
            if (!byDate.TryGetValue(date, out var e)) e = (0, double.NegativeInfinity, double.PositiveInfinity, 0);
            e.Rain += h.Precipitation ?? 0;
            if (h.Temperature > e.TMax) e.TMax = h.Temperature;
            if (h.Temperature < e.TMin) e.TMin = h.Temperature;
            e.N++;
            byDate[date] = e;
        }
        var days = new List<DailyWeather>();
        foreach (var (date, e) in byDate.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            if (e.N >= minStamps) days.Add(new DailyWeather { Date = date, Rain = FsConv.Round(e.Rain * 100) / 100, TMax = e.TMax, TMin = e.TMin });
        }
        return days;
    }

    /// <summary>Mean annual rain (mm) of a daily series; NaN below 300 days.</summary>
    public static double AnnualRainfallFromDaily(IReadOnlyList<DailyWeather> daily)
    {
        if (daily.Count < 300) return double.NaN;
        double s = 0;
        foreach (DailyWeather d in daily) s += d.Rain;
        return s * 365.25 / daily.Count;
    }
}
