// src/scenario/datasetRecordsWeather.ts: the data set records of the weather, the upper air and the rainfall history.
using System.Text.RegularExpressions;
using Fs.Scenario.Data;

namespace Fs.Scenario;

public sealed class WeatherInputs
{
    public required DatasetLedger Ledger { get; set; }
    public BundleManifest? Bundle { get; set; }
    public required double Now { get; set; }
    public required LatLon Centre { get; set; }
    public required double ExtentM { get; set; }
    public required bool Online { get; set; }
    public required ResolvedWeather Weather { get; set; }
    public required DroughtResult Drought { get; set; }
    public required WeatherSeries Series { get; set; }
    public required double StartTime { get; set; }
    public required double DurationS { get; set; }
    public required double TerrainMedianElevation { get; set; }
    public required BuildTimings Timings { get; set; }
    public required BuildWarnings Warnings { get; set; }
    /// <summary>A past date was asked for (24 h staleness rule), not a forecast (6 h).</summary>
    public required bool IsPast { get; set; }
}

public sealed class ModelWords
{
    public required string Short { get; set; }
    public required string Long { get; set; }
}

public sealed class PressureLevelHeight
{
    public required double HPa { get; set; }
    public required double HeightM { get; set; }
}

public static partial class DatasetRecordsWeather
{
    static string N(double v) => Js.Str(v);

    /// <summary>Name of the model that answered, worded so that nothing unverifiable is claimed.</summary>
    public static ModelWords ModelWording(string? model) => model switch
    {
        "best_match" => new ModelWords
        {
            Short = "Open-Meteo 'best match'",
            Long = "Open-Meteo's automatic 'best match': the best available model for the location, chosen by Open-Meteo (its documentation says it combines the best suitable weather models). The response does not say which model supplied which hours.",
        },
        "ecmwf_ifs" => new ModelWords { Short = "ECMWF IFS", Long = "The European Centre for Medium-Range Weather Forecasts IFS model (about 9 km), through Open-Meteo." },
        "era5" => new ModelWords { Short = "ERA5 reanalysis", Long = "ERA5, the Copernicus / ECMWF reanalysis (about 25 km): a past-weather reconstruction that blends a model with observations, through Open-Meteo." },
        _ => new ModelWords { Short = "Open-Meteo", Long = "Open-Meteo, which serves forecasts from national weather services." },
    };

    static DatasetEndpoint OmSource() => RecordKit.Endpoint("api.open-meteo.com", "/v1/forecast", "forecast, past_days up to 92");

    const string ArchiveModelNote = "Open-Meteo’s historical weather archive, asked without a model, answers with its default ‘best match’, which combines the ECMWF IFS analysis (9 km, from 2017) with the ERA5 (about 25 km) and ERA5-Land reanalyses; the response does not say which one supplied which days.";
    const string ArchiveServiceNote = "daily rain and temperature, the archive's default 'best match' (IFS HRES, ERA5, ERA5-Land)";

    /// <summary>Share of a shared download taken by the pressure-level variables.</summary>
    public static double UpperAirShare(ResolvedWeather w)
    {
        WeatherDetail d = w.Detail;
        if (!d.UpperAir.SameResponse || d.UpperAir.Source != UpperAirSource.Model || d.VariablesPresent is not { } present || present == 0) return 0;
        double levelVars = d.UpperAir.Levels * 5;
        return Math.Min(0.9, Math.Max(0, levelVars / present));
    }

    [GeneratedRegex("^.*/")]
    private static partial Regex Folders();

    static string FileName(string path) => Folders().Replace(path, "");

    static string? ReplayCapturedOn(BundleManifest? m, string name) =>
        m != null && m.Replays.Files.TryGetValue(name, out BundleFile? f) ? f.CapturedOn : null;

    static DatasetRecord Skeleton(string id, DatasetRole role, DatasetLink provider, DatasetLink licence) => new()
    {
        Id = id, Role = role, Title = "", What = "", Why = "", Provider = provider, Licence = licence, Attribution = "",
        Endpoints = [], SourceServices = [], Format = "", Kind = DatasetKind.Timeseries, Status = DatasetStatus.Used, Origin = DatasetOrigin.None,
        Vintage = new DatasetVintage { RetrievedAt = 0, RetrievedBasis = RetrievedBasis.Unknown }, Coverage = new DatasetCoverage { Fraction = 1 },
        Sizes = new DatasetSizes { TransferredBytes = 0, NetworkBytes = 0, CachedBytes = 0, Requests = 0 }, Stats = [],
        Evidence = new DatasetEvidence { Level = EvidenceLevel.Assumed, Note = "" }, Warnings = [], Limitations = [],
    };

    static DatasetVintage Generated(double now) => new() { RetrievedAt = now, RetrievedBasis = RetrievedBasis.Generated };

    static void Appear(DatasetRecord r, DatasetLink provider, DatasetLink licence, string attribution)
    {
        r.Provider = provider;
        r.Licence = licence;
        r.Attribution = attribution;
    }

