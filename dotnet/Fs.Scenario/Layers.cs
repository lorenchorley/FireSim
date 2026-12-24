// src/scenario/layers.ts: canopy, vegetation (SVTM) and fire history (NPWS) of an area, each with its chain of fallbacks.
using System.Globalization;
using System.Text.Json;
using Fs.Scenario.Data;

namespace Fs.Scenario;

public enum LayerOrigin
{
    [Wire("demo")] Demo,
    [Wire("pack")] Pack,
    [Wire("network")] Network,
    [Wire("cache")] Cache,
    [Wire("none")] None,
}

public class LayerContext
{
    public required LatLon Centre { get; set; }
    public required double Extent { get; set; }
    public string? DemoSiteId { get; set; }
    public required bool Online { get; set; }
    public CancellationToken Signal { get; set; }
    public IKV? Kv { get; set; }
    /// <summary>Records every request on the build's ledger; null: nothing is measured.</summary>
    public DatasetLedger? Ledger { get; set; }
}

public sealed class VectorInfo
{
    public string? SiteId { get; set; }
    public string? PackName { get; set; }
    public double? StoredAt { get; set; }
    public required double DurationMs { get; set; }
    public required List<string> Skipped { get; set; }
}

public sealed class VectorLayer
{
    public JsonElement? Geojson { get; set; }
    public required LayerOrigin Origin { get; set; }
    public required string Source { get; set; }
    /// <summary>The data cover only part of the area.</summary>
    public required bool Partial { get; set; }
    public required List<string> Warnings { get; set; }
    public VectorInfo? Info { get; set; }
}

/// <summary>A canopy raster stored in an area pack.</summary>
public sealed class PackCanopy
{
    public required GridSpec Grid { get; set; }
    public required float[] Height { get; set; }
    public required float[] MeanHeight { get; set; }
    public required float[] Cover { get; set; }
    public required byte[] Valid { get; set; }
    public required string Source { get; set; }
}

public sealed class CanopyLayerInfo
{
    public string? SiteId { get; set; }
    public string? PackName { get; set; }
    public required double DurationMs { get; set; }
    /// <summary>Why the remote map was not used.</summary>
    public string? RemoteSkipped { get; set; }
}

public sealed class CanopyLayer
{
    public CanopyResult? Canopy { get; set; }
    public required LayerOrigin Origin { get; set; }
    public required List<string> Warnings { get; set; }
    public required CanopyLayerInfo Info { get; set; }
}

public static class Layers
{
    public const string VegetationTag = "vegetation-svtm";
    public const string FireHistoryTag = "fire-history";
    public const string CanopyTag = "canopy-height";

    public const string SvtmQueryPath = "/arcgis/rest/services/VIS/SVTM_NSW_Extant_PCT/MapServer/3/query";
    public const string NpwsFireQueryPath = "/arcgis/rest/services/Fire/NPWS_Fire_History/MapServer/0/query";

    static TraceOptions? TraceOf(DatasetLedger? ledger, string tag) => ledger != null ? new TraceOptions { Tag = tag, Ledger = ledger } : null;

    static double Clock(DatasetLedger? ledger) => ledger != null ? ledger.Now() : Build.Now();

    /// <summary>WGS84 box (west, south, east, north) of the area plus a margin (m).</summary>
    public static double[] DomainBBox(LatLon centre, double extent, double marginM = ScenarioParams.QueryMarginM)
    {
        var p = new LocalProjection(centre);
        double h = extent / 2 + marginM;
        LatLon sw = p.ToLatLon(-h, -h);
        LatLon ne = p.ToLatLon(h, h);
        return [sw.Lon, sw.Lat, ne.Lon, ne.Lat];
    }

    static string BBoxKey(double[] bbox) => string.Join(",", bbox.Select(Js.Str));

    /// <summary>The square (centre, extent) lies inside the square (c2, e2).</summary>
    public static bool SquareInside(LatLon centre, double extent, LatLon c2, double e2)
    {
        double dy = Math.Abs(centre.Lat - c2.Lat) * 111195;
        double dx = Math.Abs(centre.Lon - c2.Lon) * 111195 * FsMath.Cos(c2.Lat * Math.PI / 180);
        double slack = e2 / 2 - extent / 2;
        return dx <= slack + 1 && dy <= slack + 1;
    }

    /// <summary>Two squares overlap.</summary>
    public static bool SquaresOverlap(LatLon a, double ea, LatLon b, double eb)
    {
        double reach = (ea + eb) / 2;
        double dy = Math.Abs(a.Lat - b.Lat) * 111195;
        double dx = Math.Abs(a.Lon - b.Lon) * 111195 * FsMath.Cos(b.Lat * Math.PI / 180);
        return dx < reach && dy < reach;
    }

