// The Data sets screen's view model (no page, no I/O). From src/ui/screens/datasetsModel.ts. Never "undefined", "NaN" or
// "Infinity" in a string; a missing field is left out, never shown as a zero; a download whose compressed size was not
// reported is "up to"; planned sizes are "≈"; data that were not used say so.
using System.Globalization;
using System.Text.RegularExpressions;
using Fs.Solver;
using D = Fs.Solver.Core.Datasets;

namespace Fs.App;

// ───────────── the storage report of data/storage.ts, as far as the screen reads it ─────────────

public sealed record PlaceBytes(string Label, double Bytes);

public sealed record CacheReport(string Kind, string Title, string What, double Bytes, int Entries, double? Oldest, double? Newest, PlaceBytes[] Places);

public sealed record PackReport(string Id, string Name, double Bytes, double CreatedAt, int Items, double? ExtentM, double Lat, double Lon);

public sealed record BundledSiteReport(string Id, string Name, double Bytes, string? CapturedOn);

public sealed record BundledReport(bool Available, double TotalBytes, double ReplaysBytes, BundledSiteReport[] Sites);

public sealed record PhoneStorage(
    double OnDeviceBytes, BundledReport Bundled, CacheReport[] Caches, double CacheBytes, PackReport[] Packs, double PackBytes,
    (double UsageBytes, double QuotaBytes)? BrowserEstimate, string[] Warnings, string[] Notes);

// ───────────── what the screen draws ─────────────

public sealed record OriginClassInfo(string Label, string Colour, string Gloss);
public sealed record OriginChipModel(string Cls, string Label);
public sealed record StatusChipModel(string Label, string Tone, bool NotUsed);
public sealed record OriginMixPart(string Cls, double Share, string Label, string Text);
/// <summary>Basis is "cells" or "datasets".</summary>
public sealed record OriginMixModel(string Basis, OriginMixPart[] Parts, string Caption, string Label);
public sealed record HeaderStat(string Id, string Prefix, string Value, string Unit, string Caption);
/// <summary>Mode is "built", "planned" or "empty".</summary>
public sealed record SummaryHeaderModel(string Mode, string Title, string Sentence, HeaderStat[] Stats, string[] Notes);
public sealed record Freshness(string[] Lines, bool WeatherStale);
public sealed record FallbackNoteModel(string Id, string Title, string Status, string Reason);
public sealed record Fact(string Key, string Value, string? Note = null);
public sealed record FilterModel(string Id, string Label, int Count);
public sealed record ListSection(string Title, DatasetRole? Role, DatasetRecord[] Records);
public sealed record RowSection(string Title, DatasetRowModel[] Rows);

public sealed record DatasetRowModel(
    string Id, string Title, string Provider, string Icon, OriginChipModel? Origin, StatusChipModel? Status, bool NotUsed, string Reason,
    string Resolution, string Size, string SizeLabel, string Memory, double Fraction, double[]? Spark, string SparkLabel, bool Estimate, string Label);

public sealed record SizePart(string Id, string Label, double Bytes, string Colour);
public sealed record SizeBar(string Label, double Bytes, string Text);
public sealed record SizeBreakdown(Fact[] Facts, SizePart[] Parts, SizeBar[] Bars);
public sealed record DistributionBar(double Share, double Height, string Label, string? Colour = null);
public sealed record DistributionAxis(string Lo, string Hi);
public sealed record DistributionModel(string Kind, string Title, DistributionBar[] Bars, DistributionAxis? Axis, string Caption, string Label);
public sealed record EvidenceModel(EvidenceLevel Level, string Title, string Tone, string Gloss, string Note, string SpecRef);
public sealed record PartFact(string Label, string Value, string Note);

/// <summary>A layer a data set can be shown on (worded by the layer catalog of the map, bridge datasetTargets).</summary>
public sealed record ShowTarget(string Kind, string Label, string LayerTitle, ShowLayerTarget Target, bool Ok, string Reason);

public sealed record MemoryItemModel(string Id, string Label, double Bytes, string Text, string Formula, string Note, double Fraction);
public sealed record MemoryGroupModel(MemoryWhere Where, string Title, string Gloss, double Bytes, string Text, string Colour, MemoryItemModel[] Items);
public sealed record MemoryModelView(string Total, double TotalBytes, MemoryGroupModel[] Groups, string[] Notes);

public sealed record CacheRow(string Kind, string Title, string What, string Size, double Bytes, string Entries, string Dates, string Places, double Fraction);
public sealed record PackRow(string Id, string Name, string Size, double Bytes, string Created, string Items, string Area, double Fraction);
public sealed record SiteRow(string Id, string Name, string Size, double Bytes, string Captured, double Fraction);
public sealed record BundledRows(string Total, bool Available, SiteRow[] Sites, string Replays);
public sealed record QuotaModel(string Text, double Fraction, string Tone);
public sealed record StorageModel(string Headline, BundledRows Bundled, CacheRow[] Caches, PackRow[] Packs, QuotaModel? Quota, string[] Warnings, string[] Notes);

public sealed record DatasetTerm(string Term, string Text);
public sealed record DatasetGlossary(DatasetTerm[] Origins, DatasetTerm[] Evidence, DatasetTerm[] Resolution, DatasetTerm[] Sizes);

