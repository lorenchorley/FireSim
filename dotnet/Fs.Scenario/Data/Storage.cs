// src/data/storage.ts: what the application keeps on the device, for the data sets screen.
using System.Globalization;
using System.Text.RegularExpressions;
using Fs.Solver;

namespace Fs.Scenario.Data;

public enum StorageKind
{
    [Wire("terrain-tiles")] TerrainTiles,
    [Wire("weather")] Weather,
    [Wire("map-layers")] MapLayers,
    [Wire("places")] Places,
    [Wire("canopy")] Canopy,
    [Wire("rainfall")] Rainfall,
    [Wire("other")] Other,
}

public sealed record StorageKindInfo(string Title, string[] Prefixes, string What);

public sealed class StoragePlace
{
    public required string Label { get; set; }
    public LatLon? Centre { get; set; }
    public double Bytes { get; set; }
    public int Entries { get; set; }
}

public sealed class StorageGroup
{
    public required StorageKind Kind { get; set; }
    public required string Title { get; set; }
    public required string What { get; set; }
    public double Bytes { get; set; }
    public int Entries { get; set; }
    public double? Oldest { get; set; }
    public double? Newest { get; set; }
    public List<StoragePlace> Places { get; set; } = [];
}

public sealed record StoragePackItem(string Name, double? Bytes = null);

public sealed class StoragePack
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public required LatLon Centre { get; set; }
    public required double ExtentM { get; set; }
    public required double CreatedAt { get; set; }
    public required double Bytes { get; set; }
    public required List<StoragePackItem> Items { get; set; }
}

public sealed class StorageBundledSite
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public required double Bytes { get; set; }
    public string? CapturedOn { get; set; }
}

public sealed class StorageBundled
{
    public double TotalBytes { get; set; }
    public List<StorageBundledSite> Sites { get; set; } = [];
    public double ReplaysBytes { get; set; }
    public bool Available { get; set; }
}

public sealed record BrowserEstimate(double UsageBytes, double QuotaBytes);

public sealed class StorageReport
{
    public required StorageBundled Bundled { get; set; }
    public required List<StorageGroup> Caches { get; set; }
    public required double CacheBytes { get; set; }
    public required List<StoragePack> Packs { get; set; }
    public required double PackBytes { get; set; }
    public required double OnDeviceBytes { get; set; }
    /// <summary>Only when the application gives an estimate function.</summary>
    public BrowserEstimate? BrowserEstimate { get; set; }
    public required List<string> Warnings { get; set; }
    public required List<string> Notes { get; set; }
}

public sealed class StorageReportOptions
{
    public IKV? Kv { get; set; }
    public BundleManifest? Manifest { get; set; }
    /// <summary>The TypeScript <c>manifest: null</c>: report without bundled data. Otherwise a null manifest is loaded.</summary>
    public bool NoManifest { get; set; }
    public Func<Task<(double? Usage, double? Quota)>>? Estimate { get; set; }
}

public static partial class Storage
{
    // In display order ("other" has no prefix).
    private static readonly OrderedDictionary<StorageKind, StorageKindInfo> kinds = new()
    {
        [StorageKind.TerrainTiles] = new("Terrain tiles", ["terrarium/"], "Elevation tiles (AWS Terrain Tiles) downloaded for places away from the demo sites."),
        [StorageKind.Weather] = new("Weather downloads", ["openmeteo/"], "Forecasts and past weather from Open-Meteo, kept so a place can be run again offline."),
        [StorageKind.MapLayers] = new("Vegetation and fire history", ["arcgis/"], "Vegetation map and fire history pages from the NSW services."),
        [StorageKind.Places] = new("Roads, homes and place names", ["context/"], "Roads, fire trails, homes, zones and names from the NSW services."),
        [StorageKind.Canopy] = new("Tree canopy", ["canopy/"], "Canopy heights read from the Meta and WRI maps."),
        [StorageKind.Rainfall] = new("Usual yearly rainfall", ["annualRainfall/"], "Ten-year rainfall averages (a number per place)."),
        [StorageKind.Other] = new("Other", [], "Anything else the app stored."),
    };

    /// <summary>STORAGE_KINDS, in display order.</summary>
    public static IReadOnlyDictionary<StorageKind, StorageKindInfo> StorageKinds => kinds;

    public const double StorageWarnBytes = 500e6;

    private const string PackPrefix = "pack/";

    private static StorageKind KindOfKey(string key)
    {
        foreach (var (kind, info) in kinds)
            if (info.Prefixes.Any(p => key.StartsWith(p, StringComparison.Ordinal))) return kind;
        return StorageKind.Other;
    }

