// src/scenario/areaPack.ts: downloads everything a later offline build of an area needs and stores it as one pack.
using System.Text.Json;
using System.Text.RegularExpressions;
using Fs.Scenario.Data;

namespace Fs.Scenario;

public sealed class AreaPackRequest
{
    /// <summary>Pack id (default made from the name); no '/'.</summary>
    public string? Id { get; set; }
    public required string Name { get; set; }
    public required LatLon Centre { get; set; }
    /// <summary>Side of the square (m).</summary>
    public required double Extent { get; set; }
    public string? DemoSiteId { get; set; }
    /// <summary>Include weather (forecast and daily history), default true.</summary>
    public bool? Weather { get; set; }
    /// <summary>Storage (default: the shared cache).</summary>
    public IKV? Kv { get; set; }
    /// <summary>Clock override (tests).</summary>
    public double? Now { get; set; }
}

public sealed class AreaPackProgress
{
    public required double Fraction { get; set; }
    public required string Message { get; set; }
}

public sealed class AreaPackResult
{
    public required AreaPackMeta Meta { get; set; }
    public required List<string> Warnings { get; set; }
}

// The TypeScript file is areaPack.ts; the data layer already has a class AreaPack (the stored pack).
public static partial class AreaPacks
{
    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotIdCharacters();

    static string PackId(string name)
    {
        string id = NotIdCharacters().Replace(name.ToLowerInvariant(), "-").Trim('-');
        if (id.Length > 48) id = id[..48];
        return id.Length > 0 ? id : $"pack-{Js.Str(Build.Now())}";
    }

    static async Task<T?> OrNull<T>(Func<Task<T?>> task) where T : class
    {
        try { return await task(); }
        catch (Exception e) when (e is not NotImplementedException) { return null; }
    }

    static async Task<JsonElement?> OrNoDocument(Func<Task<JsonElement>> task)
    {
        try { return await task(); }
        catch (Exception e) when (e is not NotImplementedException) { return null; }
    }