    public static DatasetRecord WeatherRecord(WeatherInputs i)
    {
        ResolvedWeather w = i.Weather;
        WeatherSeries series = i.Series;
        DatasetLedger ledger = i.Ledger;
        WeatherDetail d = w.Detail;
        LedgerTotals t = RecordKit.SumTotals(ledger, [WeatherSources.WeatherTag]);
        double share = UpperAirShare(w);
        StatsResult<WeatherFacts> ws = DatasetStats.WeatherStats(series, i.StartTime, i.DurationS, i.TerrainMedianElevation);
        var stats = new List<DatasetStat>(ws.Stats);
        var limitations = new List<string>();
        var warnings = new List<string>(i.Warnings.Weather);
        string mountain = series.SourceElevation is { } at ? $"The forecast point sits at {DatasetStats.Num(at)} m while the terrain here has a median of {DatasetStats.Num(i.TerrainMedianElevation)} m; " : "";
        int records = series.Hours.Length;
        DatasetRecord Common(DatasetLink provider, DatasetLink licence, string attribution)
        {
            DatasetRecord r = Skeleton("weather", DatasetRole.Weather, provider, licence);
            r.Attribution = attribution;
            r.Title = "Weather";
            r.Why = "Sets wind, temperature and humidity for the whole run: they drive fuel moisture, fire spread and the mountain wind model. Hourly values are interpolated to the simulation steps.";
            r.Layer = new DatasetLayerLink { Overlay = "windSpeed", LayerId = "wind" };
            r.Extent = RecordKit.ExtentOf(i.Centre, i.ExtentM);
            r.Format = "JSON (hourly series)";
            return r;
        }
        DatasetSizes PlainSizes() => RecordKit.SizesOf(t, s => { s.Records = records; s.DurationMs = i.Timings.Weather; });
        (double From, double To)? span = series.Hours.Length > 0 ? (series.Hours[0].Time, series.Hours[^1].Time) : null;

        // Explicit or fallback preset.
        if (!string.IsNullOrEmpty(d.PresetId))
        {
            bool fallback = w.Origin == WeatherOrigin.Fallback;
            DatasetRecord r = Common(Providers.App, Licences.App, Attribution.App);
            r.What = $"A designed weather day ('{d.PresetName ?? d.PresetId}') generated by the app; it is not a forecast or an observation.";
            r.Status = fallback ? DatasetStatus.Fallback : DatasetStatus.Used;
            r.Origin = DatasetOrigin.Preset;
            r.OriginDetail = $"Preset '{d.PresetName ?? d.PresetId}'";
            r.FallbackReason = fallback ? d.FallbackReason ?? "No usable forecast was available." : null;
            r.Vintage = Generated(i.Now);
            r.Crs = new DatasetCrs { Native = "A single point (no grid)", ToModel = "One series applied over the whole model area at the domain median height." };
            r.Coverage = new DatasetCoverage { Fraction = 1, Note = "One designed series applies everywhere." };
            r.Native = new DatasetGridInfo { Records = records, Note = "Hourly stamps plus extra stamps around the wind change." };
            r.Model = new DatasetModelInfo { Records = records, Resampling = DatasetResampling.Generated, Note = "Interpolated in time to the simulation steps." };
            r.Sizes = PlainSizes();
            r.Stats = [.. stats];
            r.Evidence = new DatasetEvidence { Level = EvidenceLevel.Synthetic, Note = $"A designed weather day ('{d.PresetName ?? d.PresetId}') modelled on typical NSW fire-weather patterns; the values are chosen by FireSim, not measured or forecast.", SpecRef = "docs/research/00-synthesis.md §11.3" };
            r.Warnings = [.. warnings];
            var preset = new List<string> { "Not a forecast: it shows how fire behaves in this kind of weather, not what the weather will do at this place." };
            if (fallback) preset.Add("A live forecast was requested but could not be used, so this preset stands in.");
            r.Limitations = [.. preset];
            return r;
        }

        // Entered by the user.
        if (d.Mode == "manual")
        {
            bool belt = series.Kind == WeatherSourceKind.BeltKit;
            DatasetRecord r = Common(Providers.User, Licences.User, "Entered by the user");
            r.Title = belt ? "Weather (belt kit readings)" : "Weather (entered by you)";
            r.What = belt ? "Temperature, humidity and wind from readings you took with a belt weather kit." : "Temperature, humidity and wind you typed in.";
            r.Status = DatasetStatus.User;
            r.Origin = DatasetOrigin.User;
            r.Vintage = Generated(i.Now);
            r.Crs = new DatasetCrs { Native = "A single point", ToModel = "One series applied over the whole model area; the height difference to the domain centre is corrected." };
            r.Coverage = new DatasetCoverage { Fraction = 1, Note = "Your readings apply everywhere." };
            r.Native = new DatasetGridInfo { Records = records };
            r.Model = new DatasetModelInfo { Records = records, Resampling = DatasetResampling.InterpolateInTime };
            r.Sizes = PlainSizes();
            r.Stats = [.. stats];
            r.Evidence = new DatasetEvidence { Level = belt ? EvidenceLevel.Measured : EvidenceLevel.Assumed, Note = belt ? "Your own readings, converted by the app (psychrometer humidity, kit wind of about 2 m raised to 10 m)." : "Values you chose.", SpecRef = "docs/research/00-synthesis.md §11.5" };
            r.Warnings = [.. warnings];
            r.Limitations = ["Only as good as the readings: one place and time, applied to the whole area and held or blended over the run.", "There is no upper-air data for typed or kit weather."];
            return r;
        }

        // Replay.
        if (d.Mode == "replay" && d.Replay != null)
        {
            ReplayInfo info = d.Replay;
            ModelWords m = ModelWording(info.Model);
            ReplayFile? file = d.ReplayFiles?.Hourly;
            string fileName = file != null ? FileName(file.Path) : $"{info.Id}.json";
            string? cap = ReplayCapturedOn(i.Bundle, fileName);
            bool era5 = info.Model == "era5";
            DatasetRecord r = Common(Providers.OpenMeteo, Licences.OpenMeteo, Attribution.OpenMeteo);
            r.Title = "Weather (historic fire day)";
            r.What = $"Hourly weather for {info.Name} ({info.Date}) from Open-Meteo's historical data, bundled with the app.";
            r.Status = DatasetStatus.Used;
            r.Origin = DatasetOrigin.Bundled;
            r.OriginDetail = $"Bundled replay '{info.Id}': {m.Short}";
            r.Vintage = RecordKit.VintageFor(DatasetOrigin.Bundled, t, i.Now, new VintageOptions
            {
                CapturedOn = info.Date,
                CapturedNote = $"Weather of {info.Date}. {(era5 ? "ERA5 reanalysis" : "ECMWF IFS historical forecast (the first hours of each forecast run)")}, downloaded by the developers.",
                BundleCapturedOn = cap,
            });
            r.Crs = new DatasetCrs { Native = "Grid point of a global model (latitude and longitude of the nearest point)", ToModel = "A single series applied over the whole model area, corrected for the height difference (lapse rate) and interpolated in time." };
            r.Coverage = new DatasetCoverage { Fraction = 1, Note = "One point series applies everywhere." };
            r.Native = new DatasetGridInfo { Records = records, Note = era5 ? "ERA5: about 25 km grid, 18 hourly variables." : "ECMWF IFS: about 9 km grid, 42 hourly variables requested (no pressure levels for these dates)." };
            r.Model = new DatasetModelInfo { Records = records, Resampling = DatasetResampling.InterpolateInTime };
            r.Sizes = PlainSizes();
            r.Endpoints = [.. RecordKit.EndpointsOf(ledger, [WeatherSources.WeatherTag])];
            r.SourceServices = [era5 ? RecordKit.Endpoint("archive-api.open-meteo.com", "/v1/archive", "ERA5") : RecordKit.Endpoint("historical-forecast-api.open-meteo.com", "/v1/forecast", "ECMWF IFS")];
            r.Stats = [.. stats];
            r.Evidence = new DatasetEvidence { Level = EvidenceLevel.Modelled, Note = $"{m.Long} Not measurements at your site.", SpecRef = "docs/research/00-synthesis.md §11.4" };
            r.Warnings = [.. warnings];
            r.Limitations =
            [
                $"{mountain}a global model with a coarse grid smooths mountains: wind and humidity in gullies and on ridges can differ a lot.",
                "Historic files have no usable upper-air data, so a synthetic temperature profile is used.",
            ];
            r.Parts = file != null ? [new DatasetPart { Label = fileName, Bytes = file.Bytes, Origin = DatasetOrigin.Bundled }] : [];
            return r;
        }

        // Live or stored Open-Meteo series.
        DatasetOrigin origin = w.Origin == WeatherOrigin.Network ? DatasetOrigin.Live : w.Origin == WeatherOrigin.Pack ? DatasetOrigin.AreaPack : DatasetOrigin.Cache;
        bool historical = d.LiveKind == "historical";
        ModelWords words = ModelWording(d.Model);
        double ageH = Math.Max(0, (i.Now - d.FetchedAt) / 3.6e6);
        double limitH = Datasets.WeatherStaleHours(i.IsPast || historical ? WeatherStaleKind.Past : WeatherStaleKind.Forecast);
        bool stale = origin != DatasetOrigin.Live && ageH > limitH;
        if (stale)
        {
            string age = Datasets.FormatAge(ageH);
            int old = age.IndexOf(" old", StringComparison.Ordinal);
            warnings.Add($"Weather stored {(old < 0 ? age : age.Remove(old, 4))} ago is older than {N(limitH)} h: check it against your belt weather kit.");
        }
        stats.Add(DatasetStats.TextStat("Model", words.Short, words.Long));
        stats.Add(DatasetStats.TextStat(origin == DatasetOrigin.Live ? "Downloaded" : "Stored copy downloaded", $"{RecordKit.Day(d.FetchedAt)} ({Datasets.FormatAge(ageH)})"));
        if (d.TriedModels.Count > 1) stats.Add(DatasetStats.TextStat("Models asked", string.Join(", then ", d.TriedModels)));
        if (d.VariablesPresent is { } present && present != 0) stats.Add(DatasetStats.Stat("Hourly variables in the answer", present, "", 0, $"{(d.VariablesRequested is { } asked ? N(asked) : "?")} asked for; empty ones are dropped."));
        limitations.Add($"{mountain}a forecast model cell (about 9 to 25 km wide) sees a smoothed mountain, so wind and humidity in gullies and on ridges can differ a lot from the series. Temperature is corrected for height; wind is not.");
        limitations.Add("No station observations are used: check the series against a belt weather kit reading.");
        limitations.Add(historical
            ? "Past weather comes from stitched forecast runs or the ERA5 reanalysis, not from observations at your site."
            : "A forecast is one possible future; it changes with each model run and is only as good as the run it came from. The model run time is not reported in the response, so the app shows when it downloaded the data.");
        DatasetSizes sizes = PlainSizes();
        double upperBytes = FsConv.Round(sizes.TransferredBytes * share);
        double Keep(double v) => Math.Max(0, v - FsConv.Round(v * share));
        sizes.TransferredBytes -= upperBytes;
        sizes.NetworkBytes = Keep(sizes.NetworkBytes);
        sizes.CachedBytes = Keep(sizes.CachedBytes);
        if (sizes.NetworkDecodedBytes is { } decoded) sizes.NetworkDecodedBytes = Keep(decoded);
        if (sizes.NetworkUnmeasuredBytes is { } unmeasured) sizes.NetworkUnmeasuredBytes = Keep(unmeasured);
        if (sizes.StoredOnDeviceBytes is { } stored && stored != 0) sizes.StoredOnDeviceBytes = FsConv.Round(stored * (1 - share));
        DatasetRecord live = Common(Providers.OpenMeteo, Licences.OpenMeteo, Attribution.OpenMeteo);
        live.Title = historical ? "Weather (past date)" : "Weather forecast";
        live.What = historical
            ? $"Hourly past weather (temperature, humidity, wind, cloud, rain) for the point nearest the site, from Open-Meteo's {(d.Model == "era5" ? "ERA5 reanalysis" : "historical forecast archive")}."
            : $"An hourly forecast (temperature, humidity, wind, cloud, rain) for the point nearest the site, from Open-Meteo{(d.Model == "best_match" ? "'s automatic best-match model selection" : "")}.";
        // Stale stored weather is still real data: the status stays "used".
        live.Status = DatasetStatus.Used;
        live.Origin = origin;
        live.OriginDetail = $"{words.Short}{(origin == DatasetOrigin.Live ? "" : origin == DatasetOrigin.AreaPack ? $" (area pack '{d.PackName ?? ""}')" : " (stored copy)")}";
        live.Vintage = new DatasetVintage
        {
            RetrievedAt = d.FetchedAt,
            RetrievedBasis = origin == DatasetOrigin.Live ? RetrievedBasis.ThisBuild : RetrievedBasis.StoredCopy,
            AgeHoursAtBuild = FsConv.Round(ageH * 10) / 10,
            StaleAfterHours = limitH,
            Stale = stale ? true : null,
            CapturedOn = span is { } s ? $"{RecordKit.DayUtc(s.From)}/{RecordKit.DayUtc(s.To)}" : null,
            CapturedNote = historical ? "The dates the series covers." : "The dates the series covers; the forecast run behind it is not reported by the service.",
        };
        live.Crs = new DatasetCrs { Native = "Grid point of a global model (latitude and longitude of the nearest point)", ToModel = "A single series applied over the whole model area, corrected for the height difference (lapse rate) and interpolated in time to the simulation steps." };
        live.Coverage = new DatasetCoverage { Fraction = 1, Note = "One point series is applied over the whole area." };
        live.Native = new DatasetGridInfo
        {
            Records = records,
            Channels = ["temperature_2m", "relative_humidity_2m", "wind_speed_10m", "wind_direction_10m", "wind_gusts_10m", "wind at 80/120/180 m", "cloud_cover", "radiation", "precipitation", "boundary_layer_height", "cape", "surface_pressure"],
            Note = $"Grid cells of about 9 to 25 km depending on the model; {records} hourly stamps kept (a week before the start, the run and 3 h after).",
        };
        live.Model = new DatasetModelInfo
        {
            Records = records,
            Resampling = DatasetResampling.InterpolateInTime,
            Note = $"Height correction of {DatasetStats.Num(series.SourceElevation is { } high ? high - i.TerrainMedianElevation : 0)} m applied to temperature.",
        };
        live.Sizes = sizes;
        live.Endpoints = [.. RecordKit.EndpointsOf(ledger, [WeatherSources.WeatherTag])];
        live.SourceServices = [d.Api is { } api ? RecordKit.Endpoint(api.Host, api.Path, historical ? "past weather" : "forecast") : OmSource()];
        live.Stats = [.. stats];
        live.Evidence = new DatasetEvidence
        {
            Level = EvidenceLevel.Modelled,
            Note = historical ? "A reconstruction of past weather by weather models (not measurements at your site)." : "A numerical weather forecast for a 9 to 25 km grid cell, not an observation.",
            SpecRef = "docs/research/08-data-sources-apis.md §3.1, §3.2, §5.5",
        };
        live.Warnings = [.. warnings];
        live.Limitations = [.. limitations];
        live.Parts = share > 0 ? [new DatasetPart { Label = $"Upper-air (pressure level) variables: {Datasets.FormatBytes(upperBytes)} of the same download are counted under 'Upper air'", Bytes = upperBytes }] : null;
        return live;
    }

