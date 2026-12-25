// The Setup form: defaults, validation, conversion to a ScenarioRequest, and the rows of "Data for this run".
// From src/ui/setupModel.ts.
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Fs.App.Components;
using static Fs.App.Core.Units;

namespace Fs.App;

public enum WhereMode { Demo, Gps, Manual }

public enum Detail { Fast, Normal, Detailed }

public enum WeatherChoice { Now, Past, Forecast, Preset, Replay, Belt, Manual }

/// <summary>GPS fix (not persisted).</summary>
public sealed record GpsState(LatLon Position, double Accuracy);

/// <summary><see cref="Time"/> is the local time of the reading (unix ms).</summary>
public sealed record BeltKit(double Dry, double Wet, double WindKmh, double WindDir, double Time, double DroughtFactor);

public sealed record ManualChangeInput(bool Enabled, double AfterHours, double WindKmh, double WindDir, double Temperature, double Rh);

public sealed record ManualWeather(double Temperature, double Rh, double WindKmh, double WindDir, double Start, double DroughtFactor, ManualChangeInput Change);

public sealed record SetupState
{
    public WhereMode Where { get; init; }
    public string DemoSiteId { get; init; } = "";
    public GpsState? Gps { get; init; }
    /// <summary>The place of the paste box as text that holds nothing but coordinates: never a link or a place id.</summary>
    public string ManualText { get; init; } = "";
    /// <summary>The place name of a pasted link or share text; "" for typed coordinates. Not remembered.</summary>
    public string ManualName { get; init; } = "";
    public int ExtentKm { get; init; }
    public Detail Detail { get; init; }
    public WeatherChoice Weather { get; init; }
    public double PastTime { get; init; }
    public double ForecastTime { get; init; }
    public string PresetId { get; init; } = "";
    public double PresetStart { get; init; }
    public string ReplayId { get; init; } = "";
    public required BeltKit Belt { get; init; }
    public required ManualWeather Manual { get; init; }
    public int DurationH { get; init; }
    public bool Online { get; init; }
}

/// <summary>Where the scenario is centred, or <see cref="Error"/>.</summary>
public sealed record SetupCentre(LatLon? Centre = null, string? DemoSiteId = null, string? Name = null, string? Error = null);

public sealed record DetailCellInfo(double CellM, double N, double Cells, bool Coarsened, bool TwoD, bool WindAuto);

/// <summary>A provenance chip (<see cref="Origin"/>) or a neutral or warning badge (<see cref="Tone"/>).</summary>
public sealed record PlanBadge(string Kind, string Label, string? Origin = null, string? Tone = null)
{
    public static PlanBadge Chip(string origin, string label) => new("origin", label, Origin: origin);
    public static PlanBadge Plain(string tone, string label) => new("badge", label, Tone: tone);
}

public sealed record PlanRow(string Id, DatasetRole Role, string Title, string Provider, PlanBadge Badge, string Size, string? Note = null);

public sealed record BuiltRow(string Provider, PlanBadge Badge, string Size);

public sealed record PlanTotals(string Download, string Offline, bool OfflineOk, IReadOnlyList<string> Warnings);

public static partial class SetupModel
{
    /// <summary>
    /// The fire cell each detail option asks for. The builder makes 30 m or 20 m cells only, so Fast is 30 m with the 2-D wind
    /// (the fast tier), and Detailed gives 20 m only up to 6 km.
    /// </summary>
    public static double DetailCellM(Detail d) => d == Detail.Detailed ? 20 : 30;

    public static string DetailLabel(Detail d) => d switch { Detail.Fast => "Fast", Detail.Detailed => "Detailed", _ => "Normal" };

    public static readonly IReadOnlyList<int> EXTENTS_KM = [3, 6, 9];

    // scenario/params.ts: a copy until Fs.Scenario is referenced by this project (ScenarioParams.BuiltFireCell).
    public const double FIRE_CELL_M = 30;
    public const double HIGH_DETAIL_CELL_M = 20;
    public const double HIGH_DETAIL_MAX_EXTENT_M = 6000;