    /// <summary>Demo sites whose square covers (full) or overlaps (partial) the area, the named site first.</summary>
    public static (List<string> Full, List<string> Partial) DemoCoverage(LatLon centre, double extent, string? demoSiteId)
    {
        double E = ScenarioParams.DemoExtentM;
        var full = new List<string>();
        var partial = new List<string>();
        // Stable, as Array.prototype.sort is.
        foreach (DemoSite s in DemoSites.All.OrderBy(s => s.Id == demoSiteId ? 0 : 1))
        {
            if (SquareInside(centre, extent, s.Centre, E)) full.Add(s.Id);
            else if (SquaresOverlap(centre, extent, s.Centre, E)) partial.Add(s.Id);
        }
        return (full, partial);
    }

    public static (List<string> Full, List<string> Partial) DemoCoverage(LayerContext ctx) => DemoCoverage(ctx.Centre, ctx.Extent, ctx.DemoSiteId);

    /// <summary>Query string of an envelope query (geojson, EPSG:4326, one page).</summary>
    public static string ArcgisQuery(double[] bbox, string outFields, double maxOffset, int precision, double offset)
    {
        string g = string.Join(",", bbox.Select(v => Js.Fixed(v, 6)));
        return $"?geometry={g}&geometryType=esriGeometryEnvelope&inSR=4326&spatialRel=esriSpatialRelIntersects&where=1%3D1" +
            $"&outFields={outFields}&returnGeometry=true&outSR=4326&maxAllowableOffset={Js.Str(maxOffset)}&geometryPrecision={precision.ToString(CultureInfo.InvariantCulture)}" +
            $"&orderByFields=OBJECTID&resultOffset={Js.Str(offset)}&resultRecordCount={ScenarioParams.ArcgisPageSize.ToString(CultureInfo.InvariantCulture)}&f=geojson";
    }