    /// <summary>Pressure levels (high pressure first) and their mean heights in a series.</summary>
    public static PressureLevelHeight[] PressureLevelsOf(WeatherSeries series)
    {
        var acc = new Dictionary<double, (double Sum, int N)>();
        foreach (WeatherHour h in series.Hours)
        {
            foreach (PressureLevelData p in h.PressureLevels ?? [])
            {
                if (!double.IsFinite(p.HPa)) continue;
                (double Sum, int N) a = acc.GetValueOrDefault(p.HPa);
                if (double.IsFinite(p.Height))
                {
                    a.Sum += p.Height;
                    a.N++;
                }
                acc[p.HPa] = a;
            }
        }
        return [.. acc.OrderByDescending(x => x.Key).Select(x => new PressureLevelHeight { HPa = x.Key, HeightM = x.Value.N != 0 ? FsConv.Round(x.Value.Sum / x.Value.N) : double.NaN })];
    }

    static string ListText(IReadOnlyList<double> xs) =>
        xs.Count <= 1 ? string.Concat(xs.Select(N)) : $"{string.Join(", ", xs.Take(xs.Count - 1).Select(N))} and {N(xs[^1])}";

    static string UpperAirWhat(PressureLevelHeight[] levels, bool designed)
    {
        if (levels.Length == 0) return "Temperature, humidity and wind above the ground (none was available for this scenario).";
        List<double> hs = [.. levels.Select(l => l.HeightM).Where(double.IsFinite)];
        string km = hs.Count > 0 ? $" (about {Js.Fixed(hs.Min() / 1000, 1)} to {Js.Fixed(hs.Max() / 1000, 1)} km above sea level)" : "";
        return $"{(designed ? "A designed profile of t" : "T")}emperature, humidity and wind at {ListText([.. levels.Select(l => l.HPa)])} hPa{km}.";
    }