    public static (double CellM, bool Coarsened) BuiltFireCell(double extentM, double? requestedCellM = null, TierRequest? tier = null, DesktopDetailLevel? desktopDetail = null)
    {
        if (desktopDetail is { } level) return (level == DesktopDetailLevel.Finest ? 10 : 20, false);
        var wantsHigh = requestedCellM <= HIGH_DETAIL_CELL_M || tier == TierRequest.High;
        if (!wantsHigh) return (FIRE_CELL_M, false);
        return extentM <= HIGH_DETAIL_MAX_EXTENT_M ? (HIGH_DETAIL_CELL_M, false) : (FIRE_CELL_M, true);
    }

    /// <summary>Round up to the next 10 minutes.</summary>
    public static double RoundTo10(double ms) => Math.Ceiling(ms / 600_000) * 600_000;

    public static SetupState DefaultSetup(double now) => new()
    {
        Where = WhereMode.Demo,
        DemoSiteId = "katoomba",
        ExtentKm = 6,
        Detail = Detail.Normal,
        Weather = WeatherChoice.Preset,
        PastTime = RoundTo10(now - 24 * 3600_000),
        ForecastTime = RoundTo10(now + 3 * 3600_000),
        PresetId = Content.WEATHER_PRESETS[0].Id,
        PresetStart = RoundTo10(now),
        ReplayId = Content.REPLAYS[0].Id,
        Belt = new BeltKit(32, 19, 25, 315, RoundTo10(now), 8),
        Manual = new ManualWeather(34, 15, 30, 315, RoundTo10(now), 9, new ManualChangeInput(true, 3, 40, 225, 25, 40)),
        DurationH = 6,
        Online = true,
    };

    private static JsonObject ToJson(SetupState s) => (JsonObject)JsonSerializer.SerializeToNode(s, Prefs.Json)!;

    /// <summary>What is kept between sessions: not the GPS fix, and the times are refreshed.</summary>
    public static JsonObject Persistable(SetupState s)
    {
        var o = ToJson(s with
        {
            ManualText = MapsLink.RememberableText(s.ManualText),
            ManualName = "",
            Belt = s.Belt with { Time = 0 },
            Manual = s.Manual with { Start = 0 },
        });
        foreach (var key in new[] { "gps", "pastTime", "forecastTime", "presetStart" }) o.Remove(key);
        return o;
    }

    // Take the saved values that have the type of the default; anything else keeps the default.
    private static void Merge(JsonObject into, JsonObject saved)
    {
        foreach (var (key, value) in saved)
        {
            var target = into[key];
            if (target is JsonObject inner)
            {
                if (value is JsonObject o) Merge(inner, o);
            }
            else if (target is not null && value is not null && SameKind(target.GetValueKind(), value.GetValueKind()))
            {
                into[key] = value.DeepClone();
            }
        }
    }

    private static bool SameKind(JsonValueKind a, JsonValueKind b) => a == b || (a is JsonValueKind.True or JsonValueKind.False && b is JsonValueKind.True or JsonValueKind.False);

