// src/core/datasets.ts: the record of every data set a scenario used, and its text forms.
using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Fs.Solver.Core;

public enum DatasetRole
{
    [Wire("terrain")] Terrain,
    [Wire("imagery")] Imagery,
    [Wire("vegetation")] Vegetation,
    [Wire("canopy")] Canopy,
    [Wire("fuel")] Fuel,
    [Wire("fireHistory")] FireHistory,
    [Wire("weather")] Weather,
    [Wire("upperAir")] UpperAir,
    [Wire("context")] Context,
    [Wire("derived")] Derived,
    [Wire("user")] User,
    [Wire("bundle")] Bundle,
    [Wire("pack")] Pack,
}

public enum DatasetKind
{
    [Wire("raster")] Raster,
    [Wire("vector")] Vector,
    [Wire("points")] Points,
    [Wire("table")] Table,
    [Wire("timeseries")] Timeseries,
    [Wire("synthetic")] Synthetic,
    [Wire("derived")] Derived,
}

public enum DatasetStatus
{
    [Wire("used")] Used,
    [Wire("partial")] Partial,
    [Wire("fallback")] Fallback,
    [Wire("unavailable")] Unavailable,
    [Wire("skipped")] Skipped,
    [Wire("user")] User,
}

public enum DatasetOrigin
{
    [Wire("live")] Live,
    [Wire("cache")] Cache,
    [Wire("area-pack")] AreaPack,
    [Wire("bundled")] Bundled,
    [Wire("synthetic")] Synthetic,
    [Wire("preset")] Preset,
    [Wire("user")] User,
    [Wire("derived")] Derived,
    [Wire("none")] None,
}

public enum DatasetResampling
{
    [Wire("none")] None,
    [Wire("nearest")] Nearest,
    [Wire("bilinear")] Bilinear,
    [Wire("area-average")] AreaAverage,
    [Wire("block-average")] BlockAverage,
    [Wire("majority")] Majority,
    [Wire("rasterise")] Rasterise,
    [Wire("interpolate-in-time")] InterpolateInTime,
    [Wire("generated")] Generated,
}

public enum EvidenceLevel
{
    [Wire("measured")] Measured,
    [Wire("modelled")] Modelled,
    [Wire("calibrated")] Calibrated,
    [Wire("assumed")] Assumed,
    [Wire("synthetic")] Synthetic,
}

public enum RetrievedBasis
{
    [Wire("this-build")] ThisBuild,
    [Wire("stored-copy")] StoredCopy,
    [Wire("bundle-capture")] BundleCapture,
    [Wire("generated")] Generated,
    [Wire("unknown")] Unknown,
}

public enum DistributionKind
{
    [Wire("histogram")] Histogram,
    [Wire("categorical")] Categorical,
}

public enum MemoryWhere
{
    [Wire("main")] Main,
    [Wire("worker")] Worker,
    [Wire("gpu")] Gpu,
}

public enum DatasetSortKey
{
    [Wire("order")] Order,
    [Wire("role")] Role,
    [Wire("size")] Size,
    [Wire("network")] Network,
    [Wire("name")] Name,
    [Wire("status")] Status,
    [Wire("origin")] Origin,
    [Wire("age")] Age,
}

/// <summary>Which limit of <c>WEATHER_STALE_HOURS</c> applies.</summary>
public enum WeatherStaleKind
{
    [Wire("forecast")] Forecast,
    [Wire("past")] Past,
}

public sealed class DatasetLink
{
    public required string Name { get; set; }
    public string? Url { get; set; }
}

public sealed class DatasetEndpoint
{
    public required string Host { get; set; }
    public required string Path { get; set; }
    public string? Note { get; set; }
    public int? Requests { get; set; }
    public DatasetEndpoint Copy() => (DatasetEndpoint)MemberwiseClone();
}

public sealed class DatasetVintage
{
    public string? CapturedOn { get; set; }
    public string? CapturedNote { get; set; }
    public string? CaptureSummary { get; set; }
    public required double RetrievedAt { get; set; }
    public required RetrievedBasis RetrievedBasis { get; set; }
    public string? Version { get; set; }
    public string? VersionNote { get; set; }
    public string? CurrentTo { get; set; }
    public double? CacheFreshUntil { get; set; }
    public double? AgeHoursAtBuild { get; set; }
    public double? StaleAfterHours { get; set; }
    public bool? Stale { get; set; }
    public DatasetVintage Copy() => (DatasetVintage)MemberwiseClone();
}

public sealed class DatasetCrs
{
    public required string Native { get; set; }
    public required string ToModel { get; set; }
}

public sealed class DatasetExtent
{
    public required double West { get; set; }
    public required double South { get; set; }
    public required double East { get; set; }
    public required double North { get; set; }
    public required double AreaKm2 { get; set; }
}

public sealed class DatasetCoverage
{
    public required double Fraction { get; set; }
    public string? FilledBy { get; set; }
    public DatasetOrigin? FilledOrigin { get; set; }
    public string? Note { get; set; }
}

