// src/scenario/weatherSources.ts: the weather of a request mode and the drought of a scenario.
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Fs.Scenario.Data;
using Fs.Solver.Fuel.Moisture;
using Weather = Fs.Solver.Scenario.Weather;

namespace Fs.Scenario;

public sealed class WeatherContext
{
    /// <summary>Area centre (the location asked).</summary>
    public required LatLon Centre { get; set; }
    /// <summary>Demo site (annual-rainfall table).</summary>
    public string? SiteId { get; set; }
    public required bool Online { get; set; }
    public CancellationToken Signal { get; set; }
    public IKV? Kv { get; set; }
    /// <summary>Clock (unix ms).</summary>
    public required double Now { get; set; }
    /// <summary>Simulated duration (s).</summary>
    public required double Duration { get; set; }
    /// <summary>Median elevation of the area (preset reference).</summary>
    public required double MedianElevation { get; set; }
    /// <summary>Elevation at the centre (site of typed readings).</summary>
    public required double CentreElevation { get; set; }
    /// <summary>Relief (max - min elevation, m): lapse rate of the belt-kit offset.</summary>
    public double? Relief { get; set; }
    public List<BeltKitReading>? BeltKit { get; set; }
    /// <summary>Status messages (rate-limit waits).</summary>
    public Action<string>? OnStatus { get; set; }
    /// <summary>Override of the back-off after HTTP 429 (ms).</summary>
    public double? RateLimitBackoffMs { get; set; }
    public DatasetLedger? Ledger { get; set; }
}

public sealed class UpperAirDetail
{
    public required UpperAirSource Source { get; set; }
    /// <summary>Pressure levels complete in the series.</summary>
    public required int Levels { get; set; }
    /// <summary>Model that supplied them when a separate request was needed.</summary>
    public string? Model { get; set; }
    public required bool SameResponse { get; set; }
}

/// <summary>Where the series came from, for the 'weather' and 'upper-air' data set records.</summary>
public sealed class WeatherDetail
{
    public required string Mode { get; set; }
    /// <summary>'forecast' or 'historical'.</summary>
    public string? LiveKind { get; set; }
    /// <summary>Model of the surface series.</summary>
    public string? Model { get; set; }
    public (string Host, string Path)? Api { get; set; }
    /// <summary>Models asked, in order, before the one that answered.</summary>
    public List<string> TriedModels { get; set; } = [];
    public required double FetchedAt { get; set; }
    public required bool Stored { get; set; }
    public string? PackName { get; set; }
    public string? PresetId { get; set; }
    public string? PresetName { get; set; }
    /// <summary>Live mode that fell back to a preset: why.</summary>
    public string? FallbackReason { get; set; }
    public ReplayInfo? Replay { get; set; }
    public ReplayFiles? ReplayFiles { get; set; }
    public double? VariablesPresent { get; set; }
    public double? VariablesRequested { get; set; }
    public required UpperAirDetail UpperAir { get; set; }
}

public enum WeatherOrigin
{
    [Wire("network")] Network,
    [Wire("cache")] Cache,
    [Wire("stale")] Stale,
    [Wire("pack")] Pack,
    [Wire("bundled")] Bundled,
    [Wire("generated")] Generated,
    [Wire("manual")] Manual,
    [Wire("fallback")] Fallback,
}

public sealed class ResolvedWeather
{
    public required WeatherSeries Series { get; set; }
    /// <summary>Scenario start (unix ms).</summary>
    public required double T0 { get; set; }
    /// <summary>Longest duration (s) the series supports from T0.</summary>
    public required double MaxDuration { get; set; }
    public required List<string> Warnings { get; set; }
    /// <summary>Wind edits from belt-kit readings.</summary>
    public required List<WindEdit> Edits { get; set; }
    public required WeatherOrigin Origin { get; set; }
    /// <summary>Daily history already known (replays).</summary>
    public DailyWeather[]? Daily { get; set; }
    public ReplayInfo? Replay { get; set; }
    /// <summary>Hourly data before trimming (daily gap-fill).</summary>
    public WeatherSeries? Untrimmed { get; set; }
    public required WeatherDetail Detail { get; set; }
}

public sealed class OfflineError : Exception
{
    public OfflineError(string message) : base(message) { }
}

public sealed class OmResponse
{
    public required JsonElement Data { get; set; }
    public required CacheOrigin From { get; set; }
    public required double FetchedAt { get; set; }
}

public sealed record PlanRequest(string Model, string Url, string? Label = null);

public sealed class LivePlan
{
    /// <summary>'forecast' or 'historical'.</summary>
    public required string Kind { get; set; }
    /// <summary>Surface requests in fallback order.</summary>
    public required PlanRequest[] Surface { get; set; }
    /// <summary>Pressure-level fallback requests.</summary>
    public required PlanRequest[] Levels { get; set; }
    public required string Label { get; set; }
}

public sealed class DailyHistory
{
    public required DailyWeather[] Daily { get; set; }
    public required string Source { get; set; }
    public required List<string> Warnings { get; set; }
    /// <summary>Days from the archive, gap-filled from the forecast, and assumed dry.</summary>
    public int? ArchiveDays { get; set; }
    public int? GapFilledDays { get; set; }
    public int? DefaultedDays { get; set; }
    /// <summary>The archive answer was a stored copy.</summary>
    public bool? Stored { get; set; }
    public double? FetchedAt { get; set; }
    public string? PackName { get; set; }
    /// <summary>Why the archive could not be read.</summary>
    public string? Failure { get; set; }
}

/// <summary>The <c>daily</c> item of an area pack.</summary>
public sealed class PackDaily
{
    public DailyWeather[]? Daily { get; set; }
    public double? AnnualRainfall { get; set; }
    public double? FetchedAt { get; set; }
}

public enum AnnualRainfallKind
{
    [Wire("era5-10y")] Era510Y,
    [Wire("era5-10y-stored")] Era510YStored,
    [Wire("area-pack")] AreaPack,
    [Wire("demo-table")] DemoTable,
    [Wire("estimated")] Estimated,
    [Wire("carried")] Carried,
}

public sealed class AnnualRain
{
    public double? Mm { get; set; }
    public required string Source { get; set; }
    public required AnnualRainfallKind Kind { get; set; }
    public string? PackName { get; set; }
}

public enum DroughtInfoKind
{
    [Wire("live")] Live,
    [Wire("replay")] Replay,
    [Wire("preset")] Preset,
    [Wire("manual")] Manual,
    [Wire("defaults")] Defaults,
}