    private const RegexOptions Js = RegexOptions.ECMAScript | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"latitude=(-?\d+(?:\.\d+)?)[^&]*&longitude=(-?\d+(?:\.\d+)?)", Js)]
    private static partial Regex Query();

    [GeneratedRegex(@"(-?\d{2,3}\.\d+),(-?\d{1,2}\.\d+),(-?\d{2,3}\.\d+),(-?\d{1,2}\.\d+)", Js)]
    private static partial Regex Box();

    [GeneratedRegex(@"(-?\d{1,2}\.\d+),(-?\d{2,3}\.\d+)", Js)]
    private static partial Regex Pair();

    private static double Num(Match m, int group) => double.Parse(m.Groups[group].Value, NumberStyles.Float, CultureInfo.InvariantCulture);

    /// <summary>The place a cache key refers to (lat/lon query, bounding box or "lat,lon" part), or null.</summary>
    public static LatLon? PlaceOfKey(string key)
    {
        var q = Query().Match(key);
        if (q.Success) return new LatLon { Lat = Num(q, 1), Lon = Num(q, 2) };
        var box = Box().Match(key);
        if (box.Success)
        {
            double w = Num(box, 1), s = Num(box, 2), e = Num(box, 3), n = Num(box, 4);
            if (Math.Abs(w) > 90) return new LatLon { Lat = FsConv.Round(((s + n) / 2) * 1e6) / 1e6, Lon = FsConv.Round(((w + e) / 2) * 1e6) / 1e6 };
        }
        var ll = Pair().Match(key);
        return ll.Success ? new LatLon { Lat = Num(ll, 1), Lon = Num(ll, 2) } : null;
    }

    /// <summary>The name of a demo site within 10 km, else "-33.52, 150.42".</summary>
    public static string PlaceLabel(LatLon p)
    {
        string? best = null;
        double bestDistance = 0;
        foreach (var s in DemoSites.All)
        {
            double dy = (p.Lat - s.Centre.Lat) * 111.2;
            double dx = (p.Lon - s.Centre.Lon) * 111.2 * FsMath.Cos((s.Centre.Lat * Math.PI) / 180);
            double d = FsMath.Hypot(dx, dy);
            if (d < 10 && (best == null || d < bestDistance))
            {
                best = s.Name;
                bestDistance = d;
            }
        }
        return best ?? $"{JsFormat.ToFixed(p.Lat, 2)}, {JsFormat.ToFixed(p.Lon, 2)}";
    }

    private static async Task<List<KVSize>> SizesOf(IKV kv, string prefix)
    {
        var sizes = await kv.Sizes(prefix).ConfigureAwait(false);
        if (sizes != null) return sizes;
        var found = new List<KVSize>();
        foreach (string key in await kv.Keys(prefix).ConfigureAwait(false))
        {
            var v = await kv.Get<object>(key).ConfigureAwait(false);
            found.Add(new KVSize(key, Cache.StoredBytes(v), Cache.StoredAt(v)));
        }
        return found;
    }

    /// <summary>The storage report. A store that cannot be read gives nothing and a note.</summary>
    public static async Task<StorageReport> StorageReport(StorageReportOptions? o = null)
    {
        o ??= new StorageReportOptions();
        var kv = o.Kv ?? Cache.OpenCache();
        List<string> notes = ["Stored sizes are the bytes of each stored value (downloads uncompressed, as received; packs as saved). The browser compresses and adds its own overhead, so its estimate of the space used can be smaller or larger."];
        List<string> warnings = [];
        BundleManifest? manifest = o.NoManifest ? null : o.Manifest ?? await BundleManifestExt.LoadBundleManifest().ConfigureAwait(false);
        var bundled = new StorageBundled { Available = manifest != null };
        if (manifest != null)
        {
            bundled.TotalBytes = manifest.TotalBytes;
            bundled.ReplaysBytes = manifest.Replays.TotalBytes;
            var sites = manifest.Sites.Select(p =>
            {
                string? captured = p.Value.Files.Values.Select(f => f.CapturedOn).Where(d => !string.IsNullOrEmpty(d)).Order(StringComparer.Ordinal).LastOrDefault();
                return new StorageBundledSite { Id = p.Key, Name = DemoSites.All.FirstOrDefault(s => s.Id == p.Key)?.Name ?? p.Key, Bytes = p.Value.TotalBytes, CapturedOn = captured };
            });
            bundled.Sites = sites.OrderByDescending(s => s.Bytes).ToList();
        }
        else notes.Add("The bundled-data manifest is missing, so the size of the demo data is not shown.");

        List<KVSize> all = [];
        try
        {
            all = await SizesOf(kv, "").ConfigureAwait(false);
        }
        catch (Exception)
        {
            notes.Add("The app’s storage could not be read.");
        }
        var groups = new OrderedDictionary<StorageKind, StorageGroup>();
        var places = new Dictionary<StorageKind, OrderedDictionary<string, StoragePlace>>();
        foreach (var e in all)
        {
            if (e.Key.StartsWith(PackPrefix, StringComparison.Ordinal)) continue;
            var kind = KindOfKey(e.Key);
            if (!groups.TryGetValue(kind, out var g)) groups.Add(kind, g = new StorageGroup { Kind = kind, Title = kinds[kind].Title, What = kinds[kind].What });
            g.Bytes += e.Bytes;
            g.Entries++;
            if (e.T is double t)
            {
                g.Oldest = g.Oldest is double oldest ? Math.Min(oldest, t) : t;
                g.Newest = g.Newest is double newest ? Math.Max(newest, t) : t;
            }
            if (kind is StorageKind.TerrainTiles or StorageKind.Other) continue;
            var p = PlaceOfKey(e.Key);
            string label = p != null ? PlaceLabel(p) : "Unknown place";
            if (!places.TryGetValue(kind, out var m)) places.Add(kind, m = new(StringComparer.Ordinal));
            if (!m.TryGetValue(label, out var place)) m.Add(label, place = new StoragePlace { Label = label, Centre = p });
            place.Bytes += e.Bytes;
            place.Entries++;
        }
        foreach (var (kind, m) in places) groups[kind].Places = m.Values.OrderByDescending(p => p.Bytes).ToList();
        var caches = groups.Values.OrderBy(g => kinds.IndexOf(g.Kind)).ToList();
        double cacheBytes = caches.Aggregate(0.0, (a, g) => a + g.Bytes);

        List<AreaPackMeta> metas = [];
        try
        {
            metas = await Cache.ListAreaPacks(kv).ConfigureAwait(false);
        }
        catch (Exception)
        {
            notes.Add("The saved area packs could not be listed.");
        }
        var packItemBytes = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var e in all)
            if (e.Key.StartsWith("pack/item/", StringComparison.Ordinal)) packItemBytes[e.Key] = e.Bytes;
        var packs = metas.Select(m =>
        {
            var items = m.ItemNames.Select(name =>
            {
                double? b = m.ItemBytes != null && m.ItemBytes.TryGetValue(name, out double saved) ? saved
                    : packItemBytes.TryGetValue($"pack/item/{m.Id}/{name}", out double measuredItem) ? measuredItem : null;
                return new StoragePackItem(name, b);
            }).ToList();
            double measured = m.ItemNames.Aggregate(0.0, (a, n) => a + packItemBytes.GetValueOrDefault($"pack/item/{m.Id}/{n}"));
            return new StoragePack { Id = m.Id, Name = m.Name, Centre = m.Centre.Copy(), ExtentM = m.Extent, CreatedAt = m.CreatedAt, Bytes = measured != 0 ? measured : m.Bytes, Items = items };
        }).ToList();
        double packBytes = packs.Aggregate(0.0, (a, p) => a + p.Bytes);
        double onDeviceBytes = cacheBytes + packBytes;
        if (onDeviceBytes > StorageWarnBytes) warnings.Add($"Stored data use {Datasets.FormatBytes(onDeviceBytes)}: consider deleting area packs or stored copies you no longer need.");

        var report = new StorageReport
        {
            Bundled = bundled, Caches = caches, CacheBytes = cacheBytes, Packs = packs, PackBytes = packBytes, OnDeviceBytes = onDeviceBytes,
            Warnings = warnings, Notes = notes,
        };
        if (o.Estimate != null)
        {
            try
            {
                var (usage, quota) = await o.Estimate().ConfigureAwait(false);
                if (usage is double u && quota is double q) report.BrowserEstimate = new BrowserEstimate(u, q);
            }
            catch (Exception)
            {
                // not available
            }
        }
        return report;
    }

    /// <summary>Deletes every stored copy of one kind (after the user confirms). Area packs are not touched.</summary>
    public static async Task<(int Removed, double Bytes)> ClearCacheKind(StorageKind kind, IKV? kv = null)
    {
        kv ??= Cache.OpenCache();
        var all = await SizesOf(kv, "").ConfigureAwait(false);
        int removed = 0;
        double bytes = 0;
        foreach (var e in all)
        {
            if (e.Key.StartsWith(PackPrefix, StringComparison.Ordinal) || KindOfKey(e.Key) != kind) continue;
            await kv.Del(e.Key).ConfigureAwait(false);
            removed++;
            bytes += e.Bytes;
        }
        return (removed, bytes);
    }

    public static Task<bool> RemoveAreaPack(string id, IKV? kv = null) => Cache.DeleteAreaPack(id, kv);
}