public class DatasetGridInfo
{
    public double? ResolutionM { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public double? Cells { get; set; }
    public double? Features { get; set; }
    public double? Points { get; set; }
    public double? Records { get; set; }
    public string[]? Channels { get; set; }
    public string? Note { get; set; }
}

public sealed class DatasetModelInfo : DatasetGridInfo
{
    public required DatasetResampling Resampling { get; set; }
}

public sealed class DatasetSizes
{
    public required double TransferredBytes { get; set; }
    public required double NetworkBytes { get; set; }
    public double? NetworkDecodedBytes { get; set; }
    public double? NetworkUnmeasuredBytes { get; set; }
    public required double CachedBytes { get; set; }
    public double? DecodedBytes { get; set; }
    public double? MemoryBytes { get; set; }
    public required int Requests { get; set; }
    public int? Tiles { get; set; }
    public double? Features { get; set; }
    public double? Records { get; set; }
    public double? DurationMs { get; set; }
    public double? StoredOnDeviceBytes { get; set; }
    public bool? Estimate { get; set; }
    public DatasetSizes Copy() => (DatasetSizes)MemberwiseClone();
}

public sealed class DatasetStat
{
    public required string Label { get; set; }
    public required string Value { get; set; }
    public double? Raw { get; set; }
    public string? Unit { get; set; }
    public string? Hint { get; set; }
}

public sealed class DatasetDistribution
{
    public required DistributionKind Kind { get; set; }
    public required string Title { get; set; }
    public required double[] Values { get; set; }
    public double[]? Edges { get; set; }
    public string[]? Labels { get; set; }
    public string[]? Colours { get; set; }
    public string? Unit { get; set; }
    public double? Count { get; set; }
}

public sealed class DatasetLayerLink
{
    public string? Overlay { get; set; }
    public string? LayerId { get; set; }
}

public sealed class DatasetEvidence
{
    public required EvidenceLevel Level { get; set; }
    public required string Note { get; set; }
    public string? SpecRef { get; set; }
}

public sealed class DatasetPart
{
    public required string Label { get; set; }
    public double? Bytes { get; set; }
    public double? Count { get; set; }
    public DatasetOrigin? Origin { get; set; }
    public string? Note { get; set; }
}

public sealed class DatasetPlan
{
    public required string Basis { get; set; }
    public required double LowBytes { get; set; }
    public required double HighBytes { get; set; }
    public required DatasetOrigin LikelyOrigin { get; set; }
    public required bool OfflineOk { get; set; }
    public required string OfflineNote { get; set; }
    public required double NetworkBytes { get; set; }
    public required bool OnDevice { get; set; }
}

public sealed class DatasetRecord
{
    /// <summary>One of <see cref="Datasets.DatasetIds"/> or any other string.</summary>
    public required string Id { get; set; }
    public required DatasetRole Role { get; set; }
    public required string Title { get; set; }
    public required string What { get; set; }
    public required string Why { get; set; }
    public required DatasetLink Provider { get; set; }
    public required DatasetLink Licence { get; set; }
    public required string Attribution { get; set; }
    public required DatasetEndpoint[] Endpoints { get; set; }
    public required DatasetEndpoint[] SourceServices { get; set; }
    public required string Format { get; set; }
    public required DatasetKind Kind { get; set; }
    public required DatasetStatus Status { get; set; }
    public required DatasetOrigin Origin { get; set; }
    public string? OriginDetail { get; set; }
    public string? FallbackReason { get; set; }
    public required DatasetVintage Vintage { get; set; }
    public DatasetCrs? Crs { get; set; }
    public DatasetExtent? Extent { get; set; }
    public required DatasetCoverage Coverage { get; set; }
    public DatasetGridInfo? Native { get; set; }
    public DatasetModelInfo? Model { get; set; }
    public required DatasetSizes Sizes { get; set; }
    public required DatasetStat[] Stats { get; set; }
    public DatasetDistribution? Distribution { get; set; }
    public DatasetLayerLink? Layer { get; set; }
    public required DatasetEvidence Evidence { get; set; }
    public required string[] Warnings { get; set; }
    public required string[] Limitations { get; set; }
    public DatasetPart[]? Parts { get; set; }
    public DatasetPlan? Plan { get; set; }
    public DatasetRecord Copy() => (DatasetRecord)MemberwiseClone();
}

public sealed class WorkingMemoryItem
{
    public required string Id { get; set; }
    public required string Label { get; set; }
    public required MemoryWhere Where { get; set; }
    public required double Bytes { get; set; }
    public double? PerCellBytes { get; set; }
    public required string Formula { get; set; }
    public string? Note { get; set; }
}

public sealed class LiveMemory
{
    public required bool Available { get; set; }
    public double? UsedJSHeapBytes { get; set; }
    public double? TotalJSHeapBytes { get; set; }
    public double? LimitBytes { get; set; }
    public required string Note { get; set; }
    public double? MeasuredAt { get; set; }
}

public sealed class WorkingMemory
{
    public required QualityTier Tier { get; set; }
    public required WorkingMemoryItem[] Items { get; set; }
    public required double TotalBytes { get; set; }
    public required double MainBytes { get; set; }
    public required double WorkerBytes { get; set; }
    public required double GpuBytes { get; set; }
    public required int Cells { get; set; }
    public required string[] Notes { get; set; }
}

public sealed class DatasetCentre
{
    public required double Lat { get; set; }
    public required double Lon { get; set; }
}

public sealed class DatasetReproduce
{
    public required string ScenarioId { get; set; }
    public required double Seed { get; set; }
    public required DatasetCentre Centre { get; set; }
    public required (double West, double South, double East, double North) Bbox { get; set; }
    public required double ExtentM { get; set; }
    public required double CellSizeM { get; set; }
    public required double StartTime { get; set; }
    public required double DurationS { get; set; }
    public required string WeatherMode { get; set; }
    public string? DemoSiteId { get; set; }
    public required bool Online { get; set; }
}

public sealed class DatasetFallbackNote
{
    public required string Id { get; set; }
    public required string Title { get; set; }
    public required DatasetStatus Status { get; set; }
    public required string Reason { get; set; }
}

public sealed class DatasetModelSummary
{
    public required int Nx { get; set; }
    public required int Ny { get; set; }
    public required int Cells { get; set; }
    public required double CellSizeM { get; set; }
    public required double ExtentM { get; set; }
    public double? HiResCellM { get; set; }
    public int? HiResNx { get; set; }
    public int? HiResNy { get; set; }
    public double? AtmosCellM { get; set; }
    public int? AtmosLevels { get; set; }
    public string? Tier { get; set; }
    public required double DurationS { get; set; }
    public required double StartTime { get; set; }
}

public sealed class DatasetTotals
{
    public required int Count { get; set; }
    public required OrderedDictionary<DatasetStatus, int> ByStatus { get; set; }
    public required double TransferredBytes { get; set; }
    public required double NetworkBytes { get; set; }
    public double? NetworkDecodedBytes { get; set; }
    public double? NetworkUnmeasuredBytes { get; set; }
    public required double CachedBytes { get; set; }
    public required int Requests { get; set; }
    public required double MemoryBytes { get; set; }
    public required double StoredBytes { get; set; }
    public required OrderedDictionary<DatasetOrigin, double> CellShareByOrigin { get; set; }
}

public sealed class DatasetSummary
{
    /// <summary>Always <see cref="Datasets.SchemaVersion"/>.</summary>
    public required int Schema { get; set; }
    public required string ScenarioId { get; set; }
    public required string ScenarioName { get; set; }
    public required double Seed { get; set; }
    public required double BuiltAt { get; set; }
    public required double BuildDurationMs { get; set; }
    public required DatasetModelSummary Model { get; set; }
    public required DatasetTotals Totals { get; set; }
    public required DatasetFallbackNote[] Fallbacks { get; set; }
    public required string[] Warnings { get; set; }
    public required DatasetReproduce Reproduce { get; set; }
    public WorkingMemory? WorkingMemory { get; set; }
    public DatasetSummary Copy() => (DatasetSummary)MemberwiseClone();
}

public sealed class SummaryInput
{
    public required string ScenarioId { get; set; }
    public required string ScenarioName { get; set; }
    public required double Seed { get; set; }
    public required double BuiltAt { get; set; }
    public required double BuildDurationMs { get; set; }
    public required DatasetModelSummary Model { get; set; }
    public required IReadOnlyList<string> Warnings { get; set; }
    public required DatasetReproduce Reproduce { get; set; }
    public WorkingMemory? WorkingMemory { get; set; }
}

public sealed class WeatherStaleness
{
    public required double AgeHours { get; set; }
    public required bool Stale { get; set; }
    public required double ThresholdHours { get; set; }
    public required string Message { get; set; }
}

public sealed class DatasetGroup
{
    public required DatasetRole Role { get; set; }
    public required string Title { get; set; }
    public required DatasetRecord[] Records { get; set; }
    public required double TransferredBytes { get; set; }
}

public sealed class TypedArrayFootprintOptions
{
    public IEnumerable<object>? Skip { get; set; }
    public int? MaxDepth { get; set; }
    public HashSet<object>? Counted { get; set; }
}

public sealed class TypedArrayFootprintResult
{
    public required double Bytes { get; set; }
    public required int Buffers { get; set; }
    public required OrderedDictionary<string, double> ByKey { get; set; }
}

public static class Datasets
{
    /// <summary>DATASETS_SCHEMA_VERSION.</summary>
    public const int SchemaVersion = 1;
    /// <summary>CANOPY_NATIVE_CELL_LABEL.</summary>
    public const string CanopyNativeCellLabel = "Native cell of the data used";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static IReadOnlyList<string> DatasetIds { get; } =
    [
        "terrain", "imagery", "vegetation-svtm", "canopy-height", "fire-history", "weather", "upper-air", "drought-history",
        "roads", "fire-trails", "homes", "zones", "place-names", "fuel-derived", "fuel-moisture", "user-edits", "bundled-site", "area-pack",
    ];

    public static IReadOnlyList<DatasetRole> RoleOrder { get; } =
    [
        DatasetRole.Terrain, DatasetRole.Imagery, DatasetRole.Vegetation, DatasetRole.Canopy, DatasetRole.Fuel, DatasetRole.FireHistory,
        DatasetRole.Weather, DatasetRole.UpperAir, DatasetRole.Context, DatasetRole.Derived, DatasetRole.User, DatasetRole.Bundle, DatasetRole.Pack,
    ];

