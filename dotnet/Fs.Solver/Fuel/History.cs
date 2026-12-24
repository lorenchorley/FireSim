// src/fuel/history.ts: fire history records and their raster.
using System.Text.Json;

namespace Fs.Solver.Fuel;

public sealed class HistoryRaster
{
    public required float[] TimeSinceFire { get; set; }
    public required byte[] LastFireKind { get; set; }
    public required byte[] FireCount30 { get; set; }
    public required byte[] FireCountTfi { get; set; }
    public required FuelHistoryCompact Compact { get; set; }
    public required List<FireHistoryRecord> Included { get; set; }
    public required List<FireHistoryRecord> ActiveFires { get; set; }
    public required List<string> Warnings { get; set; }
    public string? Source { get; set; }
}

public sealed class ParsedFireHistory
{
    public required List<FireHistoryRecord> Records { get; set; }
    public double? VerDate { get; set; }
    public required int Skipped { get; set; }
}

public enum InclusionStatus
{
    [Wire("included")] Included,
    [Wire("active")] Active,
    [Wire("future")] Future,
    [Wire("undatedCurrentSeason")] UndatedCurrentSeason,
}

public sealed class IncludedFires
{
    public required List<FireHistoryRecord> Included { get; set; }
    public required List<FireHistoryRecord> ActiveFires { get; set; }
    public required List<string> Warnings { get; set; }
}

public sealed class RasteriseHistoryOptions
{
    public Action<FuelParams>? Params { get; set; }
    public double? VerDate { get; set; }
    public byte[]? ClassId { get; set; }
}

public static class History
{
    public const int FireKindUserBurn = 3;

    public static double AestTime(string date, double hour) => throw new NotImplementedException();
    public static string AddDays(string date, int n) => throw new NotImplementedException();
    public static double SeasonMid(double season) => throw new NotImplementedException();
    public static double BurnTime(FireHistoryRecord r) => throw new NotImplementedException();
    public static ParsedFireHistory ParseFireHistoryWithMeta(JsonElement geojson, Action<FuelParams>? @params = null) => throw new NotImplementedException();
    public static List<FireHistoryRecord> ParseFireHistory(JsonElement geojson) => throw new NotImplementedException();
    public static InclusionStatus InclusionAt(FireHistoryRecord r, double t0, Action<FuelParams>? @params = null) => throw new NotImplementedException();
    public static IncludedFires SelectFires(IReadOnlyList<FireHistoryRecord> recs, double t0, Action<FuelParams>? @params = null) => throw new NotImplementedException();
    public static HistoryRaster RasteriseFireHistory(GridSpec grid, IReadOnlyList<FireHistoryRecord> recs, double t0, RasteriseHistoryOptions? opts = null) => throw new NotImplementedException();
    public static int CountShortIntervals(FuelHistoryCompact h, int k, double tfiYears) => throw new NotImplementedException();
    public static HistoryRaster EmptyHistory(GridSpec grid) => throw new NotImplementedException();
}
