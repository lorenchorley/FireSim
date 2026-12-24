// src/data/nswContext.ts: live queries of the NSW services for roads, fire trails, homes, zones and place names.
using System.Globalization;
using Fs.Solver;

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
    public NswContextUnavailableError(string message, bool timedOut, Exception? cause = null) : base(message, cause) => TimedOut = timedOut;
    public bool TimedOut { get; }
}

public static class NswContext
{
    public const double ContextBboxGridDeg = 0.005;
    /// <summary>CONTEXT_MARGIN_M.</summary>
    public const double ContextMarginM = NswContextCore.ContextMarginM;

    public static IReadOnlyDictionary<ContextQueryId, string> ContextQueryLabels { get; } = new Dictionary<ContextQueryId, string>
    {
        [ContextQueryId.Roads] = "roads and tracks",
        [ContextQueryId.FireTrails] = "fire trails",
        [ContextQueryId.Homes] = "homes",
        [ContextQueryId.Zones] = "residential zones",
        [ContextQueryId.Places] = "place names",
        [ContextQueryId.Suburbs] = "suburb names",
    };

    public static IReadOnlyDictionary<ContextQueryId, string> ContextDatasetId { get; } = new Dictionary<ContextQueryId, string>
    {
        [ContextQueryId.Roads] = "roads",
        [ContextQueryId.FireTrails] = "fire-trails",
        [ContextQueryId.Homes] = "homes",
        [ContextQueryId.Zones] = "zones",
        [ContextQueryId.Places] = "place-names",
        [ContextQueryId.Suburbs] = "place-names",
    };

    /// <summary>The envelope of a domain, rounded outward to a grid so that nearby requests share a cache entry.</summary>
    public static double[] ContextQueryBBox(LatLon centre, double extent, double marginM = ContextMarginM)
    {
        var b = NswContextCore.ContextBBox(centre.Lat, centre.Lon, extent, marginM);
        const double g = ContextBboxGridDeg;
        static double R(double v) => double.Parse(JsFormat.ToFixed(v, 6), CultureInfo.InvariantCulture);
        return [R(Math.Floor(b[0] / g) * g), R(Math.Floor(b[1] / g) * g), R(Math.Ceiling(b[2] / g) * g), R(Math.Ceiling(b[3] / g) * g)];
    }

    public static string ContextCacheKey(double[] bbox) => $"context/v1/{string.Join(',', bbox.Select(v => JsFormat.ToFixed(v, 3)))}";

    // ── Requests ────────────────────────────────────────────────────────────

    private sealed class ArcGisBodyError
    {
        public double? Code { get; set; }
        public string? Message { get; set; }
    }

    private sealed class ArcGisBody
    {
        public ArcGisBodyError? Error { get; set; }
        public long[]? ObjectIds { get; set; }
        public EsriFeature[]? Features { get; set; }
    }

    // An error the service reported inside a 200 answer. Refusals and missing layers do not get better with time.
    private sealed class ArcGisError(string url, double code, string message)
        : Exception($"{url}: {code.ToString(CultureInfo.InvariantCulture)} {message}")
    {
        public bool Transient => code is not (401 or 403 or 404 or 498 or 499);
    }

    private static bool IsAbort(Exception e, CancellationToken signal) => e is HttpError { Kind: HttpErrorKind.Aborted } || signal.IsCancellationRequested;

    private static bool IsTransient(Exception e) => e switch { HttpError h => h.Transient, ArcGisError a => a.Transient, _ => true };

    // Promise.all: the first failure ends the wait; the other tasks run on until they are cancelled.
    private static async Task<T[]> All<T>(IReadOnlyList<Task<T>> tasks)
    {
        var waiting = new List<Task<T>>(tasks);
        while (waiting.Count > 0)
        {
            var done = await Task.WhenAny(waiting).ConfigureAwait(false);
            waiting.Remove(done);
            if (!done.IsCompletedSuccessfully)
            {
                foreach (var other in waiting) _ = other.ContinueWith(t => t.Exception, TaskScheduler.Default);
                await done.ConfigureAwait(false);
            }
        }
        var results = new T[tasks.Count];
        for (int i = 0; i < results.Length; i++) results[i] = await tasks[i].ConfigureAwait(false);
        return results;
    }

