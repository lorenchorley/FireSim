// src/scenario/context.ts: roads, fire trails, homes, zones and place names of an area, offline first.
using Trace = System.Diagnostics.Trace;
using System.Text.Json;
using System.Text.Json.Serialization;
using Fs.Scenario.Data;

namespace Fs.Scenario;

public sealed class ContextRequest : LayerContext
{
    /// <summary>Clock (unix ms): the age of stored entries and the date of a live query.</summary>
    public double? Now { get; set; }
    /// <summary>Progress 0-1 with a message while a live query runs.</summary>
    public Action<double, string>? OnProgress { get; set; }
    /// <summary>Override of ScenarioParams.ContextLiveTimeoutMs.</summary>
    public double? LiveTimeoutMs { get; set; }
}

/// <summary>Where the context came from, for the data set records.</summary>
public sealed class ContextInfo
{
    public string? SiteId { get; set; }
    public string? PackName { get; set; }
    /// <summary>Epoch ms a stored live result was downloaded.</summary>
    public double? CachedAt { get; set; }
    /// <summary>A bundled file covers only part of the area.</summary>
    public bool? Partial { get; set; }
    /// <summary>Layers a live query could not read or finish.</summary>
    public List<ContextQueryId>? Failed { get; set; }
    public bool? TimedOut { get; set; }
    /// <summary>Wall time of the whole chain (ms).</summary>
    public double DurationMs { get; set; }
    /// <summary>Size (bytes) of the file when it was read as a file.</summary>
    public double? FileBytes { get; set; }
}

public sealed class ContextResult
{
    /// <summary>The layers in local metres about the centre, or null when no source had any.</summary>
    public ContextLayers? Context { get; set; }
    /// <summary>Null is the TypeScript 'none'.</summary>
    public ContextOrigin? Origin { get; set; }
    public required List<string> Warnings { get; set; }
    /// <summary>The version-1 file the layers were decoded from.</summary>
    public ContextFileV1? File { get; set; }
    public required ContextInfo Info { get; set; }
}

/// <summary>What <see cref="Context.ResolveContextFile"/> found.</summary>
public sealed class FoundContext
{
    public ContextFileV1? File { get; set; }
    public ContextOrigin? Origin { get; set; }
    public required List<string> Warnings { get; set; }
    public required ContextInfo Info { get; set; }
}

public static class Context
{
    /// <summary>Ledger tag of the shared context file.</summary>
    public const string ContextFileTag = "context-file";

    /// <summary>Area-pack item name of the context file.</summary>
    public const string ContextPackItem = "context";

    const double DayMs = 86_400_000;
    /// <summary>Stored entries kept (the oldest are dropped).</summary>
    const int CacheEntries = 10;

