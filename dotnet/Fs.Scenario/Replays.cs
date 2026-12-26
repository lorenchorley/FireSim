// src/scenario/replays.ts: the bundled historical fire-weather days (public/replays/), usable offline.
using System.Text.Json;
using Fs.Scenario.Data;

namespace Fs.Scenario;

public sealed class ReplayInfo
{
    /// <summary><c>&lt;site&gt;-&lt;yyyy-mm-dd&gt;</c>.</summary>
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Demo site id (public/demo/&lt;site&gt;/).</summary>
    public required string Site { get; init; }
    /// <summary>Local date of the fire day.</summary>
    public required string Date { get; init; }
    public required string Story { get; init; }
    /// <summary>Fires the NPWS history shows burning at the date.</summary>
    public required IReadOnlyList<string> ActiveFires { get; init; }
    /// <summary>Weather source of the hourly file: 'ecmwf_ifs' or 'era5'.</summary>
    public required string Model { get; init; }
}

public sealed class ReplayFile
{
    public required string Path { get; init; }
    public required double Bytes { get; init; }
}

/// <summary>The bundled files a replay was read from.</summary>
public sealed class ReplayFiles
{
    public required ReplayFile Hourly { get; init; }
    public ReplayFile? Daily { get; init; }
}

public sealed class LoadedReplay
{
    public required ReplayInfo Info { get; init; }
    public required WeatherSeries Series { get; init; }
    public required DailyWeather[] Daily { get; init; }
    /// <summary>The date at 10:00 LMST at the site (unix ms).</summary>
    public required double DefaultStart { get; init; }
    public required ReplayFiles Files { get; init; }
}

public static class Replays
{
    public static readonly IReadOnlyList<ReplayInfo> All =
    [
        new()
        {
            Id = "katoomba-2013-10-16", Name = "Blue Mountains fires, Oct 2013", Site = "katoomba", Date = "2013-10-16",
            Story = "Hot, dry westerlies the day before the State Mine and Mount York Road fires ran through the upper Blue Mountains.",
            ActiveFires = [], Model = "era5",
        },
        new()
        {
            Id = "grose-2019-12-19", Name = "Grose Valley, Dec 2019", Site = "grose", Date = "2019-12-19",
            Story = "Black Summer: the Gospers Mountain fire approaching the Grose Valley and Blackheath on a catastrophic-rated week.",
            ActiveFires = ["Gospers Mountain"], Model = "ecmwf_ifs",
        },
        new()
        {
            Id = "gospers-2019-12-19", Name = "Gospers Mountain, Dec 2019", Site = "gospers", Date = "2019-12-19",
            Story = "The mega-fire’s run through remote Wollemi sandstone country: 42 °C, 11 % RH, gusts to 90 km/h.",
            ActiveFires = ["Gospers Mountain"], Model = "ecmwf_ifs",
        },
        new()
        {
            Id = "kanangra-2019-12-17", Name = "Kanangra-Boyd, Dec 2019", Site = "kanangra", Date = "2019-12-17",
            Story = "Green Wattle Creek and Kowmung River fires spreading through the dissected plateau country.",
            ActiveFires = ["Green Wattle Creek", "Kowmung River"], Model = "ecmwf_ifs",
        },
        new()
        {
            Id = "budawangs-2019-12-30", Name = "Currowan fire, 30 Dec 2019", Site = "budawangs", Date = "2019-12-30",
            Story = "Eve of the New Year’s Eve run to the coast: hot NW flow down the escarpment ahead of a southerly.",
            ActiveFires = ["Currowan 2"], Model = "ecmwf_ifs",
        },
        new()
        {
            Id = "thredbo-2020-01-02", Name = "Snowy Mountains, Jan 2020", Site = "thredbo", Date = "2020-01-02",
            Story = "Dunns Road and Pilot Lookout fire weather in the alpine valleys: very dry air, strong winds on the ranges.",
            ActiveFires = ["Pilot Lookout"], Model = "ecmwf_ifs",
        },
        new()
        {
            Id = "warrumbungles-2013-01-12", Name = "Wambelong fire, Jan 2013", Site = "warrumbungles", Date = "2013-01-12",
            Story = "The day the Wambelong fire started: record heat, then the run through the park and Siding Spring.",
            ActiveFires = ["Wambelong WNP"], Model = "era5",
        },
    ];