    /// <summary>One page of the answer: appends its features and says whether there is another page.</summary>
    static bool TakePage(JsonElement j, List<JsonElement> features)
    {
        int n = 0;
        if (j.ValueKind == JsonValueKind.Object && j.TryGetProperty("features", out JsonElement f) && f.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement e in f.EnumerateArray())
            {
                features.Add(e);
                n++;
            }
        }
        return Flag(j, "exceededTransferLimit") || (j.ValueKind == JsonValueKind.Object && j.TryGetProperty("properties", out JsonElement p) && Flag(p, "exceededTransferLimit"))
            || n >= ScenarioParams.ArcgisPageSize;
    }

    static bool Truthy(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.True => true,
        JsonValueKind.String => e.GetString()!.Length > 0,
        JsonValueKind.Number => e.GetDouble() != 0,
        _ => false,
    };

    static bool Flag(JsonElement o, string name) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.True;

    static JsonElement Collection(List<JsonElement> features)
    {
        using var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteString("type", "FeatureCollection");
            w.WriteStartArray("features");
            foreach (JsonElement f in features) f.WriteTo(w);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        var reader = new Utf8JsonReader(buffer.ToArray());
        return JsonElement.ParseValue(ref reader);
    }

    public sealed class ArcGisOptions
    {
        public required string OutFields { get; init; }
        public required double MaxOffset { get; init; }
        public required int Precision { get; init; }
        public required int MaxPages { get; init; }
        public CancellationToken Signal { get; init; }
        public IKV? Kv { get; init; }
        public TraceOptions? Trace { get; init; }
    }

    /// <summary>Pages through an ArcGIS geojson query. Throws on a network failure (the caller falls back).</summary>
    public static async Task<JsonElement> FetchArcGisFeatures(string path, double[] bbox, ArcGisOptions o)
    {
        var features = new List<JsonElement>();
        for (int page = 0; page < o.MaxPages; page++)
        {
            string url = Http.ServiceUrl(ServiceId.NswEnv, path + ArcgisQuery(bbox, o.OutFields, o.MaxOffset, o.Precision, page * ScenarioParams.ArcgisPageSize));
            var options = new CachedFetchOptions { Signal = o.Signal, Kv = o.Kv };
            if (o.Trace?.Ledger != null)
            {
                options.Ledger = o.Trace.Ledger;
                options.Tag = o.Trace.Tag ?? "other";
                options.Note = $"page {(page + 1).ToString(CultureInfo.InvariantCulture)}";
            }
            JsonElement j = await Data.Cache.CachedFetchJson<JsonElement>(url, $"arcgis/{path}/{BBoxKey(bbox)}/{page.ToString(CultureInfo.InvariantCulture)}", options);
            if (j.ValueKind == JsonValueKind.Object && j.TryGetProperty("error", out JsonElement error) && Truthy(error))
            {
                string message = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out JsonElement m) && m.ValueKind == JsonValueKind.String ? m.GetString()! : "error";
                throw new InvalidOperationException($"ArcGIS query failed: {message}");
            }
            if (!TakePage(j, features)) break;
        }
        return Collection(features);
    }

    /// <summary>The stored pages of an earlier live query, from the cache only. Null when page 1 is not stored.</summary>
    public static async Task<(JsonElement Geojson, double StoredAt)?> StoredArcGisFeatures(string path, double[] bbox, int maxPages, IKV? kv = null, TraceOptions? trace = null)
    {
        kv ??= Data.Cache.OpenCache();
        var features = new List<JsonElement>();
        double storedAt = 0;
        for (int page = 0; page < maxPages; page++)
        {
            string key = $"arcgis/{path}/{BBoxKey(bbox)}/{page.ToString(CultureInfo.InvariantCulture)}";
            double t0 = trace?.Ledger != null ? trace.Ledger.Now() : 0;
            CacheRecord<JsonElement>? rec = null;
            try { rec = await kv.Get<CacheRecord<JsonElement>>(key); }
            catch (Exception e) when (e is not OperationCanceledException) { }
            if (rec == null || rec.V.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            {
                if (page == 0) return null;
                break;
            }
            var (host, where) = !string.IsNullOrEmpty(rec.Url) ? Data.Ledger.EndpointOf(rec.Url) : ("cache", $"/{path}");
            Data.Ledger.TraceRead(trace, LedgerSource.Cache, new LedgerWhere { Host = host, Path = where }, rec.N ?? Data.Cache.ApproxBytes(rec.V),
                new TraceReadExtra { CachedAt = rec.T, At = t0, DurationMs = trace?.Ledger != null ? trace.Ledger.Now() - t0 : 0 });
            storedAt = storedAt != 0 ? Math.Min(storedAt, rec.T) : rec.T;
            if (!TakePage(rec.V, features)) break;
        }
        return (Collection(features), storedAt);
    }

    public static Task<JsonElement> FetchSvtm(LayerContext ctx) =>
        FetchArcGisFeatures(SvtmQueryPath, DomainBBox(ctx.Centre, ctx.Extent), new ArcGisOptions
        {
            OutFields = "OBJECTID,PCTID,PCTName,vegClass,vegForm",
            MaxOffset = ScenarioParams.SvtmMaxAllowableOffset,
            Precision = ScenarioParams.SvtmGeometryPrecision,
            MaxPages = ScenarioParams.SvtmMaxPages,
            Signal = ctx.Signal,
            Kv = ctx.Kv,
            Trace = TraceOf(ctx.Ledger, VegetationTag),
        });

    public static Task<JsonElement> FetchNpwsFireHistory(LayerContext ctx) =>
        FetchArcGisFeatures(NpwsFireQueryPath, DomainBBox(ctx.Centre, ctx.Extent), new ArcGisOptions
        {
            OutFields = "*",
            MaxOffset = ScenarioParams.FireHistoryMaxAllowableOffset,
            Precision = ScenarioParams.FireHistoryGeometryPrecision,
            MaxPages = ScenarioParams.FireHistoryMaxPages,
            Signal = ctx.Signal,
            Kv = ctx.Kv,
            Trace = TraceOf(ctx.Ledger, FireHistoryTag),
        });

    static async Task<(T Value, string Pack)?> PackItem<T>(LayerContext ctx, string name, TraceOptions? trace) where T : class
    {
        try
        {
            foreach (AreaPackMeta m in await Data.Cache.FindAreaPacks(ctx.Centre, ctx.Extent, ctx.Kv))
            {
                if (!m.ItemNames.Contains(name)) continue;
                T? v = await Data.Cache.LoadAreaPackItem<T>(m.Id, name, ctx.Kv, trace);
                if (v != null) return (v, m.Name);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // No pack store.
        }
        return null;
    }

    static async Task<JsonElement?> Quietly(Task<JsonElement?> task)
    {
        try { return await task; }
        catch (Exception e) when (e is not OperationCanceledException) { return null; }
    }

    static async Task<VectorLayer> Vector(
        LayerContext ctx,
        string item,
        string tag,
        Func<string, CancellationToken, TraceOptions?, Task<JsonElement?>> demo,
        Func<LayerContext, Task<JsonElement>> net,
        string label,
        Func<LayerContext, Task<(JsonElement Geojson, double StoredAt)?>> stored)
    {
        var warnings = new List<string>();
        var skipped = new List<string>();
        double t0 = Clock(ctx.Ledger);
        TraceOptions? trace = TraceOf(ctx.Ledger, tag);
        VectorLayer Done(JsonElement? geojson, LayerOrigin origin, string source, bool partial, string? siteId = null, string? packName = null, double? storedAt = null) => new()
        {
            Geojson = geojson,
            Origin = origin,
            Source = source,
            Partial = partial,
            Warnings = warnings,
            Info = new VectorInfo { SiteId = siteId, PackName = packName, StoredAt = storedAt, DurationMs = Clock(ctx.Ledger) - t0, Skipped = skipped },
        };
        var cov = DemoCoverage(ctx);
        foreach (string site in cov.Full)
        {
            JsonElement? g = await Quietly(demo(site, ctx.Signal, trace));
            ctx.Signal.ThrowIfCancellationRequested();
            if (g != null) return Done(g, LayerOrigin.Demo, $"{label}: bundled demo '{site}'", false, siteId: site);
        }
        try
        {
            foreach (AreaPackMeta m in await Data.Cache.FindAreaPacks(ctx.Centre, ctx.Extent, ctx.Kv))
            {
                if (!m.ItemNames.Contains(item)) continue;
                JsonElement v = await Data.Cache.LoadAreaPackItem<JsonElement>(m.Id, item, ctx.Kv, trace);
                if (v.ValueKind == JsonValueKind.Undefined) continue;
                if (v.ValueKind == JsonValueKind.Object && v.TryGetProperty("features", out JsonElement f) && f.ValueKind == JsonValueKind.Array)
                    return Done(v, LayerOrigin.Pack, $"{label}: area pack '{m.Name}'", false, packName: m.Name);
                break;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // No pack store.
        }
        if (ctx.Online)
        {
            try
            {
                JsonElement g = await net(ctx);
                return Done(g, LayerOrigin.Network, $"{label}: live query", false);
            }
            catch (Exception e)
            {
                ctx.Signal.ThrowIfCancellationRequested();
                if (e is HttpError { Kind: HttpErrorKind.Aborted }) throw;
                warnings.Add(Messages.NetworkFailed(label));
                skipped.Add("live query failed");
            }
        }
        else
        {
            skipped.Add("offline");
            // Offline: the stored copy of an earlier live query for this same area.
            (JsonElement Geojson, double StoredAt)? st = null;
            try { st = await stored(ctx); }
            catch (Exception e) when (e is not OperationCanceledException) { }
            ctx.Signal.ThrowIfCancellationRequested();
            // An empty copy is still a copy: the service answered "nothing mapped here".
            if (st is { } copy)
            {
                string when = Datasets.LocalDay(copy.StoredAt);
                return Done(copy.Geojson, LayerOrigin.Cache, $"{label}: stored copy (downloaded {when})", false, storedAt: copy.StoredAt);
            }
            skipped.Add("no stored copy");
        }
        // Offline or failed: a demo bundle that covers only part of the area is better than nothing.
        foreach (string site in cov.Partial)
        {
            JsonElement? g = await Quietly(demo(site, ctx.Signal, trace));
            if (g != null) return Done(g, LayerOrigin.Demo, $"{label}: bundled demo '{site}' (part of the area)", true, siteId: site);
        }
        return Done(null, LayerOrigin.None, $"{label}: unavailable", false);
    }

    /// <summary>SVTM vegetation polygons (raw GeoJSON).</summary>
    public static Task<VectorLayer> LoadVegetationLayer(LayerContext ctx) =>
        Vector(ctx, "vegetation", VegetationTag, DemoRasters.LoadDemoVegetationGeoJson, FetchSvtm, "Vegetation (NSW SVTM)",
            c => StoredArcGisFeatures(SvtmQueryPath, DomainBBox(c.Centre, c.Extent), ScenarioParams.SvtmMaxPages, c.Kv, TraceOf(c.Ledger, VegetationTag)));

    /// <summary>NPWS fire-history polygons (raw GeoJSON).</summary>
    public static Task<VectorLayer> LoadFireHistoryLayer(LayerContext ctx) =>
        Vector(ctx, "fireHistory", FireHistoryTag, DemoRasters.LoadDemoFireHistoryGeoJson, FetchNpwsFireHistory, "Fire history (NPWS)",
            c => StoredArcGisFeatures(NpwsFireQueryPath, DomainBBox(c.Centre, c.Extent), ScenarioParams.FireHistoryMaxPages, c.Kv, TraceOf(c.Ledger, FireHistoryTag)));

    /// <summary>A stored canopy raster resampled onto a grid; valid = inside the stored raster and measured.</summary>
    public static CanopyResult CanopyOnGrid(PackCanopy src, GridSpec grid)
    {
        GridMap m = Canopy.MapGrids(src.Grid, grid);
        var inside = new byte[grid.Nx * grid.Ny];
        float[] height = Canopy.ResampleMapped(src.Grid, src.Height, grid, m);
        float[] meanHeight = Canopy.ResampleMapped(src.Grid, src.MeanHeight, grid, m);
        float[] cover = Canopy.ResampleMapped(src.Grid, src.Cover, grid, m, inside);
        var source = new float[src.Valid.Length];
        for (int k = 0; k < source.Length; k++) source[k] = src.Valid[k];
        float[] validF = Canopy.ResampleMapped(src.Grid, source, grid, m);
        var valid = new byte[grid.Nx * grid.Ny];
        int n = 0;
        for (int k = 0; k < valid.Length; k++)
        {
            valid[k] = (byte)(inside[k] != 0 && validF[k] >= 0.5 ? 1 : 0);
            n += valid[k];
        }
        return new CanopyResult { Height = height, MeanHeight = meanHeight, Cover = cover, Valid = valid, Coverage = (double)n / valid.Length, Source = src.Source };
    }

    static async Task<CanopyResult?> Quietly(Task<CanopyResult?> task)
    {
        try { return await task; }
        catch (Exception e) when (e is not OperationCanceledException) { return null; }
    }

    /// <summary>Canopy on the fire grid.</summary>
    public static async Task<CanopyLayer> LoadCanopyLayer(GridSpec grid, LayerContext ctx)
    {
        var warnings = new List<string>();
        double t0 = Clock(ctx.Ledger);
        TraceOptions? trace = TraceOf(ctx.Ledger, CanopyTag);
        double Took() => Clock(ctx.Ledger) - t0;
        var cov = DemoCoverage(ctx);
        string? demoSite = cov.Full.Count > 0 ? cov.Full[0] : cov.Partial.Count > 0 ? cov.Partial[0] : null;
        CanopyResult? demo = await Quietly(Canopy.LoadCanopy(grid, new CanopyOptions { DemoSiteId = demoSite, AllowRemote = false, Signal = ctx.Signal, Trace = trace }));
        ctx.Signal.ThrowIfCancellationRequested();
        if (demo != null)
        {
            if (demo.Coverage < 0.999) warnings.Add(Messages.CanopyPartial);
            return new CanopyLayer { Canopy = demo, Origin = LayerOrigin.Demo, Warnings = warnings, Info = new CanopyLayerInfo { SiteId = demo.Site, DurationMs = Took() } };
        }
        var pk = await PackItem<PackCanopy>(ctx, "canopy", trace);
        if (pk is { } pack && pack.Value.Grid != null && pack.Value.Height != null)
        {
            CanopyResult c = CanopyOnGrid(pack.Value, grid);
            c.Source = $"{c.Source} (area pack '{pack.Pack}')";
            c.Via = CanopyVia.Pack;
            c.NativeCellM = pack.Value.Grid.CellSize;
            return new CanopyLayer { Canopy = c, Origin = LayerOrigin.Pack, Warnings = warnings, Info = new CanopyLayerInfo { PackName = pack.Pack, DurationMs = Took() } };
        }
        string remoteSkipped;
        if (ctx.Online && ctx.Extent <= ScenarioParams.RemoteCanopyMaxExtentM)
        {
            CanopyResult? r = await Quietly(Canopy.LoadCanopy(grid, new CanopyOptions { AllowRemote = true, Signal = ctx.Signal, Cache = ctx.Kv, Trace = trace }));
            ctx.Signal.ThrowIfCancellationRequested();
            if (r != null) return new CanopyLayer { Canopy = r, Origin = r.Via == CanopyVia.RemoteCache ? LayerOrigin.Cache : LayerOrigin.Network, Warnings = warnings, Info = new CanopyLayerInfo { DurationMs = Took() } };
            remoteSkipped = "the canopy service did not answer";
        }
        else remoteSkipped = ctx.Online ? $"area above {Js.Str(ScenarioParams.RemoteCanopyMaxExtentM / 1000)} km" : "offline";
        warnings.Add(Messages.CanopyUnavailable);
        return new CanopyLayer { Canopy = null, Origin = LayerOrigin.None, Warnings = warnings, Info = new CanopyLayerInfo { DurationMs = Took(), RemoteSkipped = remoteSkipped } };
    }
}