    public static IReadOnlyDictionary<DatasetRole, string> RoleTitles { get; } = new Dictionary<DatasetRole, string>
    {
        [DatasetRole.Terrain] = "Ground shape",
        [DatasetRole.Imagery] = "Aerial photo",
        [DatasetRole.Vegetation] = "Vegetation",
        [DatasetRole.Canopy] = "Tree canopy",
        [DatasetRole.Fuel] = "Fuel",
        [DatasetRole.FireHistory] = "Fire history",
        [DatasetRole.Weather] = "Weather",
        [DatasetRole.UpperAir] = "Upper air",
        [DatasetRole.Context] = "Roads, homes and places",
        [DatasetRole.Derived] = "Worked out by the app",
        [DatasetRole.User] = "Your input",
        [DatasetRole.Bundle] = "Bundled with the app",
        [DatasetRole.Pack] = "Saved for offline use",
    };

    public static IReadOnlyDictionary<DatasetStatus, string> StatusTitles { get; } = new Dictionary<DatasetStatus, string>
    {
        [DatasetStatus.Used] = "Used",
        [DatasetStatus.Partial] = "Partly real data",
        [DatasetStatus.Fallback] = "Substitute used",
        [DatasetStatus.Unavailable] = "Not available",
        [DatasetStatus.Skipped] = "Not used",
        [DatasetStatus.User] = "Entered by you",
    };

    public static IReadOnlyDictionary<DatasetOrigin, string> OriginTitles { get; } = new Dictionary<DatasetOrigin, string>
    {
        [DatasetOrigin.Live] = "Downloaded now",
        [DatasetOrigin.Cache] = "Stored copy",
        [DatasetOrigin.AreaPack] = "Saved area pack",
        [DatasetOrigin.Bundled] = "Bundled with the app",
        [DatasetOrigin.Synthetic] = "Made up by the app",
        [DatasetOrigin.Preset] = "Designed by the app",
        [DatasetOrigin.User] = "Entered by you",
        [DatasetOrigin.Derived] = "Worked out from other data",
        [DatasetOrigin.None] = "Not obtained",
    };

    public static IReadOnlyDictionary<EvidenceLevel, string> EvidenceTitles { get; } = new Dictionary<EvidenceLevel, string>
    {
        [EvidenceLevel.Measured] = "Measured",
        [EvidenceLevel.Modelled] = "Modelled",
        [EvidenceLevel.Calibrated] = "Calibrated",
        [EvidenceLevel.Assumed] = "Assumed",
        [EvidenceLevel.Synthetic] = "Synthetic",
    };

    /// <summary>WEATHER_STALE_HOURS.</summary>
    public static double WeatherStaleHours(WeatherStaleKind kind) => kind == WeatherStaleKind.Forecast ? 6 : 24;

    // ── small pure helpers ──

    private static bool IsNum(double? v) => v is { } x && double.IsFinite(x);

    private static string Fixed(double v, int digits) => (v == 0 ? 0.0 : v).ToString("F" + digits.ToString(Inv), Inv);

    /// <summary>Bytes as text, BASE-10 like the Android storage screen.</summary>
    public static string FormatBytes(double? bytes)
    {
        if (!IsNum(bytes) || bytes!.Value <= 0) return "0 B";
        var b = bytes.Value;
        if (b < 1000) return $"{JsNumber(FsConv.Round(b))} B";
        string[] units = ["KB", "MB", "GB", "TB"];
        var v = b / 1000;
        var u = 0;
        while (FsConv.Round(v * 10) / 10 >= 1000 && u < units.Length - 1)
        {
            v /= 1000;
            u++;
        }

        return $"{Fixed(FsConv.Round(v * 10) / 10, 1)} {units[u]}";
    }

    /// <summary>A count with a thin space (U+2009) between thousands. Non-finite gives "0".</summary>
    public static string FormatCount(double? n)
    {
        if (!IsNum(n)) return "0";
        var s = JsNumber(FsConv.Round(n!.Value));
        var digits = s.TrimStart('-');
        if (!digits.All(char.IsAsciiDigit)) return s;
        var text = new StringBuilder(s[..^digits.Length]);
        for (var i = 0; i < digits.Length; i++)
        {
            if (i > 0 && (digits.Length - i) % 3 == 0) text.Append('\u2009');
            text.Append(digits[i]);
        }

        return text.ToString();
    }

    /// <summary>A share 0-1 as a percentage with one decimal below 10 %.</summary>
    public static string FormatPercent(double? fraction)
    {
        if (!IsNum(fraction)) return "0 %";
        var p = fraction!.Value * 100;
        if (p == 0) return "0 %";
        if (Math.Abs(p) < 0.1) return "<0.1 %";
        if (Math.Abs(p) < 10) return $"{Fixed(FsConv.Round(p * 10) / 10, 1)} %";
        return $"{JsNumber(FsConv.Round(p))} %";
    }

    private static DateTimeOffset Utc(double ms) => DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Truncate(ms));

    private static string IsoString(double ms) => Utc(ms).UtcDateTime.ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'fff'Z'", Inv);

    /// <summary>Epoch ms as an ISO date in UTC; "" for a non-finite time.</summary>
    public static string IsoDate(double? ms) => IsNum(ms) && ms!.Value > 0 ? IsoString(ms.Value)[..10] : "";