    public static DatasetRecord UpperAirRecord(WeatherInputs i)
    {
        ResolvedWeather w = i.Weather;
        DatasetLedger ledger = i.Ledger;
        WeatherSeries series = i.Series;
        WeatherDetail d = w.Detail;
        UpperAirDetail u = d.UpperAir;
        PressureLevelHeight[] lv = PressureLevelsOf(series);
        string lvText = lv.Length > 0 ? $"{ListText([.. lv.Select(l => l.HPa)])} hPa" : "no levels";
        LedgerTotals t = RecordKit.SumTotals(ledger, [WeatherSources.UpperAirTag]);
        double share = UpperAirShare(w);
        LedgerTotals shared = RecordKit.SumTotals(ledger, [WeatherSources.WeatherTag]);
        double sharedBytes = FsConv.Round(shared.Bytes * share);
        int records = series.Hours.Length;
        DatasetRecord Common(DatasetLink provider, DatasetLink licence, string attribution)
        {
            DatasetRecord r = Skeleton("upper-air", DatasetRole.UpperAir, provider, licence);
            r.Attribution = attribution;
            r.Title = "Upper-air profile";
            r.What = UpperAirWhat(lv, u.Source == UpperAirSource.Preset);
            r.Why = "Sets how stable the air is above the fire, the starting wind above the ridges for the mountain wind model, how high smoke can rise, and the C-Haines index.";
            r.Format = "JSON (hourly pressure-level variables)";
            r.Extent = RecordKit.ExtentOf(i.Centre, i.ExtentM);
            return r;
        }
        if (u.Source == UpperAirSource.Preset)
        {
            bool standIn = w.Origin == WeatherOrigin.Fallback;
            DatasetRecord r = Common(Providers.App, Licences.App, Attribution.App);
            r.Status = standIn ? DatasetStatus.Fallback : DatasetStatus.Used;
            r.FallbackReason = standIn ? "Comes with the stand-in preset weather: no forecast profile could be had." : null;
            r.Origin = DatasetOrigin.Preset;
            r.Vintage = Generated(i.Now);
            r.Coverage = new DatasetCoverage { Fraction = 1 };
            r.Sizes = RecordKit.SizesOf(t, s => s.Records = records);
            r.Stats = [DatasetStats.Stat("Pressure levels", lv.Length != 0 ? lv.Length : u.Levels, ""), DatasetStats.TextStat("Levels", lvText)];
            r.Evidence = new DatasetEvidence { Level = EvidenceLevel.Synthetic, Note = $"A designed air mass that goes with the preset ({lvText})." };
            r.Limitations = ["Designed by the app to match the preset, not measured or forecast."];
            return r;
        }
        if (u.Source == UpperAirSource.Model)
        {
            // A separate profile request can itself be answered by a stored copy: the ledger says.
            DatasetOrigin sepOrigin = t.NewestNetworkAt > 0 ? DatasetOrigin.Live : t.BySource.Cache + t.BySource.Stale > 0 ? DatasetOrigin.Cache : t.BySource.Pack > 0 ? DatasetOrigin.AreaPack : DatasetOrigin.Live;
            DatasetOrigin origin = u.SameResponse ? (w.Origin == WeatherOrigin.Network ? DatasetOrigin.Live : w.Origin == WeatherOrigin.Pack ? DatasetOrigin.AreaPack : DatasetOrigin.Cache) : sepOrigin;
            ModelWords m = ModelWording(u.SameResponse ? d.Model : u.Model);
            DatasetSizes sizes = RecordKit.SizesOf(t, s => s.Records = records);
            if (u.SameResponse)
            {
                bool network = w.Origin == WeatherOrigin.Network;
                sizes.TransferredBytes = sharedBytes;
                sizes.NetworkBytes = network ? FsConv.Round(shared.NetworkBytes * share) : 0;
                if (network && shared.NetworkBodyBytes > 0 && shared.NetworkBodyBytes != shared.NetworkBytes) sizes.NetworkDecodedBytes = FsConv.Round(shared.NetworkBodyBytes * share);
                if (network && shared.NetworkUnmeasuredBytes > 0) sizes.NetworkUnmeasuredBytes = FsConv.Round(shared.NetworkUnmeasuredBytes * share);
                sizes.CachedBytes = FsConv.Round(shared.CacheBytes * share);
                if (shared.StoredBytes > 0) sizes.StoredOnDeviceBytes = FsConv.Round(shared.StoredBytes * share);
                sizes.Requests = 0;
                sizes.Records = records;
            }
            DatasetRecord r = Common(Providers.OpenMeteo, Licences.OpenMeteo, Attribution.OpenMeteo);
            r.Status = DatasetStatus.Used;
            r.Origin = origin;
            r.OriginDetail = u.SameResponse ? $"From the same download as the weather ({m.Short})" : $"A separate request to {u.Model ?? "a profile model"}{(origin == DatasetOrigin.Live ? "" : " (stored copy)")}";
            r.Vintage = new DatasetVintage
            {
                RetrievedAt = u.SameResponse ? d.FetchedAt
                    : origin == DatasetOrigin.Live ? (t.NewestNetworkAt != 0 ? t.NewestNetworkAt : i.Now)
                    : t.OldestCachedAt != 0 ? t.OldestCachedAt : d.FetchedAt,
                RetrievedBasis = origin == DatasetOrigin.Live ? RetrievedBasis.ThisBuild : RetrievedBasis.StoredCopy,
            };
            r.Crs = new DatasetCrs { Native = "Grid point of a global model, pressure levels", ToModel = "Heights above sea level converted to heights above the ground at the domain centre; interpolated in time." };
            r.Coverage = new DatasetCoverage { Fraction = 1, Note = "One profile applies over the whole area." };
            r.Native = new DatasetGridInfo { Records = records, Note = $"{u.Levels} pressure levels x 5 variables (temperature, humidity, wind speed, wind direction, geopotential height)." };
            r.Model = new DatasetModelInfo { Records = records, Resampling = DatasetResampling.InterpolateInTime };
            r.Sizes = sizes;
            r.Endpoints = u.SameResponse ? [] : [.. RecordKit.EndpointsOf(ledger, [WeatherSources.UpperAirTag])];
            r.SourceServices = [RecordKit.Endpoint("api.open-meteo.com", "/v1/forecast", u.SameResponse ? "pressure-level variables of the weather request" : $"models={u.Model ?? ""}, pressure levels only")];
            var stats = new List<DatasetStat>
            {
                DatasetStats.Stat("Pressure levels complete", u.Levels, ""),
                DatasetStats.TextStat("Levels", lvText),
                DatasetStats.TextStat("Where it came from", u.SameResponse ? "The same download as the weather" : $"A separate request ({u.Model ?? "profile model"})"),
            };
            if (u.SameResponse) stats.Add(DatasetStats.TextStat("Size", $"about {Datasets.FormatBytes(sharedBytes)} ({Datasets.FormatPercent(share)} of the weather download, by variables)", "The two data sets share one download; the split is by number of variables, so it is an estimate."));
            r.Stats = [.. stats];
            r.Evidence = new DatasetEvidence { Level = EvidenceLevel.Modelled, Note = $"Model profile for a 9 to 25 km cell; coarse in the vertical ({lvText}).", SpecRef = "docs/research/08-data-sources-apis.md §5.3" };
            r.Limitations = [$"{(lv.Length != 0 ? $"{lv.Length} levels" : "Few levels")} only, and a model cell much larger than the mountains: a coarse picture of the air above the ridges.", "Levels below the model’s own ground are ignored."];
            r.Warnings = [.. w.Warnings.Where(x => x.StartsWith("Upper-air", StringComparison.Ordinal))];
            return r;
        }
        DatasetRecord synthetic = Common(Providers.App, Licences.App, Attribution.App);
        synthetic.Status = DatasetStatus.Fallback;
        synthetic.Origin = DatasetOrigin.Synthetic;
        synthetic.FallbackReason = Messages.SyntheticUpperAir;
        synthetic.Vintage = Generated(i.Now);
        synthetic.Coverage = new DatasetCoverage { Fraction = 0, FilledBy = "a synthetic temperature profile", FilledOrigin = DatasetOrigin.Synthetic };
        synthetic.Sizes = RecordKit.SizesOf(t);
        synthetic.Evidence = new DatasetEvidence { Level = EvidenceLevel.Assumed, Note = "A standard-shaped profile built from the surface weather; nothing was measured or forecast aloft." };
        synthetic.Limitations = ["C-Haines and the stability insight cards are unavailable without real upper-air data.", "The wind above the ridges is inferred from the surface wind."];
        return synthetic;
    }

