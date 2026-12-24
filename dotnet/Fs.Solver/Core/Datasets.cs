// src/core/datasets.ts: the record of every data set a scenario used, and its text forms.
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
    [WirePlain] public required double[] Values { get; set; }
    [WirePlain] public double[]? Edges { get; set; }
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

    public static IReadOnlyList<string> DatasetIds => throw new NotImplementedException();
    public static IReadOnlyList<DatasetRole> RoleOrder => throw new NotImplementedException();
    public static IReadOnlyDictionary<DatasetRole, string> RoleTitles => throw new NotImplementedException();
    public static IReadOnlyDictionary<DatasetStatus, string> StatusTitles => throw new NotImplementedException();
    public static IReadOnlyDictionary<DatasetOrigin, string> OriginTitles => throw new NotImplementedException();
    public static IReadOnlyDictionary<EvidenceLevel, string> EvidenceTitles => throw new NotImplementedException();
    /// <summary>WEATHER_STALE_HOURS.</summary>
    public static double WeatherStaleHours(WeatherStaleKind kind) => throw new NotImplementedException();

    public static string FormatBytes(double? bytes) => throw new NotImplementedException();
    public static string FormatCount(double? n) => throw new NotImplementedException();
    public static string FormatPercent(double? fraction) => throw new NotImplementedException();
    public static string IsoDate(double? ms) => throw new NotImplementedException();
    public static string LocalDay(double? ms, string timeZone = "Australia/Sydney") => throw new NotImplementedException();
    public static string IsoDateTime(double? ms) => throw new NotImplementedException();
    public static string FormatDuration(double? ms) => throw new NotImplementedException();
    public static double AgeHours(double thenMs, double nowMs) => throw new NotImplementedException();
    public static string FormatAge(double hours) => throw new NotImplementedException();
    /// <summary>The TypeScript reads <c>vintage</c>, <c>origin</c>, <c>status</c> and <c>stats</c> of the record.</summary>
    public static WeatherStaleness WeatherStaleness(DatasetRecord rec, double nowMs, WeatherStaleKind kind) => throw new NotImplementedException();
    public static int CompareDatasets(DatasetRecord a, DatasetRecord b) => throw new NotImplementedException();
    public static DatasetRecord[] SortDatasets(IReadOnlyList<DatasetRecord> records, DatasetSortKey by = DatasetSortKey.Order) => throw new NotImplementedException();
    public static DatasetGroup[] GroupByRole(IReadOnlyList<DatasetRecord> records) => throw new NotImplementedException();
    public static DatasetRecord? FindDataset(IReadOnlyList<DatasetRecord>? records, string id) => throw new NotImplementedException();
    public static bool IsSubstitute(DatasetRecord r) => throw new NotImplementedException();
    public static string[] CreditLines(IReadOnlyList<DatasetRecord>? records, IReadOnlyList<string>? ids = null) => throw new NotImplementedException();
    public static string ImageryCredit(IReadOnlyList<DatasetRecord>? records) => throw new NotImplementedException();
    public static TypedArrayFootprintResult TypedArrayFootprint(object? root, TypedArrayFootprintOptions? opts = null) => throw new NotImplementedException();
    public static DatasetSummary SummariseDatasets(IReadOnlyList<DatasetRecord> records, SummaryInput input) => throw new NotImplementedException();
    public static string[] DatasetIssues(IReadOnlyList<DatasetRecord> records) => throw new NotImplementedException();
    public static DatasetRecord[] UpsertDataset(IReadOnlyList<DatasetRecord>? records, DatasetRecord record) => throw new NotImplementedException();
    public static DatasetSummary Resummarise(DatasetSummary summary, IReadOnlyList<DatasetRecord> records) => throw new NotImplementedException();
    public static string StableStringify(object? value, int indent = 2) => throw new NotImplementedException();
    public static string DatasetsToJson(IReadOnlyList<DatasetRecord> records, DatasetSummary? summary = null) => throw new NotImplementedException();
    public static string DatasetsToCsv(IReadOnlyList<DatasetRecord> records, bool? stats = null) => throw new NotImplementedException();
    public static string DatasetsToText(IReadOnlyList<DatasetRecord> records, DatasetSummary? summary = null) => throw new NotImplementedException();
}