    /// <summary>The calendar day of an instant in New South Wales; "" for a non-finite time.</summary>
    public static string LocalDay(double? ms, string timeZone = "Australia/Sydney")
    {
        if (!IsNum(ms) || !(ms!.Value > 0)) return "";
        // Windows without ICU (InvariantGlobalization) does not know the IANA names.
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var zone)
            && !(timeZone.StartsWith("Australia/", StringComparison.Ordinal) && TimeZoneInfo.TryFindSystemTimeZoneById("AUS Eastern Standard Time", out zone)))
            return IsoDate(ms);
        return TimeZoneInfo.ConvertTime(Utc(ms.Value), zone).ToString("yyyy'-'MM'-'dd", Inv);
    }

    /// <summary>Epoch ms as "yyyy-mm-dd hh:mm UTC"; "" for a non-finite time.</summary>
    public static string IsoDateTime(double? ms) => IsNum(ms) && ms!.Value > 0 ? $"{IsoString(ms.Value)[..16].Replace('T', ' ')} UTC" : "";

    /// <summary>Duration in ms as "1.4 s" / "230 ms" / "2 min 5 s".</summary>
    public static string FormatDuration(double? ms)
    {
        if (!IsNum(ms) || ms!.Value < 0) return "0 ms";
        var x = ms.Value;
        if (x < 1000) return $"{JsNumber(FsConv.Round(x))} ms";
        if (x < 60_000) return $"{Fixed(x / 1000, 1)} s";
        var m = Math.Floor(x / 60_000);
        return $"{JsNumber(m)} min {JsNumber(FsConv.Round((x - m * 60_000) / 1000))} s";
    }

    /// <summary>Age of a time in hours (never negative).</summary>
    public static double AgeHours(double thenMs, double nowMs) => Math.Max(0, (nowMs - thenMs) / 3.6e6);

    /// <summary>"3 h old", "25 min old", "2 days old".</summary>
    public static string FormatAge(double hours)
    {
        if (!double.IsFinite(hours) || hours < 0) return "just now";
        if (hours < 1) return $"{JsNumber(Math.Max(1, FsConv.Round(hours * 60)))} min old";
        if (hours < 48) return $"{JsNumber(FsConv.Round(hours))} h old";
        return $"{JsNumber(FsConv.Round(hours / 24))} days old";
    }

    /// <summary>The TypeScript reads <c>vintage</c>, <c>origin</c>, <c>status</c> and <c>stats</c> of the record.</summary>
    public static WeatherStaleness WeatherStaleness(DatasetRecord rec, double nowMs, WeatherStaleKind kind)
    {
        var threshold = WeatherStaleHours(kind);
        var age = AgeHours(rec.Vintage.RetrievedAt, nowMs);
        var stale = rec.Origin != DatasetOrigin.Preset && rec.Origin != DatasetOrigin.User && rec.Origin != DatasetOrigin.Bundled && age > threshold;
        var what = rec.Origin == DatasetOrigin.Live ? "downloaded" : "stored";
        var message = stale
            ? $"Using weather {what} {IsoDateTime(rec.Vintage.RetrievedAt)}, {FormatAge(age)}: check it against your belt weather kit."
            : $"Weather {what} {FormatAge(age)}.";
        return new WeatherStaleness { AgeHours = age, Stale = stale, ThresholdHours = threshold, Message = message };
    }

    // ── order ──

    /// <summary>Canonical position of an id (unknown ids sort after the known ones).</summary>
    private static int OrderOf(string id)
    {
        for (var i = 0; i < DatasetIds.Count; i++)
            if (DatasetIds[i] == id) return i;
        return DatasetIds.Count;
    }

    private static int RoleRank(DatasetRole role)
    {
        for (var i = 0; i < RoleOrder.Count; i++)
            if (RoleOrder[i] == role) return i;
        return -1;
    }

    private static int StatusRank(DatasetStatus s) => s switch
    {
        DatasetStatus.Fallback => 0,
        DatasetStatus.Unavailable => 1,
        DatasetStatus.Partial => 2,
        DatasetStatus.Skipped => 3,
        DatasetStatus.User => 4,
        _ => 5,
    };

    /// <summary>
    /// <c>a.localeCompare(b, 'en')</c> for plain English text, without ICU: spaces before punctuation before digits before
    /// letters; letters without regard to case first, then lower case before upper case.
    /// </summary>
    public static int LocaleCompare(string a, string b)
    {
        static (int Kind, int Value) Key(char c) =>
            char.IsWhiteSpace(c) ? (0, c) : char.IsAsciiDigit(c) ? (3, c) : char.IsLetter(c) ? (4, char.ToLowerInvariant(c)) : char.IsSymbol(c) ? (2, c) : (1, c);
        var n = Math.Min(a.Length, b.Length);
        for (var i = 0; i < n; i++)
        {
            var c = Key(a[i]).CompareTo(Key(b[i]));
            if (c != 0) return c;
        }

        if (a.Length != b.Length) return a.Length.CompareTo(b.Length);
        for (var i = 0; i < n; i++)
            if (a[i] != b[i]) return char.IsLower(a[i]) ? -1 : 1;
        return 0;
    }

    public static int CompareDatasets(DatasetRecord a, DatasetRecord b)
    {
        var r = RoleRank(a.Role) - RoleRank(b.Role);
        if (r != 0) return r;
        var o = OrderOf(a.Id) - OrderOf(b.Id);
        if (o != 0) return o;
        return LocaleCompare(a.Title, b.Title);
    }

    /// <summary>A sorted COPY. Size and Network put the biggest first; Status the substitutes first; Age the oldest first.</summary>
    public static DatasetRecord[] SortDatasets(IReadOnlyList<DatasetRecord> records, DatasetSortKey by = DatasetSortKey.Order)
    {
        Comparison<DatasetRecord> key = by switch
        {
            DatasetSortKey.Order => (a, b) => (RoleRank(a.Role) * 1000 + OrderOf(a.Id)).CompareTo(RoleRank(b.Role) * 1000 + OrderOf(b.Id)),
            DatasetSortKey.Role => (a, b) => RoleRank(a.Role).CompareTo(RoleRank(b.Role)),
            DatasetSortKey.Size => (a, b) => b.Sizes.TransferredBytes.CompareTo(a.Sizes.TransferredBytes),
            DatasetSortKey.Network => (a, b) => b.Sizes.NetworkBytes.CompareTo(a.Sizes.NetworkBytes),
            DatasetSortKey.Name => (a, b) => LocaleCompare(a.Title.ToLowerInvariant(), b.Title.ToLowerInvariant()),
            DatasetSortKey.Status => (a, b) => StatusRank(a.Status).CompareTo(StatusRank(b.Status)),
            DatasetSortKey.Origin => (a, b) => LocaleCompare(Wire<DatasetOrigin>.Name(a.Origin), Wire<DatasetOrigin>.Name(b.Origin)),
            _ => (a, b) => a.Vintage.RetrievedAt.CompareTo(b.Vintage.RetrievedAt),
        };
        // A stable sort, as Array.prototype.sort is.
        return records.Order(Comparer<DatasetRecord>.Create((a, b) =>
        {
            var c = key(a, b);
            return c != 0 ? c : CompareDatasets(a, b);
        })).ToArray();
    }

    /// <summary>Records grouped by role in the canonical order; empty roles are left out.</summary>
    public static DatasetGroup[] GroupByRole(IReadOnlyList<DatasetRecord> records)
    {
        var output = new List<DatasetGroup>();
        foreach (var role in RoleOrder)
        {
            var rs = records.Where(r => r.Role == role).Order(Comparer<DatasetRecord>.Create(CompareDatasets)).ToArray();
            if (rs.Length > 0)
                output.Add(new DatasetGroup { Role = role, Title = RoleTitles[role], Records = rs, TransferredBytes = rs.Aggregate(0.0, (s, r) => s + r.Sizes.TransferredBytes) });
        }

        return [.. output];
    }

    public static DatasetRecord? FindDataset(IReadOnlyList<DatasetRecord>? records, string id) => records?.FirstOrDefault(r => r.Id == id);

    /// <summary>Data sets that are NOT what they say: a substitute, missing or partly filled.</summary>
    public static bool IsSubstitute(DatasetRecord r) => r.Status is DatasetStatus.Fallback or DatasetStatus.Unavailable or DatasetStatus.Partial;

    /// <summary>Credit lines for the map, de-duplicated, for the data sets that were really used.</summary>
    public static string[] CreditLines(IReadOnlyList<DatasetRecord>? records, IReadOnlyList<string>? ids = null)
    {
        var output = new List<string>();
        foreach (var r in records ?? [])
        {
            if (ids is not null && !ids.Contains(r.Id)) continue;
            if (r.Status is not (DatasetStatus.Used or DatasetStatus.Partial)) continue;
            if (r.Origin is DatasetOrigin.Synthetic or DatasetOrigin.Preset or DatasetOrigin.User or DatasetOrigin.Derived) continue;
            if (r.Role is DatasetRole.Bundle or DatasetRole.Pack or DatasetRole.Derived or DatasetRole.User) continue;
            var a = r.Attribution.Trim();
            if (a.Length > 0 && !output.Contains(a)) output.Add(a);
        }

        return [.. output];
    }

    /// <summary>The imagery credit for the map, with its capture date. "" when no imagery was used.</summary>
    public static string ImageryCredit(IReadOnlyList<DatasetRecord>? records)
    {
        var r = FindDataset(records, "imagery");
        if (r is null || r.Status is not (DatasetStatus.Used or DatasetStatus.Partial)) return "";
        var v = r.Vintage;
        var when = !string.IsNullOrEmpty(v.CapturedOn) ? $"; captured {v.CapturedOn}" : !string.IsNullOrEmpty(v.CaptureSummary) ? $"; {v.CaptureSummary}" : "";
        return $"Aerial photo {r.Attribution}{when}";
    }

    // ── memory of the arrays reachable from a value ──

    private static readonly HashSet<Type> Numbers =
    [
        typeof(sbyte), typeof(byte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong), typeof(float), typeof(double),
    ];

    /// <summary>The bytes of a numeric array (the C# of a typed array and its buffer), or null.</summary>
    private static double? ArrayBytes(object v) =>
        v is Array a && a.GetType().GetElementType() is { } e && Numbers.Contains(e) ? (double)a.LongLength * System.Runtime.InteropServices.Marshal.SizeOf(e) : null;

    /// <summary>What <c>Object.keys</c>, a Map, a Set or an Array would give: the children of a value with their key.</summary>
    private static List<(object? Value, string Key)> Children(object v)
    {
        var kids = new List<(object?, string)>();
        if (v is IDictionary map)
        {
            foreach (DictionaryEntry e in map) kids.Add((e.Value, Convert.ToString(e.Key, Inv) ?? ""));
        }
        else if (v is IEnumerable list)
        {
            foreach (var x in list) kids.Add((x, ""));
        }
        else
        {
            for (var type = v.GetType(); type is not null && type != typeof(object); type = type.BaseType)
                foreach (var f in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.FieldType.IsPointer || f.FieldType.IsPrimitive || f.FieldType.IsEnum || f.FieldType == typeof(string)) continue;
                    var name = f.Name.StartsWith('<') ? f.Name[1..f.Name.IndexOf('>')] : f.Name.TrimStart('_');
                    kids.Add((f.GetValue(v), JsonNamingPolicy.CamelCase.ConvertName(name)));
                }
        }

        return kids;
    }

    private static bool IsLeaf(object v) => v is string or Delegate or Type or MemberInfo || v.GetType().IsPrimitive || v.GetType().IsEnum;

    /// <summary>
    /// The memory of the numeric arrays reachable from a value: every distinct array is counted ONCE. Skip holds objects
    /// not to enter (and whose arrays are not counted). ByKey adds up the bytes under each key of the root. Pass the same
    /// Counted set to several calls to split one graph into parts.
    /// </summary>
    public static TypedArrayFootprintResult TypedArrayFootprint(object? root, TypedArrayFootprintOptions? opts = null)
    {
        var skip = new HashSet<object>(opts?.Skip ?? [], ReferenceEqualityComparer.Instance);
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var buffers = opts?.Counted ?? new HashSet<object>(ReferenceEqualityComparer.Instance);
        var before = buffers.Count;
        var skipBuffers = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var maxDepth = opts?.MaxDepth ?? 16;
        var byKey = new OrderedDictionary<string, double>();
        double bytes = 0;

        // The skipped objects' arrays first: they are excluded even when also reachable from elsewhere.
        var seenSkip = new HashSet<object>(ReferenceEqualityComparer.Instance);
        void CollectSkip(object? v, int d)
        {
            if (v is null || IsLeaf(v) || seenSkip.Contains(v) || d > maxDepth) return;
            if (ArrayBytes(v) is not null)
            {
                skipBuffers.Add(v);
                return;
            }

            seenSkip.Add(v);
            foreach (var (kid, _) in Children(v)) CollectSkip(kid, d + 1);
        }

        foreach (var s in skip) CollectSkip(s, 0);

        var stack = new Stack<(object? Value, string Key, int Depth)>();
        stack.Push((root, "", 0));
        while (stack.Count > 0)
        {
            var (v, key, d) = stack.Pop();
            if (v is null || IsLeaf(v) || skip.Contains(v)) continue;
            if (ArrayBytes(v) is { } n)
            {
                if (buffers.Contains(v) || skipBuffers.Contains(v)) continue;
                buffers.Add(v);
                bytes += n;
                if (key.Length > 0) byKey[key] = byKey.GetValueOrDefault(key) + n;
                continue;
            }

            if (seen.Contains(v) || d > maxDepth) continue;
            seen.Add(v);
            // Pushed in reverse so that they are visited in their natural order.
            var kids = Children(v);
            for (var i = kids.Count - 1; i >= 0; i--) stack.Push((kids[i].Value, key.Length > 0 ? key : kids[i].Key, d + 1));
        }

        return new TypedArrayFootprintResult { Bytes = bytes, Buffers = buffers.Count - before, ByKey = byKey };
    }

    // ── summary ──

    private static readonly DatasetRole[] MapRoles = [DatasetRole.Terrain, DatasetRole.Vegetation, DatasetRole.Canopy, DatasetRole.FireHistory];

    /// <summary>Totals over records. Pure: the same records always give the same numbers.</summary>
    public static DatasetSummary SummariseDatasets(IReadOnlyList<DatasetRecord> records, SummaryInput input)
    {
        var byStatus = new OrderedDictionary<DatasetStatus, int>();
        foreach (var s in Enum.GetValues<DatasetStatus>()) byStatus[s] = 0;
        double transferred = 0, network = 0, networkDecoded = 0, unmeasured = 0, cached = 0, memory = 0, stored = 0;
        var requests = 0;
        foreach (var r in records)
        {
            byStatus[r.Status]++;
            transferred += r.Sizes.TransferredBytes;
            network += r.Sizes.NetworkBytes;
            networkDecoded += r.Sizes.NetworkDecodedBytes ?? r.Sizes.NetworkBytes;
            unmeasured += r.Sizes.NetworkUnmeasuredBytes ?? 0;
            cached += r.Sizes.CachedBytes;
            requests += r.Sizes.Requests;
            memory += r.Sizes.MemoryBytes ?? 0;
            stored += r.Sizes.StoredOnDeviceBytes ?? 0;
        }

        var share = new OrderedDictionary<DatasetOrigin, double>();
        var maps = records.Where(r => MapRoles.Contains(r.Role) && r.Status != DatasetStatus.Skipped).ToList();
        foreach (var r in maps)
        {
            var f = Math.Min(1, Math.Max(0, r.Coverage.Fraction));
            var real = r.Origin;
            if (f > 0) share[real] = share.GetValueOrDefault(real) + f / maps.Count;
            if (f < 1)
            {
                var fill = r.Coverage.FilledOrigin ?? DatasetOrigin.Derived;
                share[fill] = share.GetValueOrDefault(fill) + (1 - f) / maps.Count;
            }
        }

        foreach (var k in share.Keys.ToList()) share[k] = FsConv.Round(share[k] * 1e6) / 1e6;
        var fallbacks = records
            .Where(r => IsSubstitute(r) || r.Vintage.Stale == true)
            .Select(r => new DatasetFallbackNote
            {
                Id = r.Id,
                Title = r.Title,
                Status = r.Status,
                Reason = r.FallbackReason ?? (r.Vintage.Stale == true
                    ? $"Stored data {JsNumber(FsConv.Round(r.Vintage.AgeHoursAtBuild ?? 0))} h old at build time (stale after {JsNumber(r.Vintage.StaleAfterHours ?? 0)} h)."
                    : r.Coverage.Note ?? StatusTitles[r.Status]),
            })
            .ToArray();
        var warnings = new List<string>();
        foreach (var w in input.Warnings)
            if (!string.IsNullOrEmpty(w) && !warnings.Contains(w)) warnings.Add(w);
        return new DatasetSummary
        {
            Schema = SchemaVersion,
            ScenarioId = input.ScenarioId,
            ScenarioName = input.ScenarioName,
            Seed = input.Seed,
            BuiltAt = input.BuiltAt,
            BuildDurationMs = input.BuildDurationMs,
            Model = input.Model,
            Totals = new DatasetTotals
            {
                Count = records.Count,
                ByStatus = byStatus,
                TransferredBytes = transferred,
                NetworkBytes = network,
                NetworkDecodedBytes = networkDecoded != network ? networkDecoded : null,
                NetworkUnmeasuredBytes = unmeasured > 0 ? unmeasured : null,
                CachedBytes = cached,
                Requests = requests,
                MemoryBytes = memory,
                StoredBytes = stored,
                CellShareByOrigin = share,
            },
            Fallbacks = fallbacks,
            Warnings = [.. warnings],
            Reproduce = input.Reproduce,
            WorkingMemory = input.WorkingMemory,
        };
    }

    private static readonly Regex Broken = new("(^|[^A-Za-z])(NaN|undefined|Infinity)([^A-Za-z]|$)", RegexOptions.CultureInvariant);
    private static readonly Regex Query = new("[?#&=]", RegexOptions.CultureInvariant);
    private static readonly Regex Credentials = new("[?#@]", RegexOptions.CultureInvariant);

    /// <summary>Problems with a list of records (empty = sound).</summary>
    public static string[] DatasetIssues(IReadOnlyList<DatasetRecord> records)
    {
        var output = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        static bool IntOk(double v) => double.IsFinite(v) && Math.Truncate(v) == v && v >= 0;
        foreach (var r in records)
        {
            if (r is null)
            {
                output.Add("a record is not an object");
                continue;
            }

            var at = r.Id ?? "?";
            if (!ids.Add(at)) output.Add($"{at}: duplicate id");
            foreach (var (k, v) in new[] { ("id", r.Id), ("title", r.Title), ("what", r.What), ("why", r.Why), ("attribution", r.Attribution), ("format", r.Format) })
                if (string.IsNullOrWhiteSpace(v)) output.Add($"{at}: '{k}' is empty");
            if (!Enum.IsDefined(r.Role)) output.Add($"{at}: unknown role '{r.Role}'");
            if (!Enum.IsDefined(r.Status)) output.Add($"{at}: unknown status '{r.Status}'");
            if (!Enum.IsDefined(r.Origin)) output.Add($"{at}: unknown origin '{r.Origin}'");
            if (r.Evidence is null || !Enum.IsDefined(r.Evidence.Level) || string.IsNullOrEmpty(r.Evidence.Note)) output.Add($"{at}: evidence missing");
            if (string.IsNullOrEmpty(r.Provider?.Name)) output.Add($"{at}: provider missing");
            if (string.IsNullOrEmpty(r.Licence?.Name)) output.Add($"{at}: licence missing");
            if (r.Endpoints is null || r.SourceServices is null || r.Stats is null || r.Warnings is null || r.Limitations is null) output.Add($"{at}: a list field is missing");
            var z = r.Sizes;
            if (z is null) output.Add($"{at}: sizes missing");
            else
            {
                foreach (var (k, v) in new[] { ("transferredBytes", z.TransferredBytes), ("networkBytes", z.NetworkBytes), ("cachedBytes", z.CachedBytes), ("requests", (double)z.Requests) })
                    if (!IntOk(v)) output.Add($"{at}: sizes.{k} = {JsNumber(v)}");
                foreach (var (k, v) in new[] { ("decodedBytes", z.DecodedBytes), ("memoryBytes", z.MemoryBytes), ("storedOnDeviceBytes", z.StoredOnDeviceBytes), ("networkDecodedBytes", z.NetworkDecodedBytes), ("networkUnmeasuredBytes", z.NetworkUnmeasuredBytes) })
                    if (v is { } x && !IntOk(x)) output.Add($"{at}: sizes.{k} = {JsNumber(x)}");
                if (IntOk(z.NetworkBytes) && z.NetworkUnmeasuredBytes is { } u && u > z.NetworkBytes) output.Add($"{at}: unmeasured network bytes exceed the network bytes");
                if (IntOk(z.TransferredBytes) && z.CachedBytes > z.TransferredBytes) output.Add($"{at}: stored-copy bytes exceed transferred bytes");
            }

            if (r.Coverage is null || !(r.Coverage.Fraction >= 0 && r.Coverage.Fraction <= 1)) output.Add($"{at}: coverage outside 0-1");
            if (r.Vintage is null || !(r.Vintage.RetrievedAt >= 0)) output.Add($"{at}: vintage.retrievedAt missing");
            if (IsSubstitute(r) && string.IsNullOrEmpty(r.FallbackReason) && string.IsNullOrEmpty(r.Coverage?.Note) && string.IsNullOrEmpty(r.Coverage?.FilledBy))
                output.Add($"{at}: {Wire<DatasetStatus>.Name(r.Status)} without a reason");
            foreach (var e in (r.Endpoints ?? []).Concat(r.SourceServices ?? []))
                if (Query.IsMatch(e.Path) || Credentials.IsMatch(e.Host)) output.Add($"{at}: endpoint with a query or credentials: {e.Host}{e.Path}");
            var bad = Broken.Match(StableStringify(r, 0));
            if (bad.Success) output.Add($"{at}: text contains '{bad.Groups[2].Value}'");
        }

        return [.. output];
    }

    /// <summary>The records with one added, or replacing the one with the same id (a new array; canonical order).</summary>
    public static DatasetRecord[] UpsertDataset(IReadOnlyList<DatasetRecord>? records, DatasetRecord record) =>
        SortDatasets([.. (records ?? []).Where(r => r.Id != record.Id), record]);

    /// <summary>The summary re-totalled over the records.</summary>
    public static DatasetSummary Resummarise(DatasetSummary summary, IReadOnlyList<DatasetRecord> records) =>
        SummariseDatasets(records, new SummaryInput
        {
            ScenarioId = summary.ScenarioId,
            ScenarioName = summary.ScenarioName,
            Seed = summary.Seed,
            BuiltAt = summary.BuiltAt,
            BuildDurationMs = summary.BuildDurationMs,
            Model = summary.Model,
            Warnings = summary.Warnings,
            Reproduce = summary.Reproduce,
            WorkingMemory = summary.WorkingMemory,
        });

    // ── exports: JSON, CSV, plain text ──

    /// <summary>A number as JavaScript's <c>String(number)</c> writes it.</summary>
    public static string JsNumber(double v)
    {
        if (double.IsNaN(v)) return "NaN";
        if (double.IsPositiveInfinity(v)) return "Infinity";
        if (double.IsNegativeInfinity(v)) return "-Infinity";
        if (v == 0) return "0";
        // The shortest digits that read back, then ECMAScript's choice between plain and exponent notation.
        var r = Math.Abs(v).ToString("R", Inv);
        var e = r.IndexOf('E');
        var exponent = e < 0 ? 0 : int.Parse(r.AsSpan(e + 1), NumberStyles.AllowLeadingSign, Inv);
        var mantissa = e < 0 ? r : r[..e];
        var point = mantissa.IndexOf('.');
        var all = point < 0 ? mantissa : mantissa.Remove(point, 1);
        var leading = all.Length - all.TrimStart('0').Length;
        var digits = all.Trim('0');
        var n = (point < 0 ? mantissa.Length : point) + exponent - leading; // the decimal point stands after digit n
        var k = digits.Length;
        string s;
        if (k <= n && n <= 21) s = digits + new string('0', n - k);
        else if (0 < n && n <= 21) s = digits[..n] + "." + digits[n..];
        else if (-6 < n && n <= 0) s = "0." + new string('0', -n) + digits;
        else s = (k == 1 ? digits : digits[..1] + "." + digits[1..]) + "e" + (n - 1 < 0 ? "-" : "+") + Math.Abs(n - 1).ToString(Inv);
        return v < 0 ? "-" + s : s;
    }

    private static void Quote(StringBuilder to, string s)
    {
        to.Append('"');
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            switch (c)
            {
                case '"': to.Append("\\\""); break;
                case '\\': to.Append("\\\\"); break;
                case '\b': to.Append("\\b"); break;
                case '\f': to.Append("\\f"); break;
                case '\n': to.Append("\\n"); break;
                case '\r': to.Append("\\r"); break;
                case '\t': to.Append("\\t"); break;
                default:
                    var lone = char.IsSurrogate(c) && !(char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
                        && !(char.IsLowSurrogate(c) && i > 0 && char.IsHighSurrogate(s[i - 1]));
                    if (c < 0x20 || lone) to.Append("\\u").Append(((int)c).ToString("x4", Inv));
                    else to.Append(c);
                    break;
            }
        }

        to.Append('"');
    }

    /// <summary>The keys and values of an object as the TypeScript one has them: absent (null) fields left out.</summary>
    private static IEnumerable<(string Key, object? Value)> Fields(object v)
    {
        foreach (var p in v.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (p.GetIndexParameters().Length > 0) continue;
            var x = p.GetValue(v);
            if (x is null && p.GetCustomAttribute<WireNullAttribute>() is null) continue;
            if (x is Delegate) continue;
            yield return (JsonNamingPolicy.CamelCase.ConvertName(p.Name), x);
        }
    }

    private static string KeyName(object key) => key is Enum e ? EnumName(e) : Convert.ToString(key, Inv) ?? "";

    private static string EnumName(Enum e)
    {
        var field = e.GetType().GetField(e.ToString());
        return field?.GetCustomAttribute<WireAttribute>()?.Name ?? e.ToString();
    }

    private static void Write(StringBuilder to, object? v, int indent, int depth)
    {
        void Break(int d)
        {
            if (indent > 0) to.Append('\n').Append(' ', indent * d);
        }

        switch (v)
        {
            case null: to.Append("null"); return;
            case string s: Quote(to, s); return;
            case bool b: to.Append(b ? "true" : "false"); return;
            case Enum e: Quote(to, EnumName(e)); return;
            case double or float or int or long or uint or ulong or short or ushort or byte or sbyte or decimal:
                var n = Convert.ToDouble(v, Inv);
                to.Append(double.IsFinite(n) ? JsNumber(n) : "null");
                return;
        }

        var list = v is ITuple t ? Enumerable.Range(0, t.Length).Select(i => t[i]).ToList() : v is IEnumerable and not IDictionary ? ((IEnumerable)v).Cast<object?>().ToList() : null;
        if (list is not null)
        {
            if (list.Count == 0)
            {
                to.Append("[]");
                return;
            }

            to.Append('[');
            for (var i = 0; i < list.Count; i++)
            {
                if (i > 0) to.Append(',');
                Break(depth + 1);
                Write(to, list[i], indent, depth + 1);
            }

            Break(depth);
            to.Append(']');
            return;
        }

        var fields = (v is IDictionary map ? map.Keys.Cast<object>().Select(k => (Key: KeyName(k), Value: map[k])) : Fields(v))
            .OrderBy(f => f.Key, StringComparer.Ordinal).ToList();
        if (fields.Count == 0)
        {
            to.Append("{}");
            return;
        }

        to.Append('{');
        for (var i = 0; i < fields.Count; i++)
        {
            if (i > 0) to.Append(',');
            Break(depth + 1);
            Quote(to, fields[i].Key);
            to.Append(indent > 0 ? ": " : ":");
            Write(to, fields[i].Value, indent, depth + 1);
        }

        Break(depth);
        to.Append('}');
    }

    /// <summary>JSON with sorted keys, absent fields left out, non-finite numbers as null. Same input, same text.</summary>
    public static string StableStringify(object? value, int indent = 2)
    {
        var to = new StringBuilder();
        Write(to, value, Math.Min(10, Math.Max(0, indent)), 0);
        return to.ToString();
    }

    /// <summary>Records (and optionally the summary) as stable JSON.</summary>
    public static string DatasetsToJson(IReadOnlyList<DatasetRecord> records, DatasetSummary? summary = null)
    {
        var all = new OrderedDictionary<string, object?> { ["schema"] = SchemaVersion, ["datasets"] = SortDatasets(records) };
        if (summary is not null) all["summary"] = summary;
        return StableStringify(all);
    }

    private static string CsvCell(object? v)
    {
        var s = v switch
        {
            null => "",
            double d => double.IsFinite(d) ? JsNumber(d) : "",
            int i => i.ToString(Inv),
            _ => Convert.ToString(v, Inv) ?? "",
        };
        return s.AsSpan().IndexOfAny("\",\r\n") >= 0 ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
    }

    private static string CsvRow(params object?[] cells) => string.Join(',', cells.Select(CsvCell));

    /// <summary>
    /// RFC 4180 CSV. One row per data set with the headline facts, or (stats: true) one row per stat. Line ends are CRLF.
    /// </summary>
    public static string DatasetsToCsv(IReadOnlyList<DatasetRecord> records, bool? stats = null)
    {
        var rs = SortDatasets(records);
        var rows = new List<string>();
        if (stats == true)
        {
            rows.Add(CsvRow("dataset", "label", "value", "raw", "unit", "hint"));
            foreach (var r in rs)
                foreach (var s in r.Stats) rows.Add(CsvRow(r.Id, s.Label, s.Value, s.Raw, s.Unit, s.Hint));
            return string.Join("\r\n", rows) + "\r\n";
        }

        rows.Add(CsvRow(
            "id", "role", "title", "status", "origin", "origin_detail", "provider", "licence", "attribution", "format", "kind",
            "transferred_bytes", "network_bytes", "network_decoded_bytes", "network_unmeasured_bytes", "cached_bytes", "decoded_bytes", "memory_bytes", "stored_bytes", "requests",
            "coverage_percent", "native_resolution_m", "model_resolution_m", "resampling", "captured_on", "retrieved_at", "evidence",
            "fallback_reason", "warnings", "endpoints"));
        foreach (var r in rs)
        {
            var z = r.Sizes;
            rows.Add(CsvRow(
                r.Id, Wire<DatasetRole>.Name(r.Role), r.Title, Wire<DatasetStatus>.Name(r.Status), Wire<DatasetOrigin>.Name(r.Origin), r.OriginDetail, r.Provider.Name, r.Licence.Name, r.Attribution, r.Format, Wire<DatasetKind>.Name(r.Kind),
                z.TransferredBytes, z.NetworkBytes, z.NetworkDecodedBytes, z.NetworkUnmeasuredBytes, z.CachedBytes, z.DecodedBytes, z.MemoryBytes, z.StoredOnDeviceBytes, z.Requests,
                FsConv.Round(r.Coverage.Fraction * 1000) / 10, r.Native?.ResolutionM, r.Model?.ResolutionM, r.Model is { } m ? Wire<DatasetResampling>.Name(m.Resampling) : null, r.Vintage.CapturedOn,
                r.Vintage.RetrievedAt > 0 ? IsoString(r.Vintage.RetrievedAt) : "", Wire<EvidenceLevel>.Name(r.Evidence.Level),
                r.FallbackReason, string.Join(" | ", r.Warnings), string.Join(" | ", r.Endpoints.Select(e => $"{e.Host}{e.Path}"))));
        }

        return string.Join("\r\n", rows) + "\r\n";
    }

    private static string Line(string label, string? value) => !string.IsNullOrEmpty(value) ? $"   {label}: {value}" : "";

    /// <summary>" (1.2 MB uncompressed)" and the like after a network figure; "" when nothing to say.</summary>
    private static string NetworkNote(double networkBytes, double? decoded, double? unmeasured)
    {
        var parts = new List<string>();
        if (decoded is { } d && FormatBytes(d) != FormatBytes(networkBytes)) parts.Add($"{FormatBytes(d)} uncompressed");
        if (unmeasured is { } u && u != 0 && !double.IsNaN(u))
            parts.Add(u >= networkBytes ? "at most: the compressed size was not reported" : $"{FormatBytes(u)} of it counted uncompressed, the compressed size was not reported");
        return parts.Count > 0 ? $" ({string.Join("; ", parts)})" : "";
    }

    private static string Dim(DatasetGridInfo? g)
    {
        if (g is null) return "";
        var parts = new List<string>();
        if (g.ResolutionM is { } res) parts.Add($"{JsNumber(res)} m cells");
        if (g.Width is { } w && g.Height is { } h) parts.Add($"{FormatCount(w)} x {FormatCount(h)}");
        if (g.Features is { } f) parts.Add($"{FormatCount(f)} features");
        if (g.Points is { } p) parts.Add($"{FormatCount(p)} points");
        if (g.Records is { } n) parts.Add($"{FormatCount(n)} records");
        return string.Join(", ", parts);
    }

    /// <summary>Plain-text report for sharing (no markup).</summary>
    public static string DatasetsToText(IReadOnlyList<DatasetRecord> records, DatasetSummary? summary = null)
    {
        var output = new List<string>();
        void Add(params string[] lines) => output.AddRange(lines.Where(l => l.Length > 0));
        if (summary is not null)
        {
            var m = summary.Model;
            var t = summary.Totals;
            Add($"FireSim data sets: {summary.ScenarioName}");
            Add($"Scenario {summary.ScenarioId}, seed {JsNumber(summary.Seed)}");
            Add($"Built {IsoDateTime(summary.BuiltAt)} in {FormatDuration(summary.BuildDurationMs)}");
            Add($"Model: {FormatCount(m.Nx)} x {FormatCount(m.Ny)} cells of {JsNumber(m.CellSizeM)} m ({Fixed(m.ExtentM / 1000, m.ExtentM % 1000 != 0 ? 1 : 0)} km square)");
            Add($"Data obtained: {FormatBytes(t.TransferredBytes)} ({FormatBytes(t.NetworkBytes)} over the network{NetworkNote(t.NetworkBytes, t.NetworkDecodedBytes, t.NetworkUnmeasuredBytes)}, {FormatBytes(t.CachedBytes)} from stored copies, the rest from files shipped with the app), {FormatCount(t.Requests)} {(t.Requests == 1 ? "request" : "requests or file reads")}");
            var box = summary.Reproduce.Bbox;
            Add($"Area: {string.Join(", ", new[] { box.West, box.South, box.East, box.North }.Select(v => Fixed(v, 4)))} (west, south, east, north)");
            if (summary.Fallbacks.Length > 0)
            {
                output.Add("");
                output.Add("Not real data, or only partly:");
                foreach (var f in summary.Fallbacks) Add($" - {f.Title} ({StatusTitles[f.Status]}): {f.Reason}");
            }

            output.Add("");
        }

        var n = 0;
        foreach (var g in GroupByRole(records))
        {
            Add(g.Title.ToUpperInvariant());
            foreach (var r in g.Records)
            {
                n++;
                Add($"{n.ToString(Inv)}. {r.Title} [{StatusTitles[r.Status]}, {OriginTitles[r.Origin]}]");
                Add(Line("What", r.What), Line("Used for", r.Why));
                Add(Line("Provider", $"{r.Provider.Name}{(!string.IsNullOrEmpty(r.Provider.Url) ? $" ({r.Provider.Url})" : "")}"));
                Add(Line("Licence", $"{r.Licence.Name}{(!string.IsNullOrEmpty(r.Licence.Url) ? $" ({r.Licence.Url})" : "")}"));
                Add(Line("Credit", r.Attribution));
                Add(Line("From", r.OriginDetail));
                Add(Line(r.Status == DatasetStatus.Partial ? "Only partly real because" : r.Status == DatasetStatus.Skipped ? "Note" : "Why a substitute", r.FallbackReason));
                var v = r.Vintage;
                Add(Line("Captured", string.Join(": ", new[] { v.CapturedOn, v.CapturedNote }.Where(x => !string.IsNullOrEmpty(x)))));
                Add(Line("Copy obtained", v.RetrievedAt > 0 ? $"{(v.RetrievedBasis == RetrievedBasis.BundleCapture ? IsoDate(v.RetrievedAt) : IsoDateTime(v.RetrievedAt))} ({Wire<RetrievedBasis>.Name(v.RetrievedBasis).Replace('-', ' ')})" : ""));
                Add(Line("Version", string.Join(": ", new[] { v.Version, v.VersionNote }.Where(x => !string.IsNullOrEmpty(x)))), Line("Current to", v.CurrentTo));
                var s = r.Sizes;
                var bundled = Math.Max(0, s.TransferredBytes - s.NetworkBytes - s.CachedBytes);
                Add(Line("Size", $"{FormatBytes(s.TransferredBytes)}{(s.Estimate == true ? " (estimate)" : "")} in all: {FormatBytes(s.NetworkBytes)} over the network{NetworkNote(s.NetworkBytes, s.NetworkDecodedBytes, s.NetworkUnmeasuredBytes)}, {FormatBytes(s.CachedBytes)} from stored copies or packs, {FormatBytes(bundled)} from files shipped with the app; {FormatCount(s.Requests)} {(s.Requests == 1 ? "request" : "requests")}{(s.DecodedBytes is { } dec ? $"; {FormatBytes(dec)} decoded" : "")}{(s.MemoryBytes is { } mem ? $"; {FormatBytes(mem)} in memory" : "")}{(s.StoredOnDeviceBytes is { } sto && sto != 0 ? $"; {FormatBytes(sto)} stored on the device" : "")}"));
                if (r.Origin != DatasetOrigin.None) Add(Line("Coverage", $"{FormatPercent(r.Coverage.Fraction)} of the area{(!string.IsNullOrEmpty(r.Coverage.FilledBy) ? $"; the rest: {r.Coverage.FilledBy}" : "")}"));
                Add(Line("As published", Dim(r.Native)), Line("In the model", r.Model is { } im ? $"{Dim(im)}{(Dim(im).Length > 0 ? ", " : "")}{Wire<DatasetResampling>.Name(im.Resampling).Replace('-', ' ')}" : ""));
                Add(Line("Coordinates", r.Crs is { } crs ? $"{crs.Native} -> {crs.ToModel}" : ""));
                Add(Line("Read from", string.Join("; ", r.Endpoints.Select(e => $"{e.Host}{e.Path}"))));
                Add(Line("Original service", string.Join("; ", r.SourceServices.Select(e => $"{e.Host}{e.Path}"))));
                Add(Line("Format", r.Format));
                Add(Line("Trust", $"{EvidenceTitles[r.Evidence.Level]}: {r.Evidence.Note}{(!string.IsNullOrEmpty(r.Evidence.SpecRef) ? $" ({r.Evidence.SpecRef})" : "")}"));
                foreach (var st in r.Stats) Add($"   - {st.Label}: {st.Value}");
                foreach (var w in r.Warnings) Add($"   ! {w}");
                foreach (var l in r.Limitations) Add($"   * {l}");
                output.Add("");
            }
        }

        return Regex.Replace(string.Join('\n', output), "\n{3,}", "\n\n").TrimEnd() + "\n";
    }
}