    /// <summary>Downloads and stores an area pack. Fails only when cancelled or when nothing could be downloaded.</summary>
    public static async Task<AreaPackResult> DownloadAreaPack(AreaPackRequest req, Action<AreaPackProgress>? onProgress = null, CancellationToken signal = default)
    {
        IKV kv = req.Kv ?? Data.Cache.OpenCache();
        double now = req.Now ?? Build.Now();
        var items = new Dictionary<string, object>(StringComparer.Ordinal);
        var warnings = new List<string>();
        void Report(double fraction, string message) => onProgress?.Invoke(new AreaPackProgress { Fraction = fraction, Message = message });
        var ctx = new LayerContext { Centre = req.Centre, Extent = req.Extent, Online = true, Kv = kv, DemoSiteId = string.IsNullOrEmpty(req.DemoSiteId) ? null : req.DemoSiteId, Signal = signal };

        // Terrain: the 10 m DEM and the terrain tiles it came from.
        Report(0.02, "Terrain…");
        try
        {
            ElevationResult r = await TerrainTiles.LoadElevation(new ElevationRequest
            {
                Centre = req.Centre,
                Extent = req.Extent,
                CellSize = ScenarioParams.HiResCellM,
                Cache = kv,
                Signal = signal,
                DemoSiteId = ctx.DemoSiteId,
                OnProgress = (d, t) => Report(0.02 + 0.3 * d / Math.Max(1, t), $"Terrain tiles {Js.Str(d)}/{Js.Str(t)}"),
            });
            items["dem10"] = new HiResDem { Grid = r.Grid, Elevation = r.Elevation, Source = r.Source };
            if (r.Tiles > 0)
            {
                foreach (TerrariumTile t in TerrainTiles.ElevationTilesFor(new ElevationRequest { Centre = req.Centre, Extent = req.Extent, CellSize = ScenarioParams.HiResCellM, Zoom = r.Zoom }))
                {
                    CacheRecord<byte[]>? rec = await OrNull(() => kv.Get<CacheRecord<byte[]>>(t.Key));
                    if (rec?.V != null) items[t.Key] = rec.V;
                }
            }
        }
        catch (Exception e) when (e is not NotImplementedException)
        {
            signal.ThrowIfCancellationRequested();
            warnings.Add($"Terrain not stored: {e.Message}");
        }
        signal.ThrowIfCancellationRequested();

        // Canopy on a 20 m grid.
        Report(0.35, "Canopy…");
        GridSpec g20 = Grid.MakeGridSpec(req.Centre, req.Extent, ScenarioParams.PackCanopyCellM);
        CanopyResult? canopy = await OrNull(() => Canopy.LoadCanopy(g20, new CanopyOptions { DemoSiteId = ctx.DemoSiteId, AllowRemote = req.Extent <= ScenarioParams.RemoteCanopyMaxExtentM, Cache = kv, Signal = signal }));
        signal.ThrowIfCancellationRequested();
        if (canopy != null) items["canopy"] = new PackCanopy { Grid = g20, Height = canopy.Height, MeanHeight = canopy.MeanHeight, Cover = canopy.Cover, Valid = canopy.Valid, Source = canopy.Source };
        else warnings.Add("Canopy not stored (not available for this area).");

        // Vegetation and fire history. A layer served from an existing pack is queried again, and kept from the old pack
        // when the query fails: a refreshed pack never loses a layer.
        async Task StoreLayer(string item, Func<Task<VectorLayer>> load, Func<Task<JsonElement>> query, string missing)
        {
            VectorLayer? layer = await OrNull<VectorLayer>(async () => await load());
            signal.ThrowIfCancellationRequested();
            if (layer?.Geojson is { } own && layer.Origin != LayerOrigin.Pack)
            {
                items[item] = own;
                return;
            }
            JsonElement? live = await OrNoDocument(query);
            signal.ThrowIfCancellationRequested();
            if (live is { } g) items[item] = g;
            else if (layer?.Geojson is { } old) items[item] = old;
            else warnings.Add(missing);
        }
        Report(0.5, "Vegetation map…");
        await StoreLayer("vegetation", () => Layers.LoadVegetationLayer(ctx), () => Layers.FetchSvtm(ctx), "Vegetation map not stored.");
        Report(0.65, "Fire history…");
        await StoreLayer("fireHistory", () => Layers.LoadFireHistoryLayer(ctx), () => Layers.FetchNpwsFireHistory(ctx), "Fire history not stored.");

        // Roads, homes and place names, so the pack works offline on the fire ground.
        Report(0.72, "Roads, homes and place names…");
        var places = await Context.ContextForPack(new ContextRequest { Centre = ctx.Centre, Extent = ctx.Extent, Online = true, Kv = kv, DemoSiteId = ctx.DemoSiteId, Signal = signal, Now = now });
        signal.ThrowIfCancellationRequested();
        if (places.File != null)
        {
            using JsonDocument doc = JsonDocument.Parse(ContextLayersExt.ToJson(places.File));
            items[Context.ContextPackItem] = doc.RootElement.Clone();
        }
        else warnings.Add("Roads, homes and place names not stored.");
        foreach (string w in places.Warnings)
            if (!warnings.Contains(w)) warnings.Add(w);

        // Weather: the latest forecast (16 days) and the daily history.
        if (req.Weather != false)
        {
            Report(0.8, "Weather forecast…");
            var wctx = new WeatherContext { Centre = req.Centre, Online = true, Kv = kv, Now = now, Duration = 0, MedianElevation = 0, CentreElevation = 0, Signal = signal, SiteId = ctx.DemoSiteId };
            try
            {
                OmResponse r = await WeatherSources.OmFetch(OpenMeteo.ForecastUrl(req.Centre, new ForecastUrlOptions { PastDays = ScenarioParams.ForecastPastDays, ForecastDays = ScenarioParams.MaxForecastDays }), wctx);
                ParseHourlyResult pr = OpenMeteo.ParseOpenMeteoHourly(r.Data);
                if (pr.MissingRequired.Count == 0) items["weather"] = r.Data;
                else warnings.Add("Weather forecast incomplete: not stored.");
                Report(0.9, "Rainfall history…");
                DailyHistory hist = await WeatherSources.DailyHistory(req.Centre, now, wctx, pr.Series);
                AnnualRain rain = await WeatherSources.AnnualRainfall(req.Centre, req.DemoSiteId, now, wctx);
                if (hist.Daily.Length > 0) items["daily"] = new PackDaily { Daily = hist.Daily, FetchedAt = now, AnnualRainfall = rain.Mm };
            }
            catch (Exception e) when (e is not NotImplementedException)
            {
                signal.ThrowIfCancellationRequested();
                warnings.Add($"Weather not stored: {e.Message}");
            }
        }
        signal.ThrowIfCancellationRequested();
        if (items.Count == 0) throw new InvalidOperationException("Area pack: nothing could be downloaded (offline?)");
        Report(0.97, "Saving…");
        AreaPackMeta meta = await Data.Cache.SaveAreaPack(new AreaPack { Id = req.Id ?? PackId(req.Name), Name = req.Name, Centre = req.Centre.Copy(), Extent = req.Extent, CreatedAt = now, Items = items }, kv);
        Report(1, "Area pack saved");
        return new AreaPackResult { Meta = meta, Warnings = warnings };
    }
}