/// <summary>Where the drought inputs came from, for the 'drought-history' data set record.</summary>
public sealed class DroughtInfo
{
    public required DroughtInfoKind Kind { get; set; }
    public required int DailyDays { get; set; }
    public int? ArchiveDays { get; set; }
    public int? GapFilledDays { get; set; }
    public int? DefaultedDays { get; set; }
    public bool? Stored { get; set; }
    public double? FetchedAt { get; set; }
    public string? PackName { get; set; }
    public AnnualRainfallKind? AnnualRainfallKind { get; set; }
    public string? AnnualRainfallSource { get; set; }
    public ReplayFile? ReplayFile { get; set; }
    public string? ArchiveFailure { get; set; }
}

public sealed class DroughtResult
{
    public required double Kbdi { get; set; }
    public required double Df { get; set; }
    public double? AnnualRainfall { get; set; }
    public required DailyWeather[] Daily { get; set; }
    public required double[] RainLast20 { get; set; }
    public required List<string> Warnings { get; set; }
    public required string Source { get; set; }
    public DroughtInfo? Info { get; set; }
}

public static partial class WeatherSources
{
    const double H = 3.6e6;
    const double Day = 86.4e6;

    /// <summary>Data set ids the weather loaders report under.</summary>
    public const string WeatherTag = "weather";
    public const string UpperAirTag = "upper-air";
    public const string DroughtTag = "drought-history";

    static TraceOptions? TraceFor(WeatherContext ctx, string tag, string? note = null) =>
        ctx.Ledger != null ? new TraceOptions { Tag = tag, Ledger = ctx.Ledger, Note = note } : null;

    static string Inv(int v) => v.ToString(CultureInfo.InvariantCulture);

    // ---- Cached, rate-limit-aware Open-Meteo GET

    public static string OmCacheKey(string url) => $"openmeteo/{url}";