    /// <summary>
    /// The layers of an envelope as a version-1 file. Throws only when cancelled or when every layer failed; otherwise
    /// <see cref="NswContextFileResult.Failed"/> names the layers that are missing.
    /// </summary>
    public static async Task<NswContextFileResult> FetchNswContextFile(double[] bbox, NswContextOptions? opts = null)
    {
        var o = opts ?? new NswContextOptions();
        int retries = o.Retries ?? 3;
        double retryDelayMs = o.RetryDelayMs ?? Http.GetHttpConfig().RetryDelayMs * 3; // 1.5 s, then doubled
        var slots = new SemaphoreSlim(Math.Max(1, o.Concurrency ?? 4));

        // The caller's cancellation is `caller`; the requests listen to `signal`, which also ends at the deadline.
        var caller = o.Signal;
        using var deadline = new CancellationTokenSource();
        using var work = CancellationTokenSource.CreateLinkedTokenSource(caller, deadline.Token);
        var signal = work.Token;
        if (o.DeadlineMs is double ms && ms > 0) deadline.CancelAfter(TimeSpan.FromMilliseconds(ms));

        var gate = new Lock();
        int done = 0;
        int total = NswContextCore.ContextQueryIds.Count * 2; // one id query and at least one feature request a layer
        double shown = 0;
        void Tick(string what)
        {
            lock (gate)
            {
                done++;
                shown = Math.Max(shown, Math.Min(0.99, (double)done / total));
                o.OnProgress?.Invoke(shown, $"Roads, homes and place names: {what} ({done}/{total})");
            }
        }

        // One POST with retries: ArcGIS reports many failures as HTTP 200 with an `error` body.
        async Task<ArcGisBody> Post(ContextQueryId id, IReadOnlyDictionary<string, string> form, string note)
        {
            var q = NswContextCore.ContextQueries[id];
            string url = Http.ServiceUrl(q.Service, $"{q.Path}/query");
            double timeoutMs = o.TimeoutMs ?? q.TimeoutMs;
            for (int attempt = 0; ; attempt++)
            {
                signal.ThrowIfCancellationRequested();
                try
                {
                    ArcGisBody body;
                    await slots.WaitAsync(signal).ConfigureAwait(false);
                    try
                    {
                        var request = new RequestOptions { Form = form, Retries = 0, TimeoutMs = timeoutMs, Signal = signal };
                        if (o.Ledger != null)
                        {
                            request.Ledger = o.Ledger;
                            request.Tag = ContextDatasetId[id];
                            request.Note = $"{ContextQueryLabels[id]}: {note}{(attempt > 0 ? $", retry {attempt}" : "")}";
                        }
                        body = await Http.FetchJson<ArcGisBody>(url, request).ConfigureAwait(false);
                    }
                    finally
                    {
                        slots.Release();
                    }
                    if (body.Error != null) throw new ArcGisError(url, body.Error.Code ?? 500, body.Error.Message ?? "error");
                    return body;
                }
                catch (Exception e)
                {
                    if (IsAbort(e, signal)) throw new OperationCanceledException("Cancelled", e, signal);
                    // A connection that fails outright is retried once only, so that being offline shows quickly. A
                    // request that stalls (a time-out) is retried fully: the next one usually answers at once.
                    int limit = e is HttpError { Kind: HttpErrorKind.Network } ? Math.Min(retries, 1) : retries;
                    if (attempt >= limit || !IsTransient(e)) throw;
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(0, retryDelayMs * FsMath.Pow(2, attempt))), signal).ConfigureAwait(false);
                }
            }
        }

        async Task<List<EsriFeature>> QueryLayer(ContextQueryId id)
        {
            var q = NswContextCore.ContextQueries[id];
            var ids = (await Post(id, NswContextCore.IdsQueryForm(q, bbox), "object ids").ConfigureAwait(false)).ObjectIds ?? [];
            Tick(ContextQueryLabels[id]);
            var chunks = ids.Chunk(q.Chunk).ToList();
            lock (gate) total += chunks.Count - 1; // the estimate counted one feature request
            async Task<EsriFeature[]> Features(long[] chunk)
            {
                var body = await Post(id, NswContextCore.FeaturesQueryForm(q, chunk), $"{chunk.Length} features").ConfigureAwait(false);
                Tick(ContextQueryLabels[id]);
                return body.Features ?? [];
            }
            var parts = await All(chunks.Select(Features).ToList()).ConfigureAwait(false);
            return parts.SelectMany(p => p).ToList();
        }

        var features = new ContextFeatures();
        var failed = new List<ContextQueryId>();
        Exception? lastError = null;
        bool timedOut;
        try
        {
            async Task Layer(ContextQueryId id)
            {
                try
                {
                    var list = await QueryLayer(id).ConfigureAwait(false);
                    lock (gate) features[id] = list;
                }
                catch (Exception e)
                {
                    caller.ThrowIfCancellationRequested();
                    lock (gate)
                    {
                        failed.Add(id); // an error, or the deadline
                        lastError = e;
                    }
                }
            }
            await Task.WhenAll(NswContextCore.ContextQueryIds.Select(Layer).ToList()).ConfigureAwait(false);
        }
        finally
        {
            timedOut = deadline.IsCancellationRequested;
            await work.CancelAsync().ConfigureAwait(false); // ends what still runs after the deadline
        }
        caller.ThrowIfCancellationRequested();
        if (failed.Count == NswContextCore.ContextQueryIds.Count)
        {
            string why = timedOut ? "timed out" : lastError?.Message ?? "";
            throw new NswContextUnavailableError($"NSW place services unavailable: {why}", timedOut, lastError);
        }
        failed.Sort((a, b) => ((int)a).CompareTo((int)b));
        string fetched = Datasets.LocalDay(o.Now ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        var file = NswContextCore.BuildContextFile(o.Id ?? "live", bbox, fetched, features);
        // A source whose layer is missing is not credited (places and suburbs are one source: either is enough).
        var read = NswContextCore.ContextQueryIds.Where(q => !failed.Contains(q)).Select(NswContextCore.SourceOfQuery).ToHashSet();
        file.Sources = file.Sources.Where(s => read.Contains(s.Id)).ToArray();
        o.OnProgress?.Invoke(1, "Roads, homes and place names ready");
        return new NswContextFileResult { File = file, Failed = failed, TimedOut = timedOut && failed.Count > 0 };
    }

    /// <summary>The same around a scenario, in local metres about its centre.</summary>
    public static async Task<ContextLayers> FetchNswContext(NswContextRequest o)
    {
        var result = await FetchNswContextFile(ContextQueryBBox(o.Centre, o.Extent), o).ConfigureAwait(false);
        return ContextLayersExt.DecodeContext(result.File, o.Centre, ContextOrigin.Live);
    }
}
