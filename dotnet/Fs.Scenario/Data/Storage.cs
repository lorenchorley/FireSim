// src/data/storage.ts: what the application keeps on the device, for the data sets screen.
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

public static class Storage
{
    /// <summary>STORAGE_KINDS, in display order.</summary>
    public static IReadOnlyDictionary<StorageKind, StorageKindInfo> StorageKinds => throw new NotImplementedException();
    public const double StorageWarnBytes = 500e6;

    public static LatLon? PlaceOfKey(string key) => throw new NotImplementedException();
    public static string PlaceLabel(LatLon p) => throw new NotImplementedException();
    public static Task<StorageReport> StorageReport(StorageReportOptions? o = null) => throw new NotImplementedException();
    public static Task<(int Removed, double Bytes)> ClearCacheKind(StorageKind kind, IKV? kv = null) => throw new NotImplementedException();
    public static Task<bool> RemoveAreaPack(string id, IKV? kv = null) => throw new NotImplementedException();
}