    public static ReplayInfo? ReplayInfo(string id) => All.FirstOrDefault(r => r.Id == id);

    /// <summary>Asset paths of a replay (public/replays/, then public/demo/replays/).</summary>
    public static (string[] Hourly, string[] Daily) ReplayAssetPaths(string id) =>
        ([$"replays/{id}.json", $"demo/replays/{id}.json"], [$"replays/{id}-daily365.json", $"demo/replays/{id}-daily365.json"]);

    static async Task<(JsonElement Json, ReplayFile File)?> FirstJson(string[] paths, CancellationToken signal, TraceOptions? trace)
    {
        foreach (string p in paths)
        {
            byte[]? bytes = await Assets.LoadAsset(p, signal, trace);
            if (bytes == null) continue;
            try
            {
                ReadOnlyMemory<byte> text = bytes.AsSpan().StartsWith("\uFEFF"u8) ? bytes.AsMemory(3) : bytes;
                using JsonDocument doc = JsonDocument.Parse(text);
                return (doc.RootElement.Clone(), new ReplayFile { Path = p, Bytes = bytes.Length });
            }
            catch (JsonException)
            {
                // A server answering a missing file with a page: try the next path.
            }
        }
        return null;
    }

    /// <summary>Loads and parses a bundled replay. Throws for an unknown id or a missing file.</summary>
    public static async Task<LoadedReplay> LoadReplay(string id, CancellationToken signal = default, TraceOptions? hourlyTrace = null, TraceOptions? dailyTrace = null)
    {
        ReplayInfo info = ReplayInfo(id) ?? throw new InvalidOperationException($"Unknown replay '{id}'");
        var paths = ReplayAssetPaths(id);
        var hourlyRead = FirstJson(paths.Hourly, signal, hourlyTrace);
        var dailyRead = FirstJson(paths.Daily, signal, dailyTrace);
        await Task.WhenAll(hourlyRead, dailyRead);
        var hourly = await hourlyRead;
        var daily = await dailyRead;
        if (hourly is not { } h) throw new InvalidOperationException($"Replay '{id}': weather file missing (public/replays/{id}.json)");
        string src = info.Model == "era5" ? "ERA5 reanalysis (Open-Meteo archive)" : "ECMWF IFS historical forecast (Open-Meteo)";
        ParseHourlyResult parsed = OpenMeteo.ParseOpenMeteoHourly(h.Json, new ParseHourlyOptions { Kind = WeatherSourceKind.Historical, Source = $"Replay {info.Name}: {src}" });
        if (parsed.MissingRequired.Count > 0) throw new InvalidOperationException($"Replay '{id}': weather file lacks {string.Join(", ", parsed.MissingRequired)}");
        WeatherSeries series = parsed.Series;
        DailyWeather[] d = daily is { } day ? [.. OpenMeteo.ParseOpenMeteoDaily(day.Json)] : [];
        series.Daily = d;
        return new LoadedReplay
        {
            Info = info,
            Series = series,
            Daily = d,
            DefaultStart = ReplayDefaultStart(info.Date, series.Location.Lon),
            Files = new ReplayFiles { Hourly = h.File, Daily = daily?.File },
        };
    }

    /// <summary>10:00 LMST on the replay date, rounded to the minute.</summary>
    public static double ReplayDefaultStart(string date, double lonDeg) =>
        FsConv.Round(Time.LmstToUtc(date, ScenarioParams.ReplayDefaultStartLmst, lonDeg) / 60_000) * 60_000;

    /// <summary>A start moved by the user, kept inside the file with at least 4 h of weather after it.</summary>
    public static (double Start, bool Moved) ClampReplayStart(WeatherSeries series, double start)
    {
        WeatherHour[] hs = series.Hours;
        double first = hs[0].Time;
        double last = hs[^1].Time - ScenarioParams.ReplayMinWeatherAfterH * 3.6e6;
        double s = Math.Min(Math.Max(start, first), Math.Max(first, last));
        return (s, s != start);
    }
}