public static partial class DatasetsModel
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static bool IsNum(double? v) => v is { } x && double.IsFinite(x);
    private static string N(double v) => JsText.Number(v);
    private static double Round(double v) => Math.Floor(v + 0.5);
    private static double Or(double? v) => v ?? 0;

    [GeneratedRegex("^(undefined|null|NaN|-?Infinity)$")]
    private static partial Regex BrokenRe();

    /// <summary>Text that never shows a broken value: "" for a missing or non-finite one, the trimmed text otherwise.</summary>
    public static string Clean(string? v)
    {
        var s = v?.Trim() ?? "";
        return BrokenRe().IsMatch(s) ? "" : s;
    }

    public static string Clean(double? v) => IsNum(v) ? N(v!.Value) : "";

    /// <summary>"2.3 MB" split into number and unit; 0 gives ("0", "B").</summary>
    public static (string Value, string Unit) SplitBytes(double? bytes)
    {
        var parts = D.FormatBytes(bytes ?? 0).Split(' ');
        return (parts[0], parts.Length > 1 ? parts[1] : "B");
    }

    /// <summary>Metres as "30 m", "1.19 m", "2.5 km".</summary>
    public static string FormatMetres(double? m)
    {
        if (!IsNum(m) || m <= 0) return "";
        var v = m!.Value;
        if (v >= 1000) return $"{N(Round(v / 100) / 10)} km";
        return v >= 10 ? $"{N(Round(v))} m" : $"{N(Round(v * 100) / 100)} m";
    }

    private static readonly string[] Months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    [GeneratedRegex(@"^([0-9]{4})(?:-([0-9]{2})(?:-([0-9]{2}))?)?$")]
    private static partial Regex IsoDayRe();

    [GeneratedRegex(@"\b([0-9]{4})(?:-([0-9]{2})(?:-([0-9]{2}))?)?\b")]
    private static partial Regex CapturedRe();

    /// <summary>An ISO date or partial date as "29 Sep 2026", "Sep 2026", "2016"; "" otherwise.</summary>
    public static string FormatIsoDay(string? iso)
    {
        var m = IsoDayRe().Match(Clean(iso));
        if (!m.Success) return "";
        var month = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, Inv) : 0;
        var mo = month is >= 1 and <= 12 ? Months[month - 1] : null;
        if (m.Groups[2].Success && mo is null) return "";
        if (m.Groups[3].Success) return $"{int.Parse(m.Groups[3].Value, Inv)} {mo} {m.Groups[1].Value}";
        return mo is not null ? $"{mo} {m.Groups[1].Value}" : m.Groups[1].Value;
    }

    private static DateTime? Zoned(double? ms, string tz)
    {
        if (!IsNum(ms) || ms <= 0) return null;
        return Format.Local(ms!.Value, tz);
    }

    /// <summary>Epoch ms as "30 Sep 2026" in a time zone; "" when not a time.</summary>
    public static string FormatDay(double? ms, string tz = "Australia/Sydney") =>
        Zoned(ms, tz) is { } t ? $"{t.Day} {Months[t.Month - 1]} {t.Year}" : "";

    /// <summary>Epoch ms as "30 Sep 2026, 16:10" in a time zone; "" when not a time.</summary>
    public static string FormatDayTime(double? ms, string tz = "Australia/Sydney") =>
        Zoned(ms, tz) is { } t ? $"{t.Day} {Months[t.Month - 1]} {t.Year}, {t.ToString("HH':'mm", Inv)}" : "";

    /// <summary>How long ago, in words.</summary>
    public static string FormatAgo(double thenMs, double nowMs)
    {
        if (!double.IsFinite(thenMs) || !double.IsFinite(nowMs) || thenMs <= 0) return "";
        var h = Math.Max(0, (nowMs - thenMs) / 3.6e6);
        if (h < 1.0 / 60) return "just now";
        if (h < 1) return $"{N(Round(h * 60))} min ago";
        return h < 48 ? $"{N(Round(h))} h ago" : $"{N(Round(h / 24))} days ago";
    }

    /// <summary>A count whose thousands never break across lines.</summary>
    public static string Count(double? n) => D.FormatCount(n).Replace('\u2009', '\u202f');

    private static string Plural(double n, string one, string? many = null) => $"{Count(n)} {(n == 1 ? one : many ?? one + "s")}";

    // ───────────────────────────── origin classes ─────────────────────────────

    public static readonly string[] ORIGIN_CLASS_ORDER = ["live", "saved", "bundled", "synthetic", "user"];

    public static readonly IReadOnlyDictionary<string, OriginClassInfo> ORIGIN_CLASS_INFO = new Dictionary<string, OriginClassInfo>
    {
        ["live"] = new("Live", "ok", "Downloaded from the provider while this model was built."),
        ["saved"] = new("Saved on device", "s4", $"A copy this {ThisDevice.Noun} kept from an earlier download, or an area you saved for offline use."),
        ["bundled"] = new("Bundled with the app", "s1", "Files that ship inside the app (the demo sites), so they work with no signal."),
        ["synthetic"] = new("Estimated or synthetic", "watch", "Worked out, designed or made up by the app where no real data were available."),
        ["user"] = new("Your edits", "s2", "Typed, drawn or chosen by you."),
    };

    /// <summary>Which of the five words an origin is; null for nothing obtained.</summary>
    public static string? OriginClassOf(DatasetOrigin o) => o switch
    {
        DatasetOrigin.Live => "live",
        DatasetOrigin.Cache or DatasetOrigin.AreaPack => "saved",
        DatasetOrigin.Bundled => "bundled",
        DatasetOrigin.Synthetic or DatasetOrigin.Preset or DatasetOrigin.Derived => "synthetic",
        DatasetOrigin.User => "user",
        _ => null,
    };

    public static OriginChipModel? OriginChipOf(DatasetRecord r) => OriginChipOf(r.Origin);

    private static OriginChipModel? OriginChipOf(DatasetOrigin origin)
    {
        var cls = OriginClassOf(origin);
        if (cls is null) return null;
        var label = origin switch
        {
            DatasetOrigin.Preset => "Designed",
            DatasetOrigin.Derived => "Worked out",
            DatasetOrigin.Synthetic => "Made up",
            DatasetOrigin.AreaPack => "Saved area",
            _ => cls == "bundled" ? "Bundled" : ORIGIN_CLASS_INFO[cls].Label,
        };
        return new OriginChipModel(cls, label);
    }

    /// <summary>The status chip of a record, or null when it is simply used.</summary>
    public static StatusChipModel? StatusChipOf(DatasetRecord r) => r.Status switch
    {
        DatasetStatus.Unavailable or DatasetStatus.Skipped => new("Not used", "neutral", true),
        DatasetStatus.Fallback => new(D.StatusTitles[DatasetStatus.Fallback], "watch", false),
        DatasetStatus.Partial => new(D.StatusTitles[DatasetStatus.Partial], "watch", false),
        _ => null,
    };

    /// <summary>Why a record is a substitute or was not used, in the record's words; "" when there is nothing to say.</summary>
    public static string ReasonOf(DatasetRecord r)
    {
        var why = Clean(r.FallbackReason);
        if (why.Length > 0) return why;
        if (r.Status is DatasetStatus.Used or DatasetStatus.User) return "";
        var note = Clean(r.Coverage?.Note);
        return note.Length > 0 ? note : Clean(r.Coverage?.FilledBy);
    }

    private static bool NotUsed(DatasetRecord r) => r.Status is DatasetStatus.Unavailable or DatasetStatus.Skipped;

    /// <summary>Where the data come from, as one stacked bar: by map cells when a summary counts them, else by data sets.</summary>
    public static OriginMixModel OriginMix(IReadOnlyList<DatasetRecord> records, DatasetSummary? summary = null)
    {
        var shares = new Dictionary<string, double>();
        void Add(string? c, double v)
        {
            if (c is not null && double.IsFinite(v) && v > 0) shares[c] = shares.GetValueOrDefault(c) + v;
        }

        var basis = "datasets";
        var cells = summary?.Totals?.CellShareByOrigin;
        if (cells is not null && cells.Values.Any(v => double.IsFinite(v) && v > 0))
        {
            basis = "cells";
            foreach (var (o, v) in cells) Add(OriginClassOf(o), v);
        }
        else
        {
            foreach (var r in records)
            {
                if (r.Role is DatasetRole.Bundle or DatasetRole.Pack || NotUsed(r)) continue;
                Add(OriginClassOf(r.Plan?.LikelyOrigin ?? r.Origin), 1);
            }
        }

        var total = shares.Values.Sum();
        var parts = ORIGIN_CLASS_ORDER.Where(c => shares.GetValueOrDefault(c) > 0).Select(c =>
        {
            var share = total > 0 ? shares[c] / total : 0;
            return new OriginMixPart(c, share, ORIGIN_CLASS_INFO[c].Label, D.FormatPercent(share));
        }).ToArray();
        var caption = basis == "cells"
            ? "Where the map values come from (ground, vegetation, canopy and fire history; share of the model cells)"
            : "Where the data sets come from (share of the data sets used)";
        var label = parts.Length > 0 ? $"{caption}: {string.Join(", ", parts.Select(p => $"{p.Label} {p.Text}"))}" : $"{caption}: nothing yet";
        return new OriginMixModel(basis, parts, caption, label);
    }

    /// <summary>"9 used · 2 partly real · 2 substitutes · 2 not used" (only the counts above zero).</summary>
    public static string StatusCountsLine(IReadOnlyList<DatasetRecord> records)
    {
        int used = 0, partial = 0, fallback = 0, notUsed = 0, user = 0;
        foreach (var r in records)
        {
            if (r.Status == DatasetStatus.Used) used++;
            else if (r.Status == DatasetStatus.Partial) partial++;
            else if (r.Status == DatasetStatus.Fallback) fallback++;
            else if (r.Status == DatasetStatus.User) user++;
            else notUsed++;
        }

        var o = new List<string>();
        if (used > 0) o.Add($"{used} used");
        if (partial > 0) o.Add($"{partial} partly real");
        if (fallback > 0) o.Add($"{fallback} {(fallback == 1 ? "substitute" : "substitutes")}");
        if (user > 0) o.Add($"{user} entered by you");
        if (notUsed > 0) o.Add($"{notUsed} not used");
        return string.Join(" · ", o);
    }

    // ───────────────────────────── summary header ─────────────────────────────

    private static IEnumerable<DatasetRecord> DataRecords(IReadOnlyList<DatasetRecord> records) =>
        records.Where(r => r.Role is not (DatasetRole.Bundle or DatasetRole.Pack));

    public static SummaryHeaderModel SummaryHeader(IReadOnlyList<DatasetRecord> records, DatasetSummary? summary, double? storedOnPhoneBytes = null)
    {
        var planned = records.Count > 0 && records.All(r => r.Plan is not null);
        // Every row of the list counts, so the header and the list agree.
        var n = records.Count;
        var countStat = new HeaderStat("count", "", Count(n), "", n == 1 ? "data set" : "data sets");
        if (planned)
        {
            double net = 0, onDevice = 0;
            foreach (var r in records)
            {
                var p = r.Plan!;
                net += double.IsFinite(p.NetworkBytes) ? p.NetworkBytes : 0;
                if (p.NetworkBytes == 0 && (p.OnDevice || r.Origin == DatasetOrigin.Bundled)) onDevice += r.Sizes.TransferredBytes;
            }

            var (dv, du) = SplitBytes(net);
            var (sv, su) = SplitBytes(onDevice);
            var missing = records.Where(r => r.Plan is { OfflineOk: false }).Select(r => r.Title).ToArray();
            return new SummaryHeaderModel(
                "planned",
                "Planned data for this run",
                $"{Plural(n, "data set")} planned · {(net > 0 ? $"≈ {D.FormatBytes(net)} to download" : "nothing to download")} · {D.FormatBytes(onDevice)} already on this {ThisDevice.Noun}",
                [countStat, new("downloaded", net > 0 ? "≈" : "", dv, du, "to download"), new("stored", "", sv, su, $"already on this {ThisDevice.Noun}")],
                [
                    "Planned before anything is downloaded: ≈ sizes are estimates of the uncompressed answers (the services usually send less); bundled sizes are exact.",
                    missing.Length > 0 ? $"Needs a signal for: {string.Join(", ", missing)}." : $"Works with no signal: everything is on this {ThisDevice.Noun}.",
                ]);
        }

        if (summary is null && records.Count == 0)
        {
            var (ev, eu) = SplitBytes(storedOnPhoneBytes ?? 0);
            return new SummaryHeaderModel(
                "empty",
                "No model built yet",
                $"No model built yet · {D.FormatBytes(storedOnPhoneBytes ?? 0)} stored on this {ThisDevice.Noun}",
                [new("stored", "", ev, eu, $"stored on this {ThisDevice.Noun}")],
                [$"Build a model to see every data set it uses. What the app keeps on this {ThisDevice.Noun} is listed below."]);
        }

        var t = summary?.Totals;
        var network = t?.NetworkBytes ?? records.Sum(r => r.Sizes.NetworkBytes);
        var unmeasured = t is not null ? Or(t.NetworkUnmeasuredBytes) : records.Sum(r => Or(r.Sizes.NetworkUnmeasuredBytes));
        var decoded = t?.NetworkDecodedBytes;
        var memory = t?.MemoryBytes ?? records.Sum(r => Or(r.Sizes.MemoryBytes));
        var stored = t?.StoredBytes ?? records.Sum(r => Or(r.Sizes.StoredOnDeviceBytes));
        var transferred = t?.TransferredBytes ?? records.Sum(r => r.Sizes.TransferredBytes);
        var cached = t?.CachedBytes ?? records.Sum(r => r.Sizes.CachedBytes);
        double requests = t?.Requests ?? records.Sum(r => r.Sizes.Requests);
        var bundled = Math.Max(0, transferred - Math.Min(network, transferred) - cached);
        var upTo = unmeasured > 0;
        var (nv, nu) = SplitBytes(network);
        var (mv, mu) = SplitBytes(memory);
        var (stv, stu) = SplitBytes(stored);
        // Nothing downloaded: the second number says where the bytes came from instead of showing a bare zero.
        (double B, string Caption)? read = network > 0 ? null : cached > 0 ? (cached, "from stored copies, nothing downloaded") : bundled > 0 ? (bundled, "from the app, nothing downloaded") : null;
        var (rv, ru) = read is { } rd ? SplitBytes(rd.B) : (nv, nu);
        var notes = new List<string>();
        if (upTo) notes.Add($"Up to: the {ThisDevice.Noun} did not report the compressed size of {D.FormatBytes(unmeasured)} of the download, so its uncompressed size is counted; the real download was that much or less.");
        if (decoded is { } dec && dec != network && D.FormatBytes(dec) != D.FormatBytes(network)) notes.Add($"{D.FormatBytes(dec)} once uncompressed: the services compress their answers.");
        var from = new List<string>();
        if (network > 0 || (cached > 0 && bundled > 0))
        {
            if (cached > 0 && !(read is { } a && a.B == cached)) from.Add($"{D.FormatBytes(cached)} from copies stored on this {ThisDevice.Noun}");
            if (bundled > 0 && !(read is { } b && b.B == bundled)) from.Add($"{D.FormatBytes(bundled)} from files bundled with the app");
        }

        if (from.Count > 0) notes.Add($"Also read: {string.Join(" and ", from)}.");
        if (requests > 0) notes.Add($"{Plural(requests, "request or file read", "requests and file reads")}{(summary is { BuildDurationMs: > 0 } ? $"; the build took {D.FormatDuration(summary.BuildDurationMs)}" : "")}.");
        var name = Clean(summary?.ScenarioName);
        return new SummaryHeaderModel(
            "built",
            name.Length > 0 ? name : "This model",
            $"{Plural(n, "data set")} · {(upTo ? "up to " : "")}{D.FormatBytes(network)} downloaded · {D.FormatBytes(memory)} in memory · {D.FormatBytes(stored)} newly saved on this {ThisDevice.Noun}",
            [
                countStat,
                new("downloaded", upTo ? "up to" : "", rv, ru, read?.Caption ?? "downloaded"),
                new("memory", "", mv, mu, "data in memory"),
                new("stored", "", stv, stu, $"newly saved on this {ThisDevice.Noun}"),
            ],
            [.. notes]);
    }

    // ───────────────────────────── freshness, fallbacks, model, recipe ─────────────────────────────

    /// <summary>Every date in a published capture string, as ISO pieces.</summary>
    public static string[] CapturedDates(string? s) =>
        CapturedRe().Matches(Clean(s)).Select(m => m.Value).Where(d => FormatIsoDay(d) != "").ToArray();

    [GeneratedRegex("past|archive|historical", RegexOptions.IgnoreCase)]
    private static partial Regex PastRe();

    public static Freshness Freshness(IReadOnlyList<DatasetRecord> records, DatasetSummary? summary, double nowMs, string tz = "Australia/Sydney")
    {
        var lines = new List<string>();
        (string D, string Title)? newest = null, oldest = null;
        foreach (var r in DataRecords(records))
        {
            if (NotUsed(r)) continue;
            // The weather has its own line below: its dates are the days the series covers.
            if (r.Role is DatasetRole.Weather or DatasetRole.UpperAir) continue;
            foreach (var d in CapturedDates(r.Vintage?.CapturedOn))
            {
                if (newest is null || string.CompareOrdinal(d, newest.Value.D) > 0) newest = (d, r.Title);
                if (oldest is null || string.CompareOrdinal(d, oldest.Value.D) < 0) oldest = (d, r.Title);
            }
        }

        if (newest is { } nw && oldest is { } od && nw.D != od.D) lines.Add($"Newest data captured {FormatIsoDay(nw.D)} ({nw.Title}); oldest {FormatIsoDay(od.D)} ({od.Title}).");
        else if (newest is { } only) lines.Add($"Data captured {FormatIsoDay(only.D)} ({only.Title}).");
        var weatherStale = false;
        var w = records.FirstOrDefault(r => r.Id == "weather");
        if (w is not null && w.Plan is null)
        {
            if (w.Origin == DatasetOrigin.Preset) lines.Add("Weather: a day designed by the app, not a forecast or an observation.");
            else if (w.Origin == DatasetOrigin.User) lines.Add("Weather: the readings you entered.");
            else if (w.Origin == DatasetOrigin.Bundled)
            {
                var day = FormatIsoDay(w.Vintage.CapturedOn);
                lines.Add($"Weather: {(day.Length > 0 ? $"the weather model’s values for {day}" : "a past day")}, bundled with the app{(w.Vintage.RetrievedAt > 0 ? $" (copied from the weather service on {FormatDay(w.Vintage.RetrievedAt, tz)})" : "")}.");
            }
            else if (w.Origin is DatasetOrigin.Live or DatasetOrigin.Cache or DatasetOrigin.AreaPack && w.Vintage.RetrievedAt > 0)
            {
                var past = PastRe().IsMatch($"{w.OriginDetail ?? ""} {w.What}");
                var st = D.WeatherStaleness(w, nowMs, past ? WeatherStaleKind.Past : WeatherStaleKind.Forecast);
                weatherStale = st.Stale;
                var how = w.Origin == DatasetOrigin.Live ? "downloaded" : "from a stored copy made";
                lines.Add($"Weather {how} {FormatAgo(w.Vintage.RetrievedAt, nowMs)} ({FormatDayTime(w.Vintage.RetrievedAt, tz)}){(st.Stale ? $": older than {N(st.ThresholdHours)} h, check it against your belt weather kit" : "")}.");
            }
            else if (w.Status is DatasetStatus.Fallback or DatasetStatus.Unavailable)
            {
                var why = ReasonOf(w);
                lines.Add($"Weather: {(why.Length > 0 ? why : D.StatusTitles[w.Status])}");
            }
        }

        if (summary is { BuiltAt: not 0 }) lines.Add($"Model built {FormatDayTime(summary.BuiltAt, tz)}{(summary.BuildDurationMs > 0 ? $" in {D.FormatDuration(summary.BuildDurationMs)}" : "")}.");
        return new Freshness(lines.Select(Clean).Where(l => l.Length > 0).ToArray(), weatherStale);
    }

    /// <summary>The data sets that are not what they say, with the reason in plain English.</summary>
    public static FallbackNoteModel[] FallbackNotes(IReadOnlyList<DatasetRecord> records, DatasetSummary? summary = null)
    {
        if (summary?.Fallbacks is { Length: > 0 } f)
            return f.Select(x => new FallbackNoteModel(x.Id, x.Title, D.StatusTitles.GetValueOrDefault(x.Status, ""), Clean(x.Reason))).Where(x => x.Reason.Length > 0).ToArray();
        return records.Where(D.IsSubstitute).Select(r => new FallbackNoteModel(r.Id, r.Title, D.StatusTitles[r.Status], ReasonOf(r))).Where(x => x.Reason.Length > 0).ToArray();
    }

    private static string TierWords(string tier) => tier switch
    {
        "auto" => $"Auto: the 3-D atmosphere unless this {ThisDevice.Noun} is far too slow for it, decided when the run starts (then Fast: the forecast wind fitted to the terrain)",
        "fast" => "Fast: the forecast wind fitted to the terrain (no air flow simulated through time)",
        "standard" => "Standard: 3-D atmosphere",
        "high" => "High: finer 3-D atmosphere",
        _ => tier,
    };

    private static string TierCauseWords(TierCause c) => c switch
    {
        TierCause.Requested => "asked for when the run started",
        TierCause.AutoTune => $"chosen by Auto after timing this {ThisDevice.Noun}",
        TierCause.AutoPending => $"Auto is still timing this {ThisDevice.Noun}",
        TierCause.AutoDefault => "Auto without a timing",
        TierCause.Changed => "changed during the run",
        _ => "in force now",
    };

    private static string FormatHours(double s) => s / 3600 >= 1 ? $"{N(Round(s / 360) / 10)} h" : $"{N(Round(s / 60))} min";

    /// <summary>The model's grid, area and tier; once the engine reports, its own tier and air grid replace the asked ones.</summary>
    public static Fact[] ModelFacts(DatasetSummary? summary, EngineInfo? engine = null)
    {
        var m = summary?.Model;
        if (m is null) return [];
        var o = new List<Fact>
        {
            new("Fire grid", $"{Count(m.Nx)} x {Count(m.Ny)} cells of {FormatMetres(m.CellSizeM)} ({Count(m.Cells)} cells)"),
        };
        if (double.IsFinite(m.ExtentM) && m.ExtentM > 0) o.Add(new("Area", $"{FormatMetres(m.ExtentM)} x {FormatMetres(m.ExtentM)} ({Count((m.ExtentM / 1000) * (m.ExtentM / 1000))} km²)"));
        if (m.HiResNx is { } hx && m.HiResNy is { } hy && IsNum(m.HiResCellM)) o.Add(new("Ground for the 3-D view", $"{Count(hx)} x {Count(hy)} cells of {FormatMetres(m.HiResCellM)}"));
        var a = engine?.Atmosphere;
        if (a is not null && double.IsFinite(a.DxM) && a.DxM > 0)
        {
            o.Add(a.Kind == AtmosphereEngineKind.Diagnostic
                ? new("Wind grid", $"{Count(a.Nx)} x {Count(a.Ny)} columns of {FormatMetres(a.DxM)}, {a.Nz} levels", "The fast mode fits the forecast wind to the terrain on this grid. The fire uses the wind at the surface and the fitted wind above it is kept for the pictures: no air is simulated through time.")
                : new("Atmosphere grid", $"{Count(a.Nx)} x {Count(a.Ny)} columns of {FormatMetres(a.DxM)}, {a.Nz} levels up from the ground", "The 3-D air flow is simulated through time on this grid."));
        }
        else if (IsNum(m.AtmosCellM)) o.Add(new("Atmosphere grid", $"{FormatMetres(m.AtmosCellM)} cells{(m.AtmosLevels is { } l ? $", {l} levels up from the ground" : "")}"));

        if (engine is not null)
        {
            var reason = Clean(engine.TierReason);
            o.Add(new("Detail tier", $"{TierWords(Wire<QualityTier>.Name(engine.Tier))} ({TierCauseWords(engine.TierCause)})", reason.Length > 0 ? reason : null));
        }
        else
        {
            var tier = Clean(m.Tier);
            if (tier.Length > 0) o.Add(new("Detail tier", TierWords(tier)));
        }

        if (double.IsFinite(m.DurationS) && m.DurationS > 0) o.Add(new("Simulated time", FormatHours(m.DurationS)));
        return [.. o];
    }

    /// <summary>The recipe to rebuild the same run, as stable text (for "Copy").</summary>
    public static string ReproduceText(DatasetSummary? summary)
    {
        var r = summary?.Reproduce;
        if (r is null) return "";
        static string F5(double v) => v.ToString("F5", CultureInfo.InvariantCulture);
        var box = new[] { r.Bbox.West, r.Bbox.South, r.Bbox.East, r.Bbox.North };
        var mode = Clean(r.WeatherMode);
        string[] lines =
        [
            $"FireSim scenario {Clean(r.ScenarioId)}",
            $"Seed: {Clean(r.Seed)}",
            r.Centre is { } c && double.IsFinite(c.Lat) && double.IsFinite(c.Lon) ? $"Centre: {F5(c.Lat)}, {F5(c.Lon)}" : "",
            box.All(double.IsFinite) ? $"Area (west, south, east, north): {string.Join(", ", box.Select(F5))}" : "",
            double.IsFinite(r.ExtentM) ? $"Square: {FormatMetres(r.ExtentM)}; cells {FormatMetres(r.CellSizeM)}" : "",
            double.IsFinite(r.StartTime) && r.StartTime > 0 ? $"Start: {DateTime.UnixEpoch.AddMilliseconds(Math.Truncate(r.StartTime)).ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'fff'Z'", Inv)}; {FormatHours(r.DurationS)}" : "",
            mode.Length > 0 ? $"Weather: {mode}" : "",
            !string.IsNullOrEmpty(r.DemoSiteId) ? $"Demo site: {Clean(r.DemoSiteId)}" : "",
            $"Network: {(r.Online ? "on" : "off")}",
        ];
        return string.Join('\n', lines.Where(l => l.Length > 0)) + "\n";
    }

    // ───────────────────────────── the list ─────────────────────────────

    private static bool Passes(string filter, DatasetRecord r) => filter switch
    {
        "terrain" => r.Role is DatasetRole.Terrain or DatasetRole.Imagery,
        "vegetation" => r.Role is DatasetRole.Vegetation or DatasetRole.Canopy or DatasetRole.Fuel or DatasetRole.FireHistory,
        "weather" => r.Role is DatasetRole.Weather or DatasetRole.UpperAir,
        "places" => r.Role == DatasetRole.Context,
        "derived" => r.Role == DatasetRole.Derived || r.Origin == DatasetOrigin.Derived || r.Kind == DatasetKind.Derived,
        "yours" => r.Role == DatasetRole.User || r.Origin == DatasetOrigin.User,
        _ => true,
    };

    public static readonly (string Id, string Label)[] FILTERS =
    [
        ("all", "All"), ("terrain", "Terrain"), ("vegetation", "Vegetation and fuel"), ("weather", "Weather"),
        ("places", "Places"), ("derived", "Derived"), ("yours", "Yours"),
    ];

    /// <summary>The filters that match at least one record ("All" always), with their counts.</summary>
    public static FilterModel[] AvailableFilters(IReadOnlyList<DatasetRecord> records) =>
        FILTERS.Select(f => new FilterModel(f.Id, f.Label, records.Count(r => Passes(f.Id, r)))).Where(f => f.Id == "all" || f.Count > 0).ToArray();

    public static DatasetRecord[] FilterRecords(IReadOnlyList<DatasetRecord> records, string filter) => records.Where(r => Passes(filter, r)).ToArray();

    public static readonly (string Id, string Label)[] SORTS = [("kind", "Kind"), ("size", "Size"), ("name", "Name"), ("origin", "Origin")];

    /// <summary>Bytes a row is measured by: the planned download of a plan, else what was obtained.</summary>
    public static double RowBytes(DatasetRecord r) =>
        r.Plan is { } p ? (p.NetworkBytes > 0 ? p.NetworkBytes : r.Sizes.TransferredBytes) : r.Sizes.TransferredBytes;

    private static int OriginRank(DatasetRecord r)
    {
        var c = OriginClassOf(r.Plan?.LikelyOrigin ?? r.Origin);
        return c is null ? ORIGIN_CLASS_ORDER.Length : Array.IndexOf(ORIGIN_CLASS_ORDER, c);
    }

    public static DatasetRecord[] SortRecords(IReadOnlyList<DatasetRecord> records, string by)
    {
        var order = Comparer<DatasetRecord>.Create(D.CompareDatasets);
        return by switch
        {
            "size" => [.. records.OrderByDescending(RowBytes).ThenByDescending(r => Or(r.Sizes.MemoryBytes)).ThenBy(r => r, order)],
            "name" => [.. records.OrderBy(r => r.Title, Comparer<string>.Create(D.LocaleCompare)).ThenBy(r => r, order)],
            "origin" => [.. records.OrderBy(OriginRank).ThenBy(r => r, order)],
            _ => [.. records.OrderBy(r => r, order)],
        };
    }

    public static ListSection[] ListSections(IReadOnlyList<DatasetRecord> records, string filter, string sort)
    {
        var rs = FilterRecords(records, filter);
        if (sort == "kind") return D.GroupByRole(rs).Select(g => new ListSection(g.Title, g.Role, g.Records)).ToArray();
        return rs.Length > 0 ? [new ListSection("", null, SortRecords(rs, sort))] : [];
    }

    /// <summary>"5 m → 30 m", "3 059 shapes → 30 m", "96 time steps"; "" when nothing is known.</summary>
    public static string ResolutionText(DatasetRecord r)
    {
        string Side(DatasetGridInfo? g, bool withCounts)
        {
            if (g is null) return "";
            if (g.ResolutionM is > 0 and var res && double.IsFinite(res)) return FormatMetres(res);
            if (!withCounts) return "";
            if (g.Features is > 0 and var f) return Plural(f, "shape");
            if (g.Points is > 0 and var p) return Plural(p, "point");
            if (g.Records is > 0 and var n) return Plural(n, r.Kind == DatasetKind.Timeseries ? "time step" : "record");
            return "";
        }

        var a = Side(r.Native, true);
        var b = Side(r.Model, false);
        if (a.Length > 0 && b.Length > 0 && a != b) return $"{a} → {b}";
        return a.Length > 0 ? a : b;
    }

    [GeneratedRegex(@"\s*\(.*$")]
    private static partial Regex ParenRe();

    /// <summary>The provider's name without the part in parentheses.</summary>
    public static string ShortProvider(string? name)
    {
        var s = ParenRe().Replace(Clean(name), "", 1).Trim();
        return s.Length > 0 ? s : Clean(name);
    }

    private static (string Size, string Label) SizeWords(DatasetRecord r)
    {
        if (r.Plan is { } p)
        {
            var b = RowBytes(r);
            if (b <= 0) return ("", "");
            var exact = p.LowBytes == p.HighBytes && p.NetworkBytes == 0;
            return ($"{(exact ? "" : "≈ ")}{D.FormatBytes(b)}", p.NetworkBytes > 0 ? $"about {D.FormatBytes(b)} to download (estimate)" : $"{D.FormatBytes(b)} already on this {ThisDevice.Noun}");
        }

        var z = r.Sizes;
        if (z.TransferredBytes <= 0) return ("", "");
        var s = $"{(Or(z.NetworkUnmeasuredBytes) > 0 ? "up to " : "")}{D.FormatBytes(z.TransferredBytes)}";
        var where = z.NetworkBytes >= z.TransferredBytes ? "downloaded"
            : z.CachedBytes >= z.TransferredBytes ? $"read from a copy stored on this {ThisDevice.Noun}"
            : z.NetworkBytes > 0 || z.CachedBytes > 0 ? "obtained"
            : "read from files bundled with the app";
        return (s, $"{s} {where}");
    }

    /// <summary>Bars of a distribution for a spark bar: histogram shares as they are, categories largest first (at most 10).</summary>
    public static double[]? SparkValues(DatasetDistribution? d)
    {
        if (d?.Values is not { Length: >= 2 }) return null;
        var v = d.Values.Select(x => double.IsFinite(x) && x > 0 ? x : 0).ToArray();
        if (!v.Any(x => x > 0)) return null;
        return d.Kind == DistributionKind.Categorical ? v.OrderByDescending(x => x).Take(10).ToArray() : v.Take(24).ToArray();
    }

    public static DatasetRowModel RowModel(DatasetRecord r, double maxBytes)
    {
        var origin = OriginChipOf(r.Plan?.LikelyOrigin ?? r.Origin);
        var status = StatusChipOf(r);
        var notUsed = status?.NotUsed ?? false;
        var reason = "";
        if (notUsed || D.IsSubstitute(r))
        {
            reason = ReasonOf(r);
            if (reason.Length == 0) reason = Clean(r.Plan?.OfflineNote);
        }

        var (size, sizeLabel) = SizeWords(r);
        var memory = r.Plan is null && r.Sizes.MemoryBytes is > 0 and var mem && double.IsFinite(mem) ? D.FormatBytes(mem) : "";
        var bytes = RowBytes(r);
        var spark = r.Plan is null ? SparkValues(r.Distribution) : null;
        var sparkTitle = Clean(r.Distribution?.Title);
        var sparkLabel = spark is not null && r.Distribution is { } dist
            ? $"{(sparkTitle.Length > 0 ? sparkTitle : "Distribution")}: {(dist.Kind == DistributionKind.Categorical ? "shares of the classes" : "histogram")}"
            : "";
        var resolution = ResolutionText(r);
        var provider = ShortProvider(r.Provider?.Name);
        var label = string.Join(", ", new[]
        {
            r.Title, provider, origin?.Label, status?.Label, sizeLabel,
            memory.Length > 0 ? $"{memory} in memory" : "",
            resolution.Length > 0 ? $"resolution {resolution.Replace("→", "to")}" : "",
            reason,
        }.Select(Clean).Where(x => x.Length > 0));
        var title = Clean(r.Title);
        return new DatasetRowModel(
            r.Id, title.Length > 0 ? title : r.Id, provider, Labels.DatasetIcon(r.Id, Wire<DatasetRole>.Name(r.Role)), origin, status, notUsed, reason,
            resolution, size, sizeLabel, memory, maxBytes > 0 && bytes > 0 ? Math.Min(1, bytes / maxBytes) : 0, spark, sparkLabel,
            r.Plan is not null || r.Sizes.Estimate == true, label);
    }

    public static RowSection[] ListModel(IReadOnlyList<DatasetRecord> records, string filter, string sort)
    {
        var max = records.Aggregate(0.0, (m, r) => Math.Max(m, RowBytes(r)));
        return ListSections(records, filter, sort).Select(s => new RowSection(s.Title, s.Records.Select(r => RowModel(r, max)).ToArray())).ToArray();
    }

    // ───────────────────────────── the detail page ─────────────────────────────

    public static string ResamplingWords(DatasetResampling r) => r switch
    {
        DatasetResampling.None => "used as it is",
        DatasetResampling.Nearest => "nearest value",
        DatasetResampling.Bilinear => "smoothly interpolated between neighbours (bilinear)",
        DatasetResampling.AreaAverage => "averaged over the area of each cell",
        DatasetResampling.BlockAverage => "finer cells averaged into each model cell",
        DatasetResampling.Majority => "the most common class in each cell",
        DatasetResampling.Rasterise => "shapes turned into cells",
        DatasetResampling.InterpolateInTime => "interpolated between its time steps",
        DatasetResampling.Generated => "generated by the app for the model",
        _ => "",
    };

    private static string RetrievedWords(RetrievedBasis b) => Wire<RetrievedBasis>.Name(b) switch
    {
        "this-build" => "downloaded for this build",
        "stored-copy" => "when the stored copy was downloaded",
        "bundle-capture" => "when the copy bundled with the app was made",
        "generated" => "when the app made it",
        _ => "",
    };

    private static string Dims(DatasetGridInfo? g)
    {
        if (g is null) return "";
        var parts = new List<string>();
        if (IsNum(g.ResolutionM) && g.ResolutionM > 0) parts.Add($"{FormatMetres(g.ResolutionM)} cells");
        if (g.Width is > 0 and var w && g.Height is > 0 and var h) parts.Add($"{Count(w)} x {Count(h)}");
        if (IsNum(g.Cells) && g.Cells > 0 && !(g.Width is not null && g.Height is not null)) parts.Add(Plural(g.Cells!.Value, "cell"));
        if (IsNum(g.Features)) parts.Add(Plural(g.Features!.Value, "shape"));
        if (IsNum(g.Points)) parts.Add(Plural(g.Points!.Value, "point"));
        if (IsNum(g.Records)) parts.Add(Plural(g.Records!.Value, "record"));
        return string.Join(", ", parts);
    }

    private static string Cap(string t) => t.Length > 0 ? char.ToUpperInvariant(t[0]) + t[1..] : t;

    private static string Corner(double lat, double lon, string digits = "F4") =>
        $"{Math.Abs(lat).ToString(digits, Inv)}° {(lat < 0 ? "S" : "N")}, {Math.Abs(lon).ToString(digits, Inv)}° {(lon < 0 ? "W" : "E")}";

    private static void Add(List<Fact> to, string key, string? value, string? note = null)
    {
        var v = Clean(value);
        var n = Clean(note);
        if (v.Length > 0) to.Add(new Fact(key, v, n.Length > 0 ? n : null));
    }

    /// <summary>Provider, licence, credit, services and format.</summary>
    public static Fact[] SourceFacts(DatasetRecord r)
    {
        var o = new List<Fact>();
        Add(o, "Provider", r.Provider?.Name);
        Add(o, "Licence", r.Licence?.Name);
        Add(o, "Credit line", r.Attribution);
        Add(o, "From", r.OriginDetail);
        Add(o, "Read in this build", string.Join('\n', r.Endpoints.Select(e =>
            $"{(e.Host == "bundled" ? "bundled file" : e.Host)} {e.Path}{(e.Requests is > 0 and var n ? $" ({Plural(n, "request")})" : "")}{(!string.IsNullOrEmpty(e.Note) ? $", {e.Note}" : "")}")));
        Add(o, "Original service", string.Join('\n', r.SourceServices.Select(e => $"{e.Host}{e.Path}{(!string.IsNullOrEmpty(e.Note) ? $" ({e.Note})" : "")}")));
        Add(o, "Format", r.Format);
        return [.. o];
    }

    /// <summary>Capture date, when this copy was obtained, version, "current to", how long a copy stays fresh, weather age.</summary>
    public static Fact[] TimeFacts(DatasetRecord r, double nowMs, string tz = "Australia/Sydney")
    {
        var v = r.Vintage;
        var o = new List<Fact>();
        if (v is null) return [];
        var cap = Clean(v.CapturedOn);
        // A weather series is dated by the days it covers, not by when it was copied.
        var covers = r.Role is DatasetRole.Weather or DatasetRole.UpperAir;
        Add(o, covers ? "Days covered" : "Captured",
            cap.Length > 0 ? (CapturedDates(cap).Length == 1 && FormatIsoDay(cap).Length > 0 ? FormatIsoDay(cap) : cap) : v.CaptureSummary);
        Add(o, covers ? "About these days" : "About the capture date", v.CapturedNote);
        if (v.RetrievedAt > 0 && v.RetrievedBasis != RetrievedBasis.Unknown)
        {
            var bundle = Wire<RetrievedBasis>.Name(v.RetrievedBasis) == "bundle-capture";
            var when = bundle ? FormatDay(v.RetrievedAt, tz) : FormatDayTime(v.RetrievedAt, tz);
            var ago = v.RetrievedBasis is RetrievedBasis.ThisBuild or RetrievedBasis.StoredCopy ? FormatAgo(v.RetrievedAt, nowMs) : "";
            var words = RetrievedWords(v.RetrievedBasis);
            Add(o, "This copy obtained", $"{when}{(words.Length > 0 ? $" ({words})" : "")}{(ago.Length > 0 ? $", {ago}" : "")}");
        }

        Add(o, "Version", string.Join(": ", new[] { Clean(v.Version), Clean(v.VersionNote) }.Where(x => x.Length > 0)));
        var current = FormatIsoDay(v.CurrentTo);
        Add(o, "Current to", current.Length > 0 ? current : v.CurrentTo);
        if (IsNum(v.CacheFreshUntil) && v.CacheFreshUntil > 0) Add(o, "Stored copy used until", $"{FormatDayTime(v.CacheFreshUntil, tz)}, then asked for again");
        if (covers && IsNum(v.AgeHoursAtBuild))
            Add(o, "Age when the model was built", $"{N(Round(v.AgeHoursAtBuild!.Value * 10) / 10)} h{(IsNum(v.StaleAfterHours) ? $" (stale after {N(v.StaleAfterHours!.Value)} h)" : "")}{(v.Stale == true ? ": stale" : "")}");
        return [.. o];
    }

    /// <summary>"Real data cover" only for data that were obtained; a designed, typed or worked-out set covers, no more.</summary>
    public static (string Label, string Suffix) CoverageWords(DatasetRecord r) => r.Origin switch
    {
        DatasetOrigin.Preset => ("Covers", " (made up by the app, not real data)"),
        DatasetOrigin.Synthetic when r.Coverage.Fraction >= 1 => ("Covers", " (made up by the app, not real data)"),
        DatasetOrigin.User => ("Covers", " (your values)"),
        DatasetOrigin.Derived => ("Covers", " (worked out from the data sets above)"),
        _ => ("Real data cover", ""),
    };

    /// <summary>Coordinate system, extent, coverage, resolution and dimensions as published and in the model.</summary>
    public static Fact[] SpaceFacts(DatasetRecord r)
    {
        var o = new List<Fact>();
        if (r.Crs is { } crs) Add(o, "Coordinates", $"{Clean(crs.Native)}. {Clean(crs.ToModel)}");
        if (r.Extent is { } e && double.IsFinite(e.West) && double.IsFinite(e.South) && double.IsFinite(e.East) && double.IsFinite(e.North))
        {
            Add(o, "North-west corner", Corner(e.North, e.West));
            Add(o, "South-east corner", Corner(e.South, e.East));
            if (double.IsFinite(e.AreaKm2) && e.AreaKm2 > 0) Add(o, "Area", $"{Count(e.AreaKm2)} km²");
        }

        if (r.Origin != DatasetOrigin.None && r.Coverage is { } cov && double.IsFinite(cov.Fraction))
        {
            var (label, suffix) = CoverageWords(r);
            Add(o, label, $"{D.FormatPercent(cov.Fraction)} of the model area{(!string.IsNullOrEmpty(cov.FilledBy) ? $"; the rest: {Clean(cov.FilledBy)}" : "")}{suffix}");
            if (!string.IsNullOrEmpty(cov.Note) && cov.Note != r.FallbackReason) Add(o, "Coverage note", cov.Note);
        }

        Add(o, "As published", string.Join(". ", new[] { Dims(r.Native), Clean(r.Native?.Note) }.Where(x => x.Length > 0)));
        if (r.Model is { } model)
        {
            var head = string.Join("; ", new[] { Dims(model), ResamplingWords(model.Resampling) }.Where(x => x.Length > 0));
            Add(o, "In the model", string.Join(". ", new[] { head.Length > 0 ? Cap(head) : "", Clean(model.Note) }.Where(x => x.Length > 0)));
        }

        var ch = r.Model?.Channels ?? r.Native?.Channels;
        if (ch is { Length: > 0 }) Add(o, "Values held", string.Join("; ", ch.Select(Clean).Where(x => x.Length > 0)));
        return [.. o];
    }

    private static string PlannedFrom(DatasetOrigin o) => o switch
    {
        DatasetOrigin.Live => "A download while the model is built",
        DatasetOrigin.Cache => $"A copy already stored on this {ThisDevice.Noun}",
        DatasetOrigin.AreaPack => "An area you saved for offline use",
        DatasetOrigin.Bundled => "Files bundled with the app",
        DatasetOrigin.Synthetic => "Made up by the app",
        DatasetOrigin.Preset => "Designed by the app",
        DatasetOrigin.User => "Entered by you",
        DatasetOrigin.Derived => $"Worked out on the {ThisDevice.Noun} from the other data",
        DatasetOrigin.None => "Nothing",
        _ => D.OriginTitles[o],
    };

    /// <summary>Sizes: obtained, over the network, stored copies, bundled, unpacked, memory, stored.</summary>
    public static SizeBreakdown SizeFacts(DatasetRecord r)
    {
        var z = r.Sizes;
        var facts = new List<Fact>();
        var parts = new List<SizePart>();
        var bars = new List<SizeBar>();
        if (r.Plan is { } p)
        {
            if (p.NetworkBytes > 0) Add(facts, "Planned download", $"≈ {D.FormatBytes(p.NetworkBytes)}", $"Uncompressed; likely {D.FormatBytes(p.LowBytes)} to {D.FormatBytes(p.HighBytes)}. The services usually send less.");
            else Add(facts, "Planned download", "Nothing", p.OnDevice || r.Origin == DatasetOrigin.Bundled ? $"Already on this {ThisDevice.Noun}." : "");
            if (p.NetworkBytes == 0 && z.TransferredBytes > 0) Add(facts, $"On this {ThisDevice.Noun}", D.FormatBytes(z.TransferredBytes), "Exact: the size of the files.");
            Add(facts, "Likely from", PlannedFrom(p.LikelyOrigin));
            if (z.Requests > 0) Add(facts, "Requests", Count(z.Requests));
            Add(facts, "With no signal", p.OfflineOk ? "Works" : "Needs a signal", p.OfflineNote);
            Add(facts, "How it was estimated", p.Basis);
            return new SizeBreakdown([.. facts], [], []);
        }

        var upTo = Or(z.NetworkUnmeasuredBytes) > 0;
        var bundled = Math.Max(0, z.TransferredBytes - Math.Min(z.NetworkBytes, z.TransferredBytes) - z.CachedBytes);
        Add(facts, "Obtained for this build", $"{(upTo ? "up to " : "")}{D.FormatBytes(z.TransferredBytes)}", $"From the network, copies stored on this {ThisDevice.Noun} and files bundled with the app.");
        if (z.NetworkBytes > 0)
        {
            var extra = new List<string>();
            if (IsNum(z.NetworkDecodedBytes) && D.FormatBytes(z.NetworkDecodedBytes) != D.FormatBytes(z.NetworkBytes)) extra.Add($"{D.FormatBytes(z.NetworkDecodedBytes)} once uncompressed.");
            if (upTo) extra.Add(z.NetworkUnmeasuredBytes >= z.NetworkBytes ? $"At most: the {ThisDevice.Noun} did not report the compressed size, so the uncompressed size is counted." : $"{D.FormatBytes(z.NetworkUnmeasuredBytes)} of it is counted uncompressed: the {ThisDevice.Noun} did not report its compressed size.");
            if (z.NetworkBytes > z.TransferredBytes) extra.Add("Includes requests that failed or were retried.");
            Add(facts, "Over the network", $"{(upTo ? "up to " : "")}{D.FormatBytes(z.NetworkBytes)}", string.Join(' ', extra));
            parts.Add(new("network", "Downloaded", Math.Min(z.NetworkBytes, z.TransferredBytes), "ok"));
        }

        if (z.CachedBytes > 0)
        {
            Add(facts, $"From copies stored on this {ThisDevice.Noun}", D.FormatBytes(z.CachedBytes));
            parts.Add(new("stored", "Stored copy", z.CachedBytes, "s4"));
        }

        if (bundled > 0)
        {
            Add(facts, "From files bundled with the app", D.FormatBytes(bundled));
            parts.Add(new("bundled", "Bundled", bundled, "s1"));
        }

        if (IsNum(z.DecodedBytes)) Add(facts, "Unpacked", D.FormatBytes(z.DecodedBytes), "The text or pixels after decompression and decoding.");
        if (IsNum(z.MemoryBytes)) Add(facts, "In memory while the app runs", D.FormatBytes(z.MemoryBytes), z.MemoryBytes > 0 ? "Its grids, counted on the screen side and in the simulation worker, which keeps its own copy." : "");
        if (IsNum(z.StoredOnDeviceBytes)) Add(facts, $"Saved on this {ThisDevice.Noun} by the build", D.FormatBytes(z.StoredOnDeviceBytes), z.StoredOnDeviceBytes > 0 ? "Kept so this place can be run again with no signal." : "");
        var counts = new List<string>();
        if (z.Tiles is > 0 and var tiles) counts.Add(Plural(tiles, "tile"));
        if (IsNum(z.Features)) counts.Add(Plural(z.Features!.Value, "shape"));
        if (IsNum(z.Records)) counts.Add(Plural(z.Records!.Value, "record"));
        if (counts.Count > 0) Add(facts, "Counted", string.Join(", ", counts));
        Add(facts, "Requests and file reads", Count(z.Requests));
        if (IsNum(z.DurationMs) && z.DurationMs > 0) Add(facts, "Time to get and prepare", D.FormatDuration(z.DurationMs));
        void Push(string label, double? b, string prefix = "")
        {
            if (IsNum(b) && b > 0) bars.Add(new(label, b!.Value, $"{prefix}{D.FormatBytes(b)}"));
        }

        Push("Obtained", z.TransferredBytes, upTo ? "up to " : "");
        if (IsNum(z.NetworkDecodedBytes)) Push("Uncompressed", z.NetworkDecodedBytes);
        else Push("Unpacked", z.DecodedBytes);
        Push("In memory", z.MemoryBytes);
        Push($"Saved on this {ThisDevice.Noun}", z.StoredOnDeviceBytes);
        return new SizeBreakdown([.. facts], [.. parts], [.. bars]);
    }

    public static Fact[] StatFacts(DatasetRecord r) => (r.Stats ?? [])
        .Select(s => new Fact(Clean(s.Label), Clean(s.Value), Clean(s.Hint) is { Length: > 0 } hint ? hint : null))
        .Where(f => f.Key.Length > 0 && f.Value.Length > 0).ToArray();

    private static string Edge(double v, string unit)
    {
        if (!double.IsFinite(v)) return "";
        var a = Math.Abs(v);
        var n = a >= 100 ? Count(v) : a >= 10 ? N(Round(v)) : N(Round(v * 10) / 10);
        return $"{n}{(unit.Length == 0 ? "" : unit is "°" or "%" ? unit : $" {unit}")}";
    }

    /// <summary>The distribution chart of a record (histogram with axis text, or class shares), or null.</summary>
    public static DistributionModel? Distribution(DatasetRecord r)
    {
        var d = r.Distribution;
        if (d?.Values is not { Length: > 0 }) return null;
        var vals = d.Values.Select(v => double.IsFinite(v) && v > 0 ? v : 0).ToArray();
        if (!vals.Any(v => v > 0)) return null;
        var unit = Clean(d.Unit);
        var caption = IsNum(d.Count) && d.Count > 0 ? $"Share of {Plural(d.Count!.Value, "cell")}" : "Share of the cells";
        var title = Clean(d.Title);
        if (d.Kind == DistributionKind.Categorical)
        {
            var sorted = vals
                .Select((share, i) => (Share: share, Label: Clean(d.Labels?.ElementAtOrDefault(i)) is { Length: > 0 } l ? l : $"Class {i + 1}", Colour: d.Colours?.ElementAtOrDefault(i)))
                .Where(b => b.Share > 0).OrderByDescending(b => b.Share).ToArray();
            var top = sorted.Length > 0 ? sorted[0].Share : 0;
            var cats = sorted.Select(b => new DistributionBar(b.Share, top > 0 ? b.Share / top : 0, b.Label, string.IsNullOrEmpty(b.Colour) ? null : b.Colour)).ToArray();
            var name = title.Length > 0 ? title : "Classes";
            return new DistributionModel("categorical", name, cats, null, caption, $"{name}: {string.Join(", ", cats.Select(b => $"{b.Label} {D.FormatPercent(b.Share)}"))}");
        }

        var max = vals.Max();
        var edges = d.Edges is { } e && e.Length == vals.Length + 1 ? e : null;
        var bars = vals.Select((share, i) => new DistributionBar(
            share,
            max > 0 ? share / max : 0,
            edges is not null ? $"{Edge(edges[i], unit)} to {Edge(edges[i + 1], unit)}: {D.FormatPercent(share)}" : Clean(d.Labels?.ElementAtOrDefault(i)) is { Length: > 0 } l ? l : D.FormatPercent(share))).ToArray();
        var axis = edges is not null ? new DistributionAxis(Edge(edges[0], unit), Edge(edges[^1], unit)) : null;
        var heading = title.Length > 0 ? title : "Distribution";
        return new DistributionModel("histogram", heading, bars, axis, caption, $"{heading}{(axis is not null ? $" from {axis.Lo} to {axis.Hi}" : "")}: {string.Join("; ", bars.Select(b => b.Label))}");
    }

    public static readonly (EvidenceLevel Level, string Tone, string Gloss)[] EVIDENCE_INFO =
    [
        (EvidenceLevel.Measured, "ok", "Read from a survey, a sensor or an official record."),
        (EvidenceLevel.Modelled, "neutral", "Worked out by a model from measurements (a forecast, a map predicted from photos)."),
        (EvidenceLevel.Calibrated, "neutral", "A model tuned to match published observations."),
        (EvidenceLevel.Assumed, "watch", "A typical value used because nothing was measured here."),
        (EvidenceLevel.Synthetic, "watch", "Made up by the app to stand in for missing data."),
    ];

    /// <summary>How far to trust it: the level, its word, gloss, the record's own note and the spec reference.</summary>
    public static EvidenceModel? Evidence(DatasetRecord r)
    {
        var e = r.Evidence;
        if (e is null || !D.EvidenceTitles.TryGetValue(e.Level, out var title)) return null;
        var info = EVIDENCE_INFO.First(x => x.Level == e.Level);
        return new EvidenceModel(e.Level, title, info.Tone, info.Gloss, Clean(e.Note), Clean(e.SpecRef));
    }

    public static PartFact[] PartFacts(DatasetRecord r) => (r.Parts ?? []).Select(p => new PartFact(
        Clean(p.Label),
        string.Join(" · ", new[]
        {
            IsNum(p.Bytes) ? D.FormatBytes(p.Bytes) : "",
            IsNum(p.Count) && p.Count > 0 ? Plural(p.Count!.Value, "item") : "",
            p.Origin is { } o ? OriginChipOf(o)?.Label ?? "" : "",
        }.Where(x => x.Length > 0)),
        Clean(p.Note))).Where(p => p.Label.Length > 0).ToArray();

    // ───────────────────────────── working memory ─────────────────────────────

    private static readonly (MemoryWhere Where, string Title, string Gloss, string Colour)[] Wheres =
    [
        (MemoryWhere.Main, "Screen side", "The part of the app that draws the screen and keeps the time-scrubber history.", "s1"),
        (MemoryWhere.Worker, "Simulation worker", "The simulation runs beside the screen (a web worker) so the screen stays smooth; it keeps its own copy of the grids.", "s3"),
        (MemoryWhere.Gpu, "Graphics memory (estimate)", "Textures and 3-D shapes on the graphics chip; phones do not report this, so it is estimated.", "s5"),
    ];

    /// <summary>The working memory by where it lives, items largest first.</summary>
    public static MemoryModelView MemoryGroups(WorkingMemory? wm)
    {
        if (wm?.Items is null) return new MemoryModelView(D.FormatBytes(0), 0, [], []);
        var max = wm.Items.Aggregate(0.0, (m, x) => Math.Max(m, double.IsFinite(x.Bytes) ? x.Bytes : 0));
        var groups = Wheres.Select(w =>
        {
            var items = wm.Items.Where(x => x.Where == w.Where && double.IsFinite(x.Bytes)).OrderByDescending(x => x.Bytes)
                .Select(x => new MemoryItemModel(x.Id, Clean(x.Label), x.Bytes, D.FormatBytes(x.Bytes), Clean(x.Formula), Clean(x.Note), max > 0 ? x.Bytes / max : 0)).ToArray();
            var bytes = items.Sum(x => x.Bytes);
            return new MemoryGroupModel(w.Where, w.Title, w.Gloss, bytes, D.FormatBytes(bytes), w.Colour, items);
        }).Where(g => g.Items.Length > 0).ToArray();
        var total = double.IsFinite(wm.TotalBytes) ? wm.TotalBytes : groups.Sum(g => g.Bytes);
        return new MemoryModelView(D.FormatBytes(total), total, groups, (wm.Notes ?? []).Select(Clean).Where(x => x.Length > 0).ToArray());
    }

    // ───────────────────────────── on this phone ─────────────────────────────

    public static StorageModel Storage(PhoneStorage rep, string tz = "Australia/Sydney")
    {
        var max = new[] { 1.0 }.Concat(rep.Bundled.Sites.Select(s => s.Bytes)).Concat(rep.Caches.Select(c => c.Bytes)).Concat(rep.Packs.Select(p => p.Bytes)).Max();
        double Frac(double b) => double.IsFinite(b) && b > 0 ? Math.Min(1, b / max) : 0;
        var head = new List<string>();
        if (rep.Bundled.Available) head.Add($"{D.FormatBytes(rep.Bundled.TotalBytes)} bundled with the app");
        head.Add(rep.CacheBytes > 0 ? $"{D.FormatBytes(rep.CacheBytes)} of stored copies" : "no stored copies");
        head.Add(rep.Packs.Length > 0 ? $"{Plural(rep.Packs.Length, "saved area")} ({D.FormatBytes(rep.PackBytes)})" : "no saved areas");
        var caches = rep.Caches.Select(c =>
        {
            var dates = "";
            if (IsNum(c.Oldest) && IsNum(c.Newest) && c.Oldest > 0)
                dates = FormatDay(c.Oldest, tz) == FormatDay(c.Newest, tz) ? $"stored {FormatDay(c.Newest, tz)}" : $"stored {FormatDay(c.Oldest, tz)} to {FormatDay(c.Newest, tz)}";
            var places = string.Join("; ", c.Places.Take(3).Select(p => $"{Clean(p.Label)} ({D.FormatBytes(p.Bytes)})"));
            return new CacheRow(
                c.Kind, Clean(c.Title), Clean(c.What), D.FormatBytes(c.Bytes), c.Bytes, Plural(c.Entries, "item"), dates,
                places.Length > 0 ? $"{(c.Places.Length == 1 ? "Place" : "Places")}: {places}{(c.Places.Length > 3 ? $"; and {Plural(c.Places.Length - 3, "other place")}" : "")}" : "",
                Frac(c.Bytes));
        }).ToArray();
        var packs = rep.Packs.Select(p => new PackRow(
            p.Id, Clean(p.Name) is { Length: > 0 } n ? n : "Saved area", D.FormatBytes(p.Bytes), p.Bytes, FormatDay(p.CreatedAt, tz), Plural(p.Items, "item"),
            IsNum(p.ExtentM) && p.ExtentM > 0 ? $"{FormatMetres(p.ExtentM)} square around {Corner(p.Lat, p.Lon, "F3")}" : "", Frac(p.Bytes))).ToArray();
        QuotaModel? quota = null;
        if (rep.BrowserEstimate is { } est && double.IsFinite(est.UsageBytes) && double.IsFinite(est.QuotaBytes) && est.QuotaBytes > 0)
        {
            var f = Math.Max(0, Math.Min(1, est.UsageBytes / est.QuotaBytes));
            quota = new QuotaModel($"{D.FormatBytes(est.UsageBytes)} of {D.FormatBytes(est.QuotaBytes)} ({D.FormatPercent(f)})", f, f > 0.9 ? "danger" : f > 0.7 ? "watch" : "ok");
        }

        var sites = rep.Bundled.Sites.Select(s => new SiteRow(
            s.Id, Clean(s.Name) is { Length: > 0 } n ? n : s.Id, D.FormatBytes(s.Bytes), s.Bytes,
            FormatIsoDay(s.CapturedOn) is { Length: > 0 } day ? day : Clean(s.CapturedOn), Frac(s.Bytes))).ToArray();
        return new StorageModel(
            string.Join(" · ", head),
            new BundledRows(D.FormatBytes(rep.Bundled.TotalBytes), rep.Bundled.Available, sites, rep.Bundled.ReplaysBytes > 0 ? D.FormatBytes(rep.Bundled.ReplaysBytes) : ""),
            caches, packs, quota,
            rep.Warnings.Select(Clean).Where(x => x.Length > 0).ToArray(),
            rep.Notes.Select(Clean).Where(x => x.Length > 0).ToArray());
    }

    // ───────────────────────────── how to read this ─────────────────────────────

    /// <summary>The plain-English key to the screen's words. `cellM` is the fire-grid cell size when a model exists.</summary>
    public static DatasetGlossary Glossary(double? cellM = null)
    {
        var cell = IsNum(cellM) && cellM > 0 ? FormatMetres(cellM) : "";
        return new DatasetGlossary(
            ORIGIN_CLASS_ORDER.Select(c => new DatasetTerm(ORIGIN_CLASS_INFO[c].Label, ORIGIN_CLASS_INFO[c].Gloss)).ToArray(),
            EVIDENCE_INFO.Select(e => new DatasetTerm(D.EvidenceTitles[e.Level], e.Gloss)).ToArray(),
            [
                new("As published (native)", "How fine the data are as the provider publishes them: \"5 m\" means one value every 5 metres."),
                new("In the model", $"How fine they are inside the simulation{(cell.Length > 0 ? $" (the fire grid here is {cell})" : "")}: finer data are averaged into each cell, coarser data are spread out, and shapes such as vegetation areas are turned into cells."),
                new("Cell", "One square of the model grid. Every cell holds one value of each kind: height, fuel, time since fire and so on."),
            ],
            [
                new("Downloaded", "What came over the network while the model was built. Services compress their answers, so it is often smaller than the data once unpacked."),
                new("Up to", $"The {ThisDevice.Noun} did not report the compressed size, so the unpacked size is shown: the real download was that much or less."),
                new("≈ (estimate)", "A planned size, worked out before anything is downloaded; the basis is shown with each data set."),
                new("In memory", "What the data take while the app runs, unpacked into grids. The screen and the simulation worker each keep a copy, so it is often bigger than the download."),
                new($"Saved on this {ThisDevice.Noun}", "What the app keeps for next time (stored copies and saved areas), so a place can be run again with no signal."),
            ]);
    }
}