    [GeneratedRegex("daily api request limit|try again tomorrow", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DailyLimit();

    static async Task<CacheRecord<JsonElement>?> Stored(IKV kv, string key)
    {
        try
        {
            CacheRecord<JsonElement>? rec = await kv.Get<CacheRecord<JsonElement>>(key);
            return rec == null || rec.V.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? null : rec;
        }
        catch (Exception e) when (e is not (OperationCanceledException or NotImplementedException))
        {
            return null;
        }
    }

    static (string Host, string Path) EndpointOf(string url) => Data.Ledger.EndpointOf(url);

    static void TraceCacheRead(TraceOptions? trace, (string Host, string Path) at, double bytes, TraceReadExtra? extra = null) =>
        Data.Ledger.TraceRead(trace, LedgerSource.Cache, new LedgerWhere { Host = at.Host, Path = at.Path }, bytes, extra);

    /// <summary>
    /// An Open-Meteo document through the cache: network first with the back-off after HTTP 429 (online), cache only
    /// (offline). Throws <see cref="OfflineError"/> offline with nothing stored.
    /// </summary>
    public static async Task<OmResponse> OmFetch(string url, WeatherContext ctx, (string Tag, string? Note)? trace = null)
    {
        IKV kv = ctx.Kv ?? Data.Cache.OpenCache();
        string key = OmCacheKey(url);
        TraceOptions? tr = ctx.Ledger != null && trace is { } given ? new TraceOptions { Tag = given.Tag, Ledger = ctx.Ledger, Note = given.Note } : null;
        if (!ctx.Online)
        {
            double t0 = ctx.Ledger != null ? ctx.Ledger.Now() : 0;
            CacheRecord<JsonElement>? rec = await Stored(kv, key);
            if (rec == null) throw new OfflineError($"offline: not cached: {url}");
            TraceCacheRead(tr, EndpointOf(url), rec.N ?? Data.Cache.ApproxBytes(rec.V), new TraceReadExtra { CachedAt = rec.T, At = t0, DurationMs = ctx.Ledger != null ? ctx.Ledger.Now() - t0 : 0 });
            return new OmResponse { Data = rec.V, From = CacheOrigin.Cache, FetchedAt = rec.T };
        }
        async Task<JsonElement> Fetcher(string u, RequestOptions opts)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    JsonElement j = await Http.FetchJson<JsonElement>(u, opts);
                    if (j.ValueKind == JsonValueKind.Object && j.TryGetProperty("error", out JsonElement error) && error.ValueKind is not (JsonValueKind.False or JsonValueKind.Null))
                    {
                        string reason = j.TryGetProperty("reason", out JsonElement r) && r.ValueKind == JsonValueKind.String ? r.GetString()! : "error";
                        throw new InvalidOperationException($"Open-Meteo: {reason}");
                    }
                    return j;
                }
                catch (HttpError e) when (e.Status == 429 && !DailyLimit().IsMatch(e.Message) && attempt < ScenarioParams.RateLimitRetries && !ctx.Signal.IsCancellationRequested)
                {
                    // A per-minute limit clears after the back-off; the daily limit does not.
                    double wait = ctx.RateLimitBackoffMs ?? ScenarioParams.RateLimitBackoffMs;
                    ctx.OnStatus?.Invoke(Messages.RateLimited(FsConv.Round(wait / 1000)));
                    await Task.Delay(TimeSpan.FromMilliseconds(wait), ctx.Signal);
                }
            }
        }
        var options = new CachedFetchOptions { Kv = kv, Signal = ctx.Signal, Policy = CachePolicy.NetworkFirst };
        Data.Ledger.TraceFields(tr, options);
        CachedResult<JsonElement> result = await Data.Cache.CachedFetch<JsonElement>(url, key, Fetcher, options, CachePolicy.NetworkFirst);
        return new OmResponse { Data = result.Data, From = result.From, FetchedAt = result.FetchedAt };
    }

    // ---- Live modes

    static string UtcDate(double ms) => Js.IsoDay(ms);

    /// <summary>Surface variables asked with the pressure-level fallbacks, so the parser's checks pass.</summary>
    static readonly string[] RequiredVars = ["temperature_2m", "relative_humidity_2m", "wind_speed_10m", "wind_direction_10m"];

    /// <summary>past_days needed for the forecast API to reach back to t0 − 7 days.</summary>
    public static double ForecastPastDaysFor(double t0, double now)
    {
        double sinceUtcMidnight = now - Math.Floor(now / Day) * Day;
        return ScenarioParams.ForecastPastDays + Math.Max(0, Math.Ceiling((now - t0 - sinceUtcMidnight) / Day));
    }

    /// <summary>The requests of a live mode.</summary>
    public static LivePlan LivePlan(LatLon loc, double t0, double durationS, double now, bool isPast)
    {
        double end = t0 + durationS * 1000;
        double needPast = ForecastPastDaysFor(t0, now);
        bool recent = needPast <= ScenarioParams.MaxPastDays;
        string[] levelVars = [.. RequiredVars, .. OpenMeteo.OmLevelVars];
        if (!isPast || recent)
        {
            double pastDays = Math.Min(ScenarioParams.MaxPastDays, needPast);
            double forecastDays = Math.Min(ScenarioParams.MaxForecastDays, Math.Max(isPast ? 1 : ScenarioParams.ForecastDays, Math.Ceiling((end - now) / Day) + 1));
            return new LivePlan
            {
                Kind = "forecast",
                Surface = [.. OpenMeteo.SurfaceModels.Select(m => new PlanRequest(m, OpenMeteo.ForecastUrl(loc, new ForecastUrlOptions { Model = m, PastDays = pastDays, ForecastDays = forecastDays })))],
                Levels = [.. OpenMeteo.LevelModels.Select(m => new PlanRequest(m, OpenMeteo.ForecastUrl(loc, new ForecastUrlOptions { Model = m, PastDays = pastDays, ForecastDays = forecastDays, Vars = levelVars })))],
                Label = "forecast",
            };
        }
        string startDate = UtcDate(t0 - ScenarioParams.SpinupHours * H);
        string endDate = UtcDate(end + Day);
        if (t0 >= ScenarioParams.HistoricalForecastFromMs)
        {
            return new LivePlan
            {
                Kind = "historical",
                // ERA5 (no upper air) is the last resort when the historical-forecast archive has no usable data.
                Surface =
                [
                    new PlanRequest("ecmwf_ifs", OpenMeteo.HistoricalForecastUrl(loc, startDate, endDate, "ecmwf_ifs")),
                    new PlanRequest("best_match", OpenMeteo.HistoricalForecastUrl(loc, startDate, endDate, "best_match")),
                    new PlanRequest("era5", OpenMeteo.ArchiveHourlyUrl(loc, startDate, endDate), "ERA5 reanalysis"),
                ],
                Levels = [.. OpenMeteo.LevelModels.Select(m => new PlanRequest(m, OpenMeteo.HistoricalForecastUrl(loc, startDate, endDate, m, levelVars)))],
                Label = "historical forecast",
            };
        }
        return new LivePlan { Kind = "historical", Surface = [new PlanRequest("era5", OpenMeteo.ArchiveHourlyUrl(loc, startDate, endDate))], Levels = [], Label = "ERA5 reanalysis" };
    }

    static WeatherSourceKind SourceKind(string liveKind) => liveKind == "forecast" ? WeatherSourceKind.Forecast : WeatherSourceKind.Historical;

    /// <summary>Parses and checks one answer for the window; null when unusable.</summary>
    static (WeatherSeries Series, int Present, int Levels)? Usable(JsonElement json, string kind, string source, double from, double to)
    {
        try
        {
            ParseHourlyResult p = OpenMeteo.ParseOpenMeteoHourly(json, new ParseHourlyOptions { Kind = SourceKind(kind), Source = source });
            if (p.MissingRequired.Count > 0) return null;
            if (!Weather.SeriesCovers(p.Series, from, to)) return null;
            return (p.Series, p.Present.Count, p.Levels);
        }
        catch (Exception e) when (e is not NotImplementedException)
        {
            return null;
        }
    }

    sealed record StoredLevels(WeatherSeries Series, int Levels, string Url, double Bytes, double FetchedAt, string? Model);

    sealed record Candidate(WeatherSeries Series, double FetchedAt, int Present, int Levels, int Surface, string Url, double Bytes, string? Model);

    sealed class StoredWeatherResult
    {
        public required WeatherSeries Series { get; init; }
        public required double FetchedAt { get; init; }
        public required WeatherOrigin Origin { get; init; }
        public required int Present { get; init; }
        public required int Levels { get; init; }
        public string? PackName { get; init; }
        public string? Url { get; init; }
        public string? Model { get; init; }
        public StoredLevels? LevelsFrom { get; init; }
    }

    [GeneratedRegex("[?&]models=([a-z0-9_]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ModelParameter();

    /// <summary>A stored hourly answer covering [from, to] at the place: the cache first, then an area pack.</summary>
    static async Task<StoredWeatherResult?> StoredWeather(LatLon loc, double from, double to, WeatherContext ctx)
    {
        IKV kv = ctx.Kv ?? Data.Cache.OpenCache();
        string tag = $"latitude={Js.Fixed(loc.Lat, 3)}&longitude={Js.Fixed(loc.Lon, 3)}";
        Candidate? best = null;
        Candidate? bestLevels = null;
        try
        {
            foreach (string key in await kv.Keys("openmeteo/"))
            {
                if (!key.Contains(tag, StringComparison.Ordinal) || !key.Contains("&hourly=", StringComparison.Ordinal)) continue;
                CacheRecord<JsonElement>? rec = await kv.Get<CacheRecord<JsonElement>>(key);
                if (rec == null) continue;
                string url = !string.IsNullOrEmpty(rec.Url) ? rec.Url : key["openmeteo/".Length..];
                Match match = ModelParameter().Match(url);
                string? model = match.Success ? match.Groups[1].Value : null;
                string kind = key.Contains("historical", StringComparison.Ordinal) || key.Contains("archive", StringComparison.Ordinal) ? "historical" : "forecast";
                var u = Usable(rec.V, kind, $"Open-Meteo{(model != null ? $" {model}" : "")} (stored {Js.Iso(rec.T)[..16]}Z)", from, to);
                if (u is not { } found) continue;
                // A stored full forecast wins over the pressure-level request, which has only the required variables.
                var c = new Candidate(found.Series, rec.T, found.Present, found.Levels, Math.Max(0, found.Present - found.Levels * 5), url, rec.N ?? Data.Cache.ApproxBytes(rec.V), model);
                if (best == null || c.Surface > best.Surface || (c.Surface == best.Surface && c.FetchedAt > best.FetchedAt)) best = c;
                if (c.Levels > 0 && (bestLevels == null || c.Levels > bestLevels.Levels || (c.Levels == bestLevels.Levels && c.FetchedAt > bestLevels.FetchedAt))) bestLevels = c;
            }
        }
        catch (Exception e) when (e is not (OperationCanceledException or NotImplementedException))
        {
            // No cache.
        }
        if (best != null)
        {
            TraceOptions? tr = TraceFor(ctx, WeatherTag, "stored copy");
            TraceCacheRead(tr, EndpointOf(best.Url), best.Bytes, new TraceReadExtra { CachedAt = best.FetchedAt });
            // Offline, the pressure levels of a stored profile answer stand in for the level fallback.
            StoredLevels? levelsFrom = best.Levels == 0 && bestLevels != null && bestLevels != best
                ? new StoredLevels(bestLevels.Series, bestLevels.Levels, bestLevels.Url, bestLevels.Bytes, bestLevels.FetchedAt, bestLevels.Model)
                : null;
            return new StoredWeatherResult { Series = best.Series, FetchedAt = best.FetchedAt, Origin = WeatherOrigin.Cache, Present = best.Present, Levels = best.Levels, Url = best.Url, Model = best.Model, LevelsFrom = levelsFrom };
        }
        try
        {
            // Weather is point data: a pack whose square holds the centre will do.
            foreach (AreaPackMeta m in await Data.Cache.FindAreaPacks(ctx.Centre, 0, kv))
            {
                if (!m.ItemNames.Contains("weather")) continue;
                JsonElement w = await Data.Cache.LoadAreaPackItem<JsonElement>(m.Id, "weather", kv, TraceFor(ctx, WeatherTag, "area pack"));
                if (w.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) continue;
                var u = Usable(w, "forecast", $"Open-Meteo forecast (area pack '{m.Name}')", from, to);
                if (u is { } found) return new StoredWeatherResult { Series = found.Series, FetchedAt = m.CreatedAt, Origin = WeatherOrigin.Pack, Present = found.Present, Levels = found.Levels, PackName = m.Name };
            }
        }
        catch (Exception e) when (e is not (OperationCanceledException or NotImplementedException))
        {
            // No packs.
        }
        return null;
    }

    static WeatherOrigin OriginOf(CacheOrigin from) => from == CacheOrigin.Network ? WeatherOrigin.Network : from == CacheOrigin.Cache ? WeatherOrigin.Cache : WeatherOrigin.Stale;

    static async Task<ResolvedWeather?> LiveWeather(double t0, bool isPast, WeatherContext ctx, string mode)
    {
        LatLon loc = ctx.Centre;
        LivePlan plan = LivePlan(loc, t0, ctx.Duration, ctx.Now, isPast);
        var warnings = new List<string>();
        double from = t0 - ScenarioParams.MinCachedSpinupHours * H;
        double to = t0 + ctx.Duration * 1000;
        // An accepted answer holds at least min(duration, 1 h) after t0; a stored one also needs the 24 h spin-up.
        double minTo = t0 + Math.Min(ctx.Duration * 1000, ScenarioParams.MinWeatherAfterStartH * H);
        WeatherSeries? series = null;
        var origin = WeatherOrigin.Network;
        double fetchedAt = ctx.Now;
        string? model = null;
        (string Host, string Path)? api = null;
        int present = 0;
        int levels = 0;
        string? packName = null;
        var tried = new List<string>();
        if (ctx.Online)
        {
            for (int i = 0; i < plan.Surface.Length && series == null; i++)
            {
                (string m, string url, string? label) = plan.Surface[i];
                tried.Add(m);
                try
                {
                    OmResponse r = await OmFetch(url, ctx, (WeatherTag, $"model {m}, {label ?? plan.Label}"));
                    // A fresh answer only has to start by t0; stored ones need 24 h.
                    var u = Usable(r.Data, plan.Kind, $"Open-Meteo {m} {label ?? plan.Label}", r.From == CacheOrigin.Network ? t0 : from, minTo);
                    if (u is { } found)
                    {
                        series = found.Series;
                        present = found.Present;
                        levels = found.Levels;
                        origin = OriginOf(r.From);
                        fetchedAt = r.FetchedAt;
                        model = m;
                        api = EndpointOf(url);
                        if (i > 0) warnings.Add(Messages.WeatherModelFallback(m));
                    }
                }
                catch (Exception e) when (!ctx.Signal.IsCancellationRequested && e is not NotImplementedException)
                {
                }
            }
        }
        StoredLevels? storedLevels = null;
        if (series == null)
        {
            StoredWeatherResult? st = await StoredWeather(loc, from, minTo, ctx);
            if (st != null)
            {
                series = st.Series;
                origin = st.Origin;
                fetchedAt = st.FetchedAt;
                present = st.Present;
                levels = st.Levels;
                if (st.Url != null) api = EndpointOf(st.Url);
                if (st.PackName != null) packName = st.PackName;
                if (st.Model != null) model = st.Model;
                storedLevels = st.LevelsFrom;
            }
        }
        if (series == null) return null;
        if (origin != WeatherOrigin.Network) warnings.Add(Messages.StaleWeather(Math.Max(0, (ctx.Now - fetchedAt) / H)));
        bool sameResponse = series.UpperAirSource == Fs.Solver.Core.UpperAirSource.Model;
        string? levelModel = null;
        // Pressure levels: asked again from the profile models when the surface model had none.
        if (series.UpperAirSource != Fs.Solver.Core.UpperAirSource.Model && ctx.Online)
        {
            foreach (PlanRequest request in plan.Levels)
            {
                try
                {
                    OmResponse r = await OmFetch(request.Url, ctx, (UpperAirTag, $"pressure levels, model {request.Model}"));
                    ParseHourlyResult lv = OpenMeteo.ParseOpenMeteoHourly(r.Data, new ParseHourlyOptions { Kind = SourceKind(plan.Kind) });
                    if (lv.Levels >= ScenarioParams.MinPressureLevels && OpenMeteo.MergePressureLevels(series, lv.Series) > 0)
                    {
                        warnings.Add(Messages.PressureLevelFallback(request.Model));
                        levelModel = request.Model;
                        levels = lv.Levels;
                        break;
                    }
                }
                catch (Exception e) when (!ctx.Signal.IsCancellationRequested && e is not NotImplementedException)
                {
                }
            }
        }
        // Offline: the levels of a stored profile answer.
        if (series.UpperAirSource != Fs.Solver.Core.UpperAirSource.Model && storedLevels != null && OpenMeteo.MergePressureLevels(series, storedLevels.Series) > 0)
        {
            TraceCacheRead(TraceFor(ctx, UpperAirTag, "pressure levels, stored copy"), EndpointOf(storedLevels.Url), storedLevels.Bytes, new TraceReadExtra { CachedAt = storedLevels.FetchedAt });
            levelModel = storedLevels.Model ?? "a stored profile";
            levels = storedLevels.Levels;
            warnings.Add(Messages.PressureLevelFallback(levelModel));
        }
        if (series.UpperAirSource != Fs.Solver.Core.UpperAirSource.Model) warnings.Add(Messages.SyntheticUpperAir);
        WeatherSeries untrimmed = series;
        var span = Weather.SeriesSpan(series);
        WeatherSeries trimmed = Weather.TrimSeries(series, t0 - ScenarioParams.SpinupHours * H, to + ScenarioParams.TailHours * H);
        double before = (t0 - span.Start) / H;
        if (before < ScenarioParams.SpinupHours - 1) warnings.Add(Messages.ShortSpinup(before));
        var detail = new WeatherDetail
        {
            Mode = mode,
            LiveKind = plan.Kind,
            Model = model,
            Api = api,
            TriedModels = tried,
            FetchedAt = fetchedAt,
            Stored = origin != WeatherOrigin.Network,
            PackName = packName,
            VariablesPresent = present,
            VariablesRequested = plan.Kind == "historical" && plan.Surface.Length == 1 && plan.Surface[0].Model == "era5" ? OpenMeteo.OmEra5Vars.Count : OpenMeteo.OmHourlyVars.Count,
            UpperAir = new UpperAirDetail { Source = series.UpperAirSource ?? Fs.Solver.Core.UpperAirSource.Synthetic, Levels = levels, Model = levelModel, SameResponse = sameResponse },
        };
        return new ResolvedWeather { Series = trimmed, T0 = t0, MaxDuration = Math.Max(0, (span.End - t0) / 1000), Warnings = warnings, Edits = [], Origin = origin, Untrimmed = untrimmed, Detail = detail };
    }

    // ---- Mode dispatch

    static double Round10Min(double ms) => Math.Floor(ms / 600_000) * 600_000;

    /// <summary>Belt-kit readings as stamps of a typed series.</summary>
    static WeatherHour[] BeltKitHours(IReadOnlyList<BeltKitReading> readings) =>
    [
        .. readings.OrderBy(r => r.Time).Select(r => new WeatherHour
        {
            Time = r.Time,
            Temperature = r.Temperature,
            RelativeHumidity = r.RelativeHumidity,
            DewPoint = r.DewPoint,
            WindSpeed10 = r.WindSpeed10,
            WindDir10 = r.WindDir10,
            CloudCover = r.CloudCover,
        }),
    ];

    static int LevelCount(WeatherSeries s) => s.Hours.Length > 0 ? s.Hours[0].PressureLevels?.Length ?? 0 : 0;

    static ResolvedWeather PresetWeather(string id, double t0, WeatherContext ctx, string mode = "preset")
    {
        WeatherPreset preset = (Presets.IsPresetId(id) ? Presets.WeatherPresets[id] : null) ?? throw new InvalidOperationException($"Unknown weather preset '{id}'");
        double? rain = ScenarioParams.DemoAnnualRainfall(ctx.SiteId);
        WeatherSeries series = preset.Build(t0, Math.Ceiling(ctx.Duration / 3600) + 1, new PresetSite
        {
            Location = ctx.Centre.Copy(),
            SourceElevation = ctx.MedianElevation,
            AnnualRainfall = rain,
        });
        var detail = new WeatherDetail
        {
            Mode = mode,
            FetchedAt = ctx.Now,
            Stored = false,
            PresetId = id,
            PresetName = preset.Name,
            UpperAir = new UpperAirDetail { Source = series.UpperAirSource ?? Fs.Solver.Core.UpperAirSource.Preset, Levels = LevelCount(series), SameResponse = false },
        };
        return new ResolvedWeather { Series = series, T0 = t0, MaxDuration = double.PositiveInfinity, Warnings = [], Edits = [], Origin = WeatherOrigin.Generated, Detail = detail };
    }

    /// <summary>
    /// The weather of a request mode. A network problem never throws while a preset fallback is set: the preset is used
    /// with a warning.
    /// </summary>
    public static async Task<ResolvedWeather> ResolveWeather(WeatherMode mode, WeatherContext ctx)
    {
        switch (mode)
        {
            case WeatherMode.Preset p:
            {
                double t0 = double.IsFinite(p.Start) ? p.Start : Round10Min(ctx.Now);
                return PresetWeather(p.PresetId, t0, ctx);
            }
            case WeatherMode.Replay r:
            {
                LoadedReplay rp = await Replays.LoadReplay(r.ReplayId, ctx.Signal, TraceFor(ctx, WeatherTag, "replay hourly file"), TraceFor(ctx, DroughtTag, "replay daily file"));
                var warnings = new List<string>();
                double t0 = rp.DefaultStart;
                if (r.Start is { } start && double.IsFinite(start))
                {
                    var c = Replays.ClampReplayStart(rp.Series, start);
                    t0 = c.Start;
                    if (c.Moved) warnings.Add(Messages.ReplayStartClamped);
                }
                warnings.Add(Messages.SyntheticUpperAir);
                var span = Weather.SeriesSpan(rp.Series);
                var detail = new WeatherDetail
                {
                    Mode = "replay",
                    LiveKind = "historical",
                    Model = rp.Info.Model,
                    FetchedAt = ctx.Now,
                    Stored = false,
                    Replay = rp.Info,
                    ReplayFiles = rp.Files,
                    UpperAir = new UpperAirDetail { Source = Fs.Solver.Core.UpperAirSource.Synthetic, Levels = 0, SameResponse = false },
                };
                return new ResolvedWeather { Series = rp.Series, T0 = t0, MaxDuration = (span.End - t0) / 1000, Warnings = warnings, Edits = [], Origin = WeatherOrigin.Bundled, Daily = rp.Daily, Replay = rp.Info, Detail = detail };
            }
            case WeatherMode.Manual m:
            {
                // Belt-kit readings given with a typed run are its readings; the series then only gives drought,
                // annual rainfall and the night template.
                WeatherHour[]? kitHours = ctx.BeltKit is { Count: > 0 } ? BeltKitHours(ctx.BeltKit) : null;
                WeatherHour[] hs = kitHours ?? [.. m.Series.Hours.OrderBy(h => h.Time)];
                if (hs.Length == 0) throw new InvalidOperationException("Manual weather: no readings");
                double t0 = m.Start ?? (kitHours != null ? hs[0].Time : hs.FirstOrDefault(h => h.Time >= hs[0].Time + H)?.Time ?? hs[0].Time);
                WeatherSeries input = m.Series.Copy();
                if (kitHours != null)
                {
                    input.Kind = WeatherSourceKind.BeltKit;
                    input.Source = "Belt weather kit readings";
                    input.Hours = kitHours;
                    if (ctx.BeltKit![0].Elevation is { } elevation) input.SourceElevation = elevation;
                }
                if (input.Kbdi == null && m.Kbdi != null) input.Kbdi = m.Kbdi;
                var normalised = global::Fs.Scenario.BeltKit.NormaliseManualSeries(input, t0 - ScenarioParams.MinCachedSpinupHours * H, t0 + ctx.Duration * 1000 + H, ctx.CentreElevation, m.CloudCover);
                // No upper air in a typed run: synthetic profile.
                var detail = new WeatherDetail
                {
                    Mode = "manual",
                    FetchedAt = ctx.Now,
                    Stored = false,
                    UpperAir = new UpperAirDetail { Source = Fs.Solver.Core.UpperAirSource.Synthetic, Levels = 0, SameResponse = false },
                };
                return new ResolvedWeather { Series = normalised.Series, T0 = t0, MaxDuration = double.PositiveInfinity, Warnings = [.. normalised.Warnings, Messages.SyntheticUpperAir], Edits = [], Origin = WeatherOrigin.Manual, Detail = detail };
            }
            case WeatherMode.Now:
            case WeatherMode.Forecast:
            case WeatherMode.Past:
            {
                double t0 = mode switch
                {
                    WeatherMode.Forecast f => f.Start,
                    WeatherMode.Past past => past.Start,
                    _ => Round10Min(ctx.Now),
                };
                ResolvedWeather? live = await LiveWeather(t0, mode is WeatherMode.Past, ctx, mode.Kind);
                if (live != null)
                {
                    if (ctx.BeltKit is { Count: > 0 } && mode is not WeatherMode.Past)
                    {
                        var b = global::Fs.Scenario.BeltKit.ApplyBeltKitToForecast(live.Series, ctx.BeltKit, ctx.Centre, t0, ctx.CentreElevation, ctx.Relief);
                        live.Series = b.Series;
                        live.Edits.AddRange(b.Edits);
                        live.Warnings.AddRange(b.Warnings);
                    }
                    return live;
                }
                string? fb = ScenarioParams.OfflineWeatherFallbackPreset;
                if (string.IsNullOrEmpty(fb)) throw new OfflineError(Messages.OfflineWeather);
                ResolvedWeather fallback = PresetWeather(fb, t0, ctx, mode.Kind);
                fallback.Origin = WeatherOrigin.Fallback;
                fallback.Detail.FallbackReason = ctx.Online ? "The weather service gave no usable forecast for this time and nothing was stored." : "Offline, and no stored weather covers this time.";
                string fbName = Presets.WeatherPresets.TryGetValue(fb, out WeatherPreset? preset) ? preset.Name : fb;
                fallback.Warnings.Add(ctx.Online ? Messages.WeatherUnavailableFallback(fbName) : Messages.OfflineWeatherFallback(fbName));
                return fallback;
            }
            default:
                throw new InvalidOperationException($"Unknown weather mode '{mode.Kind}'");
        }
    }

    // ---- Daily history, annual rainfall and drought

    [GeneratedRegex("daily api request limit|try again tomorrow", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DailyLimitAgain();

    /// <summary>Plain words for why an Open-Meteo request failed.</summary>
    public static string OmFailure(Exception? e)
    {
        if (e is OfflineError) return "offline, and no stored copy for these dates";
        if (e is HttpError h)
        {
            if (h.Status == 429) return DailyLimit().IsMatch(h.Message) ? "the weather service's daily request limit was reached (HTTP 429)" : "the weather service was busy (HTTP 429, rate limit)";
            if (h.Kind == HttpErrorKind.Timeout) return "the weather service did not answer in time";
            if (h.Kind == HttpErrorKind.Network) return "no connection to the weather service";
            if (h.Status != 0) return $"the weather service answered HTTP {Inv(h.Status)}";
        }
        return "the weather service could not be reached";
    }

    /// <summary>
    /// 365 local days ending the day before t0: the ERA5 archive up to its last date, then local-day sums of the hourly
    /// forecast up to yesterday. Missing days are assumed dry.
    /// </summary>
    public static async Task<DailyHistory> DailyHistory(LatLon loc, double t0, WeatherContext ctx, WeatherSeries? hourly = null)
    {
        const string tz = ScenarioParams.Timezone;
        string today = Time.CivilDate(t0, tz);
        string end = Time.AddDaysIso(today, -1);
        string start = Time.AddDaysIso(today, -ScenarioParams.HistoryDays);
        var warnings = new List<string>();
        DailyWeather[] archive = [];
        string source = "none";
        bool stored = false;
        double? fetchedAt = null;
        string? packName = null;
        string? failure = null;
        bool InRange(DailyWeather d) => string.CompareOrdinal(d.Date, start) >= 0 && string.CompareOrdinal(d.Date, end) <= 0;
        try
        {
            OmResponse r = await OmFetch(OpenMeteo.ArchiveDailyUrl(loc, start, end), ctx, (DroughtTag, "daily rain and temperature, 365 days"));
            archive = [.. OpenMeteo.ParseOpenMeteoDaily(r.Data).Where(InRange)];
            source = $"Open-Meteo historical weather archive (daily{(r.From != CacheOrigin.Network ? ", stored" : "")})";
            stored = r.From != CacheOrigin.Network;
            fetchedAt = r.FetchedAt;
        }
        catch (Exception e) when (!ctx.Signal.IsCancellationRequested && e is not NotImplementedException)
        {
            failure = OmFailure(e);
        }
        if (archive.Length == 0)
        {
            var pk = await PackDailyItem(ctx);
            if (pk is { } pack)
            {
                archive = [.. pack.Daily.Daily!.Where(InRange)];
                if (archive.Length > 0)
                {
                    source = $"daily history (area pack '{pack.Pack}')";
                    stored = true;
                    packName = pack.Pack;
                    fetchedAt = pack.Daily.FetchedAt;
                }
            }
        }
        int archiveDays = archive.Length;
        var byDate = new Dictionary<string, DailyWeather>(StringComparer.Ordinal);
        foreach (DailyWeather d in archive) byDate[d.Date] = d;
        string? lastArchive = archive.Length > 0 ? archive[^1].Date : null;
        // Gap-fill after the archive's last date from the hourly data.
        int filled = 0;
        if (hourly != null)
        {
            foreach (DailyWeather d in OpenMeteo.DailyFromHourly(hourly, tz))
            {
                if (!InRange(d)) continue;
                if (!string.IsNullOrEmpty(lastArchive) && string.CompareOrdinal(d.Date, lastArchive) <= 0) continue;
                if (byDate.TryAdd(d.Date, d)) filled++;
            }
        }
        if (byDate.Count == 0)
            return new DailyHistory { Daily = [], Source = "none", Warnings = warnings, ArchiveDays = archiveDays, GapFilledDays = 0, DefaultedDays = 0, Stored = stored, Failure = archive.Length == 0 ? failure : null };
        if (filled > 0)
        {
            warnings.Add(Messages.DailyGapFilled(filled));
            source = source == "none" ? "forecast hourly (local-day aggregates)" : $"{source} + forecast hourly (gap-fill)";
        }
        // The consecutive range from the first known day to yesterday, missing days dry.
        List<string> dates = [.. byDate.Keys];
        dates.Sort(StringComparer.Ordinal);
        string first = archive.Length > 0 ? start : dates[0];
        double n = Time.DaysBetweenIso(first, end) + 1;
        var daily = new List<DailyWeather>();
        int missing = 0;
        double lastT = byDate[dates[0]].TMax;
        for (int i = 0; i < n; i++)
        {
            string date = Time.AddDaysIso(first, i);
            if (byDate.TryGetValue(date, out DailyWeather? d))
            {
                daily.Add(d);
                lastT = d.TMax;
            }
            else if (string.CompareOrdinal(date, dates[0]) >= 0)
            {
                daily.Add(new DailyWeather { Date = date, Rain = 0, TMax = lastT });
                missing++;
            }
        }
        if (missing > 0) warnings.Add(Messages.DailyGapDefaulted(missing));
        if (daily.Count < ScenarioParams.HistoryDays) warnings.Add(Messages.KbdiShortHistory(daily.Count));
        return new DailyHistory
        {
            Daily = [.. daily],
            Source = source,
            Warnings = warnings,
            ArchiveDays = archiveDays,
            GapFilledDays = filled,
            DefaultedDays = missing,
            Stored = stored,
            FetchedAt = fetchedAt,
            PackName = packName,
            Failure = archive.Length == 0 ? failure : null,
        };
    }

    /// <summary>The <c>daily</c> item of an area pack holding the centre.</summary>
    static async Task<(PackDaily Daily, string Pack)?> PackDailyItem(WeatherContext ctx)
    {
        try
        {
            foreach (AreaPackMeta m in await Data.Cache.FindAreaPacks(ctx.Centre, 0, ctx.Kv))
            {
                if (!m.ItemNames.Contains("daily")) continue;
                PackDaily? d = await Data.Cache.LoadAreaPackItem<PackDaily>(m.Id, "daily", ctx.Kv, TraceFor(ctx, DroughtTag, "area pack"));
                if (d?.Daily != null) return (d, m.Name);
            }
        }
        catch (Exception e) when (e is not (OperationCanceledException or NotImplementedException))
        {
            // No packs.
        }
        return null;
    }

    /// <summary>Annual rainfall (mm): stored 10-year archive mean, archive, area pack, demo table, else nothing.</summary>
    public static async Task<AnnualRain> AnnualRainfall(LatLon loc, string? siteId, double t0, WeatherContext ctx)
    {
        IKV kv = ctx.Kv ?? Data.Cache.OpenCache();
        const double q = ScenarioParams.AnnualRainfallKeyDeg;
        string key = $"annualRainfall/{Js.Fixed(FsConv.Round(loc.Lat / q) * q, 2)},{Js.Fixed(FsConv.Round(loc.Lon / q) * q, 2)}";
        double? cached = null;
        try { cached = await kv.Get<double?>(key); }
        catch (Exception e) when (e is not (OperationCanceledException or NotImplementedException)) { }
        if (cached is > 0)
        {
            TraceCacheRead(TraceFor(ctx, DroughtTag, "annual rainfall, stored"), ("cache", "/annualRainfall"), 8);
            return new AnnualRain { Mm = cached, Source = "Open-Meteo archive 10-year mean (stored)", Kind = AnnualRainfallKind.Era510YStored };
        }
        if (ctx.Online)
        {
            int y = int.Parse(Time.CivilDate(t0).AsSpan(0, 4), NumberStyles.Integer, CultureInfo.InvariantCulture);
            string years = Inv(ScenarioParams.AnnualRainfallYears);
            try
            {
                OmResponse r = await OmFetch(OpenMeteo.ArchiveDailyUrl(loc, $"{Inv(y - ScenarioParams.AnnualRainfallYears)}-01-01", $"{Inv(y - 1)}-12-31"), ctx, (DroughtTag, $"annual rainfall, {years}-year mean"));
                double mm = OpenMeteo.AnnualRainfallFromDaily(OpenMeteo.ParseOpenMeteoDaily(r.Data));
                if (double.IsFinite(mm) && mm > 0)
                {
                    try { await kv.Put(key, mm); }
                    catch (Exception e) when (e is not (OperationCanceledException or NotImplementedException)) { }
                    return new AnnualRain { Mm = mm, Source = $"Open-Meteo archive {years}-year mean", Kind = AnnualRainfallKind.Era510Y };
                }
            }
            catch (Exception e) when (!ctx.Signal.IsCancellationRequested && e is not NotImplementedException)
            {
            }
        }
        var pk = await PackDailyItem(ctx);
        if (pk is { Daily.AnnualRainfall: > 0 } pack)
            return new AnnualRain { Mm = pack.Daily.AnnualRainfall, Source = $"area pack '{pack.Pack}'", Kind = AnnualRainfallKind.AreaPack, PackName = pack.Pack };
        double? table = ScenarioParams.DemoAnnualRainfall(siteId);
        if (table != null) return new AnnualRain { Mm = table, Source = "demo-site table", Kind = AnnualRainfallKind.DemoTable };
        return new AnnualRain { Source = "estimated", Kind = AnnualRainfallKind.Estimated };
    }

    /// <summary>Rain (mm) of the local day of t0 before t0.</summary>
    public static double RainTodayBefore(WeatherSeries series, double t0)
    {
        string d = Time.CivilDate(t0);
        int[] p = [.. d.Split('-').Select(s => int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture))];
        return Weather.RainBetween(series, Time.CivilToUtc(p[0], p[1], p[2], 0, 0, 0), t0);
    }

    static double[] Last20(IReadOnlyList<DailyWeather> daily)
    {
        var last = daily.Skip(Math.Max(0, daily.Count - 20)).Select(d => d.Rain).ToList();
        while (last.Count < 20) last.Insert(0, 0);
        return [.. last];
    }

    /// <summary>KBDI and drought factor from a daily history, with the rain of today before t0.</summary>
    public static DroughtResult DroughtFromDaily(DailyWeather[] daily, double? annualRainfallMm, double rainTodayMm)
    {
        var warnings = new List<string>();
        if (daily.Length == 0)
        {
            warnings.Add(Messages.DroughtDefaults);
            return new DroughtResult { Kbdi = ScenarioParams.DefaultKbdi, Df = ScenarioParams.DefaultDf, Daily = [], RainLast20 = new double[20], Warnings = warnings, Source = "defaults", AnnualRainfall = annualRainfallMm };
        }
        double r = annualRainfallMm ?? 0;
        if (!(annualRainfallMm is > 0))
        {
            double tot = 0;
            foreach (DailyWeather d in daily) tot += d.Rain > 0 ? d.Rain : 0;
            r = 1.25 * tot * 365 / Math.Max(365, daily.Length);
            warnings.Add(Messages.AnnualRainfallEstimated(r));
        }
        double[] ks = Drought.KbdiSeries(daily, r);
        double kbdi = ks[^1];
        double[] last20 = Last20(daily);
        double df = Drought.DroughtFactor(kbdi, last20, rainTodayMm > 0 ? rainTodayMm : null);
        return new DroughtResult { Kbdi = kbdi, Df = df, AnnualRainfall = r, Daily = daily, RainLast20 = last20, Warnings = warnings, Source = "daily history" };
    }

    /// <summary>Writes drought results onto a series.</summary>
    public static void ApplyDrought(WeatherSeries series, DroughtResult d)
    {
        series.Kbdi = d.Kbdi;
        series.DroughtFactor = d.Df;
        series.RainLast20 = d.RainLast20;
        if (d.Daily.Length > 0) series.Daily = d.Daily;
        if (d.AnnualRainfall != null) series.AnnualRainfall = d.AnnualRainfall;
    }

    /// <summary>
    /// The drought step: presets and typed runs carry their own values; replays use the bundled file and the demo table;
    /// live modes fetch the archive (with the forecast gap-fill) and the annual rainfall.
    /// </summary>
    public static async Task<DroughtResult> ResolveDrought(ResolvedWeather w, WeatherContext ctx)
    {
        WeatherSeries s = w.Series;
        if (s.Kind is WeatherSourceKind.Preset or WeatherSourceKind.Manual or WeatherSourceKind.BeltKit)
        {
            var carried = new DroughtResult
            {
                Kbdi = s.Kbdi ?? ScenarioParams.DefaultKbdi,
                Df = s.DroughtFactor ?? ScenarioParams.DefaultDf,
                Daily = s.Daily ?? [],
                RainLast20 = s.RainLast20 ?? new double[20],
                Warnings = [],
                Source = s.Kind == WeatherSourceKind.Preset ? "preset" : s.Kind == WeatherSourceKind.Manual ? "manual" : "belt-kit",
            };
            double? rain = s.AnnualRainfall ?? ScenarioParams.DemoAnnualRainfall(ctx.SiteId);
            if (rain != null) carried.AnnualRainfall = rain;
            carried.Info = new DroughtInfo
            {
                Kind = s.Kind == WeatherSourceKind.Preset ? DroughtInfoKind.Preset : DroughtInfoKind.Manual,
                DailyDays = carried.Daily.Length,
                AnnualRainfallKind = s.AnnualRainfall != null ? Fs.Scenario.AnnualRainfallKind.Carried : rain != null ? Fs.Scenario.AnnualRainfallKind.DemoTable : Fs.Scenario.AnnualRainfallKind.Estimated,
            };
            if (s.Kbdi == null || s.DroughtFactor == null) carried.Warnings.Add(Messages.DroughtDefaults);
            return carried;
        }
        double rainToday = RainTodayBefore(s, w.T0);
        if (w.Daily != null)
        {
            double? rain = ScenarioParams.DemoAnnualRainfall(w.Replay?.Site ?? ctx.SiteId);
            DroughtResult replay = DroughtFromDaily(w.Daily, rain, rainToday);
            if (w.Daily.Length < ScenarioParams.HistoryDays) replay.Warnings.Add(Messages.KbdiShortHistory(w.Daily.Length));
            replay.Source = "bundled replay history";
            replay.Info = new DroughtInfo
            {
                Kind = DroughtInfoKind.Replay,
                DailyDays = w.Daily.Length,
                ArchiveDays = w.Daily.Length,
                AnnualRainfallKind = rain != null ? Fs.Scenario.AnnualRainfallKind.DemoTable : Fs.Scenario.AnnualRainfallKind.Estimated,
                ReplayFile = w.Detail.ReplayFiles?.Daily,
            };
            return replay;
        }
        DailyHistory hist = await DailyHistory(ctx.Centre, w.T0, ctx, w.Untrimmed ?? s);
        AnnualRain annual = await AnnualRainfall(ctx.Centre, ctx.SiteId, w.T0, ctx);
        bool enough = hist.Daily.Length >= ScenarioParams.MinHistoryDays;
        DroughtResult result = DroughtFromDaily(enough ? hist.Daily : [], annual.Mm, rainToday);
        // A short history still gives the moisture spin-up its recent rain.
        if (!enough && hist.Daily.Length > 0)
        {
            result.Daily = hist.Daily;
            result.RainLast20 = Last20(hist.Daily);
        }
        result.Warnings.InsertRange(0, hist.Warnings);
        result.Source = $"{hist.Source}; annual rainfall: {annual.Source}";
        result.Info = new DroughtInfo
        {
            // Too short a history: KBDI and DF are the defaults.
            Kind = enough ? DroughtInfoKind.Live : DroughtInfoKind.Defaults,
            DailyDays = hist.Daily.Length,
            ArchiveDays = hist.ArchiveDays,
            GapFilledDays = hist.GapFilledDays,
            DefaultedDays = hist.DefaultedDays,
            Stored = hist.Stored,
            FetchedAt = hist.FetchedAt,
            PackName = string.IsNullOrEmpty(hist.PackName) ? null : hist.PackName,
            ArchiveFailure = string.IsNullOrEmpty(hist.Failure) ? null : hist.Failure,
            AnnualRainfallKind = annual.Kind,
            AnnualRainfallSource = annual.Source,
        };
        return result;
    }
}