    sealed class CacheEntry
    {
        /// <summary>Unix ms when the live query ran.</summary>
        [JsonPropertyName("t")] public double T { get; set; }
        [JsonPropertyName("file")] public JsonElement File { get; set; }
        /// <summary>Size of the file as JSON (bytes).</summary>
        [JsonPropertyName("n"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? N { get; set; }
    }

    /// <summary>True for a well-formed version-1 file.</summary>
    public static bool IsContextFile(ContextFileV1? f) =>
        f is { Version: 1, Roads: not null, FireTrails: not null, Zones: not null, Homes: not null, Places: not null, Sources: not null };

    static ContextFileV1? FileOf(JsonElement? json)
    {
        if (json is not { ValueKind: JsonValueKind.Object } j) return null;
        ContextFileV1? f = ContextLayersExt.FromJson(j.GetRawText());
        return IsContextFile(f) ? f : null;
    }

    static JsonElement JsonOf(ContextFileV1 file)
    {
        using JsonDocument doc = JsonDocument.Parse(ContextLayersExt.ToJson(file));
        return doc.RootElement.Clone();
    }

    static async Task<ContextFileV1?> BundledFile(string site, CancellationToken signal, TraceOptions? trace)
    {
        try { return FileOf(await Assets.LoadAssetJson($"demo/{site}/context.json", signal, trace)); }
        catch (Exception e) when (e is not NotImplementedException) { return null; }
    }

    static async Task<CacheEntry?> Entry(IKV kv, string key)
    {
        try { return await kv.Get<CacheEntry>(key); }
        catch (Exception e) when (e is not (OperationCanceledException or NotImplementedException)) { return null; }
    }

    /// <summary>
    /// Finds the context file of an area: bundled site, area pack, fresh stored copy, live query, older data, nothing.
    /// <paramref name="fresh"/> (area-pack download) asks the services before the pack and the stored copy.
    /// </summary>
    public static async Task<FoundContext> ResolveContextFile(ContextRequest req, bool fresh = false)
    {
        CancellationToken signal = req.Signal;
        IKV kv = req.Kv ?? Data.Cache.OpenCache();
        double now = req.Now ?? Build.Now();
        var warnings = new List<string>();
        double[] bbox = NswContext.ContextQueryBBox(req.Centre, req.Extent);
        string key = NswContext.ContextCacheKey(bbox);
        TraceOptions? trace = req.Ledger != null ? new TraceOptions { Tag = ContextFileTag, Ledger = req.Ledger } : null;
        FoundContext Found(ContextFileV1 file, ContextOrigin origin, ContextInfo? info = null) => new() { File = file, Origin = origin, Warnings = warnings, Info = info ?? new ContextInfo() };
        signal.ThrowIfCancellationRequested();

        // 1. Bundled demo site.
        string? site = ContextLayersExt.DemoSiteCovering(req.Centre, req.Extent);
        if (!string.IsNullOrEmpty(site))
        {
            ContextFileV1? bundled = await BundledFile(site, signal, trace);
            signal.ThrowIfCancellationRequested();
            if (bundled != null) return Found(bundled, ContextOrigin.Bundled, new ContextInfo { SiteId = site });
        }

        // 2. Area pack.
        async Task<(ContextFileV1 File, string Pack)?> FromPack()
        {
            try
            {
                foreach (AreaPackMeta m in await Data.Cache.FindAreaPacks(req.Centre, req.Extent, kv))
                {
                    if (!m.ItemNames.Contains(ContextPackItem)) continue;
                    ContextFileV1? f = FileOf(await Data.Cache.LoadAreaPackItem<JsonElement>(m.Id, ContextPackItem, kv, trace));
                    if (f != null) return (f, m.Name);
                }
            }
            catch (Exception e) when (e is not (OperationCanceledException or NotImplementedException))
            {
                // No pack store.
            }
            return null;
        }
        if (!fresh)
        {
            var pack = await FromPack();
            signal.ThrowIfCancellationRequested();
            if (pack is { } p) return Found(p.File, ContextOrigin.AreaPack, new ContextInfo { PackName = p.Pack });
        }

        // 3. Fresh stored copy.
        double t0 = req.Ledger != null ? req.Ledger.Now() : 0;
        CacheEntry? raw = await Entry(kv, key);
        signal.ThrowIfCancellationRequested();
        ContextFileV1? cached = raw != null ? FileOf(raw.File) : null;
        double cachedAt = cached != null ? raw!.T : 0;
        void TraceCached()
        {
            if (cached == null) return;
            Data.Ledger.TraceRead(trace, LedgerSource.Cache, new LedgerWhere { Host = "context-cache", Path = $"/{key}" }, ContextLayersExt.ToJson(cached).Length,
                new TraceReadExtra { CachedAt = cachedAt, At = t0, DurationMs = req.Ledger != null ? req.Ledger.Now() - t0 : 0 });
        }
        if (!fresh && cached != null && now - cachedAt <= ScenarioParams.ContextFreshDays * DayMs)
        {
            TraceCached();
            return Found(cached, ContextOrigin.Cache, new ContextInfo { CachedAt = cachedAt });
        }

        // 4. Live query.
        bool timedOutLive = false;
        bool liveFailed = false;
        if (req.Online)
        {
            var live = await LiveQuery(req, bbox, now);
            if (live.Result is { } result)
            {
                if (result.Failed.Count > 0) warnings.Add(result.TimedOut ? Messages.ContextSlow(FailedLabels(result.Failed), BudgetS(req)) : Messages.ContextMissing(FailedLabels(result.Failed)));
                // A partial result is not stored: the next build asks again.
                else await StoreInCache(kv, key, now, result.File, b => req.Ledger?.Stored(ContextFileTag, b));
                return Found(result.File, ContextOrigin.Live, new ContextInfo { Failed = result.Failed, TimedOut = result.TimedOut });
            }
            liveFailed = true;
            timedOutLive = live.TimedOut;
        }

        // 5. Older data is better than none.
        if (cached != null)
        {
            warnings.Add(Messages.ContextStale(Datasets.LocalDay(cachedAt)));
            TraceCached();
            return Found(cached, ContextOrigin.Cache, new ContextInfo { CachedAt = cachedAt });
        }
        if (fresh)
        {
            var pack = await FromPack();
            signal.ThrowIfCancellationRequested();
            if (pack is { } p) return Found(p.File, ContextOrigin.AreaPack, new ContextInfo { PackName = p.Pack });
        }
        foreach (string id in Layers.DemoCoverage(req).Partial)
        {
            ContextFileV1? f = await BundledFile(id, signal, trace);
            signal.ThrowIfCancellationRequested();
            if (f != null)
            {
                warnings.Add(Messages.ContextPartial);
                return Found(f, ContextOrigin.Bundled, new ContextInfo { SiteId = id, Partial = true });
            }
        }

        // 6. Nothing.
        if (!req.Online) warnings.Add(Messages.ContextOffline);
        else if (liveFailed && timedOutLive) warnings.Add(Messages.ContextTimedOut(BudgetS(req)));
        else warnings.Add(Messages.ContextFailed);
        return new FoundContext { File = null, Origin = null, Warnings = warnings, Info = new ContextInfo { TimedOut = liveFailed && timedOutLive ? true : null } };
    }

    /// <summary><see cref="ResolveContextFile"/> that turns an unexpected failure into a warning (not a cancellation).</summary>
    static async Task<FoundContext> ResolveSafely(ContextRequest req, bool fresh = false)
    {
        try
        {
            return await ResolveContextFile(req, fresh);
        }
        catch (Exception e) when (e is not NotImplementedException)
        {
            req.Signal.ThrowIfCancellationRequested();
            Trace.TraceWarning($"[context] places context failed: {e}");
            return new FoundContext { File = null, Origin = null, Warnings = [Messages.ContextFailed], Info = new ContextInfo() };
        }
    }

    /// <summary>The places context of an area. Fails only when the caller cancels.</summary>
    public static async Task<ContextResult> LoadContext(ContextRequest req)
    {
        double t0 = req.Ledger != null ? req.Ledger.Now() : Build.Now();
        double Took() => (req.Ledger != null ? req.Ledger.Now() : Build.Now()) - t0;
        FoundContext r = await ResolveSafely(req);
        ContextInfo info = r.Info;
        if (r.File == null)
        {
            info.DurationMs = Took();
            return new ContextResult { Context = null, Origin = null, Warnings = r.Warnings, File = null, Info = info };
        }
        try
        {
            ContextLayers context = ContextLayersExt.DecodeContext(r.File, req.Centre, r.Origin!.Value);
            double fileBytes = r.Origin == ContextOrigin.Live || req.Ledger == null ? 0 : req.Ledger.Totals(ContextFileTag).Bytes;
            info.DurationMs = Took();
            if (fileBytes != 0 && !double.IsNaN(fileBytes)) info.FileBytes = fileBytes;
            return new ContextResult { Context = context, Origin = r.Origin, Warnings = r.Warnings, File = r.File, Info = info };
        }
        catch (Exception e) when (e is not NotImplementedException)
        {
            info.DurationMs = Took();
            return new ContextResult { Context = null, Origin = null, Warnings = [.. r.Warnings, Messages.ContextFailed], File = null, Info = info };
        }
    }

    /// <summary>
    /// The context file to store in an area pack: the bundled file, else a fresh live query, else what an older pack or the
    /// cache holds.
    /// </summary>
    public static async Task<(ContextFileV1? File, List<string> Warnings)> ContextForPack(ContextRequest req)
    {
        var online = new ContextRequest
        {
            Centre = req.Centre,
            Extent = req.Extent,
            DemoSiteId = req.DemoSiteId,
            Online = true,
            Signal = req.Signal,
            Kv = req.Kv,
            Ledger = req.Ledger,
            Now = req.Now,
            OnProgress = req.OnProgress,
            LiveTimeoutMs = req.LiveTimeoutMs,
        };
        FoundContext r = await ResolveSafely(online, true);
        return (r.File, r.Warnings);
    }

    // ---- Live query and stored copies

    static string FailedLabels(IReadOnlyList<ContextQueryId> failed) => string.Join(", ", failed.Select(f => NswContext.ContextQueryLabels[f]));

    /// <summary>The time budget of the live query (s), as shown in warnings.</summary>
    static double BudgetS(ContextRequest req) => (req.LiveTimeoutMs ?? ScenarioParams.ContextLiveTimeoutMs) / 1000;

    /// <summary>One live query with the caller's cancellation and the time budget.</summary>
    static async Task<(NswContextFileResult? Result, bool TimedOut)> LiveQuery(ContextRequest req, double[] bbox, double now)
    {
        try
        {
            NswContextFileResult result = await NswContext.FetchNswContextFile(bbox, new NswContextOptions
            {
                Now = now,
                DeadlineMs = req.LiveTimeoutMs ?? ScenarioParams.ContextLiveTimeoutMs,
                Ledger = req.Ledger,
                Signal = req.Signal,
                OnProgress = req.OnProgress,
            });
            return (result, false);
        }
        catch (Exception e) when (e is not NotImplementedException)
        {
            req.Signal.ThrowIfCancellationRequested();
            return (null, e is NswContextUnavailableError { TimedOut: true });
        }
    }

    static async Task StoreInCache(IKV kv, string key, double t, ContextFileV1 file, Action<double>? stored)
    {
        try
        {
            double n = ContextLayersExt.ToJson(file).Length;
            await kv.Put(key, new CacheEntry { T = t, File = JsonOf(file), N = n });
            stored?.Invoke(n);
            List<string> keys = await kv.Keys("context/v1/");
            if (keys.Count <= CacheEntries) return;
            var aged = new List<(string Key, double T)>();
            foreach (string k in keys) aged.Add((k, k == key ? t : (await Entry(kv, k))?.T ?? 0));
            // Stable, as Array.prototype.sort is.
            foreach (var old in aged.OrderBy(a => a.T).Take(aged.Count - CacheEntries)) await kv.Del(old.Key);
        }
        catch (Exception e) when (e is not (OperationCanceledException or NotImplementedException))
        {
            Trace.TraceWarning($"[context] cache write failed: {e}"); // the cache is an optimisation
        }
    }
}
