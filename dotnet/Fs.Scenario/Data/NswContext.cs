// src/data/nswContext.ts: live queries of the NSW services for roads, fire trails, homes, zones and place names.
namespace Fs.Scenario.Data;

public class NswContextOptions
{
    public DatasetLedger? Ledger { get; set; }
    public Action<double, string>? OnProgress { get; set; }
    public CancellationToken Signal { get; set; }
    public double? Now { get; set; }
    public int? Retries { get; set; }
    public double? RetryDelayMs { get; set; }
    public int? Concurrency { get; set; }
    public double? TimeoutMs { get; set; }
    public double? DeadlineMs { get; set; }
    /// <summary>File id (default "live").</summary>
    public string? Id { get; set; }
}

public sealed class NswContextRequest : NswContextOptions
{
    public required LatLon Centre { get; set; }
    public required double Extent { get; set; }
}

public sealed class NswContextFileResult
{
    public required ContextFileV1 File { get; init; }
    public required List<ContextQueryId> Failed { get; init; }
    public required bool TimedOut { get; init; }
}

public sealed class NswContextUnavailableError : Exception
{
    public NswContextUnavailableError(string message, bool timedOut, Exception? cause = null) : base(message, cause) => throw new NotImplementedException();
    public bool TimedOut { get; }
}

public static class NswContext
{
    public const double ContextBboxGridDeg = 0.005;
    /// <summary>CONTEXT_MARGIN_M.</summary>
    public const double ContextMarginM = NswContextCore.ContextMarginM;
    public static IReadOnlyDictionary<ContextQueryId, string> ContextQueryLabels => throw new NotImplementedException();
    public static IReadOnlyDictionary<ContextQueryId, string> ContextDatasetId => throw new NotImplementedException();
    public static double[] ContextQueryBBox(LatLon centre, double extent, double marginM = ContextMarginM) => throw new NotImplementedException();
    public static string ContextCacheKey(double[] bbox) => throw new NotImplementedException();
    public static Task<NswContextFileResult> FetchNswContextFile(double[] bbox, NswContextOptions? opts = null) => throw new NotImplementedException();
    public static Task<ContextLayers> FetchNswContext(NswContextRequest o) => throw new NotImplementedException();
}