    public static DatasetRecord DroughtRecord(WeatherInputs i)
    {
        DroughtResult dr = i.Drought;
        DroughtInfo? info = dr.Info;
        LedgerTotals t = RecordKit.SumTotals(i.Ledger, [WeatherSources.DroughtTag]);
        StatsResult<DroughtFacts> ds = DatasetStats.DroughtStats(i.Series);
        DroughtInfoKind kind = info?.Kind ?? DroughtInfoKind.Defaults;
        DatasetRecord Common(DatasetLink provider, DatasetLink licence, string attribution)
        {
            DatasetRecord r = Skeleton("drought-history", DatasetRole.Weather, provider, licence);
            r.Attribution = attribution;
            r.Title = "Rainfall history and drought";
            r.What = "A year of daily rain and maximum temperature before the start, and the usual yearly rainfall, worked into the Keetch-Byram Drought Index and the drought factor.";
            r.Why = "Sets how dry the deep fuel is at the start: it lowers fuel moisture and raises the fire danger index.";
            r.Format = "JSON (daily series)";
            r.Extent = RecordKit.ExtentOf(i.Centre, i.ExtentM);
            return r;
        }
        var stats = new List<DatasetStat>(ds.Stats);
        if (kind is DroughtInfoKind.Preset or DroughtInfoKind.Manual)
        {
            bool preset = kind == DroughtInfoKind.Preset;
            // With a stand-in preset its drought values are a substitute too.
            bool standIn = preset && i.Weather.Origin == WeatherOrigin.Fallback;
            DatasetRecord r = preset ? Common(Providers.App, Licences.App, Attribution.App) : Common(Providers.User, Licences.User, "Entered by the user");
            r.What = preset ? "The Keetch-Byram Drought Index and drought factor that come with the designed weather day (no rainfall history is read)." : "The drought factor you entered (the Keetch-Byram Drought Index is inferred from it).";
            r.Status = preset ? (standIn ? DatasetStatus.Fallback : DatasetStatus.Used) : DatasetStatus.User;
            r.Origin = preset ? DatasetOrigin.Preset : DatasetOrigin.User;
            r.FallbackReason = standIn ? "No rainfall history could be read, so the drought values of the stand-in preset are used." : null;
            r.Vintage = Generated(i.Now);
            r.Coverage = new DatasetCoverage { Fraction = 1 };
            r.Sizes = RecordKit.SizesOf(t);
            if (info?.AnnualRainfallKind == AnnualRainfallKind.DemoTable) stats.Add(DatasetStats.TextStat("Usual yearly rainfall from", "a table of approximate values kept by the app (not from the Bureau of Meteorology)"));
            r.Stats = [.. stats];
            r.Evidence = new DatasetEvidence { Level = preset ? EvidenceLevel.Synthetic : EvidenceLevel.Assumed, Note = preset ? "Drought values designed with the preset." : "The drought factor you entered (KBDI inferred from it)." };
            r.Warnings = [.. i.Warnings.Drought];
            r.Limitations = ["No rainfall history is used: the drought values are given, not worked out."];
            return r;
        }
        if (kind == DroughtInfoKind.Replay)
        {
            ReplayFile? f = info?.ReplayFile;
            DatasetRecord r = Common(Providers.OpenMeteo, Licences.OpenMeteo, Attribution.OpenMeteo);
            r.Status = DatasetStatus.Used;
            r.Origin = DatasetOrigin.Bundled;
            r.OriginDetail = "Bundled 365-day rainfall file of the replay";
            r.Vintage = RecordKit.VintageFor(DatasetOrigin.Bundled, t, i.Now, new VintageOptions
            {
                CapturedNote = $"Daily values for the 365 days before the fire day, downloaded by the developers. {ArchiveModelNote}",
                BundleCapturedOn = f != null ? ReplayCapturedOn(i.Bundle, FileName(f.Path)) : null,
            });
            r.Coverage = new DatasetCoverage { Fraction = 1 };
            r.Native = new DatasetGridInfo { Records = info?.DailyDays };
            r.Sizes = RecordKit.SizesOf(t, s => s.Records = info?.DailyDays);
            r.SourceServices = [RecordKit.Endpoint("archive-api.open-meteo.com", "/v1/archive", ArchiveServiceNote)];
            r.Endpoints = [.. RecordKit.EndpointsOf(i.Ledger, [WeatherSources.DroughtTag])];
            stats.Add(DatasetStats.TextStat("Usual yearly rainfall from", "a table kept by the app (approximate, not from the Bureau of Meteorology)"));
            r.Stats = [.. stats];
            r.Evidence = new DatasetEvidence { Level = EvidenceLevel.Modelled, Note = "Model rainfall (9 to 25 km analysis and reanalysis) is smooth over mountains; the usual yearly rainfall is a table of approximate values.", SpecRef = "docs/research/00-synthesis.md §5.7" };
            r.Warnings = [.. i.Warnings.Drought];
            r.Limitations = ["Model rain (9 to 25 km cells) is smoothed over mountains: escarpments can get much more than the series shows.", "The usual yearly rainfall for demo sites is a hand-kept table of approximations of climate averages (marked UNVERIFIED in the spec)."];
            r.Parts = f != null ? [new DatasetPart { Label = FileName(f.Path), Bytes = f.Bytes, Origin = DatasetOrigin.Bundled }] : [];
            return r;
        }
        if (kind == DroughtInfoKind.Defaults || info == null)
        {
            DatasetRecord r = Common(Providers.App, Licences.App, Attribution.App);
            r.Status = DatasetStatus.Fallback;
            r.Origin = DatasetOrigin.Synthetic;
            string defaults = $"drought factor {N(ScenarioParams.DefaultDf)}, KBDI {N(ScenarioParams.DefaultKbdi)}";
            r.FallbackReason = (info != null && info.DailyDays != 0
                    ? $"Only {info.DailyDays} days of rainfall history could be read (the drought index needs at least {ScenarioParams.MinHistoryDays}), so the defaults are used: {defaults}. The days read still set the recent rain for fuel moisture."
                    : $"No rainfall history was available, so the defaults are used: {defaults}.")
                + (!string.IsNullOrEmpty(info?.ArchiveFailure) ? $" The year of daily rain could not be downloaded: {info.ArchiveFailure}." : "");
            r.Endpoints = [.. RecordKit.EndpointsOf(i.Ledger, [WeatherSources.DroughtTag])];
            r.Vintage = Generated(i.Now);
            r.Coverage = new DatasetCoverage { Fraction = 0, FilledBy = "default drought values", FilledOrigin = DatasetOrigin.Synthetic };
            r.Sizes = RecordKit.SizesOf(t);
            r.Stats = [.. stats];
            r.Evidence = new DatasetEvidence { Level = EvidenceLevel.Assumed, Note = "Moderate default values; the real drought state is unknown." };
            r.Warnings = [.. i.Warnings.Drought.Append(Messages.DroughtDefaults).Distinct(StringComparer.Ordinal)];
            r.Limitations = ["Enter the local drought factor if you know it: it changes fuel dryness and the danger index."];
            return r;
        }
        // Live.
        DatasetOrigin from = !string.IsNullOrEmpty(info.PackName) ? DatasetOrigin.AreaPack : info.Stored == true ? DatasetOrigin.Cache : DatasetOrigin.Live;
        bool isShort = info.DailyDays < ScenarioParams.HistoryDays;
        int filled = (info.GapFilledDays ?? 0) + (info.DefaultedDays ?? 0);
        DatasetRecord live = Common(Providers.OpenMeteo, Licences.OpenMeteo, Attribution.OpenMeteo);
        live.Status = isShort || (info.DefaultedDays ?? 0) > 0 ? DatasetStatus.Partial : DatasetStatus.Used;
        live.Origin = from;
        live.OriginDetail = dr.Source;
        live.FallbackReason = isShort || filled != 0 ? $"{info.ArchiveDays ?? 0} of {info.DailyDays} days come from the archive; {info.GapFilledDays ?? 0} were filled from the forecast and {info.DefaultedDays ?? 0} assumed dry." : null;
        live.Vintage = new DatasetVintage
        {
            RetrievedAt = info.FetchedAt ?? t.NewestNetworkAt,
            RetrievedBasis = from == DatasetOrigin.Live ? RetrievedBasis.ThisBuild : RetrievedBasis.StoredCopy,
            CapturedNote = $"{ArchiveModelNote} The archive lags by about 5 days, so the last days come from the forecast.",
        };
        live.Crs = new DatasetCrs { Native = "Grid point of Open-Meteo’s historical weather archive (9 to 25 km, see the capture note)", ToModel = "One point series; the drought indices apply over the whole area." };
        live.Coverage = new DatasetCoverage { Fraction = 1, Note = "One point series is applied over the whole area." };
        live.Native = new DatasetGridInfo { Records = info.DailyDays, Channels = ["precipitation_sum", "temperature_2m_max", "temperature_2m_min"] };
        live.Model = new DatasetModelInfo { Records = info.DailyDays, Resampling = DatasetResampling.None, Note = "KBDI is run day by day; the drought factor also uses the last 20 days of rain." };
        live.Sizes = RecordKit.SizesOf(t, s => { s.Records = info.DailyDays; s.DurationMs = i.Timings.Drought; });
        live.Endpoints = [.. RecordKit.EndpointsOf(i.Ledger, [WeatherSources.DroughtTag])];
        live.SourceServices = [RecordKit.Endpoint("archive-api.open-meteo.com", "/v1/archive", ArchiveServiceNote)];
        stats.Add(DatasetStats.TextStat("Usual yearly rainfall from", info.AnnualRainfallSource ?? "n/a"));
        live.Stats = [.. stats];
        live.Evidence = new DatasetEvidence { Level = EvidenceLevel.Modelled, Note = "Model rainfall from Open-Meteo’s historical archive (analysis and reanalysis, 9 to 25 km); KBDI and the drought factor are calculated from it.", SpecRef = "docs/research/00-synthesis.md §5.7, §5.8" };
        live.Warnings = [.. i.Warnings.Drought];
        var limits = new List<string> { "Model rain (9 to 25 km cells) is smooth over mountains: escarpments can get much more than the series shows, so drought may be overstated in a wet gully." };
        if (info.AnnualRainfallKind == AnnualRainfallKind.DemoTable) limits.Add("The usual yearly rainfall comes from a table of approximate values kept by the app.");
        if (info.AnnualRainfallKind == AnnualRainfallKind.Estimated) limits.Add("The usual yearly rainfall is unknown: 1.25 times the last year’s rain is used.");
        live.Limitations = [.. limits];
        return live;
    }
}