    /// <summary>A saved partial state over the defaults, ignoring values that are not valid.</summary>
    public static SetupState RestoreSetup(JsonObject? saved, double now)
    {
        var d = DefaultSetup(now);
        if (saved is null) return d;
        var merged = ToJson(d);
        var copy = (JsonObject)saved.DeepClone();
        foreach (var key in new[] { "gps", "pastTime", "forecastTime", "presetStart" }) copy.Remove(key);
        if ((copy["belt"] as JsonObject) is { } savedBelt) savedBelt.Remove("time");
        if ((copy["manual"] as JsonObject) is { } savedManual) savedManual.Remove("start");

        void Word<T>(string key) where T : struct, Enum
        {
            if (copy[key] is { } v && !Enum.GetNames<T>().Any(n => v.GetValueKind() == JsonValueKind.String && JsonNamingPolicy.CamelCase.ConvertName(n) == v.GetValue<string>())) copy.Remove(key);
        }

        Word<WhereMode>("where");
        Word<Detail>("detail");
        Word<WeatherChoice>("weather");
        double duration = d.DurationH;
        if (copy["durationH"] is JsonValue hours)
        {
            var text = hours.GetValueKind() == JsonValueKind.String ? hours.GetValue<string>() : hours.ToJsonString();
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var h) && h != 0) duration = h;
        }

        copy.Remove("durationH");
        if (copy["extentKm"] is JsonValue km && !(km.GetValueKind() == JsonValueKind.Number && EXTENTS_KM.Any(e => km.ToJsonString() == e.ToString(CultureInfo.InvariantCulture)))) copy.Remove("extentKm");
        Merge(merged, copy);
        var s = merged.Deserialize<SetupState>(Prefs.Json)!;
        var manualText = MapsLink.RememberableText(s.ManualText);
        var where = s.Where == WhereMode.Gps ? WhereMode.Demo : s.Where; // a fix is needed again
        // "The box" with nothing usable in it would come back with nothing chosen.
        if (where == WhereMode.Manual && manualText.Length == 0) where = WhereMode.Demo;
        // A form saved by 0.9.0 or before can hold a day of another area: the area is what the person chose, so the day follows it.
        return DayOfPlace(s with
        {
            DemoSiteId = DemoSiteList.DEMO_SITES.Any(x => x.Id == s.DemoSiteId) ? s.DemoSiteId : d.DemoSiteId,
            Gps = null,
            Where = where,
            ManualText = manualText,
            ManualName = "",
            PresetId = Content.WEATHER_PRESETS.Any(p => p.Id == s.PresetId) ? s.PresetId : d.PresetId,
            ReplayId = Content.REPLAYS.Any(r => r.Id == s.ReplayId) ? s.ReplayId : d.ReplayId,
            DurationH = (int)Math.Min(12, Math.Max(1, JsRound(duration))),
        });
    }

    /// <summary>Approximate ground elevation (m) of the demo sites, for the psychrometer pressure.</summary>
    private static readonly Dictionary<string, double> DemoElevation = new(StringComparer.Ordinal)
    {
        ["katoomba"] = 950,
        ["grose"] = 900,
        ["tomah"] = 800,
        ["kanangra"] = 1150,
        ["thredbo"] = 1450,
        ["gospers"] = 550,
        ["budawangs"] = 450,
        ["barrington"] = 1250,
        ["warrumbungles"] = 650,
    };

    public static double ApproxElevation(SetupState s) => s.Where == WhereMode.Demo ? DemoElevation.GetValueOrDefault(s.DemoSiteId, 600) : 600;

    /// <summary>Belt-kit RH from the two bulbs, corrected for elevation (NaN if the readings are inconsistent).</summary>
    public static double BeltRh(double dry, double wet, double elevationM = 0) =>
        WeatherCalc.RelativeHumidityFromWetBulb(dry, wet, WeatherCalc.PressureAtElevation(elevationM));

    /// <summary>
    /// Whether the historic day chosen belongs to the place chosen. A run of a historic day is always built where that fire was, so a day of
    /// another place would open that other place. The TypeScript let that through (0.8.0, 0.9.0): every area opened Katoomba, the first day of the list.
    /// </summary>
    public static bool ReplayFitsPlace(SetupState s) =>
        s.Where == WhereMode.Demo && Content.REPLAYS.Any(r => r.Id == s.ReplayId && r.SiteId == s.DemoSiteId);

    /// <summary>The form with a demo area chosen; with historic weather the day becomes one of that area, when it has one.</summary>
    public static SetupState WithSite(SetupState s, string id) => DayOfPlace(s with { Where = WhereMode.Demo, DemoSiteId = id });

    /// <summary>The form with a weather source chosen; historic weather starts on a day of the area chosen, when it has one.</summary>
    public static SetupState WithWeather(SetupState s, WeatherChoice weather) => DayOfPlace(s with { Weather = weather });

    /// <summary>The form with a historic day chosen: the place becomes the area where that fire was.</summary>
    public static SetupState WithReplay(SetupState s, ReplayOption replay) => s with { ReplayId = replay.Id, Where = WhereMode.Demo, DemoSiteId = replay.SiteId };

    private static SetupState DayOfPlace(SetupState s)
    {
        if (s.Weather != WeatherChoice.Replay || s.Where != WhereMode.Demo || ReplayFitsPlace(s)) return s;
        var day = Content.REPLAYS.FirstOrDefault(r => r.SiteId == s.DemoSiteId);
        return day is null ? s : s with { ReplayId = day.Id };
    }

    public static SetupCentre ResolveCentre(SetupState s)
    {
        if (s.Where == WhereMode.Demo)
        {
            var site = DemoSiteList.DEMO_SITES.FirstOrDefault(x => x.Id == s.DemoSiteId);
            return site is null ? new SetupCentre(Error: "Pick a demo site.") : new SetupCentre(site.Centre, site.Id, site.Name);
        }

        if (s.Where == WhereMode.Gps)
        {
            return s.Gps is null ? new SetupCentre(Error: "No location yet — tap “Use my location”.") : new SetupCentre(s.Gps.Position, Name: "My location");
        }

        var p = MapsLink.ParseLocationText(s.ManualText);
        if (p is not LocationFound found)
        {
            var message = p is LocationFailed { Reason: not (FailReason.Empty or FailReason.NotRecognised) } f
                ? f.Message
                : p is LocationNeedsNetwork n ? n.Message : "Paste a Google Maps link or enter coordinates such as -33.715, 150.285.";
            return new SetupCentre(Error: message);
        }

        var name = s.ManualName.Trim();
        return new SetupCentre(found.Position, Name: name.Length > 0 ? name : "Your location");
    }

    /// <summary>Said when the weather is a historic day and the place chosen has none.</summary>
    public const string NO_DAY_HERE = "There is no historic fire day for this place. Pick a day from the list, which moves the area to that fire, or another weather source.";

    /// <summary>Why the form cannot be built (empty: it can). <paramref name="desktop"/> refuses a finer level an area cannot take.</summary>
    public static List<string> ValidateSetup(SetupState s, double now, ISetupDesktop? desktop = null)
    {
        var errs = new List<string>();
        var c = ResolveCentre(s);
        if (c.Error is not null) errs.Add(c.Error);
        if (desktop?.ChosenDetailRefusal(s.ExtentKm) is { } refused) errs.Add(refused);
        if (s.Weather == WeatherChoice.Replay && !ReplayFitsPlace(s)) errs.Add(NO_DAY_HERE);
        if (s.Weather == WeatherChoice.Past && s.PastTime > now) errs.Add("A past date must be before now.");
        if (s.Weather == WeatherChoice.Forecast && (s.ForecastTime < now - 3600_000 || s.ForecastTime > now + 16d * 24 * 3600_000)) errs.Add("Forecast start must be within the next 16 days.");
        if (s.Weather == WeatherChoice.Belt)
        {
            if (!double.IsFinite(BeltRh(s.Belt.Dry, s.Belt.Wet))) errs.Add("Wet bulb must not read warmer than the dry bulb.");
            if (!(s.Belt.WindKmh >= 0)) errs.Add("Enter the wind speed.");
        }

        if (s.Weather == WeatherChoice.Manual)
        {
            var m = s.Manual;
            if (!(m.Rh >= 1 && m.Rh <= 100)) errs.Add("Humidity must be 1–100 %.");
            if (!double.IsFinite(m.Temperature)) errs.Add("Enter the temperature.");
            if (!(m.WindKmh >= 0)) errs.Add("Enter the wind speed.");
        }

        return errs;
    }

    /// <summary>Start of a preset's canonical day and hour in the year of <paramref name="now"/> at a longitude; null if unknown.</summary>
    public static double? PresetStart(string presetId, double lon, double now)
    {
        var p = Content.WEATHER_PRESETS.FirstOrDefault(x => x.Id == presetId);
        if (p is null) return null;
        var year = DateTimeOffset.FromUnixTimeMilliseconds((long)now).Year;
        double day = new DateTimeOffset(year, p.Month, p.Day, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var start = day + (p.StartHour - lon / 15) * 3.6e6; // LMST to UTC
        // Rounded to 10 min so the clock starts on a round local time.
        return JsRound(start / 600_000) * 600_000;
    }

    public static ScenarioRequest BuildRequest(SetupState s, PerformanceMode performance, double now, ISetupDesktop? desktop = null) =>
        Request(s, performance, null, now, desktop);

    /// <summary>The settings give the display step and the solver step limit of the engine; a bare mode leaves its defaults.</summary>
    public static ScenarioRequest BuildRequest(SetupState s, Settings settings, double now, ISetupDesktop? desktop = null) =>
        Request(s, settings.Performance, settings, now, desktop);

    private static ScenarioRequest Request(SetupState s, PerformanceMode performance, Settings? settings, double now, ISetupDesktop? desktop)
    {
        var c = ResolveCentre(s);
        if (c.Error is not null) throw new InvalidOperationException(c.Error);
        var centre = c.Centre!;
        double hours = s.DurationH;
        Contracts.WeatherMode weather;
        switch (s.Weather)
        {
            case WeatherChoice.Now:
                weather = new Contracts.WeatherMode.Now();
                break;
            case WeatherChoice.Past:
                weather = new Contracts.WeatherMode.Past(s.PastTime);
                break;
            case WeatherChoice.Forecast:
                weather = new Contracts.WeatherMode.Forecast(s.ForecastTime);
                break;
            case WeatherChoice.Preset:
                // Presets start on their canonical day and hour, so sun angle, curing and rating match the design.
                var start0 = PresetStart(s.PresetId, centre.Lon, now) ?? (s.PresetStart != 0 ? s.PresetStart : RoundTo10(now));
                weather = new Contracts.WeatherMode.Preset(s.PresetId, start0);
                break;
            case WeatherChoice.Replay:
                weather = new Contracts.WeatherMode.Replay(s.ReplayId);
                break;
            case WeatherChoice.Belt:
                var b = s.Belt;
                weather = new Contracts.WeatherMode.Manual(WeatherSeriesHelpers.ManualSeries(
                    new ManualWeatherInput(centre, b.Time != 0 ? b.Time : RoundTo10(now), hours, b.Dry, BeltRh(b.Dry, b.Wet, ApproxElevation(s)), b.WindKmh, b.WindDir)
                    {
                        DroughtFactor = b.DroughtFactor,
                        Kind = WeatherSourceKind.BeltKit,
                    }));
                break;
            default:
                var m = s.Manual;
                var start = m.Start != 0 ? m.Start : RoundTo10(now);
                weather = new Contracts.WeatherMode.Manual(WeatherSeriesHelpers.ManualSeries(
                    new ManualWeatherInput(centre, start, hours, m.Temperature, m.Rh, m.WindKmh, m.WindDir)
                    {
                        DroughtFactor = m.DroughtFactor,
                        Change = m.Change.Enabled
                            ? new ManualChange(start + m.Change.AfterHours * 3600_000, m.Change.WindKmh, m.Change.WindDir, m.Change.Temperature, m.Change.Rh)
                            : null,
                    }));
                break;
        }

        var prof = SettingsModel.PerformanceProfileOf(performance);
        var options = SimOptions.Default();
        options.FireCellSize = DetailCellM(s.Detail);
        options.MaxEmbers = prof.MaxEmbers;
        // Fast is the fast tier (2-D wind, no 3-D atmosphere): the quick option the engine really has.
        options.Tier = s.Detail == Detail.Fast ? TierRequest.Fast : TierOf(prof.Tier);
        if (settings is not null)
        {
            options.SnapshotInterval = settings.TimeStep;
            options.MaxStepS = settings.SolverStep;
        }

        var req = new ScenarioRequest
        {
            Name = c.Name,
            Centre = centre,
            Extent = s.ExtentKm * 1000,
            Weather = weather,
            Duration = hours * 3600,
            Online = s.Online,
            Options = options,
            DemoSiteId = c.DemoSiteId,
            // The builder converts the belt readings itself; the manual series above gives the drought inputs.
            BeltKit = s.Weather == WeatherChoice.Belt
                ? [new BeltKitInput(s.Belt.Dry, s.Belt.Wet, s.Belt.WindKmh, s.Belt.WindDir, s.Belt.Time != 0 ? s.Belt.Time : RoundTo10(now))]
                : null,
        };
        // Desktop detail: only while the desktop is the engine chosen.
        return desktop?.ChosenDetail is { } level ? desktop.ApplyDetail(req, level) : req;
    }

    public static TierRequest? TierOf(QualityTier? tier) => tier switch
    {
        QualityTier.Fast => TierRequest.Fast,
        QualityTier.Standard => TierRequest.Standard,
        QualityTier.High => TierRequest.High,
        _ => null,
    };

    public static string DetailHint(int extentKm, Detail detail, TierRequest? tier = null)
    {
        double extentM = extentKm * 1000;
        var t = detail == Detail.Fast ? TierRequest.Fast : tier;
        var built = BuiltFireCell(extentM, DetailCellM(detail), t);
        var n = JsRound(extentM / built.CellM);
        var cells = n * n;
        var count = cells >= 1e5 ? $"{JsRound(cells / 1000).ToString(CultureInfo.InvariantCulture)}k" : cells.ToString("#,##0", CultureInfo.InvariantCulture);
        var why = built.Coarsened ? $" (20 m needs an area of {(HIGH_DETAIL_MAX_EXTENT_M / 1000).ToString(CultureInfo.InvariantCulture)} km or less)" : detail == Detail.Fast ? ", simple 2-D wind" : "";
        return $"{built.CellM.ToString(CultureInfo.InvariantCulture)} m cells · {count} cells{why}";
    }

    /// <summary>The fire grid the builder will really make (buildRequest and the builder apply the same rule).</summary>
    public static DetailCellInfo DetailCell(int extentKm, Detail detail, TierRequest? tier = null, DesktopDetailLevel? desktop = null)
    {
        double extentM = extentKm * 1000;
        var t = detail == Detail.Fast ? TierRequest.Fast : tier;
        var built = BuiltFireCell(extentM, DetailCellM(detail), t, desktop);
        var n = JsRound(extentM / built.CellM);
        return new(built.CellM, n, n * n, built.Coarsened, t == TierRequest.Fast, t is null or TierRequest.Auto);
    }

    /// <summary>The line under the detail chips of Setup (screens/setup.ts renderArea).</summary>
    public static string DetailNote(DetailCellInfo c)
    {
        var why = c.Coarsened ? " 20 m needs an area of 6 km or less." : "";
        return string.Create(CultureInfo.InvariantCulture, $"{c.CellM} m cells, {c.N} × {c.N} = {c.Cells:#,##0} cells, {WindHint(c)}.{why} Finer cells show gullies and cliffs better but run slower.");
    }

    public static string WindHint(DetailCellInfo c)
    {
        if (c.TwoD) return "simple 2-D surface wind";
        return c.WindAuto ? $"a 3-D wind, or a simple 2-D surface wind if this {ThisDevice.Noun} is far too slow for it (decided when the run starts)" : "3-D wind";
    }

    /// <summary>Chip labels of the detail picker: each names the cell size that option really builds.</summary>
    public static IReadOnlyList<Option<Detail>> DetailChoices(int extentKm, TierRequest? tier = null, DesktopDetailLevel? desktop = null) =>
        new[] { Detail.Fast, Detail.Normal, Detail.Detailed }.Select(value =>
        {
            var c = DetailCell(extentKm, value, tier, desktop);
            return new Option<Detail>(value, $"{DetailLabel(value)} · {c.CellM.ToString(CultureInfo.InvariantCulture)} m{(c.TwoD ? " 2-D" : "")}");
        }).ToList();

    public static readonly IReadOnlyList<int> DURATION_CHOICES_H = [1, 2, 3, 6, 9, 12];

    /// <summary>The chips of durations; a saved whole hour 1-12 that is not one of them is offered too.</summary>
    public static IReadOnlyList<int> DurationChoices(int current) => DURATION_CHOICES_H.Append(current).Distinct().Where(h => h is >= 1 and <= 12).Order().ToList();

    // ── planned data ("Data for this run") ──

    // src/core/datasets.ts formatBytes and isoDate. Fs.Solver.Core.Datasets is not ported yet: then call it and delete these.
    public static string FormatBytes(double? bytes)
    {
        if (bytes is not { } b || !double.IsFinite(b) || b <= 0) return "0 B";
        if (b < 1000) return $"{JsRound(b).ToString(CultureInfo.InvariantCulture)} B";
        string[] units = ["KB", "MB", "GB", "TB"];
        var v = b / 1000;
        var u = 0;
        while (JsRound(v * 10) / 10 >= 1000 && u < units.Length - 1)
        {
            v /= 1000;
            u++;
        }

        return $"{(JsRound(v * 10) / 10).ToString("F1", CultureInfo.InvariantCulture)} {units[u]}";
    }

    public static string IsoDate(double? ms) =>
        ms is { } t && double.IsFinite(t) && t > 0 ? DateTimeOffset.FromUnixTimeMilliseconds((long)t).ToString("yyyy'-'MM'-'dd", CultureInfo.InvariantCulture) : "";

    [GeneratedRegex(@"\s*\(.*$")]
    private static partial Regex Parenthesis();

    /// <summary>The part of a provider name before a parenthesis.</summary>
    public static string ShortProvider(string name)
    {
        var s = Parenthesis().Replace(name, "").Trim();
        return s.Length > 0 ? s : name;
    }

    // src/core/datasets.ts isSubstitute (same note as FormatBytes).
    private static bool IsSubstitute(DatasetRecord r) => r.Status is DatasetStatus.Fallback or DatasetStatus.Unavailable or DatasetStatus.Partial;

    /// <summary>A substitute planned because there is no signal, not because the data do not exist here.</summary>
    private static bool OfflineSubstitute(DatasetRecord r) =>
        IsSubstitute(r) && r.Origin != DatasetOrigin.Bundled && (r.FallbackReason ?? "").Contains("offline", StringComparison.OrdinalIgnoreCase);

    public static PlanRow PlanRowOf(DatasetRecord r, bool online)
    {
        var p = r.Plan;
        var exact = p is not null && p.LowBytes == p.HighBytes;
        var net = p?.NetworkBytes ?? 0;
        var bytes = net > 0 ? net : r.Sizes.TransferredBytes;
        var size = bytes > 0 ? $"{(exact && net == 0 ? "" : "≈ ")}{FormatBytes(bytes)}" : "";
        PlanBadge badge;
        if (!online && OfflineSubstitute(r)) badge = PlanBadge.Plain("watch", "Not available offline");
        else if (r.Status == DatasetStatus.Unavailable) badge = PlanBadge.Plain("neutral", "Not available here");
        else if (r.Status == DatasetStatus.Fallback) badge = PlanBadge.Chip("synthetic", "Estimated instead");
        else
            badge = r.Origin switch
            {
                DatasetOrigin.Bundled => PlanBadge.Chip("bundled", "Bundled"),
                DatasetOrigin.Cache or DatasetOrigin.AreaPack => PlanBadge.Chip("saved", "Saved on device"),
                DatasetOrigin.Live => PlanBadge.Chip("live", "Live"),
                DatasetOrigin.User => PlanBadge.Chip("user", "Entered by you"),
                DatasetOrigin.Preset => PlanBadge.Chip("synthetic", "Designed"),
                DatasetOrigin.Synthetic => PlanBadge.Chip("synthetic", "Made up"),
                DatasetOrigin.Derived => PlanBadge.Plain("neutral", "Worked out"),
                _ => PlanBadge.Plain("neutral", "Not needed"),
            };
        var note = IsSubstitute(r) && !string.IsNullOrEmpty(r.FallbackReason) ? r.FallbackReason : null;
        return new PlanRow(r.Id, r.Role, r.Title, ShortProvider(r.Provider.Name), badge, size, note);
    }

    /// <summary>Badge, provider and measured size of a built record, for the final list of the Building screen.</summary>
    public static BuiltRow BuiltRowOf(DatasetRecord r)
    {
        var z = r.Sizes;
        var size = z.TransferredBytes > 0 ? $"{((z.NetworkUnmeasuredBytes ?? 0) > 0 ? "up to " : "")}{FormatBytes(z.TransferredBytes)}" : "";
        PlanBadge badge;
        if (r.Status is DatasetStatus.Unavailable or DatasetStatus.Skipped) badge = PlanBadge.Plain("neutral", r.Status == DatasetStatus.Skipped ? "Not used" : "Not available");
        else if (r.Status == DatasetStatus.Fallback) badge = PlanBadge.Chip("synthetic", "Estimated instead");
        else
            badge = r.Origin switch
            {
                DatasetOrigin.Live => PlanBadge.Chip("live", "Live"),
                DatasetOrigin.Cache or DatasetOrigin.AreaPack => PlanBadge.Chip("saved", "Saved on device"),
                DatasetOrigin.Bundled => PlanBadge.Chip("bundled", "Bundled"),
                DatasetOrigin.User => PlanBadge.Chip("user", "Entered by you"),
                DatasetOrigin.Preset => PlanBadge.Chip("synthetic", "Designed"),
                DatasetOrigin.Synthetic => PlanBadge.Chip("synthetic", "Made up"),
                DatasetOrigin.Derived => PlanBadge.Plain("neutral", "Worked out"),
                _ => PlanBadge.Plain("neutral", "Not obtained"),
            };
        return new BuiltRow(ShortProvider(r.Provider.Name), badge, size);
    }

    /// <summary>Totals line and offline warnings of a plan. Download sizes are the uncompressed answers (an upper bound).</summary>
    public static PlanTotals PlanSummary(IEnumerable<DatasetRecord> records, bool online)
    {
        double net = 0;
        double onDevice = 0;
        var needSignal = new List<string>();
        var substitutes = new List<string>();
        static string Name(DatasetRecord r) => r.Role == DatasetRole.Context ? "roads, homes and place names" : r.Title;
        static void AddOnce(List<string> xs, string x)
        {
            if (!xs.Contains(x)) xs.Add(x);
        }

        foreach (var r in records)
        {
            var p = r.Plan;
            if (p is null) continue;
            net += p.NetworkBytes;
            if (p.NetworkBytes == 0) onDevice += r.Sizes.TransferredBytes;
            if (!p.OfflineOk && !(!online && OfflineSubstitute(r))) AddOnce(needSignal, Name(r));
            if (!online && OfflineSubstitute(r)) AddOnce(substitutes, Name(r));
        }

        var offlineOk = needSignal.Count == 0 && substitutes.Count == 0;
        var download = net > 0 ? $"≈ {FormatBytes(net)} to download" : "Nothing to download";
        var warnings = new List<string>();
        if (!online && substitutes.Count > 0) warnings.Add($"Offline: no data for {ListWords(substitutes)}; the app uses estimates instead. Save the area while you have a signal to use the real data.");
        if (online && needSignal.Count > 0) warnings.Add($"Needs a signal for {ListWords(needSignal)}. Save the area for offline use first if you will have no coverage.");
        var offline = online ? $"Works offline: {(offlineOk ? "yes" : "no")}" : substitutes.Count > 0 ? "Offline, with estimates" : "Works offline: yes";
        return new PlanTotals(onDevice > 0 && net > 0 ? $"{download} · {FormatBytes(onDevice)} on the {ThisDevice.Noun}" : download, offline, offlineOk, warnings);
    }

    private static string ListWords(IReadOnlyList<string> xs)
    {
        var lower = xs.Select(x => x.Length > 0 ? char.ToLowerInvariant(x[0]) + x[1..] : x).ToList();
        return lower.Count <= 1 ? lower.FirstOrDefault() ?? "" : $"{string.Join(", ", lower.Take(lower.Count - 1))} and {lower[^1]}";
    }
}
